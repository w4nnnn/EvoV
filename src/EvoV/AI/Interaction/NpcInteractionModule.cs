using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Phone;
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
    public sealed class NpcInteractionModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "NpcInteraction";
        private const float InteractRangeMeters = 3.2f;
        private const float MenuAutoCloseRangeMeters = 5.0f;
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
        private long _lastNowMs;
        private long _combatSuppressUntilMs;

        private Ped _candidatePed;
        private NpcArchetype _candidateArchetype;
        private string _candidateDisplayName = string.Empty;

        private Ped _activePed;
        private NpcContextSnapshot _activeSnapshot;
        private IReadOnlyList<NpcCommandOption> _activeCommands = Array.Empty<NpcCommandOption>();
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
        private readonly Dictionary<string, List<NpcChatTurn>> _phoneChatHistoryByContactId = new Dictionary<string, List<NpcChatTurn>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _meetupPedHandles = new HashSet<int>();
        private long _lastApproachTickMs;
        private long _nextAmbientSmsMs;
        private string _lastAmbientSmsContactId = string.Empty;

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
            PhoneService phoneService = null)
        {
            _config = config;
            _npcRegistry = npcRegistry;
            _inventoryService = inventoryService;
            _phoneService = phoneService;
            _isBlocked = isBlocked ?? (() => false);
            _hasHigherPriorityPrompt = hasHigherPriorityPrompt ?? (() => false);
            _logger = logger;
            _aiClient = new NpcAiChatClient(logger);
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public bool IsTypingChat => _isTypingChat && _activePed != null && _activeSnapshot != null;

        public bool IsPickingGive => _isPickingGive && _activePed != null && _activeSnapshot != null && _giveChoices.Count > 0;

        public bool IsOpen => (_activePed != null && _activeSnapshot != null && _activeCommands.Count > 0) || IsTypingChat || IsPickingGive;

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
            _phoneChatHistoryByContactId.Clear();
            _meetupPedHandles.Clear();
            _nextAmbientSmsMs = 0;
            _lastAmbientSmsContactId = string.Empty;
            _trustByPedHandle.Clear();
            _moodByPedHandle.Clear();
            _npcInventoryByPedHandle.Clear();
            _memoryByPedHandle.Clear();
            _contactIdByPedHandle.Clear();
            _customIdentityByPedHandle.Clear();
            _chatHistoryByPed.Clear();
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

            if (!IsOpen)
            {
                return false;
            }

            switch (key)
            {
                case Keys.Up:
                    _selectedIndex = (_selectedIndex - 1 + _activeCommands.Count) % _activeCommands.Count;
                    return true;

                case Keys.Down:
                    _selectedIndex = (_selectedIndex + 1) % _activeCommands.Count;
                    return true;

                case Keys.Enter:
                    ExecuteSelectedCommand(_selectedIndex);
                    return true;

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

                case Keys.Escape:
                case Keys.Back:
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

            UpdateSpontaneousAmbientSms(player, nowMs);

            bool blocked = _isBlocked() || player.IsInVehicle() || player.IsRagdoll || player.IsSwimming;
            if (blocked)
            {
                if (IsOpen)
                {
                    CloseMenu(suppressCombat: false);
                }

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

            if (_pendingAi == null && _candidatePed != null && _candidatePed.Exists() && !_candidatePed.IsDead)
            {
                string label = !string.IsNullOrWhiteSpace(_candidateDisplayName)
                    ? _candidateDisplayName
                    : NpcInteractionLabels.ArchetypeName(_candidateArchetype);
                CurrentContextPrompt = _companions.ContainsKey(_candidatePed.Handle)
                    ? "[E] Perintah Pendamping - " + label
                    : "[E] Bicara - " + label;

                if (!_hasHigherPriorityPrompt() && EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.Context))
                {
                    OpenMenuForPed(_candidatePed, player);
                    CurrentContextPrompt = null;
                }
            }
            else
            {
                if (_pendingAi != null)
                {
                    CurrentContextPrompt = null;
                }
                else
                {
                    _candidatePed = null;
                    CurrentContextPrompt = null;
                }
            }

            DrawOverlay(nowMs);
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

            NpcContextSnapshot displaySnapshot = _activeSnapshot ?? _pendingAi?.Snapshot;
            float questDist = -1f;
            if (_activeQuest != null && _activeQuest.Type == NpcQuestType.EscortToZone)
            {
                Ped p = Game.Player?.Character;
                if (p != null && p.Exists())
                {
                    questDist = Vector3.Distance(p.Position, new Vector3(_activeQuest.DestX, _activeQuest.DestY, _activeQuest.DestZ));
                }
            }

            _ui.Draw(
                nowMs,
                isMenuOpen: IsOpen && !IsTypingChat && !IsPickingGive,
                isTypingChat: IsTypingChat,
                isPickingGive: IsPickingGive,
                isWaitingAi: _pendingAi != null,
                chatBuffer: _chatBuffer,
                providerBadge: badge,
                recentHistory: history,
                snapshot: displaySnapshot,
                commands: _activeCommands,
                selectedIndex: _selectedIndex,
                giveChoices: _giveChoices,
                giveSelectedIndex: _giveSelectedIndex,
                activeQuest: _activeQuest,
                questDistanceMeters: questDist);
        }

        private void UpdateTypingMode(Ped player)
        {
            if (_activePed == null || !_activePed.Exists() || !IsPedInteractable(_activePed, player, MenuAutoCloseRangeMeters + 1.5f))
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
            if (_activePed == null || !_activePed.Exists() || !IsPedInteractable(_activePed, player, MenuAutoCloseRangeMeters))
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

            // Allow closing with E again if the player presses E while open
            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.Context))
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
            _selectedIndex = 0;
            _isTypingChat = false;
            _chatBuffer = string.Empty;
            _isPickingGive = false;
            _giveChoices = Array.Empty<NpcGiveChoice>();
            _giveSelectedIndex = 0;
            ApplyInteractionSlowMo(true);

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

        private void CloseMenu(bool suppressCombat)
        {
            _activePed = null;
            _activeSnapshot = null;
            _activeCommands = Array.Empty<NpcCommandOption>();
            _selectedIndex = 0;
            _isTypingChat = false;
            _chatBuffer = string.Empty;
            _isPickingGive = false;
            _giveChoices = Array.Empty<NpcGiveChoice>();
            _giveSelectedIndex = 0;
            ApplyInteractionSlowMo(false);

            if (suppressCombat)
            {
                _combatSuppressUntilMs = _lastNowMs + 220;
                EvoV.UI.EvoVUiCanvas.SuppressCombatControls();
            }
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
            if (index < 0 || index >= _activeCommands.Count)
            {
                return false;
            }

            ExecuteSelectedCommand(index);
            return true;
        }

        private void ExecuteSelectedCommand(int index)
        {
            if (!IsOpen || index < 0 || index >= _activeCommands.Count)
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

            NpcCommandOption chosen = _activeCommands[index];
            if (chosen.Intent == NpcCommandIntent.FreeChat)
            {
                _isTypingChat = true;
                _chatBuffer = string.Empty;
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
            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(snapshot, chosen.Intent, _rng.Next(0, 100));

            ApplyOutcome(target, player, snapshot, outcome, chosen.IsHostile, usedLiveAi: false);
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
            bool usedLiveAi)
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
            else if (outcome.ResolvedAction == NpcCommandIntent.HandsUp || outcome.ResolvedAction == NpcCommandIntent.Flee)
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
                _inventoryService?.ApplyCashDelta(outcome.CashHandedOver, "npc-intimidate");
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
            else if (outcome.TrustDelta != 0)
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

            ApplyPhysicalAction(target, player, snapshot, outcome.ResolvedAction);
        }

        private void ApplyPhysicalAction(Ped target, Ped player, NpcContextSnapshot snapshot, NpcCommandIntent action)
        {
            try
            {
                switch (action)
                {
                    case NpcCommandIntent.Greet:
                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4000);
                        break;

                    case NpcCommandIntent.Follow:
                        EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Following);
                        IssueFollowOrder(target, player, 0);
                        break;

                    case NpcCommandIntent.WaitHere:
                        EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Waiting);
                        target.Task.ClearAll();
                        EvoVNatives.TaskStandStill(target.Handle, -1);
                        break;

                    case NpcCommandIntent.EnterVehicle:
                        Vehicle veh = FindPlayerVehicle(player);
                        if (veh != null && veh.Exists())
                        {
                            VehicleSeat seat = FindFreePassengerSeat(veh);
                            if (seat != VehicleSeat.None)
                            {
                                target.Task.EnterVehicle(veh, seat, 10000, 2.0f);
                                if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord rec))
                                {
                                    rec.LastAssignedVehicleHandle = veh.Handle;
                                }
                            }
                        }
                        break;

                    case NpcCommandIntent.DriveToWaypoint:
                        Vehicle driveVeh = FindPlayerVehicle(player);
                        if (driveVeh != null && driveVeh.Exists() && World.WaypointBlip != null && World.WaypointBlip.Exists())
                        {
                            EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.DrivingToWaypoint);
                            if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord driveRec))
                            {
                                driveRec.LastAssignedVehicleHandle = driveVeh.Handle;
                            }

                            if (!target.IsInVehicle(driveVeh))
                            {
                                target.Task.EnterVehicle(driveVeh, VehicleSeat.Driver, 12000, 2.0f);
                            }
                            else
                            {
                                target.Task.DriveTo(driveVeh, World.WaypointPosition, 12f, VehicleDrivingFlags.DrivingModeStopForVehicles, 22f);
                            }
                        }
                        break;

                    case NpcCommandIntent.GuardArea:
                        EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Guarding);
                        target.Task.ClearAll();
                        EvoVNatives.TaskStandStill(target.Handle, -1);
                        break;

                    case NpcCommandIntent.CallPolice:
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        int playerId = EvoVNatives.GetPlayerId();
                        int curWanted = EvoVNatives.GetPlayerWantedLevel(playerId);
                        int nextWanted = Math.Min(3, Math.Max(1, curWanted + 1));
                        EvoVNatives.SetPlayerWantedLevel(playerId, nextWanted, false);
                        EvoVNatives.SetPlayerWantedLevelNow(playerId);
                        target.Task.ClearAll();
                        EvoVNatives.TaskSmartFleePed(target.Handle, player.Handle, 150f, -1);
                        break;

                    case NpcCommandIntent.CallBackup:
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        RallyNearbyBackup(target, player);
                        ForcePedAttackTarget(target, player);
                        break;

                    case NpcCommandIntent.GiveItem:
                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4000);
                        break;

                    case NpcCommandIntent.HandsUp:
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        target.Task.ClearAll();
                        EvoVNatives.TaskHandsUp(target.Handle, 9000, player.Handle, 9000);
                        break;

                    case NpcCommandIntent.Flee:
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        target.Task.ClearAll();
                        EvoVNatives.TaskSmartFleePed(target.Handle, player.Handle, 150f, -1);
                        break;

                    case NpcCommandIntent.Attack:
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        ForcePedAttackTarget(target, player);
                        break;

                    case NpcCommandIntent.Dismiss:
                        if (_companions.ContainsKey(target.Handle))
                        {
                            ReleaseCompanion(target.Handle, wanderAfter: true);
                        }
                        else
                        {
                            target.Task.Wander();
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, $"ApplyPhysicalAction({action}) failed for ped {target.Handle}.", ex);
            }
        }

        private IReadOnlyList<NpcChatTurn> GetHistoryCopy(int pedHandle)
        {
            if (!_chatHistoryByPed.TryGetValue(pedHandle, out List<NpcChatTurn> list) || list.Count == 0)
            {
                return Array.Empty<NpcChatTurn>();
            }

            return list.ToArray();
        }

        private void AppendHistory(int pedHandle, string playerText, string npcReply)
        {
            if (!_chatHistoryByPed.TryGetValue(pedHandle, out List<NpcChatTurn> list))
            {
                list = new List<NpcChatTurn>(NpcAiChatEngine.MaxHistoryTurns + 2);
                _chatHistoryByPed[pedHandle] = list;
            }

            if (!string.IsNullOrWhiteSpace(playerText))
            {
                list.Add(new NpcChatTurn(true, playerText.Trim()));
            }

            if (!string.IsNullOrWhiteSpace(npcReply))
            {
                list.Add(new NpcChatTurn(false, npcReply.Trim()));
            }

            while (list.Count > NpcAiChatEngine.MaxHistoryTurns)
            {
                list.RemoveAt(0);
            }

            if (_contactIdByPedHandle.TryGetValue(pedHandle, out string contactId) && !string.IsNullOrWhiteSpace(contactId))
            {
                AppendPhoneChatHistory(contactId, playerText, npcReply);
            }
        }

        private void EnrollOrUpdateCompanion(Ped target, NpcContextSnapshot snapshot, NpcCompanionMode mode)
        {
            if (!_companions.TryGetValue(target.Handle, out NpcCompanionRecord rec))
            {
                rec = new NpcCompanionRecord
                {
                    PedHandle = target.Handle,
                    Archetype = snapshot.Archetype,
                    Personality = snapshot.Personality,
                    TrustScore = snapshot.TrustScore
                };
                _companions[target.Handle] = rec;

                target.IsPersistent = true;
                target.BlockPermanentEvents = true;
                _npcRegistry?.SetPlayerCompanion(target.Handle, true);

                try
                {
                    EvoVNatives.SetPedFleeAttributes(target.Handle, 0, false);
                    EvoVNatives.ClearEntityLastDamageEntity(target.Handle);
                    target.Task.ClearAll();
                }
                catch
                {
                    // Best-effort fear cleanup
                }

                int blip = EvoVNatives.AddBlipForEntity(target.Handle);
                if (blip != 0)
                {
                    EvoVNatives.SetBlipSprite(blip, 1);
                    EvoVNatives.SetBlipColour(blip, 2); // Mint/Green companion dot
                    _companionBlips[target.Handle] = blip;
                }
            }

            rec.Mode = mode;
            rec.LastTaskRefreshMs = _lastNowMs;
        }

        private void ReleaseCompanion(int pedHandle, bool wanderAfter)
        {
            _companions.Remove(pedHandle);
            _npcRegistry?.SetPlayerCompanion(pedHandle, false);

            if (_companionBlips.TryGetValue(pedHandle, out int blip))
            {
                _companionBlips.Remove(pedHandle);
                try
                {
                    EvoVNatives.RemoveBlip(blip);
                }
                catch
                {
                    // Non-fatal
                }
            }

            try
            {
                Ped ped = Entity.FromHandle(pedHandle) as Ped;
                if (ped != null && ped.Exists())
                {
                    // Wipe GTA V native fear/flee state before re-enabling permanent events so
                    // the dismissed companion calmly walks away instead of bolting in panic.
                    EvoVNatives.SetPedFleeAttributes(ped.Handle, 0, false);
                    EvoVNatives.ClearEntityLastDamageEntity(ped.Handle);
                    ped.Task.ClearAll();
                    ped.Task.ClearSecondary();

                    ped.BlockPermanentEvents = false;
                    ped.IsPersistent = false;
                    if (wanderAfter && ped.IsAlive)
                    {
                        ped.Task.Wander();
                    }

                    EvoVNatives.SetPedAsNoLongerNeeded(ped.Handle);
                }
            }
            catch
            {
                // Non-fatal cleanup
            }
        }

        private void ReleaseAllCompanions()
        {
            if (_companions.Count == 0 && _companionBlips.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            foreach (int handle in _companions.Keys)
            {
                _pruneBuffer.Add(handle);
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                ReleaseCompanion(_pruneBuffer[i], wanderAfter: false);
            }

            _pruneBuffer.Clear();
            foreach (int handle in _companionBlips.Keys)
            {
                _pruneBuffer.Add(handle);
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                if (_companionBlips.TryGetValue(_pruneBuffer[i], out int blip))
                {
                    try { EvoVNatives.RemoveBlip(blip); } catch { }
                }
            }

            _companionBlips.Clear();
            _companions.Clear();
        }

        private void UpdateCompanions(long nowMs, Ped player)
        {
            if (_companions.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            int slotIndex = 0;
            bool playerInVehicle = player.IsInVehicle();
            Vehicle playerVeh = playerInVehicle ? player.CurrentVehicle : null;

            foreach (KeyValuePair<int, NpcCompanionRecord> entry in _companions)
            {
                int handle = entry.Key;
                NpcCompanionRecord rec = entry.Value;
                Ped ped = Entity.FromHandle(handle) as Ped;

                if (ped == null || !ped.Exists() || ped.IsDead ||
                    Vector3.Distance(player.Position, ped.Position) > CompanionMaxDistanceMeters)
                {
                    _pruneBuffer.Add(handle);
                    continue;
                }

                if (_npcRegistry != null && _npcRegistry.States.TryGetValue(handle, out NpcTrackedState tracked) &&
                    (tracked.IsBeingCarried || tracked.CurrentState == NpcBehaviorState.Restrained))
                {
                    _pruneBuffer.Add(handle);
                    continue;
                }

                if (rec.Mode == NpcCompanionMode.Waiting)
                {
                    slotIndex++;
                    continue;
                }

                if (rec.Mode == NpcCompanionMode.Guarding)
                {
                    TryDefendPlayerWhileGuarding(ped, player, rec, nowMs);
                    slotIndex++;
                    continue;
                }

                if (rec.Mode == NpcCompanionMode.DrivingToWaypoint)
                {
                    TickCompanionDriveToWaypoint(ped, player, rec, nowMs);
                    slotIndex++;
                    continue;
                }

                try
                {
                    if (playerInVehicle && playerVeh != null && playerVeh.Exists())
                    {
                        if (!ped.IsInVehicle(playerVeh))
                        {
                            float distToCar = Vector3.Distance(ped.Position, playerVeh.Position);
                            if (distToCar < 35f && nowMs - rec.LastTaskRefreshMs >= 2500)
                            {
                                VehicleSeat seat = FindFreePassengerSeat(playerVeh);
                                if (seat != VehicleSeat.None)
                                {
                                    ped.Task.EnterVehicle(playerVeh, seat, 10000, 2.2f);
                                    rec.LastTaskRefreshMs = nowMs;
                                }
                            }
                        }
                    }
                    else
                    {
                        if (ped.IsInVehicle())
                        {
                            ped.Task.LeaveVehicle();
                            rec.LastTaskRefreshMs = nowMs;
                        }
                        else
                        {
                            float dist = Vector3.Distance(player.Position, ped.Position);
                            if (dist > 3.6f && nowMs - rec.LastTaskRefreshMs >= 1500)
                            {
                                IssueFollowOrder(ped, player, slotIndex);
                                rec.LastTaskRefreshMs = nowMs;
                            }
                        }
                    }
                }
                catch
                {
                    // Non-fatal companion tick error
                }

                slotIndex++;
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                ReleaseCompanion(_pruneBuffer[i], wanderAfter: false);
            }
        }

        private static void IssueFollowOrder(Ped ped, Ped player, int slotIndex)
        {
            Vector3 right = player.RightVector;
            Vector3 forward = player.ForwardVector;
            float sideSign = (slotIndex % 2 == 0) ? 1.25f : -1.25f;
            Vector3 targetPos = player.Position - forward * 1.9f + right * sideSign;
            float dist = Vector3.Distance(ped.Position, targetPos);
            float speed = dist > 9f ? 2.4f : (dist > 5f ? 1.85f : 1.35f);
            EvoVNatives.TaskFollowNavMeshToCoord(ped.Handle, targetPos.X, targetPos.Y, targetPos.Z, speed, -1);
        }

        private void RallyNearbyBackup(Ped caller, Ped player)
        {
            try
            {
                Ped[] nearby = World.GetNearbyPeds(caller, 35f);
                if (nearby == null || nearby.Length == 0)
                {
                    return;
                }

                int rallied = 0;
                for (int i = 0; i < nearby.Length && rallied < 3; i++)
                {
                    Ped ally = nearby[i];
                    if (ally == null || !ally.Exists() || ally.IsDead || !ally.IsHuman ||
                        ally.Handle == player.Handle || ally.Handle == caller.Handle ||
                        _companions.ContainsKey(ally.Handle))
                    {
                        continue;
                    }

                    if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ally.Handle, out NpcTrackedState st) &&
                        (st.IsBeingCarried || st.CurrentState == NpcBehaviorState.Restrained))
                    {
                        continue;
                    }

                    ForcePedAttackTarget(ally, player);
                    rallied++;
                }
            }
            catch
            {
                // Best-effort backup rally
            }
        }

        private void ForcePedAttackTarget(Ped attacker, Ped victim)
        {
            if (attacker == null || !attacker.Exists() || victim == null || !victim.Exists())
            {
                return;
            }

            try
            {
                // Register Combat state in NpcRegistry so NpcBrainModule crime/fear ticks do not overwrite the fight with TaskSmartFleePed
                if (_npcRegistry != null)
                {
                    _npcRegistry.ClearFearAndThreatState(attacker.Handle);
                    _npcRegistry.RequestStateTransition(attacker.Handle, NpcBehaviorState.Combat, _lastNowMs, 60000L, forceOverride: true);
                    _npcRegistry.MarkTaskDispatched(attacker.Handle, _lastNowMs);
                }

                // Disable civilian flee instinct and force aggressive melee/combat engagement
                EvoVNatives.SetPedFleeAttributes(attacker.Handle, 0, false);
                EvoVNatives.SetPedCombatAttributes(attacker.Handle, 46, true); // BF_AlwaysFight
                EvoVNatives.SetPedCombatAttributes(attacker.Handle, 5, true);  // BF_CanFightArmedPedsWhenNotArmed
                EvoVNatives.SetPedCombatMovement(attacker.Handle, 2);          // Offensive
                EvoVNatives.SetPedCombatAbility(attacker.Handle, 1);           // Average/competent melee
                EvoVNatives.SetPedAsEnemy(attacker.Handle, true);
                attacker.Task.ClearAll();
                EvoVNatives.TaskCombatPed(attacker.Handle, victim.Handle);
            }
            catch
            {
                // Best-effort
            }
        }

        private void TryDefendPlayerWhileGuarding(Ped guard, Ped player, NpcCompanionRecord rec, long nowMs)
        {
            if (nowMs - rec.LastTaskRefreshMs < 1500)
            {
                return;
            }

            try
            {
                Ped[] nearby = World.GetNearbyPeds(guard, 25f);
                if (nearby == null || nearby.Length == 0)
                {
                    return;
                }

                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped other = nearby[i];
                    if (other == null || !other.Exists() || other.IsDead || !other.IsHuman ||
                        other.Handle == player.Handle || other.Handle == guard.Handle ||
                        _companions.ContainsKey(other.Handle))
                    {
                        continue;
                    }

                    if (other.IsInCombatAgainst(player))
                    {
                        EvoVNatives.SetPedFleeAttributes(guard.Handle, 0, false);
                        EvoVNatives.TaskCombatPed(guard.Handle, other.Handle);
                        rec.LastTaskRefreshMs = nowMs;
                        return;
                    }
                }
            }
            catch
            {
                // Non-fatal guard scan
            }
        }

        private void TickCompanionDriveToWaypoint(Ped driver, Ped player, NpcCompanionRecord rec, long nowMs)
        {
            try
            {
                if (World.WaypointBlip == null || !World.WaypointBlip.Exists())
                {
                    rec.Mode = NpcCompanionMode.Waiting;
                    return;
                }

                Vector3 dest = World.WaypointPosition;
                if (Vector3.Distance(driver.Position, dest) < 20f)
                {
                    rec.Mode = NpcCompanionMode.Waiting;
                    _ui.ShowDialogue("PENDAMPING", "Kita sudah sampai di tujuan waypoint.", nowMs, "SAMPAI", false);
                    return;
                }

                if (nowMs - rec.LastTaskRefreshMs < 2500)
                {
                    return;
                }

                Vehicle veh = rec.LastAssignedVehicleHandle != 0
                    ? Entity.FromHandle(rec.LastAssignedVehicleHandle) as Vehicle
                    : null;
                if (veh == null || !veh.Exists())
                {
                    veh = FindPlayerVehicle(player);
                }

                if (veh == null || !veh.Exists())
                {
                    rec.Mode = NpcCompanionMode.Following;
                    return;
                }

                if (!driver.IsInVehicle(veh))
                {
                    driver.Task.EnterVehicle(veh, VehicleSeat.Driver, 10000, 2.0f);
                    rec.LastTaskRefreshMs = nowMs;
                    return;
                }

                if (player.IsInVehicle(veh))
                {
                    driver.Task.DriveTo(veh, dest, 12f, VehicleDrivingFlags.DrivingModeStopForVehicles, 22f);
                    rec.LastTaskRefreshMs = nowMs;
                }
            }
            catch
            {
                // Non-fatal drive tick
            }
        }

        private void ScanClosestInteractablePed(Ped player)
        {
            Ped bestPed = null;
            float bestScore = float.MaxValue;
            Vector3 playerPos = player.Position;
            Vector3 playerFwd = player.ForwardVector;

            Ped[] nearby = World.GetNearbyPeds(player, InteractRangeMeters + 0.3f);
            if (nearby != null)
            {
                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped ped = nearby[i];
                    if (!IsPedInteractable(ped, player, InteractRangeMeters))
                    {
                        continue;
                    }

                    Vector3 delta = ped.Position - playerPos;
                    float dist = delta.Length();
                    float dot = dist > 0.01f ? Vector3.Dot(delta / dist, playerFwd) : 1f;
                    float score = dist - Math.Max(0f, dot) * 0.6f;

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPed = ped;
                    }
                }
            }

            _candidatePed = bestPed;
            _candidateArchetype = bestPed != null ? ResolveArchetype(bestPed) : NpcArchetype.Civilian;
            if (bestPed != null && bestPed.Exists())
            {
                if (_customIdentityByPedHandle.TryGetValue(bestPed.Handle, out NpcIdentityProfile customId))
                {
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
                    _candidateDisplayName = id.Name + " (" + id.Occupation + ")";
                }
            }
            else
            {
                _candidateDisplayName = string.Empty;
            }
        }

        private bool IsPedInteractable(Ped ped, Ped player, float maxRange)
        {
            if (ped == null || !ped.Exists() || ped.Handle == player.Handle)
            {
                return false;
            }

            if (!ped.IsHuman || ped.IsDead || ped.IsInVehicle() || ped.IsRagdoll)
            {
                return false;
            }

            if (Vector3.Distance(player.Position, ped.Position) > maxRange)
            {
                return false;
            }

            if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
            {
                if (tracked.IsBeingCarried ||
                    tracked.IsDeadOrInjured ||
                    tracked.CurrentState == NpcBehaviorState.Restrained ||
                    tracked.CurrentState == NpcBehaviorState.Combat ||
                    tracked.CurrentState == NpcBehaviorState.Fleeing)
                {
                    return false;
                }
            }

            return true;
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
            bool isRestrained = false;
            bool isBeingCarried = false;
            if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
            {
                isRestrained = tracked.CurrentState == NpcBehaviorState.Restrained;
                isBeingCarried = tracked.IsBeingCarried;
            }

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
                PlayerWeaponName = weaponName,
                PlayerHasNearbyVehicle = hasVehicle,
                PlayerVehicleName = vehicleName ?? string.Empty,
                PlayerVehicleDamaged = vehicleDamaged,
                PlayerHasWaypoint = World.WaypointBlip != null && World.WaypointBlip.Exists(),
                NpcPocketCash = npcPocketCash,
                NpcInventorySummary = npcInventorySummary,
                NpcMemorySummary = memorySummary,
                IsSavedContact = isSavedContact,
                ArrivedByPhoneMeetup = _meetupPedHandles.Contains(ped.Handle),
                HasActiveQuestWithThisNpc = _activeQuest != null && _activeQuest.GiverPedHandle == ped.Handle,
                HasAnyActiveQuest = _activeQuest != null,
                ActiveQuestSummary = _activeQuest != null && _activeQuest.GiverPedHandle == ped.Handle
                    ? _activeQuest.Description
                    : string.Empty,
                IsCompanion = isCompanion,
                IsWaiting = isCompanion && compRec.Mode == NpcCompanionMode.Waiting,
                IsGuarding = isCompanion && compRec.Mode == NpcCompanionMode.Guarding,
                IsDrivingToWaypoint = isCompanion && compRec.Mode == NpcCompanionMode.DrivingToWaypoint,
                IsRestrained = isRestrained,
                IsBeingCarried = isBeingCarried,
                IsDead = ped.IsDead,
                ActiveCompanionCount = _companions.Count,
                TrustScore = trust,
                AllowFreeChat = true
            };
        }

        private void StartNpcQuest(Ped target, Ped player, NpcContextSnapshot snapshot, NpcQuestOffer offer)
        {
            string giverName = !string.IsNullOrWhiteSpace(snapshot?.NpcName) ? snapshot.NpcName : "Warga";
            _activeQuest = new ActiveNpcQuest
            {
                GiverPedHandle = target.Handle,
                GiverName = giverName,
                Type = offer.Type,
                TargetId = offer.TargetId,
                TargetLabel = offer.TargetLabel,
                TargetAmount = offer.TargetAmount,
                CurrentProgress = 0,
                RewardCash = offer.RewardCash,
                Description = offer.Description,
                DestX = offer.DestX,
                DestY = offer.DestY,
                DestZ = offer.DestZ,
                AcceptedAtMs = _lastNowMs
            };

            if (offer.Type == NpcQuestType.EscortToZone)
            {
                EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Following);
                IssueFollowOrder(target, player, 0);
                try
                {
                    EvoVNatives.SetNewWaypoint(offer.DestX, offer.DestY);
                }
                catch
                {
                    // Non-fatal
                }

                _phoneService?.PushMessage(
                    giverName,
                    $"Misi aktif: {offer.Description}. Reward: ${offer.RewardCash}. GPS tujuan sudah dipasang.",
                    hasWaypoint: true,
                    waypointX: offer.DestX,
                    waypointY: offer.DestY,
                    waypointLabel: offer.TargetLabel);
            }
            else
            {
                string rewardText = offer.RewardCash > 0
                    ? $"Reward: ${offer.RewardCash}."
                    : "Imbalan: Trust +30 & kontak HP.";
                _phoneService?.PushMessage(
                    giverName,
                    $"Misi aktif: {offer.Description}. {rewardText}");
            }
        }

        private void TickActiveQuest(Ped player)
        {
            if (_activeQuest == null || player == null || !player.Exists())
            {
                return;
            }

            Ped giver = Entity.FromHandle(_activeQuest.GiverPedHandle) as Ped;
            if (giver == null || !giver.Exists() || giver.IsDead)
            {
                if (_activeQuest.Type == NpcQuestType.EscortToZone)
                {
                    string giverName = _activeQuest.GiverName;
                    _activeQuest = null;
                    _ui.ShowDialogue(giverName, "Misi pengawalan gagal karena NPC hilang atau pingsan.", _lastNowMs, "MISI GAGAL", true);
                }

                return;
            }

            if (_activeQuest.Type == NpcQuestType.EscortToZone)
            {
                var dest = new Vector3(_activeQuest.DestX, _activeQuest.DestY, _activeQuest.DestZ);
                float playerDist = Vector3.Distance(player.Position, dest);
                float giverDist = Vector3.Distance(giver.Position, dest);
                bool sameVehicle = player.IsInVehicle() && giver.IsInVehicle() && player.CurrentVehicle == giver.CurrentVehicle;

                if (playerDist <= 35f && (giverDist <= 45f || sameVehicle))
                {
                    CompleteActiveQuest(player, giver);
                }
            }
        }

        private bool TryAdvanceQuestFromGift(Ped target, Ped player, NpcGiveChoice choice)
        {
            if (_activeQuest == null || target == null || _activeQuest.GiverPedHandle != target.Handle)
            {
                return false;
            }

            if (_activeQuest.Type == NpcQuestType.DeliverItem &&
                !choice.IsCash &&
                string.Equals(_activeQuest.TargetId, choice.DefName, StringComparison.OrdinalIgnoreCase))
            {
                _activeQuest.CurrentProgress += choice.Amount;
                if (_activeQuest.CurrentProgress >= _activeQuest.TargetAmount)
                {
                    CompleteActiveQuest(player, target);
                    return true;
                }
            }
            else if (_activeQuest.Type == NpcQuestType.DonateCash && choice.IsCash)
            {
                _activeQuest.CurrentProgress += choice.Amount;
                if (_activeQuest.CurrentProgress >= _activeQuest.TargetAmount)
                {
                    CompleteActiveQuest(player, target);
                    return true;
                }

                int remaining = Math.Max(0, _activeQuest.TargetAmount - _activeQuest.CurrentProgress);
                _ui.ShowDialogue(
                    _activeQuest.GiverName,
                    $"Makasih! Masih kurang ${remaining} lagi untuk menyelesaikan bantuan ini.",
                    _lastNowMs,
                    $"MISI ${_activeQuest.CurrentProgress}/${_activeQuest.TargetAmount}",
                    false);
                return true;
            }

            return false;
        }

        private void CompleteActiveQuest(Ped player, Ped giver)
        {
            ActiveNpcQuest completed = _activeQuest;
            _activeQuest = null;
            if (completed == null)
            {
                return;
            }

            bool isCashReward = completed.RewardCash > 0;
            if (isCashReward)
            {
                _inventoryService?.ApplyCashDelta(completed.RewardCash, "npc-quest-reward");
            }

            string bonusGiftLabel = string.Empty;
            int trustBonus = completed.Type == NpcQuestType.DonateCash ? 30 : 18;
            if (giver != null && giver.Exists())
            {
                int curTrust = _trustByPedHandle.TryGetValue(giver.Handle, out int et) ? et : 0;
                int nextTrust = NpcInteractionEngine.ClampTrust(curTrust + trustBonus);
                _trustByPedHandle[giver.Handle] = nextTrust;
                _moodByPedHandle[giver.Handle] = NpcMood.Happy;

                string existingMem = _memoryByPedHandle.TryGetValue(giver.Handle, out string m) ? m : string.Empty;
                _memoryByPedHandle[giver.Handle] = NpcAiChatEngine.MergeMemorySummary(
                    existingMem,
                    "Pemain membantu misi: " + completed.Description);

                if (_companions.TryGetValue(giver.Handle, out NpcCompanionRecord rec))
                {
                    rec.TrustScore = nextTrust;
                }

                try
                {
                    EvoVNatives.PlayPedAmbientSpeechNative(giver.Handle, "GENERIC_THANKS", "SPEECH_PARAMS_FORCE_NORMAL");
                }
                catch
                {
                    // Best-effort
                }

                // For DonateCash (no cash payout), NPC shares their phone contact and hands over 1 spare pocket item if available
                if (completed.Type == NpcQuestType.DonateCash && player != null && player.Exists())
                {
                    NpcContextSnapshot updatedSnap = BuildContextSnapshot(giver, player);
                    SavePedAsPhoneContact(giver, updatedSnap, pushWelcomeSms: false);

                    if (_inventoryService != null)
                    {
                        string spareItem = TakeItemFromNpcPocket(giver.Handle, updatedSnap.ModelHash, updatedSnap.Archetype, string.Empty);
                        if (!string.IsNullOrEmpty(spareItem) && _inventoryService.AddItem(spareItem, 1))
                        {
                            _inventoryService.SaveNow("npc-quest-thank-gift");
                            bonusGiftLabel = NpcInteractionEngine.FormatQuestItemLabel(spareItem);
                            if (_inventoryService.Catalog != null &&
                                _inventoryService.Catalog.TryGet(spareItem, out ItemDef giftDef) &&
                                giftDef != null)
                            {
                                _inventoryService.NotifyItemToast(giftDef, ItemToastKind.Received, "TANDA TERIMA KASIH", "x1");
                            }
                        }
                    }
                }
                else if (_contactIdByPedHandle.ContainsKey(giver.Handle) && player != null && player.Exists())
                {
                    NpcContextSnapshot updatedSnap = BuildContextSnapshot(giver, player);
                    SavePedAsPhoneContact(giver, updatedSnap, pushWelcomeSms: false);
                }
            }

            if (isCashReward)
            {
                string rewardTag = "MISI SELESAI | +$" + completed.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                _ui.ShowDialogue(
                    completed.GiverName,
                    $"Terima kasih banyak! Ini imbalan ${completed.RewardCash} buat kamu.",
                    _lastNowMs,
                    rewardTag,
                    false,
                    6000);

                _phoneService?.PushMessage(
                    completed.GiverName,
                    $"Misi selesai ({completed.Description}). Terima kasih sudah membantu! Reward +${completed.RewardCash} sudah diterima.");
            }
            else
            {
                string giftNote = !string.IsNullOrEmpty(bonusGiftLabel)
                    ? $" Ambil {bonusGiftLabel} di kantong saya ini dan simpan nomor HP saya ya!"
                    : " Simpan nomor HP saya ya, hubungi kapan saja kalau butuh teman!";
                string tag = !string.IsNullOrEmpty(bonusGiftLabel)
                    ? $"MISI SELESAI | TRUST +{trustBonus} & +1 {bonusGiftLabel.ToUpperInvariant()}"
                    : $"MISI SELESAI | TRUST +{trustBonus} & KONTAK";
                _ui.ShowDialogue(
                    completed.GiverName,
                    "Makasih banyak, kamu benar-benar nyelametin saya!" + giftNote,
                    _lastNowMs,
                    tag,
                    false,
                    6000);

                _phoneService?.PushMessage(
                    completed.GiverName,
                    $"Terima kasih sudah membantu ({completed.Description}). Nomor saya sudah tersimpan di Kontak HP kamu!",
                    contactId: _contactIdByPedHandle.TryGetValue(completed.GiverPedHandle, out string cid) ? cid : null);
            }
        }

        public bool TrySummonContact(PhoneNpcContact contact)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return false;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return false;
            }

            // 1. Check if this saved contact is already active in the world
            foreach (KeyValuePair<int, string> entry in _contactIdByPedHandle)
            {
                if (!string.Equals(entry.Value, contact.Id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Ped existing = Entity.FromHandle(entry.Key) as Ped;
                if (existing != null && existing.Exists() && !existing.IsDead)
                {
                    float dist = Vector3.Distance(existing.Position, player.Position);
                    if (dist > 120f)
                    {
                        Vector3 approachPos = FindNaturalApproachSpawnPos(player);
                        existing.Position = approachPos;
                    }

                    _meetupPedHandles.Add(existing.Handle);
                    SyncPhoneHistoryToWorldPed(contact.Id, existing.Handle);
                    RegisterApproachingContact(contact, existing);
                    EvoVNatives.TaskFollowNavMeshToCoord(existing.Handle, player.Position.X, player.Position.Y, player.Position.Z, 2.2f, -1);
                    return true;
                }
            }

            // 2. Spawn the contact ped naturally out of immediate sight (65-90m away) and walk/jog toward player
            try
            {
                Vector3 spawnPos = FindNaturalApproachSpawnPos(player);

                Model model = contact.ModelHash != 0
                    ? new Model((int)contact.ModelHash)
                    : new Model(contact.IsFemale ? PedHash.Business01AFY : PedHash.Business01AMY);
                if (!model.IsValid)
                {
                    model = new Model(contact.IsFemale ? PedHash.Business01AFY : PedHash.Business01AMY);
                }

                if (!model.IsLoaded)
                {
                    model.Request(1000);
                }

                if (!model.IsLoaded)
                {
                    return false;
                }

                int pedType = contact.IsFemale ? 5 : 4;
                int pedHandle = EvoVNatives.CreatePed(pedType, unchecked((uint)model.Hash), spawnPos.X, spawnPos.Y, spawnPos.Z, player.Heading + 180f);
                model.MarkAsNoLongerNeeded();
                Ped spawned = pedHandle != 0 ? Entity.FromHandle(pedHandle) as Ped : null;
                if (spawned == null || !spawned.Exists())
                {
                    return false;
                }

                NpcArchetype arch = (NpcArchetype)Math.Max(0, Math.Min(4, contact.Archetype));
                NpcPersonalityTrait trait = (NpcPersonalityTrait)Math.Max(0, Math.Min(3, contact.Personality));
                NpcIdentityProfile baseId = NpcInteractionEngine.ResolveIdentity(
                    spawned.Handle,
                    unchecked((uint)spawned.Model.Hash),
                    arch,
                    trait,
                    contact.IsFemale,
                    contact.ZoneCode);

                _customIdentityByPedHandle[spawned.Handle] = new NpcIdentityProfile(
                    string.IsNullOrWhiteSpace(contact.Name) ? baseId.Name : contact.Name,
                    string.IsNullOrWhiteSpace(contact.Occupation) ? baseId.Occupation : contact.Occupation,
                    baseId.SpeakingStyle,
                    baseId.Quirk);
                _trustByPedHandle[spawned.Handle] = contact.TrustScore;
                _moodByPedHandle[spawned.Handle] = (NpcMood)Math.Max(0, Math.Min(5, contact.Mood));
                _memoryByPedHandle[spawned.Handle] = contact.MemorySummary ?? string.Empty;
                _contactIdByPedHandle[spawned.Handle] = contact.Id;

                Dictionary<string, int> restoredPocket = NpcInteractionEngine.DeserializePocketInventory(contact.InventorySnapshot);
                if (restoredPocket.Count == 0)
                {
                    restoredPocket = NpcInteractionEngine.GenerateInitialNpcInventory(spawned.Handle, unchecked((uint)spawned.Model.Hash), arch);
                }
                _npcInventoryByPedHandle[spawned.Handle] = restoredPocket;

                _meetupPedHandles.Add(spawned.Handle);
                SyncPhoneHistoryToWorldPed(contact.Id, spawned.Handle);
                RegisterApproachingContact(contact, spawned);
                EvoVNatives.TaskFollowNavMeshToCoord(spawned.Handle, player.Position.X, player.Position.Y, player.Position.Z, 2.2f, -1);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, $"TrySummonContact({contact.Id}) failed.", ex);
                return false;
            }
        }

        public Task<PhoneNpcReply> HandlePhoneCallChatAsync(PhoneNpcContact contact, string playerMessage)
        {
            return SendRemoteContactChatAsync(contact, playerMessage, isSms: false);
        }

        public Task<PhoneNpcReply> HandlePhoneSmsAsync(PhoneNpcContact contact, string playerMessage)
        {
            return SendRemoteContactChatAsync(contact, playerMessage, isSms: true);
        }

        private async Task<PhoneNpcReply> SendRemoteContactChatAsync(PhoneNpcContact contact, string playerMessage, bool isSms)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return new PhoneNpcReply("Maaf, sinyalnya kurang bagus.");
            }

            Ped player = Game.Player?.Character;
            NpcContextSnapshot snapshot = BuildContactSnapshot(contact, player);
            IReadOnlyList<NpcChatTurn> history = GetPhoneChatHistoryCopy(contact.Id);
            string channelPrefix = isSms ? "[Lewat SMS] " : "[Lewat Telepon] ";
            int roll = _rng.Next(0, 100);

            NpcAiChatResult result = await _aiClient.SendChatAsync(
                _config,
                snapshot,
                history,
                channelPrefix + (playerMessage ?? string.Empty).Trim(),
                roll).ConfigureAwait(false);

            NpcInteractionOutcome outcome = result.Outcome;
            string replyText = !string.IsNullOrWhiteSpace(outcome.ReplyText)
                ? outcome.ReplyText.Trim()
                : (isSms ? "Oke, sip! Kabarin lagi kalau ada apa-apa." : "Iya, dengar kok. Ada lagi yang mau dibahas?");

            AppendPhoneChatHistory(contact.Id, playerMessage, replyText);

            int newTrust = EvoVMath.ClampInt(contact.TrustScore + outcome.TrustDelta, -100, 100);
            contact.TrustScore = newTrust;
            if (outcome.UpdatedMood.HasValue)
            {
                contact.Mood = (int)outcome.UpdatedMood.Value;
            }

            if (!string.IsNullOrWhiteSpace(outcome.MemoryNote))
            {
                contact.MemorySummary = outcome.MemoryNote.Trim();
            }

            _phoneService?.UpsertNpcContact(contact);
            SyncContactStateToActiveWorldPed(contact);

            bool wantsToMeet = outcome.ResolvedAction == NpcCommandIntent.Follow;
            return new PhoneNpcReply(replyText, wantsToMeet);
        }

        private NpcContextSnapshot BuildContactSnapshot(PhoneNpcContact contact, Ped player)
        {
            NpcArchetype arch = (NpcArchetype)Math.Max(0, Math.Min(4, contact.Archetype));
            NpcPersonalityTrait trait = (NpcPersonalityTrait)Math.Max(0, Math.Min(3, contact.Personality));
            NpcMood mood = (NpcMood)Math.Max(0, Math.Min(5, contact.Mood));

            string zoneCode = contact.ZoneCode ?? string.Empty;
            string streetName = string.Empty;
            if (player != null && player.Exists())
            {
                Vector3 pos = player.Position;
                if (string.IsNullOrWhiteSpace(zoneCode))
                {
                    zoneCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);
                }

                try
                {
                    streetName = World.GetStreetName(pos) ?? string.Empty;
                }
                catch
                {
                    streetName = string.Empty;
                }
            }

            string zoneName = NpcInteractionLabels.FormatZoneName(zoneCode);
            NpcIdentityProfile baseId = NpcInteractionEngine.ResolveIdentity(
                Math.Abs(contact.Id.GetHashCode()),
                contact.ModelHash,
                arch,
                trait,
                contact.IsFemale,
                zoneCode);

            string weatherName = "CLEAR";
            try
            {
                weatherName = World.Weather.ToString();
            }
            catch
            {
                weatherName = "CLEAR";
            }

            int hour = 12;
            try
            {
                hour = EvoVNatives.GetClockHours();
            }
            catch
            {
                hour = 12;
            }

            return new NpcContextSnapshot
            {
                PedHandle = 0,
                ModelHash = contact.ModelHash,
                Archetype = arch,
                Personality = trait,
                IsFemale = contact.IsFemale,
                ZoneCode = zoneCode,
                ZoneDisplayName = zoneName,
                StreetName = streetName,
                WeatherName = weatherName,
                HourOfDay = hour,
                TrustScore = contact.TrustScore,
                Mood = mood,
                NpcName = string.IsNullOrWhiteSpace(contact.Name) ? baseId.Name : contact.Name,
                NpcOccupation = string.IsNullOrWhiteSpace(contact.Occupation) ? baseId.Occupation : contact.Occupation,
                NpcSpeakingStyle = baseId.SpeakingStyle,
                NpcQuirk = baseId.Quirk,
                NpcMemorySummary = contact.MemorySummary ?? string.Empty,
                IsSavedContact = true
            };
        }

        private IReadOnlyList<NpcChatTurn> GetPhoneChatHistoryCopy(string contactId)
        {
            if (string.IsNullOrWhiteSpace(contactId))
            {
                return Array.Empty<NpcChatTurn>();
            }

            lock (_phoneChatHistoryByContactId)
            {
                if (_phoneChatHistoryByContactId.TryGetValue(contactId, out List<NpcChatTurn> list) && list.Count > 0)
                {
                    return new List<NpcChatTurn>(list);
                }
            }

            return Array.Empty<NpcChatTurn>();
        }

        private void AppendPhoneChatHistory(string contactId, string playerText, string npcText)
        {
            if (string.IsNullOrWhiteSpace(contactId))
            {
                return;
            }

            lock (_phoneChatHistoryByContactId)
            {
                if (!_phoneChatHistoryByContactId.TryGetValue(contactId, out List<NpcChatTurn> list))
                {
                    list = new List<NpcChatTurn>(8);
                    _phoneChatHistoryByContactId[contactId] = list;
                }

                if (!string.IsNullOrWhiteSpace(playerText))
                {
                    list.Add(new NpcChatTurn(true, playerText.Trim()));
                }

                if (!string.IsNullOrWhiteSpace(npcText))
                {
                    list.Add(new NpcChatTurn(false, npcText.Trim()));
                }

                while (list.Count > 8)
                {
                    list.RemoveAt(0);
                }
            }
        }

        private void SyncContactStateToActiveWorldPed(PhoneNpcContact contact)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return;
            }

            foreach (KeyValuePair<int, string> entry in _contactIdByPedHandle)
            {
                if (string.Equals(entry.Value, contact.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _trustByPedHandle[entry.Key] = contact.TrustScore;
                    _moodByPedHandle[entry.Key] = (NpcMood)Math.Max(0, Math.Min(5, contact.Mood));
                    _memoryByPedHandle[entry.Key] = contact.MemorySummary ?? string.Empty;
                    SyncPhoneHistoryToWorldPed(contact.Id, entry.Key);
                    break;
                }
            }
        }

        private void SyncPhoneHistoryToWorldPed(string contactId, int pedHandle)
        {
            if (string.IsNullOrWhiteSpace(contactId) || pedHandle == 0)
            {
                return;
            }

            IReadOnlyList<NpcChatTurn> phoneHistory = GetPhoneChatHistoryCopy(contactId);
            var pedList = new List<NpcChatTurn>(NpcAiChatEngine.MaxHistoryTurns + 2);
            if (phoneHistory.Count > 0)
            {
                int start = Math.Max(0, phoneHistory.Count - NpcAiChatEngine.MaxHistoryTurns);
                for (int i = start; i < phoneHistory.Count; i++)
                {
                    pedList.Add(phoneHistory[i]);
                }
            }
            else
            {
                pedList.Add(new NpcChatTurn(true, "Bisa ketemu di lokasiku sekarang?"));
                pedList.Add(new NpcChatTurn(false, "Siap, saya langsung jalan ke tempatmu sekarang."));
            }

            _chatHistoryByPed[pedHandle] = pedList;
        }

        private Vector3 FindNaturalApproachSpawnPos(Ped player)
        {
            Vector3 playerPos = player.Position;
            Vector3 forward = player.ForwardVector;
            if (forward.LengthSquared() < 0.01f)
            {
                forward = new Vector3(0f, 1f, 0f);
            }

            double baseHeadingRad = Math.Atan2(forward.Y, forward.X);

            // Prefer behind or to the side of player's view (100..260 degrees offset) at 65-90m
            for (int attempt = 0; attempt < 10; attempt++)
            {
                double offsetDeg = attempt < 7
                    ? 100.0 + _rng.NextDouble() * 160.0
                    : _rng.NextDouble() * 360.0;
                double angle = baseHeadingRad + offsetDeg * (Math.PI / 180.0);
                float dist = attempt < 7
                    ? 65f + (float)_rng.NextDouble() * 25f
                    : 50f + (float)_rng.NextDouble() * 25f;

                Vector3 candidate = new Vector3(
                    playerPos.X + (float)Math.Cos(angle) * dist,
                    playerPos.Y + (float)Math.Sin(angle) * dist,
                    playerPos.Z);

                if (EvoVNatives.TryGetSafeCoordForPed(candidate.X, candidate.Y, candidate.Z, out Vector3 safePos))
                {
                    float actualDist = Vector3.Distance(safePos, playerPos);
                    if (actualDist >= 40f && actualDist <= 125f)
                    {
                        return safePos;
                    }
                }
            }

            Vector3 fallback = playerPos - forward * 70f;
            return EvoVNatives.TryGetSafeCoordForPed(fallback.X, fallback.Y, fallback.Z, out Vector3 safeFallback)
                ? safeFallback
                : fallback;
        }

        private void RegisterApproachingContact(PhoneNpcContact contact, Ped ped)
        {
            for (int i = _approachingContacts.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_approachingContacts[i].ContactId, contact.Id, StringComparison.OrdinalIgnoreCase))
                {
                    CleanupApproachBlip(_approachingContacts[i]);
                    _approachingContacts.RemoveAt(i);
                }
            }

            Blip blip = null;
            try
            {
                blip = ped.AddBlip();
                if (blip != null && blip.Exists())
                {
                    blip.Color = BlipColor.Green;
                    blip.Scale = 0.78f;
                    blip.Name = string.IsNullOrWhiteSpace(contact.Name) ? "Kontak OTW" : contact.Name + " (OTW)";
                }
            }
            catch
            {
                blip = null;
            }

            _approachingContacts.Add(new ApproachingContactRecord
            {
                ContactId = contact.Id,
                ContactName = string.IsNullOrWhiteSpace(contact.Name) ? "Kontak" : contact.Name,
                Ped = ped,
                Blip = blip,
                StartedMs = _lastNowMs,
                LastOrderRefreshMs = _lastNowMs
            });
        }

        private void UpdateApproachingContacts(Ped player, long nowMs)
        {
            for (int i = _approachingContacts.Count - 1; i >= 0; i--)
            {
                ApproachingContactRecord rec = _approachingContacts[i];
                if (rec.Ped == null || !rec.Ped.Exists() || rec.Ped.IsDead || nowMs - rec.StartedMs > 180_000L)
                {
                    CleanupApproachBlip(rec);
                    _approachingContacts.RemoveAt(i);
                    continue;
                }

                float dist = Vector3.Distance(rec.Ped.Position, player.Position);
                if (dist <= 8.5f)
                {
                    CleanupApproachBlip(rec);
                    _approachingContacts.RemoveAt(i);

                    NpcContextSnapshot snap = BuildContextSnapshot(rec.Ped, player);
                    if (_companions.Count < NpcInteractionEngine.MaxActiveCompanions)
                    {
                        EnrollOrUpdateCompanion(rec.Ped, snap, NpcCompanionMode.Following);
                        IssueFollowOrder(rec.Ped, player, Math.Max(0, _companions.Count - 1));
                    }
                    else
                    {
                        EvoVNatives.TaskTurnPedToFaceEntity(rec.Ped.Handle, player.Handle, 4000);
                    }

                    GTA.UI.Notification.PostTicker($"~g~{rec.ContactName}~s~ sudah sampai di lokasimu.", false);
                    continue;
                }

                if (nowMs - rec.LastOrderRefreshMs >= 4500L)
                {
                    rec.LastOrderRefreshMs = nowMs;
                    EvoVNatives.TaskFollowNavMeshToCoord(rec.Ped.Handle, player.Position.X, player.Position.Y, player.Position.Z, 2.2f, -1);
                }
            }
        }

        private static void CleanupApproachBlip(ApproachingContactRecord rec)
        {
            if (rec?.Blip != null)
            {
                try
                {
                    if (rec.Blip.Exists())
                    {
                        rec.Blip.Delete();
                    }
                }
                catch
                {
                    // Ignore blip cleanup errors.
                }

                rec.Blip = null;
            }
        }

        private void UpdateSpontaneousAmbientSms(Ped player, long nowMs)
        {
            if (_phoneService == null || _phoneService.State.Settings.AirplaneMode)
            {
                return;
            }

            if (_nextAmbientSmsMs <= 0)
            {
                // First spontaneous SMS after 3-4 minutes in sandbox
                _nextAmbientSmsMs = nowMs + 180_000L + _rng.Next(0, 60_000);
                return;
            }

            if (nowMs < _nextAmbientSmsMs)
            {
                return;
            }

            // Next check in 10-12 minutes
            _nextAmbientSmsMs = nowMs + 600_000L + _rng.Next(0, 120_000);

            IReadOnlyList<PhoneNpcContact> contacts = _phoneService.Contacts;
            if (contacts == null || contacts.Count == 0)
            {
                return;
            }

            var eligible = new List<PhoneNpcContact>();
            for (int i = 0; i < contacts.Count; i++)
            {
                PhoneNpcContact c = contacts[i];
                if (c != null && c.TrustScore >= 25)
                {
                    eligible.Add(c);
                }
            }

            if (eligible.Count == 0)
            {
                return;
            }

            PhoneNpcContact picked = eligible[_rng.Next(0, eligible.Count)];
            if (eligible.Count > 1 && string.Equals(picked.Id, _lastAmbientSmsContactId, StringComparison.OrdinalIgnoreCase))
            {
                picked = eligible[(eligible.IndexOf(picked) + 1) % eligible.Count];
            }

            _lastAmbientSmsContactId = picked.Id;

            string zoneCode = !string.IsNullOrWhiteSpace(picked.ZoneCode)
                ? picked.ZoneCode
                : EvoVNatives.GetNameOfZone(player.Position.X, player.Position.Y, player.Position.Z);
            string zoneName = NpcInteractionLabels.FormatZoneName(zoneCode);
            string weatherName = "CLEAR";
            try
            {
                weatherName = World.Weather.ToString();
            }
            catch
            {
                weatherName = "CLEAR";
            }

            int hour = EvoVNatives.GetClockHours();
            string body = NpcInteractionEngine.GenerateSpontaneousContactSms(
                picked.Name,
                picked.Occupation,
                zoneName,
                weatherName,
                hour,
                picked.TrustScore,
                picked.MemorySummary,
                _rng.Next(0, 100));

            _phoneService.PushMessage(picked.Name, body, contactId: picked.Id);
        }

        private bool SavePedAsPhoneContact(Ped target, NpcContextSnapshot snapshot, bool pushWelcomeSms)
        {
            if (_phoneService == null || target == null || !target.Exists() || snapshot == null)
            {
                return false;
            }

            if (!_contactIdByPedHandle.TryGetValue(target.Handle, out string contactId) || string.IsNullOrWhiteSpace(contactId))
            {
                string safeName = string.IsNullOrWhiteSpace(snapshot.NpcName) ? "npc" : snapshot.NpcName.ToLowerInvariant();
                contactId = "npc_" + safeName + "_" + (snapshot.ModelHash % 100000u).ToString(System.Globalization.CultureInfo.InvariantCulture);
                _contactIdByPedHandle[target.Handle] = contactId;
            }

            PhoneNpcContact existing = _phoneService.FindNpcContact(contactId);
            string phoneNumber = existing != null && !string.IsNullOrWhiteSpace(existing.PhoneNumber)
                ? existing.PhoneNumber
                : NpcInteractionEngine.GeneratePhoneNumber(target.Handle, snapshot.ModelHash);

            int trust = _trustByPedHandle.TryGetValue(target.Handle, out int t) ? t : snapshot.TrustScore;
            NpcMood mood = _moodByPedHandle.TryGetValue(target.Handle, out NpcMood m) ? m : snapshot.Mood;
            string memory = _memoryByPedHandle.TryGetValue(target.Handle, out string mem) ? mem : snapshot.NpcMemorySummary;
            Dictionary<string, int> pocket = GetOrInitNpcInventory(target.Handle, snapshot.ModelHash, snapshot.Archetype);

            var contact = new PhoneNpcContact
            {
                Id = contactId,
                Name = string.IsNullOrWhiteSpace(snapshot.NpcName) ? "Warga" : snapshot.NpcName,
                Occupation = string.IsNullOrWhiteSpace(snapshot.NpcOccupation)
                    ? NpcInteractionLabels.ArchetypeName(snapshot.Archetype)
                    : snapshot.NpcOccupation,
                PhoneNumber = phoneNumber,
                ModelHash = snapshot.ModelHash,
                Archetype = (int)snapshot.Archetype,
                Personality = (int)snapshot.Personality,
                IsFemale = snapshot.IsFemale,
                ZoneCode = snapshot.ZoneCode ?? string.Empty,
                TrustScore = trust,
                Mood = (int)mood,
                MemorySummary = memory ?? string.Empty,
                InventorySnapshot = NpcInteractionEngine.SerializePocketInventory(pocket)
            };

            bool ok = _phoneService.UpsertNpcContact(contact);
            if (ok && pushWelcomeSms)
            {
                _phoneService.PushMessage(
                    contact.Name,
                    $"Nomor saya {contact.PhoneNumber} sudah tersimpan. Telepon atau SMS lewat Kontak kapan saja!",
                    contactId: contact.Id);
            }

            return ok;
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
                    return pedType == 6 || pedType == 27 ? NpcArchetype.Security : NpcArchetype.GangMember;
                }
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

            return NpcArchetype.Civilian;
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
