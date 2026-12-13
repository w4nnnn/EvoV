using System;
using System.IO;
using EvoV.Core;
using EvoV.Diagnostics;

namespace EvoV.Persistence
{
    /// <summary>
    /// Loads and atomically saves EvoVConfig with safe corrupt-file quarantine fallback.
    /// </summary>
    public sealed partial class ConfigStore
    {
        private const string ComponentName = "ConfigStore";

        private readonly string _configPath;
        private readonly EvoVLogger _logger;

        public ConfigStore(string configPath, EvoVLogger logger = null)
        {
            if (string.IsNullOrWhiteSpace(configPath))
            {
                throw new ArgumentException("Config path cannot be empty.", nameof(configPath));
            }

            _configPath = configPath;
            _logger = logger;
        }

        public EvoVConfig LoadOrCreate()
        {
            if (!File.Exists(_configPath))
            {
                EvoVConfig created = EvoVConfig.CreateDefault();
                Save(created);
                _logger?.Info(ComponentName, "Created default config at " + _configPath);
                return created;
            }

            EvoVConfig loaded = AtomicFileStorage.TryLoadJson<EvoVConfig>(_configPath, _logger, ComponentName, out bool wasCorrupt);
            if (loaded == null)
            {
                EvoVConfig fallback = EvoVConfig.CreateDefault();
                Save(fallback);
                if (wasCorrupt)
                {
                    _logger?.Warn(ComponentName, "Recovered config using default settings.");
                }

                return fallback;
            }

            Normalize(loaded);
            return loaded;
        }

        public void Save(EvoVConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            Normalize(config);
            string json = JsonCodec.Serialize(config);
            AtomicFileStorage.WriteFileAtomic(_configPath, json);
        }

        private static void Normalize(EvoVConfig config)
        {
            if (string.IsNullOrWhiteSpace(config.ToggleMenuKey))
            {
                config.ToggleMenuKey = "F7";
            }

            if (config.AutoSaveIntervalSeconds < 0)
            {
                config.AutoSaveIntervalSeconds = 30;
            }

            if (config.MaxLogFileSizeKb <= 0)
            {
                config.MaxLogFileSizeKb = 1024;
            }

            if (config.LastActiveProfileId == null)
            {
                config.LastActiveProfileId = string.Empty;
            }

            if (config.ThreatRadiusMeters < 1f || config.ThreatRadiusMeters > 15f)
            {
                config.ThreatRadiusMeters = 2.0f;
            }

            if (config.ProximityViewRadiusMeters < 1f || config.ProximityViewRadiusMeters > 15f)
            {
                config.ProximityViewRadiusMeters = 1.5f;
            }

            if (config.NpcMaxHealthMultiplier < 1f || config.NpcMaxHealthMultiplier > 10f)
            {
                config.NpcMaxHealthMultiplier = 2.0f;
            }

            if (config.WoundedHealthFraction < 0.01f || config.WoundedHealthFraction > 0.5f)
            {
                config.WoundedHealthFraction = 0.1f;
            }

            if (config.WoundedSurrenderLockSeconds < 1 || config.WoundedSurrenderLockSeconds > 120)
            {
                config.WoundedSurrenderLockSeconds = 20;
            }

            if (config.SurrenderLockSeconds < 3)
            {
                config.SurrenderLockSeconds = 3;
            }
            else if (config.SurrenderLockSeconds > 60)
            {
                config.SurrenderLockSeconds = 60;
            }

            if (config.RobberyCooldownMinutes < 1)
            {
                config.RobberyCooldownMinutes = 1;
            }
            else if (config.RobberyCooldownMinutes > 120)
            {
                config.RobberyCooldownMinutes = 120;
            }

            if (string.IsNullOrWhiteSpace(config.CarryBodyKey))
            {
                config.CarryBodyKey = "G";
            }

            if (config.CarryDistanceMeters < 0.5f || config.CarryDistanceMeters > 5f)
            {
                config.CarryDistanceMeters = 1.8f;
            }

            if (string.IsNullOrWhiteSpace(config.TargetingKey))
            {
                config.TargetingKey = "LMenu";
            }
            else if (!IsValidKeysValue(config.TargetingKey.Trim()))
            {
                config.TargetingKey = "LMenu";
            }
        }

        /// <summary>
        /// Keys validation hook: System.Windows.Forms is unavailable in the test compile,
        /// so the game build implements the real Enum.TryParse&lt;Keys&gt; check via this
        /// partial method and the test compile links an accept-all stub.
        /// </summary>
        private static partial bool IsValidKeysValue(string rawKey);
    }
}
