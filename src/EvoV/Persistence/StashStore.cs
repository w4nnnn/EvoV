using EvoV.Diagnostics;
using EvoV.Interiors;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile sidecar store (<c>characters/&lt;profileId&gt;.stashes.json</c>) persisting
    /// all safehouse/apartment stashes for that character. Safely ignored by <see cref="ProfileStore"/>.
    /// </summary>
    public sealed class StashStore
    {
        private readonly ProfileSidecarStore<ProfileStashesData> _inner;

        public StashStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<ProfileStashesData>(
                profilesDir, ".stashes.json", "StashStore", logger);
        }

        public string GetPath(string profileId) => _inner.GetPath(profileId);

        public ProfileStashesData Load(string profileId) => _inner.Load(profileId);

        public void Save(string profileId, ProfileStashesData data) => _inner.Save(profileId, data);

        public void Delete(string profileId) => _inner.Delete(profileId);
    }
}
