using System;
using System.IO;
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
        private const string ComponentName = "PropertyStore";
        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;

        public PropertyStore(string profilesDir, EvoVLogger logger = null)
        {
            _profilesDir = profilesDir ?? string.Empty;
            _logger = logger;
        }

        public string GetPath(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return null;
            }

            string safe = ProfileStore.SanitizeProfileId(profileId);
            if (string.IsNullOrWhiteSpace(safe))
            {
                return null;
            }

            return Path.Combine(_profilesDir, safe + ".properties.json");
        }

        public ProfilePropertiesData Load(string profileId)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new ProfilePropertiesData();
            }

            ProfilePropertiesData data = AtomicFileStorage.TryLoadJson<ProfilePropertiesData>(
                path, _logger, ComponentName, out _);
            return data ?? new ProfilePropertiesData();
        }

        public void Save(string profileId, ProfilePropertiesData data)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || data == null)
            {
                return;
            }

            try
            {
                AtomicFileStorage.WriteFileAtomic(path, JsonCodec.Serialize(data));
            }
            catch (Exception ex)
            {
                _logger?.Warn(ComponentName, $"Failed to save properties for '{profileId}': {ex.Message}");
            }
        }

        public void Delete(string profileId)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ComponentName, $"Failed to delete properties for '{profileId}': {ex.Message}");
            }
        }
    }
}
