using EvoV.Diagnostics;
using EvoV.Fishing;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile sidecar store (<c>characters/&lt;profileId&gt;.fishing.json</c>) persisting
    /// fishing catch statistics and earnings. Safely ignored by <see cref="ProfileStore"/>.
    /// </summary>
    public sealed class FishingStatsStore
    {
        private readonly ProfileSidecarStore<FishingPersistenceData> _inner;

        public FishingStatsStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<FishingPersistenceData>(
                profilesDir, ".fishing.json", "FishingStatsStore", logger);
        }

        public string GetPath(string profileId) => _inner.GetPath(profileId);

        public FishingPersistenceData Load(string profileId) => _inner.Load(profileId);

        public void Save(string profileId, FishingPersistenceData data) => _inner.Save(profileId, data);

        public bool Delete(string profileId) => _inner.Delete(profileId);
    }
}
