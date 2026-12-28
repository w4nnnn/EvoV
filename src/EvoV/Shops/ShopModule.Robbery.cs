using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    public sealed partial class ShopModule
    {
        private void UpdateRobberyAndInteractions(
            long nowMs,
            long dtMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            if (_activeRobbery != null)
            {
                UpdateActiveRobbery(nowMs, dtMs, nowUnix, playerPed, playerPos);
                return;
            }

            // Check if player is aiming a weapon inside a store to start a robbery.
            if (!playerPed.IsInVehicle() && IsPlayerHoldingWeapon(playerPed))
            {
                ShopLocation holdupStore = ShopCatalog.FindNearestStoreWithin(
                    playerPos.X,
                    playerPos.Y,
                    playerPos.Z,
                    RobberyTriggerRadiusMeters,
                    _locations);

                if (holdupStore != null
                    && holdupStore.CanBeRobbed
                    && !_businessService.IsPlayerManaged(holdupStore.Id)
                    && !_robberyState.IsStoreOnCooldown(holdupStore.Id, nowUnix))
                {
                    bool aiming = IsPlayerAimingAtClerkOrCounter(playerPed, holdupStore);
                    if (aiming)
                    {
                        BeginRobbery(holdupStore, nowMs);
                        return;
                    }
                }
            }

            // Backroom safe interaction for owned or leased retail stores.
            CurrentContextPrompt = string.Empty;
            HasActivePrompt = false;
            if (!playerPed.IsInVehicle())
            {
                ShopLocation managedSafeStore = ShopCatalog.FindSafeInRange(playerPos.X, playerPos.Y, playerPos.Z, _locations);
                if (managedSafeStore != null && _businessService.IsPlayerManaged(managedSafeStore.Id))
                {
                    ShopBusinessRecord rec = _businessService.GetRecord(managedSafeStore.Id);
                    string safeSub = rec != null
                        ? $"Brankas ${rec.SafeCash:N0} | Stok {(int)Math.Round(rec.StockPercent)}%"
                        : managedSafeStore.Name;
                    Vector3 safePos = new Vector3(managedSafeStore.SafeX, managedSafeStore.SafeY, managedSafeStore.SafeZ + 0.90f);
                    HasActivePrompt = true;
                    WorldPromptUi.TryDrawAtWorldPos(safePos, "E", "Brankas Toko", safeSub, WorldPromptTone.Primary);
                    EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                    if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                    {
                        _safeMenuUi.Open(managedSafeStore, nowMs);
                    }

                    return;
                }
            }

            // Normal shopping interaction at the cash register (or hospital pharmacy counter).
            ShopLocation nearby = ShopCatalog.FindNearestStoreWithin(
                playerPos.X,
                playerPos.Y,
                playerPos.Z,
                CashRegisterProbeRadiusMeters,
                _locations);
            if (nearby == null || !IsLocationAvailable(nearby))
            {
                return;
            }

            Vector3 counterPos = ResolveCounterPromptAnchor(nearby, nowMs, out bool hasTillProp, out Vector3 tillWorldPos);
            bool isHospital = nearby.Brand == ShopBrand.HospitalPharmacy;
            bool canHostShift = ShopShiftSession.CanStoreHostCashierShift(nearby);
            bool behindCounter = canHostShift && ShopShiftSession.IsBehindCounter(nearby, playerPos.X, playerPos.Y, playerPos.Z);
            if (!behindCounter)
            {
                if (hasTillProp)
                {
                    float dx = playerPos.X - tillWorldPos.X;
                    float dy = playerPos.Y - tillWorldPos.Y;
                    float dz = Math.Abs(playerPos.Z - tillWorldPos.Z);
                    if (dx * dx + dy * dy > CashRegisterInteractRadiusMeters * CashRegisterInteractRadiusMeters ||
                        dz > CashRegisterMaxVerticalDeltaMeters)
                    {
                        return;
                    }
                }
                else if (nearby.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) >
                         HospitalCounterInteractRadiusMeters * HospitalCounterInteractRadiusMeters)
                {
                    return;
                }
            }
            if (playerPed.IsInVehicle())
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(counterPos, string.Empty, "Turun Kendaraan", nearby.Name, WorldPromptTone.Warning);
                return;
            }

            long remCooldown = nearby.CanBeRobbed
                ? _robberyState.GetRemainingCooldownSeconds(nearby.Id, nowUnix)
                : 0;
            if (remCooldown > 0)
            {
                long mins = (remCooldown + 59) / 60;
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(counterPos, string.Empty, nearby.Name, $"Tutup ({mins} mnt)", WorldPromptTone.Warning);
                return;
            }

            HasActivePrompt = true;
            WorldPromptUi.TryDrawAtWorldPos(
                counterPos,
                "E",
                isHospital ? "Apotek" : (canHostShift ? "Kasir" : "Belanja"),
                string.Empty,
                WorldPromptTone.Primary);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
            {
                if (canHostShift)
                {
                    _registerMenuUi.Open(nearby, nowMs, _businessService.IsPlayerManaged(nearby.Id));
                }
                else
                {
                    OpenShopUi(nearby);
                }
            }
        }

        private void BeginRobbery(ShopLocation store, long nowMs)
        {
            _activeRobbery = new ActiveRobberySession(store, nowMs);
            _robberyRegisterPayoutBlocked = false;
            _lastHandsUpRefreshMs = 0;
            _wasPlayerShootingPrev = false;

            Ped clerk = GetLiveClerkPed(store.Id, out int clerkHandle);
            if (clerk != null)
            {
                EvoVNatives.TaskHandsUp(clerkHandle, 15000);
                _lastHandsUpRefreshMs = nowMs;
            }

            _logger?.Info(ModuleName, $"Store robbery started at '{store.Id}'.");
        }

        private void UpdateActiveRobbery(
            long nowMs,
            long dtMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            ShopLocation store = _activeRobbery.Store;

            // End session if player leaves the store vicinity.
            if (store.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > RobberyAbandonDistanceSq)
            {
                FinishRobberySession(nowUnix, "left-store");
                return;
            }

            Ped clerk = GetLiveClerkPed(store.Id, out int clerkHandle);
            bool clerkAlive = clerk != null && clerk.Exists() && !clerk.IsDead && !clerk.IsInjured;

            // Detect intimidation gunfire inside the store.
            bool isShooting = EvoVNatives.IsPedShooting(playerPed.Handle);
            if (isShooting && !_wasPlayerShootingPrev)
            {
                bool finishedByShot = _activeRobbery.NotifyIntimidationShot();
                if (finishedByShot)
                {
                    AwardRegisterDirtyMoney(nowUnix);
                }
            }
            _wasPlayerShootingPrev = isShooting;

            bool aiming = !playerPed.IsInVehicle()
                && IsPlayerHoldingWeapon(playerPed)
                && IsPlayerAimingAtClerkOrCounter(playerPed, store);

            // Check manual register forcing when clerk is dead/fleeing.
            bool nearCounter = store.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) <= (store.InteractRadius * store.InteractRadius);
            bool canForceRegister = !_activeRobbery.RegisterLooted
                && nearCounter
                && !playerPed.IsInVehicle()
                && (_activeRobbery.ClerkState == ClerkRobberyState.Incapacitated
                    || _activeRobbery.ClerkState == ClerkRobberyState.Fleeing);

            bool hasLockpick = _inventory.Inventory.GetTotalAmount("lockpick") > 0;
            if (canForceRegister)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                {
                    if (!hasLockpick)
                    {
                        EvoVToast.Post("~y~EvoV: Butuh Lockpick untuk membobol mesin kasir (cari dari loot gang).", false);
                        return;
                    }

                    if (!CanFitDirtyMoney(store.RegisterPayoutMax))
                    {
                        EvoVToast.Post("~y~EvoV: Tas penuh — tidak ada ruang untuk uang kotor kasir.", false);
                        return;
                    }

                    _registerMinigameUi.Open("KASIR " + store.Name, true, nowMs);
                    _pedAnimator.Maintain(playerPed, MinigameAnimKind.RegisterForce);
                    CurrentContextPrompt = string.Empty;
                    return;
                }
            }

            bool registerJustFinished = _activeRobbery.Step(
                dtMs,
                playerAimingAtClerkOrCounter: aiming,
                playerForcingRegister: false,
                playerHasLockpick: hasLockpick,
                clerkAlive: clerkAlive);

            if (registerJustFinished)
            {
                AwardRegisterDirtyMoney(nowUnix);
            }

            // Keep clerk animation aligned with state.
            if (clerkAlive && clerkHandle != 0)
            {
                if ((_activeRobbery.ClerkState == ClerkRobberyState.Intimidated
                     || _activeRobbery.ClerkState == ClerkRobberyState.Surrendered)
                    && nowMs - _lastHandsUpRefreshMs >= 6000)
                {
                    EvoVNatives.TaskHandsUp(clerkHandle, 12000);
                    _lastHandsUpRefreshMs = nowMs;
                }
                else if (_activeRobbery.ClerkState == ClerkRobberyState.Fleeing)
                {
                    EvoVNatives.FreezeEntityPosition(clerkHandle, false);
                    EvoVNatives.TaskSmartFleePed(clerkHandle, playerPed.Handle, 60f, -1);
                }
            }

            // Dispatch alarm to EvoV BOLO / police AI.
            if (_activeRobbery.ConsumeAlarmTrigger())
            {
                Vector3 storePos = new Vector3(store.CounterX, store.CounterY, store.CounterZ);
                _onReportRobberyAlarm?.Invoke(nowMs, storePos, _activeRobbery.LethalEscalation);
                _logger?.Info(
                    ModuleName,
                    $"Store alarm triggered at '{store.Id}' (Lethal={_activeRobbery.LethalEscalation}).");
            }

            // Check back-room safe interaction (Tahap 2).
            bool nearSafe = !_activeRobbery.SafeLooted
                && !playerPed.IsInVehicle()
                && store.SafeDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) <= (store.SafeInteractRadius * store.SafeInteractRadius);

            CurrentContextPrompt = string.Empty;
            HasActivePrompt = false;
            if (nearSafe)
            {
                HasActivePrompt = true;
                Vector3 safePos = new Vector3(store.SafeX, store.SafeY, store.SafeZ + 0.85f);
                bool canFitSafeLoot = CanFitDirtyMoney(store.SafePayoutMax);
                if (canFitSafeLoot)
                {
                    WorldPromptUi.TryDrawAtWorldPos(safePos, "E", "Bobol Brankas", store.Name, WorldPromptTone.Warning);
                    EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                    if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                    {
                        _activeSafeStore = store;
                        _safeDialUi.Open("BOBOL BRANKAS  |  " + store.Name, store.SafeComboCount, nowMs);
                        _pedAnimator.Maintain(playerPed, MinigameAnimKind.SafeCrack);
                        HasActivePrompt = false;
                        return;
                    }
                }
                else
                {
                    WorldPromptUi.TryDrawAtWorldPos(safePos, string.Empty, "Tas Penuh", "Brankas", WorldPromptTone.Warning);
                }
            }
            else if (canForceRegister)
            {
                HasActivePrompt = true;
                Vector3 regPos = ResolveCounterPromptAnchor(store, nowMs, out _, out _);
                if (!hasLockpick)
                {
                    WorldPromptUi.TryDrawAtWorldPos(regPos, string.Empty, "Butuh Lockpick", "Mesin Kasir", WorldPromptTone.Warning);
                }
                else if (!CanFitDirtyMoney(store.RegisterPayoutMax))
                {
                    WorldPromptUi.TryDrawAtWorldPos(regPos, string.Empty, "Tas Penuh", "Mesin Kasir", WorldPromptTone.Warning);
                }
                else
                {
                    WorldPromptUi.TryDrawAtWorldPos(regPos, "E", "Bobol Kasir", "Lockpick", WorldPromptTone.Warning);
                }
            }

            DrawRobberyStatusHud();
        }

        private Vector3 ResolveCounterPromptAnchor(
            ShopLocation store,
            long nowMs,
            out bool hasTillProp,
            out Vector3 tillWorldPos)
        {
            bool isMloPharmacy = store != null && store.Brand == ShopBrand.HospitalPharmacy && store.RequiresInteriorLoaded;
            float promptZOffset = isMloPharmacy ? 0.42f : 0.35f;
            Vector3 fallback = store == null
                ? Vector3.Zero
                : new Vector3(store.CounterX, store.CounterY, store.CounterZ + (isMloPharmacy ? promptZOffset : 0.95f));
            hasTillProp = false;
            tillWorldPos = store == null ? Vector3.Zero : new Vector3(store.CounterX, store.CounterY, store.CounterZ);
            if (store == null || (store.Brand == ShopBrand.HospitalPharmacy && !isMloPharmacy))
            {
                return fallback;
            }

            if (string.Equals(_cachedTillStoreId, store.Id, StringComparison.Ordinal) &&
                nowMs - _lastTillProbeMs < CashRegisterProbeIntervalMs)
            {
                if (_hasCachedTill)
                {
                    hasTillProp = true;
                    tillWorldPos = _cachedTillPos - new Vector3(0f, 0f, promptZOffset);
                    return _cachedTillPos;
                }

                return fallback;
            }

            _cachedTillStoreId = store.Id;
            _lastTillProbeMs = nowMs;
            _hasCachedTill = false;

            if (isMloPharmacy)
            {
                int monitorObj = EvoVNatives.GetClosestObjectOfType(
                    store.CounterX,
                    store.CounterY,
                    store.CounterZ,
                    CashRegisterProbeRadiusMeters,
                    MloPharmacyMonitorModelHash);
                if (monitorObj != 0)
                {
                    Entity monitorEnt = Entity.FromHandle(monitorObj);
                    if (monitorEnt != null && monitorEnt.Exists())
                    {
                        tillWorldPos = monitorEnt.Position;
                        _cachedTillPos = tillWorldPos + new Vector3(0f, 0f, promptZOffset);
                        _hasCachedTill = true;
                        hasTillProp = true;
                        return _cachedTillPos;
                    }
                }

                return new Vector3(store.CounterX, store.CounterY, store.CounterZ + promptZOffset);
            }

            if (_tillModelHashes == null)
            {
                _tillModelHashes = new uint[CashRegisterModelNames.Length];
                for (int i = 0; i < CashRegisterModelNames.Length; i++)
                {
                    _tillModelHashes[i] = EvoVNatives.GetHashKey(CashRegisterModelNames[i]);
                }
            }

            for (int i = 0; i < _tillModelHashes.Length; i++)
            {
                int obj = EvoVNatives.GetClosestObjectOfType(
                    store.CounterX,
                    store.CounterY,
                    store.CounterZ,
                    CashRegisterProbeRadiusMeters,
                    _tillModelHashes[i]);
                if (obj != 0)
                {
                    Entity tillEnt = Entity.FromHandle(obj);
                    if (tillEnt != null && tillEnt.Exists())
                    {
                        tillWorldPos = tillEnt.Position;
                        _cachedTillPos = tillWorldPos + new Vector3(0f, 0f, promptZOffset);
                        _hasCachedTill = true;
                        hasTillProp = true;
                        return _cachedTillPos;
                    }
                }
            }

            return fallback;
        }

        private bool CanFitDirtyMoney(int amount)
        {
            return _catalog.TryGet(ActiveRobberySession.RobberyRewardItemName, out ItemDef dirtyDef)
                && _inventory.Inventory.CanAdd(dirtyDef, amount);
        }

        private void AwardRegisterDirtyMoney(long nowUnix)
        {
            if (_activeRobbery == null)
            {
                return;
            }

            int payout = _activeRobbery.RollRegisterPayout(_rng);
            bool added = _inventory.AddItem(ActiveRobberySession.RobberyRewardItemName, payout);
            if (!added)
            {
                _robberyRegisterPayoutBlocked = true;
                EvoVToast.Post("~y~EvoV: Tas penuh — uang kotor kasir tidak muat.", false);
                _logger?.Warn(ModuleName, $"Register payout skipped at '{_activeRobbery.Store.Id}': inventory full (+${payout} dirty_money).");
                return;
            }

            _robberyRegisterPayoutBlocked = false;
            _inventory.SaveNow("store-robbery-register");
            if (_catalog.TryGet(ActiveRobberySession.RobberyRewardItemName, out ItemDef dirtyDef))
            {
                _inventory.NotifyItemToast(
                    dirtyDef,
                    ItemToastKind.Received,
                    "+RAMPOK KASIR",
                    $"${payout:N0} Uang Kotor");
            }

            _robberyState.RecordRobbery(
                _activeRobbery.Store.Id,
                nowUnix,
                safeCracked: _activeRobbery.SafeLooted,
                alarmTriggered: _activeRobbery.AlarmTriggered,
                clerkKilled: _activeRobbery.ClerkState == ClerkRobberyState.Incapacitated);
            SaveRobberyState();
            SyncBlipCooldownVisuals(nowUnix);
            _logger?.Info(ModuleName, $"Register looted at '{_activeRobbery.Store.Id}': +${payout} dirty_money.");
        }

        private void HandleRegisterMinigameFinished(
            MinigameStatus status,
            long nowMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            CloseRegisterMinigameUi(playerPed, forceCleanup: true);

            if (_activeRobbery == null)
            {
                return;
            }

            if (status == MinigameStatus.Succeeded && _activeRobbery.CompleteRegisterLoot())
            {
                AwardRegisterDirtyMoney(nowUnix);
                if (_activeRobbery.ConsumeAlarmTrigger())
                {
                    _onReportRobberyAlarm?.Invoke(nowMs, playerPos, _activeRobbery.LethalEscalation);
                }
            }
            else if (status == MinigameStatus.Failed || status == MinigameStatus.FailedTimeout)
            {
                bool timedOut = status == MinigameStatus.FailedTimeout;
                bool lockpickBroke = ActiveRobberySession.ShouldBreakLockpickOnFailure(_rng.NextDouble(), timedOut);
                if (lockpickBroke && _inventory.Inventory.TryRemoveAmount(ActiveRobberySession.LockpickItemName, 1))
                {
                    _inventory.SaveNow("lockpick-break");
                    EvoVToast.Post("~r~EvoV: Lockpick patah saat membobol kasir!", false);
                    if (_catalog.TryGet(ActiveRobberySession.LockpickItemName, out ItemDef lockpickDef))
                    {
                        _inventory.NotifyItemToast(lockpickDef, ItemToastKind.Dropped, "LOCKPICK PATAH", "-1 Lockpick");
                    }
                }
                else
                {
                    EvoVToast.Post("~y~EvoV: Gagal membobol kasir — lockpick masih utuh.", false);
                }

                _onReportRobberyAlarm?.Invoke(nowMs, playerPos, _activeRobbery.LethalEscalation);
                _logger?.Info(ModuleName, $"Register forcing minigame failed at '{_activeRobbery.Store.Id}' ({status}, lockpickBroke={lockpickBroke}).");
            }
        }

        private void HandleSafeDialFinished(
            MinigameStatus status,
            long nowMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            ShopLocation store = _activeSafeStore;
            CloseSafeDialUi(playerPed, forceCleanup: true);

            if (store == null)
            {
                return;
            }

            if (status == MinigameStatus.Succeeded && _activeRobbery != null && !_activeRobbery.SafeLooted)
            {
                int payout = _activeRobbery.RollSafePayout(_rng);
                bool added = _inventory.AddItem(ActiveRobberySession.RobberyRewardItemName, payout);
                if (!added)
                {
                    EvoVToast.Post("~y~EvoV: Tas penuh — uang kotor brankas tidak muat.", false);
                    _logger?.Warn(ModuleName, $"Safe payout skipped at '{store.Id}': inventory full (+${payout} dirty_money).");
                    return;
                }

                _activeRobbery.MarkSafeLooted();
                _inventory.SaveNow("store-robbery-safe");
                if (_catalog.TryGet(ActiveRobberySession.RobberyRewardItemName, out ItemDef dirtyDef))
                {
                    _inventory.NotifyItemToast(
                        dirtyDef,
                        ItemToastKind.Received,
                        "+BRANKAS",
                        $"${payout:N0} Uang Kotor");
                }

                _robberyState.RecordRobbery(
                    store.Id,
                    nowUnix,
                    safeCracked: true,
                    alarmTriggered: true,
                    clerkKilled: _activeRobbery.ClerkState == ClerkRobberyState.Incapacitated);
                SaveRobberyState();
                SyncBlipCooldownVisuals(nowUnix);

                if (_activeRobbery.ConsumeAlarmTrigger())
                {
                    _onReportRobberyAlarm?.Invoke(nowMs, playerPos, _activeRobbery.LethalEscalation);
                }

                _logger?.Info(ModuleName, $"Safe cracked at '{store.Id}': +${payout} dirty_money.");
            }
            else if (status == MinigameStatus.FailedTimeout || status == MinigameStatus.Failed)
            {
                // Failed safe attempt still alerts police.
                _onReportRobberyAlarm?.Invoke(nowMs, playerPos, false);
            }
        }

        private void FinishRobberySession(long nowUnix, string reason)
        {
            if (_activeRobbery == null)
            {
                return;
            }

            if ((_activeRobbery.RegisterLooted && !_robberyRegisterPayoutBlocked) || _activeRobbery.SafeLooted || _activeRobbery.AlarmTriggered)
            {
                _robberyState.RecordRobbery(
                    _activeRobbery.Store.Id,
                    nowUnix,
                    safeCracked: _activeRobbery.SafeLooted,
                    alarmTriggered: _activeRobbery.AlarmTriggered,
                    clerkKilled: _activeRobbery.ClerkState == ClerkRobberyState.Incapacitated);
                SaveRobberyState();
                SyncBlipCooldownVisuals(nowUnix);
            }
            _robberyRegisterPayoutBlocked = false;

            _logger?.Debug(ModuleName, $"Ended robbery session at '{_activeRobbery.Store.Id}' (reason={reason}).");
            _activeRobbery = null;
            CurrentContextPrompt = string.Empty;
        }

        private void DrawRobberyStatusHud()
        {
            if (_activeRobbery == null)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float boxW = 390f;
            const float boxH = 62f;
            float x = (screenW - boxW) * 0.5f;
            const float y = 900f;

            _robberyHud.DrawRect(x, y, boxW, boxH, InventoryPalette.Bg);
            Color border = _activeRobbery.AlarmTriggered ? InventoryPalette.Warning : InventoryPalette.Accent;
            _robberyHud.DrawOutline(x, y, boxW, boxH, 1.5f, border);

            string title;
            if (!_activeRobbery.RegisterLooted)
            {
                int pct = (int)Math.Round(_activeRobbery.RegisterProgress * 100f);
                title = _activeRobbery.ClerkState == ClerkRobberyState.Intimidated
                    ? $"PERAMPOKAN KASIR — {pct}%"
                    : $"BONGKAR KASIR — {pct}%";
            }
            else if (!_activeRobbery.SafeLooted)
            {
                title = "KASIR KOSONG — CEK BRANKAS BELAKANG";
            }
            else
            {
                title = "PERAMPOKAN SELESAI — SEGERA KABUR!";
            }

            _robberyHud.DrawText(title, x + 14f, y + 8f, 0.30f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            string alarmBadge = _activeRobbery.AlarmTriggered ? "ALARM AKTIF" : "SENYAP";
            Color alarmColor = _activeRobbery.AlarmTriggered ? InventoryPalette.Warning : InventoryPalette.Success;
            _robberyHud.DrawText(alarmBadge, x + boxW - 14f, y + 8f, 0.26f, alarmColor, Alignment.Right, Font.ChaletLondon);

            // Progress bar.
            float barX = x + 14f;
            float barY = y + 38f;
            float barW = boxW - 28f;
            const float barH = 12f;
            _robberyHud.DrawRect(barX, barY, barW, barH, InventoryPalette.BgSolid);
            float fill = _activeRobbery.RegisterLooted ? 1f : _activeRobbery.RegisterProgress;
            _robberyHud.DrawRect(barX, barY, barW * fill, barH, _activeRobbery.RegisterLooted ? InventoryPalette.Success : InventoryPalette.Accent);
            _robberyHud.DrawOutline(barX, barY, barW, barH, 1f, InventoryPalette.OutlineVariant);
        }

        private bool IsPlayerAimingAtClerkOrCounter(Ped playerPed, ShopLocation store)
        {
            int playerId = EvoVNatives.GetPlayerId();
            if (!EvoVNatives.IsPlayerFreeAiming(playerId))
            {
                return false;
            }

            if (_clerkHandles.TryGetValue(store.Id, out int clerkHandle) && clerkHandle != 0)
            {
                if (EvoVNatives.TryGetEntityPlayerIsFreeAimingAt(playerId, out int aimedHandle) && aimedHandle == clerkHandle)
                {
                    return true;
                }
            }

            // Fallback: player is aiming a weapon inside the store close to the counter.
            Vector3 pos = playerPed.Position;
            return store.DistanceSquaredTo(pos.X, pos.Y, pos.Z) <= (5.5f * 5.5f);
        }

        private static bool IsPlayerHoldingWeapon(Ped playerPed)
        {
            Weapon cur = playerPed.Weapons?.Current;
            return cur != null && cur.Hash != WeaponHash.Unarmed;
        }

        private Ped GetLiveClerkPed(string storeId, out int handle)
        {
            handle = 0;
            if (string.IsNullOrEmpty(storeId) || !_clerkHandles.TryGetValue(storeId, out handle) || handle == 0)
            {
                return null;
            }

            Ped ped = Entity.FromHandle(handle) as Ped;
            return ped != null && ped.Exists() ? ped : null;
        }


        private void CloseSafeDialUi(Ped playerPed = null, bool forceCleanup = false)
        {
            if (!forceCleanup && !_safeDialUi.IsActive && _activeSafeStore == null && _pedAnimator.ActiveKind != MinigameAnimKind.SafeCrack)
            {
                return;
            }

            _safeDialUi.Cancel();
            _activeSafeStore = null;
            _pedAnimator.Stop(playerPed ?? Game.Player?.Character);
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
        }

        private void CloseRegisterMinigameUi(Ped playerPed = null, bool forceCleanup = false)
        {
            if (!forceCleanup && !_registerMinigameUi.IsActive && _pedAnimator.ActiveKind != MinigameAnimKind.RegisterForce)
            {
                return;
            }

            _registerMinigameUi.Cancel();
            _pedAnimator.Stop(playerPed ?? Game.Player?.Character);
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
        }


        private void SaveRobberyState()
        {
            if (_robberyStore == null || string.IsNullOrWhiteSpace(_boundProfileId))
            {
                return;
            }

            try
            {
                _robberyStore.Save(_boundProfileId, _robberyState);
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Failed saving store robbery cooldown state.", ex);
            }
        }

    }
}
