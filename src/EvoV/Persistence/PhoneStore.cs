using System;
using System.IO;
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
        private const string ComponentName = "PhoneStore";
        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;

        public PhoneStore(string profilesDir, EvoVLogger logger = null)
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

            return Path.Combine(_profilesDir, safe + ".phone.json");
        }

        public PhoneSaveData Load(string profileId)
        {
            string path = GetPath(profileId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new PhoneSaveData();
            }

            PhoneSaveData data = AtomicFileStorage.TryLoadJson<PhoneSaveData>(
                path, _logger, ComponentName, out _);
            return data ?? new PhoneSaveData();
        }

        public void Save(string profileId, PhoneSaveData data)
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
                _logger?.Warn(ComponentName, $"Failed to save phone data for '{profileId}': {ex.Message}");
            }
        }
    }
}
