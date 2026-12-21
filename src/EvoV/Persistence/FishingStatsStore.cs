using System;
using System.IO;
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
        private const string ComponentName = "FishingStatsStore";
        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;

        public FishingStatsStore(string profilesDir, EvoVLogger logger = null)
        {
            _profilesDir = profilesDir ?? string.Empty;
            _logger = logger;
        }

        public string GetPath(string profileId)
        {
            string safe = string.IsNullOrWhiteSpace(profileId) ? "default" : profileId.Trim();
            return Path.Combine(_profilesDir, safe + ".fishing.json");
        }

        public FishingPersistenceData Load(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return new FishingPersistenceData();
            }

            string path = GetPath(profileId);
            if (!File.Exists(path))
            {
                return new FishingPersistenceData();
            }

            FishingPersistenceData data = AtomicFileStorage.TryLoadJson<FishingPersistenceData>(
                path, _logger, ComponentName, out _);
            return data ?? new FishingPersistenceData();
        }

        public void Save(string profileId, FishingPersistenceData data)
        {
            if (string.IsNullOrWhiteSpace(profileId) || data == null)
            {
                return;
            }

            try
            {
                string path = GetPath(profileId);
                AtomicFileStorage.WriteFileAtomic(path, JsonCodec.Serialize(data));
            }
            catch (Exception ex)
            {
                _logger?.Warn(ComponentName, $"Failed to save fishing stats for '{profileId}': {ex.Message}");
            }
        }
    }
}
