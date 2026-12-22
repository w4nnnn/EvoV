using EvoV.Diagnostics;
using EvoV.Phone;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile sidecar store (<c>characters/&lt;profileId&gt;.phone.json</c>) persisting
    /// smartphone messages, transaction history, and user settings. Safely ignored by <see cref="ProfileStore"/>.
    /// </summary>
    public sealed class PhoneStore
    {
        private readonly ProfileSidecarStore<PhoneSaveData> _inner;

        public PhoneStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<PhoneSaveData>(
                profilesDir, ".phone.json", "PhoneStore", logger);
        }

        public string GetPath(string profileId) => _inner.GetPath(profileId);

        public PhoneSaveData Load(string profileId) => _inner.Load(profileId);

        public void Save(string profileId, PhoneSaveData data) => _inner.Save(profileId, data);

        public bool Delete(string profileId) => _inner.Delete(profileId);
    }
}
