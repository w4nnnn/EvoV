using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public enum NpcPersonalityTrait
    {
        Friendly = 0,
        Chill = 1,
        Nervous = 2,
        Hostile = 3
    }

    public enum NpcMood
    {
        Neutral = 0,
        Friendly = 1,
        Happy = 2,
        Annoyed = 3,
        Scared = 4,
        Hostile = 5
    }

    public readonly struct NpcIdentityProfile
    {
        public NpcIdentityProfile(string name, string occupation, string speakingStyle, string quirk)
        {
            Name = name ?? string.Empty;
            Occupation = occupation ?? string.Empty;
            SpeakingStyle = speakingStyle ?? string.Empty;
            Quirk = quirk ?? string.Empty;
        }

        public string Name { get; }

        public string Occupation { get; }

        public string SpeakingStyle { get; }

        public string Quirk { get; }
    }

    public enum NpcArchetype
    {
        Civilian = 0,
        Worker = 1,
        GangMember = 2,
        Security = 3,
        Police = 4
    }

    public enum NpcCommandIntent
    {
        None = 0,
        Greet = 1,
        Follow = 2,
        WaitHere = 3,
        EnterVehicle = 4,
        Intimidate = 5,
        HandsUp = 6,
        Flee = 7,
        Attack = 8,
        Dismiss = 9,
        FreeChat = 10,
        GiveOffer = 11,
        CallPolice = 12,
        CallBackup = 13,
        DriveToWaypoint = 14,
        GuardArea = 15,
        GiveItem = 16,
        SaveContact = 17,
        OfferQuest = 18,
        AskForJob = 19,
        CompleteQuest = 20,
        CancelQuest = 21,
        ProvokeFight = 22,
        Frisk = 23,
        CoercedFollow = 24,
        CreateDistraction = 25,
        Trade = 26,
        Flirt = 27,
        AskToDate = 28,
        SpendIntimateTime = 29,
        BreakUp = 30,
        RequestHeal = 31,
        HireGuard = 32,
        AskRumor = 33,
        Bribe = 34,
        Compliment = 35,
        Hug = 36,
        Hangout = 37,
        StayAtSafehouse = 38,
        ToggleCombatStance = 39,
        LeaveVehicle = 40,
        ForceKneel = 41,
        RestrainToggle = 42,
        CarryBody = 43
    }

    public enum NpcAssignedTaskStatus
    {
        None = 0,
        Negotiating = 1,
        Accepted = 2,
        Completed = 3
    }

    public readonly struct NpcAssignedTaskInfo
    {
        public NpcAssignedTaskInfo(NpcAssignedTaskStatus status, int agreedFee, string description)
        {
            Status = status;
            AgreedFee = Math.Max(0, agreedFee);
            Description = description ?? string.Empty;
        }

        public NpcAssignedTaskStatus Status { get; }
        public int AgreedFee { get; }
        public string Description { get; }
        public bool HasTask => Status != NpcAssignedTaskStatus.None;
    }

    public enum NpcQuestType
    {
        None = 0,
        DeliverItem = 1,
        EscortToZone = 2,
        DonateCash = 3
    }

    public readonly struct NpcQuestOffer
    {
        public NpcQuestOffer(
            NpcQuestType type,
            string targetId,
            string targetLabel,
            int targetAmount,
            int rewardCash,
            string description,
            float destX = 0f,
            float destY = 0f,
            float destZ = 0f)
        {
            Type = type;
            TargetId = targetId ?? string.Empty;
            TargetLabel = targetLabel ?? string.Empty;
            TargetAmount = Math.Max(1, targetAmount);
            RewardCash = Math.Max(0, rewardCash);
            Description = description ?? string.Empty;
            DestX = destX;
            DestY = destY;
            DestZ = destZ;
        }

        public NpcQuestType Type { get; }
        public string TargetId { get; }
        public string TargetLabel { get; }
        public int TargetAmount { get; }
        public int RewardCash { get; }
        public string Description { get; }
        public float DestX { get; }
        public float DestY { get; }
        public float DestZ { get; }
        public bool HasOffer => Type != NpcQuestType.None;
    }

    public sealed class ActiveNpcQuest
    {
        public int GiverPedHandle { get; set; }
        public string GiverName { get; set; } = string.Empty;
        public NpcQuestType Type { get; set; }
        public string TargetId { get; set; } = string.Empty;
        public string TargetLabel { get; set; } = string.Empty;
        public int TargetAmount { get; set; } = 1;
        public int CurrentProgress { get; set; }
        public int RewardCash { get; set; } = 150;
        public string Description { get; set; } = string.Empty;
        public float DestX { get; set; }
        public float DestY { get; set; }
        public float DestZ { get; set; }
        public long AcceptedAtMs { get; set; }
    }

    public enum NpcCompanionMode
    {
        None = 0,
        Following = 1,
        Waiting = 2,
        Guarding = 3,
        DrivingToWaypoint = 4,
        StayingAtSafehouse = 5
    }

    /// <summary>
    /// Represents a selectable cash or inventory item option in the NPC Give Picker.
    /// </summary>
    public readonly struct NpcGiveChoice
    {
        public NpcGiveChoice(bool isCash, int slot, string defName, string label, int amount, int healAmount = 0)
        {
            IsCash = isCash;
            Slot = slot;
            DefName = defName ?? string.Empty;
            Label = label ?? string.Empty;
            Amount = Math.Max(1, amount);
            HealAmount = Math.Max(0, healAmount);
        }

        public bool IsCash { get; }

        public int Slot { get; }

        public string DefName { get; }

        public string Label { get; }

        public int Amount { get; }

        public int HealAmount { get; }
    }

    /// <summary>
    /// Pure-C# environmental and social snapshot of a target NPC at interaction time.
    /// Designed to drive offline interaction logic (Phase 1) and later serialize directly
    /// as LLM context input (Phase 2) without changing gameplay interfaces.
    /// </summary>
    public sealed class NpcContextSnapshot
    {
        public int PedHandle { get; set; }
        public uint ModelHash { get; set; }
        public NpcArchetype Archetype { get; set; }
        public NpcSocioTier SocioTier { get; set; } = NpcSocioTier.Low;
        public NpcPersonalityTrait Personality { get; set; }
        public bool IsFemale { get; set; }
        public string NpcName { get; set; } = string.Empty;
        public string NpcOccupation { get; set; } = string.Empty;
        public string NpcSpeakingStyle { get; set; } = string.Empty;
        public string NpcQuirk { get; set; } = string.Empty;
        public NpcMood Mood { get; set; } = NpcMood.Neutral;
        public string ZoneCode { get; set; } = string.Empty;
        public string ZoneDisplayName { get; set; } = string.Empty;
        public string StreetName { get; set; } = string.Empty;
        public int HourOfDay { get; set; } = 12;
        public string WeatherName { get; set; } = "Clear";
        public int PlayerWantedLevel { get; set; }
        public int PlayerHealthPercent { get; set; } = 100;
        public bool PlayerIsInjured { get; set; }
        public bool PlayerIsAiming { get; set; }
        public int NpcHealthPercent { get; set; } = 100;
        public string RecentWorldIncident { get; set; } = string.Empty;
        public bool PlayerHasWeapon { get; set; }
        public bool PlayerHasFirearm { get; set; }
        public string PlayerWeaponName { get; set; } = string.Empty;
        public bool NpcHasWeapon { get; set; }
        public string NpcWeaponName { get; set; } = string.Empty;
        public bool HasBeenExtorted { get; set; }
        public bool CashAlreadyTaken { get; set; }
        public bool IsRobberyLatchActive { get; set; }
        public int NearbyBystanderCount { get; set; }
        public int ZoneHeatLevel { get; set; }
        public bool PlayerHasNearbyVehicle { get; set; }
        public string PlayerVehicleName { get; set; } = string.Empty;
        public bool PlayerVehicleDamaged { get; set; }
        public bool PlayerHasWaypoint { get; set; }
        public int NpcPocketCash { get; set; }
        public int NpcTransferSpent { get; set; }
        public string NpcInventorySummary { get; set; } = string.Empty;
        public int PlayerCash { get; set; }
        public int PlayerBankBalance { get; set; }
        public bool PlayerHasPhone { get; set; }
        public string PlayerInventorySummary { get; set; } = string.Empty;
        public string NpcMemorySummary { get; set; } = string.Empty;
        public bool IsSavedContact { get; set; }
        public bool ArrivedByPhoneMeetup { get; set; }
        public bool NpcHasPhone { get; set; } = true;
        public bool HasActiveQuestWithThisNpc { get; set; }
        public bool HasAnyActiveQuest { get; set; }
        public string ActiveQuestSummary { get; set; } = string.Empty;
        public string NpcAssignedTaskSummary { get; set; } = string.Empty;
        public bool IsCompanion { get; set; }
        public bool IsCoercedFollowing { get; set; }
        public bool IsWaiting { get; set; }
        public bool IsGuarding { get; set; }
        public bool IsDrivingToWaypoint { get; set; }
        public bool IsSurrendered { get; set; }
        public bool IsRestrained { get; set; }
        public bool IsBeingCarried { get; set; }
        public bool IsWounded { get; set; }
        public bool IsDead { get; set; }
        public int ActiveCompanionCount { get; set; }
        public int TrustScore { get; set; }
        public NpcRelationshipStage RelationshipStage { get; set; }
        public int AffectionScore { get; set; }
        public bool IsInsidePlayerSafehouse { get; set; }
        public NpcPedSocialGroup SocialGroup { get; set; } = NpcPedSocialGroup.StreetUrban;
        public bool IsCompanionInVehicle { get; set; }
        public bool IsCompanionAggressive { get; set; }
        public bool IsStayingAtSafehouse { get; set; }
        public bool AllowFreeChat { get; set; } = true;
    }

    /// <summary>
    /// Single turn in a short-term rolling chat history between the player and a specific NPC.
    /// </summary>
    public readonly struct NpcChatTurn
    {
        public NpcChatTurn(bool isPlayer, string text)
        {
            IsPlayer = isPlayer;
            Text = text ?? string.Empty;
        }

        public bool IsPlayer { get; }

        public string Text { get; }
    }

    /// <summary>
    /// Structured result of an NPC interaction command (offline or AI-generated).
    /// </summary>
    public readonly struct NpcInteractionOutcome
    {
        public NpcInteractionOutcome(
            string replyText,
            string speechName,
            NpcCommandIntent resolvedAction,
            int cashHandedOver = 0,
            int trustDelta = 0,
            NpcMood? updatedMood = null,
            string giftItemDefName = null,
            int giftItemAmount = 0,
            string memoryNote = null,
            NpcQuestOffer? questOffer = null,
            NpcAssignedTaskInfo? assignedTask = null,
            NpcTradeProposal? tradeProposal = null,
            int affectionDelta = 0,
            NpcRelationshipStage? relationshipStageOverride = null)
        {
            ReplyText = replyText ?? string.Empty;
            SpeechName = speechName ?? string.Empty;
            ResolvedAction = resolvedAction;
            CashHandedOver = Math.Max(0, cashHandedOver);
            TrustDelta = trustDelta;
            UpdatedMood = updatedMood;
            GiftItemDefName = giftItemDefName ?? string.Empty;
            GiftItemAmount = Math.Max(0, giftItemAmount);
            MemoryNote = memoryNote ?? string.Empty;
            QuestOffer = questOffer;
            AssignedTask = assignedTask;
            TradeProposal = tradeProposal;
            AffectionDelta = affectionDelta;
            RelationshipStageOverride = relationshipStageOverride;
        }

        public string ReplyText { get; }

        public string SpeechName { get; }

        public NpcCommandIntent ResolvedAction { get; }

        public int CashHandedOver { get; }

        public int TrustDelta { get; }

        public NpcMood? UpdatedMood { get; }

        public string GiftItemDefName { get; }

        public int GiftItemAmount { get; }

        public string MemoryNote { get; }

        public NpcQuestOffer? QuestOffer { get; }

        public NpcAssignedTaskInfo? AssignedTask { get; }

        public NpcTradeProposal? TradeProposal { get; }

        public int AffectionDelta { get; }

        public NpcRelationshipStage? RelationshipStageOverride { get; }
    }

    /// <summary>
    /// Describes one quick-menu option displayed in the RDR2-style NPC interaction overlay.
    /// </summary>
    public readonly struct NpcCommandOption
    {
        public NpcCommandOption(NpcCommandIntent intent, string label, bool isHostile = false)
        {
            Intent = intent;
            Label = label ?? string.Empty;
            IsHostile = isHostile;
        }

        public NpcCommandIntent Intent { get; }

        public string Label { get; }

        public bool IsHostile { get; }
    }

    /// <summary>
    /// Runtime state for an NPC companion currently following or waiting for the player.
    /// </summary>
    public sealed class NpcCompanionRecord
    {
        public int PedHandle { get; set; }
        public NpcArchetype Archetype { get; set; }
        public NpcPersonalityTrait Personality { get; set; }
        public NpcCompanionMode Mode { get; set; } = NpcCompanionMode.Following;
        public int TrustScore { get; set; }
        public long LastTaskRefreshMs { get; set; }
        public int LastAssignedVehicleHandle { get; set; }
        public bool IsAggressiveCombat { get; set; }
    }

    public static class NpcInteractionLabels
    {
        public static string ArchetypeName(NpcArchetype archetype)
        {
            switch (archetype)
            {
                case NpcArchetype.Worker:
                    return "Pekerja";
                case NpcArchetype.GangMember:
                    return "Anggota Geng";
                case NpcArchetype.Security:
                    return "Keamanan";
                case NpcArchetype.Police:
                    return "Petugas LSPD";
                default:
                    return "Warga";
            }
        }

        public static string PersonalityName(NpcPersonalityTrait trait)
        {
            switch (trait)
            {
                case NpcPersonalityTrait.Friendly:
                    return "Ramah";
                case NpcPersonalityTrait.Chill:
                    return "Santai";
                case NpcPersonalityTrait.Nervous:
                    return "Gugup";
                case NpcPersonalityTrait.Hostile:
                    return "Keras";
                default:
                    return "Santai";
            }
        }

        public static string MoodName(NpcMood mood)
        {
            switch (mood)
            {
                case NpcMood.Friendly:
                    return "Ramah";
                case NpcMood.Happy:
                    return "Senang";
                case NpcMood.Annoyed:
                    return "Kesal";
                case NpcMood.Scared:
                    return "Takut";
                case NpcMood.Hostile:
                    return "Marah";
                default:
                    return "Netral";
            }
        }

        public static string TrustTierName(int trustScore)
        {
            if (trustScore >= 50) return "Akrab";
            if (trustScore >= 20) return "Percaya";
            if (trustScore > 0) return "Cukup Baik";
            if (trustScore <= -40) return "Bermusuhan";
            if (trustScore <= -15) return "Curiga";
            return "Asing";
        }

        public static string FormatSpeakerTitle(NpcContextSnapshot ctx)
        {
            if (ctx == null)
            {
                return "WARGA";
            }

            if (!string.IsNullOrWhiteSpace(ctx.NpcName))
            {
                string role = !string.IsNullOrWhiteSpace(ctx.NpcOccupation)
                    ? ctx.NpcOccupation
                    : ArchetypeName(ctx.Archetype);
                return (ctx.NpcName + " - " + role).ToUpperInvariant();
            }

            return ArchetypeName(ctx.Archetype).ToUpperInvariant()
                + " - "
                + PersonalityName(ctx.Personality).ToUpperInvariant();
        }

        public static string FormatZoneName(string zoneCode)
        {
            if (string.IsNullOrWhiteSpace(zoneCode))
            {
                return "Los Santos";
            }

            switch (zoneCode.Trim().ToUpperInvariant())
            {
                case "MIRR": return "Mirror Park";
                case "DOWNT":
                case "DTVINE": return "Downtown";
                case "VINE":
                case "WVINE": return "Vinewood";
                case "DELPE":
                case "BEACH": return "Del Perro";
                case "VESPU":
                case "VESP": return "Vespucci";
                case "STRAW": return "Strawberry";
                case "DAVIS": return "Davis";
                case "RANCHO": return "Rancho";
                case "LMESA": return "La Mesa";
                case "SANDY": return "Sandy Shores";
                case "PALETO": return "Paleto Bay";
                case "ROCKF": return "Rockford Hills";
                case "HAWICK": return "Hawick";
                case "ALTA": return "Alta";
                case "AIRP": return "LSIA";
                case "HARMO": return "Harmony";
                default: return "Los Santos";
            }
        }
    }
}
