using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Gangs;
using EvoV.GameBridge;
using EvoV.Interiors;
using EvoV.Overlay;
using EvoV.Persistence;
using EvoV.Shops;
using EvoV.Survival;
using GTA;
using GTA.Math;
using GTA.UI;
using EvoV.UI;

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
        private readonly Func<ShopBusinessService> _shopBusinessServiceProvider;
        private readonly Func<string, bool> _openBusinessRemotePortalHandler;
        private readonly Func<GangModule> _gangModuleProvider;
        private readonly Func<bool> _hasPhoneProvider;
        private readonly EvoVLogger _logger;

        private readonly PhoneState _state;
        private readonly PhoneService _service;
        private readonly PhoneUi _ui;
        private readonly EvoVUiCanvas _browserCursorCanvas = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _browserOverlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private bool _waitBrowserAcceptRelease;
        private OverlayBridgeServer _overlayBridge;
        private string _lastOverlayPhoneJson;
        private bool _overlayPhoneSent;

        private string _loadedProfileId;
        private long _lastNowMs;
        private long _lastBalancePollMs;
        private bool _hasBalanceBaseline;
        private int _lastObservedBank;
        private bool _isDirty;

        private int _phonePropHandle;
        private bool _isAnimPlaying;
        private bool _animDictRequested;
        private int _phonePropModelHash;

        private readonly Random _rng = new Random();
        private int _activeRingSoundId = -1;
        private PendingCallChat _pendingCallChat;
        private readonly List<PendingSmsReply> _pendingSmsReplies = new List<PendingSmsReply>();

        private sealed class PendingCallChat
        {
            public string ContactId;
            public string PlayerLine;
            public Task<PhoneNpcReply> Task;
        }

        private sealed class PendingSmsReply
        {
            public PhoneNpcContact Contact;
            public long ReadyAfterMs;
            public Task<PhoneNpcReply> Task;
        }

        public PhoneModule(
            EvoVConfig config,
            SurvivalStateService survivalState,
            PhoneStore store,
            Func<bool> isBlocked,
            EvoVLogger logger = null,
            Func<PropertyModule> propertyModuleProvider = null,
            Func<bool> hasPhoneProvider = null,
            string storageRoot = null,
            Func<ShopBusinessService> shopBusinessServiceProvider = null,
            Func<string, bool> openBusinessRemotePortalHandler = null,
            Func<GangModule> gangModuleProvider = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _isBlocked = isBlocked ?? (() => false);
            _propertyModuleProvider = propertyModuleProvider;
            _shopBusinessServiceProvider = shopBusinessServiceProvider;
            _openBusinessRemotePortalHandler = openBusinessRemotePortalHandler;
            _gangModuleProvider = gangModuleProvider;
            _hasPhoneProvider = hasPhoneProvider ?? (() => true);
            _logger = logger;

            _state = new PhoneState
            {
                PropertyStatusResolver = id => _propertyModuleProvider?.Invoke()?.Service?.GetAccessStatus(id) ?? PropertyAccessStatus.Locked,
                BusinessStatusResolver = id => _shopBusinessServiceProvider?.Invoke()?.GetStatus(id) ?? ShopBusinessStatus.Available,
                GangServiceProvider = () => _gangModuleProvider?.Invoke()?.Service
            };
            _ui = new PhoneUi(storageRoot);
            _service = new PhoneService(
                _state,
                clockProvider: GetFormattedClock,
                nowMsProvider: () => _lastNowMs,
                onDirty: MarkDirty,
                onPlayTone: PlayNotificationTone,
                hasPhoneProvider: _hasPhoneProvider);
        }

        public string Name => ComponentName;

        public int IntervalMs => 0;

        public bool IsOpen => _state.IsOpen;

        public bool IsTypingInput => _state.IsOpen && _state.IsTypingInput;

        public bool IsPhoneVisuallyActive(long nowMs) => _state.IsOpen || (nowMs - _closedAtMs) < 380;

        public void ForceHideOverlayOnPause()
        {
            if (_state.IsOpen)
            {
                CloseFromKeybind();
            }

            HideOverlayPhoneIfNeeded(isSandboxActive: true);
        }

        private long _closedAtMs = -10000;

        public PhoneService Service => _service;

        public void SetOverlayBridge(OverlayBridgeServer bridge)
        {
            _overlayBridge = bridge;
            _lastOverlayPhoneJson = null;
            _overlayPhoneSent = false;
        }

        private void HideOverlayPhoneIfNeeded(bool isSandboxActive)
        {
            _browserOverlaySession.ApplyGameState(false);
            _browserOverlaySession.ResetCache();
            _waitBrowserAcceptRelease = false;

            if (!_overlayPhoneSent)
            {
                return;
            }

            _overlayPhoneSent = false;
            _lastOverlayPhoneJson = null;
            if (_overlayBridge != null && _overlayBridge.HasConnectedClients)
            {
                _overlayBridge.BroadcastJson(OverlayPhoneSnapshot.BuildHiddenJson(isSandboxActive));
            }
        }

        public Func<PhoneNpcContact, bool> NpcContactCallHandler { get; set; }

        public Func<PhoneNpcContact, string, Task<PhoneNpcReply>> NpcContactPhoneChatHandler { get; set; }

        public Func<PhoneNpcContact, string, Task<PhoneNpcReply>> NpcContactSmsHandler { get; set; }

        public Action<string, PhoneNpcReply> NpcContactOutcomeHandler { get; set; }

        public void DeleteProfile(string profileId)
        {
            _store.Delete(profileId);
        }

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
            _pendingCallChat = null;
            _pendingSmsReplies.Clear();
            HideOverlayPhoneIfNeeded(isSandboxActive: false);
            CleanupVisuals();
            _loadedProfileId = null;
            _hasBalanceBaseline = false;
        }

        public void Dispose()
        {
            SaveIfDirty(force: false);
            HideOverlayPhoneIfNeeded(isSandboxActive: false);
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

            if (!_hasPhoneProvider())
            {
                EvoVToast.Post("~y~EvoV: Kamu tidak punya HP. Beli di toko kelontong.", false);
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
            _closedAtMs = _lastNowMs;
            CleanupVisuals();
            SaveIfDirty(force: false);
        }

        /// <summary>
        /// Processes keyboard input while the smartphone overlay is open. Returns true if consumed.
        /// </summary>
        public bool HandleKeyDown(Keys key, bool shift = false)
        {
            if (!_state.IsOpen)
            {
                return false;
            }

            if (_state.IsTypingInput)
            {
                return HandleTypingKeyDown(key, shift);
            }

            if (key == Keys.M && (_state.CurrentScreen == PhoneScreen.ContactsList || _state.CurrentScreen == PhoneScreen.ContactDetail))
            {
                if (_state.TryStartSmsFromCurrentScreen())
                {
                    PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    return true;
                }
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
                    PhoneActionResult act = _state.Activate();
                    HandleActionResult(act);
                    return true;

                case Keys.Back:
                case Keys.Escape:
                    bool wasOpenBeforeBack = _state.IsOpen;
                    PhoneActionResult back = _state.GoBack(_lastNowMs);
                    if (wasOpenBeforeBack && !_state.IsOpen)
                    {
                        _closedAtMs = _lastNowMs;
                    }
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
            bool hasPhone = _hasPhoneProvider();
            bool pedInvalid = ped == null || !ped.Exists() || !ped.IsAlive;
            if (_state.IsOpen && (!hasPhone || pedInvalid || _isBlocked() || Game.IsPaused))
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
                if (_state.IsTypingInput)
                {
                    EvoVNatives.DisableAllControlActions(0);
                }
                else
                {
                    SuppressPhoneNavigationControls();
                }

                UpdatePedPhoneVisuals(ped);
                UpdateActiveCall(nowMs);
            }
            else if (_isAnimPlaying || _phonePropHandle != 0)
            {
                CleanupVisuals();
            }

            PollPendingCallChat();
            PollPendingSmsReplies(nowMs);

            if (!hasPhone || Game.IsPaused || GTA.UI.Screen.IsFadedOut)
            {
                HideOverlayPhoneIfNeeded(isSandboxActive: true);
                return;
            }

            CharacterProfile profile = _survivalState.ActiveProfile;
            int bankBalance = profile != null ? Math.Max(0, profile.BankBalance) : 0;
            int cashBalance = profile != null ? Math.Max(0, profile.Cash) : 0;
            string clockText = GetFormattedClock();
            string dayText = PhoneLabels.FormatDayOfWeek(EvoVNatives.GetClockDayOfWeek());
            PropertyService propertyService = _propertyModuleProvider?.Invoke()?.Service;
            ShopBusinessService businessService = _shopBusinessServiceProvider?.Invoke();
            GangService gangService = _gangModuleProvider?.Invoke()?.Service;

            bool overlayConnected = _overlayBridge != null && _overlayBridge.HasConnectedClients;
            if (overlayConnected)
            {
                bool overlayOpen = _state.IsOpen && OverlayPhoneSnapshot.IsOverlaySupportedScreen(_state.CurrentScreen);
                bool hasBanner = !_state.IsOpen && _state.GetActiveBanner(nowMs) != null;

                if (overlayOpen || hasBanner)
                {
                    bool landscapeBrowser = overlayOpen && _state.IsLandscapeBrowserScreen;
                    int cursorXNorm = 5000;
                    int cursorYNorm = 5000;
                    bool cursorLeft = false;
                    bool cursorRight = false;
                    int cursorWheel = 0;

                    if (landscapeBrowser)
                    {
                        _browserOverlaySession.ApplyGameState(true);
                        DrainBrowserOverlayCommands(nowMs);
                        if (_state.IsOpen && _state.IsLandscapeBrowserScreen)
                        {
                            _browserCursorCanvas.BeginFrame(_waitBrowserAcceptRelease, out _waitBrowserAcceptRelease, useVirtualCursor: true);
                            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.FrontendPauseAlternate))
                            {
                                _state.ExitBrowserToHome();
                                PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                                landscapeBrowser = false;
                                _browserOverlaySession.ApplyGameState(false);
                                _browserOverlaySession.ResetCache();
                            }
                            else
                            {
                                float screenW = 1080f * Math.Max(1f, GTA.UI.Screen.AspectRatio);
                                cursorXNorm = EvoVMath.ClampInt((int)Math.Round((_browserCursorCanvas.Cursor.X / screenW) * 10000f), 0, 10000);
                                cursorYNorm = EvoVMath.ClampInt((int)Math.Round((_browserCursorCanvas.Cursor.Y / 1080f) * 10000f), 0, 10000);
                                cursorLeft = _browserCursorCanvas.LeftPressed;
                                cursorRight = EvoVNatives.IsDisabledControlPressed(0, (int)GTA.Control.CursorCancel);
                                cursorWheel = _browserCursorCanvas.ScrollUp ? 120 : (_browserCursorCanvas.ScrollDown ? -120 : 0);
                            }
                        }
                        else
                        {
                            landscapeBrowser = false;
                            _browserOverlaySession.ApplyGameState(false);
                            _browserOverlaySession.ResetCache();
                        }
                    }
                    else
                    {
                        _browserOverlaySession.ApplyGameState(false);
                        _browserOverlaySession.ResetCache();
                        _waitBrowserAcceptRelease = false;
                    }

                    // Re-read balances in case a browser click just bought/rented a property
                    profile = _survivalState.ActiveProfile;
                    bankBalance = profile != null ? Math.Max(0, profile.BankBalance) : 0;
                    cashBalance = profile != null ? Math.Max(0, profile.Cash) : 0;

                    float? playerX = null;
                    float? playerY = null;
                    if (_state.IsOpen && _state.CurrentScreen == PhoneScreen.GangsHub && _state.GangsTabIndex == 1)
                    {
                        Ped player = Game.Player?.Character;
                        if (player != null && player.Exists())
                        {
                            GTA.Math.Vector3 pos = player.Position;
                            playerX = pos.X;
                            playerY = pos.Y;
                        }
                    }

                    string weatherName = "Clear";
                    string streetName = "Los Santos";
                    string zoneName = "San Andreas";
                    try
                    {
                        weatherName = World.Weather.ToString();
                    }
                    catch
                    {
                        weatherName = "Clear";
                    }

                    if (_state.IsOpen)
                    {
                        try
                        {
                            Ped p = Game.Player?.Character;
                            if (p != null && p.Exists())
                            {
                                GTA.Math.Vector3 pos = p.Position;
                                string s = World.GetStreetName(pos);
                                if (!string.IsNullOrWhiteSpace(s))
                                {
                                    streetName = s.Trim();
                                }
                                string zCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);
                                string zFmt = EvoV.AI.NpcInteractionLabels.FormatZoneName(zCode);
                                if (!string.IsNullOrWhiteSpace(zFmt))
                                {
                                    zoneName = zFmt.Trim();
                                }
                            }
                        }
                        catch
                        {
                            // Keep safe fallback names
                        }
                    }

                    string json = OverlayPhoneSnapshot.BuildJson(
                        isSandboxActive: true,
                        state: _state,
                        nowMs: nowMs,
                        clockText: clockText,
                        dayText: dayText,
                        bankBalance: bankBalance,
                        cashBalance: cashBalance,
                        propertyService: propertyService,
                        businessService: businessService,
                        gangService: gangService,
                        playerX: playerX,
                        playerY: playerY,
                        backupSquadSize: GangModule.DefaultBackupSquadSize,
                        weatherName: weatherName,
                        streetName: streetName,
                        zoneName: zoneName);
                    if (!string.Equals(json, _lastOverlayPhoneJson, StringComparison.Ordinal))
                    {
                        _lastOverlayPhoneJson = json;
                        _overlayPhoneSent = true;
                        _overlayBridge.BroadcastJson(json);
                    }

                    if (landscapeBrowser)
                    {
                        _browserOverlaySession.SyncCursor(
                            _overlayBridge,
                            nowMs,
                            cursorXNorm,
                            cursorYNorm,
                            cursorLeft,
                            cursorRight,
                            cursorWheel);
                    }
                    return;
                }

                HideOverlayPhoneIfNeeded(isSandboxActive: true);
                if (!_state.IsOpen)
                {
                    return;
                }
            }

            _ui.Draw(
                _state,
                nowMs,
                clockText,
                dayText,
                bankBalance,
                cashBalance,
                propertyService,
                businessService,
                gangService);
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
                    EvoVToast.Post($"~g~EvoV Mobile: Waypoint ditandai ke {label}.", false);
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

                case PhoneActionKind.StartSmsCompose:
                    PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    break;

                case PhoneActionKind.CallNpcContact:
                    PhoneNpcContact contact = _state.FindContact(result.ContactId);
                    if (contact != null)
                    {
                        _pendingCallChat = null;
                        _state.StartCall(contact.Id, _lastNowMs);
                        if (_state.Settings.AirplaneMode)
                        {
                            StopRingSound();
                            _state.SetCallBusy("Mode Pesawat aktif. Matikan di Settings untuk menelepon.");
                            PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                        }
                        else
                        {
                            StartRingSound();
                        }
                    }
                    else
                    {
                        PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.CallActionMeet:
                    PhoneNpcContact meetContact = _state.FindContact(result.ContactId);
                    if (meetContact != null && !_state.ActiveCallMeetRequested)
                    {
                        if (NpcContactCallHandler != null && NpcContactCallHandler(meetContact))
                        {
                            PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                            _state.MarkCallMeetRequested("Siap, tunggu sebentar ya. Saya jalan ke arah lokasimu sekarang!");
                        }
                        else
                        {
                            PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                            _state.SetCallDialogue(null, "Maaf, saya lagi susah ke sana sekarang.");
                        }
                    }
                    else
                    {
                        PlayUiSound("NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.CallActionChat:
                    PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    break;

                case PhoneActionKind.CallActionHangup:
                    StopRingSound();
                    _pendingCallChat = null;
                    PlayUiSound("Hang_Up", "Phone_SoundSet_Default");
                    break;

                case PhoneActionKind.Closed:
                    StopRingSound();
                    _pendingCallChat = null;
                    PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    CleanupVisuals();
                    SaveIfDirty(force: false);
                    break;

                case PhoneActionKind.OpenBusinessRemotePortal:
                    if (_openBusinessRemotePortalHandler != null && !string.IsNullOrWhiteSpace(result.PropertyId))
                    {
                        StopRingSound();
                        _pendingCallChat = null;
                        _state.Close(_lastNowMs);
                        CleanupVisuals();
                        SaveIfDirty(force: false);
                        if (_openBusinessRemotePortalHandler(result.PropertyId))
                        {
                            PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                        }
                        else
                        {
                            PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                        }
                    }
                    else
                    {
                        PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.GangJoinFaction:
                    {
                        GangModule gangMod = _gangModuleProvider?.Invoke();
                        bool ok = gangMod != null && gangMod.JoinFaction(result.PropertyId).Success;
                        PlayUiSound(ok ? "SELECT" : "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.GangCreateCustom:
                    {
                        GangModule gangMod = _gangModuleProvider?.Invoke();
                        bool ok = gangMod != null && gangMod.CreateCustomGang(result.PropertyId ?? "EvoV Syndicate").Success;
                        PlayUiSound(ok ? "SELECT" : "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.GangLeave:
                    {
                        GangModule gangMod = _gangModuleProvider?.Invoke();
                        bool ok = gangMod != null && gangMod.LeaveGang().Success;
                        PlayUiSound(ok ? "SELECT" : "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.GangToggleIncomeMode:
                    {
                        GangModule gangMod = _gangModuleProvider?.Invoke();
                        if (gangMod != null)
                        {
                            gangMod.ToggleIncomeMode();
                            PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                        }
                    }
                    break;

                case PhoneActionKind.GangCollectDirtyCash:
                    {
                        GangModule gangMod = _gangModuleProvider?.Invoke();
                        bool ok = gangMod != null && gangMod.TryCollectDirtyCash();
                        PlayUiSound(ok ? "SELECT" : "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.GangCallBackup:
                    {
                        GangModule gangMod = _gangModuleProvider?.Invoke();
                        bool ok = gangMod != null && gangMod.TryCallBackup(_lastNowMs).Success;
                        PlayUiSound(ok ? "SELECT" : "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    break;

                case PhoneActionKind.GangUpgradeOrWaypointZone:
                    {
                        GangModule gangMod = _gangModuleProvider?.Invoke();
                        if (gangMod != null && !string.IsNullOrWhiteSpace(result.PropertyId))
                        {
                            TurfZoneState zst = gangMod.Service.GetZoneState(result.PropertyId);
                            bool isOwned = zst != null &&
                                string.Equals(zst.OwnerGangId, gangMod.Service.PlayerGangId, StringComparison.OrdinalIgnoreCase);
                            bool ok;
                            if (isOwned && zst.StrengthLevel < GangService.MaxStrengthLevel)
                            {
                                ok = gangMod.UpgradeZone(result.PropertyId).Success;
                            }
                            else if (!isOwned)
                            {
                                ok = gangMod.TryStartZoneAttack(result.PropertyId, _lastNowMs).Success;
                            }
                            else
                            {
                                ok = gangMod.SetZoneWaypoint(result.PropertyId);
                            }

                            PlayUiSound(ok ? "SELECT" : "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                        }
                    }
                    break;
            }
        }

        private void SyncObservedBalancesAfterExplicitTransaction()
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile != null)
            {
                _lastObservedBank = Math.Max(0, profile.BankBalance);
                _hasBalanceBaseline = true;
            }
        }

        /// <summary>
        /// Records a named bank transaction from another module (such as ATM or
        /// money laundering) and syncs the balance observer baseline to prevent duplicate entries.
        /// </summary>
        public void RecordExternalTransaction(string title, int delta, bool isBankAccount)
        {
            if (delta == 0 || !isBankAccount)
            {
                return;
            }

            _service.RecordTransaction(title, delta, isBankAccount: true);
            SyncObservedBalancesAfterExplicitTransaction();
            SaveIfDirty(force: false);
        }

        private void PollBalanceTransactions()
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile == null)
            {
                return;
            }

            int currentBank = Math.Max(0, profile.BankBalance);

            if (!_hasBalanceBaseline)
            {
                _lastObservedBank = currentBank;
                _hasBalanceBaseline = true;
                return;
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
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.MeleeAttackLight, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.MeleeAttackHeavy, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.MeleeAttackAlternate, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.MeleeAttack1, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.MeleeAttack2, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Reload, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.VehicleCinCam, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.InteractionMenu, true);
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
            StopRingSound();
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

        private bool HandleTypingKeyDown(Keys key, bool shift)
        {
            if (key == Keys.Escape)
            {
                _state.CancelTyping();
                PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                return true;
            }

            if (key == Keys.Back)
            {
                _state.BackspaceInput();
                return true;
            }

            if (key == Keys.Delete && _state.CurrentScreen == PhoneScreen.MessageDetail && string.IsNullOrEmpty(_state.InputBuffer))
            {
                if (_state.DeleteSelectedOrOpenMessage())
                {
                    _state.CancelTyping();
                    PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    MarkDirty();
                    SaveIfDirty(force: false);
                }

                return true;
            }

            if (key == Keys.Enter)
            {
                PhoneScreen screenBefore = _state.CurrentScreen;
                string smsTargetId = _state.SmsComposeContactId;
                string callTargetId = _state.ActiveCallContactId;
                string text = _state.CompleteTypingAndTakeText();

                if (string.IsNullOrEmpty(text))
                {
                    if (screenBefore == PhoneScreen.MessageDetail)
                    {
                        PhoneMessage openMsg = _state.GetOpenMessage();
                        if (openMsg != null && openMsg.HasWaypoint)
                        {
                            HandleActionResult(_state.Activate());
                            return true;
                        }

                        return true;
                    }

                    PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    return true;
                }

                if (screenBefore == PhoneScreen.SmsCompose || screenBefore == PhoneScreen.MessageDetail)
                {
                    SubmitOutgoingSms(smsTargetId, text);
                }
                else if (screenBefore == PhoneScreen.ActiveCall)
                {
                    SubmitCallChat(callTargetId, text);
                }

                return true;
            }

            char ch = KeyboardInputMapper.MapKeyToAscii(key, shift);
            if (ch != '\0')
            {
                _state.AppendInputChar(ch);
            }

            return true;
        }

        private void SubmitOutgoingSms(string contactId, string text)
        {
            PhoneNpcContact contact = _state.FindContact(contactId);
            if (contact == null)
            {
                PlayUiSound("ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                return;
            }

            _service.PushMessage(
                "Kamu -> " + contact.Name,
                text,
                contactId: contact.Id,
                suppressNotification: true);
            PlayUiSound("Menu_Accept", "Phone_SoundSet_Default");

            if (_state.Settings.AirplaneMode)
            {
                EvoVToast.Post("~y~EvoV Mobile: Mode Pesawat aktif, SMS tidak terkirim.", false);
                return;
            }

            if (NpcContactSmsHandler != null)
            {
                long delayMs = 2400L + _rng.Next(0, 1400);
                _pendingSmsReplies.Add(new PendingSmsReply
                {
                    Contact = contact,
                    ReadyAfterMs = _lastNowMs + delayMs,
                    Task = NpcContactSmsHandler(contact, text)
                });
            }
        }

        private void SubmitCallChat(string contactId, string text)
        {
            PhoneNpcContact contact = _state.FindContact(contactId);
            if (contact == null || _state.ActiveCallPhase != PhoneCallPhase.Connected)
            {
                return;
            }

            PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
            _state.SetCallWaitingAi(true, text);

            if (NpcContactPhoneChatHandler != null)
            {
                _pendingCallChat = new PendingCallChat
                {
                    ContactId = contact.Id,
                    PlayerLine = text,
                    Task = NpcContactPhoneChatHandler(contact, text)
                };
            }
            else
            {
                _state.SetCallDialogue(text, "Iya, dengar jelas kok. Ada perlu apa nih?");
            }
        }

        private void UpdateActiveCall(long nowMs)
        {
            if (_state.CurrentScreen != PhoneScreen.ActiveCall || _state.ActiveCallPhase != PhoneCallPhase.Ringing)
            {
                if (_activeRingSoundId >= 0)
                {
                    StopRingSound();
                }

                return;
            }

            if (nowMs - _state.ActiveCallStartedMs < PhoneState.CallRingDurationMs)
            {
                return;
            }

            StopRingSound();

            PhoneNpcContact contact = _state.FindContact(_state.ActiveCallContactId);
            if (contact == null)
            {
                _state.SetCallBusy("Kontak tidak ditemukan.");
                PlayUiSound("Hang_Up", "Phone_SoundSet_Default");
                return;
            }

            int hour = EvoVNatives.GetClockHours();
            int roll = _rng.Next(0, 100);
            if (PhoneState.EvaluateCallAnswer(contact.TrustScore, contact.Mood, hour, roll, out string busyReason))
            {
                _state.SetCallConnected(nowMs, BuildCallGreeting(contact, hour));
                PlayUiSound("Menu_Accept", "Phone_SoundSet_Default");
            }
            else
            {
                _state.SetCallBusy(busyReason);
                PlayUiSound("Hang_Up", "Phone_SoundSet_Default");
            }
        }

        private void StartRingSound()
        {
            StopRingSound();
            if (_state.Settings.SilentMode)
            {
                return;
            }

            try
            {
                int id = EvoVNatives.GetSoundId();
                if (id >= 0)
                {
                    _activeRingSoundId = id;
                    EvoVNatives.PlaySoundFrontend(id, "Dial_and_Remote_Ring", "Phone_SoundSet_Default", true);
                }
            }
            catch
            {
                _activeRingSoundId = -1;
            }
        }

        private void StopRingSound()
        {
            if (_activeRingSoundId < 0)
            {
                return;
            }

            int id = _activeRingSoundId;
            _activeRingSoundId = -1;
            try
            {
                EvoVNatives.StopSound(id);
                EvoVNatives.ReleaseSoundId(id);
            }
            catch
            {
                // Ignore audio cleanup failures during script unload.
            }
        }

        private void PollPendingCallChat()
        {
            if (_pendingCallChat == null || !_pendingCallChat.Task.IsCompleted)
            {
                return;
            }

            PendingCallChat done = _pendingCallChat;
            _pendingCallChat = null;

            PhoneNpcReply reply = new PhoneNpcReply("Sinyalnya agak putus-putus barusan, bisa ulangi?");
            if (!done.Task.IsFaulted && !done.Task.IsCanceled)
            {
                reply = done.Task.Result;
                NpcContactOutcomeHandler?.Invoke(done.ContactId, reply);
            }

            if (_state.CurrentScreen == PhoneScreen.ActiveCall &&
                string.Equals(_state.ActiveCallContactId, done.ContactId, StringComparison.OrdinalIgnoreCase))
            {
                string line = string.IsNullOrWhiteSpace(reply.ReplyText)
                    ? "Iya, paham. Ada lagi?"
                    : reply.ReplyText;
                _state.SetCallDialogue(done.PlayerLine, line);
                PlayUiSound("NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET");

                if (reply.WantsToMeet && !_state.ActiveCallMeetRequested)
                {
                    PhoneNpcContact contact = _state.FindContact(done.ContactId);
                    if (contact != null && NpcContactCallHandler != null && NpcContactCallHandler(contact))
                    {
                        _state.MarkCallMeetRequested();
                    }
                }
            }
        }

        private void PollPendingSmsReplies(long nowMs)
        {
            if (_pendingSmsReplies.Count == 0)
            {
                return;
            }

            for (int i = _pendingSmsReplies.Count - 1; i >= 0; i--)
            {
                PendingSmsReply item = _pendingSmsReplies[i];
                if (!item.Task.IsCompleted || nowMs < item.ReadyAfterMs)
                {
                    continue;
                }

                _pendingSmsReplies.RemoveAt(i);
                PhoneNpcReply reply = new PhoneNpcReply("Oke, pesanmu sudah kubaca ya.");
                if (!item.Task.IsFaulted && !item.Task.IsCanceled)
                {
                    reply = item.Task.Result;
                    NpcContactOutcomeHandler?.Invoke(item.Contact.Id, reply);
                }

                string body = string.IsNullOrWhiteSpace(reply.ReplyText)
                    ? "Oke, sip!"
                    : reply.ReplyText;

                _service.PushMessage(
                    item.Contact.Name,
                    body,
                    contactId: item.Contact.Id);

                if (reply.WantsToMeet && NpcContactCallHandler != null)
                {
                    NpcContactCallHandler(item.Contact);
                }
            }
        }

        private void DrainBrowserOverlayCommands(long nowMs)
        {
            if (_overlayBridge == null || !_state.IsOpen || !_state.IsLandscapeBrowserScreen)
            {
                return;
            }

            while (_overlayBridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd))
                {
                    continue;
                }

                if (!TryReadPhoneCmdString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "browser_close", StringComparison.OrdinalIgnoreCase))
                {
                    _state.ExitBrowserToHome();
                    PlayUiSound("CANCEL", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    return;
                }

                if (string.Equals(action, "browser_back", StringComparison.OrdinalIgnoreCase))
                {
                    PhoneActionResult back = _state.GoBack(nowMs);
                    HandleActionResult(back);
                    continue;
                }

                if (string.Equals(action, "browser_home", StringComparison.OrdinalIgnoreCase))
                {
                    _state.OpenBrowserHome();
                    PlayUiSound("SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    continue;
                }

                if (string.Equals(action, "browser_open", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadPhoneCmdString(cmd, "site", out string site))
                    {
                        PhoneActionResult openRes = _state.OpenBrowserSite(site);
                        HandleActionResult(openRes);
                    }
                    continue;
                }

                if (string.Equals(action, "dynasty_tab", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadPhoneCmdInt(cmd, "tab", out int tab))
                    {
                        _state.SetPropertyTab(tab);
                        PlayUiSound("NAV_LEFT_RIGHT", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    continue;
                }

                if (string.Equals(action, "dynasty_select", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadPhoneCmdInt(cmd, "index", out int idx))
                    {
                        if (_state.PropertyTabIndex == 1)
                        {
                            _state.SelectBusinessIndex(idx);
                        }
                        else
                        {
                            _state.SelectPropertyIndex(idx);
                        }
                        PlayUiSound("NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET");
                    }
                    continue;
                }

                if (string.Equals(action, "dynasty_action", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadPhoneCmdString(cmd, "kind", out string kind) &&
                        TryReadPhoneCmdString(cmd, "propertyId", out string propertyId) &&
                        !string.IsNullOrWhiteSpace(propertyId))
                    {
                        PhoneActionKind actKind = PhoneActionKind.None;
                        if (string.Equals(kind, "view", StringComparison.OrdinalIgnoreCase))
                        {
                            actKind = PhoneActionKind.PropertyViewOrWaypoint;
                        }
                        else if (string.Equals(kind, "rent", StringComparison.OrdinalIgnoreCase))
                        {
                            actKind = PhoneActionKind.PropertyRentOrExtend;
                        }
                        else if (string.Equals(kind, "buy", StringComparison.OrdinalIgnoreCase))
                        {
                            actKind = PhoneActionKind.PropertyBuy;
                        }

                        if (actKind != PhoneActionKind.None)
                        {
                            HandleActionResult(new PhoneActionResult(actKind, propertyId: propertyId));
                        }
                    }
                    continue;
                }

                if (string.Equals(action, "dynasty_business_gps", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = TryReadPhoneCmdInt(cmd, "index", out int parsed) ? parsed : _state.BusinessSelectedIndex;
                    PhoneActionResult wp = _state.ActivateBusinessByIndex(idx);
                    HandleActionResult(wp);
                }
            }
        }

        private static bool TryReadPhoneCmdString(string json, string key, out string value)
        {
            value = null;
            string token = "\"" + key + "\"";
            int keyIdx = json.IndexOf(token, StringComparison.Ordinal);
            if (keyIdx < 0) return false;
            int colonIdx = json.IndexOf(':', keyIdx + token.Length);
            if (colonIdx < 0) return false;
            int startQuote = json.IndexOf('"', colonIdx + 1);
            if (startQuote < 0) return false;
            int endQuote = json.IndexOf('"', startQuote + 1);
            if (endQuote < 0) return false;
            value = json.Substring(startQuote + 1, endQuote - startQuote - 1);
            return true;
        }

        private static bool TryReadPhoneCmdInt(string json, string key, out int value)
        {
            value = 0;
            string token = "\"" + key + "\"";
            int keyIdx = json.IndexOf(token, StringComparison.Ordinal);
            if (keyIdx < 0) return false;
            int colonIdx = json.IndexOf(':', keyIdx + token.Length);
            if (colonIdx < 0) return false;
            int i = colonIdx + 1;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
            int start = i;
            if (i < json.Length && json[i] == '-') i++;
            while (i < json.Length && json[i] >= '0' && json[i] <= '9') i++;
            if (i == start) return false;
            return int.TryParse(
                json.Substring(start, i - start),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);
        }

        private static string BuildCallGreeting(PhoneNpcContact contact, int hour)
        {
            string name = contact != null && !string.IsNullOrWhiteSpace(contact.Name) ? contact.Name : "Saya";
            if (hour >= 0 && hour < 5)
            {
                return $"Halo? Ini {name}. Tumben telepon jam segini, ada yang mendesak?";
            }

            if (contact != null && contact.TrustScore >= 40)
            {
                return $"Halo bro! {name} di sini. Gimana kabarnya, mau ketemu atau ada info baru?";
            }

            return $"Halo, dengan {name} di sini. Ada yang bisa dibantu?";
        }
    }
}
