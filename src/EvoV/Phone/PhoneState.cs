using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Interiors;

namespace EvoV.Phone
{
    /// <summary>
    /// Pure-C# state machine for the EvoV smartphone MVP (Home, Messages, Bank, Settings, Dynasty 8).
    /// Completely decoupled from GTA natives and rendering for deterministic unit testing.
    /// </summary>
    public sealed class PhoneState
    {
        public const int MaxMessages = 50;
        public const int MaxTransactions = 30;
        public const int MaxContacts = 24;
        public const int HomeAppCount = 5;
        public const int HomeGridColumns = 3;
        public const int SettingsRowCount = 4;
        public const int MessagesVisibleRows = 6;
        public const int BankVisibleRows = 6;
        public const int PropertyVisibleRows = 5;
        public const int ContactsVisibleRows = 5;
        public const int PropertyDetailActionCount = 3;
        public const int ActiveCallActionCount = 3;
        public const int MaxInputLength = 120;
        public const long SlideDurationMs = 200;
        public const long BannerDurationMs = 4200;
        public const long CallRingDurationMs = 2200;

        private readonly List<PhoneMessage> _messages = new List<PhoneMessage>();
        private readonly List<BankTransactionEntry> _transactions = new List<BankTransactionEntry>();
        private readonly List<PhoneNpcContact> _contacts = new List<PhoneNpcContact>();

        private PhoneSettings _settings = new PhoneSettings();
        private int _nextMessageId = 1;
        private int _nextTransactionId = 1;
        private bool _hasReceivedWelcomeMessage;

        private bool _isOpen;
        private long _transitionStartMs;
        private bool _transitionOpening;
        private PhoneScreen _currentScreen = PhoneScreen.Home;
        private int _homeSelectedIndex;
        private int _messagesSelectedIndex;
        private int _messagesScrollOffset;
        private int _openMessageId = -1;
        private int _bankScrollOffset;
        private int _settingsSelectedIndex;
        private int _propertySelectedIndex;
        private int _propertyScrollOffset;
        private string _openPropertyId = string.Empty;
        private int _propertyDetailActionIndex;
        private int _contactsSelectedIndex;
        private int _contactsScrollOffset;
        private PhoneIncomingBanner _activeBanner;

        // Active phone call state
        private string _activeCallContactId = string.Empty;
        private PhoneCallPhase _activeCallPhase = PhoneCallPhase.Idle;
        private long _activeCallStartedMs;
        private long _activeCallConnectedMs;
        private int _activeCallActionIndex;
        private string _activeCallLastPlayerLine = string.Empty;
        private string _activeCallLastNpcLine = string.Empty;
        private bool _activeCallWaitingAi;
        private bool _activeCallMeetRequested;

        // Inline typing input state (used for SMS compose & phone call chat)
        private bool _isTypingInput;
        private string _inputBuffer = string.Empty;
        private string _smsComposeContactId = string.Empty;
        private PhoneScreen _smsComposeReturnScreen = PhoneScreen.ContactsList;

        public bool IsOpen => _isOpen;

        public PhoneScreen CurrentScreen => _currentScreen;

        public PhoneSettings Settings => _settings;

        public IReadOnlyList<PhoneMessage> Messages => _messages;

        public IReadOnlyList<BankTransactionEntry> Transactions => _transactions;

        public IReadOnlyList<PhoneNpcContact> Contacts => _contacts;

        public int ContactsSelectedIndex => _contactsSelectedIndex;

        public int ContactsScrollOffset => _contactsScrollOffset;

        public int HomeSelectedIndex => _homeSelectedIndex;

        public int MessagesSelectedIndex => _messagesSelectedIndex;

        public int MessagesScrollOffset => _messagesScrollOffset;

        public int OpenMessageId => _openMessageId;

        public int BankScrollOffset => _bankScrollOffset;

        public int SettingsSelectedIndex => _settingsSelectedIndex;

        public int PropertySelectedIndex => _propertySelectedIndex;

        public int PropertyScrollOffset => _propertyScrollOffset;

        public string OpenPropertyId => _openPropertyId;

        public int PropertyDetailActionIndex => _propertyDetailActionIndex;

        public string ActiveCallContactId => _activeCallContactId;

        public PhoneCallPhase ActiveCallPhase => _activeCallPhase;

        public long ActiveCallStartedMs => _activeCallStartedMs;

        public long ActiveCallConnectedMs => _activeCallConnectedMs;

        public int ActiveCallActionIndex => _activeCallActionIndex;

        public string ActiveCallLastPlayerLine => _activeCallLastPlayerLine;

        public string ActiveCallLastNpcLine => _activeCallLastNpcLine;

        public bool ActiveCallWaitingAi => _activeCallWaitingAi;

        public bool ActiveCallMeetRequested => _activeCallMeetRequested;

        public bool IsTypingInput => _isTypingInput;

        public string InputBuffer => _inputBuffer;

        public string SmsComposeContactId => _smsComposeContactId;

        public bool HasReceivedWelcomeMessage => _hasReceivedWelcomeMessage;

        public Func<string, PropertyAccessStatus> PropertyStatusResolver { get; set; }

        public IReadOnlyList<InteriorSpec> GetOrderedProperties(PropertyService propertyService = null)
        {
            IReadOnlyList<InteriorSpec> raw = InteriorCatalog.GetManagedProperties();
            if (raw.Count <= 1)
            {
                return raw;
            }

            Func<string, PropertyAccessStatus> resolver = propertyService != null
                ? (Func<string, PropertyAccessStatus>)propertyService.GetAccessStatus
                : PropertyStatusResolver;
            if (resolver == null)
            {
                return raw;
            }

            var ordered = new List<InteriorSpec>(raw.Count);
            for (int tier = 0; tier <= 3; tier++)
            {
                for (int i = 0; i < raw.Count; i++)
                {
                    InteriorSpec spec = raw[i];
                    if (GetPropertySortRank(resolver(spec.Id)) == tier)
                    {
                        ordered.Add(spec);
                    }
                }
            }

            return ordered;
        }

        public IReadOnlyList<PhoneActionKind> GetAvailablePropertyDetailActions(InteriorSpec prop = null, PropertyAccessStatus? statusOverride = null)
        {
            InteriorSpec target = prop ?? InteriorCatalog.FindById(_openPropertyId);
            var actions = new List<PhoneActionKind>(3)
            {
                PhoneActionKind.PropertyViewOrWaypoint
            };

            if (target == null)
            {
                return actions;
            }

            PropertyAccessStatus status = statusOverride
                ?? (PropertyStatusResolver != null ? PropertyStatusResolver(target.Id) : PropertyAccessStatus.Locked);

            if (target.CanRent && status != PropertyAccessStatus.Owned)
            {
                actions.Add(PhoneActionKind.PropertyRentOrExtend);
            }

            if (target.CanBuy && status != PropertyAccessStatus.Owned)
            {
                actions.Add(PhoneActionKind.PropertyBuy);
            }

            return actions;
        }

        private static int GetPropertySortRank(PropertyAccessStatus status)
        {
            switch (status)
            {
                case PropertyAccessStatus.Owned:
                    return 0;
                case PropertyAccessStatus.Rented:
                    return 1;
                case PropertyAccessStatus.Viewing:
                    return 2;
                default:
                    return 3;
            }
        }

        public int UnreadCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _messages.Count; i++)
                {
                    if (!_messages[i].IsRead)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public void Open(long nowMs)
        {
            if (_isOpen)
            {
                return;
            }

            _isOpen = true;
            _transitionOpening = true;
            _transitionStartMs = nowMs;
            _currentScreen = PhoneScreen.Home;
            _activeBanner = null;
        }

        public void Close(long nowMs)
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            _transitionOpening = false;
            _transitionStartMs = nowMs;
            _currentScreen = PhoneScreen.Home;
            _openMessageId = -1;
            ResetCallAndInputState();
        }

        public bool Toggle(long nowMs)
        {
            if (_isOpen)
            {
                Close(nowMs);
                return false;
            }

            Open(nowMs);
            return true;
        }

        /// <summary>
        /// Returns 0.0 (hidden below screen) to 1.0 (fully raised) for smooth slide-up/down animation.
        /// </summary>
        public float GetSlideProgress(long nowMs)
        {
            if (_transitionStartMs <= 0)
            {
                return _isOpen ? 1f : 0f;
            }

            long elapsed = Math.Max(0L, nowMs - _transitionStartMs);
            float t = EvoVMath.ClampFloat((float)elapsed / SlideDurationMs, 0f, 1f);
            // Smooth cubic ease-out
            float eased = 1f - (1f - t) * (1f - t) * (1f - t);
            return _transitionOpening ? eased : (1f - eased);
        }

        public bool IsVisuallyVisible(long nowMs)
        {
            return _isOpen || GetSlideProgress(nowMs) > 0.005f;
        }

        public PhoneIncomingBanner GetActiveBanner(long nowMs)
        {
            if (_isOpen || _activeBanner == null)
            {
                return null;
            }

            if (nowMs >= _activeBanner.ExpiresAtMs)
            {
                _activeBanner = null;
                return null;
            }

            return _activeBanner;
        }

        public PhoneMessage GetOpenMessage()
        {
            if (_openMessageId < 0)
            {
                return null;
            }

            for (int i = 0; i < _messages.Count; i++)
            {
                if (_messages[i].Id == _openMessageId)
                {
                    return _messages[i];
                }
            }

            return null;
        }

        public static bool IsOutgoingMessage(PhoneMessage msg)
        {
            return msg != null &&
                   !string.IsNullOrEmpty(msg.Sender) &&
                   msg.Sender.StartsWith("Kamu -> ", StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizeSenderName(string sender)
        {
            if (string.IsNullOrWhiteSpace(sender))
            {
                return "Unknown";
            }

            string trimmed = sender.Trim();
            const string outgoingPrefix = "Kamu -> ";
            if (trimmed.StartsWith(outgoingPrefix, StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(outgoingPrefix.Length).Trim();
            }

            return string.IsNullOrWhiteSpace(trimmed) ? "Unknown" : trimmed;
        }

        public static string BuildInitials(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "?";
            }

            string trimmed = name.Trim();
            char first = '\0';
            char second = '\0';
            bool atWordStart = true;

            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsWhiteSpace(c) || c == '-' || c == '_')
                {
                    atWordStart = true;
                    continue;
                }

                if (atWordStart && char.IsLetterOrDigit(c))
                {
                    char upper = char.ToUpperInvariant(c);
                    if (first == '\0')
                    {
                        first = upper;
                    }
                    else
                    {
                        second = upper;
                        break;
                    }

                    atWordStart = false;
                }
            }

            if (first == '\0')
            {
                return "?";
            }

            return second != '\0' ? string.Concat(first, second) : first.ToString();
        }

        public string GetMessageThreadKey(PhoneMessage msg)
        {
            if (msg == null)
            {
                return string.Empty;
            }

            PhoneNpcContact linked = FindContactForMessage(msg);
            if (linked != null && !string.IsNullOrWhiteSpace(linked.Id))
            {
                return "contact:" + linked.Id.Trim().ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(msg.ContactId))
            {
                return "contact:" + msg.ContactId.Trim().ToLowerInvariant();
            }

            return "sender:" + NormalizeSenderName(msg.Sender).ToLowerInvariant();
        }

        /// <summary>
        /// Groups raw inbox messages into newest-first conversation threads (1 row per contact or sender),
        /// eliminating duplicate incoming/outgoing entries in the Messages inbox.
        /// </summary>
        public IReadOnlyList<PhoneMessageThread> GetMessageThreads()
        {
            if (_messages.Count == 0)
            {
                return Array.Empty<PhoneMessageThread>();
            }

            var orderedKeys = new List<string>(Math.Min(_messages.Count, 16));
            var latestByKey = new Dictionary<string, PhoneMessage>(StringComparer.Ordinal);
            var unreadByKey = new Dictionary<string, int>(StringComparer.Ordinal);
            var countByKey = new Dictionary<string, int>(StringComparer.Ordinal);
            var waypointByKey = new Dictionary<string, PhoneMessage>(StringComparer.Ordinal);

            for (int i = 0; i < _messages.Count; i++)
            {
                PhoneMessage msg = _messages[i];
                if (msg == null)
                {
                    continue;
                }

                string key = GetMessageThreadKey(msg);
                if (!latestByKey.ContainsKey(key))
                {
                    orderedKeys.Add(key);
                    latestByKey[key] = msg;
                    unreadByKey[key] = 0;
                    countByKey[key] = 0;
                }

                countByKey[key]++;
                if (!msg.IsRead)
                {
                    unreadByKey[key]++;
                }

                if (msg.HasWaypoint && !waypointByKey.ContainsKey(key))
                {
                    waypointByKey[key] = msg;
                }
            }

            var result = new List<PhoneMessageThread>(orderedKeys.Count);
            for (int i = 0; i < orderedKeys.Count; i++)
            {
                string key = orderedKeys[i];
                PhoneMessage latest = latestByKey[key];
                PhoneNpcContact linked = FindContactForMessage(latest);
                string displayName = (linked != null && !string.IsNullOrWhiteSpace(linked.Name))
                    ? linked.Name.Trim()
                    : NormalizeSenderName(latest.Sender);
                bool isContact = linked != null || !string.IsNullOrWhiteSpace(latest.ContactId);
                string contactId = linked != null ? linked.Id : (latest.ContactId ?? string.Empty);
                waypointByKey.TryGetValue(key, out PhoneMessage wpMsg);

                result.Add(new PhoneMessageThread(
                    threadKey: key,
                    displayName: displayName,
                    initials: BuildInitials(displayName),
                    latestMessage: latest,
                    unreadCount: unreadByKey[key],
                    messageCount: countByKey[key],
                    isContact: isContact,
                    contactId: contactId,
                    hasWaypoint: wpMsg != null,
                    waypointMessage: wpMsg));
            }

            return result;
        }

        public void FillThreadMessages(PhoneMessage anchorMsg, List<PhoneMessage> buffer, int maxCount = 10)
        {
            if (buffer == null)
            {
                return;
            }

            buffer.Clear();
            if (anchorMsg == null || maxCount <= 0)
            {
                return;
            }

            string targetKey = GetMessageThreadKey(anchorMsg);
            for (int i = 0; i < _messages.Count && buffer.Count < maxCount; i++)
            {
                PhoneMessage candidate = _messages[i];
                if (candidate != null && string.Equals(GetMessageThreadKey(candidate), targetKey, StringComparison.Ordinal))
                {
                    buffer.Add(candidate);
                }
            }

            if (buffer.Count == 0)
            {
                buffer.Add(anchorMsg);
            }
        }

        public PhoneMessage GetThreadWaypointMessage(PhoneMessage anchorMsg)
        {
            if (anchorMsg == null)
            {
                return null;
            }

            if (anchorMsg.HasWaypoint)
            {
                return anchorMsg;
            }

            string targetKey = GetMessageThreadKey(anchorMsg);
            for (int i = 0; i < _messages.Count; i++)
            {
                PhoneMessage candidate = _messages[i];
                if (candidate != null &&
                    candidate.HasWaypoint &&
                    string.Equals(GetMessageThreadKey(candidate), targetKey, StringComparison.Ordinal))
                {
                    return candidate;
                }
            }

            return null;
        }

        public void NavigateUp()
        {
            if (!_isOpen)
            {
                return;
            }

            switch (_currentScreen)
            {
                case PhoneScreen.Home:
                    _homeSelectedIndex = ComputeGridMove(_homeSelectedIndex, HomeAppCount, HomeGridColumns, dRow: -1, dCol: 0);
                    break;

                case PhoneScreen.MessagesInbox:
                    if (GetMessageThreads().Count > 0)
                    {
                        _messagesSelectedIndex = Math.Max(0, _messagesSelectedIndex - 1);
                        EnsureMessageScrollInBounds();
                    }
                    break;

                case PhoneScreen.Bank:
                    _bankScrollOffset = Math.Max(0, _bankScrollOffset - 1);
                    break;

                case PhoneScreen.Settings:
                    _settingsSelectedIndex = (_settingsSelectedIndex + SettingsRowCount - 1) % SettingsRowCount;
                    break;

                case PhoneScreen.PropertyList:
                    IReadOnlyList<InteriorSpec> propsUp = InteriorCatalog.GetManagedProperties();
                    if (propsUp.Count > 0)
                    {
                        _propertySelectedIndex = Math.Max(0, _propertySelectedIndex - 1);
                        EnsurePropertyScrollInBounds(propsUp.Count);
                    }
                    break;

                case PhoneScreen.PropertyDetail:
                    int upCount = GetAvailablePropertyDetailActions().Count;
                    _propertyDetailActionIndex = upCount > 0 ? (_propertyDetailActionIndex + upCount - 1) % upCount : 0;
                    break;

                case PhoneScreen.ContactsList:
                    if (_contacts.Count > 0)
                    {
                        _contactsSelectedIndex = Math.Max(0, _contactsSelectedIndex - 1);
                        EnsureContactsScrollInBounds();
                    }
                    break;

                case PhoneScreen.ActiveCall:
                    if (_activeCallPhase == PhoneCallPhase.Connected && !_isTypingInput)
                    {
                        _activeCallActionIndex = (_activeCallActionIndex + ActiveCallActionCount - 1) % ActiveCallActionCount;
                    }
                    break;
            }
        }

        public void NavigateDown()
        {
            if (!_isOpen)
            {
                return;
            }

            switch (_currentScreen)
            {
                case PhoneScreen.Home:
                    _homeSelectedIndex = ComputeGridMove(_homeSelectedIndex, HomeAppCount, HomeGridColumns, dRow: 1, dCol: 0);
                    break;

                case PhoneScreen.MessagesInbox:
                    int threadCountDown = GetMessageThreads().Count;
                    if (threadCountDown > 0)
                    {
                        _messagesSelectedIndex = Math.Min(threadCountDown - 1, _messagesSelectedIndex + 1);
                        EnsureMessageScrollInBounds();
                    }
                    break;

                case PhoneScreen.Bank:
                    int maxBankScroll = Math.Max(0, _transactions.Count - BankVisibleRows);
                    _bankScrollOffset = Math.Min(maxBankScroll, _bankScrollOffset + 1);
                    break;

                case PhoneScreen.Settings:
                    _settingsSelectedIndex = (_settingsSelectedIndex + 1) % SettingsRowCount;
                    break;

                case PhoneScreen.PropertyList:
                    IReadOnlyList<InteriorSpec> propsDown = InteriorCatalog.GetManagedProperties();
                    if (propsDown.Count > 0)
                    {
                        _propertySelectedIndex = Math.Min(propsDown.Count - 1, _propertySelectedIndex + 1);
                        EnsurePropertyScrollInBounds(propsDown.Count);
                    }
                    break;

                case PhoneScreen.PropertyDetail:
                    int downCount = GetAvailablePropertyDetailActions().Count;
                    _propertyDetailActionIndex = downCount > 0 ? (_propertyDetailActionIndex + 1) % downCount : 0;
                    break;

                case PhoneScreen.ContactsList:
                    if (_contacts.Count > 0)
                    {
                        _contactsSelectedIndex = Math.Min(_contacts.Count - 1, _contactsSelectedIndex + 1);
                        EnsureContactsScrollInBounds();
                    }
                    break;

                case PhoneScreen.ActiveCall:
                    if (_activeCallPhase == PhoneCallPhase.Connected && !_isTypingInput)
                    {
                        _activeCallActionIndex = (_activeCallActionIndex + 1) % ActiveCallActionCount;
                    }
                    break;
            }
        }

        public void NavigateLeft()
        {
            if (!_isOpen)
            {
                return;
            }

            if (_currentScreen == PhoneScreen.Home)
            {
                _homeSelectedIndex = ComputeGridMove(_homeSelectedIndex, HomeAppCount, HomeGridColumns, dRow: 0, dCol: -1);
            }
        }

        public void NavigateRight()
        {
            if (!_isOpen)
            {
                return;
            }

            if (_currentScreen == PhoneScreen.Home)
            {
                _homeSelectedIndex = ComputeGridMove(_homeSelectedIndex, HomeAppCount, HomeGridColumns, dRow: 0, dCol: 1);
            }
        }

        /// <summary>
        /// Computes the next focused index in a 2D icon grid with row/column wrapping and
        /// safe clamping when the final row is partially filled.
        /// </summary>
        public static int ComputeGridMove(int index, int count, int columns, int dRow, int dCol)
        {
            if (count <= 0 || columns <= 0)
            {
                return 0;
            }

            int safeIndex = EvoVMath.ClampInt(index, 0, count - 1);
            int col = safeIndex % columns;
            int row = safeIndex / columns;
            int totalRows = (count + columns - 1) / columns;

            if (dCol != 0)
            {
                int rowStart = row * columns;
                int rowLen = Math.Min(columns, count - rowStart);
                int nextCol = ((col + dCol) % rowLen + rowLen) % rowLen;
                return rowStart + nextCol;
            }

            if (dRow != 0)
            {
                int nextRow = ((row + dRow) % totalRows + totalRows) % totalRows;
                int nextRowStart = nextRow * columns;
                int nextRowLen = Math.Min(columns, count - nextRowStart);
                int clampedCol = Math.Min(col, nextRowLen - 1);
                return nextRowStart + clampedCol;
            }

            return safeIndex;
        }

        public PhoneActionResult Activate()
        {
            if (!_isOpen)
            {
                return PhoneActionResult.None;
            }

            switch (_currentScreen)
            {
                case PhoneScreen.Home:
                    return OpenSelectedHomeApp();

                case PhoneScreen.MessagesInbox:
                    return OpenSelectedMessage();

                case PhoneScreen.MessageDetail:
                    PhoneMessage wpMsg = GetThreadWaypointMessage(GetOpenMessage());
                    if (wpMsg != null && wpMsg.HasWaypoint)
                    {
                        return new PhoneActionResult(
                            PhoneActionKind.SetWaypoint,
                            dataChanged: false,
                            waypointX: wpMsg.WaypointX,
                            waypointY: wpMsg.WaypointY,
                            waypointLabel: wpMsg.WaypointLabel);
                    }
                    return PhoneActionResult.None;

                case PhoneScreen.Settings:
                    return ToggleSelectedSetting();

                case PhoneScreen.PropertyList:
                    return OpenSelectedProperty();

                case PhoneScreen.PropertyDetail:
                    return ActivatePropertyDetailAction();

                case PhoneScreen.ContactsList:
                    if (_contactsSelectedIndex >= 0 && _contactsSelectedIndex < _contacts.Count)
                    {
                        PhoneNpcContact chosen = _contacts[_contactsSelectedIndex];
                        return new PhoneActionResult(PhoneActionKind.CallNpcContact, contactId: chosen.Id);
                    }
                    return PhoneActionResult.None;

                case PhoneScreen.ActiveCall:
                    if (_activeCallPhase == PhoneCallPhase.Connected && !_isTypingInput)
                    {
                        switch (_activeCallActionIndex)
                        {
                            case 0:
                                return new PhoneActionResult(PhoneActionKind.CallActionMeet, contactId: _activeCallContactId);
                            case 1:
                                BeginCallChatTyping();
                                return new PhoneActionResult(PhoneActionKind.CallActionChat, contactId: _activeCallContactId);
                            default:
                                EndCallAndReturnToContacts();
                                return new PhoneActionResult(PhoneActionKind.CallActionHangup, contactId: _activeCallContactId);
                        }
                    }

                    EndCallAndReturnToContacts();
                    return new PhoneActionResult(PhoneActionKind.CallActionHangup, contactId: _activeCallContactId);

                default:
                    return PhoneActionResult.None;
            }
        }

        public PhoneActionResult GoBack(long nowMs)
        {
            if (!_isOpen)
            {
                return PhoneActionResult.None;
            }

            if (_isTypingInput)
            {
                CancelTyping();
                return new PhoneActionResult(PhoneActionKind.UiClick);
            }

            switch (_currentScreen)
            {
                case PhoneScreen.ActiveCall:
                    EndCallAndReturnToContacts();
                    return new PhoneActionResult(PhoneActionKind.CallActionHangup, contactId: _activeCallContactId);

                case PhoneScreen.SmsCompose:
                    _currentScreen = _smsComposeReturnScreen;
                    _smsComposeContactId = string.Empty;
                    _inputBuffer = string.Empty;
                    _isTypingInput = false;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneScreen.MessageDetail:
                    _currentScreen = PhoneScreen.MessagesInbox;
                    _openMessageId = -1;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneScreen.PropertyDetail:
                    _currentScreen = PhoneScreen.PropertyList;
                    _openPropertyId = string.Empty;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneScreen.MessagesInbox:
                case PhoneScreen.Bank:
                case PhoneScreen.Settings:
                case PhoneScreen.PropertyList:
                case PhoneScreen.ContactsList:
                    _currentScreen = PhoneScreen.Home;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                default:
                    Close(nowMs);
                    return new PhoneActionResult(PhoneActionKind.Closed);
            }
        }

        public bool DeleteSelectedOrOpenMessage()
        {
            if (!_isOpen)
            {
                return false;
            }

            if (_currentScreen == PhoneScreen.ContactsList)
            {
                return RemoveSelectedContact();
            }

            string targetThreadKey = null;
            if (_currentScreen == PhoneScreen.MessageDetail)
            {
                PhoneMessage openMsg = GetOpenMessage();
                if (openMsg != null)
                {
                    targetThreadKey = GetMessageThreadKey(openMsg);
                }
            }
            else if (_currentScreen == PhoneScreen.MessagesInbox)
            {
                IReadOnlyList<PhoneMessageThread> threads = GetMessageThreads();
                if (_messagesSelectedIndex >= 0 && _messagesSelectedIndex < threads.Count)
                {
                    targetThreadKey = threads[_messagesSelectedIndex].ThreadKey;
                }
            }

            if (string.IsNullOrEmpty(targetThreadKey))
            {
                return false;
            }

            bool removedAny = false;
            for (int i = _messages.Count - 1; i >= 0; i--)
            {
                if (string.Equals(GetMessageThreadKey(_messages[i]), targetThreadKey, StringComparison.Ordinal))
                {
                    _messages.RemoveAt(i);
                    removedAny = true;
                }
            }

            if (!removedAny)
            {
                return false;
            }

            if (_currentScreen == PhoneScreen.MessageDetail)
            {
                _currentScreen = PhoneScreen.MessagesInbox;
                _openMessageId = -1;
                _isTypingInput = false;
                _inputBuffer = string.Empty;
                _smsComposeContactId = string.Empty;
            }

            int remainingThreads = GetMessageThreads().Count;
            if (remainingThreads == 0)
            {
                _messagesSelectedIndex = 0;
                _messagesScrollOffset = 0;
            }
            else
            {
                _messagesSelectedIndex = EvoVMath.ClampInt(_messagesSelectedIndex, 0, remainingThreads - 1);
                EnsureMessageScrollInBounds();
            }

            return true;
        }

        /// <summary>
        /// Inserts a new SMS at the top of the inbox. Returns true if an audible notification should play.
        /// </summary>
        public bool PushMessage(
            string sender,
            string body,
            string timestampText,
            long nowMs,
            bool hasWaypoint = false,
            float waypointX = 0f,
            float waypointY = 0f,
            string waypointLabel = null,
            string contactId = null,
            bool suppressNotification = false)
        {
            string safeSender = string.IsNullOrWhiteSpace(sender) ? "Unknown" : sender.Trim();
            string safeBody = string.IsNullOrWhiteSpace(body) ? string.Empty : body.Trim();
            string safeTime = string.IsNullOrWhiteSpace(timestampText) ? "--:--" : timestampText.Trim();

            var message = new PhoneMessage
            {
                Id = _nextMessageId++,
                Sender = safeSender,
                Body = safeBody,
                TimestampText = safeTime,
                IsRead = suppressNotification,
                HasWaypoint = hasWaypoint,
                WaypointX = waypointX,
                WaypointY = waypointY,
                WaypointLabel = waypointLabel ?? string.Empty,
                ContactId = contactId ?? string.Empty
            };

            _messages.Insert(0, message);
            while (_messages.Count > MaxMessages)
            {
                _messages.RemoveAt(_messages.Count - 1);
            }

            if (_currentScreen == PhoneScreen.MessagesInbox)
            {
                int threadCount = GetMessageThreads().Count;
                _messagesSelectedIndex = EvoVMath.ClampInt(_messagesSelectedIndex, 0, Math.Max(0, threadCount - 1));
                EnsureMessageScrollInBounds();
            }

            if (suppressNotification)
            {
                return false;
            }

            if (!_settings.AirplaneMode)
            {
                if (!_isOpen)
                {
                    _activeBanner = new PhoneIncomingBanner(safeSender, safeBody, nowMs + BannerDurationMs);
                }

                return !_settings.SilentMode;
            }

            return false;
        }

        public void RecordTransaction(string title, int delta, bool isBankAccount, string timestampText)
        {
            if (delta == 0 || !isBankAccount)
            {
                return;
            }

            var entry = new BankTransactionEntry
            {
                Id = _nextTransactionId++,
                Title = string.IsNullOrWhiteSpace(title) ? (delta > 0 ? "Setoran Bank" : "Debit Bank") : title.Trim(),
                Delta = delta,
                IsBankAccount = true,
                TimestampText = string.IsNullOrWhiteSpace(timestampText) ? "--:--" : timestampText.Trim()
            };

            _transactions.Insert(0, entry);
            while (_transactions.Count > MaxTransactions)
            {
                _transactions.RemoveAt(_transactions.Count - 1);
            }
        }

        public bool EnsureWelcomeMessage(string characterName, string timestampText, long nowMs)
        {
            if (_hasReceivedWelcomeMessage)
            {
                return false;
            }

            _hasReceivedWelcomeMessage = true;
            string name = string.IsNullOrWhiteSpace(characterName) ? "Warga" : characterName.Trim();
            PushMessage(
                "Maze Mobile",
                $"Halo {name}, layanan EvoV Mobile kamu sudah aktif. Cek saldo & riwayat transaksi lewat aplikasi Bank, atau atur notifikasi di Settings.",
                timestampText,
                nowMs);
            // Do not pop a noisy banner on initial profile load
            _activeBanner = null;
            return true;
        }

        public void LoadSaveData(PhoneSaveData data)
        {
            _messages.Clear();
            _transactions.Clear();
            _activeBanner = null;
            _isOpen = false;
            _transitionStartMs = 0;
            _currentScreen = PhoneScreen.Home;
            _homeSelectedIndex = 0;
            _messagesSelectedIndex = 0;
            _messagesScrollOffset = 0;
            _openMessageId = -1;
            _bankScrollOffset = 0;
            _settingsSelectedIndex = 0;
            _contacts.Clear();
            _contactsSelectedIndex = 0;
            _contactsScrollOffset = 0;
            ResetCallAndInputState();

            if (data == null)
            {
                _settings = new PhoneSettings();
                _nextMessageId = 1;
                _nextTransactionId = 1;
                _hasReceivedWelcomeMessage = false;
                return;
            }

            _settings = data.Settings != null ? data.Settings.Clone() : new PhoneSettings();
            _hasReceivedWelcomeMessage = data.HasReceivedWelcomeMessage;

            if (data.Contacts != null)
            {
                int cCount = Math.Min(data.Contacts.Count, MaxContacts);
                for (int i = 0; i < cCount; i++)
                {
                    PhoneNpcContact contact = data.Contacts[i];
                    if (contact != null && !string.IsNullOrWhiteSpace(contact.Id))
                    {
                        _contacts.Add(contact);
                    }
                }
            }

            int maxMsgId = 0;
            if (data.Messages != null)
            {
                int count = Math.Min(data.Messages.Count, MaxMessages);
                for (int i = 0; i < count; i++)
                {
                    PhoneMessage msg = data.Messages[i];
                    if (msg == null)
                    {
                        continue;
                    }

                    _messages.Add(msg);
                    if (msg.Id > maxMsgId)
                    {
                        maxMsgId = msg.Id;
                    }
                }
            }

            int maxTxId = 0;
            if (data.Transactions != null)
            {
                int count = Math.Min(data.Transactions.Count, MaxTransactions);
                for (int i = 0; i < count; i++)
                {
                    BankTransactionEntry tx = data.Transactions[i];
                    if (tx == null || !tx.IsBankAccount)
                    {
                        continue;
                    }

                    _transactions.Add(tx);
                    if (tx.Id > maxTxId)
                    {
                        maxTxId = tx.Id;
                    }
                }
            }

            _nextMessageId = Math.Max(data.NextMessageId, maxMsgId + 1);
            _nextTransactionId = Math.Max(data.NextTransactionId, maxTxId + 1);
        }

        public PhoneSaveData ExportSaveData()
        {
            return new PhoneSaveData
            {
                Settings = _settings.Clone(),
                Messages = new List<PhoneMessage>(_messages),
                Transactions = new List<BankTransactionEntry>(_transactions),
                Contacts = new List<PhoneNpcContact>(_contacts),
                NextMessageId = _nextMessageId,
                NextTransactionId = _nextTransactionId,
                HasReceivedWelcomeMessage = _hasReceivedWelcomeMessage
            };
        }

        public bool UpsertContact(PhoneNpcContact contact)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return false;
            }

            for (int i = 0; i < _contacts.Count; i++)
            {
                if (string.Equals(_contacts[i].Id, contact.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _contacts[i] = contact;
                    return true;
                }
            }

            if (_contacts.Count >= MaxContacts)
            {
                _contacts.RemoveAt(_contacts.Count - 1);
            }

            _contacts.Insert(0, contact);
            return true;
        }

        public bool HasUnreadMessageFromContact(string contactId)
        {
            if (string.IsNullOrWhiteSpace(contactId))
            {
                return false;
            }

            for (int i = 0; i < _messages.Count; i++)
            {
                PhoneMessage msg = _messages[i];
                if (msg != null &&
                    !msg.IsRead &&
                    string.Equals(msg.ContactId, contactId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public PhoneNpcContact FindContact(string contactId)
        {
            if (string.IsNullOrWhiteSpace(contactId))
            {
                return null;
            }

            for (int i = 0; i < _contacts.Count; i++)
            {
                if (string.Equals(_contacts[i].Id, contactId, StringComparison.OrdinalIgnoreCase))
                {
                    return _contacts[i];
                }
            }

            return null;
        }

        public bool RemoveSelectedContact()
        {
            if (_currentScreen != PhoneScreen.ContactsList ||
                _contactsSelectedIndex < 0 ||
                _contactsSelectedIndex >= _contacts.Count)
            {
                return false;
            }

            _contacts.RemoveAt(_contactsSelectedIndex);
            if (_contacts.Count == 0)
            {
                _contactsSelectedIndex = 0;
                _contactsScrollOffset = 0;
            }
            else
            {
                _contactsSelectedIndex = Math.Min(_contactsSelectedIndex, _contacts.Count - 1);
                EnsureContactsScrollInBounds();
            }

            return true;
        }

        public bool StartCall(string contactId, long nowMs)
        {
            PhoneNpcContact contact = FindContact(contactId);
            if (contact == null)
            {
                return false;
            }

            _activeCallContactId = contact.Id;
            _activeCallPhase = PhoneCallPhase.Ringing;
            _activeCallStartedMs = nowMs;
            _activeCallConnectedMs = 0;
            _activeCallActionIndex = 0;
            _activeCallLastPlayerLine = string.Empty;
            _activeCallLastNpcLine = string.Empty;
            _activeCallWaitingAi = false;
            _activeCallMeetRequested = false;
            _isTypingInput = false;
            _inputBuffer = string.Empty;
            _currentScreen = PhoneScreen.ActiveCall;
            return true;
        }

        public void SetCallConnected(long nowMs, string greetingLine)
        {
            if (_activeCallPhase != PhoneCallPhase.Ringing)
            {
                return;
            }

            _activeCallPhase = PhoneCallPhase.Connected;
            _activeCallConnectedMs = nowMs;
            _activeCallActionIndex = 0;
            _activeCallLastNpcLine = string.IsNullOrWhiteSpace(greetingLine)
                ? "Halo, ada apa nih?"
                : greetingLine.Trim();
            _activeCallWaitingAi = false;
        }

        public void SetCallBusy(string reasonLine)
        {
            _activeCallPhase = PhoneCallPhase.Busy;
            _activeCallLastNpcLine = string.IsNullOrWhiteSpace(reasonLine)
                ? "Nomor yang kamu hubungi sedang sibuk."
                : reasonLine.Trim();
            _activeCallWaitingAi = false;
            _isTypingInput = false;
            _inputBuffer = string.Empty;
        }

        public void SetCallWaitingAi(bool waiting, string playerLine = null)
        {
            _activeCallWaitingAi = waiting;
            if (!string.IsNullOrWhiteSpace(playerLine))
            {
                _activeCallLastPlayerLine = playerLine.Trim();
            }
        }

        public void SetCallDialogue(string playerLine, string npcLine)
        {
            if (!string.IsNullOrWhiteSpace(playerLine))
            {
                _activeCallLastPlayerLine = playerLine.Trim();
            }

            if (!string.IsNullOrWhiteSpace(npcLine))
            {
                _activeCallLastNpcLine = npcLine.Trim();
            }

            _activeCallWaitingAi = false;
        }

        public void MarkCallMeetRequested(string npcLine = null)
        {
            _activeCallMeetRequested = true;
            if (!string.IsNullOrWhiteSpace(npcLine))
            {
                _activeCallLastNpcLine = npcLine.Trim();
            }
        }

        public void EndCallAndReturnToContacts()
        {
            ResetCallAndInputState();
            _currentScreen = PhoneScreen.ContactsList;
            _contactsSelectedIndex = EvoVMath.ClampInt(_contactsSelectedIndex, 0, Math.Max(0, _contacts.Count - 1));
            EnsureContactsScrollInBounds();
        }

        public bool TryStartSmsFromCurrentScreen()
        {
            if (!_isOpen || _isTypingInput)
            {
                return false;
            }

            if (_currentScreen == PhoneScreen.ContactsList)
            {
                if (_contactsSelectedIndex >= 0 && _contactsSelectedIndex < _contacts.Count)
                {
                    StartSmsCompose(_contacts[_contactsSelectedIndex].Id, PhoneScreen.ContactsList);
                    return true;
                }

                return false;
            }

            if (_currentScreen == PhoneScreen.MessageDetail)
            {
                PhoneMessage open = GetOpenMessage();
                PhoneNpcContact contact = FindContactForMessage(open);
                if (contact != null)
                {
                    StartSmsCompose(contact.Id, PhoneScreen.MessageDetail);
                    return true;
                }
            }

            return false;
        }

        public bool StartSmsCompose(string contactId, PhoneScreen returnScreen)
        {
            PhoneNpcContact contact = FindContact(contactId);
            if (contact == null)
            {
                return false;
            }

            _smsComposeContactId = contact.Id;
            _smsComposeReturnScreen = returnScreen;
            _inputBuffer = string.Empty;
            _isTypingInput = true;
            _currentScreen = PhoneScreen.SmsCompose;
            return true;
        }

        public void BeginCallChatTyping()
        {
            if (_currentScreen == PhoneScreen.ActiveCall && _activeCallPhase == PhoneCallPhase.Connected)
            {
                _isTypingInput = true;
                _inputBuffer = string.Empty;
            }
        }

        public void CancelTyping()
        {
            if (_currentScreen == PhoneScreen.MessageDetail)
            {
                if (!string.IsNullOrEmpty(_inputBuffer))
                {
                    _inputBuffer = string.Empty;
                    return;
                }

                _isTypingInput = false;
                _smsComposeContactId = string.Empty;
                _currentScreen = PhoneScreen.MessagesInbox;
                _openMessageId = -1;
                return;
            }

            _isTypingInput = false;
            _inputBuffer = string.Empty;
            if (_currentScreen == PhoneScreen.SmsCompose)
            {
                _currentScreen = _smsComposeReturnScreen;
                _smsComposeContactId = string.Empty;
            }
        }

        public void AppendInputChar(char ch)
        {
            if (!_isTypingInput || ch == '\0' || _inputBuffer.Length >= MaxInputLength)
            {
                return;
            }

            _inputBuffer += ch;
        }

        public void BackspaceInput()
        {
            if (!_isTypingInput || _inputBuffer.Length == 0)
            {
                return;
            }

            _inputBuffer = _inputBuffer.Substring(0, _inputBuffer.Length - 1);
        }

        public string CompleteTypingAndTakeText()
        {
            string text = (_inputBuffer ?? string.Empty).Trim();
            _inputBuffer = string.Empty;
            if (_currentScreen == PhoneScreen.MessageDetail)
            {
                // Stay in inline reply mode inside the chat thread for smooth multi-message chat
                return text;
            }

            _isTypingInput = false;
            if (_currentScreen == PhoneScreen.SmsCompose)
            {
                _currentScreen = _smsComposeReturnScreen;
                _smsComposeContactId = string.Empty;
            }

            return text;
        }

        public PhoneNpcContact FindContactForMessage(PhoneMessage msg)
        {
            if (msg == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(msg.ContactId))
            {
                PhoneNpcContact byId = FindContact(msg.ContactId);
                if (byId != null)
                {
                    return byId;
                }
            }

            if (string.IsNullOrWhiteSpace(msg.Sender))
            {
                return null;
            }

            string sender = msg.Sender.Trim();
            const string outgoingPrefix = "Kamu -> ";
            if (sender.StartsWith(outgoingPrefix, StringComparison.OrdinalIgnoreCase))
            {
                sender = sender.Substring(outgoingPrefix.Length).Trim();
            }

            for (int i = 0; i < _contacts.Count; i++)
            {
                if (string.Equals(_contacts[i].Name, sender, StringComparison.OrdinalIgnoreCase))
                {
                    return _contacts[i];
                }
            }

            return null;
        }

        public PhoneMessage GetLatestMessageForContact(string contactId)
        {
            PhoneNpcContact contact = FindContact(contactId);
            if (contact == null)
            {
                return null;
            }

            for (int i = 0; i < _messages.Count; i++)
            {
                PhoneMessage msg = _messages[i];
                if (string.Equals(msg.ContactId, contact.Id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(msg.Sender, contact.Name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(msg.Sender, "Kamu -> " + contact.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return msg;
                }
            }

            return null;
        }

        /// <summary>
        /// Deterministic pure-C# evaluator for whether an NPC answers an incoming phone call
        /// based on relationship trust, mood, in-game hour, and a 0..99 roll.
        /// </summary>
        public static bool EvaluateCallAnswer(int trustScore, int mood, int hourOfDay, int roll0To99, out string busyReason)
        {
            int safeRoll = EvoVMath.ClampInt(roll0To99, 0, 99);
            int safeHour = ((hourOfDay % 24) + 24) % 24;

            if (trustScore <= -20)
            {
                busyReason = "Maaf, saya lagi tidak mau bicara sama kamu.";
                return false;
            }

            // Mood 3 = Afraid, 4 = Hostile
            if ((mood == 3 || mood == 4) && safeRoll < 80)
            {
                busyReason = "Lagi tidak sempat angkat telepon sekarang.";
                return false;
            }

            // Late night (00:00 - 04:59) unless very high trust
            if (safeHour >= 0 && safeHour < 5 && trustScore < 40 && safeRoll < 75)
            {
                busyReason = "Sudah larut malam, telepon lagi besok ya.";
                return false;
            }

            // Low familiarity: occasional missed call
            if (trustScore < 10 && safeRoll < 30)
            {
                busyReason = "Nomor yang kamu tuju sedang tidak bisa dihubungi.";
                return false;
            }

            busyReason = string.Empty;
            return true;
        }

        private void ResetCallAndInputState()
        {
            _activeCallContactId = string.Empty;
            _activeCallPhase = PhoneCallPhase.Idle;
            _activeCallStartedMs = 0;
            _activeCallConnectedMs = 0;
            _activeCallActionIndex = 0;
            _activeCallLastPlayerLine = string.Empty;
            _activeCallLastNpcLine = string.Empty;
            _activeCallWaitingAi = false;
            _activeCallMeetRequested = false;
            _isTypingInput = false;
            _inputBuffer = string.Empty;
            _smsComposeContactId = string.Empty;
            _smsComposeReturnScreen = PhoneScreen.ContactsList;
        }

        private void EnsureContactsScrollInBounds()
        {
            if (_contactsSelectedIndex < _contactsScrollOffset)
            {
                _contactsScrollOffset = _contactsSelectedIndex;
            }
            else if (_contactsSelectedIndex >= _contactsScrollOffset + ContactsVisibleRows)
            {
                _contactsScrollOffset = _contactsSelectedIndex - ContactsVisibleRows + 1;
            }

            int maxOffset = Math.Max(0, _contacts.Count - ContactsVisibleRows);
            _contactsScrollOffset = EvoVMath.ClampInt(_contactsScrollOffset, 0, maxOffset);
        }

        private PhoneActionResult OpenSelectedHomeApp()
        {
            switch ((PhoneAppId)_homeSelectedIndex)
            {
                case PhoneAppId.Messages:
                    _currentScreen = PhoneScreen.MessagesInbox;
                    _messagesSelectedIndex = EvoVMath.ClampInt(_messagesSelectedIndex, 0, Math.Max(0, GetMessageThreads().Count - 1));
                    EnsureMessageScrollInBounds();
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneAppId.Bank:
                    _currentScreen = PhoneScreen.Bank;
                    _bankScrollOffset = 0;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneAppId.Settings:
                    _currentScreen = PhoneScreen.Settings;
                    _settingsSelectedIndex = 0;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneAppId.Property:
                    _currentScreen = PhoneScreen.PropertyList;
                    IReadOnlyList<InteriorSpec> managed = InteriorCatalog.GetManagedProperties();
                    _propertySelectedIndex = EvoVMath.ClampInt(_propertySelectedIndex, 0, Math.Max(0, managed.Count - 1));
                    EnsurePropertyScrollInBounds(managed.Count);
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneAppId.Contacts:
                    _currentScreen = PhoneScreen.ContactsList;
                    _contactsSelectedIndex = EvoVMath.ClampInt(_contactsSelectedIndex, 0, Math.Max(0, _contacts.Count - 1));
                    EnsureContactsScrollInBounds();
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                default:
                    return PhoneActionResult.None;
            }
        }

        private PhoneActionResult OpenSelectedProperty()
        {
            IReadOnlyList<InteriorSpec> managed = GetOrderedProperties();
            if (managed.Count == 0 || _propertySelectedIndex < 0 || _propertySelectedIndex >= managed.Count)
            {
                return PhoneActionResult.None;
            }

            _openPropertyId = managed[_propertySelectedIndex].Id;
            _propertyDetailActionIndex = 0;
            _currentScreen = PhoneScreen.PropertyDetail;
            return new PhoneActionResult(PhoneActionKind.UiClick);
        }

        private PhoneActionResult ActivatePropertyDetailAction()
        {
            if (string.IsNullOrWhiteSpace(_openPropertyId))
            {
                return PhoneActionResult.None;
            }

            IReadOnlyList<PhoneActionKind> actions = GetAvailablePropertyDetailActions();
            if (actions.Count == 0)
            {
                return PhoneActionResult.None;
            }

            int idx = EvoVMath.ClampInt(_propertyDetailActionIndex, 0, actions.Count - 1);
            _propertyDetailActionIndex = idx;
            return new PhoneActionResult(actions[idx], propertyId: _openPropertyId);
        }

        private void EnsurePropertyScrollInBounds(int totalCount)
        {
            if (_propertySelectedIndex < _propertyScrollOffset)
            {
                _propertyScrollOffset = _propertySelectedIndex;
            }
            else if (_propertySelectedIndex >= _propertyScrollOffset + PropertyVisibleRows)
            {
                _propertyScrollOffset = _propertySelectedIndex - PropertyVisibleRows + 1;
            }

            int maxScroll = Math.Max(0, totalCount - PropertyVisibleRows);
            _propertyScrollOffset = EvoVMath.ClampInt(_propertyScrollOffset, 0, maxScroll);
        }

        private PhoneActionResult OpenSelectedMessage()
        {
            IReadOnlyList<PhoneMessageThread> threads = GetMessageThreads();
            if (threads.Count == 0 || _messagesSelectedIndex < 0 || _messagesSelectedIndex >= threads.Count)
            {
                return PhoneActionResult.None;
            }

            PhoneMessageThread selectedThread = threads[_messagesSelectedIndex];
            PhoneMessage selected = selectedThread.LatestMessage;
            if (selected == null)
            {
                return PhoneActionResult.None;
            }

            bool changed = false;
            for (int i = 0; i < _messages.Count; i++)
            {
                PhoneMessage candidate = _messages[i];
                if (candidate != null &&
                    !candidate.IsRead &&
                    string.Equals(GetMessageThreadKey(candidate), selectedThread.ThreadKey, StringComparison.Ordinal))
                {
                    candidate.IsRead = true;
                    changed = true;
                }
            }

            _openMessageId = selected.Id;
            _currentScreen = PhoneScreen.MessageDetail;

            PhoneNpcContact linkedContact = FindContactForMessage(selected);
            if (linkedContact != null)
            {
                _smsComposeContactId = linkedContact.Id;
                _inputBuffer = string.Empty;
                _isTypingInput = true;
            }
            else
            {
                _smsComposeContactId = string.Empty;
                _inputBuffer = string.Empty;
                _isTypingInput = false;
            }

            return new PhoneActionResult(PhoneActionKind.UiClick, dataChanged: changed);
        }

        private PhoneActionResult ToggleSelectedSetting()
        {
            switch (_settingsSelectedIndex)
            {
                case 0:
                    _settings.SilentMode = !_settings.SilentMode;
                    return new PhoneActionResult(PhoneActionKind.UiClick, dataChanged: true);

                case 1:
                    _settings.AirplaneMode = !_settings.AirplaneMode;
                    if (_settings.AirplaneMode)
                    {
                        _activeBanner = null;
                    }
                    return new PhoneActionResult(PhoneActionKind.UiClick, dataChanged: true);

                case 2:
                    int nextWallpaper = ((int)_settings.Wallpaper + 1) % 4;
                    _settings.Wallpaper = (PhoneWallpaperId)nextWallpaper;
                    return new PhoneActionResult(PhoneActionKind.UiClick, dataChanged: true);

                case 3:
                    int nextTone = ((int)_settings.Tone + 1) % 3;
                    _settings.Tone = (PhoneToneId)nextTone;
                    return new PhoneActionResult(PhoneActionKind.PlayTonePreview, dataChanged: true, previewTone: _settings.Tone);

                default:
                    return PhoneActionResult.None;
            }
        }

        private void EnsureMessageScrollInBounds()
        {
            int threadCount = GetMessageThreads().Count;
            if (_messagesSelectedIndex < _messagesScrollOffset)
            {
                _messagesScrollOffset = _messagesSelectedIndex;
            }
            else if (_messagesSelectedIndex >= _messagesScrollOffset + MessagesVisibleRows)
            {
                _messagesScrollOffset = _messagesSelectedIndex - MessagesVisibleRows + 1;
            }

            int maxScroll = Math.Max(0, threadCount - MessagesVisibleRows);
            _messagesScrollOffset = EvoVMath.ClampInt(_messagesScrollOffset, 0, maxScroll);
        }
    }
}
