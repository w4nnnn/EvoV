using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;

namespace EvoV.UI
{
    internal sealed partial class MainMenuHubUi
    {
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);

        private bool TryUpdateReactOverlay()
        {
            OverlayBridgeServer bridge = _host.OverlayBridge;
            if (bridge == null || !bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(false);
                _overlaySession.NotifyClosedIfNeeded(bridge, OverlayMainMenuSnapshot.ClosedJson(_host.IsSandboxActive));
                return false;
            }

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                Close();
                return true;
            }

            _overlaySession.ApplyGameState(true);
            long nowMs = Game.GameTime;
            if (DrainOverlayCommands(bridge))
            {
                return true;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
            int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
            bool lbtn = _ui.LeftPressed;
            bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
            int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

            _overlaySession.SyncState(bridge, nowMs, BuildOverlayStateJson);
            _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
            return true;
        }

        private string BuildOverlayStateJson()
        {
            RefreshProfiles();
            var dtos = new List<OverlayMenuProfileDto>(_allProfiles.Count);
            for (int i = 0; i < _allProfiles.Count; i++)
            {
                CachedProfileCard card = _allProfiles[i];
                dtos.Add(new OverlayMenuProfileDto(
                    card.Profile.Id,
                    card.Name,
                    card.Profile.Gender == CharacterGender.Female,
                    card.Profile.Cash,
                    card.Profile.BankBalance,
                    card.MetaText,
                    card.IsActiveInSandbox,
                    card.IsLastPlayed));
            }

            var cfg = new OverlayMenuConfigDto
            {
                ToggleMenuKey = _host.ToggleMenuKey,
                InventoryToggleKey = _host.InventoryToggleKey,
                RestrainKey = _host.RestrainKey,
                AutoSaveIntervalSeconds = _host.AutoSaveIntervalSeconds,
                SmartHudEnabled = _host.SmartHudEnabled,

                PedDensity = _host.PedDensity,
                VehicleDensity = _host.VehicleDensity,
                EnableWanted = _host.EnableWanted,
                EnableWeaponIntimidation = _host.EnableWeaponIntimidation,
                ThreatRadiusMeters = _host.ThreatRadiusMeters,
                NpcMaxHealthMultiplier = _host.NpcMaxHealthMultiplier,
                EnableAiNpcChat = _host.EnableAiNpcChat,
                AiProvider = EvoV.AI.NpcAiChatEngine.NormalizeProvider(_host.AiProvider),
                AiModel = _host.AiModel ?? string.Empty,
                AiEnableThinking = _host.AiEnableThinking,
                AiTimeoutMs = _host.AiTimeoutMs,
                MaskedAiApiKey = _host.MaskedAiApiKey,

                EnableBodyCarry = _host.EnableBodyCarry,
                CarryDistanceMeters = _host.CarryDistanceMeters,
                SurrenderLockSeconds = _host.SurrenderLockSeconds,
                RobberyCooldownMinutes = _host.RobberyCooldownMinutes,
                WoundedHealthFraction = _host.WoundedHealthFraction,
                WoundedSurrenderLockSeconds = _host.WoundedSurrenderLockSeconds,

                EnableDebugLog = _host.EnableDebugLog,
                ShowDebugOverlay = _host.ShowDebugOverlay,
                MaxLogFileSizeKb = _host.MaxLogFileSizeKb,
                DevModeEnabled = _host.DevModeEnabled
            };

            string activeToast = !string.IsNullOrEmpty(_statusToast) && Game.GameTime <= _statusToastUntilMs
                ? _statusToast
                : null;

            return OverlayMainMenuSnapshot.BuildStateJson(_host.IsSandboxActive, dtos, cfg, activeToast);
        }

        private bool DrainOverlayCommands(OverlayBridgeServer bridge)
        {
            bool mutated = false;
            while (bridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd) || !InventoryService.TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                switch (action)
                {
                    case "menu_close":
                    case "close":
                        Close();
                        return true;

                    case "menu_new_character":
                        Close();
                        _host.StartNewCharacter();
                        return true;

                    case "menu_exit_sandbox":
                        Close();
                        _host.ExitSandbox();
                        return true;

                    case "menu_edit_appearance":
                        Close();
                        _host.OpenEditAppearance();
                        return true;

                    case "menu_activate_profile":
                        if (InventoryService.TryReadJsonString(cmd, "profileId", out string actId))
                        {
                            CharacterProfile target = FindProfileById(actId);
                            if (target != null)
                            {
                                Close();
                                _host.ActivateProfile(target);
                                return true;
                            }
                        }
                        break;

                    case "menu_delete_profile":
                        if (InventoryService.TryReadJsonString(cmd, "profileId", out string delId))
                        {
                            CharacterProfile target = FindProfileById(delId);
                            if (target != null && _host.DeleteProfile(target))
                            {
                                RefreshProfiles();
                                ShowToast("KARAKTER DIHAPUS", UiColors.Success);
                                mutated = true;
                            }
                        }
                        break;

                    case "menu_set_config":
                        if (ApplyOverlayConfigMutation(cmd))
                        {
                            mutated = true;
                        }
                        break;

                    case "menu_paste_ai_key":
                        ShowToast(_host.PasteAiApiKeyFromClipboard() ? "API KEY DISIMPAN" : "CLIPBOARD KOSONG", UiColors.Success);
                        mutated = true;
                        break;

                    case "menu_clear_ai_key":
                        _host.ClearAiApiKey();
                        ShowToast("API KEY DIHAPUS", UiColors.Success);
                        mutated = true;
                        break;

                    case "menu_reload_config":
                        ShowToast(_host.ReloadConfigFromDisk() ? "CONFIG DIMUAT" : "GAGAL MUAT", UiColors.Success);
                        mutated = true;
                        break;

                    case "menu_dump_log":
                        _host.DumpStateSnapshotToLog();
                        ShowToast("LOG TERSIMPAN", UiColors.Success);
                        mutated = true;
                        break;

                    case "menu_reset_config":
                        _host.ResetConfigToDefault();
                        ShowToast("PENGATURAN DIRESET", UiColors.Success);
                        mutated = true;
                        break;

                    case "menu_dev_action":
                        if (!_host.DevModeEnabled)
                        {
                            break;
                        }
                        if (InventoryService.TryReadJsonString(cmd, "devAction", out string devAction))
                        {
                            ExecuteOverlayDevAction(devAction);
                            mutated = true;
                        }
                        break;
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return false;
        }

        private CharacterProfile FindProfileById(string profileId)
        {
            if (string.IsNullOrEmpty(profileId)) return null;
            IReadOnlyList<CharacterProfile> profiles = _host.ListProfiles();
            if (profiles == null) return null;
            for (int i = 0; i < profiles.Count; i++)
            {
                if (profiles[i] != null && string.Equals(profiles[i].Id, profileId, StringComparison.OrdinalIgnoreCase))
                {
                    return profiles[i];
                }
            }
            return null;
        }

        private bool ApplyOverlayConfigMutation(string cmd)
        {
            if (!InventoryService.TryReadJsonString(cmd, "key", out string key))
            {
                return false;
            }

            switch (key)
            {
                case "toggleMenuKey":
                    if (InventoryService.TryReadJsonString(cmd, "value", out string tk)) { _host.SetToggleMenuKey(tk); return true; }
                    return false;
                case "inventoryToggleKey":
                    if (InventoryService.TryReadJsonString(cmd, "value", out string ik)) { _host.SetInventoryToggleKey(ik); return true; }
                    return false;
                case "restrainKey":
                    if (InventoryService.TryReadJsonString(cmd, "value", out string rk)) { _host.SetRestrainKey(rk); return true; }
                    return false;
                case "autoSaveIntervalSeconds":
                    if (InventoryService.TryReadJsonInt(cmd, "value", out int autoSec)) { _host.SetAutoSaveIntervalSeconds(autoSec); return true; }
                    return false;
                case "smartHudEnabled":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool smartHud)) { _host.SetSmartHudEnabled(smartHud); return true; }
                    return false;
                case "pedDensity":
                    if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float ped)) { _host.SetPedDensity(ped); return true; }
                    return false;
                case "vehicleDensity":
                    if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float veh)) { _host.SetVehicleDensity(veh); return true; }
                    return false;
                case "enableWanted":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool wanted)) { _host.SetEnableWanted(wanted); return true; }
                    return false;
                case "enableWeaponIntimidation":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool intim)) { _host.SetEnableWeaponIntimidation(intim); return true; }
                    return false;
                case "threatRadiusMeters":
                    if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float threat)) { _host.SetThreatRadiusMeters(threat); return true; }
                    return false;
                case "npcMaxHealthMultiplier":
                    if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float hpMult)) { _host.SetNpcMaxHealthMultiplier(hpMult); return true; }
                    return false;
                case "enableAiNpcChat":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool aiChat)) { _host.SetEnableAiNpcChat(aiChat); return true; }
                    return false;
                case "aiProvider":
                    if (InventoryService.TryReadJsonString(cmd, "value", out string prov)) { _host.SetAiProvider(prov); return true; }
                    return false;
                case "aiModel":
                    if (InventoryService.TryReadJsonString(cmd, "value", out string model)) { _host.SetAiModel(model); return true; }
                    return false;
                case "aiEnableThinking":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool think)) { _host.SetAiEnableThinking(think); return true; }
                    return false;
                case "aiTimeoutMs":
                    if (InventoryService.TryReadJsonInt(cmd, "value", out int timeout)) { _host.SetAiTimeoutMs(timeout); return true; }
                    return false;
                case "enableBodyCarry":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool carry)) { _host.SetEnableBodyCarry(carry); return true; }
                    return false;
                case "carryDistanceMeters":
                    if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float carryDist)) { _host.SetCarryDistanceMeters(carryDist); return true; }
                    return false;
                case "surrenderLockSeconds":
                    if (InventoryService.TryReadJsonInt(cmd, "value", out int surr)) { _host.SetSurrenderLockSeconds(surr); return true; }
                    return false;
                case "robberyCooldownMinutes":
                    if (InventoryService.TryReadJsonInt(cmd, "value", out int rob)) { _host.SetRobberyCooldownMinutes(rob); return true; }
                    return false;
                case "woundedHealthFraction":
                    if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float wf)) { _host.SetWoundedHealthFraction(wf); return true; }
                    return false;
                case "woundedSurrenderLockSeconds":
                    if (InventoryService.TryReadJsonInt(cmd, "value", out int wl)) { _host.SetWoundedSurrenderLockSeconds(wl); return true; }
                    return false;
                case "enableDebugLog":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool dbgLog)) { _host.SetEnableDebugLog(dbgLog); return true; }
                    return false;
                case "showDebugOverlay":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool dbgOv)) { _host.SetShowDebugOverlay(dbgOv); return true; }
                    return false;
                case "maxLogFileSizeKb":
                    if (InventoryService.TryReadJsonInt(cmd, "value", out int logKb)) { _host.SetMaxLogFileSizeKb(logKb); return true; }
                    return false;
                case "devModeEnabled":
                    if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "value", out bool devMode)) { _host.SetDevModeEnabled(devMode); return true; }
                    return false;
                default:
                    return false;
            }
        }

        private void ExecuteOverlayDevAction(string devAction)
        {
            switch (devAction)
            {
                case "cash_1k": RunDevAction(() => _host.DevAddCash(1000), "+$1,000 CASH"); break;
                case "cash_10k": RunDevAction(() => _host.DevAddCash(10000), "+$10,000 CASH"); break;
                case "cash_100k": RunDevAction(() => _host.DevAddCash(100000), "+$100,000 CASH"); break;
                case "cash_reset": RunDevAction(() => _host.DevResetCash(), "CASH DIRESET $0"); break;
                case "dirty_10k": RunDevAction(() => _host.DevGiveItem("dirty_money", 10000), "+$10,000 KOTOR", "TAS PENUH"); break;
                case "bank_50k": RunDevAction(() => _host.DevAddBank(50000), "+$50,000 BANK"); break;
                case "bank_250k": RunDevAction(() => _host.DevAddBank(250000), "+$250,000 BANK"); break;

                case "item_burger": RunDevAction(() => _host.DevGiveItem("burger", 5), "+5 BURGER", "TAS PENUH"); break;
                case "item_water": RunDevAction(() => _host.DevGiveItem("water", 5), "+5 AIR MINERAL", "TAS PENUH"); break;
                case "item_coffee": RunDevAction(() => _host.DevGiveItem("coffee", 5), "+5 KOPI", "TAS PENUH"); break;
                case "item_energy": RunDevAction(() => _host.DevGiveItem("energy_drink", 5), "+5 ENERGY", "TAS PENUH"); break;
                case "item_snack": RunDevAction(() => _host.DevGiveItem("snack", 5), "+5 SNACK", "TAS PENUH"); break;
                case "item_bandage": RunDevAction(() => _host.DevGiveItem("bandage", 5), "+5 PERBAN", "TAS PENUH"); break;
                case "item_painkillers": RunDevAction(() => _host.DevGiveItem("painkillers", 5), "+5 PAINKILLER", "TAS PENUH"); break;
                case "item_medkit": RunDevAction(() => _host.DevGiveItem("medkit", 3), "+3 MEDKIT", "TAS PENUH"); break;
                case "item_armor": RunDevAction(() => _host.DevGiveItem("armor", 2), "+2 ARMOR", "TAS PENUH"); break;

                case "weapon_pistol": RunDevAction(() => _host.DevGiveWeapon("pistol", "ammo_pistol", 60), "+PISTOL", "TAS PENUH"); break;
                case "weapon_microsmg": RunDevAction(() => _host.DevGiveWeapon("microsmg", "ammo_smg", 90), "+MICRO SMG", "TAS PENUH"); break;
                case "weapon_smg": RunDevAction(() => _host.DevGiveWeapon("smg", "ammo_smg", 90), "+SMG", "TAS PENUH"); break;
                case "weapon_stungun": RunDevAction(() => _host.DevGiveWeapon("stungun", null, 0), "+STUN GUN", "TAS PENUH"); break;
                case "weapon_shotgun": RunDevAction(() => _host.DevGiveWeapon("pumpshotgun", "ammo_shotgun", 32), "+SHOTGUN", "TAS PENUH"); break;
                case "weapon_carbine": RunDevAction(() => _host.DevGiveWeapon("carbine", "ammo_rifle", 120), "+CARBINE", "TAS PENUH"); break;
                case "weapon_assault": RunDevAction(() => _host.DevGiveWeapon("assaultrifle", "ammo_rifle", 120), "+ASSAULT", "TAS PENUH"); break;
                case "weapon_sniper": RunDevAction(() => _host.DevGiveWeapon("sniperrifle", "ammo_rifle", 40), "+SNIPER", "TAS PENUH"); break;
                case "item_knife": RunDevAction(() => _host.DevGiveItem("knife", 1), "+PISAU", "TAS PENUH"); break;
                case "item_lockpick": RunDevAction(() => _host.DevGiveItem("lockpick", 3), "+3 LOCKPICK", "TAS PENUH"); break;

                case "item_phone": RunDevAction(() => _host.DevGiveItem("phone", 1), "+PHONE", "TAS PENUH"); break;
                case "item_radio": RunDevAction(() => _host.DevGiveItem("radio", 1), "+RADIO", "TAS PENUH"); break;
                case "item_repair": RunDevAction(() => _host.DevGiveItem("repair_kit", 2), "+2 REPAIR KIT", "TAS PENUH"); break;
                case "item_rod": RunDevAction(() => _host.DevGiveItem("fishing_rod", 1), "+JORAN", "TAS PENUH"); break;
                case "item_bait": RunDevAction(() => _host.DevGiveItem("fishing_bait", 10), "+10 UMPAN", "TAS PENUH"); break;
                case "refill_vitals": RunDevAction(() => _host.DevRefillVitals(), "VITALS PENUH"); break;
                case "clear_inv": RunDevAction(() => _host.DevClearInventory(), "TAS DIKOSONGKAN"); break;

                case "toggle_door":
                {
                    string res = _host.DevToggleNearestDoorLock();
                    ShowToast(!string.IsNullOrEmpty(res) ? res : "TIDAK ADA PINTU (<5M)", UiColors.Success);
                    break;
                }
                case "scan_doors":
                {
                    string res = _host.DevScanNearbyDoors();
                    ShowToast(!string.IsNullOrEmpty(res) ? res : "TIDAK ADA PINTU (<5M)", UiColors.Success);
                    break;
                }
                case "log_coord":
                {
                    string res = _host.DevLogCoordinates();
                    ShowToast(!string.IsNullOrEmpty(res) ? res : "GAGAL BACA POSISI", UiColors.Success);
                    break;
                }
                case "gang_claim":
                case "gang_raid":
                case "gang_income":
                case "gang_heat0":
                case "gang_diplo":
                {
                    string actionId = devAction == "gang_claim" ? "claim"
                        : (devAction == "gang_raid" ? "raid"
                        : (devAction == "gang_income" ? "income"
                        : (devAction == "gang_heat0" ? "clear_heat" : "diplo_up")));
                    string res = _host.DevGangAction(actionId);
                    ShowToast(!string.IsNullOrEmpty(res) ? res : "GAGAL", UiColors.Success);
                    break;
                }
            }
        }
    }
}
