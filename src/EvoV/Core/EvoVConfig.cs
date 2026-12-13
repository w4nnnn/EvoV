using System.Runtime.Serialization;

namespace EvoV.Core
{
    /// <summary>
    /// Global runtime configuration for EvoV persisted to config.json.
    /// </summary>
    [DataContract]
    public class EvoVConfig
    {
        [DataMember]
        public string ToggleMenuKey { get; set; }

        [DataMember]
        public int AutoSaveIntervalSeconds { get; set; }

        [DataMember]
        public float PedDensity { get; set; }

        [DataMember]
        public float VehicleDensity { get; set; }

        [DataMember]
        public bool EnableWanted { get; set; }

        [DataMember]
        public bool EnableWeaponIntimidation { get; set; }

        [DataMember]
        public float ThreatRadiusMeters { get; set; }

        [DataMember]
        public float ProximityViewRadiusMeters { get; set; }

        [DataMember]
        public float NpcMaxHealthMultiplier { get; set; }

        [DataMember]
        public float WoundedHealthFraction { get; set; }

        [DataMember]
        public int WoundedSurrenderLockSeconds { get; set; }

        [DataMember]
        public int SurrenderLockSeconds { get; set; }

        [DataMember]
        public int RobberyCooldownMinutes { get; set; }

        [DataMember]
        public bool EnableBodyCarry { get; set; }

        [DataMember]
        public string CarryBodyKey { get; set; }

        [DataMember]
        public float CarryDistanceMeters { get; set; }

        [DataMember]
        public bool EnableThirdEye { get; set; }

        [DataMember]
        public string TargetingKey { get; set; }

        [DataMember]
        public bool EnableDebugLog { get; set; }

        [DataMember]
        public bool ShowDebugOverlay { get; set; }

        [DataMember]
        public int MaxLogFileSizeKb { get; set; }

        [DataMember]
        public string LastActiveProfileId { get; set; }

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
            ThreatRadiusMeters = 2.0f;
            ProximityViewRadiusMeters = 1.5f;
            NpcMaxHealthMultiplier = 2.0f;
            WoundedHealthFraction = 0.1f;
            WoundedSurrenderLockSeconds = 20;
            SurrenderLockSeconds = 15;
            RobberyCooldownMinutes = 10;
            EnableBodyCarry = true;
            CarryBodyKey = "G";
            CarryDistanceMeters = 1.8f;
            EnableThirdEye = true;
            TargetingKey = "LMenu";
            EnableDebugLog = false;
            ShowDebugOverlay = false;
            MaxLogFileSizeKb = 1024;
            LastActiveProfileId = string.Empty;
        }
    }
}
