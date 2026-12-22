using System;
using System.IO;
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
        private const string ComponentName = "BankingStore";
        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;

        public BankingStore(string profilesDir, EvoVLogger logger = null)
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

            return Path.Combine(_profilesDir, safe + ".banking.json");
        }

        public BankingProfileData Load(string profileId)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new BankingProfileData();
            }

            BankingProfileData data = AtomicFileStorage.TryLoadJson<BankingProfileData>(
                path, _logger, ComponentName, out _);
            return data ?? new BankingProfileData();
        }

        public void Save(string profileId, BankingProfileData data)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || data == null)
            {
                return;
            }

            try
            {
                if (!Directory.Exists(_profilesDir))
                {
                    Directory.CreateDirectory(_profilesDir);
                }

                AtomicFileStorage.WriteFileAtomic(path, JsonCodec.Serialize(data));
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Failed to save banking state for '{profileId}'.", ex);
            }
        }

        public void Delete(string profileId)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                string backupPath = path + ".bak";
                if (File.Exists(backupPath))
                {
                    File.Delete(backupPath);
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ComponentName, $"Failed to delete banking store for '{profileId}': {ex.Message}");
            }
        }
    }
}
