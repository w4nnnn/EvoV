using EvoV.Banking;
using EvoV.Diagnostics;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile sidecar store (<c>characters/&lt;profileId&gt;.banking.json</c>) persisting
    /// active money-laundering batches and intro SMS state for that character.
    /// </summary>
    public sealed class BankingStore
    {
        private readonly ProfileSidecarStore<BankingProfileData> _inner;

        public BankingStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<BankingProfileData>(
                profilesDir, ".banking.json", "BankingStore", logger, deleteBackupFile: true);
        }

        public string GetPath(string profileId) => _inner.GetPath(profileId);

        public BankingProfileData Load(string profileId) => _inner.Load(profileId);

        public void Save(string profileId, BankingProfileData data) => _inner.Save(profileId, data);

        public void Delete(string profileId) => _inner.Delete(profileId);
    }
}
