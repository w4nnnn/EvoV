using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Interiors;

namespace EvoV.Phone
{
    public sealed partial class PhoneState
    {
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

            if (_currentScreen == PhoneScreen.ContactsList || _currentScreen == PhoneScreen.ContactDetail)
            {
                if (_contactsSelectedIndex >= 0 && _contactsSelectedIndex < _contacts.Count)
                {
                    StartSmsCompose(_contacts[_contactsSelectedIndex].Id, _currentScreen);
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

    }
}
