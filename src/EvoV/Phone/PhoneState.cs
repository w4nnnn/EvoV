using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Gangs;
using EvoV.Interiors;
using EvoV.Shops;

namespace EvoV.Phone
{
    /// <summary>
    /// Pure-C# state machine for the EvoV smartphone MVP (Home, Messages, Bank, Settings, Dynasty 8).
    /// Completely decoupled from GTA natives and rendering for deterministic unit testing.
    /// </summary>
    public sealed partial class PhoneState
    {
        public const int MaxMessages = 50;
        public const int MaxTransactions = 30;
        public const int MaxContacts = 24;
        public const int HomeAppCount = 7;
        public const int HomeGridColumns = 3;
        public const int SettingsRowCount = 4;
        public const int MessagesVisibleRows = 6;
        public const int BankVisibleRows = 6;
        public const int PropertyVisibleRows = 5;
        public const int BusinessVisibleRows = 4;
        public const int RetailPortalVisibleRows = 4;
        public const int ContactsVisibleRows = 5;
        public const int GangsVisibleRows = 5;
        public const int PropertyDetailActionCount = 3;
        public const int ContactDetailActionCount = 2;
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
        private int _contactDetailActionIndex;
        private int _bankScrollOffset;
        private int _settingsSelectedIndex;
        private int _propertyTabIndex;
        private int _propertySelectedIndex;
        private int _propertyScrollOffset;
        private int _businessSelectedIndex;
        private int _businessScrollOffset;
        private int _retailPortalSelectedIndex;
        private int _retailPortalScrollOffset;
        private int _gangsTabIndex;
        private int _gangsSelectedIndex;
        private int _gangsScrollOffset;
        private int _gangsMapZoneIndex;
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

        public bool IsLandscapeBrowserScreen => false;

        public PhoneSettings Settings => _settings;

        public IReadOnlyList<PhoneMessage> Messages => _messages;

        public IReadOnlyList<BankTransactionEntry> Transactions => _transactions;

        public IReadOnlyList<PhoneNpcContact> Contacts => _contacts;

        public int ContactsSelectedIndex => _contactsSelectedIndex;

        public int ContactsScrollOffset => _contactsScrollOffset;

        public int ContactDetailActionIndex => _contactDetailActionIndex;

        public int HomeSelectedIndex => _homeSelectedIndex;

        public int MessagesSelectedIndex => _messagesSelectedIndex;

        public int MessagesScrollOffset => _messagesScrollOffset;

        public int OpenMessageId => _openMessageId;

        public int BankScrollOffset => _bankScrollOffset;

        public int SettingsSelectedIndex => _settingsSelectedIndex;

        public int PropertyTabIndex => _propertyTabIndex;

        public int PropertySelectedIndex => _propertySelectedIndex;

        public int PropertyScrollOffset => _propertyScrollOffset;

        public int BusinessSelectedIndex => _businessSelectedIndex;

        public int BusinessScrollOffset => _businessScrollOffset;

        public int RetailPortalSelectedIndex => _retailPortalSelectedIndex;

        public int RetailPortalScrollOffset => _retailPortalScrollOffset;

        public int GangsTabIndex => _gangsTabIndex;

        public int GangsSelectedIndex => _gangsSelectedIndex;

        public int GangsScrollOffset => _gangsScrollOffset;

        public int GangsMapZoneIndex => _gangsMapZoneIndex;

        public Func<GangService> GangServiceProvider { get; set; }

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

        public Func<string, ShopBusinessStatus> BusinessStatusResolver { get; set; }

        public IReadOnlyList<ShopBusinessSpec> GetManagedBusinesses(ShopBusinessService businessService = null)
        {
            IReadOnlyList<ShopBusinessSpec> ordered = GetOrderedBusinesses(businessService);
            Func<string, ShopBusinessStatus> resolver = businessService != null
                ? (Func<string, ShopBusinessStatus>)businessService.GetStatus
                : BusinessStatusResolver;

            var managed = new List<ShopBusinessSpec>();
            if (resolver == null)
            {
                return managed;
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                ShopBusinessStatus status = resolver(ordered[i].StoreId);
                if (status == ShopBusinessStatus.Owned || status == ShopBusinessStatus.Leased)
                {
                    managed.Add(ordered[i]);
                }
            }

            return managed;
        }

        public IReadOnlyList<ShopBusinessSpec> GetOrderedBusinesses(ShopBusinessService businessService = null)
        {
            IReadOnlyList<ShopBusinessSpec> raw = ShopBusinessCatalog.All;
            if (raw.Count <= 1)
            {
                return raw;
            }

            Func<string, ShopBusinessStatus> resolver = businessService != null
                ? (Func<string, ShopBusinessStatus>)businessService.GetStatus
                : BusinessStatusResolver;
            if (resolver == null)
            {
                return raw;
            }

            var ordered = new List<ShopBusinessSpec>(raw.Count);
            for (int rank = 0; rank <= 2; rank++)
            {
                for (int i = 0; i < raw.Count; i++)
                {
                    ShopBusinessSpec spec = raw[i];
                    ShopBusinessStatus st = resolver(spec.StoreId);
                    int r = st == ShopBusinessStatus.Owned ? 0 : (st == ShopBusinessStatus.Leased ? 1 : 2);
                    if (r == rank)
                    {
                        ordered.Add(spec);
                    }
                }
            }

            return ordered;
        }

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
                    _homeSelectedIndex = ComputeHomeLayoutMove(_homeSelectedIndex, dRow: -1, dCol: 0);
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
                    if (_propertyTabIndex == 1)
                    {
                        IReadOnlyList<ShopBusinessSpec> bizUp = GetOrderedBusinesses();
                        if (bizUp.Count > 0)
                        {
                            _businessSelectedIndex = Math.Max(0, _businessSelectedIndex - 1);
                            EnsureBusinessScrollInBounds(bizUp.Count);
                        }
                    }
                    else
                    {
                        IReadOnlyList<InteriorSpec> propsUp = InteriorCatalog.GetManagedProperties();
                        if (propsUp.Count > 0)
                        {
                            _propertySelectedIndex = Math.Max(0, _propertySelectedIndex - 1);
                            EnsurePropertyScrollInBounds(propsUp.Count);
                        }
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

                case PhoneScreen.ContactDetail:
                    _contactDetailActionIndex = (_contactDetailActionIndex + ContactDetailActionCount - 1) % ContactDetailActionCount;
                    break;

                case PhoneScreen.RetailPortal:
                    IReadOnlyList<ShopBusinessSpec> portalUp = GetManagedBusinesses();
                    if (portalUp.Count > 0)
                    {
                        _retailPortalSelectedIndex = Math.Max(0, _retailPortalSelectedIndex - 1);
                        EnsureRetailPortalScrollInBounds(portalUp.Count);
                    }
                    break;

                case PhoneScreen.GangsHub:
                    if (_gangsTabIndex == 1 && GangServiceProvider?.Invoke()?.HasGang == true)
                    {
                        int zCountUp = GangServiceProvider().GetAllZoneDefinitions().Count;
                        if (zCountUp > 0)
                        {
                            _gangsMapZoneIndex = (_gangsMapZoneIndex + zCountUp - 1) % zCountUp;
                        }
                    }
                    else
                    {
                        int gangsUpCount = GetGangsHubItemCount();
                        if (gangsUpCount > 0)
                        {
                            _gangsSelectedIndex = Math.Max(0, _gangsSelectedIndex - 1);
                            EnsureGangsScrollInBounds(gangsUpCount);
                        }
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
                    _homeSelectedIndex = ComputeHomeLayoutMove(_homeSelectedIndex, dRow: 1, dCol: 0);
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
                    if (_propertyTabIndex == 1)
                    {
                        IReadOnlyList<ShopBusinessSpec> bizDown = GetOrderedBusinesses();
                        if (bizDown.Count > 0)
                        {
                            _businessSelectedIndex = Math.Min(bizDown.Count - 1, _businessSelectedIndex + 1);
                            EnsureBusinessScrollInBounds(bizDown.Count);
                        }
                    }
                    else
                    {
                        IReadOnlyList<InteriorSpec> propsDown = InteriorCatalog.GetManagedProperties();
                        if (propsDown.Count > 0)
                        {
                            _propertySelectedIndex = Math.Min(propsDown.Count - 1, _propertySelectedIndex + 1);
                            EnsurePropertyScrollInBounds(propsDown.Count);
                        }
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

                case PhoneScreen.ContactDetail:
                    _contactDetailActionIndex = (_contactDetailActionIndex + 1) % ContactDetailActionCount;
                    break;

                case PhoneScreen.RetailPortal:
                    IReadOnlyList<ShopBusinessSpec> portalDown = GetManagedBusinesses();
                    if (portalDown.Count > 0)
                    {
                        _retailPortalSelectedIndex = Math.Min(portalDown.Count - 1, _retailPortalSelectedIndex + 1);
                        EnsureRetailPortalScrollInBounds(portalDown.Count);
                    }
                    break;

                case PhoneScreen.GangsHub:
                    if (_gangsTabIndex == 1 && GangServiceProvider?.Invoke()?.HasGang == true)
                    {
                        int zCountDown = GangServiceProvider().GetAllZoneDefinitions().Count;
                        if (zCountDown > 0)
                        {
                            _gangsMapZoneIndex = (_gangsMapZoneIndex + 1) % zCountDown;
                        }
                    }
                    else
                    {
                        int gangsDownCount = GetGangsHubItemCount();
                        if (gangsDownCount > 0)
                        {
                            _gangsSelectedIndex = Math.Min(gangsDownCount - 1, _gangsSelectedIndex + 1);
                            EnsureGangsScrollInBounds(gangsDownCount);
                        }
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
                _homeSelectedIndex = ComputeHomeLayoutMove(_homeSelectedIndex, dRow: 0, dCol: -1);
            }
            else if (_currentScreen == PhoneScreen.PropertyList)
            {
                _propertyTabIndex = _propertyTabIndex == 0 ? 1 : 0;
            }
            else if (_currentScreen == PhoneScreen.GangsHub && GangServiceProvider?.Invoke()?.HasGang == true)
            {
                _gangsTabIndex = _gangsTabIndex == 0 ? 1 : 0;
            }
            else if (_currentScreen == PhoneScreen.ContactDetail)
            {
                _contactDetailActionIndex = (_contactDetailActionIndex + ContactDetailActionCount - 1) % ContactDetailActionCount;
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
                _homeSelectedIndex = ComputeHomeLayoutMove(_homeSelectedIndex, dRow: 0, dCol: 1);
            }
            else if (_currentScreen == PhoneScreen.PropertyList)
            {
                _propertyTabIndex = _propertyTabIndex == 0 ? 1 : 0;
            }
            else if (_currentScreen == PhoneScreen.GangsHub && GangServiceProvider?.Invoke()?.HasGang == true)
            {
                _gangsTabIndex = _gangsTabIndex == 0 ? 1 : 0;
            }
            else if (_currentScreen == PhoneScreen.ContactDetail)
            {
                _contactDetailActionIndex = (_contactDetailActionIndex + 1) % ContactDetailActionCount;
            }
        }

        private static readonly int[][] HomeLayoutRows =
        {
            new[] { (int)PhoneAppId.Property, (int)PhoneAppId.RetailPortal, (int)PhoneAppId.Gangs },
            new[] { (int)PhoneAppId.Messages, (int)PhoneAppId.Contacts, (int)PhoneAppId.Bank, (int)PhoneAppId.Settings }
        };

        /// <summary>
        /// Computes the next focused app index across the 2-row Home layout:
        /// Row 0 = 3-app upper grid (Dynasty 8, EvoBiz, TurfNet),
        /// Row 1 = 4-app iOS bottom dock (Pesan, Kontak, Maze Bank, Pengaturan).
        /// </summary>
        public static int ComputeHomeLayoutMove(int currentIndex, int dRow, int dCol)
        {
            int curRow = 1;
            int curCol = 0;
            for (int r = 0; r < HomeLayoutRows.Length; r++)
            {
                for (int c = 0; c < HomeLayoutRows[r].Length; c++)
                {
                    if (HomeLayoutRows[r][c] == currentIndex)
                    {
                        curRow = r;
                        curCol = c;
                        break;
                    }
                }
            }

            if (dCol != 0)
            {
                int[] row = HomeLayoutRows[curRow];
                int nextCol = ((curCol + dCol) % row.Length + row.Length) % row.Length;
                return row[nextCol];
            }

            if (dRow != 0)
            {
                int nextRow = ((curRow + dRow) % HomeLayoutRows.Length + HomeLayoutRows.Length) % HomeLayoutRows.Length;
                int[] target = HomeLayoutRows[nextRow];
                int nextCol = Math.Min(curCol, target.Length - 1);
                return target[nextCol];
            }

            return currentIndex;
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

                case PhoneScreen.BrowserHome:
                    return OpenBrowserSite("dynasty8");

                case PhoneScreen.PropertyList:
                    return _propertyTabIndex == 1 ? ActivateSelectedBusiness() : OpenSelectedProperty();

                case PhoneScreen.PropertyDetail:
                    return ActivatePropertyDetailAction();

                case PhoneScreen.ContactsList:
                    if (_contactsSelectedIndex >= 0 && _contactsSelectedIndex < _contacts.Count)
                    {
                        _currentScreen = PhoneScreen.ContactDetail;
                        _contactDetailActionIndex = 0;
                        return new PhoneActionResult(PhoneActionKind.UiClick);
                    }
                    return PhoneActionResult.None;

                case PhoneScreen.ContactDetail:
                    if (_contactsSelectedIndex >= 0 && _contactsSelectedIndex < _contacts.Count)
                    {
                        PhoneNpcContact chosen = _contacts[_contactsSelectedIndex];
                        if (_contactDetailActionIndex == 0)
                        {
                            return new PhoneActionResult(PhoneActionKind.CallNpcContact, contactId: chosen.Id);
                        }

                        StartSmsCompose(chosen.Id, PhoneScreen.ContactDetail);
                        return new PhoneActionResult(PhoneActionKind.StartSmsCompose, contactId: chosen.Id);
                    }
                    return PhoneActionResult.None;

                case PhoneScreen.RetailPortal:
                    return ActivateSelectedRetailPortalStore();

                case PhoneScreen.GangsHub:
                    return ActivateSelectedGangsHubItem();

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

                case PhoneScreen.PropertyList:
                    _currentScreen = PhoneScreen.Home;
                    _openPropertyId = string.Empty;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneScreen.BrowserHome:
                    _currentScreen = PhoneScreen.Home;
                    _openPropertyId = string.Empty;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneScreen.ContactDetail:
                    _currentScreen = PhoneScreen.ContactsList;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneScreen.MessagesInbox:
                case PhoneScreen.Bank:
                case PhoneScreen.Settings:
                case PhoneScreen.ContactsList:
                case PhoneScreen.RetailPortal:
                case PhoneScreen.GangsHub:
                    _currentScreen = PhoneScreen.Home;
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                default:
                    Close(nowMs);
                    return new PhoneActionResult(PhoneActionKind.Closed);
            }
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
                    _openPropertyId = string.Empty;
                    int propCount = GetOrderedProperties().Count;
                    _propertySelectedIndex = EvoVMath.ClampInt(_propertySelectedIndex, 0, Math.Max(0, propCount - 1));
                    EnsurePropertyScrollInBounds(propCount);
                    int bizCount = GetOrderedBusinesses().Count;
                    _businessSelectedIndex = EvoVMath.ClampInt(_businessSelectedIndex, 0, Math.Max(0, bizCount - 1));
                    EnsureBusinessScrollInBounds(bizCount);
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneAppId.Contacts:
                    _currentScreen = PhoneScreen.ContactsList;
                    _contactsSelectedIndex = EvoVMath.ClampInt(_contactsSelectedIndex, 0, Math.Max(0, _contacts.Count - 1));
                    EnsureContactsScrollInBounds();
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneAppId.RetailPortal:
                    _currentScreen = PhoneScreen.RetailPortal;
                    IReadOnlyList<ShopBusinessSpec> managedBiz = GetManagedBusinesses();
                    _retailPortalSelectedIndex = EvoVMath.ClampInt(_retailPortalSelectedIndex, 0, Math.Max(0, managedBiz.Count - 1));
                    EnsureRetailPortalScrollInBounds(managedBiz.Count);
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                case PhoneAppId.Gangs:
                    _currentScreen = PhoneScreen.GangsHub;
                    int gangsCount = GetGangsHubItemCount();
                    _gangsSelectedIndex = EvoVMath.ClampInt(_gangsSelectedIndex, 0, Math.Max(0, gangsCount - 1));
                    EnsureGangsScrollInBounds(gangsCount);
                    return new PhoneActionResult(PhoneActionKind.UiClick);

                default:
                    return PhoneActionResult.None;
            }
        }

        private PhoneActionResult ActivateSelectedRetailPortalStore()
        {
            IReadOnlyList<ShopBusinessSpec> managed = GetManagedBusinesses();
            if (managed.Count == 0 || _retailPortalSelectedIndex < 0 || _retailPortalSelectedIndex >= managed.Count)
            {
                return PhoneActionResult.None;
            }

            ShopBusinessSpec spec = managed[_retailPortalSelectedIndex];
            return new PhoneActionResult(
                PhoneActionKind.OpenBusinessRemotePortal,
                dataChanged: false,
                propertyId: spec.StoreId);
        }

        private void EnsureRetailPortalScrollInBounds(int totalCount)
        {
            if (_retailPortalSelectedIndex < _retailPortalScrollOffset)
            {
                _retailPortalScrollOffset = _retailPortalSelectedIndex;
            }
            else if (_retailPortalSelectedIndex >= _retailPortalScrollOffset + RetailPortalVisibleRows)
            {
                _retailPortalScrollOffset = _retailPortalSelectedIndex - RetailPortalVisibleRows + 1;
            }

            int maxOffset = Math.Max(0, totalCount - RetailPortalVisibleRows);
            _retailPortalScrollOffset = EvoVMath.ClampInt(_retailPortalScrollOffset, 0, maxOffset);
        }

        private int GetGangsHubItemCount()
        {
            GangService gangService = GangServiceProvider?.Invoke();
            if (gangService == null)
            {
                return 0;
            }

            if (!gangService.HasGang)
            {
                return gangService.GetBuiltinFactions().Count + 1;
            }

            return 3 + gangService.GetAllZoneDefinitions().Count + 1;
        }

        private void EnsureGangsScrollInBounds(int totalCount)
        {
            if (_gangsSelectedIndex < _gangsScrollOffset)
            {
                _gangsScrollOffset = _gangsSelectedIndex;
            }
            else if (_gangsSelectedIndex >= _gangsScrollOffset + GangsVisibleRows)
            {
                _gangsScrollOffset = _gangsSelectedIndex - GangsVisibleRows + 1;
            }

            int maxOffset = Math.Max(0, totalCount - GangsVisibleRows);
            _gangsScrollOffset = EvoVMath.ClampInt(_gangsScrollOffset, 0, maxOffset);
        }

        private PhoneActionResult ActivateSelectedGangsHubItem()
        {
            GangService gangService = GangServiceProvider?.Invoke();
            if (gangService == null)
            {
                return PhoneActionResult.None;
            }

            if (!gangService.HasGang)
            {
                if (_gangsSelectedIndex == 0)
                {
                    _gangsSelectedIndex = 0;
                    _gangsScrollOffset = 0;
                    return new PhoneActionResult(PhoneActionKind.GangCreateCustom, propertyId: "EvoV Syndicate");
                }

                IReadOnlyList<GangDefinition> factions = gangService.GetBuiltinFactions();
                int idx = _gangsSelectedIndex - 1;
                if (idx >= 0 && idx < factions.Count)
                {
                    _gangsSelectedIndex = 0;
                    _gangsScrollOffset = 0;
                    return new PhoneActionResult(PhoneActionKind.GangJoinFaction, propertyId: factions[idx].Id);
                }

                return PhoneActionResult.None;
            }

            IReadOnlyList<TurfZoneDefinition> zones = gangService.GetAllZoneDefinitions();
            if (_gangsTabIndex == 1 && zones.Count > 0)
            {
                int mapIdx = EvoVMath.ClampInt(_gangsMapZoneIndex, 0, zones.Count - 1);
                return new PhoneActionResult(PhoneActionKind.GangUpgradeOrWaypointZone, propertyId: zones[mapIdx].ZoneId);
            }

            if (_gangsSelectedIndex == 0)
            {
                return new PhoneActionResult(PhoneActionKind.GangToggleIncomeMode);
            }

            if (_gangsSelectedIndex == 1)
            {
                return new PhoneActionResult(PhoneActionKind.GangCollectDirtyCash);
            }

            if (_gangsSelectedIndex == 2)
            {
                return new PhoneActionResult(PhoneActionKind.GangCallBackup);
            }

            int zoneIdx = _gangsSelectedIndex - 3;
            if (zoneIdx >= 0 && zoneIdx < zones.Count)
            {
                return new PhoneActionResult(PhoneActionKind.GangUpgradeOrWaypointZone, propertyId: zones[zoneIdx].ZoneId);
            }

            if (_gangsSelectedIndex == 3 + zones.Count)
            {
                _gangsSelectedIndex = 0;
                _gangsScrollOffset = 0;
                return new PhoneActionResult(PhoneActionKind.GangLeave);
            }

            return PhoneActionResult.None;
        }

        private PhoneActionResult ActivateSelectedBusiness()
        {
            IReadOnlyList<ShopBusinessSpec> businesses = GetOrderedBusinesses();
            if (businesses.Count == 0 || _businessSelectedIndex < 0 || _businessSelectedIndex >= businesses.Count)
            {
                return PhoneActionResult.None;
            }

            ShopBusinessSpec spec = businesses[_businessSelectedIndex];
            ShopLocation loc = null;
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                if (string.Equals(ShopCatalog.DefaultLocations[i].Id, spec.StoreId, StringComparison.OrdinalIgnoreCase))
                {
                    loc = ShopCatalog.DefaultLocations[i];
                    break;
                }
            }

            if (loc == null)
            {
                return PhoneActionResult.None;
            }

            return new PhoneActionResult(
                PhoneActionKind.SetWaypoint,
                dataChanged: false,
                waypointX: loc.CounterX,
                waypointY: loc.CounterY,
                waypointLabel: loc.Name + " (Datangi kasir untuk bisnis)");
        }

        private void EnsureBusinessScrollInBounds(int totalCount)
        {
            if (_businessSelectedIndex < _businessScrollOffset)
            {
                _businessScrollOffset = _businessSelectedIndex;
            }
            else if (_businessSelectedIndex >= _businessScrollOffset + BusinessVisibleRows)
            {
                _businessScrollOffset = _businessSelectedIndex - BusinessVisibleRows + 1;
            }

            int maxScroll = Math.Max(0, totalCount - BusinessVisibleRows);
            _businessScrollOffset = EvoVMath.ClampInt(_businessScrollOffset, 0, maxScroll);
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

        public PhoneActionResult OpenBrowserSite(string siteKey)
        {
            if (!_isOpen)
            {
                return PhoneActionResult.None;
            }

            if (string.Equals(siteKey, "dynasty8", StringComparison.OrdinalIgnoreCase))
            {
                _currentScreen = PhoneScreen.PropertyList;
                _openPropertyId = string.Empty;
                IReadOnlyList<InteriorSpec> managed = GetOrderedProperties();
                _propertySelectedIndex = EvoVMath.ClampInt(_propertySelectedIndex, 0, Math.Max(0, managed.Count - 1));
                EnsurePropertyScrollInBounds(managed.Count);
                IReadOnlyList<ShopBusinessSpec> businesses = GetOrderedBusinesses();
                _businessSelectedIndex = EvoVMath.ClampInt(_businessSelectedIndex, 0, Math.Max(0, businesses.Count - 1));
                EnsureBusinessScrollInBounds(businesses.Count);
                return new PhoneActionResult(PhoneActionKind.UiClick);
            }

            return PhoneActionResult.None;
        }

        public void OpenBrowserHome()
        {
            if (!_isOpen)
            {
                return;
            }

            _currentScreen = PhoneScreen.BrowserHome;
            _openPropertyId = string.Empty;
        }

        public void ExitBrowserToHome()
        {
            if (!_isOpen)
            {
                return;
            }

            _currentScreen = PhoneScreen.Home;
            _openPropertyId = string.Empty;
        }

        public void SetPropertyTab(int tabIndex)
        {
            if (!_isOpen)
            {
                return;
            }

            _propertyTabIndex = tabIndex == 1 ? 1 : 0;
        }

        public void SelectPropertyIndex(int index)
        {
            if (!_isOpen)
            {
                return;
            }

            IReadOnlyList<InteriorSpec> managed = GetOrderedProperties();
            if (managed.Count == 0)
            {
                return;
            }

            _propertySelectedIndex = EvoVMath.ClampInt(index, 0, managed.Count - 1);
            EnsurePropertyScrollInBounds(managed.Count);
        }

        public void SelectBusinessIndex(int index)
        {
            if (!_isOpen)
            {
                return;
            }

            IReadOnlyList<ShopBusinessSpec> businesses = GetOrderedBusinesses();
            if (businesses.Count == 0)
            {
                return;
            }

            _businessSelectedIndex = EvoVMath.ClampInt(index, 0, businesses.Count - 1);
            EnsureBusinessScrollInBounds(businesses.Count);
        }

        public PhoneActionResult ActivateBusinessByIndex(int index)
        {
            SelectBusinessIndex(index);
            return ActivateSelectedBusiness();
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
    }
}
