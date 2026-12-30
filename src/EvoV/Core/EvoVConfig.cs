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
        public bool EnableSurvivalNeeds { get; set; }

        [DataMember]
        public float NeedsDrainScale { get; set; }

        [DataMember]
        public bool EnableWeaponIntimidation { get; set; }

        [DataMember]
        public float ThreatRadiusMeters { get; set; }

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
        public bool EnableInteriors { get; set; }

        [DataMember]
        public bool ShowInteriorBlips { get; set; }

        [DataMember]
        public string RestrainKey { get; set; }

        [DataMember]
        public string InventoryToggleKey { get; set; }

        [DataMember]
        public bool EnablePhone { get; set; }

        [DataMember]
        public string PhoneToggleKey { get; set; }

        [DataMember]
        public float CarryDistanceMeters { get; set; }

        [DataMember]
        public bool EnableDebugLog { get; set; }

        [DataMember]
        public bool ShowDebugOverlay { get; set; }

        [DataMember]
        public bool SmartHudEnabled { get; set; }

        [DataMember]
        public bool DevModeEnabled { get; set; }

        [DataMember]
        public int MaxLogFileSizeKb { get; set; }

        [DataMember]
        public string LastActiveProfileId { get; set; }

        [DataMember]
        public bool EnableAiNpcChat { get; set; }

        [DataMember]
        public string AiProvider { get; set; }

        [DataMember]
        public string AiEndpointUrl { get; set; }

        [DataMember]
        public string AiModel { get; set; }

        [DataMember]
        public string AiApiKey { get; set; }

        [DataMember]
        public int AiTimeoutMs { get; set; }

        [DataMember]
        public bool AiEnableThinking { get; set; }

        [DataMember]
        public bool SuppressPoliceDuringGangWar { get; set; }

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
            EnableSurvivalNeeds = true;
            NeedsDrainScale = 1.0f;
            EnableWeaponIntimidation = true;
            ThreatRadiusMeters = 2.0f;
            NpcMaxHealthMultiplier = 2.0f;
            WoundedHealthFraction = 0.1f;
            WoundedSurrenderLockSeconds = 20;
            SurrenderLockSeconds = 30;
            RobberyCooldownMinutes = 10;
            EnableBodyCarry = true;
            EnableInteriors = true;
            ShowInteriorBlips = true;
            RestrainKey = "T";
            InventoryToggleKey = "I";
            EnablePhone = true;
            PhoneToggleKey = "P";
            CarryDistanceMeters = 1.8f;
            EnableDebugLog = false;
            ShowDebugOverlay = false;
            SmartHudEnabled = true;
            DevModeEnabled = false;
            MaxLogFileSizeKb = 1024;
            LastActiveProfileId = string.Empty;
            EnableAiNpcChat = true;
            AiProvider = "ollama";
            AiEndpointUrl = "http://127.0.0.1:11434/api/chat";
            AiModel = "llama3.2:3b";
            AiApiKey = string.Empty;
            AiTimeoutMs = 8000;
            AiEnableThinking = false;
            SuppressPoliceDuringGangWar = false;
        }
    }
}
