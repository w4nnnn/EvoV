using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.Phone;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    /// <summary>
    /// Living NPC Interaction, Companion Command, &amp; AI Text Chat Module.
    /// Phase 1: Detects closest living non-restrained ped within 3.2m, lowest-priority [E] prompt,
    /// RDR2-style command overlay, and up to 2 active companions.
    /// Phase 2: Inline text chat composer + non-blocking async LLM bridge (Ollama / Gemini / OpenAI)
    /// with automatic smart Indonesian offline fallback.
    /// </summary>
    public sealed partial class NpcInteractionModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "NpcInteraction";
        private const float InteractRangeMeters = 3.2f;
        private const float VehicleOutsideInteractRangeMeters = 5.5f;
        private const float VehicleOutsideMaxSpeedMps = 5.0f;
        private const float MenuAutoCloseRangeMeters = 5.0f;
        private const float VehicleOutsideAutoCloseRangeMeters = 7.5f;
        private const float VehicleOutsideAutoCloseSpeedMps = 7.5f;
        private const float CompanionMaxDistanceMeters = 180f;
        private const float CompanionVehicleSearchRadiusMeters = 18f;
        private const long ScanIntervalMs = 150;
        private const long CompanionTickIntervalMs = 1000;
        private const int MaxChatInputLength = 110;
        private const float InteractionTimeScale = 0.12f;
        private static readonly GTA.Control[] AllControls = (GTA.Control[])Enum.GetValues(typeof(GTA.Control));

        private readonly EvoVConfig _config;
        private readonly NpcRegistry _npcRegistry;
        private readonly InventoryService _inventoryService;
        private readonly PhoneService _phoneService;
        private readonly Func<bool> _isBlocked;
        private readonly Func<bool> _hasHigherPriorityPrompt;
        private readonly Func<Ped, bool> _checkPedHasPhone;
        private readonly Func<bool> _isLooting;
        private readonly Func<Ped, Ped, long, bool> _tryBeginFrisk;
        private readonly Func<int> _getPlayerBankBalance;
        private readonly Func<int, string, bool> _applyPlayerBankDelta;
        private readonly Func<bool> _isInsidePlayerSafehouse;
        private readonly Action _onIntimateRestCompleted;
        private readonly Action _tryToggleRestrain;
        private readonly Action _tryToggleCarry;
        private readonly Func<int, bool> _isPedStoredInTrunk;
        private readonly NpcZoneHeatTracker _zoneHeatTracker;
        private readonly Action<long, Vector3, int, string, bool> _reportExtortionCrime;
        private readonly Action<long, int, Vector3, string> _reportVictimPoliceCall;
        private readonly EvoVLogger _logger;
        private readonly NpcInteractionUi _ui = new NpcInteractionUi();
        private readonly NpcAiChatClient _aiClient;
        private readonly Random _rng = new Random();
        private readonly List<OverlayNpcMenuItem> _overlayMenuItemBuffer = new List<OverlayNpcMenuItem>(10);
        private readonly List<OverlayNpcChatTurn> _overlayChatTurnBuffer = new List<OverlayNpcChatTurn>(4);
        private readonly List<OverlayNpcTradeItem> _overlayTradeItemBuffer = new List<OverlayNpcTradeItem>(8);
        private readonly List<OverlayNpcTradeOption> _overlayTradeOptionBuffer = new List<OverlayNpcTradeOption>(4);
        private readonly InteractiveOverlaySession _dealOverlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly EvoVUiCanvas _dealCursorCanvas = new EvoVUiCanvas();
        private bool _dealWaitAcceptRelease;
        private OverlayBridgeServer _overlayBridge;
        private string _lastNpcOverlayJson;
        private int _lastPromptAnchorXNorm = int.MinValue;
        private int _lastPromptAnchorYNorm = int.MinValue;
        private bool _hasStagedOverlay;
        private OverlayNpcSnapshot _stagedOverlay;
        private bool _stagedHasAnchor;
        private int _stagedAnchorXNorm = 5000;
        private int _stagedAnchorYNorm = 5000;

        private readonly Dictionary<int, NpcCompanionRecord> _companions = new Dictionary<int, NpcCompanionRecord>();
        private readonly Dictionary<int, int> _companionBlips = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _trustByPedHandle = new Dictionary<int, int>();
        private readonly Dictionary<int, NpcMood> _moodByPedHandle = new Dictionary<int, NpcMood>();
        private readonly Dictionary<int, Dictionary<string, int>> _npcInventoryByPedHandle = new Dictionary<int, Dictionary<string, int>>();
        private readonly Dictionary<int, string> _memoryByPedHandle = new Dictionary<int, string>();
        private readonly Dictionary<int, string> _contactIdByPedHandle = new Dictionary<int, string>();
        private readonly Dictionary<int, NpcIdentityProfile> _customIdentityByPedHandle = new Dictionary<int, NpcIdentityProfile>();
        private readonly Dictionary<int, List<NpcChatTurn>> _chatHistoryByPed = new Dictionary<int, List<NpcChatTurn>>();
        private readonly List<int> _pruneBuffer = new List<int>(8);

        private long _lastScanMs;
        private long _lastCompanionTickMs;
        private long _lastPedCachePruneMs;
        private long _lastNowMs;
        private long _combatSuppressUntilMs;

        private Ped _candidatePed;
        private NpcArchetype _candidateArchetype;
        private string _candidateDisplayName = string.Empty;
        private string _candidateShortName = string.Empty;
        private string _candidateRoleLabel = string.Empty;
        private bool _candidateIsInSameVehicle;

        private Ped _activePed;
        private NpcContextSnapshot _activeSnapshot;
        private IReadOnlyList<NpcCommandOption> _activeCommands = Array.Empty<NpcCommandOption>();
        private NpcMenuCategory _activeMenuCategory = NpcMenuCategory.Root;
        private IReadOnlyList<NpcMenuEntry> _activeMenuEntries = Array.Empty<NpcMenuEntry>();
        private int _selectedIndex;

        private bool _isTypingChat;
        private string _chatBuffer = string.Empty;
        private bool _isPickingGive;
        private IReadOnlyList<NpcGiveChoice> _giveChoices = Array.Empty<NpcGiveChoice>();
        private int _giveSelectedIndex;
        private bool _timeScaleSlowed;

        private PendingAiRequest _pendingAi;
        private ActiveNpcQuest _activeQuest;
        private long _lastQuestCheckMs;

        private readonly List<ApproachingContactRecord> _approachingContacts = new List<ApproachingContactRecord>(4);
        private readonly List<PostRobberyReactionRecord> _postRobberyReactions = new List<PostRobberyReactionRecord>(4);
        private readonly List<CoercedFollowRecord> _coercedFollowers = new List<CoercedFollowRecord>(4);
        private readonly Dictionary<int, NpcAssignedTaskRecord> _assignedTasksByPedHandle = new Dictionary<int, NpcAssignedTaskRecord>();
        private readonly Dictionary<string, List<NpcChatTurn>> _phoneChatHistoryByContactId = new Dictionary<string, List<NpcChatTurn>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _meetupPedHandles = new HashSet<int>();
        private long _lastApproachTickMs;
        private long _lastPostRobberyTickMs;
        private long _lastCoercedTickMs;
        private long _nextAmbientSmsMs;
        private string _lastAmbientSmsContactId = string.Empty;
        private readonly HashSet<string> _pendingSpontaneousReplyContacts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private sealed class CoercedFollowRecord
        {
            public Ped Ped;
            public int PedHandle;
            public string SpeakerName;
            public bool IsCop;
            public bool WillReportPolice;
            public long ExpiresAtMs;
            public long UnarmedSinceMs;
            public long LastOrderRefreshMs;
        }

        private sealed class NpcAssignedTaskRecord
        {
            public NpcAssignedTaskStatus Status;
            public string Description = string.Empty;
            public int RequestedFee;
            public int PaidSoFar;
            public long AssignedAtMs;
        }

        private sealed class PostRobberyReactionRecord
        {
            public Ped Ped;
            public int PedHandle;
            public string SpeakerName;
            public bool IsCop;
            public long FleeAtMs;
            public long ReportPoliceAtMs;
            public bool HasFled;
            public bool WillReportPolice;
        }

        private sealed class ApproachingContactRecord
        {
            public string ContactId;
            public string ContactName;
            public Ped Ped;
            public Blip Blip;
            public long StartedMs;
            public long LastOrderRefreshMs;
        }

        private sealed class PendingAiRequest
        {
            public Ped TargetPed;
            public NpcContextSnapshot Snapshot;
            public string PlayerMessage;
            public Task<NpcAiChatResult> Task;
            public long LastFaceRefreshMs;
        }

        public NpcInteractionModule(
            EvoVConfig config,
            NpcRegistry npcRegistry,
            InventoryService inventoryService,
            Func<bool> isBlocked,
            Func<bool> hasHigherPriorityPrompt,
            EvoVLogger logger,
            PhoneService phoneService = null,
            Func<Ped, bool> checkPedHasPhone = null,
            Func<bool> isLooting = null,
            Func<Ped, Ped, long, bool> tryBeginFrisk = null,
            Func<int> getPlayerBankBalance = null,
            Func<int, string, bool> applyPlayerBankDelta = null,
            Func<bool> isInsidePlayerSafehouse = null,
            Action onIntimateRestCompleted = null,
            Action tryToggleRestrain = null,
            Action tryToggleCarry = null,
            Func<int, bool> isPedStoredInTrunk = null,
            NpcZoneHeatTracker zoneHeatTracker = null,
            Action<long, Vector3, int, string, bool> reportExtortionCrime = null,
            Action<long, int, Vector3, string> reportVictimPoliceCall = null)
        {
            _config = config;
            _npcRegistry = npcRegistry;
            _inventoryService = inventoryService;
            _phoneService = phoneService;
            _isBlocked = isBlocked ?? (() => false);
            _hasHigherPriorityPrompt = hasHigherPriorityPrompt ?? (() => false);
            _checkPedHasPhone = checkPedHasPhone;
            _isLooting = isLooting;
            _tryBeginFrisk = tryBeginFrisk;
            _getPlayerBankBalance = getPlayerBankBalance;
            _applyPlayerBankDelta = applyPlayerBankDelta;
            _isInsidePlayerSafehouse = isInsidePlayerSafehouse;
            _onIntimateRestCompleted = onIntimateRestCompleted;
            _tryToggleRestrain = tryToggleRestrain;
            _tryToggleCarry = tryToggleCarry;
            _isPedStoredInTrunk = isPedStoredInTrunk;
            _zoneHeatTracker = zoneHeatTracker;
            _reportExtortionCrime = reportExtortionCrime;
            _reportVictimPoliceCall = reportVictimPoliceCall;
            _logger = logger;
            _aiClient = new NpcAiChatClient(logger);
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public void SetOverlayBridge(OverlayBridgeServer bridge)
        {
            _overlayBridge = bridge;
            _lastNpcOverlayJson = null;
        }

        private void ClearNpcOverlayState(bool isSandboxActive)
        {
            _dealOverlaySession.ApplyGameState(false);
            _dealOverlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(isSandboxActive));
            _dealWaitAcceptRelease = false;
            _lastNpcOverlayJson = null;
            _lastPromptAnchorXNorm = int.MinValue;
            _lastPromptAnchorYNorm = int.MinValue;
            if (_overlayBridge != null && _overlayBridge.HasConnectedClients)
            {
                string empty = OverlayNpcSnapshot.BuildEmptyJson(isSandboxActive);
                _lastNpcOverlayJson = empty;
                _overlayBridge.BroadcastJson(empty);
            }
        }

        public bool IsTypingChat => _isTypingChat && _activePed != null && _activeSnapshot != null;

        public bool IsPickingGive => _isPickingGive && _activePed != null && _activeSnapshot != null && _giveChoices.Count > 0;

        public bool IsOpen =>
            (_activePed != null && _activeSnapshot != null && _activeCommands.Count > 0) ||
            IsTypingChat ||
            IsPickingGive ||
            IsPickingTrade ||
            IsHagglingTrade ||
            IsConfirmingAiTrade;

        // All NPC interaction stages (World Prompt, Command Menu, Chat, Give, Trade, Haggle, AI Trade Confirm)
        // are rendered by the React/Ultralight 3D Visor when connected (LemonUI remains as automatic fallback).
        public bool IsLegacyModalOpen => false;

        public string CurrentContextPrompt { get; private set; }

        public int ActiveCompanionCount => _companions.Count;

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            if (blipHandle == 0)
            {
                return false;
            }

            foreach (KeyValuePair<int, int> entry in _companionBlips)
            {
                if (entry.Value == blipHandle)
                {
                    return true;
                }
            }

            for (int i = 0; i < _approachingContacts.Count; i++)
            {
                Blip b = _approachingContacts[i].Blip;
                if (b != null && b.Exists() && b.Handle == blipHandle)
                {
                    return true;
                }
            }

            return false;
        }

        private void ClearApproachingContacts()
        {
            for (int i = 0; i < _approachingContacts.Count; i++)
            {
                CleanupApproachBlip(_approachingContacts[i]);
            }

            _approachingContacts.Clear();
        }

        public void OnSandboxEnter()
        {
            CloseMenu(suppressCombat: false);
            _ui.ClearToast();
            ReleaseAllCompanions();
            ClearApproachingContacts();
            _postRobberyReactions.Clear();
            _coercedFollowers.Clear();
            _assignedTasksByPedHandle.Clear();
            lock (_phoneChatHistoryByContactId)
            {
                _phoneChatHistoryByContactId.Clear();
            }
            _meetupPedHandles.Clear();
            _nextAmbientSmsMs = 0;
            _lastAmbientSmsContactId = string.Empty;
            _pendingSpontaneousReplyContacts.Clear();
            _trustByPedHandle.Clear();
            _moodByPedHandle.Clear();
            _npcInventoryByPedHandle.Clear();
            _memoryByPedHandle.Clear();
            _contactIdByPedHandle.Clear();
            _customIdentityByPedHandle.Clear();
            _chatHistoryByPed.Clear();
            ClearTradeRuntimeCaches();
            ClearRelationshipRuntimeCaches();
            _activeQuest = null;
            _pendingAi = null;
            CurrentContextPrompt = null;
            _candidatePed = null;
            _candidateDisplayName = string.Empty;
            _lastScanMs = 0;
            _lastCompanionTickMs = 0;
            ClearNpcOverlayState(isSandboxActive: true);
        }

        public void OnSandboxExit()
        {
            CloseMenu(suppressCombat: false);
            _ui.ClearToast();
            ClearNpcOverlayState(isSandboxActive: false);
            ReleaseAllCompanions();
            ClearApproachingContacts();
            _postRobberyReactions.Clear();
            _coercedFollowers.Clear();
            _assignedTasksByPedHandle.Clear();
            lock (_phoneChatHistoryByContactId)
            {
                _phoneChatHistoryByContactId.Clear();
            }
            _meetupPedHandles.Clear();
            _nextAmbientSmsMs = 0;
            _lastAmbientSmsContactId = string.Empty;
            _pendingSpontaneousReplyContacts.Clear();
            _trustByPedHandle.Clear();
            _moodByPedHandle.Clear();
            _npcInventoryByPedHandle.Clear();
            _memoryByPedHandle.Clear();
            _contactIdByPedHandle.Clear();
            _customIdentityByPedHandle.Clear();
            _chatHistoryByPed.Clear();
            ClearTradeRuntimeCaches();
            ClearRelationshipRuntimeCaches();
            _activeQuest = null;
            _pendingAi = null;
            CurrentContextPrompt = null;
            _candidatePed = null;
            _candidateDisplayName = string.Empty;
        }

        public void Dispose()
        {
            OnSandboxExit();
        }

        public void CloseFromKeybind()
        {
            if (IsOpen)
            {
                CloseMenu(suppressCombat: true);
            }
        }


        public void Update(long nowMs)
        {
            _lastNowMs = nowMs;

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                CloseMenu(suppressCombat: false);
                _pendingAi = null;
                CurrentContextPrompt = null;
                return;
            }

            if (_combatSuppressUntilMs > 0)
            {
                EvoV.UI.EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs);
            }

            PollPendingAiResponse(player);
            UpdatePendingIntimacyFade(nowMs);

            if (nowMs - _lastCompanionTickMs >= CompanionTickIntervalMs)
            {
                _lastCompanionTickMs = nowMs;
                UpdateCompanions(nowMs, player);
            }

            if (_activeQuest != null && nowMs - _lastQuestCheckMs >= 500)
            {
                _lastQuestCheckMs = nowMs;
                TickActiveQuest(player);
            }

            if (_approachingContacts.Count > 0 && nowMs - _lastApproachTickMs >= 1500)
            {
                _lastApproachTickMs = nowMs;
                UpdateApproachingContacts(player, nowMs);
            }

            if (_postRobberyReactions.Count > 0 && nowMs - _lastPostRobberyTickMs >= 500)
            {
                _lastPostRobberyTickMs = nowMs;
                UpdatePostRobberyReactions(player, nowMs);
            }

            if (_coercedFollowers.Count > 0 && nowMs - _lastCoercedTickMs >= 400)
            {
                _lastCoercedTickMs = nowMs;
                UpdateCoercedFollowers(player, nowMs);
            }

            UpdateSpontaneousAmbientSms(player, nowMs);

            if (nowMs - _lastPedCachePruneMs >= 15000L)
            {
                _lastPedCachePruneMs = nowMs;
                PruneDespawnedPedCaches();
            }

            bool blocked = _isBlocked() || player.IsRagdoll || player.IsSwimming;
            if (blocked)
            {
                if (IsOpen)
                {
                    CloseMenu(suppressCombat: false);
                }

                _candidatePed = null;
                CurrentContextPrompt = null;
                DrawOverlay(nowMs);
                return;
            }

            if (IsTypingChat)
            {
                UpdateTypingMode(player);
                CurrentContextPrompt = null;
                DrawOverlay(nowMs);
                return;
            }

            if (IsOpen)
            {
                UpdateOpenMenu(player);
                CurrentContextPrompt = null;
                DrawOverlay(nowMs);
                return;
            }

            if (_pendingAi == null && nowMs - _lastScanMs >= ScanIntervalMs)
            {
                _lastScanMs = nowMs;
                ScanClosestInteractablePed(player);
            }

            bool playerInVeh = player.IsInVehicle();
            CurrentContextPrompt = null;
            if (_pendingAi == null && _candidatePed != null && _candidatePed.Exists() && (!playerInVeh || !_candidatePed.IsDead))
            {
                if (!playerInVeh && !_hasHigherPriorityPrompt() && EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.Context))
                {
                    OpenMenuForPed(_candidatePed, player);
                }
            }
            else if (_pendingAi == null)
            {
                _candidatePed = null;
            }

            DrawOverlay(nowMs);
        }

        private void PruneDespawnedPedCaches()
        {
            int activeHandle = _activePed != null && _activePed.Exists() ? _activePed.Handle : 0;
            int pendingHandle = _pendingAi?.TargetPed != null && _pendingAi.TargetPed.Exists() ? _pendingAi.TargetPed.Handle : 0;

            PruneStaleHandles(_assignedTasksByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandleSet(_meetupPedHandles, activeHandle, pendingHandle);
            PruneStaleHandles(_trustByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_moodByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_npcInventoryByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_memoryByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_contactIdByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_customIdentityByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_chatHistoryByPed, activeHandle, pendingHandle);
            PruneTradeRuntimeCaches(activeHandle, pendingHandle);
            PruneRelationshipRuntimeCaches(activeHandle, pendingHandle);
        }

        private void PruneStaleHandleSet(HashSet<int> set, int activeHandle, int pendingHandle)
        {
            if (set.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            foreach (int handle in set)
            {
                if (handle == activeHandle ||
                    handle == pendingHandle ||
                    _companions.ContainsKey(handle))
                {
                    continue;
                }

                if (!EvoVNatives.DoesEntityExist(handle))
                {
                    _pruneBuffer.Add(handle);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                set.Remove(_pruneBuffer[i]);
            }
        }

        private void PruneStaleHandles<TValue>(Dictionary<int, TValue> dict, int activeHandle, int pendingHandle)
        {
            if (dict.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            foreach (int handle in dict.Keys)
            {
                if (handle == activeHandle ||
                    handle == pendingHandle ||
                    _companions.ContainsKey(handle))
                {
                    continue;
                }

                if (!EvoVNatives.DoesEntityExist(handle))
                {
                    _pruneBuffer.Add(handle);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                dict.Remove(_pruneBuffer[i]);
            }
        }


        private void OpenMenuForPed(Ped ped, Ped player)
        {
            NpcContextSnapshot snapshot = BuildContextSnapshot(ped, player);
            IReadOnlyList<NpcCommandOption> commands = NpcInteractionEngine.GetAvailableCommands(snapshot);
            if (commands.Count == 0)
            {
                return;
            }

            _activePed = ped;
            _activeSnapshot = snapshot;
            _activeCommands = commands;
            _activeMenuCategory = NpcMenuCategory.Root;
            RefreshVisibleMenuEntries();
            _isTypingChat = false;
            _chatBuffer = string.Empty;
            _isPickingGive = false;
            _giveChoices = Array.Empty<NpcGiveChoice>();
            _giveSelectedIndex = 0;
            ClearTradeUiState();
            ClearPendingAiTrade();

            // 1 option -> execute immediately without opening the menu; 2+ -> open 3D menu
            if (_activeMenuEntries.Count == 1 && !_activeMenuEntries[0].IsSubmenu && !_activeMenuEntries[0].IsBack)
            {
                ExecuteSelectedCommand(_activeMenuEntries[0].Option);
                return;
            }

            ApplyInteractionSlowMo(true);

            if (!snapshot.IsDead && !snapshot.IsRestrained && !snapshot.IsSurrendered && !ped.IsInVehicle())
            {
                try
                {
                    EvoVNatives.TaskStandStill(ped.Handle, 6000);
                    EvoVNatives.TaskTurnPedToFaceEntity(ped.Handle, player.Handle, 6000);
                }
                catch
                {
                    // Ignore transient native failures
                }
            }
        }

        private void CloseMenu(bool suppressCombat)
        {
            _activePed = null;
            _activeSnapshot = null;
            _activeCommands = Array.Empty<NpcCommandOption>();
            _activeMenuCategory = NpcMenuCategory.Root;
            _activeMenuEntries = Array.Empty<NpcMenuEntry>();
            _selectedIndex = 0;
            _isTypingChat = false;
            _chatBuffer = string.Empty;
            _isPickingGive = false;
            _giveChoices = Array.Empty<NpcGiveChoice>();
            _giveSelectedIndex = 0;
            ClearTradeUiState();
            ClearPendingAiTrade();
            ApplyInteractionSlowMo(false);

            if (suppressCombat)
            {
                _combatSuppressUntilMs = _lastNowMs + 220;
                EvoV.UI.EvoVUiCanvas.SuppressCombatControls();
            }
        }

        private void RefreshVisibleMenuEntries()
        {
            _activeMenuEntries = NpcInteractionMenuBuilder.BuildEntries(_activeCommands, _activeMenuCategory);
            _selectedIndex = 0;
        }

        private void ApplyInteractionSlowMo(bool enabled)
        {
            try
            {
                if (enabled)
                {
                    Game.TimeScale = InteractionTimeScale;
                    _timeScaleSlowed = true;
                }
                else if (_timeScaleSlowed)
                {
                    Game.TimeScale = 1.0f;
                    _timeScaleSlowed = false;
                }
            }
            catch
            {
                _timeScaleSlowed = false;
            }
        }

    }
}
