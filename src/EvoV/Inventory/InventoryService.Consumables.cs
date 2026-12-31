using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.UI;

namespace EvoV.Inventory
{
    public sealed partial class InventoryService
    {
        /// <summary>Minimum delay in ms between consecutive consumable uses.</summary>
        private const int ConsumableCooldownMs = 1000;

        private readonly ConsumableCooldown _consumableCooldown = new ConsumableCooldown(ConsumableCooldownMs);

        private bool ApplyConsumable(int slot, ItemDef def)
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists() || ped.IsDead || Game.Player.IsDead || ped.IsRagdoll)
            {
                return false;
            }

            if (_activeAction.IsActive)
            {
                return false;
            }

            long nowUtcTicks = DateTime.UtcNow.Ticks;
            if (!_consumableCooldown.TryBegin(nowUtcTicks))
            {
                _logger?.Info(ComponentName, $"Consumable use blocked by cooldown: {def.Name}.");
                return false;
            }

            ItemActionSpec spec = ItemActionSpec.ResolveConsumable(def);
            bool startedFromInventoryUi = _isOpen;
            if (startedFromInventoryUi)
            {
                Close();
            }

            long startMs = _nowMs > 0 ? _nowMs : 1;
            _activeAction.Begin(slot, def, spec, startMs, requireAttackRelease: startedFromInventoryUi);
            StartItemActionAnim(ped, spec);
            _logger?.Debug(ComponentName, $"Started consumable action '{def.Name}' ({spec.Category}, {spec.DurationMs} ms).");
            return true;
        }

        private void UpdateActiveConsumableAction(long nowMs)
        {
            if (!_activeAction.IsActive)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            bool pedExists = ped != null && ped.Exists();
            bool deadOrRagdoll = !pedExists || ped.IsDead || (Game.Player != null && Game.Player.IsDead) || ped.IsRagdoll;

            InventoryItem slotItem = _inventory.GetSlot(_activeAction.Slot);
            bool slotStillHasItem = slotItem != null &&
                                    slotItem.Amount > 0 &&
                                    string.Equals(slotItem.DefName, _activeAction.DefName, StringComparison.OrdinalIgnoreCase);

            bool attackingOrAiming =
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Attack) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Attack2) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Aim) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.MeleeAttackLight) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.MeleeAttackHeavy) ||
                (pedExists && (EvoVNatives.IsPedShooting(ped.Handle) || ped.IsPerformingMeleeAction));

            bool sprintingOrJumping =
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Sprint) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Jump);

            bool blocked = (_isBlocked != null && _isBlocked()) ||
                           (_isExternalHudBlocked != null && _isExternalHudBlocked()) ||
                           (_isExternalProgressActive != null && _isExternalProgressActive());

            ItemActionSpec spec = _activeAction.Spec;
            int slot = _activeAction.Slot;
            string defName = _activeAction.DefName;
            string label = _activeAction.Label;
            string iconName = _activeAction.IconName;
            string itemType = _activeAction.ItemType;

            ItemActionTickResult result = _activeAction.Tick(
                nowMs,
                slotStillHasItem,
                deadOrRagdoll,
                attackingOrAiming,
                sprintingOrJumping,
                blocked);

            if (result == ItemActionTickResult.Cancelled)
            {
                StopItemActionAnim(ped, spec);
                _toasts.Push(nowMs, defName, label, iconName, itemType, ItemToastKind.Cancelled, "DIBATALKAN");
                _logger?.Debug(ComponentName, $"Consumable action '{defName}' cancelled.");
                return;
            }

            if (result == ItemActionTickResult.Completed)
            {
                _activeAction.Cancel();
                StopItemActionAnim(ped, spec);
                CompleteConsumableAction(ped, slot, defName, nowMs);
                return;
            }

            if (result == ItemActionTickResult.InProgress)
            {
                MaintainItemActionAnim(ped, spec);
            }
        }

        private void CompleteConsumableAction(Ped ped, int slot, string defName, long nowMs)
        {
            if (ped == null || !ped.Exists() || ped.IsDead)
            {
                return;
            }

            InventoryItem item = _inventory.GetSlot(slot);
            if (item == null || item.Amount <= 0 ||
                !string.Equals(item.DefName, defName, StringComparison.OrdinalIgnoreCase) ||
                !_catalog.TryGet(defName, out ItemDef def))
            {
                return;
            }

            try
            {
                if (def.HealAmount > 0)
                {
                    ped.Health = Math.Min(ped.MaxHealth, ped.Health + def.HealAmount);
                }

                if (def.ArmorAmount > 0)
                {
                    int maxArmor = (Game.Player != null && Game.Player.MaxArmor > 0) ? Game.Player.MaxArmor : 100;
                    ped.Armor = Math.Min(maxArmor, ped.Armor + def.ArmorAmount);
                }

                CharacterProfile activeProfile = _survivalState?.ActiveProfile;
                if (activeProfile != null && (def.HungerAmount != 0 || def.ThirstAmount != 0 || def.EnergyAmount != 0))
                {
                    SurvivalNeedsEvaluator.ApplyConsumable(activeProfile, def.HungerAmount, def.ThirstAmount, def.EnergyAmount);
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Consumable completion failed for {def.Name}.", ex);
                return;
            }

            _inventory.RemoveFromSlot(slot, 1);
            SaveNow("use-consumable");
            string effect = ItemActionSpec.FormatConsumableEffect(def);
            _toasts.Push(nowMs, def.Name, def.Label, def.IconName, def.Type, ItemToastKind.Used, "DIGUNAKAN", effect);
            _logger?.Info(ComponentName, $"Used {def.Label} (remaining: {Math.Max(0, _inventory.GetSlot(slot)?.Amount ?? 0)}).");
        }

        private void UpdateReloadHud(long nowMs)
        {
            Ped ped = Game.Player?.Character;
            if (!_equipped.HasEquippedWeapon || ped == null || !ped.Exists() || ped.IsDead || _activeAction.IsActive)
            {
                _reloadHudActive = false;
                _reloadWeaponDef = null;
                return;
            }

            bool isReloading = EvoVNatives.IsPedReloading(ped.Handle);
            if (isReloading)
            {
                if (!_reloadHudActive)
                {
                    _reloadHudActive = true;
                    _reloadStartedAtMs = nowMs;
                    InventoryItem eqItem = _inventory.GetSlot(_equipped.EquippedSlot);
                    _reloadWeaponDef = eqItem != null && _catalog.TryGet(eqItem.DefName, out ItemDef wDef) ? wDef : null;
                    _reloadDurationMs = ItemActionSpec.ResolveReloadDurationMs(_reloadWeaponDef);
                }
            }
            else if (_reloadHudActive)
            {
                _reloadHudActive = false;
                _reloadWeaponDef = null;
            }
        }

        public IReadOnlyList<EvoV.Overlay.OverlayItemToast> BuildOverlayFeedback(
            long nowMs,
            out EvoV.Overlay.OverlayActionProgress actionProgress,
            out float hotbarPeekAlpha,
            out IReadOnlyList<EvoV.Overlay.OverlayHotbarPeekSlot> hotbarPeekSlots)
        {
            actionProgress = default;
            hotbarPeekAlpha = 0f;
            hotbarPeekSlots = null;

            bool suppressAll = (_isBlocked != null && _isBlocked()) ||
                               (_isExternalHudBlocked != null && _isExternalHudBlocked());
            bool suppressProgress = _isExternalProgressActive != null && _isExternalProgressActive();

            _toasts.Prune(nowMs);
            if (suppressAll)
            {
                return null;
            }

            // 1. Timed action / reload progress bar
            if (!suppressProgress)
            {
                if (_activeAction.IsActive)
                {
                    ItemDef progressDef = null;
                    _catalog.TryGet(_activeAction.DefName, out progressDef);
                    string icon = progressDef != null && !string.IsNullOrWhiteSpace(progressDef.IconName)
                        ? progressDef.IconName
                        : _activeAction.DefName;
                    actionProgress = new EvoV.Overlay.OverlayActionProgress(
                        active: true,
                        label: _activeAction.Spec.ProgressLabel,
                        icon: icon,
                        progress: _activeAction.Progress,
                        durationMs: (int)Math.Min(int.MaxValue, Math.Max(0L, _activeAction.DurationMs)));
                }
                else if (_reloadHudActive)
                {
                    string wLabel = _reloadWeaponDef != null && !string.IsNullOrWhiteSpace(_reloadWeaponDef.Label)
                        ? _reloadWeaponDef.Label
                        : "Weapon";
                    string wIcon = _reloadWeaponDef != null && !string.IsNullOrWhiteSpace(_reloadWeaponDef.IconName)
                        ? _reloadWeaponDef.IconName
                        : (_reloadWeaponDef?.Name ?? string.Empty);
                    long elapsed = nowMs >= _reloadStartedAtMs ? nowMs - _reloadStartedAtMs : 0L;
                    float val = Math.Max(0f, Math.Min(1f, (float)elapsed / Math.Max(1L, _reloadDurationMs)));
                    actionProgress = new EvoV.Overlay.OverlayActionProgress(
                        active: true,
                        label: $"Reloading {wLabel}...",
                        icon: wIcon,
                        progress: val,
                        durationMs: (int)Math.Min(int.MaxValue, Math.Max(0L, _reloadDurationMs)));
                }
            }

            // 2. Tab hotbar peek strip (slots 1..5)
            if (_hotbarPeek.IsVisible(nowMs) && _inventory != null && _catalog != null)
            {
                float peekAlpha = _hotbarPeek.ComputeAlpha(nowMs);
                if (peekAlpha > 0.01f)
                {
                    hotbarPeekAlpha = peekAlpha;
                    var slots = new List<EvoV.Overlay.OverlayHotbarPeekSlot>(HotbarSize);
                    int occupied = 0;
                    int maxSlots = _inventory.EffectiveMaxSlots;
                    var foundSlots = new int[HotbarSize];
                    for (int k = 0; k < HotbarSize; k++) foundSlots[k] = -1;

                    for (int slot = 0; slot < maxSlots && occupied < HotbarSize; slot++)
                    {
                        if (_inventory.GetSlot(slot) != null)
                        {
                            foundSlots[occupied++] = slot;
                        }
                    }

                    for (int i = 0; i < HotbarSize; i++)
                    {
                        int invSlot = foundSlots[i];
                        InventoryItem item = invSlot >= 0 ? _inventory.GetSlot(invSlot) : null;
                        ItemDef def = null;
                        bool hasItem = item != null && _catalog.TryGet(item.DefName, out def);
                        if (hasItem && def != null)
                        {
                            string icon = !string.IsNullOrWhiteSpace(def.IconName) ? def.IconName : item.DefName;
                            string label = !string.IsNullOrWhiteSpace(def.Label) ? def.Label : item.DefName;
                            string badge = def.IsWeaponType
                                ? (item.Ammo > 0 ? item.Ammo.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty)
                                : InventoryPalette.FormatCellBadge(def, item.Amount);
                            bool isEquipped = invSlot == _equipped.EquippedSlot;
                            slots.Add(new EvoV.Overlay.OverlayHotbarPeekSlot(
                                key: i + 1,
                                defName: item.DefName,
                                label: label,
                                icon: icon,
                                badge: badge,
                                isMoney: def.IsMoneyItem,
                                isEquipped: isEquipped));
                        }
                        else
                        {
                            slots.Add(new EvoV.Overlay.OverlayHotbarPeekSlot(
                                key: i + 1,
                                defName: string.Empty,
                                label: string.Empty,
                                icon: string.Empty,
                                badge: string.Empty,
                                isMoney: false,
                                isEquipped: false));
                        }
                    }

                    hotbarPeekSlots = slots;
                }
            }

            // 3. Instant item toasts
            if (_toasts.Entries.Count == 0)
            {
                return null;
            }

            var list = new List<EvoV.Overlay.OverlayItemToast>(_toasts.Entries.Count);
            for (int i = 0; i < _toasts.Entries.Count; i++)
            {
                ItemToastEntry entry = _toasts.Entries[i];
                float alpha = ItemToastQueue.ComputeAlpha(entry, nowMs);
                if (alpha <= 0.01f)
                {
                    continue;
                }

                string icon = !string.IsNullOrWhiteSpace(entry.IconName) ? entry.IconName : entry.DefName;
                string kindStr = MapItemToastKind(entry.Kind);
                string id = string.Concat(entry.CreatedAtMs.ToString(System.Globalization.CultureInfo.InvariantCulture), "_", entry.DefName, "_", kindStr);

                list.Add(new EvoV.Overlay.OverlayItemToast(
                    id: id,
                    defName: entry.DefName,
                    label: entry.Label,
                    icon: icon,
                    kind: kindStr,
                    actionBadge: entry.ActionBadge,
                    detailText: entry.DetailText,
                    count: entry.Count,
                    alpha: alpha));
            }

            return list.Count > 0 ? list : null;
        }

        private static string MapItemToastKind(ItemToastKind kind)
        {
            switch (kind)
            {
                case ItemToastKind.Equipped: return "equipped";
                case ItemToastKind.Holstered: return "holstered";
                case ItemToastKind.Dropped: return "dropped";
                case ItemToastKind.Received: return "received";
                case ItemToastKind.Cancelled: return "cancelled";
                default: return "used";
            }
        }

        private void DrawFeedbackHud(long nowMs)
        {
            // When the Ultralight overlay is connected, React renders toasts, progress bar,
            // and hotbar peek cleanly in one unified bottom-center stack.
            if (_overlayBridge != null && _overlayBridge.HasConnectedClients)
            {
                _toasts.Prune(nowMs);
                return;
            }

            bool suppressAll = (_isBlocked != null && _isBlocked()) ||
                               (_isExternalHudBlocked != null && _isExternalHudBlocked());
            bool suppressProgress = _isExternalProgressActive != null && _isExternalProgressActive();

            bool showProgress = false;
            string progressLabel = string.Empty;
            ItemDef progressDef = null;
            float progressVal = 0f;

            if (_activeAction.IsActive)
            {
                showProgress = true;
                progressLabel = _activeAction.Spec.ProgressLabel;
                _catalog.TryGet(_activeAction.DefName, out progressDef);
                progressVal = _activeAction.Progress;
            }
            else if (_reloadHudActive)
            {
                showProgress = true;
                string wLabel = _reloadWeaponDef != null && !string.IsNullOrWhiteSpace(_reloadWeaponDef.Label)
                    ? _reloadWeaponDef.Label
                    : "Weapon";
                progressLabel = $"Reloading {wLabel}...";
                progressDef = _reloadWeaponDef;
                long elapsed = nowMs >= _reloadStartedAtMs ? nowMs - _reloadStartedAtMs : 0L;
                progressVal = Math.Max(0f, Math.Min(1f, (float)elapsed / Math.Max(1L, _reloadDurationMs)));
            }

            _feedbackHud.Draw(
                nowMs,
                _inventory,
                _catalog,
                _equipped.EquippedSlot,
                _toasts,
                _hotbarPeek,
                showProgress,
                progressLabel,
                progressDef,
                progressVal,
                suppressAll,
                suppressProgress,
                suppressToasts: false);
        }

        private bool EnsureAnimDictReady(string dict)
        {
            if (string.IsNullOrEmpty(dict))
            {
                return false;
            }

            if (!_animDictExists.TryGetValue(dict, out bool exists))
            {
                exists = EvoVNatives.DoesAnimDictExist(dict);
                _animDictExists[dict] = exists;
            }

            if (!exists)
            {
                return false;
            }

            if (!EvoVNatives.HasAnimDictLoaded(dict))
            {
                EvoVNatives.RequestAnimDict(dict);
                return EvoVNatives.HasAnimDictLoaded(dict);
            }

            return true;
        }

        private void StartItemActionAnim(Ped ped, ItemActionSpec spec)
        {
            if (ped == null || !ped.Exists() || !spec.HasScriptedAnimation)
            {
                return;
            }

            if (EnsureAnimDictReady(spec.AnimDict))
            {
                EvoVNatives.TaskPlayAnim(
                    ped.Handle,
                    spec.AnimDict,
                    spec.AnimClip,
                    8.0f,
                    -4.0f,
                    -1,
                    spec.AnimFlag);
            }
        }

        private void MaintainItemActionAnim(Ped ped, ItemActionSpec spec)
        {
            if (ped == null || !ped.Exists() || !spec.HasScriptedAnimation)
            {
                return;
            }

            if (!EnsureAnimDictReady(spec.AnimDict))
            {
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(ped.Handle, spec.AnimDict, spec.AnimClip, 3))
            {
                EvoVNatives.TaskPlayAnim(
                    ped.Handle,
                    spec.AnimDict,
                    spec.AnimClip,
                    8.0f,
                    -4.0f,
                    -1,
                    spec.AnimFlag);
            }
        }

        private static void StopItemActionAnim(Ped ped, ItemActionSpec spec)
        {
            if (ped == null || !ped.Exists() || !spec.HasScriptedAnimation)
            {
                return;
            }

            if (EvoVNatives.IsEntityPlayingAnim(ped.Handle, spec.AnimDict, spec.AnimClip, 3))
            {
                EvoVNatives.StopAnimTask(ped.Handle, spec.AnimDict, spec.AnimClip, -4.0f);
            }
        }
    }
}
