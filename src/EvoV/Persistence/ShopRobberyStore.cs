using System;
using System.IO;
using EvoV.Diagnostics;
using EvoV.Shops;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile store robbery state persistence: <c>characters/&lt;profileId&gt;.shops.json</c>.
    /// Preserves per-store anti-farm cooldowns and safe-cracked flags across sessions.
    /// </summary>
    public sealed class ShopRobberyStore
    {
        private const string ComponentName = "ShopRobberyStore";
        private const string FileSuffix = ".shops.json";

        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;

        public ShopRobberyStore(string profilesDir, EvoVLogger logger = null)
        {
            if (string.IsNullOrWhiteSpace(profilesDir))
            {
                throw new ArgumentException("Profiles directory cannot be empty.", nameof(profilesDir));
            }

            _profilesDir = profilesDir;
            _logger = logger;
        }

        public ShopRobberyPersistenceData Load(string profileId)
        {
            string path = GetStorePath(profileId);
            if (path == null)
            {
                return new ShopRobberyPersistenceData();
            }

            ShopRobberyPersistenceData data = AtomicFileStorage.TryLoadJson<ShopRobberyPersistenceData>(
                path,
                _logger,
                ComponentName,
                out bool wasCorrupt);
            if (data == null)
            {
                if (!wasCorrupt && File.Exists(path))
                {
                    _logger?.Warn(ComponentName, $"Shop state file '{path}' deserialized to null; resetting.");
                }

                return new ShopRobberyPersistenceData();
            }

            if (data.Stores == null)
            {
                data.Stores = new System.Collections.Generic.List<ShopRobberyStoreState>();
            }

            return data;
        }

        public void Save(string profileId, ShopRobberyPersistenceData data)
        {
            if (string.IsNullOrWhiteSpace(profileId) || data == null)
            {
                return;
            }

            string path = GetStorePath(profileId);
            if (path == null)
            {
                return;
            }

            Directory.CreateDirectory(_profilesDir);
            string json = JsonCodec.Serialize(data);
            AtomicFileStorage.WriteFileAtomic(path, json);
        }

        public bool Delete(string profileId)
        {
            string path = GetStorePath(profileId);
            if (path == null || !File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }

        private string GetStorePath(string profileId)
        {
            string safeId = ProfileStore.SanitizeProfileId(profileId);
            if (string.IsNullOrWhiteSpace(safeId))
            {
                return null;
            }

            return Path.Combine(_profilesDir, safeId + FileSuffix);
        }
    }
}
