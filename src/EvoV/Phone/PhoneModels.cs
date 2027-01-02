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
        Property = 3,
        Contacts = 4,
        RetailPortal = 5,
        Gangs = 6
    }

    public enum PhoneScreen
    {
        Home = 0,
        MessagesInbox = 1,
        MessageDetail = 2,
        Bank = 3,
        Settings = 4,
        PropertyList = 5,
        PropertyDetail = 6,
        ContactsList = 7,
        ActiveCall = 8,
        SmsCompose = 9,
        RetailPortal = 10,
        GangsHub = 11,
        BrowserHome = 12,
        ContactDetail = 13
    }

    public enum PhoneCallPhase
    {
        Idle = 0,
        Ringing = 1,
        Connected = 2,
        Busy = 3,
        Ended = 4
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
        PropertyBuy = 7,
        CallNpcContact = 8,
        StartSmsCompose = 9,
        SendSms = 10,
        CallActionMeet = 11,
        CallActionChat = 12,
        CallActionHangup = 13,
        OpenBusinessRemotePortal = 14,
        GangJoinFaction = 15,
        GangCreateCustom = 16,
        GangLeave = 17,
        GangUpgradeOrWaypointZone = 18,
        GangToggleIncomeMode = 19,
        GangCollectDirtyCash = 20,
        GangCallBackup = 21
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
            string propertyId = null,
            string contactId = null)
        {
            Kind = kind;
            DataChanged = dataChanged;
            PreviewTone = previewTone;
            WaypointX = waypointX;
            WaypointY = waypointY;
            WaypointLabel = waypointLabel ?? string.Empty;
            PropertyId = propertyId ?? string.Empty;
            ContactId = contactId ?? string.Empty;
        }

        public PhoneActionKind Kind { get; }

        public bool DataChanged { get; }

        public PhoneToneId PreviewTone { get; }

        public float WaypointX { get; }

        public float WaypointY { get; }

        public string WaypointLabel { get; }

        public string PropertyId { get; }

        public string ContactId { get; }

        public static PhoneActionResult None => new PhoneActionResult(PhoneActionKind.None);
    }

    public readonly struct PhoneNpcReply
    {
        public PhoneNpcReply(
            string replyText,
            bool wantsToMeet = false,
            int trustDelta = 0,
            int? updatedMood = null,
            string memoryNote = null)
        {
            ReplyText = replyText ?? string.Empty;
            WantsToMeet = wantsToMeet;
            TrustDelta = trustDelta;
            UpdatedMood = updatedMood;
            MemoryNote = memoryNote ?? string.Empty;
        }

        public string ReplyText { get; }

        public bool WantsToMeet { get; }

        public int TrustDelta { get; }

        public int? UpdatedMood { get; }

        public string MemoryNote { get; }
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

        [DataMember]
        public string ContactId { get; set; } = string.Empty;
    }

    public sealed class PhoneMessageThread
    {
        public PhoneMessageThread(
            string threadKey,
            string displayName,
            string initials,
            PhoneMessage latestMessage,
            int unreadCount,
            int messageCount,
            bool isContact,
            string contactId,
            bool hasWaypoint,
            PhoneMessage waypointMessage)
        {
            ThreadKey = threadKey ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            Initials = initials ?? string.Empty;
            LatestMessage = latestMessage;
            UnreadCount = unreadCount;
            MessageCount = messageCount;
            IsContact = isContact;
            ContactId = contactId ?? string.Empty;
            HasWaypoint = hasWaypoint;
            WaypointMessage = waypointMessage;
        }

        public string ThreadKey { get; }

        public string DisplayName { get; }

        public string Initials { get; }

        public PhoneMessage LatestMessage { get; }

        public int UnreadCount { get; }

        public int MessageCount { get; }

        public bool IsContact { get; }

        public string ContactId { get; }

        public bool HasWaypoint { get; }

        public PhoneMessage WaypointMessage { get; }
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
    public sealed class PhoneNpcContact
    {
        [DataMember]
        public string Id { get; set; } = string.Empty;

        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public string Occupation { get; set; } = string.Empty;

        [DataMember]
        public string PhoneNumber { get; set; } = string.Empty;

        [DataMember]
        public uint ModelHash { get; set; }

        [DataMember]
        public int Archetype { get; set; }

        [DataMember]
        public int Personality { get; set; }

        [DataMember]
        public bool IsFemale { get; set; }

        [DataMember]
        public string ZoneCode { get; set; } = string.Empty;

        [DataMember]
        public int TrustScore { get; set; }

        [DataMember]
        public int Mood { get; set; }

        [DataMember]
        public string MemorySummary { get; set; } = string.Empty;

        [DataMember]
        public string InventorySnapshot { get; set; } = string.Empty;

        [DataMember]
        public int RelationshipStage { get; set; }

        [DataMember]
        public int AffectionScore { get; set; }

        [DataMember]
        public long LastIntimacyMs { get; set; }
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
        public List<PhoneNpcContact> Contacts { get; set; } = new List<PhoneNpcContact>();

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
            Contacts = new List<PhoneNpcContact>();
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
