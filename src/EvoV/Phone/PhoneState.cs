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
        public const int HomeAppCount = 4;
        public const int HomeGridColumns = 3;
        public const int SettingsRowCount = 4;
        public const int MessagesVisibleRows = 5;
        public const int BankVisibleRows = 6;
        public const int PropertyVisibleRows = 5;
        public const int PropertyDetailActionCount = 3;
        public const long SlideDurationMs = 200;
        public const long BannerDurationMs = 4200;

        private readonly List<PhoneMessage> _messages = new List<PhoneMessage>();
        private readonly List<BankTransactionEntry> _transactions = new List<BankTransactionEntry>();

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
        private PhoneIncomingBanner _activeBanner;

        public bool IsOpen => _isOpen;

        public PhoneScreen CurrentScreen => _currentScreen;

        public PhoneSettings Settings => _settings;

        public IReadOnlyList<PhoneMessage> Messages => _messages;

        public IReadOnlyList<BankTransactionEntry> Transactions => _transactions;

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

        public bool HasReceivedWelcomeMessage => _hasReceivedWelcomeMessage;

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
                    if (_messages.Count > 0)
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
                    _propertyDetailActionIndex = (_propertyDetailActionIndex + PropertyDetailActionCount - 1) % PropertyDetailActionCount;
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
                    if (_messages.Count > 0)
                    {
                        _messagesSelectedIndex = Math.Min(_messages.Count - 1, _messagesSelectedIndex + 1);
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
                    _propertyDetailActionIndex = (_propertyDetailActionIndex + 1) % PropertyDetailActionCount;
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
                    PhoneMessage msg = GetOpenMessage();
                    if (msg != null && msg.HasWaypoint)
                    {
                        return new PhoneActionResult(
                            PhoneActionKind.SetWaypoint,
                            dataChanged: false,
                            waypointX: msg.WaypointX,
                            waypointY: msg.WaypointY,
                            waypointLabel: msg.WaypointLabel);
                    }
                    return PhoneActionResult.None;

                case PhoneScreen.Settings:
                    return ToggleSelectedSetting();

                case PhoneScreen.PropertyList:
                    return OpenSelectedProperty();

                case PhoneScreen.PropertyDetail:
                    return ActivatePropertyDetailAction();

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

            switch (_currentScreen)
            {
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

            int removeIndex = -1;
            if (_currentScreen == PhoneScreen.MessageDetail)
            {
                for (int i = 0; i < _messages.Count; i++)
                {
                    if (_messages[i].Id == _openMessageId)
                    {
                        removeIndex = i;
                        break;
                    }
                }
            }
            else if (_currentScreen == PhoneScreen.MessagesInbox &&
                     _messagesSelectedIndex >= 0 &&
                     _messagesSelectedIndex < _messages.Count)
            {
                removeIndex = _messagesSelectedIndex;
            }

            if (removeIndex < 0)
            {
                return false;
            }

            _messages.RemoveAt(removeIndex);
            if (_currentScreen == PhoneScreen.MessageDetail)
            {
                _currentScreen = PhoneScreen.MessagesInbox;
                _openMessageId = -1;
            }

            if (_messages.Count == 0)
            {
                _messagesSelectedIndex = 0;
                _messagesScrollOffset = 0;
            }
            else
            {
                _messagesSelectedIndex = EvoVMath.ClampInt(_messagesSelectedIndex, 0, _messages.Count - 1);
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
            string waypointLabel = null)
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
                IsRead = false,
                HasWaypoint = hasWaypoint,
                WaypointX = waypointX,
                WaypointY = waypointY,
                WaypointLabel = waypointLabel ?? string.Empty
            };

            _messages.Insert(0, message);
            while (_messages.Count > MaxMessages)
            {
                _messages.RemoveAt(_messages.Count - 1);
            }

            if (_currentScreen == PhoneScreen.MessagesInbox && _messages.Count > 1)
            {
                _messagesSelectedIndex = Math.Min(_messages.Count - 1, _messagesSelectedIndex + 1);
                EnsureMessageScrollInBounds();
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
            if (delta == 0)
            {
                return;
            }

            var entry = new BankTransactionEntry
            {
                Id = _nextTransactionId++,
                Title = string.IsNullOrWhiteSpace(title) ? (delta > 0 ? "Pemasukan" : "Pengeluaran") : title.Trim(),
                Delta = delta,
                IsBankAccount = isBankAccount,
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
                    if (tx == null)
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
                    _messagesSelectedIndex = EvoVMath.ClampInt(_messagesSelectedIndex, 0, Math.Max(0, _messages.Count - 1));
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

                default:
                    return PhoneActionResult.None;
            }
        }

        private PhoneActionResult OpenSelectedProperty()
        {
            IReadOnlyList<InteriorSpec> managed = InteriorCatalog.GetManagedProperties();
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

            switch (_propertyDetailActionIndex)
            {
                case 0:
                    return new PhoneActionResult(PhoneActionKind.PropertyViewOrWaypoint, propertyId: _openPropertyId);
                case 1:
                    return new PhoneActionResult(PhoneActionKind.PropertyRentOrExtend, propertyId: _openPropertyId);
                case 2:
                    return new PhoneActionResult(PhoneActionKind.PropertyBuy, propertyId: _openPropertyId);
                default:
                    return PhoneActionResult.None;
            }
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
            if (_messages.Count == 0 || _messagesSelectedIndex < 0 || _messagesSelectedIndex >= _messages.Count)
            {
                return PhoneActionResult.None;
            }

            PhoneMessage selected = _messages[_messagesSelectedIndex];
            bool changed = !selected.IsRead;
            selected.IsRead = true;
            _openMessageId = selected.Id;
            _currentScreen = PhoneScreen.MessageDetail;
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
            if (_messagesSelectedIndex < _messagesScrollOffset)
            {
                _messagesScrollOffset = _messagesSelectedIndex;
            }
            else if (_messagesSelectedIndex >= _messagesScrollOffset + MessagesVisibleRows)
            {
                _messagesScrollOffset = _messagesSelectedIndex - MessagesVisibleRows + 1;
            }

            int maxScroll = Math.Max(0, _messages.Count - MessagesVisibleRows);
            _messagesScrollOffset = EvoVMath.ClampInt(_messagesScrollOffset, 0, maxScroll);
        }
    }
}
