using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Core;
using EvoV.Diagnostics;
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
    public sealed class EvoVMainMenu : IMainMenuHubHost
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

        private readonly MainMenuHubUi _hubUi;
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
            Func<bool> devClearInventory = null)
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

        public bool IsMenuReopenSuppressed => _suppressMenuReopenOnDismiss;

        bool IMainMenuHubHost.IsSandboxActive => IsSandboxActive();

        CharacterProfile IMainMenuHubHost.ActiveProfile => GetActiveProfile();

        string IMainMenuHubHost.LastActiveProfileId => _config.LastActiveProfileId;

        float IMainMenuHubHost.PedDensity => MainMenuHubMath.QuantizeDensity(_config.PedDensity);

        float IMainMenuHubHost.VehicleDensity => MainMenuHubMath.QuantizeDensity(_config.VehicleDensity);

        bool IMainMenuHubHost.EnableWanted => _config.EnableWanted;

        bool IMainMenuHubHost.EnableDebugLog => _config.EnableDebugLog;

        bool IMainMenuHubHost.ShowDebugOverlay => _config.ShowDebugOverlay;

        string IMainMenuHubHost.ToggleMenuKey => _config.ToggleMenuKey;

        string IMainMenuHubHost.InventoryToggleKey => _config.InventoryToggleKey;

        string IMainMenuHubHost.CarryBodyKey => _config.CarryBodyKey;

        string IMainMenuHubHost.RestrainKey => _config.RestrainKey;

        int IMainMenuHubHost.AutoSaveIntervalSeconds => _config.AutoSaveIntervalSeconds;

        bool IMainMenuHubHost.EnableWeaponIntimidation => _config.EnableWeaponIntimidation;

        float IMainMenuHubHost.ThreatRadiusMeters => _config.ThreatRadiusMeters;

        float IMainMenuHubHost.NpcMaxHealthMultiplier => _config.NpcMaxHealthMultiplier;

        bool IMainMenuHubHost.EnableAiNpcChat => _config.EnableAiNpcChat;

        string IMainMenuHubHost.AiProvider => _config.AiProvider;

        string IMainMenuHubHost.AiModel => _config.AiModel;

        string IMainMenuHubHost.AiEndpointUrl => _config.AiEndpointUrl;

        bool IMainMenuHubHost.HasAiApiKey => !string.IsNullOrWhiteSpace(_config.AiApiKey);

        string IMainMenuHubHost.MaskedAiApiKey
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

        int IMainMenuHubHost.AiTimeoutMs => _config.AiTimeoutMs;

        bool IMainMenuHubHost.AiEnableThinking => _config.AiEnableThinking;

        bool IMainMenuHubHost.EnableBodyCarry => _config.EnableBodyCarry;

        float IMainMenuHubHost.CarryDistanceMeters => _config.CarryDistanceMeters;

        int IMainMenuHubHost.SurrenderLockSeconds => _config.SurrenderLockSeconds;

        int IMainMenuHubHost.RobberyCooldownMinutes => _config.RobberyCooldownMinutes;

        float IMainMenuHubHost.WoundedHealthFraction => _config.WoundedHealthFraction;

        int IMainMenuHubHost.WoundedSurrenderLockSeconds => _config.WoundedSurrenderLockSeconds;

        int IMainMenuHubHost.MaxLogFileSizeKb => _config.MaxLogFileSizeKb;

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

        IReadOnlyList<CharacterProfile> IMainMenuHubHost.ListProfiles()
        {
            return _profileStore.ListProfiles();
        }

        void IMainMenuHubHost.EnterSandbox()
        {
            _onEnterSandbox?.Invoke();
        }

        void IMainMenuHubHost.ExitSandbox()
        {
            _onExitSandbox?.Invoke();
        }

        void IMainMenuHubHost.OpenEditAppearance()
        {
            CharacterProfile active = GetActiveProfile();
            if (!IsSandboxActive() || active == null)
            {
                Notification.PostTicker("~y~EvoV: Enter Sandbox with a character first.", false);
                return;
            }

            if (_onOpenEditAppearance != null)
            {
                _onOpenEditAppearance(active);
                return;
            }

            _creatorMenu.OpenForEdit(
                active,
                _ => Notification.PostTicker("~g~EvoV: Character appearance updated.", false),
                () =>
                {
                    if (!_suppressMenuReopenOnDismiss)
                    {
                        Open();
                    }
                });
        }

        void IMainMenuHubHost.StartNewCharacter()
        {
            if (_onRequestNewCharacter != null)
            {
                _onRequestNewCharacter();
                return;
            }

            BeginNewCharacterCreator();
        }

        void IMainMenuHubHost.ActivateProfile(CharacterProfile profile)
        {
            if (profile == null)
            {
                return;
            }

            _config.LastActiveProfileId = profile.Id;
            SaveConfigSafely();
            _onActivateProfile?.Invoke(profile, false);
        }

        bool IMainMenuHubHost.DeleteProfile(CharacterProfile profile)
        {
            if (profile == null)
            {
                return false;
            }

            if (IsSandboxActive())
            {
                CharacterProfile active = GetActiveProfile();
                if (active != null && string.Equals(active.Id, profile.Id, StringComparison.OrdinalIgnoreCase))
                {
                    Notification.PostTicker("~y~EvoV: Exit Sandbox or switch profiles before deleting the active character.", false);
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
                    Notification.PostTicker($"~y~EvoV: Deleted character '{profile.Name}'.", false);
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Failed to delete profile '{profile.Id}'.", ex);
                Notification.PostTicker("~r~EvoV: Failed to delete profile.", true);
            }

            return false;
        }

        void IMainMenuHubHost.SetPedDensity(float value)
        {
            float quantized = MainMenuHubMath.QuantizeDensity(value);
            if (Math.Abs(quantized - _config.PedDensity) < 0.01f)
            {
                return;
            }

            _config.PedDensity = quantized;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetVehicleDensity(float value)
        {
            float quantized = MainMenuHubMath.QuantizeDensity(value);
            if (Math.Abs(quantized - _config.VehicleDensity) < 0.01f)
            {
                return;
            }

            _config.VehicleDensity = quantized;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetEnableWanted(bool enabled)
        {
            if (_config.EnableWanted == enabled)
            {
                return;
            }

            _config.EnableWanted = enabled;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetEnableDebugLog(bool enabled)
        {
            if (_config.EnableDebugLog == enabled)
            {
                return;
            }

            _config.EnableDebugLog = enabled;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetShowDebugOverlay(bool enabled)
        {
            if (_config.ShowDebugOverlay == enabled)
            {
                return;
            }

            _config.ShowDebugOverlay = enabled;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.DumpStateSnapshotToLog()
        {
            DumpStateSnapshotToLog();
        }

        void IMainMenuHubHost.SetToggleMenuKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(_config.ToggleMenuKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.ToggleMenuKey = key.Trim();
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetInventoryToggleKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(_config.InventoryToggleKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.InventoryToggleKey = key.Trim();
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetCarryBodyKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(_config.CarryBodyKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.CarryBodyKey = key.Trim();
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetRestrainKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(_config.RestrainKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.RestrainKey = key.Trim();
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetAutoSaveIntervalSeconds(int seconds)
        {
            int clamped = Math.Max(0, seconds);
            if (_config.AutoSaveIntervalSeconds == clamped)
            {
                return;
            }

            _config.AutoSaveIntervalSeconds = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetEnableWeaponIntimidation(bool enabled)
        {
            if (_config.EnableWeaponIntimidation == enabled)
            {
                return;
            }

            _config.EnableWeaponIntimidation = enabled;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetThreatRadiusMeters(float meters)
        {
            float clamped = Math.Max(1f, Math.Min(15f, meters));
            if (Math.Abs(_config.ThreatRadiusMeters - clamped) < 0.01f)
            {
                return;
            }

            _config.ThreatRadiusMeters = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetNpcMaxHealthMultiplier(float mult)
        {
            float clamped = Math.Max(1f, Math.Min(10f, mult));
            if (Math.Abs(_config.NpcMaxHealthMultiplier - clamped) < 0.01f)
            {
                return;
            }

            _config.NpcMaxHealthMultiplier = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetEnableBodyCarry(bool enabled)
        {
            if (_config.EnableBodyCarry == enabled)
            {
                return;
            }

            _config.EnableBodyCarry = enabled;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetCarryDistanceMeters(float meters)
        {
            float clamped = Math.Max(0.5f, Math.Min(5f, meters));
            if (Math.Abs(_config.CarryDistanceMeters - clamped) < 0.01f)
            {
                return;
            }

            _config.CarryDistanceMeters = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetSurrenderLockSeconds(int seconds)
        {
            int clamped = Math.Max(3, Math.Min(120, seconds));
            if (_config.SurrenderLockSeconds == clamped)
            {
                return;
            }

            _config.SurrenderLockSeconds = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetRobberyCooldownMinutes(int minutes)
        {
            int clamped = Math.Max(1, Math.Min(120, minutes));
            if (_config.RobberyCooldownMinutes == clamped)
            {
                return;
            }

            _config.RobberyCooldownMinutes = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetWoundedHealthFraction(float fraction)
        {
            float clamped = Math.Max(0.01f, Math.Min(0.5f, fraction));
            if (Math.Abs(_config.WoundedHealthFraction - clamped) < 0.005f)
            {
                return;
            }

            _config.WoundedHealthFraction = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetWoundedSurrenderLockSeconds(int seconds)
        {
            int clamped = Math.Max(1, Math.Min(120, seconds));
            if (_config.WoundedSurrenderLockSeconds == clamped)
            {
                return;
            }

            _config.WoundedSurrenderLockSeconds = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetMaxLogFileSizeKb(int kb)
        {
            int clamped = Math.Max(128, kb);
            if (_config.MaxLogFileSizeKb == clamped)
            {
                return;
            }

            _config.MaxLogFileSizeKb = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetEnableAiNpcChat(bool enabled)
        {
            if (_config.EnableAiNpcChat == enabled)
            {
                return;
            }

            _config.EnableAiNpcChat = enabled;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetAiProvider(string provider)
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

        bool IMainMenuHubHost.PasteAiApiKeyFromClipboard()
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

        void IMainMenuHubHost.ClearAiApiKey()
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

        void IMainMenuHubHost.SetAiModel(string model)
        {
            if (string.IsNullOrWhiteSpace(model) || string.Equals(_config.AiModel, model.Trim(), StringComparison.Ordinal))
            {
                return;
            }

            _config.AiModel = model.Trim();
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetAiTimeoutMs(int timeoutMs)
        {
            int clamped = Math.Max(1500, Math.Min(25000, timeoutMs));
            if (_config.AiTimeoutMs == clamped)
            {
                return;
            }

            _config.AiTimeoutMs = clamped;
            SaveConfigSafely();
        }

        void IMainMenuHubHost.SetAiEnableThinking(bool enabled)
        {
            if (_config.AiEnableThinking == enabled)
            {
                return;
            }

            _config.AiEnableThinking = enabled;
            SaveConfigSafely();
        }

        bool IMainMenuHubHost.ReloadConfigFromDisk()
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

        bool IMainMenuHubHost.SaveConfigNow()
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

        void IMainMenuHubHost.ResetConfigToDefault()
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
            _config.CarryBodyKey = def.CarryBodyKey;
            _config.RestrainKey = def.RestrainKey;
            _config.InventoryToggleKey = def.InventoryToggleKey;
            _config.CarryDistanceMeters = def.CarryDistanceMeters;
            _config.EnableDebugLog = def.EnableDebugLog;
            _config.ShowDebugOverlay = def.ShowDebugOverlay;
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
        }

        bool IMainMenuHubHost.DevAddCash(int delta)
        {
            return _devAddCash != null && _devAddCash(delta);
        }

        bool IMainMenuHubHost.DevResetCash()
        {
            return _devResetCash != null && _devResetCash();
        }

        bool IMainMenuHubHost.DevAddBank(int delta)
        {
            return _devAddBank != null && _devAddBank(delta);
        }

        bool IMainMenuHubHost.DevGiveItem(string itemName, int amount)
        {
            return _devGiveItem != null && _devGiveItem(itemName, amount);
        }

        bool IMainMenuHubHost.DevGiveWeapon(string weaponName, string ammoName, int ammoAmount)
        {
            return _devGiveWeapon != null && _devGiveWeapon(weaponName, ammoName, ammoAmount);
        }

        bool IMainMenuHubHost.DevRefillVitals()
        {
            return _devRefillVitals != null && _devRefillVitals();
        }

        bool IMainMenuHubHost.DevClearInventory()
        {
            return _devClearInventory != null && _devClearInventory();
        }

        string IMainMenuHubHost.DevLogCoordinates()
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
                Notification.PostTicker("~g~Koordinat:~s~ " + shortText, false);
                return shortText;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to log player coordinates.", ex);
                return null;
            }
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

        private void DumpStateSnapshotToLog()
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

                bool sandboxActive = IsSandboxActive();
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
                Notification.PostTicker("~g~EvoV: State snapshot written to evov.log.", false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Failed to dump diagnostics state snapshot.", ex);
            }
        }

        private bool IsSandboxActive()
        {
            return _isSandboxActive != null && _isSandboxActive();
        }

        private CharacterProfile GetActiveProfile()
        {
            return _getActiveProfile != null ? _getActiveProfile() : null;
        }
    }
}
