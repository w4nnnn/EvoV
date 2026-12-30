using System;
using EvoV.Core;
using EvoV.UI;
using GTA;

namespace EvoV
{
    public sealed partial class EvoVScript
    {
        private bool HandleDevAddCash(int delta)
        {
            if (!_isSandboxActive || _inventoryService == null || delta == 0)
            {
                return false;
            }

            _inventoryService.ApplyCashDelta(delta, "dev-menu");
            _survivalState?.ForceAutoSave("dev-cash");
            return true;
        }

        private bool HandleDevResetCash()
        {
            if (!_isSandboxActive || _inventoryService == null)
            {
                return false;
            }

            int current = _inventoryService.GetCashTotal();
            if (current > 0)
            {
                _inventoryService.ApplyCashDelta(-current, "dev-reset-cash");
            }

            _survivalState?.ForceAutoSave("dev-reset-cash");
            return true;
        }

        private bool HandleDevAddBank(int delta)
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            if (!_isSandboxActive || profile == null || delta == 0)
            {
                return false;
            }

            long current = Math.Max(0, profile.BankBalance);
            long clampedNext = Math.Max(0L, Math.Min(int.MaxValue, current + delta));
            int effectiveDelta = (int)(clampedNext - current);
            return _survivalState.TryApplyBankDelta(effectiveDelta, "dev-bank");
        }

        private bool HandleDevGiveItem(string itemName, int amount)
        {
            if (!_isSandboxActive || _inventoryService == null || string.IsNullOrWhiteSpace(itemName) || amount <= 0)
            {
                return false;
            }

            bool added = _inventoryService.AddItem(itemName, amount);
            if (added)
            {
                _inventoryService.SaveNow("dev-give-item");
            }

            return added;
        }

        private bool HandleDevGiveWeapon(string weaponName, string ammoName, int ammoAmount)
        {
            if (!_isSandboxActive || _inventoryService == null || string.IsNullOrWhiteSpace(weaponName))
            {
                return false;
            }

            bool addedWeapon = _inventoryService.AddItem(weaponName, 1);
            if (!addedWeapon)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(ammoName) && ammoAmount > 0)
            {
                _inventoryService.AddItem(ammoName, ammoAmount);
            }

            _inventoryService.SaveNow("dev-give-weapon");
            return true;
        }

        private bool HandleDevRefillVitals()
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            if (!_isSandboxActive || profile == null)
            {
                return false;
            }

            profile.Health = 200;
            profile.Armor = 100;
            profile.Hunger = 100f;
            profile.Thirst = 100f;
            profile.Energy = 100f;

            Ped ped = Game.Player?.Character;
            if (ped != null && ped.Exists() && ped.IsAlive)
            {
                ped.Health = ped.MaxHealth > 0 ? ped.MaxHealth : 200;
                ped.Armor = 100;
            }

            _survivalState.ForceAutoSave("dev-refill-vitals");
            return true;
        }

        private bool HandleDevClearInventory()
        {
            if (!_isSandboxActive || _inventoryService == null)
            {
                return false;
            }

            _inventoryService.HolsterActiveWeapon();
            _inventoryService.Inventory.Items.Clear();
            _inventoryService.SyncCashMirror();
            _inventoryService.SaveNow("dev-clear-inventory");
            _survivalState?.ForceAutoSave("dev-clear-inventory");
            return true;
        }

        private void HandleDevModeChanged(bool enabled)
        {
            if (_isSandboxActive)
            {
                _survivalNeedsModule?.SyncDevModeImmediate();
                _inventoryService?.SyncDevModeInventory(enabled);
            }

            if (enabled)
            {
                EvoVToast.Post("~g~Dev Mode AKTIF:~s~ Kebal, bebas lapar/haus, semua item tak terbatas, [L] kunci/buka pintu.", false);
            }
            else
            {
                EvoVToast.Post("~y~Dev Mode NONAKTIF:~s~ Status normal & tas asli dipulihkan.", false);
            }
        }

        private string HandleDevGangAction(string actionId)
        {
            if (!_isSandboxActive || _gangModule == null || string.IsNullOrWhiteSpace(actionId))
            {
                return null;
            }

            long nowMs = _sessionStopwatch != null ? _sessionStopwatch.ElapsedMilliseconds : 0L;
            switch (actionId)
            {
                case "claim": return _gangModule.DevClaimCurrentZone();
                case "raid": return _gangModule.DevTriggerRivalRaid(nowMs);
                case "income": return _gangModule.DevForceIncomeTick();
                case "clear_heat": return _gangModule.DevClearHeat();
                case "diplo_up": return _gangModule.DevAdjustPrimaryRivalDiplomacy(50);
                case "diplo_down": return _gangModule.DevAdjustPrimaryRivalDiplomacy(-50);
                default: return null;
            }
        }
    }
}
