using System.Runtime.Serialization;

namespace EvoV.Core
{
    /// <summary>
    /// Global runtime configuration for EvoV persisted to config.json.
    /// </summary>
    [DataContract]
    public class EvoVConfig
    {        [DataMember]
        public string ToggleMenuKey { get; set; } = "F7";

        [DataMember]
        public int AutoSaveIntervalSeconds { get; set; } = 30;

        [DataMember]
        public float PedDensity { get; set; } = 0.7f;

        [DataMember]
        public float VehicleDensity { get; set; } = 0.7f;

        [DataMember]
        public bool EnableWanted { get; set; } = true;

        [DataMember]
        public bool EnableWeaponIntimidation { get; set; } = true;

        [DataMember]
        public float ThreatRadiusMeters { get; set; } = 15f;

        [DataMember]
        public int ThreatAimDwellMs { get; set; } = 400;

        [DataMember]
        public float NpcMaxHealthMultiplier { get; set; } = 2.0f;

        [DataMember]
        public float WoundedHealthFraction { get; set; } = 0.1f;

        [DataMember]
        public int WoundedSurrenderLockSeconds { get; set; } = 20;

        [DataMember]
        public bool EnableBodyCarry { get; set; } = true;

        [DataMember]
        public string CarryBodyKey { get; set; } = "G";

        [DataMember]
        public float CarryDistanceMeters { get; set; } = 1.8f;

        [DataMember]
        public bool EnableDebugLog { get; set; }

        [DataMember]
        public bool ShowDebugOverlay { get; set; }

        [DataMember]
        public int MaxLogFileSizeKb { get; set; } = 1024;

        [DataMember]
        public string LastActiveProfileId { get; set; } = string.Empty;

        /// <summary>
        /// Creates a new configuration populated with EvoV Step 1 defaults tuned for GTX 1650 / i3-12100F hardware.
        /// </summary>
        public static EvoVConfig CreateDefault()
        {
            var config = new EvoVConfig();
            config.ApplyDefaults();
            return config;
        }

        /// <summary>
        /// Applies every default value. Called both for new configs and before deserialization so
        /// legacy config.json files that predate a member keep the intended default instead of
        /// the CLR default (DataContractJsonSerializer does not run constructors or initializers).
        /// </summary>
        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ApplyDefaults();
        }

        private void ApplyDefaults()
        {
            ToggleMenuKey = "F7";
            AutoSaveIntervalSeconds = 30;
            PedDensity = 0.7f;
            VehicleDensity = 0.7f;
            EnableWanted = true;
            EnableWeaponIntimidation = true;
            ThreatRadiusMeters = 15f;
            ThreatAimDwellMs = 400;
            NpcMaxHealthMultiplier = 2.0f;
            WoundedHealthFraction = 0.1f;
            WoundedSurrenderLockSeconds = 20;
            EnableBodyCarry = true;
            CarryBodyKey = "G";
            CarryDistanceMeters = 1.8f;
            EnableDebugLog = false;
            ShowDebugOverlay = false;
            MaxLogFileSizeKb = 1024;
            LastActiveProfileId = string.Empty;
        }
    }
}
