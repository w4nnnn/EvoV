using EvoV.Diagnostics;
using EvoV.Interiors;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile sidecar store (<c>characters/&lt;profileId&gt;.properties.json</c>) persisting
    /// property ownership, active rentals, and SMS reminder flags for that character.
    /// </summary>
    public sealed class PropertyStore
    {
        private readonly ProfileSidecarStore<ProfilePropertiesData> _inner;

        public PropertyStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<ProfilePropertiesData>(
                profilesDir, ".properties.json", "PropertyStore", logger);
        }

        public string GetPath(string profileId) => _inner.GetPath(profileId);

        public ProfilePropertiesData Load(string profileId) => _inner.Load(profileId);

        public void Save(string profileId, ProfilePropertiesData data) => _inner.Save(profileId, data);

        public void Delete(string profileId) => _inner.Delete(profileId);
    }
}
