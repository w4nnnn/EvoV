using System;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Interiors;
using EvoV.Persistence;
using EvoV.Survival;
using GTA;
using GTA.Math;
using GTA.UI;

namespace EvoV.Phone
{
    /// <summary>
    /// Runtime smartphone module managing per-profile persistence, 2D overlay rendering,
    /// keyboard navigation, ped phone prop/animation, and automatic cash/bank activity logging.
    /// </summary>
    public sealed class PhoneModule : IEvoVModule, IDisposable
    {
        private const string ComponentName = "Phone";
        private const string PhoneAnimDict = "cellphone@";
        private const string PhoneAnimName = "cellphone_text_read_base";
        private const string PhonePropModelName = "prop_npc_phone_02";
        private const int RightHandBoneId = 28422;
        private const int UpperBodyLoopAnimFlag = 49;
        private const long BalancePollIntervalMs = 500;

        private readonly EvoVConfig _config;
        private readonly SurvivalStateService _survivalState;
        private readonly PhoneStore _store;
        private readonly Func<bool> _isBlocked;
        private readonly Func<PropertyModule> _propertyModuleProvider;
        private readonly EvoVLogger _logger;

        private readonly PhoneState _state;
        private readonly PhoneService _service;
        private readonly PhoneUi _ui;

        private string _loadedProfileId;
        private long _lastNowMs;
        private long _lastBalancePollMs;
        private bool _hasBalanceBaseline;
        private int _lastObservedCash;
        private int _lastObservedBank;
        private bool _isDirty;

        private int _phonePropHandle;
        private bool _isAnimPlaying;
        private bool _animDictRequested;
        private int _phonePropModelHash;

        public PhoneModule(
            EvoVConfig config,
            SurvivalStateService survivalState,
            PhoneStore store,
            Func<bool> isBlocked,
            EvoVLogger logger = null,
            Func<PropertyModule> propertyModuleProvider = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _isBlocked = isBlocked ?? (() => false);
            _propertyModuleProvider = propertyModuleProvider;
            _logger = logger;

            _state = new PhoneState();
            _ui = new PhoneUi();
            _service = new PhoneService(
                _state,
                clockProvider: GetFormattedClock,
                nowMsProvider: () => _lastNowMs,
                onDirty: MarkDirty,
                onPlayTone: PlayNotificationTone);
        }

        public string Name => ComponentName;

        public int IntervalMs => 0;

        public bool IsOpen => _state.IsOpen;

        public PhoneService Service => _service;

        public void OnSandboxEnter()
        {
            CleanupVisuals();
            _hasBalanceBaseline = false;
            _isDirty = false;

            CharacterProfile profile = _survivalState.ActiveProfile;
            _loadedProfileId = profile?.Id;

            if (!string.IsNullOrWhiteSpace(_loadedProfileId))
            {
                PhoneSaveData loaded = _store.Load(_loadedProfileId);
                _state.LoadSaveData(loaded);

                if (_state.EnsureWelcomeMessage(profile.Name, GetFormattedClock(), _lastNowMs))
                {
                    SaveIfDirty(force: true);
                }

                _lastObservedCash = Math.Max(0, profile.Cash);
                _lastObservedBank = Math.Max(0, profile.BankBalance);
                _hasBalanceBaseline = true;
            }
            else
            {
                _state.LoadSaveData(null);
            }

            _logger?.Debug(ComponentName, $"Phone module active for profile '{_loadedProfileId ?? "none"}'.");
        }

        public void OnSandboxExit()
        {
            SaveIfDirty(force: false);
            _state.Close(_lastNowMs);
            CleanupVisuals();
            _loadedProfileId = null;
            _hasBalanceBaseline = false;
        }

        public void Dispose()
        {
            SaveIfDirty(force: false);
            CleanupVisuals();
        }

        public void ToggleFromKeybind()
        {
            if (!_config.EnablePhone || _isBlocked())
            {
                return;
            }

            if (_state.IsOpen)
            {
                _state.Close(_lastNowMs);
                PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                CleanupVisuals();
                SaveIfDirty(force: false);
                return;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists() || !ped.IsAlive)
            {
                return;
            }

            _state.Open(_lastNowMs);
            PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
            SaveIfDirty(force: false);
        }

        public void CloseFromKeybind()
        {
            if (!_state.IsOpen)
            {
                return;
            }

            _state.Close(_lastNowMs);
            CleanupVisuals();
            SaveIfDirty(force: false);
        }

        /// <summary>
        /// Processes keyboard input while the smartphone overlay is open. Returns true if consumed.
        /// </summary>
        public bool HandleKeyDown(Keys key)
        {
            if (!_state.IsOpen)
            {
                return false;
            }

            switch (key)
            {
                case Keys.Up:
                    _state.NavigateUp();
                    PlayUiSound("NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    return true;

                case Keys.Down:
                    _state.NavigateDown();
                    PlayUiSound("NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    return true;

                case Keys.Left:
                    _state.NavigateLeft();
                    PlayUiSound("NAV_LEFT_RIGHT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    return true;

                case Keys.Right:
                    _state.NavigateRight();
                    PlayUiSound("NAV_LEFT_RIGHT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    return true;

                case Keys.Enter:
                case Keys.Space:
                    PhoneActionResult act = _state.Activate();
                    HandleActionResult(act);
                    return true;

                case Keys.Back:
                case Keys.Escape:
                    PhoneActionResult back = _state.GoBack(_lastNowMs);
                    HandleActionResult(back);
                    return true;

                case Keys.Delete:
                    if (_state.DeleteSelectedOrOpenMessage())
                    {
                        PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                        MarkDirty();
                        SaveIfDirty(force: false);
                    }
                    return true;

                default:
                    return false;
            }
        }

        public void Update(long nowMs)
        {
            _lastNowMs = nowMs;

            if (!_config.EnablePhone)
            {
                if (_state.IsOpen)
                {
                    CloseFromKeybind();
                }

                return;
            }

            // Always suppress native GTA Story Mode phone control in sandbox.
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Phone, true);

            Ped ped = Game.Player?.Character;
            bool pedInvalid = ped == null || !ped.Exists() || !ped.IsAlive;
            if (_state.IsOpen && (pedInvalid || _isBlocked() || Game.IsPaused))
            {
                CloseFromKeybind();
            }

            if (nowMs - _lastBalancePollMs >= BalancePollIntervalMs)
            {
                _lastBalancePollMs = nowMs;
                PollBalanceTransactions();
                SaveIfDirty(force: false);
            }

            if (_state.IsOpen)
            {
                SuppressPhoneNavigationControls();
                UpdatePedPhoneVisuals(ped);
            }
            else if (_isAnimPlaying || _phonePropHandle != 0)
            {
                CleanupVisuals();
            }

            if (Game.IsPaused || GTA.UI.Screen.IsFadedOut)
            {
                return;
            }

            CharacterProfile profile = _survivalState.ActiveProfile;
            int bankBalance = profile != null ? Math.Max(0, profile.BankBalance) : 0;
            int cashBalance = profile != null ? Math.Max(0, profile.Cash) : 0;

            _ui.Draw(
                _state,
                nowMs,
                GetFormattedClock(),
                PhoneLabels.FormatDayOfWeek(EvoVNatives.GetClockDayOfWeek()),
                bankBalance,
                cashBalance,
                _propertyModuleProvider?.Invoke()?.Service);
        }

        private void HandleActionResult(PhoneActionResult result)
        {
            if (result.DataChanged)
            {
                MarkDirty();
                SaveIfDirty(force: false);
            }

            switch (result.Kind)
            {
                case PhoneActionKind.UiClick:
                    PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    break;

                case PhoneActionKind.PlayTonePreview:
                    PlayNotificationTone(result.PreviewTone);
                    break;

                case PhoneActionKind.SetWaypoint:
                    EvoVNatives.SetNewWaypoint(result.WaypointX, result.WaypointY);
                    PlayUiSound("WAYPOINT_SET", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    string label = string.IsNullOrWhiteSpace(result.WaypointLabel) ? "lokasi pesan" : result.WaypointLabel;
                    Notification.PostTicker($"~g~EvoV Mobile: Waypoint ditandai ke {label}.", false);
                    break;

                case PhoneActionKind.PropertyViewOrWaypoint:
                    PropertyModule propView = _propertyModuleProvider?.Invoke();
                    if (propView != null && propView.TryStartViewingOrWaypoint(result.PropertyId, out _))
                    {
                        PlayUiSound("WAYPOINT_SET", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    else
                    {
                        PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.PropertyRentOrExtend:
                    PropertyModule propRent = _propertyModuleProvider?.Invoke();
                    if (propRent != null && propRent.TryRentOrExtend(result.PropertyId, out _))
                    {
                        PlayUiSound("PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET");
                        SyncObservedBalancesAfterExplicitTransaction();
                    }
                    else
                    {
                        PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.PropertyBuy:
                    PropertyModule propBuy = _propertyModuleProvider?.Invoke();
                    if (propBuy != null && propBuy.TryBuy(result.PropertyId, out _))
                    {
                        PlayUiSound("PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET");
                        SyncObservedBalancesAfterExplicitTransaction();
                    }
                    else
                    {
                        PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.Closed:
                    PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    CleanupVisuals();
                    SaveIfDirty(force: false);
                    break;
            }
        }

        private void SyncObservedBalancesAfterExplicitTransaction()
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile != null)
            {
                _lastObservedCash = Math.Max(0, profile.Cash);
                _lastObservedBank = Math.Max(0, profile.BankBalance);
                _hasBalanceBaseline = true;
            }
        }

        private void PollBalanceTransactions()
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile == null)
            {
                return;
            }

            int currentCash = Math.Max(0, profile.Cash);
            int currentBank = Math.Max(0, profile.BankBalance);

            if (!_hasBalanceBaseline)
            {
                _lastObservedCash = currentCash;
                _lastObservedBank = currentBank;
                _hasBalanceBaseline = true;
                return;
            }

            int cashDelta = currentCash - _lastObservedCash;
            if (cashDelta != 0)
            {
                _lastObservedCash = currentCash;
                _service.RecordTransaction(cashDelta > 0 ? "Kas Masuk" : "Pembelian / Keluar", cashDelta, isBankAccount: false);
            }

            int bankDelta = currentBank - _lastObservedBank;
            if (bankDelta != 0)
            {
                _lastObservedBank = currentBank;
                _service.RecordTransaction(bankDelta > 0 ? "Setoran Bank" : "Debit Bank", bankDelta, isBankAccount: true);
            }
        }

        private static void SuppressPhoneNavigationControls()
        {
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.PhoneUp, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.PhoneDown, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.PhoneLeft, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.PhoneRight, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.PhoneSelect, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.PhoneCancel, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPause, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPauseAlternate, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Attack, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Attack2, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Aim, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelNext, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelPrev, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.SelectNextWeapon, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.SelectPrevWeapon, true);
        }

        private void UpdatePedPhoneVisuals(Ped ped)
        {
            if (ped == null || !ped.Exists())
            {
                return;
            }

            bool canHoldPhone =
                !ped.IsInVehicle() &&
                !ped.IsSwimming &&
                !ped.IsSwimmingUnderWater &&
                !ped.IsRagdoll &&
                !ped.IsClimbing;

            if (!canHoldPhone)
            {
                CleanupVisuals();
                return;
            }

            if (!_isAnimPlaying)
            {
                if (!_animDictRequested)
                {
                    EvoVNatives.RequestAnimDict(PhoneAnimDict);
                    _animDictRequested = true;
                }

                if (EvoVNatives.HasAnimDictLoaded(PhoneAnimDict))
                {
                    EvoVNatives.TaskPlayAnim(
                        ped.Handle,
                        PhoneAnimDict,
                        PhoneAnimName,
                        4.0f,
                        -4.0f,
                        -1,
                        UpperBodyLoopAnimFlag,
                        0f);
                    _isAnimPlaying = true;
                }
            }

            if (_phonePropHandle == 0)
            {
                if (_phonePropModelHash == 0)
                {
                    _phonePropModelHash = unchecked((int)EvoVNatives.GetHashKey(PhonePropModelName));
                }

                if (_phonePropModelHash != 0)
                {
                    if (!EvoVNatives.HasModelLoaded(_phonePropModelHash))
                    {
                        EvoVNatives.RequestModel(_phonePropModelHash);
                    }
                    else
                    {
                        Vector3 pos = ped.Position;
                        int prop = EvoVNatives.CreateObject(_phonePropModelHash, pos, isNetwork: false, netMissionEntity: false, doorFlag: false);
                        if (prop != 0)
                        {
                            int boneIndex = EvoVNatives.GetPedBoneIndex(ped.Handle, RightHandBoneId);
                            EvoVNatives.AttachEntityToEntity(
                                prop,
                                ped.Handle,
                                boneIndex,
                                Vector3.Zero,
                                Vector3.Zero);
                            _phonePropHandle = prop;
                        }

                        EvoVNatives.SetModelAsNoLongerNeeded(_phonePropModelHash);
                    }
                }
            }
        }

        private void CleanupVisuals()
        {
            if (_phonePropHandle != 0)
            {
                try
                {
                    EvoVNatives.DeleteEntity(_phonePropHandle);
                }
                catch
                {
                    // Ignore cleanup failures during script abort/unload.
                }

                _phonePropHandle = 0;
            }

            if (_isAnimPlaying)
            {
                try
                {
                    Ped ped = Game.Player?.Character;
                    if (ped != null && ped.Exists())
                    {
                        EvoVNatives.StopAnimTask(ped.Handle, PhoneAnimDict, PhoneAnimName, -4.0f);
                    }
                }
                catch
                {
                    // Ignore cleanup failures during script abort/unload.
                }

                _isAnimPlaying = false;
            }

            if (_animDictRequested)
            {
                try
                {
                    EvoVNatives.RemoveAnimDict(PhoneAnimDict);
                }
                catch
                {
                    // Ignore cleanup failures during script abort/unload.
                }

                _animDictRequested = false;
            }
        }

        private void PlayNotificationTone(PhoneToneId tone)
        {
            switch (tone)
            {
                case PhoneToneId.ClassicBeep:
                    EvoVNatives.PlaySoundFrontend(-1, "Text_Arrive_Tone", "Phone_SoundSet_Default", true);
                    break;
                case PhoneToneId.SubtleClick:
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    break;
                default:
                    EvoVNatives.PlaySoundFrontend(-1, "Menu_Accept", "Phone_SoundSet_Default", true);
                    break;
            }
        }

        private void PlayUiSound(string audioName, string audioRef)
        {
            if (_state.Settings.SilentMode)
            {
                return;
            }

            EvoVNatives.PlaySoundFrontend(-1, audioName, audioRef, true);
        }

        private static string GetFormattedClock()
        {
            return PhoneLabels.FormatClock(EvoVNatives.GetClockHours(), EvoVNatives.GetClockMinutes());
        }

        private void MarkDirty()
        {
            _isDirty = true;
        }

        private void SaveIfDirty(bool force)
        {
            if ((!_isDirty && !force) || string.IsNullOrWhiteSpace(_loadedProfileId))
            {
                return;
            }

            _store.Save(_loadedProfileId, _state.ExportSaveData());
            _isDirty = false;
        }
    }
}
