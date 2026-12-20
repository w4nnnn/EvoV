using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EvoV.Core;
using EvoV.Diagnostics;

namespace EvoV.Persistence
{
    /// <summary>
    /// Multi-slot character profile store with filename slug sanitization and corrupt-profile quarantine.
    /// </summary>
    public sealed class ProfileStore
    {
        private const string ComponentName = "ProfileStore";
        private const string FallbackProfileId = "character";
        private const int MaxSlugLength = 64;

        private static readonly HashSet<string> ReservedDeviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "con", "prn", "aux", "nul",
            "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
            "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"
        };

        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;

        public ProfileStore(string profilesDir, EvoVLogger logger = null)
        {
            if (string.IsNullOrWhiteSpace(profilesDir))
            {
                throw new ArgumentException("Profiles directory cannot be empty.", nameof(profilesDir));
            }

            _profilesDir = profilesDir;
            _logger = logger;
        }

        public static string SanitizeProfileId(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return FallbackProfileId;
            }

            string normalized = rawName.Trim().ToLowerInvariant();
            var builder = new StringBuilder(Math.Min(normalized.Length, MaxSlugLength));
            bool lastWasDash = false;

            for (int i = 0; i < normalized.Length; i++)
            {
                char ch = normalized[i];
                bool isAsciiAlphaNum = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9');

                if (isAsciiAlphaNum)
                {
                    builder.Append(ch);
                    lastWasDash = false;
                }
                else if (builder.Length > 0 && !lastWasDash)
                {
                    builder.Append('-');
                    lastWasDash = true;
                }

                if (builder.Length >= MaxSlugLength)
                {
                    break;
                }
            }

            string slug = builder.ToString().Trim('-');
            if (string.IsNullOrEmpty(slug))
            {
                return FallbackProfileId;
            }

            if (ReservedDeviceNames.Contains(slug))
            {
                slug += "-slot";
            }

            return slug;
        }

        public IReadOnlyList<CharacterProfile> ListProfiles()
        {
            if (!Directory.Exists(_profilesDir))
            {
                return Array.Empty<CharacterProfile>();
            }

            string[] files = Directory.GetFiles(_profilesDir, "*.json");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            var profiles = new List<CharacterProfile>(files.Length);
            foreach (string file in files)
            {
                if (IsSidecarFile(file))
                {
                    continue;
                }

                CharacterProfile profile = LoadProfileFromFile(file);
                if (profile != null)
                {
                    profiles.Add(profile);
                }
            }

            return profiles.AsReadOnly();
        }

        public CharacterProfile LoadProfile(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            string path = GetProfilePath(id);
            return LoadProfileFromFile(path);
        }

        public void SaveProfile(CharacterProfile profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            string rawId = string.IsNullOrWhiteSpace(profile.Id) ? profile.Name : profile.Id;
            string safeId = SanitizeProfileId(rawId);
            profile.Id = safeId;

            string nowUtc = DateTime.UtcNow.ToString("O");
            if (string.IsNullOrWhiteSpace(profile.CreatedUtc))
            {
                profile.CreatedUtc = nowUtc;
            }

            profile.UpdatedUtc = nowUtc;
            Normalize(profile);

            Directory.CreateDirectory(_profilesDir);
            string json = JsonCodec.Serialize(profile);
            AtomicFileStorage.WriteFileAtomic(GetProfilePath(safeId), json);
        }

        public bool DeleteProfile(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            string path = GetProfilePath(id);
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }

        private string GetProfilePath(string id)
        {
            return Path.Combine(_profilesDir, SanitizeProfileId(id) + ".json");
        }

        private static bool IsSidecarFile(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string fileName = Path.GetFileName(path);
            if (string.IsNullOrEmpty(fileName) || !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Sanitized profile IDs only contain [a-z0-9-], so any extra dot in the stem
            // (e.g. '<id>.inventory.json', '<id>.shops.json') identifies a per-profile sidecar.
            string stem = fileName.Substring(0, fileName.Length - ".json".Length);
            return stem.IndexOf('.') >= 0;
        }

        private CharacterProfile LoadProfileFromFile(string path)
        {
            if (IsSidecarFile(path))
            {
                return null;
            }

            CharacterProfile profile = AtomicFileStorage.TryLoadJson<CharacterProfile>(path, _logger, ComponentName, out _);
            if (profile == null)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(profile.Id))
            {
                profile.Id = SanitizeProfileId(Path.GetFileNameWithoutExtension(path));
            }

            Normalize(profile);
            return profile;
        }

        private static void Normalize(CharacterProfile profile)
        {
            if (string.IsNullOrWhiteSpace(profile.Name))
            {
                profile.Name = "Nomad";
            }

            if (profile.Appearance == null)
            {
                profile.Appearance = CharacterAppearance.CreateDefault();
            }

            if (profile.Weapons == null)
            {
                profile.Weapons = new List<WeaponLoadoutEntry>();
            }

            if (profile.Stats == null)
            {
                profile.Stats = new CharacterStatsData();
            }

            if (profile.CreatedUtc == null)
            {
                profile.CreatedUtc = string.Empty;
            }

            if (profile.UpdatedUtc == null)
            {
                profile.UpdatedUtc = string.Empty;
            }
        }
    }
}
