using System;
using System.Collections.Generic;
using EvoV.Core;

namespace EvoV.Phone
{
    /// <summary>
    /// Inbox messaging operations (receiving, opening, deleting, welcome message, scroll bounds)
    /// split out of <see cref="PhoneState"/> by responsibility.
    /// </summary>
    public sealed partial class PhoneState
    {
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
