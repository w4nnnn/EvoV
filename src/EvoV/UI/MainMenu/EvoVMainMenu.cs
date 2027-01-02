using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Overlay;
using EvoV.Persistence;
using GTA;
using GTA.Math;
using GTA.UI;
using LemonUI;

namespace EvoV.UI
{
    /// <summary>
    /// Central Sandbox Hub controller hosting <see cref="MainMenuHubUi"/> (Sandbox toggle, character slots, world settings, and diagnostics).
    /// </summary>
    public sealed class EvoVMainMenu
    {
        private const string ComponentName = "EvoVMainMenu";

        private readonly ObjectPool _pool;
        private readonly EvoVConfig _config;
        private readonly ConfigStore _configStore;
        private readonly ProfileStore _profileStore;
        private readonly CharacterCreatorMenu _creatorMenu;
        private readonly TickScheduler _scheduler;
        private readonly StorySnapshot _storySnapshot;
        private readonly EvoVLogger _logger;

        private readonly Func<bool> _isSandboxActive;
        private readonly Func<CharacterProfile> _getActiveProfile;
        private readonly Action _onEnterSandbox;
        private readonly Action _onExitSandbox;
        private readonly Action<CharacterProfile, bool> _onActivateProfile;
        private readonly Action<CharacterProfile> _onOpenEditAppearance;
        private readonly Action _onBeforeNewCharacter;
        private readonly Action _onCancelNewCharacter;
        private readonly Action _onRequestNewCharacter;
        private readonly Action<string> _deleteInventory;
        private readonly Func<int, bool> _devAddCash;
        private readonly Func<bool> _devResetCash;
        private readonly Func<int, bool> _devAddBank;
        private readonly Func<string, int, bool> _devGiveItem;
        private readonly Func<string, string, int, bool> _devGiveWeapon;
        private readonly Func<bool> _devRefillVitals;
        private readonly Func<bool> _devClearInventory;
        private readonly Action<bool> _onDevModeChanged;
        private readonly DevDoorLockRegistry _devDoorLocks;
        private readonly Func<string, string> _devGangAction;

        private readonly MainMenuHubUi _hubUi;
        private OverlayBridgeServer _overlayBridge;
        private bool _suppressMenuReopenOnDismiss;

        public EvoVMainMenu(
            ObjectPool pool,
            EvoVConfig config,
            ConfigStore configStore,
            ProfileStore profileStore,
            CharacterCreatorMenu creatorMenu,
            TickScheduler scheduler,
            StorySnapshot storySnapshot,
            EvoVLogger logger = null,
            Func<bool> isSandboxActive = null,
            Func<CharacterProfile> getActiveProfile = null,
            Action onEnterSandbox = null,
            Action onExitSandbox = null,
            Action<CharacterProfile, bool> onActivateProfile = null,
            Action<CharacterProfile> onOpenEditAppearance = null,
            Action onBeforeNewCharacter = null,
            Action onCancelNewCharacter = null,
            Action onRequestNewCharacter = null,
            Action<string> deleteInventory = null,
            Func<int, bool> devAddCash = null,
            Func<bool> devResetCash = null,
            Func<int, bool> devAddBank = null,
            Func<string, int, bool> devGiveItem = null,
            Func<string, string, int, bool> devGiveWeapon = null,
            Func<bool> devRefillVitals = null,
            Func<bool> devClearInventory = null,
            Action<bool> onDevModeChanged = null,
            DevDoorLockRegistry devDoorLocks = null,
            Func<string, string> devGangAction = null)
        {
            _pool = pool ?? throw new ArgumentNullException(nameof(pool));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
            _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            _creatorMenu = creatorMenu ?? throw new ArgumentNullException(nameof(creatorMenu));
            _scheduler = scheduler;
            _storySnapshot = storySnapshot;
            _logger = logger;
            _deleteInventory = deleteInventory;
            _devAddCash = devAddCash;
            _devResetCash = devResetCash;
            _devAddBank = devAddBank;
            _devGiveItem = devGiveItem;
            _devGiveWeapon = devGiveWeapon;
            _devRefillVitals = devRefillVitals;
            _devClearInventory = devClearInventory;
            _onDevModeChanged = onDevModeChanged;
            _devDoorLocks = devDoorLocks ?? new DevDoorLockRegistry();
            _devGangAction = devGangAction;

            _isSandboxActive = isSandboxActive;
            _getActiveProfile = getActiveProfile;
            _onEnterSandbox = onEnterSandbox;
            _onExitSandbox = onExitSandbox;
            _onActivateProfile = onActivateProfile;
            _onOpenEditAppearance = onOpenEditAppearance;
            _onBeforeNewCharacter = onBeforeNewCharacter;
            _onCancelNewCharacter = onCancelNewCharacter;
            _onRequestNewCharacter = onRequestNewCharacter;

            _hubUi = new MainMenuHubUi(this);
        }

        public bool IsOpen => _hubUi.IsOpen;

        internal OverlayBridgeServer OverlayBridge => _overlayBridge;

        public void SetOverlayBridge(OverlayBridgeServer bridge)
        {
            _overlayBridge = bridge;
        }

        public bool IsMenuReopenSuppressed => _suppressMenuReopenOnDismiss;

        internal bool IsSandboxActive => CheckSandboxActive();

        internal CharacterProfile ActiveProfile => GetActiveProfile();

        internal string LastActiveProfileId => _config.LastActiveProfileId;

        internal float PedDensity => MainMenuHubMath.QuantizeDensity(_config.PedDensity);

        internal float VehicleDensity => MainMenuHubMath.QuantizeDensity(_config.VehicleDensity);

        internal bool EnableWanted => _config.EnableWanted;

        internal bool EnableDebugLog => _config.EnableDebugLog;

        internal bool ShowDebugOverlay => _config.ShowDebugOverlay;

        internal bool SmartHudEnabled => _config.SmartHudEnabled;

        internal bool DevModeEnabled => _config.DevModeEnabled;

        internal string ToggleMenuKey => _config.ToggleMenuKey;

        internal string InventoryToggleKey => _config.InventoryToggleKey;

        internal string RestrainKey => _config.RestrainKey;

        internal int AutoSaveIntervalSeconds => _config.AutoSaveIntervalSeconds;

        internal bool EnableWeaponIntimidation => _config.EnableWeaponIntimidation;

        internal float ThreatRadiusMeters => _config.ThreatRadiusMeters;

        internal float NpcMaxHealthMultiplier => _config.NpcMaxHealthMultiplier;

        internal bool EnableAiNpcChat => _config.EnableAiNpcChat;

        internal string AiProvider => _config.AiProvider;

        internal string AiModel => _config.AiModel;

        internal string AiEndpointUrl => _config.AiEndpointUrl;

        internal bool HasAiApiKey => !string.IsNullOrWhiteSpace(_config.AiApiKey);

        internal string MaskedAiApiKey
        {
            get
            {
                string key = _config.AiApiKey?.Trim() ?? string.Empty;
                if (key.Length == 0)
                {
                    return "Kosong";
                }

                if (key.Length <= 8)
                {
                    return "****";
                }

                return key.Substring(0, 4) + "..." + key.Substring(key.Length - 4);
            }
        }

        internal int AiTimeoutMs => _config.AiTimeoutMs;

        internal bool AiEnableThinking => _config.AiEnableThinking;

        internal bool EnableBodyCarry => _config.EnableBodyCarry;

        internal float CarryDistanceMeters => _config.CarryDistanceMeters;

        internal int SurrenderLockSeconds => _config.SurrenderLockSeconds;

        internal int RobberyCooldownMinutes => _config.RobberyCooldownMinutes;

        internal float WoundedHealthFraction => _config.WoundedHealthFraction;

        internal int WoundedSurrenderLockSeconds => _config.WoundedSurrenderLockSeconds;

        internal int MaxLogFileSizeKb => _config.MaxLogFileSizeKb;

        public void ToggleVisible()
        {
            if (_creatorMenu.IsOpen)
            {
                _suppressMenuReopenOnDismiss = true;
                try
                {
                    _creatorMenu.Dismiss();
                    _pool.HideAll();
                }
                finally
                {
                    _suppressMenuReopenOnDismiss = false;
                }

                Open();
                return;
            }

            if (_hubUi.IsOpen)
            {
                _hubUi.Close();
                return;
            }

            _pool.HideAll();
            Open();
        }

        public void Open()
        {
            _pool.HideAll();
            _hubUi.Open(HubTab.Characters);
        }

        public void Close()
        {
            _hubUi.Close();
        }

        public void HandleEscape()
        {
            _hubUi.HandleEscape();
        }

        public void Update()
        {
            _hubUi.UpdateAndDraw();
        }

        public void BeginNewCharacterCreator()
        {
            _onBeforeNewCharacter?.Invoke();

            _creatorMenu.OpenForNewProfile(
                (newProfile, _) =>
                {
                    _config.LastActiveProfileId = newProfile.Id;
                    SaveConfigSafely();
                    _onActivateProfile?.Invoke(newProfile, true);
                },
                () =>
                {
                    _onCancelNewCharacter?.Invoke();
                    if (!_suppressMenuReopenOnDismiss)
                    {
                        Open();
                    }
                });
        }

        internal IReadOnlyList<CharacterProfile> ListProfiles()
        {
            return _profileStore.ListProfiles();
        }

        internal void EnterSandbox()
        {
            _onEnterSandbox?.Invoke();
        }

        internal void ExitSandbox()
        {
            _onExitSandbox?.Invoke();
        }

        internal void OpenEditAppearance()
        {
            CharacterProfile active = GetActiveProfile();
            if (!CheckSandboxActive() || active == null)
            {
                EvoVToast.Post("~y~EvoV: Enter Sandbox with a character first.", false);
                return;
            }

            if (_onOpenEditAppearance != null)
            {
                _onOpenEditAppearance(active);
                return;
            }

            _creatorMenu.OpenForEdit(
                active,
                _ => EvoVToast.Post("~g~EvoV: Character appearance updated.", false),
                () =>
                {
                    if (!_suppressMenuReopenOnDismiss)
                    {
                        Open();
                    }
                });
        }

        internal void StartNewCharacter()
        {
            if (_onRequestNewCharacter != null)
            {
                _onRequestNewCharacter();
                return;
            }

            BeginNewCharacterCreator();
        }

        internal void ActivateProfile(CharacterProfile profile)
        {
            if (profile == null)
            {
                return;
            }

            _config.LastActiveProfileId = profile.Id;
            SaveConfigSafely();
            _onActivateProfile?.Invoke(profile, false);
        }

        internal bool DeleteProfile(CharacterProfile profile)
        {
            if (profile == null)
            {
                return false;
            }

            if (CheckSandboxActive())
            {
                CharacterProfile active = GetActiveProfile();
                if (active != null && string.Equals(active.Id, profile.Id, StringComparison.OrdinalIgnoreCase))
                {
                    EvoVToast.Post("~y~EvoV: Exit Sandbox or switch profiles before deleting the active character.", false);
                    return false;
                }
            }

            try
            {
                bool deleted = _profileStore.DeleteProfile(profile.Id);
                if (deleted)
                {
                    _deleteInventory?.Invoke(profile.Id);
                    if (string.Equals(_config.LastActiveProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _config.LastActiveProfileId = string.Empty;
                        SaveConfigSafely();
                    }

                    _logger?.Info(ComponentName, $"Deleted character profile '{profile.Id}' ({profile.Name}).");
                    EvoVToast.Post($"~y~EvoV: Deleted character '{profile.Name}'.", false);
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Failed to delete profile '{profile.Id}'.", ex);
                EvoVToast.Post("~r~EvoV: Failed to delete profile.", true);
            }

            return false;
        }

        internal void SetPedDensity(float value)
        {
            float quantized = MainMenuHubMath.QuantizeDensity(value);
            if (Math.Abs(quantized - _config.PedDensity) < 0.01f)
            {
                return;
            }

            _config.PedDensity = quantized;
            SaveConfigSafely();
        }

        internal void SetVehicleDensity(float value)
        {
            float quantized = MainMenuHubMath.QuantizeDensity(value);
            if (Math.Abs(quantized - _config.VehicleDensity) < 0.01f)
            {
                return;
            }

            _config.VehicleDensity = quantized;
            SaveConfigSafely();
        }

        internal void SetEnableWanted(bool enabled)
        {
            if (_config.EnableWanted == enabled)
            {
                return;
            }

            _config.EnableWanted = enabled;
            SaveConfigSafely();
        }

        internal void SetEnableDebugLog(bool enabled)
        {
            if (_config.EnableDebugLog == enabled)
            {
                return;
            }

            _config.EnableDebugLog = enabled;
            SaveConfigSafely();
        }

        internal void SetShowDebugOverlay(bool enabled)
        {
            if (_config.ShowDebugOverlay == enabled)
            {
                return;
            }

            _config.ShowDebugOverlay = enabled;
            SaveConfigSafely();
        }

        internal void SetSmartHudEnabled(bool enabled)
        {
            if (_config.SmartHudEnabled == enabled)
            {
                return;
            }

            _config.SmartHudEnabled = enabled;
            SaveConfigSafely();
        }

        internal void SetDevModeEnabled(bool enabled)
        {
            if (_config.DevModeEnabled == enabled)
            {
                return;
            }

            _config.DevModeEnabled = enabled;
            SaveConfigSafely();
            _onDevModeChanged?.Invoke(enabled);
        }


        internal void SetToggleMenuKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(_config.ToggleMenuKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.ToggleMenuKey = key.Trim();
            SaveConfigSafely();
        }

        internal void SetInventoryToggleKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(_config.InventoryToggleKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.InventoryToggleKey = key.Trim();
            SaveConfigSafely();
        }

        internal void SetRestrainKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(_config.RestrainKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.RestrainKey = key.Trim();
            SaveConfigSafely();
        }

        internal void SetAutoSaveIntervalSeconds(int seconds)
        {
            int clamped = Math.Max(0, seconds);
            if (_config.AutoSaveIntervalSeconds == clamped)
            {
                return;
            }

            _config.AutoSaveIntervalSeconds = clamped;
            SaveConfigSafely();
        }

        internal void SetEnableWeaponIntimidation(bool enabled)
        {
            if (_config.EnableWeaponIntimidation == enabled)
            {
                return;
            }

            _config.EnableWeaponIntimidation = enabled;
            SaveConfigSafely();
        }

        internal void SetThreatRadiusMeters(float meters)
        {
            float clamped = Math.Max(1f, Math.Min(15f, meters));
            if (Math.Abs(_config.ThreatRadiusMeters - clamped) < 0.01f)
            {
                return;
            }

            _config.ThreatRadiusMeters = clamped;
            SaveConfigSafely();
        }

        internal void SetNpcMaxHealthMultiplier(float mult)
        {
            float clamped = Math.Max(1f, Math.Min(10f, mult));
            if (Math.Abs(_config.NpcMaxHealthMultiplier - clamped) < 0.01f)
            {
                return;
            }

            _config.NpcMaxHealthMultiplier = clamped;
            SaveConfigSafely();
        }

        internal void SetEnableBodyCarry(bool enabled)
        {
            if (_config.EnableBodyCarry == enabled)
            {
                return;
            }

            _config.EnableBodyCarry = enabled;
            SaveConfigSafely();
        }

        internal void SetCarryDistanceMeters(float meters)
        {
            float clamped = Math.Max(0.5f, Math.Min(5f, meters));
            if (Math.Abs(_config.CarryDistanceMeters - clamped) < 0.01f)
            {
                return;
            }

            _config.CarryDistanceMeters = clamped;
            SaveConfigSafely();
        }

        internal void SetSurrenderLockSeconds(int seconds)
        {
            int clamped = Math.Max(3, Math.Min(120, seconds));
            if (_config.SurrenderLockSeconds == clamped)
            {
                return;
            }

            _config.SurrenderLockSeconds = clamped;
            SaveConfigSafely();
        }

        internal void SetRobberyCooldownMinutes(int minutes)
        {
            int clamped = Math.Max(1, Math.Min(120, minutes));
            if (_config.RobberyCooldownMinutes == clamped)
            {
                return;
            }

            _config.RobberyCooldownMinutes = clamped;
            SaveConfigSafely();
        }

        internal void SetWoundedHealthFraction(float fraction)
        {
            float clamped = Math.Max(0.01f, Math.Min(0.5f, fraction));
            if (Math.Abs(_config.WoundedHealthFraction - clamped) < 0.005f)
            {
                return;
            }

            _config.WoundedHealthFraction = clamped;
            SaveConfigSafely();
        }

        internal void SetWoundedSurrenderLockSeconds(int seconds)
        {
            int clamped = Math.Max(1, Math.Min(120, seconds));
            if (_config.WoundedSurrenderLockSeconds == clamped)
            {
                return;
            }

            _config.WoundedSurrenderLockSeconds = clamped;
            SaveConfigSafely();
        }

        internal void SetMaxLogFileSizeKb(int kb)
        {
            int clamped = Math.Max(128, kb);
            if (_config.MaxLogFileSizeKb == clamped)
            {
                return;
            }

            _config.MaxLogFileSizeKb = clamped;
            SaveConfigSafely();
        }

        internal void SetEnableAiNpcChat(bool enabled)
        {
            if (_config.EnableAiNpcChat == enabled)
            {
                return;
            }

            _config.EnableAiNpcChat = enabled;
            SaveConfigSafely();
        }

        internal void SetAiProvider(string provider)
        {
            string norm = EvoV.AI.NpcAiChatEngine.NormalizeProvider(provider);
            if (string.Equals(_config.AiProvider, norm, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.AiProvider = norm;
            if (norm == "gemini")
            {
                _config.AiModel = "gemma-4-26b-a4b-it";
            }
            else if (norm == "coarena")
            {
                _config.AiModel = "deepseek-v4-1-flash-1017";
                _config.AiEndpointUrl = "https://coarena.ai/api/v1/chat/completions";
            }
            else if (norm == "bansos")
            {
                _config.AiModel = "deepseek-v4.1-flash-1214";
                _config.AiEndpointUrl = "https://bansos.gratis/v1/chat/completions";
            }
            else if (norm == "openai")
            {
                _config.AiModel = "gpt-4o-mini";
                _config.AiEndpointUrl = "https://api.openai.com/v1/chat/completions";
            }
            else
            {
                _config.AiModel = "llama3.2:3b";
                _config.AiEndpointUrl = "http://127.0.0.1:11434/api/chat";
            }

            SaveConfigSafely();
        }

        internal bool PasteAiApiKeyFromClipboard()
        {
            string clip = ReadClipboardTextSafe();
            if (string.IsNullOrWhiteSpace(clip))
            {
                return false;
            }

            string cleaned = clip.Trim().Replace("\r", string.Empty).Replace("\n", string.Empty);
            if (cleaned.Length == 0 || cleaned.Length > 256)
            {
                return false;
            }

            _config.AiApiKey = cleaned;
            SaveConfigSafely();
            return true;
        }

        internal void ClearAiApiKey()
        {
            if (string.IsNullOrEmpty(_config.AiApiKey))
            {
                return;
            }

            _config.AiApiKey = string.Empty;
            SaveConfigSafely();
        }

        private static string ReadClipboardTextSafe()
        {
            string result = string.Empty;
            try
            {
                if (System.Threading.Thread.CurrentThread.GetApartmentState() == System.Threading.ApartmentState.STA)
                {
                    return System.Windows.Forms.Clipboard.ContainsText()
                        ? System.Windows.Forms.Clipboard.GetText()
                        : string.Empty;
                }

                var thread = new System.Threading.Thread(() =>
                {
                    try
                    {
                        if (System.Windows.Forms.Clipboard.ContainsText())
                        {
                            result = System.Windows.Forms.Clipboard.GetText();
                        }
                    }
                    catch
                    {
                        result = string.Empty;
                    }
                });
                thread.SetApartmentState(System.Threading.ApartmentState.STA);
                thread.IsBackground = true;
                thread.Start();
                thread.Join(500);
            }
            catch
            {
                result = string.Empty;
            }

            return result ?? string.Empty;
        }

        internal void SetAiModel(string model)
        {
            if (string.IsNullOrWhiteSpace(model) || string.Equals(_config.AiModel, model.Trim(), StringComparison.Ordinal))
            {
                return;
            }

            _config.AiModel = model.Trim();
            SaveConfigSafely();
        }

        internal void SetAiTimeoutMs(int timeoutMs)
        {
            int clamped = Math.Max(1500, Math.Min(25000, timeoutMs));
            if (_config.AiTimeoutMs == clamped)
            {
                return;
            }

            _config.AiTimeoutMs = clamped;
            SaveConfigSafely();
        }

        internal void SetAiEnableThinking(bool enabled)
        {
            if (_config.AiEnableThinking == enabled)
            {
                return;
            }

            _config.AiEnableThinking = enabled;
            SaveConfigSafely();
        }

        internal bool ReloadConfigFromDisk()
        {
            try
            {
                EvoVConfig fresh = _configStore.LoadOrCreate();
                if (fresh == null)
                {
                    return false;
                }

                _config.EnableAiNpcChat = fresh.EnableAiNpcChat;
                _config.AiProvider = fresh.AiProvider;
                _config.AiEndpointUrl = fresh.AiEndpointUrl;
                _config.AiModel = fresh.AiModel;
                _config.AiApiKey = fresh.AiApiKey;
                _config.AiTimeoutMs = fresh.AiTimeoutMs;
                _config.AiEnableThinking = fresh.AiEnableThinking;
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to reload AI config from disk.", ex);
                return false;
            }
        }

        internal bool SaveConfigNow()
        {
            try
            {
                _configStore.Save(_config);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to persist config.json.", ex);
                return false;
            }
        }

        internal void ResetConfigToDefault()
        {
            EvoVConfig def = EvoVConfig.CreateDefault();
            string keepProfileId = _config.LastActiveProfileId;

            _config.ToggleMenuKey = def.ToggleMenuKey;
            _config.AutoSaveIntervalSeconds = def.AutoSaveIntervalSeconds;
            _config.PedDensity = def.PedDensity;
            _config.VehicleDensity = def.VehicleDensity;
            _config.EnableWanted = def.EnableWanted;
            _config.EnableWeaponIntimidation = def.EnableWeaponIntimidation;
            _config.ThreatRadiusMeters = def.ThreatRadiusMeters;
            _config.NpcMaxHealthMultiplier = def.NpcMaxHealthMultiplier;
            _config.WoundedHealthFraction = def.WoundedHealthFraction;
            _config.WoundedSurrenderLockSeconds = def.WoundedSurrenderLockSeconds;
            _config.SurrenderLockSeconds = def.SurrenderLockSeconds;
            _config.RobberyCooldownMinutes = def.RobberyCooldownMinutes;
            _config.EnableBodyCarry = def.EnableBodyCarry;
            _config.RestrainKey = def.RestrainKey;
            _config.InventoryToggleKey = def.InventoryToggleKey;
            _config.CarryDistanceMeters = def.CarryDistanceMeters;
            _config.EnableDebugLog = def.EnableDebugLog;
            bool prevDevMode = _config.DevModeEnabled;
            _config.ShowDebugOverlay = def.ShowDebugOverlay;
            _config.SmartHudEnabled = def.SmartHudEnabled;
            _config.DevModeEnabled = def.DevModeEnabled;
            _config.MaxLogFileSizeKb = def.MaxLogFileSizeKb;
            _config.EnableAiNpcChat = def.EnableAiNpcChat;
            _config.AiProvider = def.AiProvider;
            _config.AiEndpointUrl = def.AiEndpointUrl;
            _config.AiModel = def.AiModel;
            _config.AiApiKey = def.AiApiKey;
            _config.AiTimeoutMs = def.AiTimeoutMs;
            _config.AiEnableThinking = def.AiEnableThinking;
            _config.LastActiveProfileId = keepProfileId;

            SaveConfigSafely();
            if (prevDevMode != _config.DevModeEnabled)
            {
                _onDevModeChanged?.Invoke(_config.DevModeEnabled);
            }
        }

        internal bool DevAddCash(int delta)
        {
            return _devAddCash != null && _devAddCash(delta);
        }

        internal bool DevResetCash()
        {
            return _devResetCash != null && _devResetCash();
        }

        internal bool DevAddBank(int delta)
        {
            return _devAddBank != null && _devAddBank(delta);
        }

        internal bool DevGiveItem(string itemName, int amount)
        {
            return _devGiveItem != null && _devGiveItem(itemName, amount);
        }

        internal bool DevGiveWeapon(string weaponName, string ammoName, int ammoAmount)
        {
            return _devGiveWeapon != null && _devGiveWeapon(weaponName, ammoName, ammoAmount);
        }

        internal bool DevRefillVitals()
        {
            return _devRefillVitals != null && _devRefillVitals();
        }

        internal bool DevClearInventory()
        {
            return _devClearInventory != null && _devClearInventory();
        }

        internal string DevGangAction(string actionId)
        {
            return _devGangAction != null ? _devGangAction(actionId) : null;
        }

        internal string DevLogCoordinates()
        {
            try
            {
                Ped ped = Game.Player?.Character;
                if (ped == null || !ped.Exists())
                {
                    return null;
                }

                Vector3 pos = ped.Position;
                float heading = ped.Heading;
                int interiorId = EvoV.GameBridge.EvoVNatives.GetInteriorAtCoords(pos.X, pos.Y, pos.Z);
                string shortText = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0.00}, {1:0.00}, {2:0.00} (H:{3:0.0})",
                    pos.X, pos.Y, pos.Z, heading);
                string logText = string.Format(
                    CultureInfo.InvariantCulture,
                    "[CoordPin] Pos=({0:0.0000}f, {1:0.0000}f, {2:0.0000}f) Heading={3:0.0}f InteriorId={4}",
                    pos.X, pos.Y, pos.Z, heading, interiorId);

                _logger?.Info(ComponentName, logText);
                EvoVToast.Post("~g~Koordinat:~s~ " + shortText, false);
                return shortText;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to log player coordinates.", ex);
                return null;
            }
        }

        internal string DevScanNearbyDoors()
        {
            try
            {
                Ped ped = Game.Player?.Character;
                if (ped == null || !ped.Exists())
                {
                    return null;
                }

                Vector3 playerPos = ped.Position;
                int playerInterior = EvoV.GameBridge.EvoVNatives.GetInteriorAtCoords(playerPos.X, playerPos.Y, playerPos.Z);
                var candidates = new List<DoorScanCandidate>();
                var seenHandles = new HashSet<int>();

                // 1. Check prop directly aimed at by the camera (up to 12m).
                int aimedHandle = 0;
                try
                {
                    RaycastResult ray = World.Raycast(
                        GameplayCamera.Position,
                        GameplayCamera.Direction,
                        12.0f,
                        IntersectFlags.Objects,
                        ped);
                    if (ray.DidHit && ray.HitEntity is Prop aimedProp && aimedProp.Exists())
                    {
                        aimedHandle = aimedProp.Handle;
                        if (seenHandles.Add(aimedHandle))
                        {
                            candidates.Add(BuildDoorScanCandidate(aimedProp, playerPos, isAimed: true));
                        }
                    }
                }
                catch
                {
                    // Raycast is optional; fall through to radius scan.
                }

                // 2. Scan all props within 5m around the player (catches double doors & close entries).
                Prop[] nearbyProps = World.GetNearbyProps(playerPos, 5.0f);
                if (nearbyProps != null)
                {
                    for (int i = 0; i < nearbyProps.Length; i++)
                    {
                        Prop prop = nearbyProps[i];
                        if (prop == null || !prop.Exists())
                        {
                            continue;
                        }

                        if (!seenHandles.Add(prop.Handle))
                        {
                            continue;
                        }

                        candidates.Add(BuildDoorScanCandidate(prop, playerPos, isAimed: prop.Handle == aimedHandle));
                    }
                }

                List<DoorScanCandidate> top = DoorScanFormatter.SelectTopCandidates(candidates, DoorScanFormatter.DefaultMaxResults);
                List<string> logLines = DoorScanFormatter.FormatLogLines(
                    playerPos.X, playerPos.Y, playerPos.Z, playerInterior, top, candidates.Count);

                for (int i = 0; i < logLines.Count; i++)
                {
                    _logger?.Info(ComponentName, logLines[i]);
                }

                string shortText = DoorScanFormatter.FormatShortSummary(top, candidates.Count);
                if (!string.IsNullOrEmpty(shortText))
                {
                    EvoVToast.Post("~g~Scan Pintu:~s~ " + shortText, false);
                }
                else
                {
                    EvoVToast.Post("~y~Scan Pintu:~s~ Tidak ada prop/pintu dalam radius 5m.", false);
                }

                return shortText;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to scan nearby doors.", ex);
                return null;
            }
        }

        internal string DevToggleNearestDoorLock()
        {
            try
            {
                Ped ped = Game.Player?.Character;
                if (ped == null || !ped.Exists())
                {
                    return null;
                }

                Vector3 playerPos = ped.Position;
                Prop targetProp = null;

                // 1. Prefer prop directly aimed at by the camera (up to 10m).
                try
                {
                    RaycastResult ray = World.Raycast(
                        GameplayCamera.Position,
                        GameplayCamera.Direction,
                        10.0f,
                        IntersectFlags.Objects,
                        ped);
                    if (ray.DidHit && ray.HitEntity is Prop aimedProp && aimedProp.Exists())
                    {
                        targetProp = aimedProp;
                    }
                }
                catch
                {
                    // Fall back to radius scan.
                }

                // 2. Otherwise pick the closest likely door within 4.5m (or closest prop within 2.5m).
                if (targetProp == null)
                {
                    Prop[] nearbyProps = World.GetNearbyProps(playerPos, 4.5f);
                    if (nearbyProps != null && nearbyProps.Length > 0)
                    {
                        Prop bestDoor = null;
                        float bestDoorDist = float.MaxValue;
                        Prop bestAny = null;
                        float bestAnyDist = 2.5f;

                        for (int i = 0; i < nearbyProps.Length; i++)
                        {
                            Prop prop = nearbyProps[i];
                            if (prop == null || !prop.Exists())
                            {
                                continue;
                            }

                            DoorScanCandidate cand = BuildDoorScanCandidate(prop, playerPos, isAimed: false);
                            if (cand.IsLikelyDoor && cand.Distance < bestDoorDist)
                            {
                                bestDoorDist = cand.Distance;
                                bestDoor = prop;
                            }

                            if (cand.Distance < bestAnyDist)
                            {
                                bestAnyDist = cand.Distance;
                                bestAny = prop;
                            }
                        }

                        targetProp = bestDoor ?? bestAny;
                    }
                }

                if (targetProp == null || !targetProp.Exists())
                {
                    EvoVToast.Post("~y~Dev Pintu:~s~ Tidak ada pintu dalam jangkauan.", false);
                    return null;
                }

                int modelHash = targetProp.Model.Hash;
                Vector3 pos = targetProp.Position;
                bool nativeLocked = false;
                try
                {
                    EvoV.GameBridge.EvoVNatives.GetStateOfClosestDoorOfType(
                        modelHash, pos.X, pos.Y, pos.Z, out nativeLocked, out _);
                }
                catch
                {
                    // Default false if native query fails.
                }

                bool nextLocked = _devDoorLocks.Toggle(modelHash, pos.X, pos.Y, pos.Z, nativeLocked);
                EvoV.GameBridge.EvoVNatives.SetStateOfClosestDoorOfType(modelHash, pos.X, pos.Y, pos.Z, nextLocked, 0.0f, false);
                EvoV.GameBridge.EvoVNatives.SetLockedUnstreamedInDoorOfType(modelHash, pos.X, pos.Y, pos.Z, nextLocked);

                string doorName = EvoV.Shops.ShopCatalog.ResolveDoorDisplayName(modelHash, pos.X, pos.Y, pos.Z);
                string statusLabel = nextLocked ? "DIKUNCI" : "DIBUKA";
                string toastAction = nextLocked ? "dikunci" : "dibuka";
                EvoVToastTone toastTone = nextLocked ? EvoVToastTone.Info : EvoVToastTone.Success;
                EvoVToast.Post($"{doorName} {toastAction}.", toastTone, false);
                _logger?.Info(
                    ComponentName,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "DevToggleNearestDoorLock: {0} ({1}) hash={2} ({3}) pos=({4:F2}, {5:F2}, {6:F2})",
                        doorName,
                        statusLabel,
                        modelHash,
                        DoorScanFormatter.FormatHashHex(modelHash),
                        pos.X,
                        pos.Y,
                        pos.Z));

                return $"{doorName.ToUpperInvariant()} {statusLabel}";
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to toggle nearby door lock.", ex);
                return null;
            }
        }

        private static DoorScanCandidate BuildDoorScanCandidate(Prop prop, Vector3 playerPos, bool isAimed)
        {
            Vector3 pos = prop.Position;
            float dist = pos.DistanceTo(playerPos);
            float width = 0f;
            float depth = 0f;
            float height = 0f;

            try
            {
                prop.Model.GetDimensions(out Vector3 min, out Vector3 max);
                width = Math.Abs(max.X - min.X);
                depth = Math.Abs(max.Y - min.Y);
                height = Math.Abs(max.Z - min.Z);
            }
            catch
            {
                // Some custom MLO props may not report model dimensions cleanly.
            }

            int interiorId = EvoV.GameBridge.EvoVNatives.GetInteriorAtCoords(pos.X, pos.Y, pos.Z);
            return new DoorScanCandidate(
                prop.Model.Hash,
                pos.X, pos.Y, pos.Z,
                prop.Heading,
                dist,
                width, depth, height,
                interiorId,
                isAimed);
        }

        private void SaveConfigSafely()
        {
            try
            {
                _configStore.Save(_config);
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to persist config.json.", ex);
            }
        }

        internal void DumpStateSnapshotToLog()
        {
            if (_logger == null)
            {
                return;
            }

            try
            {
                var sb = new StringBuilder(512);
                sb.AppendLine("=== EvoV State Snapshot ===");
                sb.AppendLine(_logger.FormatDiagnosticsHeader());

                bool sandboxActive = CheckSandboxActive();
                CharacterProfile profile = GetActiveProfile();
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "SandboxActive={0} | ActiveProfile={1}",
                    sandboxActive,
                    profile != null
                        ? $"{profile.Id} ('{profile.Name}', {profile.Gender}, Cash={profile.Cash}, HP={profile.Health}, Armor={profile.Armor}, Weapons={profile.Weapons?.Count ?? 0})"
                        : "(none)"));

                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "Config: PedDensity={0:F2}, VehicleDensity={1:F2}, EnableWanted={2}, EnableDebugLog={3}, ShowDebugOverlay={4}, AutoSaveSec={5}, LastProfile={6}",
                    _config.PedDensity,
                    _config.VehicleDensity,
                    _config.EnableWanted,
                    _config.EnableDebugLog,
                    _config.ShowDebugOverlay,
                    _config.AutoSaveIntervalSeconds,
                    _config.LastActiveProfileId));

                if (_storySnapshot != null)
                {
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "StorySnapshot: Captured={0}, Model=0x{1:X8}, Pos=({2:F2}, {3:F2}, {4:F2}), Heading={5:F1}, HP={6}, Armor={7}",
                        _storySnapshot.IsCaptured,
                        unchecked((uint)_storySnapshot.ModelHash),
                        _storySnapshot.X,
                        _storySnapshot.Y,
                        _storySnapshot.Z,
                        _storySnapshot.Heading,
                        _storySnapshot.Health,
                        _storySnapshot.Armor));
                }

                Ped ped = Game.Player?.Character;
                if (ped != null && ped.Exists())
                {
                    Vector3 pos = ped.Position;
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "PlayerPed: Handle={0}, Model=0x{1:X8}, Pos=({2:F2}, {3:F2}, {4:F2}), Heading={5:F1}, HP={6}/{7}, Armor={8}, IsDead={9}",
                        ped.Handle,
                        unchecked((uint)ped.Model.Hash),
                        pos.X,
                        pos.Y,
                        pos.Z,
                        ped.Heading,
                        ped.Health,
                        ped.MaxHealth,
                        ped.Armor,
                        ped.IsDead));
                }
                else
                {
                    sb.AppendLine("PlayerPed: (unavailable)");
                }

                if (_scheduler != null)
                {
                    IReadOnlyList<ModuleDiagnostics> diagnostics = _scheduler.GetDiagnostics();
                    sb.AppendLine($"Modules ({diagnostics.Count}):");
                    for (int i = 0; i < diagnostics.Count; i++)
                    {
                        ModuleDiagnostics d = diagnostics[i];
                        sb.AppendLine(string.Format(
                            CultureInfo.InvariantCulture,
                            "  - {0}: Errors={1}, LastDurationMs={2}, LastError={3}",
                            d.Name,
                            d.ErrorCount,
                            d.LastDurationMs,
                            string.IsNullOrEmpty(d.LastError) ? "(none)" : d.LastError));
                    }
                }

                _logger.Info(ComponentName, sb.ToString().TrimEnd());
                EvoVToast.Post("~g~EvoV: State snapshot written to evov.log.", false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Failed to dump diagnostics state snapshot.", ex);
            }
        }

        private bool CheckSandboxActive()
        {
            return _isSandboxActive != null && _isSandboxActive();
        }

        private CharacterProfile GetActiveProfile()
        {
            return _getActiveProfile != null ? _getActiveProfile() : null;
        }
    }
}
