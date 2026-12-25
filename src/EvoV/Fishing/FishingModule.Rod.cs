using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Persistence;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Fishing
{
    public sealed partial class FishingModule
    {
        private bool IsFishingRodSlotEquipped(int slot)
        {
            return _rodEquipped && slot >= 0 && slot == _equippedRodSlot;
        }

        private bool CanReplaceContainerWithRewards(string containerName, params (string DefName, int Amount)[] rewards)
        {
            InventoryData real = _inventory.Inventory;
            var scratch = new InventoryData();
            for (int i = 0; i < real.Items.Count; i++)
            {
                InventoryItem src = real.Items[i];
                if (src == null)
                {
                    continue;
                }

                scratch.Items.Add(new InventoryItem
                {
                    DefName = src.DefName,
                    Slot = src.Slot,
                    Amount = src.Amount,
                    Serial = src.Serial,
                    Ammo = src.Ammo
                });
            }

            if (!scratch.TryRemoveAmount(containerName, 1))
            {
                return false;
            }

            for (int i = 0; i < rewards.Length; i++)
            {
                if (!_catalog.TryGet(rewards[i].DefName, out ItemDef rewardDef) ||
                    !scratch.AddItem(rewardDef, rewards[i].Amount))
                {
                    return false;
                }
            }

            return true;
        }

        private bool HandleCustomItemUse(int slot, InventoryItem item, ItemDef def)
        {
            if (item == null || def == null)
            {
                return false;
            }

            // 1. Selecting active bait manually from Inventory / Hotbar.
            if (FishingUpgradeCatalog.TryParseBaitItem(def.Name, out FishingBaitKind pickedBait))
            {
                _selectedBait = pickedBait;
                MinigameAudio.PlayDialClick();
                _inventory.NotifyItemToast(def, ItemToastKind.Equipped, "UMPAN AKTIF");
                return true;
            }

            // 2. Opening a Sunken Chest for cash + bonus premium bait (high-variance gamble vs $720 fence sell).
            if (string.Equals(def.Name, FishingCatalog.ItemSunkenChest, StringComparison.OrdinalIgnoreCase))
            {
                int cashReward = _rng.Next(250, 751);
                string bonusBaitItem = _rng.Next(2) == 0
                    ? FishingUpgradeCatalog.ItemBaitGlow
                    : FishingUpgradeCatalog.ItemBaitChum;
                int bonusBaitQty = _rng.Next(1, 4);
                if (!CanReplaceContainerWithRewards(
                    FishingCatalog.ItemSunkenChest,
                    (ItemDef.NameCash, cashReward),
                    (bonusBaitItem, bonusBaitQty)))
                {
                    ShowBanner($"Tas penuh — tidak cukup ruang untuk membuka {def.Label}.", isWarning: true, _lastNowMs);
                    return true;
                }

                if (_inventory.Inventory.TryRemoveAmount(FishingCatalog.ItemSunkenChest, 1))
                {
                    _inventory.ApplyCashDelta(cashReward, "fishing-sunken-chest");
                    _inventory.AddItem(bonusBaitItem, bonusBaitQty);
                    _inventory.SaveNow("fishing-open-chest");
                    MinigameAudio.PlayUnlockSuccess();

                    string baitLabel = _catalog.TryGet(bonusBaitItem, out ItemDef baitDef) ? baitDef.Label : bonusBaitItem;
                    ShowBanner($"Sunken Chest dibuka: +${cashReward:N0} & {bonusBaitQty}x {baitLabel}!", isWarning: false, _lastNowMs);
                    _inventory.NotifyItemToast(def, ItemToastKind.Used, "DIBUKA", $"+${cashReward:N0} & {bonusBaitQty}x {baitLabel}");
                }

                return true;
            }

            // 2b. Opening a Message in a Bottle for cash + fishing tip (gamble vs $40 market sell).
            if (string.Equals(def.Name, FishingCatalog.ItemMessageBottle, StringComparison.OrdinalIgnoreCase))
            {
                int cashReward = _rng.Next(25, 76);
                if (!CanReplaceContainerWithRewards(
                    FishingCatalog.ItemMessageBottle,
                    (ItemDef.NameCash, cashReward)))
                {
                    ShowBanner($"Tas penuh — tidak cukup ruang untuk membuka {def.Label}.", isWarning: true, _lastNowMs);
                    return true;
                }

                if (_inventory.Inventory.TryRemoveAmount(FishingCatalog.ItemMessageBottle, 1))
                {
                    _inventory.ApplyCashDelta(cashReward, "fishing-message-bottle");
                    _inventory.SaveNow("fishing-open-bottle");
                    MinigameAudio.PlayUnlockSuccess();

                    string[] tips =
                    {
                        "Tip: Ikan lebih cepat menyambar saat Subuh (05-07) & Senja (17-19).",
                        "Tip: Gunakan Glow Jig di Laut Dalam & Malam Hari untuk Marlin & Swordfish.",
                        "Tip: Hujan meningkatkan peluang ikan Trophy (+40% harga jual).",
                        "Tip: Ikuti blip emas Hotspot Mancing untuk peluang ikan langka tinggi."
                    };
                    string tip = tips[_rng.Next(tips.Length)];
                    ShowBanner($"Botol dibuka (+${cashReward:N0}) — {tip}", isWarning: false, _lastNowMs);
                    _inventory.NotifyItemToast(def, ItemToastKind.Used, "DIBUKA", $"+${cashReward:N0}");
                }

                return true;
            }

            // 2c. Opening a Smuggler's Waterproof Case for Dirty Money + contraband utility (gamble vs $1,100 fence sell).
            if (string.Equals(def.Name, FishingCatalog.ItemSmugglerCase, StringComparison.OrdinalIgnoreCase))
            {
                int dirtyReward = _rng.Next(550, 1151);
                bool giveLockpick = _rng.Next(2) == 0;
                string bonusItem = giveLockpick ? "lockpick" : FishingUpgradeCatalog.ItemBaitChum;
                int bonusQty = giveLockpick ? _rng.Next(1, 3) : _rng.Next(2, 5);
                if (!CanReplaceContainerWithRewards(
                    FishingCatalog.ItemSmugglerCase,
                    (FishingCatalog.ItemDirtyMoney, dirtyReward),
                    (bonusItem, bonusQty)))
                {
                    ShowBanner($"Tas penuh — tidak cukup ruang untuk membuka {def.Label}.", isWarning: true, _lastNowMs);
                    return true;
                }

                if (_inventory.Inventory.TryRemoveAmount(FishingCatalog.ItemSmugglerCase, 1))
                {
                    _inventory.AddItem(FishingCatalog.ItemDirtyMoney, dirtyReward);
                    _inventory.AddItem(bonusItem, bonusQty);
                    _inventory.SaveNow("fishing-open-smuggler-case");
                    MinigameAudio.PlayUnlockSuccess();

                    string bonusLabel = _catalog.TryGet(bonusItem, out ItemDef bDef) ? bDef.Label : bonusItem;
                    ShowBanner($"Smuggler Case dibuka: +${dirtyReward:N0} Dirty Money & {bonusQty}x {bonusLabel}!", isWarning: true, _lastNowMs);
                    _inventory.NotifyItemToast(def, ItemToastKind.Used, "DIBUKA", $"+${dirtyReward:N0} Dirty & {bonusQty}x {bonusLabel}");
                }

                return true;
            }

            // 3. Equipping / holstering the Fishing Rod.
            if (!string.Equals(def.Name, FishingCatalog.ItemFishingRod, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            if (_rodEquipped)
            {
                HolsterFishingRod(ped, notify: true);
                return true;
            }

            if (ped.IsDead || ped.IsRagdoll || ped.IsInVehicle() || ped.IsSwimming || ped.IsSwimmingUnderWater)
            {
                return false;
            }

            _inventory.HolsterActiveWeapon();
            ped.Weapons.Select(WeaponHash.Unarmed, true);

            _rodEquipped = true;
            _equippedRodSlot = slot;
            _pendingRodSpawn = true;
            _rodModel = new Model(FishingRodPropModel);
            _rodModel.Request();
            EvoVNatives.RequestAnimDict(FishingCarryAnimDict);
            _inventory.NotifyItemToast(def, ItemToastKind.Equipped, "DILENGKAPI");
            return true;
        }

        private void UpdateEquippedRodState(Ped playerPed)
        {
            if (!_rodEquipped)
            {
                if (_rodPropHandle != 0)
                {
                    DeleteRodProp();
                }

                if (_carryAnimActive)
                {
                    StopCarryAnim(playerPed);
                }

                return;
            }

            // Auto-holster if player enters unsafe state, equips a weapon, or no longer owns a rod.
            bool unsafeState = playerPed == null || !playerPed.Exists() || playerPed.IsDead || playerPed.IsRagdoll
                || playerPed.IsInVehicle() || playerPed.IsSwimming || playerPed.IsSwimmingUnderWater;
            bool drewWeapon = !unsafeState && (_inventory.EquippedWeaponSlot >= 0 || playerPed.Weapons.Current.Hash != WeaponHash.Unarmed);

            int syncedSlot = FindSyncedRodSlot();
            if (unsafeState || drewWeapon || syncedSlot < 0)
            {
                HolsterFishingRod(playerPed, notify: false);
                return;
            }

            _equippedRodSlot = syncedSlot;

            // Non-blocking prop spawn & attach to left hand bone (PH_L_Hand = 60309).
            bool propAlive = _rodPropHandle != 0 && EvoVNatives.DoesEntityExist(_rodPropHandle);
            if (_pendingRodSpawn && !propAlive)
            {
                if (_rodModel.IsValid && _rodModel.IsLoaded)
                {
                    int handle = EvoVNatives.CreateObject(_rodModel.Hash, playerPed.Position);
                    if (handle != 0 && EvoVNatives.DoesEntityExist(handle))
                    {
                        EvoVNatives.SetEntityCollision(handle, false, false);
                        _rodPropHandle = handle;
                        AttachRodProp(playerPed);
                    }

                    _rodModel.MarkAsNoLongerNeeded();
                    _pendingRodSpawn = false;
                }
            }
            else if (propAlive && !EvoVNatives.IsEntityAttachedToEntity(_rodPropHandle, playerPed.Handle))
            {
                AttachRodProp(playerPed);
            }

            // Keep upper-body rod-carrying pose active while walking/standing idle so the rod points
            // cleanly forward in front of the player instead of hanging backward through the leg.
            bool isActivelyFishing = _scenarioStarted || _session.IsActive || _tensionRingUi.IsActive;
            if (!isActivelyFishing)
            {
                UpdateCarryAnim(playerPed);
            }
            else if (_carryAnimActive)
            {
                StopCarryAnim(playerPed);
            }

            // Suppress accidental melee punches while holding the fishing rod on foot.
            if (!_session.IsActive && !_tensionRingUi.IsActive && !_inventory.IsOpen)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack2, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttack1, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttack2, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackLight, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackHeavy, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackAlternate, true);
            }
        }

        private int FindSyncedRodSlot()
        {
            if (_equippedRodSlot >= 0)
            {
                InventoryItem cur = _inventory.Inventory.GetSlot(_equippedRodSlot);
                if (cur != null && string.Equals(cur.DefName, FishingCatalog.ItemFishingRod, StringComparison.OrdinalIgnoreCase))
                {
                    return _equippedRodSlot;
                }
            }

            for (int i = 0; i < InventoryData.MaxSlots; i++)
            {
                InventoryItem item = _inventory.Inventory.GetSlot(i);
                if (item != null && string.Equals(item.DefName, FishingCatalog.ItemFishingRod, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private void HolsterFishingRod(Ped playerPed, bool notify)
        {
            bool wasEquipped = _rodEquipped;
            if (_session.IsActive || _tensionRingUi.IsActive)
            {
                CancelSession(playerPed, clearBanner: false);
            }
            else if (_scenarioStarted)
            {
                StopFishingScenario(playerPed);
            }

            StopCarryAnim(playerPed);
            DeleteRodProp();
            _rodEquipped = false;
            _equippedRodSlot = -1;
            _pendingRodSpawn = false;

            if (wasEquipped && notify && _catalog.TryGet(FishingCatalog.ItemFishingRod, out ItemDef def))
            {
                _inventory.NotifyItemToast(def, ItemToastKind.Holstered, "DISIMPAN");
            }
        }

        private void AttachRodProp(Ped playerPed)
        {
            if (_rodPropHandle == 0 || playerPed == null || !playerPed.Exists())
            {
                return;
            }

            int boneIndex = EvoVNatives.GetPedBoneIndex(playerPed.Handle, LeftHandBoneId);
            EvoVNatives.AttachEntityToEntity(
                _rodPropHandle,
                playerPed.Handle,
                boneIndex,
                Vector3.Zero,
                Vector3.Zero,
                useBasicAttachIfPed: false,
                attachOffsetIsRelative: true);
        }

        private void UpdateCarryAnim(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (!EvoVNatives.HasAnimDictLoaded(FishingCarryAnimDict))
            {
                EvoVNatives.RequestAnimDict(FishingCarryAnimDict);
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(playerPed.Handle, FishingCarryAnimDict, FishingCarryAnimName, 3))
            {
                EvoVNatives.TaskPlayAnim(
                    playerPed.Handle,
                    FishingCarryAnimDict,
                    FishingCarryAnimName,
                    4f,
                    -4f,
                    -1,
                    CarryAnimFlags);
            }

            _carryAnimActive = true;
        }

        private void StopCarryAnim(Ped playerPed)
        {
            if (!_carryAnimActive)
            {
                return;
            }

            _carryAnimActive = false;
            if (playerPed != null && playerPed.Exists())
            {
                EvoVNatives.ClearPedSecondaryTask(playerPed.Handle);
            }
        }

        private void DeleteRodProp()
        {
            if (_rodPropHandle != 0)
            {
                if (EvoVNatives.DoesEntityExist(_rodPropHandle))
                {
                    EvoVNatives.DetachEntity(_rodPropHandle, keepVelocity: false, enableCollision: false);
                    EvoVNatives.DeleteEntity(_rodPropHandle);
                }

                _rodPropHandle = 0;
            }
        }

        private void StartFishingScenario(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            StopCarryAnim(playerPed);
            EvoVNatives.RequestAnimDict(FishingAnimDict);
            _scenarioStarted = true;
            UpdateFishingAnim(playerPed);
        }

        private void UpdateFishingAnim(Ped playerPed)
        {
            if (!_scenarioStarted || playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (!EvoVNatives.HasAnimDictLoaded(FishingAnimDict))
            {
                EvoVNatives.RequestAnimDict(FishingAnimDict);
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(playerPed.Handle, FishingAnimDict, FishingAnimName, 3))
            {
                // Flag 1 = loop full-body standing fishing pose while keeping the single persistent rod prop attached.
                EvoVNatives.TaskPlayAnim(playerPed.Handle, FishingAnimDict, FishingAnimName, 4f, -4f, -1, 1);
            }
        }

        private void StopFishingScenario(Ped playerPed)
        {
            if (!_scenarioStarted)
            {
                return;
            }

            _scenarioStarted = false;
            if (playerPed != null && playerPed.Exists())
            {
                EvoVNatives.ClearPedTasks(playerPed.Handle);
            }
        }

        private void CancelSession(Ped playerPed, bool clearBanner)
        {
            if (_session.IsActive || _tensionRingUi.IsActive)
            {
                ArmJumpSuppress(_lastNowMs);
            }

            _tensionRingUi.Cancel();
            _session.Reset();
            _biteStartedAtMs = 0;
            StopFishingScenario(playerPed);
            if (clearBanner)
            {
                _bannerText = string.Empty;
                _bannerUntilMs = 0;
            }
        }

        private void ArmJumpSuppress(long nowMs)
        {
            _suppressJumpUntilRelease = true;
            _jumpSuppressUntilMs = Math.Max(_jumpSuppressUntilMs, nowMs + JumpSuppressGraceMs);
        }

        private void UpdateJumpSuppression(long nowMs)
        {
            // Option 1: Lock Jump after any fishing session ends until SPACE is released + grace window.
            if (_suppressJumpUntilRelease || nowMs < _jumpSuppressUntilMs)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Jump, true);
                if (_suppressJumpUntilRelease && !EvoVNatives.IsDisabledControlPressed(PlayerControlGroup, (int)Control.Jump))
                {
                    _suppressJumpUntilRelease = false;
                    _jumpSuppressUntilMs = Math.Max(_jumpSuppressUntilMs, nowMs + JumpSuppressGraceMs);
                }
            }

            // Option 2: Safe-edge lock — disable Jump while holding Fishing Rod near water so SPACE never plunges player in.
            if (_rodEquipped && _cachedNearWater && !_inventory.IsOpen && !_shopUi.IsOpen)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Jump, true);
            }
        }

    }
}
