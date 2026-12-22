using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace EvoV.Interiors
{
    /// <summary>
    /// Progression tier for managed properties (apartments, motels, stilt houses, offices, penthouses).
    /// </summary>
    public enum PropertyTier
    {
        None = 0,
        Motel = 1,
        LowEnd = 2,
        MediumEnd = 3,
        HighEndClassic = 4,
        StiltHouse = 5,
        DlcPenthouse = 6,
        ExecutiveOffice = 7,
        CasinoPenthouse = 8
    }

    /// <summary>
    /// Defines whether a managed property can be rented, bought, or both.
    /// </summary>
    public enum PropertyAccessMode
    {
        None = 0,
        RentOnly = 1,
        RentOrBuy = 2,
        BuyOnly = 3
    }

    /// <summary>
    /// Runtime access state of a managed property for the active character profile.
    /// </summary>
    public enum PropertyAccessStatus
    {
        Locked = 0,
        Viewing = 1,
        Rented = 2,
        Owned = 3
    }

    /// <summary>
    /// Lifecycle events emitted by <see cref="PropertyService.AdvanceActivePlayTime"/>.
    /// </summary>
    public enum PropertyEventKind
    {
        Reminder25 = 0,
        Reminder10 = 1,
        ExpiredConfiscated = 2
    }

    /// <summary>
    /// Persisted ownership or active rental record for a single property interior.
    /// </summary>
    [DataContract]
    public sealed class PropertyRecord
    {
        [DataMember]
        public string InteriorId { get; set; } = string.Empty;

        [DataMember]
        public bool IsOwned { get; set; }

        /// <summary>
        /// Remaining active in-game play time in milliseconds before the rental expires.
        /// </summary>
        [DataMember]
        public long RemainingRentMs { get; set; }

        /// <summary>
        /// Reference total duration in milliseconds used to trigger 25% and 10% SMS reminders.
        /// </summary>
        [DataMember]
        public long TotalRentDurationMs { get; set; }

        [DataMember]
        public bool SentWarning25 { get; set; }

        [DataMember]
        public bool SentWarning10 { get; set; }

        public PropertyRecord Clone()
        {
            return new PropertyRecord
            {
                InteriorId = InteriorId ?? string.Empty,
                IsOwned = IsOwned,
                RemainingRentMs = RemainingRentMs,
                TotalRentDurationMs = TotalRentDurationMs,
                SentWarning25 = SentWarning25,
                SentWarning10 = SentWarning10
            };
        }
    }

    /// <summary>
    /// Root persistence container stored in <c>characters/&lt;profileId&gt;.properties.json</c>.
    /// </summary>
    [DataContract]
    public sealed class ProfilePropertiesData
    {
        [DataMember]
        public List<PropertyRecord> Records { get; set; } = new List<PropertyRecord>();

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Records = new List<PropertyRecord>();
        }
    }

    /// <summary>
    /// Event payload raised when a rental crosses an SMS reminder threshold or expires.
    /// </summary>
    public readonly struct PropertyTickEvent
    {
        public PropertyTickEvent(
            PropertyEventKind kind,
            string interiorId,
            string propertyName,
            long remainingMs,
            float exteriorX,
            float exteriorY)
        {
            Kind = kind;
            InteriorId = interiorId ?? string.Empty;
            PropertyName = propertyName ?? string.Empty;
            RemainingMs = remainingMs;
            ExteriorX = exteriorX;
            ExteriorY = exteriorY;
        }

        public PropertyEventKind Kind { get; }

        public string InteriorId { get; }

        public string PropertyName { get; }

        public long RemainingMs { get; }

        public float ExteriorX { get; }

        public float ExteriorY { get; }
    }

    /// <summary>
    /// Human-readable Indonesian labels and time formatting helpers for Dynasty 8 UI and SMS notifications.
    /// </summary>
    public static class PropertyLabels
    {
        /// <summary>
        /// 1 GTA V in-game day = 48 real-time minutes of active sandbox play.
        /// </summary>
        public const long InGameDayRealMs = 48L * 60L * 1000L;

        /// <summary>
        /// 1 GTA V in-game hour = 2 real-time minutes of active sandbox play.
        /// </summary>
        public const long InGameHourRealMs = 2L * 60L * 1000L;

        public static string TierName(PropertyTier tier)
        {
            switch (tier)
            {
                case PropertyTier.Motel:
                    return "Motel";
                case PropertyTier.LowEnd:
                    return "Low-End";
                case PropertyTier.MediumEnd:
                    return "Medium-End";
                case PropertyTier.HighEndClassic:
                    return "High-End";
                case PropertyTier.StiltHouse:
                    return "Stilt House";
                case PropertyTier.DlcPenthouse:
                    return "DLC Penthouse";
                case PropertyTier.ExecutiveOffice:
                    return "Executive Office";
                case PropertyTier.CasinoPenthouse:
                    return "Casino Penthouse";
                default:
                    return "Properti";
            }
        }

        public static string AccessModeTag(PropertyAccessMode mode)
        {
            switch (mode)
            {
                case PropertyAccessMode.RentOnly:
                    return "SEWA";
                case PropertyAccessMode.RentOrBuy:
                    return "SEWA/BELI";
                case PropertyAccessMode.BuyOnly:
                    return "BELI";
                default:
                    return "-";
            }
        }

        public static string StatusBadge(PropertyAccessStatus status)
        {
            switch (status)
            {
                case PropertyAccessStatus.Owned:
                    return "MILIK";
                case PropertyAccessStatus.Rented:
                    return "SEWA";
                case PropertyAccessStatus.Viewing:
                    return "SURVEI";
                default:
                    return "TERKUNCI";
            }
        }

        public static string FormatRemainingTime(long remainingMs)
        {
            if (remainingMs <= 0)
            {
                return "Habis";
            }

            long totalHours = (remainingMs + InGameHourRealMs - 1) / InGameHourRealMs;
            long days = totalHours / 24;
            long hours = totalHours % 24;

            if (days > 0 && hours > 0)
            {
                return $"{days} hari {hours} jam";
            }

            if (days > 0)
            {
                return $"{days} hari";
            }

            return $"{Math.Max(1L, hours)} jam";
        }
    }
}
