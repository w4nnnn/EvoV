using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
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

        public bool IsTypingChat => _isTypingChat && _activePed != null && _activeSnapshot != null;

        public bool IsPickingGive => _isPickingGive && _activePed != null && _activeSnapshot != null && _giveChoices.Count > 0;

        public bool IsOpen =>
            (_activePed != null && _activeSnapshot != null && _activeCommands.Count > 0) ||
            IsTypingChat ||
            IsPickingGive ||
            IsPickingTrade ||
            IsHagglingTrade ||
            IsConfirmingAiTrade;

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
            _phoneChatHistoryByContactId.Clear();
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
            _pendingAi = null;
            CurrentContextPrompt = null;
            _candidatePed = null;
            _candidateDisplayName = string.Empty;
            _lastScanMs = 0;
            _lastCompanionTickMs = 0;
        }

        public void OnSandboxExit()
        {
            CloseMenu(suppressCombat: false);
            _ui.ClearToast();
            ReleaseAllCompanions();
            ClearApproachingContacts();
            _postRobberyReactions.Clear();
            _coercedFollowers.Clear();
            _assignedTasksByPedHandle.Clear();
            _phoneChatHistoryByContactId.Clear();
            _meetupPedHandles.Clear();
            _nextAmbientSmsMs = 0;
            _trustByPedHandle.Clear();
            _moodByPedHandle.Clear();
            _npcInventoryByPedHandle.Clear();
            _memoryByPedHandle.Clear();
            _contactIdByPedHandle.Clear();
            _customIdentityByPedHandle.Clear();
            _chatHistoryByPed.Clear();
            ClearTradeRuntimeCaches();
            ClearRelationshipRuntimeCaches();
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

        public bool TryHandleVehicleTriggerKey(Keys key)
        {
            if (key != Keys.G || IsOpen || _pendingAi != null || _hasHigherPriorityPrompt())
            {
                return false;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead || !player.IsInVehicle())
            {
                return false;
            }

            if (_candidatePed == null || !_candidatePed.Exists() || _candidatePed.IsDead)
            {
                ScanClosestInteractablePed(player);
            }

            if (_candidatePed == null || !_candidatePed.Exists() || _candidatePed.IsDead)
            {
                return false;
            }

            OpenMenuForPed(_candidatePed, player);
            CurrentContextPrompt = null;
            return true;
        }

        public bool HandleKeyDown(Keys key, bool shift = false)
        {
            if (IsTypingChat)
            {
                return HandleChatTypingKeyDown(key, shift);
            }

            if (IsPickingGive)
            {
                return HandleGivePickerKeyDown(key);
            }

            if (IsPickingTrade)
            {
                return HandleTradePickerKeyDown(key);
            }

            if (IsHagglingTrade)
            {
                return HandleTradeHaggleKeyDown(key);
            }

            if (IsConfirmingAiTrade)
            {
                return HandleAiTradeConfirmKeyDown(key);
            }

            if (!IsOpen || _activeMenuEntries.Count == 0)
            {
                return false;
            }

            switch (key)
            {
                case Keys.Up:
                    _selectedIndex = (_selectedIndex - 1 + _activeMenuEntries.Count) % _activeMenuEntries.Count;
                    return true;

                case Keys.Down:
                    _selectedIndex = (_selectedIndex + 1) % _activeMenuEntries.Count;
                    return true;

                case Keys.Right:
                    if (_selectedIndex >= 0 && _selectedIndex < _activeMenuEntries.Count && _activeMenuEntries[_selectedIndex].IsSubmenu)
                    {
                        SelectMenuEntry(_selectedIndex);
                        return true;
                    }

                    return false;

                case Keys.Left:
                    if (_activeMenuCategory != NpcMenuCategory.Root)
                    {
                        _activeMenuCategory = NpcMenuCategory.Root;
                        RefreshVisibleMenuEntries();
                        return true;
                    }

                    return false;

                case Keys.Enter:
                    SelectMenuEntry(_selectedIndex);
                    return true;

                case Keys.G:
                    if (Game.Player?.Character != null && Game.Player.Character.IsInVehicle())
                    {
                        CloseMenu(suppressCombat: false);
                        return true;
                    }

                    return false;

                case Keys.D1:
                case Keys.NumPad1:
                    return TryExecuteQuickSlot(0);

                case Keys.D2:
                case Keys.NumPad2:
                    return TryExecuteQuickSlot(1);

                case Keys.D3:
                case Keys.NumPad3:
                    return TryExecuteQuickSlot(2);

                case Keys.D4:
                case Keys.NumPad4:
                    return TryExecuteQuickSlot(3);

                case Keys.D5:
                case Keys.NumPad5:
                    return TryExecuteQuickSlot(4);

                case Keys.D6:
                case Keys.NumPad6:
                    return TryExecuteQuickSlot(5);

                case Keys.D7:
                case Keys.NumPad7:
                    return TryExecuteQuickSlot(6);

                case Keys.D8:
                case Keys.NumPad8:
                    return TryExecuteQuickSlot(7);

                case Keys.D9:
                case Keys.NumPad9:
                    return TryExecuteQuickSlot(8);

                case Keys.Escape:
                case Keys.Back:
                    if (_activeMenuCategory != NpcMenuCategory.Root)
                    {
                        _activeMenuCategory = NpcMenuCategory.Root;
                        RefreshVisibleMenuEntries();
                        return true;
                    }

                    CloseMenu(suppressCombat: true);
                    return true;

                default:
                    return false;
            }
        }

        private bool HandleGivePickerKeyDown(Keys key)
        {
            switch (key)
            {
                case Keys.Up:
                    _giveSelectedIndex = (_giveSelectedIndex - 1 + _giveChoices.Count) % _giveChoices.Count;
                    return true;

                case Keys.Down:
                    _giveSelectedIndex = (_giveSelectedIndex + 1) % _giveChoices.Count;
                    return true;

                case Keys.Enter:
                    ExecuteGiveChoice(_giveSelectedIndex);
                    return true;

                case Keys.D1:
                case Keys.NumPad1:
                    return TryExecuteGiveSlot(0);

                case Keys.D2:
                case Keys.NumPad2:
                    return TryExecuteGiveSlot(1);

                case Keys.D3:
                case Keys.NumPad3:
                    return TryExecuteGiveSlot(2);

                case Keys.D4:
                case Keys.NumPad4:
                    return TryExecuteGiveSlot(3);

                case Keys.D5:
                case Keys.NumPad5:
                    return TryExecuteGiveSlot(4);

                case Keys.D6:
                case Keys.NumPad6:
                    return TryExecuteGiveSlot(5);

                case Keys.Escape:
                case Keys.Back:
                    _isPickingGive = false;
                    _giveChoices = Array.Empty<NpcGiveChoice>();
                    _giveSelectedIndex = 0;
                    return true;

                default:
                    return false;
            }
        }

        private bool TryExecuteGiveSlot(int index)
        {
            if (index < 0 || index >= _giveChoices.Count)
            {
                return false;
            }

            ExecuteGiveChoice(index);
            return true;
        }

        private bool HandleChatTypingKeyDown(Keys key, bool shift)
        {
            if (key == Keys.Escape)
            {
                CloseMenu(suppressCombat: true);
                return true;
            }

            if (key == Keys.Enter)
            {
                string message = (_chatBuffer ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(message))
                {
                    SubmitFreeChat(message);
                }
                else
                {
                    CloseMenu(suppressCombat: true);
                }

                return true;
            }

            if (key == Keys.Back)
            {
                if (_chatBuffer.Length > 0)
                {
                    _chatBuffer = _chatBuffer.Substring(0, _chatBuffer.Length - 1);
                }

                return true;
            }

            char ch = MapKeyToAscii(key, shift);
            if (ch != '\0' && _chatBuffer.Length < MaxChatInputLength)
            {
                _chatBuffer += ch;
            }

            // Swallow all keys while typing so gameplay hotkeys never trigger mid-sentence.
            return true;
        }

        private void SubmitFreeChat(string playerMessage)
        {
            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists())
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);

            _isTypingChat = false;
            _chatBuffer = string.Empty;
            _activePed = null;
            _activeSnapshot = null;
            _activeCommands = Array.Empty<NpcCommandOption>();
            _selectedIndex = 0;
            ApplyInteractionSlowMo(false);

            try
            {
                EvoVNatives.TaskStandStill(target.Handle, 6500);
                EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 6500);
            }
            catch
            {
                // Ignore transient native failures
            }

            int roll = _rng.Next(0, 100);
            Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, snapshot, historyCopy, playerMessage, roll);
            _pendingAi = new PendingAiRequest
            {
                TargetPed = target,
                Snapshot = snapshot,
                PlayerMessage = playerMessage,
                Task = task
            };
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

        private void PollPendingAiResponse(Ped player)
        {
            if (_pendingAi == null)
            {
                return;
            }

            if (!_pendingAi.Task.IsCompleted)
            {
                Ped waitingPed = _pendingAi.TargetPed;
                if (waitingPed != null && waitingPed.Exists() && !waitingPed.IsDead &&
                    !waitingPed.IsRagdoll && !waitingPed.IsInVehicle() && !waitingPed.IsInCombat && !waitingPed.IsFleeing &&
                    _lastNowMs - _pendingAi.LastFaceRefreshMs >= 1500)
                {
                    _pendingAi.LastFaceRefreshMs = _lastNowMs;
                    try
                    {
                        EvoVNatives.TaskStandStill(waitingPed.Handle, 2500);
                        EvoVNatives.TaskTurnPedToFaceEntity(waitingPed.Handle, player.Handle, 2500);
                    }
                    catch
                    {
                        // Non-fatal
                    }
                }

                return;
            }

            PendingAiRequest done = _pendingAi;
            _pendingAi = null;

            if (done.TargetPed == null || !done.TargetPed.Exists() || done.TargetPed.IsDead)
            {
                return;
            }

            NpcAiChatResult result;
            try
            {
                result = done.Task.Result;
            }
            catch
            {
                result = new NpcAiChatResult(
                    NpcAiChatEngine.EvaluateOfflineFreeChat(done.Snapshot, done.PlayerMessage, _rng.Next(0, 100)),
                    usedLiveAi: false);
            }

            AppendHistory(done.TargetPed.Handle, done.PlayerMessage, result.Outcome.ReplyText);
            ApplyOutcome(done.TargetPed, player, done.Snapshot, result.Outcome, isHostileCommand: false, usedLiveAi: result.UsedLiveAi);
        }

        private void DrawOverlay(long nowMs)
        {
            string badge = NpcAiChatEngine.FormatProviderBadge(
                _config != null && _config.EnableAiNpcChat,
                _config?.AiProvider,
                _config?.AiApiKey);

            IReadOnlyList<NpcChatTurn> history = null;
            if (IsTypingChat && _activePed != null && _chatHistoryByPed.TryGetValue(_activePed.Handle, out List<NpcChatTurn> list))
            {
                history = list;
            }

            NpcContextSnapshot displaySnapshot = _activeSnapshot ?? _pendingAiTradeSnapshot ?? _pendingAi?.Snapshot;
            float questDist = -1f;
            if (_activeQuest != null && _activeQuest.Type == NpcQuestType.EscortToZone)
            {
                Ped p = Game.Player?.Character;
                if (p != null && p.Exists())
                {
                    questDist = Vector3.Distance(p.Position, new Vector3(_activeQuest.DestX, _activeQuest.DestY, _activeQuest.DestZ));
                }
            }

            bool menuVisible = IsOpen && !IsTypingChat && !IsPickingGive && !IsPickingTrade && !IsHagglingTrade && !IsConfirmingAiTrade;
            bool hasMenuAnchor = false;
            float menuAnchorX = 0f;
            float menuAnchorY = 0f;
            if (menuVisible && _activePed != null && _activePed.Exists())
            {
                hasMenuAnchor = TryProjectPedAnchor(_activePed, out menuAnchorX, out menuAnchorY);
            }

            bool showWorldPrompt = false;
            float promptAnchorX = 0f;
            float promptAnchorY = 0f;
            string promptKey = "E";
            string promptTitle = string.Empty;
            string promptSubtitle = string.Empty;
            WorldPromptTone promptTone = WorldPromptTone.Primary;
            Ped curPlayer = Game.Player?.Character;
            bool curInVeh = curPlayer != null && curPlayer.Exists() && curPlayer.IsInVehicle();

            if (!IsOpen && _pendingAi == null && !_isBlocked() && !_hasHigherPriorityPrompt() &&
                _candidatePed != null && _candidatePed.Exists() && (!curInVeh || !_candidatePed.IsDead) &&
                TryProjectPedAnchor(_candidatePed, out promptAnchorX, out promptAnchorY))
            {
                showWorldPrompt = true;
                promptKey = curInVeh ? "G" : "E";
                promptTitle = !string.IsNullOrWhiteSpace(_candidateShortName)
                    ? _candidateShortName
                    : NpcInteractionLabels.ArchetypeName(_candidateArchetype);

                bool promptIsCompanion = _companions.ContainsKey(_candidatePed.Handle);
                bool candDead = _candidatePed.IsDead;
                bool candSurrendered = false;
                bool candRestrained = false;
                bool candWounded = false;
                if (_npcRegistry != null && _npcRegistry.States.TryGetValue(_candidatePed.Handle, out NpcTrackedState candTracked))
                {
                    candSurrendered = candTracked.CurrentState == NpcBehaviorState.Surrendered;
                    candRestrained = candTracked.CurrentState == NpcBehaviorState.Restrained;
                    candWounded = !candDead && candTracked.IsDeadOrInjured;
                }

                NpcRelationshipStage relStage = GetPedRelationshipStage(_candidatePed.Handle);
                NpcMood candMood = _moodByPedHandle.TryGetValue(_candidatePed.Handle, out NpcMood storedCandMood)
                    ? storedCandMood
                    : NpcMood.Neutral;

                if (candDead)
                {
                    promptSubtitle = "Tewas";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candRestrained)
                {
                    promptSubtitle = "Terikat";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candSurrendered)
                {
                    promptSubtitle = "Menyerah";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candWounded)
                {
                    promptSubtitle = "Terluka";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (relStage == NpcRelationshipStage.Partner)
                {
                    promptSubtitle = _candidateIsInSameVehicle ? "Pacar | Penumpang" : "Pacar";
                    promptTone = WorldPromptTone.Safehouse;
                }
                else if (relStage == NpcRelationshipStage.Crush)
                {
                    promptSubtitle = _candidateIsInSameVehicle ? "Gebetan | Penumpang" : "Gebetan";
                    promptTone = WorldPromptTone.Primary;
                }
                else if (_candidateIsInSameVehicle)
                {
                    promptSubtitle = "Penumpang";
                    promptTone = promptIsCompanion ? WorldPromptTone.Safehouse : WorldPromptTone.Primary;
                }
                else if (promptIsCompanion)
                {
                    promptSubtitle = "Pendamping";
                    promptTone = WorldPromptTone.Safehouse;
                }
                else
                {
                    promptSubtitle = string.Empty;
                    promptTone = candMood == NpcMood.Hostile ? WorldPromptTone.Warning : WorldPromptTone.Primary;
                }
            }

            _ui.Draw(
                nowMs,
                isMenuOpen: menuVisible,
                isTypingChat: IsTypingChat,
                isPickingGive: IsPickingGive,
                isWaitingAi: _pendingAi != null,
                chatBuffer: _chatBuffer,
                providerBadge: badge,
                recentHistory: history,
                snapshot: displaySnapshot,
                menuEntries: _activeMenuEntries,
                activeCategory: _activeMenuCategory,
                selectedIndex: _selectedIndex,
                hasWorldAnchor: hasMenuAnchor,
                worldAnchorX: menuAnchorX,
                worldAnchorY: menuAnchorY,
                showWorldPrompt: showWorldPrompt,
                worldPromptKey: promptKey,
                worldPromptTitle: promptTitle,
                worldPromptSubtitle: promptSubtitle,
                worldPromptTone: promptTone,
                promptAnchorX: promptAnchorX,
                promptAnchorY: promptAnchorY,
                giveChoices: _giveChoices,
                giveSelectedIndex: _giveSelectedIndex,
                activeQuest: _activeQuest,
                questDistanceMeters: questDist,
                isPickingTrade: IsPickingTrade,
                tradeChoices: _tradeChoices,
                tradeSelectedIndex: _tradeSelectedIndex,
                isHagglingTrade: IsHagglingTrade,
                activeTradeChoice: _activeTradeChoice,
                activeTradePrice: _activeTradeCurrentPrice,
                activeTradePatience: _activeTradePatience,
                haggleSelectedIndex: _haggleSelectedIndex,
                isConfirmingAiTrade: IsConfirmingAiTrade,
                pendingAiTrade: _pendingAiTrade,
                aiTradeSnapshot: _pendingAiTradeSnapshot,
                aiTradeConfirmSelectedIndex: _aiTradeConfirmSelectedIndex);
        }

        private static bool TryProjectPedAnchor(Ped ped, out float canvasX, out float canvasY)
        {
            canvasX = 0f;
            canvasY = 0f;
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            try
            {
                Vector3 worldPos;
                try
                {
                    worldPos = ped.Bones[Bone.SkelSpine3].Position + new Vector3(0f, 0f, 0.22f);
                }
                catch
                {
                    worldPos = ped.Position + new Vector3(0f, 0f, 0.62f);
                }

                if (!EvoVNatives.TryWorld3DToScreen2D(worldPos.X, worldPos.Y, worldPos.Z, out float sx, out float sy))
                {
                    return false;
                }

                float screenW = 1080f * Math.Max(1f, LemonUI.Tools.GameScreen.AspectRatio);
                canvasX = sx * screenW;
                canvasY = sy * 1080f;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void UpdateTypingMode(Ped player)
        {
            if (_activePed == null || !_activePed.Exists() || !IsPedStillInteractableForOpenMenu(_activePed, player, extraRange: 1.5f))
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            ApplyInteractionSlowMo(true);

            // Disable all gameplay controls while typing so WASD/E/F/R/G/T never leak into GTA V
            for (int i = 0; i < AllControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(0, (int)AllControls[i], true);
            }
        }

        private void UpdateOpenMenu(Ped player)
        {
            Ped trackedPed = IsConfirmingAiTrade ? _pendingAiTradePed : _activePed;
            float extraRange = IsConfirmingAiTrade ? 2.5f : 0f;
            if (trackedPed == null || !trackedPed.Exists() || !IsPedStillInteractableForOpenMenu(trackedPed, player, extraRange))
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            ApplyInteractionSlowMo(true);

            // Disable conflicting weapon wheel / phone / pause controls while choosing a command
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Phone, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.SelectWeapon, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelNext, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelPrev, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPauseAlternate, true);

            // Allow closing with E when on foot (inside vehicle, [G] closes via HandleKeyDown so [E] stays horn)
            if (!player.IsInVehicle() && EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.Context))
            {
                CloseMenu(suppressCombat: false);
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

        private bool TryExecuteQuickSlot(int index)
        {
            if (index < 0 || index >= _activeMenuEntries.Count)
            {
                return false;
            }

            SelectMenuEntry(index);
            return true;
        }

        private void SelectMenuEntry(int index)
        {
            if (!IsOpen || index < 0 || index >= _activeMenuEntries.Count)
            {
                return;
            }

            NpcMenuEntry entry = _activeMenuEntries[index];
            if (entry.IsBack)
            {
                _activeMenuCategory = NpcMenuCategory.Root;
                RefreshVisibleMenuEntries();
                return;
            }

            if (entry.IsSubmenu)
            {
                _activeMenuCategory = entry.TargetCategory;
                RefreshVisibleMenuEntries();
                return;
            }

            ExecuteSelectedCommand(entry.Option);
        }

        private void ExecuteSelectedCommand(NpcCommandOption chosen)
        {
            if (!IsOpen)
            {
                return;
            }

            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists())
            {
                CloseMenu(suppressCombat: false);
                return;
            }
            if (chosen.Intent == NpcCommandIntent.Frisk)
            {
                NpcContextSnapshot friskSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);

                bool started = _tryBeginFrisk != null && _tryBeginFrisk(player, target, _lastNowMs);
                if (!started)
                {
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(friskSnap),
                        "Tidak ada barang lagi yang bisa digeledah.",
                        _lastNowMs,
                        "KOSONG",
                        false);
                }

                return;
            }

            if (chosen.Intent == NpcCommandIntent.RestrainToggle)
            {
                CloseMenu(suppressCombat: false);
                _tryToggleRestrain?.Invoke();
                return;
            }

            if (chosen.Intent == NpcCommandIntent.CarryBody)
            {
                CloseMenu(suppressCombat: false);
                _tryToggleCarry?.Invoke();
                return;
            }

            if (chosen.Intent == NpcCommandIntent.FreeChat)
            {
                _isTypingChat = true;
                _chatBuffer = string.Empty;
                return;
            }

            if (chosen.Intent == NpcCommandIntent.Trade)
            {
                OpenTradePicker(target, _activeSnapshot);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.SpendIntimateTime)
            {
                NpcContextSnapshot intimateSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);
                TryStartIntimateTime(target, intimateSnap, _lastNowMs);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.GiveOffer)
            {
                IReadOnlyList<NpcGiveChoice> choices = BuildGiveChoices();
                if (choices.Count == 0)
                {
                    string speaker = NpcInteractionLabels.FormatSpeakerTitle(_activeSnapshot);
                    _ui.ShowDialogue(speaker, "Tas dan uang tunaimu sedang kosong.", _lastNowMs, "TAS KOSONG", false);
                    CloseMenu(suppressCombat: false);
                    return;
                }

                _giveChoices = choices;
                _giveSelectedIndex = 0;
                _isPickingGive = true;
                return;
            }

            if (chosen.Intent == NpcCommandIntent.SaveContact)
            {
                NpcContextSnapshot saveSnap = BuildContextSnapshot(target, player);
                bool saved = SavePedAsPhoneContact(target, saveSnap, pushWelcomeSms: true);
                string speaker = NpcInteractionLabels.FormatSpeakerTitle(saveSnap);
                _ui.ShowDialogue(
                    speaker,
                    saved ? "Oke, nomor saya sudah masuk HP kamu. Hubungi kapan saja!" : "HP tidak tersedia saat ini.",
                    _lastNowMs,
                    saved ? "KONTAK DISIMPAN" : null,
                    false);
                CloseMenu(suppressCombat: false);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.CancelQuest)
            {
                if (_activeQuest != null && _activeQuest.GiverPedHandle == target.Handle)
                {
                    NpcContextSnapshot cancelSnap = BuildContextSnapshot(target, player);
                    _activeQuest = null;
                    int curTrust = _trustByPedHandle.TryGetValue(target.Handle, out int et) ? et : 0;
                    _trustByPedHandle[target.Handle] = NpcInteractionEngine.ClampTrust(curTrust - 5);
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(cancelSnap),
                        "Yah, tidak apa-apa kalau kamu lagi sibuk. Lain kali saja ya.",
                        _lastNowMs,
                        "MISI DIBATALKAN",
                        true);
                }

                CloseMenu(suppressCombat: false);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.AskForJob)
            {
                NpcContextSnapshot jobSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);

                if (_activeQuest != null)
                {
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(jobSnap),
                        "Selesaikan dulu misi yang sedang kamu jalankan ya.",
                        _lastNowMs,
                        null,
                        false);
                    return;
                }

                bool aiReady = _config != null && _config.EnableAiNpcChat &&
                    NpcAiChatEngine.FormatProviderBadge(_config.EnableAiNpcChat, _config.AiProvider, _config.AiApiKey)
                        .StartsWith("AI:", StringComparison.OrdinalIgnoreCase);

                if (aiReady)
                {
                    IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);
                    string prompt = "[AKSI PEMAIN] Pemain bertanya apakah kamu butuh bantuan atau ada misi spontan kecil yang bisa dikerjakan. Tawarkan 1 misi (action OFFER_QUEST) yang sesuai situasi & identitasmu.";
                    Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, jobSnap, historyCopy, prompt, _rng.Next(0, 100));
                    _pendingAi = new PendingAiRequest
                    {
                        TargetPed = target,
                        Snapshot = jobSnap,
                        PlayerMessage = "Ada yang bisa saya bantu?",
                        Task = task
                    };
                }
                else
                {
                    NpcQuestOffer offer = NpcInteractionEngine.GenerateOfflineQuestOffer(jobSnap, _rng.Next(0, 100));
                    string offerReply = offer.RewardCash > 0
                        ? $"Kebetulan banget! {offer.Description}. Kalau beres saya kasih ${offer.RewardCash}."
                        : $"Lagi kepepet banget nih... {offer.Description}. Kalau kamu bantu, saya nggak bakal lupa jasamu!";
                    var jobOutcome = new NpcInteractionOutcome(
                        offerReply,
                        "GENERIC_YES",
                        NpcCommandIntent.OfferQuest,
                        trustDelta: 2,
                        updatedMood: NpcMood.Friendly,
                        questOffer: offer);
                    ApplyOutcome(target, player, jobSnap, jobOutcome, isHostileCommand: false, usedLiveAi: false);
                }

                return;
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            if (chosen.Intent == NpcCommandIntent.Intimidate &&
                _zoneHeatTracker != null &&
                _zoneHeatTracker.IsGlobalCooldownActive(_lastNowMs, out long remMs))
            {
                int sec = Math.Max(1, (int)Math.Ceiling(remMs / 1000.0));
                _ui.ShowDialogue("EvoV", $"Tunggu {sec} detik sebelum mengancam target lain.", _lastNowMs, "COOLDOWN", isHostile: false);
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(snapshot, chosen.Intent, _rng.Next(0, 100));

            ApplyOutcome(target, player, snapshot, outcome, chosen.IsHostile, usedLiveAi: false, isIntimidateAction: chosen.Intent == NpcCommandIntent.Intimidate);
            CloseMenu(suppressCombat: false);
        }

        private IReadOnlyList<NpcGiveChoice> BuildGiveChoices()
        {
            var list = new List<NpcGiveChoice>(6);
            if (_inventoryService == null)
            {
                return list;
            }

            int cash = _inventoryService.GetCashTotal();
            if (cash >= 50)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $50", amount: 50));
            }

            if (cash >= 200)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $200", amount: 200));
            }

            InventoryData inv = _inventoryService.Inventory;
            ItemDefCatalog catalog = _inventoryService.Catalog;
            if (inv?.Items == null || inv.Items.Count == 0)
            {
                return list;
            }

            // Pass 1: consumables first (water, burger, snack, bandage, medkit, etc.)
            AddGiveItemsByFilter(list, inv.Items, catalog, consumablesOnly: true);
            // Pass 2: other non-weapon, non-cash items
            if (list.Count < 6)
            {
                AddGiveItemsByFilter(list, inv.Items, catalog, consumablesOnly: false);
            }

            return list;
        }

        private void AddGiveItemsByFilter(
            List<NpcGiveChoice> targetList,
            List<InventoryItem> items,
            ItemDefCatalog catalog,
            bool consumablesOnly)
        {
            for (int i = 0; i < items.Count && targetList.Count < 6; i++)
            {
                InventoryItem item = items[i];
                if (item == null || item.Amount <= 0 || string.IsNullOrWhiteSpace(item.DefName))
                {
                    continue;
                }

                if (string.Equals(item.DefName, ItemDef.NameCash, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (_inventoryService.IsSlotEquipped(item.Slot))
                {
                    continue;
                }

                ItemDef def = null;
                catalog?.TryGet(item.DefName, out def);
                bool isConsumable = def != null && string.Equals(def.Type, ItemDef.TypeConsumable, StringComparison.OrdinalIgnoreCase);
                bool isWeapon = def != null && string.Equals(def.Type, ItemDef.TypeWeapon, StringComparison.OrdinalIgnoreCase);

                if (consumablesOnly && !isConsumable)
                {
                    continue;
                }

                if (!consumablesOnly && (isConsumable || isWeapon))
                {
                    continue;
                }

                string label = (def != null && !string.IsNullOrWhiteSpace(def.Label)) ? def.Label : item.DefName;
                string display = $"{label} (x{item.Amount})";
                int heal = def != null ? Math.Max(def.HealAmount, def.HungerAmount > 0 ? 15 : 0) : 0;
                targetList.Add(new NpcGiveChoice(false, item.Slot, item.DefName, display, 1, heal));
            }
        }

        private void ExecuteGiveChoice(int index)
        {
            if (!IsPickingGive || index < 0 || index >= _giveChoices.Count)
            {
                return;
            }

            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists() || _inventoryService == null)
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcGiveChoice choice = _giveChoices[index];
            bool transferred = choice.IsCash
                ? _inventoryService.ApplyCashDelta(-choice.Amount, "give-npc-cash")
                : _inventoryService.TransferSlotToNpc(choice.Slot, choice.Amount);

            if (!transferred)
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            // If player gave cash, add it to the ped's pocket; if item, add to NPC's own inventory and heal if consumable.
            try
            {
                if (choice.IsCash)
                {
                    int pedMoney = EvoVNatives.GetPedMoney(target.Handle);
                    EvoVNatives.SetPedMoney(target.Handle, pedMoney + choice.Amount);
                    if (_assignedTasksByPedHandle.TryGetValue(target.Handle, out NpcAssignedTaskRecord taskRec))
                    {
                        taskRec.PaidSoFar += choice.Amount;
                    }
                }
                else
                {
                    NpcArchetype arch = ResolveArchetype(target);
                    Dictionary<string, int> pocket = GetOrInitNpcInventory(target.Handle, unchecked((uint)target.Model.Hash), arch);
                    pocket[choice.DefName] = (pocket.TryGetValue(choice.DefName, out int curQty) ? curQty : 0) + choice.Amount;

                    if (choice.HealAmount > 0 && target.Health < target.MaxHealth)
                    {
                        target.Health = Math.Min(target.MaxHealth, target.Health + choice.HealAmount);
                    }
                }
            }
            catch
            {
                // Non-fatal
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            ApplyGiftAffectionBonus(target, snapshot, choice.IsCash, choice.Amount);
            IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);
            string cleanItemLabel = choice.Label;
            int parenIdx = cleanItemLabel.IndexOf(" (x", StringComparison.Ordinal);
            if (!choice.IsCash && parenIdx > 0)
            {
                cleanItemLabel = cleanItemLabel.Substring(0, parenIdx);
            }

            CloseMenu(suppressCombat: false);

            if (TryAdvanceQuestFromGift(target, player, choice))
            {
                return;
            }

            try
            {
                EvoVNatives.TaskStandStill(target.Handle, 6500);
                EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 6500);
            }
            catch
            {
                // Non-fatal
            }

            string eventPrompt = NpcAiChatEngine.BuildGiftEventPromptMessage(cleanItemLabel, choice.Amount, choice.IsCash);
            bool aiReady = _config != null && _config.EnableAiNpcChat &&
                NpcAiChatEngine.FormatProviderBadge(_config.EnableAiNpcChat, _config.AiProvider, _config.AiApiKey)
                    .StartsWith("AI:", StringComparison.OrdinalIgnoreCase);

            if (aiReady)
            {
                int roll = _rng.Next(0, 100);
                Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, snapshot, historyCopy, eventPrompt, roll);
                _pendingAi = new PendingAiRequest
                {
                    TargetPed = target,
                    Snapshot = snapshot,
                    PlayerMessage = choice.IsCash ? $"Memberi ${choice.Amount}" : $"Memberi {cleanItemLabel}",
                    Task = task
                };
            }
            else
            {
                NpcInteractionOutcome offlineGift = NpcAiChatEngine.EvaluateOfflineGiftReaction(snapshot, cleanItemLabel, choice.Amount, choice.IsCash);
                AppendHistory(target.Handle, choice.IsCash ? $"Memberi ${choice.Amount}" : $"Memberi {cleanItemLabel}", offlineGift.ReplyText);
                ApplyOutcome(target, player, snapshot, offlineGift, isHostileCommand: false, usedLiveAi: false);
            }
        }

        private void ApplyOutcome(
            Ped target,
            Ped player,
            NpcContextSnapshot snapshot,
            NpcInteractionOutcome outcome,
            bool isHostileCommand,
            bool usedLiveAi,
            bool isIntimidateAction = false)
        {
            if (outcome.TrustDelta != 0)
            {
                int currentTrust = _trustByPedHandle.TryGetValue(target.Handle, out int existing) ? existing : 0;
                int nextTrust = NpcInteractionEngine.ClampTrust(currentTrust + outcome.TrustDelta);
                _trustByPedHandle[target.Handle] = nextTrust;
                if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord rec))
                {
                    rec.TrustScore = nextTrust;
                }
            }

            if (outcome.UpdatedMood.HasValue)
            {
                _moodByPedHandle[target.Handle] = outcome.UpdatedMood.Value;
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.HandsUp ||
                     outcome.ResolvedAction == NpcCommandIntent.Flee ||
                     outcome.ResolvedAction == NpcCommandIntent.CoercedFollow)
            {
                _moodByPedHandle[target.Handle] = NpcMood.Scared;
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.Attack)
            {
                _moodByPedHandle[target.Handle] = NpcMood.Hostile;
            }

            if (!string.IsNullOrWhiteSpace(outcome.MemoryNote))
            {
                string existingMem = _memoryByPedHandle.TryGetValue(target.Handle, out string m) ? m : string.Empty;
                _memoryByPedHandle[target.Handle] = NpcAiChatEngine.MergeMemorySummary(existingMem, outcome.MemoryNote);
            }

            if (!string.IsNullOrEmpty(outcome.SpeechName))
            {
                try
                {
                    EvoVNatives.PlayPedAmbientSpeechNative(target.Handle, outcome.SpeechName, "SPEECH_PARAMS_FORCE_NORMAL");
                }
                catch
                {
                    // Ambient speech is best-effort
                }
            }

            string extraTag = usedLiveAi ? "AI" : null;
            bool isHostileToast = isHostileCommand || outcome.ResolvedAction == NpcCommandIntent.Attack ||
                outcome.ResolvedAction == NpcCommandIntent.CallPolice || outcome.ResolvedAction == NpcCommandIntent.CallBackup;
            if (outcome.CashHandedOver > 0)
            {
                bool cashAdded = _inventoryService != null && _inventoryService.ApplyCashDelta(outcome.CashHandedOver, "npc-intimidate");
                if (cashAdded)
                {
                    try
                    {
                        int pedMoney = EvoVNatives.GetPedMoney(target.Handle);
                        EvoVNatives.SetPedMoney(target.Handle, Math.Max(0, pedMoney - outcome.CashHandedOver));
                    }
                    catch
                    {
                        // Non-fatal
                    }

                    extraTag = "+$" + outcome.CashHandedOver.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                }
                else
                {
                    extraTag = "TAS PENUH";
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.GiveItem &&
                     outcome.GiftItemAmount > 0 &&
                     _inventoryService != null)
            {
                string itemToGive = TakeItemFromNpcPocket(target.Handle, snapshot.ModelHash, snapshot.Archetype, outcome.GiftItemDefName);
                if (!string.IsNullOrEmpty(itemToGive) && _inventoryService.AddItem(itemToGive, outcome.GiftItemAmount))
                {
                    _inventoryService.SaveNow("npc-give-item");
                    string itemLabel = itemToGive;
                    if (_inventoryService.Catalog != null &&
                        _inventoryService.Catalog.TryGet(itemToGive, out ItemDef giftDef) &&
                        giftDef != null)
                    {
                        itemLabel = string.IsNullOrWhiteSpace(giftDef.Label) ? itemToGive : giftDef.Label;
                        _inventoryService.NotifyItemToast(giftDef, ItemToastKind.Received, "DITERIMA", "x" + outcome.GiftItemAmount);
                    }

                    extraTag = "+" + outcome.GiftItemAmount + " " + itemLabel.ToUpperInvariant();
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.SaveContact)
            {
                if (SavePedAsPhoneContact(target, snapshot, pushWelcomeSms: true))
                {
                    extraTag = "KONTAK DISIMPAN";
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.OfferQuest &&
                     outcome.QuestOffer.HasValue &&
                     outcome.QuestOffer.Value.HasOffer &&
                     _activeQuest == null)
            {
                StartNpcQuest(target, player, snapshot, outcome.QuestOffer.Value);
                extraTag = outcome.QuestOffer.Value.RewardCash > 0
                    ? "MISI BARU | +$" + outcome.QuestOffer.Value.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                    : "MISI BARU | TRUST +30";
            }
            else if (outcome.AssignedTask.HasValue && outcome.AssignedTask.Value.HasTask)
            {
                NpcAssignedTaskInfo taskInfo = outcome.AssignedTask.Value;
                if (taskInfo.Status == NpcAssignedTaskStatus.Completed)
                {
                    _assignedTasksByPedHandle.Remove(target.Handle);
                    extraTag = "TUGAS SELESAI";
                }
                else
                {
                    if (!_assignedTasksByPedHandle.TryGetValue(target.Handle, out NpcAssignedTaskRecord existingTask))
                    {
                        existingTask = new NpcAssignedTaskRecord { AssignedAtMs = _lastNowMs };
                        _assignedTasksByPedHandle[target.Handle] = existingTask;
                    }

                    existingTask.Status = taskInfo.Status;
                    if (!string.IsNullOrWhiteSpace(taskInfo.Description))
                    {
                        existingTask.Description = taskInfo.Description;
                    }

                    if (taskInfo.AgreedFee > 0)
                    {
                        existingTask.RequestedFee = taskInfo.AgreedFee;
                    }

                    if (taskInfo.Status == NpcAssignedTaskStatus.Negotiating)
                    {
                        extraTag = existingTask.RequestedFee > 0
                            ? "TAWAR $" + existingTask.RequestedFee.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                            : "TAWAR TUGAS";
                    }
                    else
                    {
                        extraTag = existingTask.RequestedFee > 0
                            ? "TUGAS DITERIMA | $" + existingTask.RequestedFee.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                            : "TUGAS DITERIMA";
                    }
                }
            }
            else if (outcome.TradeProposal.HasValue && outcome.TradeProposal.Value.HasProposal)
            {
                string tradeTag = TryHandleIncomingAiTradeProposal(target, snapshot, outcome.TradeProposal.Value);
                if (!string.IsNullOrEmpty(tradeTag))
                {
                    extraTag = tradeTag;
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.CoercedFollow)
            {
                extraTag = "PAKSA IKUT";
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.CreateDistraction)
            {
                extraTag = "DISTRAKSI";
            }
            string relTag = ApplyRelationshipOutcome(target, snapshot, outcome);
            if (string.IsNullOrEmpty(extraTag) && !string.IsNullOrEmpty(relTag))
            {
                extraTag = usedLiveAi ? ("AI | " + relTag) : relTag;
            }
            else if (string.IsNullOrEmpty(extraTag) && outcome.TrustDelta != 0)
            {
                string sign = outcome.TrustDelta > 0 ? "+" : string.Empty;
                string trustTag = "TRUST " + sign + outcome.TrustDelta.ToString(System.Globalization.CultureInfo.InvariantCulture);
                extraTag = usedLiveAi ? ("AI | " + trustTag) : trustTag;
            }

            if (_contactIdByPedHandle.ContainsKey(target.Handle))
            {
                SavePedAsPhoneContact(target, snapshot, pushWelcomeSms: false);
            }

            string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
            _ui.ShowDialogue(speaker, outcome.ReplyText, _lastNowMs, extraTag, isHostileToast);

            if (outcome.ResolvedAction == NpcCommandIntent.HandsUp ||
                outcome.ResolvedAction == NpcCommandIntent.CoercedFollow ||
                outcome.ResolvedAction == NpcCommandIntent.CreateDistraction ||
                outcome.ResolvedAction == NpcCommandIntent.Flee ||
                outcome.ResolvedAction == NpcCommandIntent.CallPolice ||
                outcome.ResolvedAction == NpcCommandIntent.Attack ||
                outcome.ResolvedAction == NpcCommandIntent.CallBackup)
            {
                if (IsOpen && _activePed != null && _activePed.Handle == target.Handle)
                {
                    CloseMenu(suppressCombat: false);
                }
            }

            ApplyPhysicalAction(target, player, snapshot, outcome.ResolvedAction);

            bool triggeredRobberyOrExtortion = isIntimidateAction || outcome.CashHandedOver > 0;
            if (triggeredRobberyOrExtortion)
            {
                if (_npcRegistry != null)
                {
                    Vector3 tPos = target.Position;
                    bool isTargetCop = snapshot.Archetype == NpcArchetype.Police;
                    bool isTargetGang = snapshot.Archetype == NpcArchetype.GangMember || snapshot.Archetype == NpcArchetype.Security;
                    NpcTrackedState st = _npcRegistry.EnsureTracked(target.Handle, tPos.X, tPos.Y, tPos.Z, isTargetCop, isTargetGang, _lastNowMs);
                    if (st != null)
                    {
                        st.HasBeenExtorted = true;
                        st.RecentRobberyUntilMs = Math.Max(st.RecentRobberyUntilMs, _lastNowMs + NpcLootEvaluator.LootRobberyLatchMs);
                        if (outcome.CashHandedOver > 0 || outcome.ResolvedAction == NpcCommandIntent.HandsUp)
                        {
                            st.CashDroppedForExtortion = true;
                            st.PedMoney = 0;
                            try { EvoVNatives.SetPedMoney(target.Handle, 0); } catch { }
                        }
                    }
                }

                // Sync with NpcBrainModule: Zone Heat, crowd panic, and Witness -> BOLO -> DPO
                _reportExtortionCrime?.Invoke(_lastNowMs, target.Position, target.Handle, snapshot.ZoneCode, snapshot.PlayerHasFirearm);
            }

            bool shouldReportPolice = snapshot.Archetype != NpcArchetype.GangMember;
            bool isCop = snapshot.Archetype == NpcArchetype.Police;
            if (outcome.ResolvedAction == NpcCommandIntent.HandsUp)
            {
                SchedulePostRobberyReaction(target, speaker, isCop, alreadyFleeing: false, willReportPolice: shouldReportPolice);
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.Flee &&
                     shouldReportPolice &&
                     (triggeredRobberyOrExtortion || outcome.TrustDelta <= -8 || outcome.UpdatedMood == NpcMood.Scared))
            {
                bool hasPhone = CanPedReportPolice(target, isCop, materializeLoot: true);
                if (hasPhone)
                {
                    SchedulePostRobberyReaction(target, speaker, isCop, alreadyFleeing: true, willReportPolice: true);
                }
                else
                {
                    _ui.ShowDialogue(speaker, "Korban kabur, tapi tidak punya HP untuk melapor polisi!", _lastNowMs, "TANPA HP", isHostile: false);
                }
            }
        }

        private void ScanClosestInteractablePed(Ped player)
        {
            Ped bestPed = null;
            float bestScore = float.MaxValue;
            bool bestInSameVehicle = false;
            Vector3 playerPos = player.Position;
            Vector3 lookDir;
            try
            {
                lookDir = GameplayCamera.Direction;
                if (lookDir.LengthSquared() < 0.01f)
                {
                    lookDir = player.ForwardVector;
                }
            }
            catch
            {
                lookDir = player.ForwardVector;
            }

            int prevHandle = _candidatePed != null && _candidatePed.Exists() ? _candidatePed.Handle : 0;
            bool playerInVeh = player.IsInVehicle();
            Vehicle playerVeh = playerInVeh ? player.CurrentVehicle : null;
            float vehSpeed = (playerVeh != null && playerVeh.Exists()) ? playerVeh.Speed : 0f;
            float scanRadius = playerInVeh
                ? (vehSpeed <= VehicleOutsideMaxSpeedMps ? VehicleOutsideInteractRangeMeters + 0.5f : 5.0f)
                : InteractRangeMeters + 0.8f;

            Ped[] nearby = World.GetNearbyPeds(player, scanRadius);
            if (nearby != null)
            {
                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped ped = nearby[i];
                    if (ped == null || !ped.Exists() || ped.Handle == player.Handle)
                    {
                        continue;
                    }

                    bool sameVeh = playerInVeh && playerVeh != null && playerVeh.Exists() && ped.IsInVehicle(playerVeh);
                    if (playerInVeh)
                    {
                        if (!sameVeh)
                        {
                            if (vehSpeed > VehicleOutsideMaxSpeedMps)
                            {
                                continue;
                            }

                            if (!IsPedInteractable(ped, player, VehicleOutsideInteractRangeMeters, allowInSameVehicle: false))
                            {
                                continue;
                            }
                        }
                        else if (!IsPedInteractable(ped, player, 6.0f, allowInSameVehicle: true))
                        {
                            continue;
                        }
                    }
                    else
                    {
                        bool companionInCar = ped.IsInVehicle() && _companions.ContainsKey(ped.Handle);
                        float range = companionInCar ? 3.8f : InteractRangeMeters;
                        if (!IsPedInteractable(ped, player, range, allowInSameVehicle: companionInCar))
                        {
                            continue;
                        }
                    }

                    Vector3 delta = ped.Position - playerPos;
                    float dist = delta.Length();
                    float dot = dist > 0.01f ? Vector3.Dot(delta / dist, lookDir) : 1f;
                    float score = dist - Math.Max(0f, dot) * 0.9f;

                    // Prioritize passengers in the same vehicle over outside pedestrians
                    if (sameVeh)
                    {
                        score -= 3.0f;
                    }

                    // Light hysteresis so the floating world-space badge stays steady in crowds
                    if (ped.Handle == prevHandle)
                    {
                        score -= 0.30f;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPed = ped;
                        bestInSameVehicle = sameVeh;
                    }
                }
            }

            _candidatePed = bestPed;
            _candidateIsInSameVehicle = bestPed != null && bestInSameVehicle;
            _candidateArchetype = bestPed != null ? ResolveArchetype(bestPed) : NpcArchetype.Civilian;
            if (bestPed != null && bestPed.Exists())
            {
                if (_customIdentityByPedHandle.TryGetValue(bestPed.Handle, out NpcIdentityProfile customId))
                {
                    _candidateShortName = customId.Name;
                    _candidateRoleLabel = customId.Occupation;
                    _candidateDisplayName = customId.Name + " (" + customId.Occupation + ")";
                }
                else
                {
                    uint mh = unchecked((uint)bestPed.Model.Hash);
                    NpcPersonalityTrait pTrait = NpcInteractionEngine.ResolvePersonality(bestPed.Handle, mh, _candidateArchetype);
                    Vector3 bPos = bestPed.Position;
                    string zc = EvoVNatives.GetNameOfZone(bPos.X, bPos.Y, bPos.Z);
                    NpcIdentityProfile id = NpcInteractionEngine.ResolveIdentity(
                        bestPed.Handle,
                        mh,
                        _candidateArchetype,
                        pTrait,
                        bestPed.Gender == Gender.Female,
                        zc);
                    _candidateShortName = id.Name;
                    _candidateRoleLabel = id.Occupation;
                    _candidateDisplayName = id.Name + " (" + id.Occupation + ")";
                }
            }
            else
            {
                _candidateShortName = string.Empty;
                _candidateRoleLabel = string.Empty;
                _candidateDisplayName = string.Empty;
            }
        }

        private bool IsPedStillInteractableForOpenMenu(Ped ped, Ped player, float extraRange)
        {
            if (ped == null || !ped.Exists() || player == null || !player.Exists())
            {
                return false;
            }

            bool playerInVeh = player.IsInVehicle();
            Vehicle playerVeh = playerInVeh ? player.CurrentVehicle : null;
            if (playerInVeh && playerVeh != null && playerVeh.Exists() && ped.IsInVehicle(playerVeh))
            {
                return IsPedInteractable(ped, player, 10f, allowInSameVehicle: true);
            }

            if (playerInVeh)
            {
                float speed = (playerVeh != null && playerVeh.Exists()) ? playerVeh.Speed : 0f;
                if (speed > VehicleOutsideAutoCloseSpeedMps)
                {
                    return false;
                }

                return IsPedInteractable(ped, player, VehicleOutsideAutoCloseRangeMeters + extraRange, allowInSameVehicle: false);
            }

            bool companionInCar = ped.IsInVehicle() && _companions.ContainsKey(ped.Handle);
            return IsPedInteractable(ped, player, MenuAutoCloseRangeMeters + extraRange, allowInSameVehicle: companionInCar);
        }

        private bool IsPedInteractable(Ped ped, Ped player, float maxRange, bool allowInSameVehicle = false)
        {
            if (ped == null || !ped.Exists() || ped.Handle == player.Handle)
            {
                return false;
            }

            if (_isPedStoredInTrunk != null && _isPedStoredInTrunk(ped.Handle))
            {
                return false;
            }

            if (!ped.IsHuman)
            {
                return false;
            }

            if (ped.IsDead)
            {
                if (player.IsInVehicle() || ped.IsInVehicle())
                {
                    return false;
                }
            }
            else if (ped.IsRagdoll)
            {
                return false;
            }

            if (ped.IsInVehicle() && !allowInSameVehicle)
            {
                return false;
            }

            if (Vector3.Distance(player.Position, ped.Position) > maxRange)
            {
                return false;
            }

            if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
            {
                if (tracked.IsBeingCarried)
                {
                    return false;
                }

                if (!ped.IsDead &&
                    (tracked.CurrentState == NpcBehaviorState.Combat ||
                     tracked.CurrentState == NpcBehaviorState.Fleeing))
                {
                    return false;
                }

                if (player.IsInVehicle() && tracked.CurrentState == NpcBehaviorState.Restrained)
                {
                    return false;
                }
            }

            return true;
        }

        public string RegisterOrResolvePedIdentity(int pedHandle, string overrideName = null, string overrideOccupation = null)
        {
            if (pedHandle == 0)
            {
                return string.Empty;
            }

            Ped ped = Entity.FromHandle(pedHandle) as Ped;
            if (ped == null || !ped.Exists())
            {
                return string.Empty;
            }

            NpcArchetype archetype = ResolveArchetype(ped);
            uint modelHash = unchecked((uint)ped.Model.Hash);
            NpcPersonalityTrait personality = NpcInteractionEngine.ResolvePersonality(ped.Handle, modelHash, archetype);
            bool isFemale = ped.Gender == Gender.Female;
            Vector3 pos = ped.Position;
            string zoneCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);

            NpcIdentityProfile baseId = NpcInteractionEngine.ResolveIdentity(
                ped.Handle,
                modelHash,
                archetype,
                personality,
                isFemale,
                zoneCode);

            string resolvedName = !string.IsNullOrWhiteSpace(overrideName) ? overrideName.Trim() : baseId.Name;
            string resolvedOccupation = !string.IsNullOrWhiteSpace(overrideOccupation) ? overrideOccupation.Trim() : baseId.Occupation;

            _customIdentityByPedHandle[ped.Handle] = new NpcIdentityProfile(
                resolvedName,
                resolvedOccupation,
                baseId.SpeakingStyle,
                baseId.Quirk);

            return resolvedName;
        }

        public void UnregisterPedIdentity(int pedHandle)
        {
            if (pedHandle != 0)
            {
                _customIdentityByPedHandle.Remove(pedHandle);
            }
        }

        private NpcContextSnapshot BuildContextSnapshot(Ped ped, Ped player)
        {
            NpcArchetype archetype = ResolveArchetype(ped);
            uint modelHash = unchecked((uint)ped.Model.Hash);
            NpcPersonalityTrait personality = NpcInteractionEngine.ResolvePersonality(ped.Handle, modelHash, archetype);
            bool isFemale = ped.Gender == Gender.Female;

            Vector3 pos = ped.Position;
            string zoneCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);
            string zoneName = NpcInteractionLabels.FormatZoneName(zoneCode);
            string streetName = string.Empty;
            try
            {
                streetName = World.GetStreetName(pos) ?? string.Empty;
            }
            catch
            {
                streetName = string.Empty;
            }

            NpcIdentityProfile identity = _customIdentityByPedHandle.TryGetValue(ped.Handle, out NpcIdentityProfile customIdentity)
                ? customIdentity
                : NpcInteractionEngine.ResolveIdentity(
                    ped.Handle,
                    modelHash,
                    archetype,
                    personality,
                    isFemale,
                    zoneCode);

            bool hasWeapon = false;
            bool playerHasFirearm = false;
            string weaponName = string.Empty;
            bool isAiming = false;
            int wantedLevel = 0;
            int playerHealthPct = 100;
            int npcHealthPct = 100;
            try
            {
                Weapon currentWeapon = player.Weapons?.Current;
                if (currentWeapon != null && currentWeapon.Hash != WeaponHash.Unarmed)
                {
                    hasWeapon = true;
                    playerHasFirearm = NpcThreatEvaluator.Classify(currentWeapon.Group) >= WeaponThreat.Pistol;
                    weaponName = currentWeapon.Hash.ToString();
                }

                isAiming = Game.Player != null && Game.Player.IsAiming;
                wantedLevel = Game.Player?.Wanted != null ? Game.Player.Wanted.WantedLevel : 0;
                playerHealthPct = ComputeHealthPercent(player.Health, player.MaxHealth);
                npcHealthPct = ComputeHealthPercent(ped.Health, ped.MaxHealth);
            }
            catch
            {
                hasWeapon = false;
            }

            bool npcHasWeapon = false;
            string npcWeaponName = string.Empty;
            try
            {
                Weapon npcBest = ped.Weapons?.BestWeapon;
                if (npcBest != null && npcBest.Hash != WeaponHash.Unarmed)
                {
                    npcHasWeapon = true;
                    npcWeaponName = npcBest.Hash.ToString();
                }
                else
                {
                    Weapon npcCur = ped.Weapons?.Current;
                    if (npcCur != null && npcCur.Hash != WeaponHash.Unarmed)
                    {
                        npcHasWeapon = true;
                        npcWeaponName = npcCur.Hash.ToString();
                    }
                }
            }
            catch
            {
                npcHasWeapon = false;
            }

            Vehicle nearbyVeh = FindPlayerVehicle(player);
            bool hasVehicle = nearbyVeh != null && nearbyVeh.Exists();
            string vehicleName = string.Empty;
            bool vehicleDamaged = false;
            if (hasVehicle)
            {
                try
                {
                    vehicleName = !string.IsNullOrEmpty(nearbyVeh.LocalizedName) ? nearbyVeh.LocalizedName : nearbyVeh.DisplayName;
                    vehicleDamaged = nearbyVeh.BodyHealth < 820f || nearbyVeh.EngineHealth < 800f;
                }
                catch
                {
                    vehicleName = string.Empty;
                }
            }

            bool isCompanion = _companions.TryGetValue(ped.Handle, out NpcCompanionRecord compRec);
            bool isCompanionInVehicle = false;
            if (isCompanion)
            {
                try { isCompanionInVehicle = ped.IsInVehicle(); } catch { isCompanionInVehicle = false; }
            }

            NpcPedSocialGroup socialGroup = NpcPedProfileCatalog.TryGet(modelHash, out NpcPedModelProfile modelProfile)
                ? modelProfile.SocialGroup
                : NpcPedSocialGroup.StreetUrban;
            bool isSurrendered = false;
            bool isRestrained = false;
            bool isBeingCarried = false;
            bool isWounded = false;
            bool hasBeenExtorted = false;
            bool cashAlreadyTaken = false;
            bool isRobberyLatchActive = false;
            int nearbyBystanderCount = 0;
            if (_npcRegistry != null)
            {
                if (_npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
                {
                    isSurrendered = tracked.CurrentState == NpcBehaviorState.Surrendered;
                    isRestrained = tracked.CurrentState == NpcBehaviorState.Restrained;
                    isBeingCarried = tracked.IsBeingCarried;
                    isWounded = !ped.IsDead && tracked.IsDeadOrInjured;
                    hasBeenExtorted = tracked.HasBeenExtorted;
                    cashAlreadyTaken = tracked.CashDroppedForExtortion;
                    isRobberyLatchActive = NpcThreatEvaluator.IsRobberyLatchActive(tracked.RecentRobberyUntilMs, _lastNowMs);
                }

                const float bystanderRadiusSq = 18f * 18f;
                foreach (KeyValuePair<int, NpcTrackedState> pair in _npcRegistry.States)
                {
                    NpcTrackedState other = pair.Value;
                    if (other == null || other.PedHandle == ped.Handle || other.IsDeadOrInjured || other.IsPlayerCompanion || other.IsBeingCarried)
                    {
                        continue;
                    }

                    float dx = other.X - pos.X;
                    float dy = other.Y - pos.Y;
                    float dz = other.Z - pos.Z;
                    if ((dx * dx) + (dy * dy) + (dz * dz) <= bystanderRadiusSq)
                    {
                        nearbyBystanderCount++;
                    }
                }
            }

            int zoneHeatLevel = _zoneHeatTracker != null ? _zoneHeatTracker.GetZoneHeat(zoneCode, _lastNowMs) : 0;

            int trust = _trustByPedHandle.TryGetValue(ped.Handle, out int storedTrust) ? storedTrust : 0;
            NpcMood mood = _moodByPedHandle.TryGetValue(ped.Handle, out NpcMood storedMood)
                ? storedMood
                : NpcInteractionEngine.ResolveInitialMood(personality);

            int npcPocketCash = 0;
            try
            {
                npcPocketCash = Math.Max(0, EvoVNatives.GetPedMoney(ped.Handle));
            }
            catch
            {
                npcPocketCash = 0;
            }

            string npcInventorySummary = BuildNpcInventorySummary(ped.Handle, modelHash, archetype);
            string memorySummary = _memoryByPedHandle.TryGetValue(ped.Handle, out string mem) ? mem : string.Empty;
            bool isSavedContact = _contactIdByPedHandle.ContainsKey(ped.Handle);
            string incident = DetectRecentWorldIncident(player, wantedLevel);

            return new NpcContextSnapshot
            {
                PedHandle = ped.Handle,
                ModelHash = modelHash,
                Archetype = archetype,
                Personality = personality,
                IsFemale = isFemale,
                NpcName = identity.Name,
                NpcOccupation = identity.Occupation,
                NpcSpeakingStyle = identity.SpeakingStyle,
                NpcQuirk = identity.Quirk,
                Mood = mood,
                ZoneCode = zoneCode,
                ZoneDisplayName = zoneName,
                StreetName = streetName,
                HourOfDay = GTA.Chrono.GameClock.Hour,
                WeatherName = World.Weather.ToString(),
                PlayerWantedLevel = wantedLevel,
                PlayerHealthPercent = playerHealthPct,
                PlayerIsInjured = playerHealthPct < 65,
                PlayerIsAiming = isAiming,
                NpcHealthPercent = npcHealthPct,
                RecentWorldIncident = incident,
                PlayerHasWeapon = hasWeapon,
                PlayerHasFirearm = playerHasFirearm,
                PlayerWeaponName = weaponName,
                NpcHasWeapon = npcHasWeapon,
                NpcWeaponName = npcWeaponName,
                HasBeenExtorted = hasBeenExtorted,
                CashAlreadyTaken = cashAlreadyTaken,
                IsRobberyLatchActive = isRobberyLatchActive,
                NearbyBystanderCount = nearbyBystanderCount,
                ZoneHeatLevel = zoneHeatLevel,
                PlayerHasNearbyVehicle = hasVehicle,
                PlayerVehicleName = vehicleName ?? string.Empty,
                PlayerVehicleDamaged = vehicleDamaged,
                PlayerHasWaypoint = World.WaypointBlip != null && World.WaypointBlip.Exists(),
                NpcPocketCash = npcPocketCash,
                NpcTransferSpent = GetNpcTransferSpent(ped.Handle),
                NpcInventorySummary = npcInventorySummary,
                PlayerCash = _inventoryService != null ? _inventoryService.GetCashTotal() : 0,
                PlayerBankBalance = _getPlayerBankBalance != null ? Math.Max(0, _getPlayerBankBalance()) : 0,
                PlayerHasPhone = PlayerHasPhoneItem(),
                PlayerInventorySummary = BuildPlayerInventorySummaryForAi(),
                NpcMemorySummary = memorySummary,
                IsSavedContact = isSavedContact,
                ArrivedByPhoneMeetup = _meetupPedHandles.Contains(ped.Handle),
                NpcHasPhone = CanPedReportPolice(ped, archetype == NpcArchetype.Police, materializeLoot: false),
                HasActiveQuestWithThisNpc = _activeQuest != null && _activeQuest.GiverPedHandle == ped.Handle,
                HasAnyActiveQuest = _activeQuest != null,
                ActiveQuestSummary = _activeQuest != null && _activeQuest.GiverPedHandle == ped.Handle
                    ? _activeQuest.Description
                    : string.Empty,
                NpcAssignedTaskSummary = FormatAssignedTaskSummary(ped.Handle),
                IsCompanion = isCompanion,
                IsCoercedFollowing = IsPedCoercedFollowing(ped.Handle),
                IsWaiting = isCompanion && compRec.Mode == NpcCompanionMode.Waiting,
                IsGuarding = isCompanion && compRec.Mode == NpcCompanionMode.Guarding,
                IsDrivingToWaypoint = isCompanion && compRec.Mode == NpcCompanionMode.DrivingToWaypoint,
                IsSurrendered = isSurrendered,
                IsRestrained = isRestrained,
                IsBeingCarried = isBeingCarried,
                IsDead = ped.IsDead,
                IsWounded = isWounded,
                ActiveCompanionCount = _companions.Count,
                TrustScore = trust,
                RelationshipStage = GetPedRelationshipStage(ped.Handle),
                AffectionScore = GetPedAffectionScore(ped.Handle),
                IsInsidePlayerSafehouse = IsPlayerInsideSafehouse(),
                SocialGroup = socialGroup,
                IsCompanionInVehicle = isCompanionInVehicle,
                IsCompanionAggressive = isCompanion && compRec.IsAggressiveCombat,
                IsStayingAtSafehouse = isCompanion && compRec.Mode == NpcCompanionMode.StayingAtSafehouse,
                AllowFreeChat = true
            };
        }

        private Dictionary<string, int> GetOrInitNpcInventory(int pedHandle, uint modelHash, NpcArchetype archetype)
        {
            if (!_npcInventoryByPedHandle.TryGetValue(pedHandle, out Dictionary<string, int> pocket))
            {
                pocket = NpcInteractionEngine.GenerateInitialNpcInventory(pedHandle, modelHash, archetype);
                _npcInventoryByPedHandle[pedHandle] = pocket;
            }

            return pocket;
        }

        private string TakeItemFromNpcPocket(int pedHandle, uint modelHash, NpcArchetype archetype, string preferredDefName)
        {
            Dictionary<string, int> pocket = GetOrInitNpcInventory(pedHandle, modelHash, archetype);
            if (pocket.Count == 0)
            {
                return string.Empty;
            }

            string chosen = string.Empty;
            if (!string.IsNullOrWhiteSpace(preferredDefName) &&
                pocket.TryGetValue(preferredDefName, out int qty) && qty > 0)
            {
                chosen = preferredDefName;
            }
            else
            {
                foreach (KeyValuePair<string, int> kv in pocket)
                {
                    if (kv.Value > 0)
                    {
                        chosen = kv.Key;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(chosen))
            {
                return string.Empty;
            }

            int remaining = pocket[chosen] - 1;
            if (remaining <= 0)
            {
                pocket.Remove(chosen);
            }
            else
            {
                pocket[chosen] = remaining;
            }

            return chosen;
        }

        private static int ComputeHealthPercent(int health, int maxHealth)
        {
            if (maxHealth <= 100)
            {
                if (maxHealth <= 0) return 100;
                return Math.Max(0, Math.Min(100, (int)Math.Round(health * 100.0 / maxHealth)));
            }

            double normalized = (health - 100.0) / Math.Max(1.0, maxHealth - 100.0);
            return Math.Max(0, Math.Min(100, (int)Math.Round(normalized * 100.0)));
        }

        private string BuildNpcInventorySummary(int pedHandle, uint modelHash, NpcArchetype archetype)
        {
            Dictionary<string, int> pocket = GetOrInitNpcInventory(pedHandle, modelHash, archetype);
            if (pocket.Count == 0)
            {
                return string.Empty;
            }

            var pairs = new List<KeyValuePair<string, int>>(pocket.Count);
            ItemDefCatalog catalog = _inventoryService?.Catalog;
            foreach (KeyValuePair<string, int> kv in pocket)
            {
                if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key))
                {
                    continue;
                }

                string label = kv.Key;
                if (catalog != null && catalog.TryGet(kv.Key, out ItemDef def) && !string.IsNullOrWhiteSpace(def.Label))
                {
                    label = def.Label;
                }

                pairs.Add(new KeyValuePair<string, int>(label, kv.Value));
            }

            return NpcAiChatEngine.FormatInventorySummary(pairs, maxEntries: 8);
        }

        private string DetectRecentWorldIncident(Ped player, int wantedLevel)
        {
            try
            {
                if (player != null && player.Exists() && player.IsShooting)
                {
                    return "Pemain baru saja menembak senjata";
                }

                if (_npcRegistry != null)
                {
                    int panickedCount = 0;
                    foreach (KeyValuePair<int, NpcTrackedState> entry in _npcRegistry.States)
                    {
                        NpcTrackedState st = entry.Value;
                        if (st == null || st.IsPlayerCompanion)
                        {
                            continue;
                        }

                        if (st.CurrentState == NpcBehaviorState.Fleeing || st.CurrentState == NpcBehaviorState.Combat)
                        {
                            panickedCount++;
                            if (panickedCount >= 2)
                            {
                                return "Orang-orang sekitar sedang panik karena keributan/tembakan";
                            }
                        }
                    }
                }

                if (wantedLevel > 0)
                {
                    return "Sirene polisi terdengar mencari pelaku";
                }
            }
            catch
            {
                // Best-effort incident detection
            }

            return string.Empty;
        }

        private static int ComputeJoaatHash(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return 0;
            }

            uint hash = 0u;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= 'A' && c <= 'Z')
                {
                    c = (char)(c + ('a' - 'A'));
                }
                hash += c;
                hash += hash << 10;
                hash ^= hash >> 6;
            }
            hash += hash << 3;
            hash ^= hash >> 11;
            hash += hash << 15;
            return unchecked((int)hash);
        }

        private static readonly HashSet<int> SecurityModelHashes = new HashSet<int>
        {
            ComputeJoaatHash("s_m_m_security_01"),
            ComputeJoaatHash("s_m_m_highsec_01"),
            ComputeJoaatHash("s_m_m_highsec_02"),
            ComputeJoaatHash("s_m_m_armoured_01"),
            ComputeJoaatHash("s_m_m_armoured_02"),
            ComputeJoaatHash("s_m_y_doorman_01"),
            ComputeJoaatHash("s_m_m_bouncer_01"),
            ComputeJoaatHash("s_m_m_chemsec_01"),
            ComputeJoaatHash("s_m_m_prisguard_01"),
            ComputeJoaatHash("s_m_m_fibsec_01"),
            ComputeJoaatHash("s_m_m_ciasec_01"),
            ComputeJoaatHash("s_m_y_blackops_01"),
            ComputeJoaatHash("s_m_y_blackops_02"),
            ComputeJoaatHash("s_m_y_blackops_03"),
            ComputeJoaatHash("mp_m_securoguard_01")
        };

        private static readonly HashSet<int> SecurityRelGroupHashes = new HashSet<int>
        {
            ComputeJoaatHash("SECURITY_GUARD"),
            ComputeJoaatHash("PRIVATE_SECURITY"),
            ComputeJoaatHash("ARMY")
        };

        private static bool IsSecurityPed(Ped ped)
        {
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            try
            {
                if (SecurityModelHashes.Contains(ped.Model.Hash))
                {
                    return true;
                }

                int relHash = ped.RelationshipGroup.Hash;
                return SecurityRelGroupHashes.Contains(relHash);
            }
            catch
            {
                return false;
            }
        }

        private NpcArchetype ResolveArchetype(Ped ped)
        {
            if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
            {
                if (tracked.IsCop)
                {
                    return NpcArchetype.Police;
                }

                if (tracked.IsGangOrSecurity)
                {
                    int pedType = EvoVNatives.GetPedType(ped.Handle);
                    return (pedType == 6 || pedType == 27 || pedType == 26 || IsSecurityPed(ped))
                        ? NpcArchetype.Security
                        : NpcArchetype.GangMember;
                }
            }

            if (IsSecurityPed(ped))
            {
                return NpcArchetype.Security;
            }

            int rawPedType = EvoVNatives.GetPedType(ped.Handle);
            if (rawPedType == 6 || rawPedType == 27)
            {
                return NpcArchetype.Police;
            }

            if (rawPedType == 20 || rawPedType == 21)
            {
                return NpcArchetype.Worker;
            }

            uint modelHash = unchecked((uint)ped.Model.Hash);
            return NpcPedProfileCatalog.ResolveArchetypeFallback(modelHash, NpcArchetype.Civilian);
        }

        private static Vehicle FindPlayerVehicle(Ped player)
        {
            if (player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.Exists())
            {
                return player.CurrentVehicle;
            }

            Vehicle last = player.LastVehicle;
            if (last != null && last.Exists() && Vector3.Distance(player.Position, last.Position) <= CompanionVehicleSearchRadiusMeters)
            {
                return last;
            }

            return null;
        }

        private static VehicleSeat FindFreePassengerSeat(Vehicle veh)
        {
            VehicleSeat[] seats =
            {
                VehicleSeat.Passenger,
                VehicleSeat.LeftRear,
                VehicleSeat.RightRear
            };

            for (int i = 0; i < seats.Length; i++)
            {
                if (veh.IsSeatFree(seats[i]))
                {
                    return seats[i];
                }
            }

            return VehicleSeat.None;
        }

        private static char MapKeyToAscii(Keys key, bool shift)
        {
            if (key >= Keys.A && key <= Keys.Z)
            {
                char c = (char)('a' + (key - Keys.A));
                return shift ? char.ToUpperInvariant(c) : c;
            }

            if (key >= Keys.D0 && key <= Keys.D9)
            {
                int digit = key - Keys.D0;
                if (!shift)
                {
                    return (char)('0' + digit);
                }

                switch (digit)
                {
                    case 1: return '!';
                    case 4: return '$';
                    case 5: return '%';
                    case 7: return '&';
                    case 9: return '(';
                    case 0: return ')';
                    default: return '\0';
                }
            }

            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return (char)('0' + (key - Keys.NumPad0));
            }

            switch (key)
            {
                case Keys.Space: return ' ';
                case Keys.Oemcomma: return ',';
                case Keys.OemPeriod: return '.';
                case Keys.OemQuestion: return shift ? '?' : '/';
                case Keys.OemMinus: return shift ? '_' : '-';
                case Keys.Oemplus: return shift ? '+' : '=';
                case Keys.OemQuotes: return shift ? '"' : '\'';
                case Keys.OemSemicolon: return shift ? ':' : ';';
                default: return '\0';
            }
        }
    }
}
