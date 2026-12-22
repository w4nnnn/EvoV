using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace EvoV.Phone
{
    public enum PhoneAppId
    {
        Messages = 0,
        Bank = 1,
        Settings = 2,
        Property = 3
    }

    public enum PhoneScreen
    {
        Home = 0,
        MessagesInbox = 1,
        MessageDetail = 2,
        Bank = 3,
        Settings = 4,
        PropertyList = 5,
        PropertyDetail = 6
    }

    public enum PhoneWallpaperId
    {
        MatchaNoir = 0,
        MidnightPink = 1,
        CarbonSlate = 2,
        DeepMoss = 3
    }

    public enum PhoneToneId
    {
        SoftChime = 0,
        ClassicBeep = 1,
        SubtleClick = 2
    }

    public enum PhoneActionKind
    {
        None = 0,
        UiClick = 1,
        PlayTonePreview = 2,
        SetWaypoint = 3,
        Closed = 4,
        PropertyViewOrWaypoint = 5,
        PropertyRentOrExtend = 6,
        PropertyBuy = 7
    }

    public readonly struct PhoneActionResult
    {
        public PhoneActionResult(
            PhoneActionKind kind,
            bool dataChanged = false,
            PhoneToneId previewTone = PhoneToneId.SoftChime,
            float waypointX = 0f,
            float waypointY = 0f,
            string waypointLabel = null,
            string propertyId = null)
        {
            Kind = kind;
            DataChanged = dataChanged;
            PreviewTone = previewTone;
            WaypointX = waypointX;
            WaypointY = waypointY;
            WaypointLabel = waypointLabel ?? string.Empty;
            PropertyId = propertyId ?? string.Empty;
        }

        public PhoneActionKind Kind { get; }

        public bool DataChanged { get; }

        public PhoneToneId PreviewTone { get; }

        public float WaypointX { get; }

        public float WaypointY { get; }

        public string WaypointLabel { get; }

        public string PropertyId { get; }

        public static PhoneActionResult None => new PhoneActionResult(PhoneActionKind.None);
    }

    [DataContract]
    public sealed class PhoneMessage
    {
        [DataMember]
        public int Id { get; set; }

        [DataMember]
        public string Sender { get; set; } = string.Empty;

        [DataMember]
        public string Body { get; set; } = string.Empty;

        [DataMember]
        public string TimestampText { get; set; } = string.Empty;

        [DataMember]
        public bool IsRead { get; set; }

        [DataMember]
        public bool HasWaypoint { get; set; }

        [DataMember]
        public float WaypointX { get; set; }

        [DataMember]
        public float WaypointY { get; set; }

        [DataMember]
        public string WaypointLabel { get; set; } = string.Empty;
    }

    [DataContract]
    public sealed class BankTransactionEntry
    {
        [DataMember]
        public int Id { get; set; }

        [DataMember]
        public string Title { get; set; } = string.Empty;

        [DataMember]
        public int Delta { get; set; }

        [DataMember]
        public bool IsBankAccount { get; set; }

        [DataMember]
        public string TimestampText { get; set; } = string.Empty;
    }

    [DataContract]
    public sealed class PhoneSettings
    {
        [DataMember]
        public bool SilentMode { get; set; }

        [DataMember]
        public bool AirplaneMode { get; set; }

        [DataMember]
        public PhoneWallpaperId Wallpaper { get; set; } = PhoneWallpaperId.MatchaNoir;

        [DataMember]
        public PhoneToneId Tone { get; set; } = PhoneToneId.SoftChime;

        public PhoneSettings Clone()
        {
            return new PhoneSettings
            {
                SilentMode = SilentMode,
                AirplaneMode = AirplaneMode,
                Wallpaper = Wallpaper,
                Tone = Tone
            };
        }
    }

    [DataContract]
    public sealed class PhoneSaveData
    {
        [DataMember]
        public PhoneSettings Settings { get; set; } = new PhoneSettings();

        [DataMember]
        public List<PhoneMessage> Messages { get; set; } = new List<PhoneMessage>();

        [DataMember]
        public List<BankTransactionEntry> Transactions { get; set; } = new List<BankTransactionEntry>();

        [DataMember]
        public int NextMessageId { get; set; } = 1;

        [DataMember]
        public int NextTransactionId { get; set; } = 1;

        [DataMember]
        public bool HasReceivedWelcomeMessage { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Settings = new PhoneSettings();
            Messages = new List<PhoneMessage>();
            Transactions = new List<BankTransactionEntry>();
            NextMessageId = 1;
            NextTransactionId = 1;
        }
    }

    public sealed class PhoneIncomingBanner
    {
        public PhoneIncomingBanner(string sender, string preview, long expiresAtMs)
        {
            Sender = sender ?? string.Empty;
            Preview = preview ?? string.Empty;
            ExpiresAtMs = expiresAtMs;
        }

        public string Sender { get; }

        public string Preview { get; }

        public long ExpiresAtMs { get; }
    }

    public static class PhoneLabels
    {
        private static readonly string[] DayNames =
        {
            "Minggu",
            "Senin",
            "Selasa",
            "Rabu",
            "Kamis",
            "Jumat",
            "Sabtu"
        };

        public static string FormatDayOfWeek(int dayIndex)
        {
            if (dayIndex < 0 || dayIndex >= DayNames.Length)
            {
                return DayNames[0];
            }

            return DayNames[dayIndex];
        }

        public static string FormatClock(int hours, int minutes)
        {
            int safeH = ((hours % 24) + 24) % 24;
            int safeM = ((minutes % 60) + 60) % 60;
            return $"{safeH:D2}:{safeM:D2}";
        }

        public static string WallpaperName(PhoneWallpaperId wallpaper)
        {
            switch (wallpaper)
            {
                case PhoneWallpaperId.MidnightPink:
                    return "Midnight Pink";
                case PhoneWallpaperId.CarbonSlate:
                    return "Carbon Slate";
                case PhoneWallpaperId.DeepMoss:
                    return "Deep Moss";
                default:
                    return "Matcha Noir";
            }
        }

        public static string ToneName(PhoneToneId tone)
        {
            switch (tone)
            {
                case PhoneToneId.ClassicBeep:
                    return "Classic Beep";
                case PhoneToneId.SubtleClick:
                    return "Subtle Click";
                default:
                    return "Soft Chime";
            }
        }
    }
}
