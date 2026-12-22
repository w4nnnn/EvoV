using System;
using System.IO;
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
        private const string ComponentName = "StashStore";
        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;

        public StashStore(string profilesDir, EvoVLogger logger = null)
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

            return Path.Combine(_profilesDir, safe + ".stashes.json");
        }

        public ProfileStashesData Load(string profileId)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new ProfileStashesData();
            }

            ProfileStashesData data = AtomicFileStorage.TryLoadJson<ProfileStashesData>(
                path, _logger, ComponentName, out _);
            return data ?? new ProfileStashesData();
        }

        public void Save(string profileId, ProfileStashesData data)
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
                _logger?.Warn(ComponentName, $"Failed to save stashes for '{profileId}': {ex.Message}");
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
                _logger?.Warn(ComponentName, $"Failed to delete stashes for '{profileId}': {ex.Message}");
            }
        }
    }
}
