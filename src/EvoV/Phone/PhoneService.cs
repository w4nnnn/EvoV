using System;

namespace EvoV.Phone
{
    /// <summary>
    /// Lightweight facade exposing EvoV smartphone messaging and transaction logging
    /// to other modules without coupling them to GTA UI or rendering.
    /// </summary>
    public sealed class PhoneService
    {
        private readonly PhoneState _state;
        private readonly Func<string> _clockProvider;
        private readonly Func<long> _nowMsProvider;
        private readonly Action _onDirty;
        private readonly Action<PhoneToneId> _onPlayTone;
        private readonly Func<bool> _hasPhoneProvider;

        public PhoneService(
            PhoneState state,
            Func<string> clockProvider = null,
            Func<long> nowMsProvider = null,
            Action onDirty = null,
            Action<PhoneToneId> onPlayTone = null,
            Func<bool> hasPhoneProvider = null)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _clockProvider = clockProvider ?? (() => "--:--");
            _nowMsProvider = nowMsProvider ?? (() => 0L);
            _onDirty = onDirty;
            _onPlayTone = onPlayTone;
            _hasPhoneProvider = hasPhoneProvider ?? (() => true);
        }

        public PhoneState State => _state;

        public bool HasPhone => _hasPhoneProvider();

        public System.Collections.Generic.IReadOnlyList<PhoneNpcContact> Contacts => _state.Contacts;

        public void PushMessage(
            string sender,
            string body,
            bool hasWaypoint = false,
            float waypointX = 0f,
            float waypointY = 0f,
            string waypointLabel = null,
            string contactId = null,
            bool suppressNotification = false)
        {
            bool hasPhone = _hasPhoneProvider();
            bool effectiveSuppress = suppressNotification || !hasPhone;
            string timestamp = _clockProvider();
            long nowMs = _nowMsProvider();
            bool shouldPlaySound = _state.PushMessage(
                sender,
                body,
                timestamp,
                nowMs,
                hasWaypoint,
                waypointX,
                waypointY,
                waypointLabel,
                contactId,
                effectiveSuppress);

            _onDirty?.Invoke();

            if (shouldPlaySound && hasPhone)
            {
                _onPlayTone?.Invoke(_state.Settings.Tone);
            }
        }

        public void RecordTransaction(string title, int delta, bool isBankAccount = false)
        {
            if (delta == 0)
            {
                return;
            }

            _state.RecordTransaction(title, delta, isBankAccount, _clockProvider());
            _onDirty?.Invoke();
        }

        public bool UpsertNpcContact(PhoneNpcContact contact)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return false;
            }

            bool saved = _state.UpsertContact(contact);
            if (saved)
            {
                _onDirty?.Invoke();
            }

            return saved;
        }

        public PhoneNpcContact FindNpcContact(string contactId)
        {
            return _state.FindContact(contactId);
        }
    }
}
