using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public enum NpcMenuCategory
    {
        Root = 0,
        Social = 1,
        Profession = 2,
        Tactical = 3
    }

    public readonly struct NpcMenuEntry
    {
        public NpcMenuEntry(
            string label,
            NpcCommandOption option,
            bool isSubmenu = false,
            NpcMenuCategory targetCategory = NpcMenuCategory.Root,
            bool isBack = false,
            bool isHostile = false,
            int submenuCount = 0)
        {
            Label = label ?? string.Empty;
            Option = option;
            IsSubmenu = isSubmenu;
            TargetCategory = targetCategory;
            IsBack = isBack;
            IsHostile = isHostile;
            SubmenuCount = submenuCount;
        }

        public string Label { get; }
        public NpcCommandOption Option { get; }
        public bool IsSubmenu { get; }
        public NpcMenuCategory TargetCategory { get; }
        public bool IsBack { get; }
        public bool IsHostile { get; }
        public int SubmenuCount { get; }
    }

    public readonly struct FloatingCardRect
    {
        public FloatingCardRect(float x, float y)
        {
            X = x;
            Y = y;
        }

        public float X { get; }
        public float Y { get; }
    }

    /// <summary>
    /// Pure-C# helper that groups flat NPC commands into sleek GTA 6-style world-space sub-menus
    /// and clamps floating card positions safely within viewport bounds.
    /// </summary>
    public static class NpcInteractionMenuBuilder
    {
        public static NpcMenuCategory ClassifyCategory(NpcCommandIntent intent)
        {
            switch (intent)
            {
                case NpcCommandIntent.FreeChat:
                case NpcCommandIntent.Frisk:
                case NpcCommandIntent.RestrainToggle:
                case NpcCommandIntent.CarryBody:
                case NpcCommandIntent.Follow:
                case NpcCommandIntent.WaitHere:
                case NpcCommandIntent.StayAtSafehouse:
                case NpcCommandIntent.EnterVehicle:
                case NpcCommandIntent.LeaveVehicle:
                case NpcCommandIntent.GiveOffer:
                case NpcCommandIntent.Trade:
                case NpcCommandIntent.Dismiss:
                    return NpcMenuCategory.Root;

                case NpcCommandIntent.Greet:
                case NpcCommandIntent.Compliment:
                case NpcCommandIntent.Hug:
                case NpcCommandIntent.Hangout:
                case NpcCommandIntent.Flirt:
                case NpcCommandIntent.AskToDate:
                case NpcCommandIntent.SpendIntimateTime:
                case NpcCommandIntent.BreakUp:
                case NpcCommandIntent.SaveContact:
                    return NpcMenuCategory.Social;

                case NpcCommandIntent.RequestHeal:
                case NpcCommandIntent.HireGuard:
                case NpcCommandIntent.AskRumor:
                case NpcCommandIntent.AskForJob:
                case NpcCommandIntent.CancelQuest:
                case NpcCommandIntent.DriveToWaypoint:
                case NpcCommandIntent.GuardArea:
                    return NpcMenuCategory.Profession;

                case NpcCommandIntent.ToggleCombatStance:
                case NpcCommandIntent.Bribe:
                case NpcCommandIntent.Intimidate:
                case NpcCommandIntent.ProvokeFight:
                case NpcCommandIntent.ForceKneel:
                    return NpcMenuCategory.Tactical;

                default:
                    return NpcMenuCategory.Root;
            }
        }

        public static string GetCategoryTitle(NpcMenuCategory category)
        {
            switch (category)
            {
                case NpcMenuCategory.Social:
                    return "SOSIAL & RELASI";
                case NpcMenuCategory.Profession:
                    return "PROFESI & MISI";
                case NpcMenuCategory.Tactical:
                    return "TAKTIS & AKSI";
                default:
                    return "UTAMA";
            }
        }

        public static IReadOnlyList<NpcMenuEntry> BuildEntries(
            IReadOnlyList<NpcCommandOption> commands,
            NpcMenuCategory activeCategory)
        {
            if (commands == null || commands.Count == 0)
            {
                return Array.Empty<NpcMenuEntry>();
            }

            if (activeCategory != NpcMenuCategory.Root)
            {
                var subEntries = new List<NpcMenuEntry>(commands.Count + 1);
                for (int i = 0; i < commands.Count; i++)
                {
                    NpcCommandOption opt = commands[i];
                    if (ClassifyCategory(opt.Intent) == activeCategory)
                    {
                        subEntries.Add(new NpcMenuEntry(opt.Label, opt, isHostile: opt.IsHostile));
                    }
                }

                subEntries.Add(new NpcMenuEntry("Kembali", default, isBack: true));
                return subEntries;
            }

            var rootEntries = new List<NpcMenuEntry>(10);
            int socialCount = 0;
            int professionCount = 0;
            int tacticalCount = 0;
            NpcCommandOption? dismissOption = null;

            for (int i = 0; i < commands.Count; i++)
            {
                NpcCommandOption opt = commands[i];
                if (opt.Intent == NpcCommandIntent.Dismiss)
                {
                    dismissOption = opt;
                    continue;
                }

                NpcMenuCategory cat = ClassifyCategory(opt.Intent);
                switch (cat)
                {
                    case NpcMenuCategory.Root:
                        rootEntries.Add(new NpcMenuEntry(opt.Label, opt, isHostile: opt.IsHostile));
                        break;
                    case NpcMenuCategory.Social:
                        socialCount++;
                        break;
                    case NpcMenuCategory.Profession:
                        professionCount++;
                        break;
                    case NpcMenuCategory.Tactical:
                        tacticalCount++;
                        break;
                }
            }

            if (socialCount > 0)
            {
                rootEntries.Add(new NpcMenuEntry(
                    "Sosial & Relasi",
                    default,
                    isSubmenu: true,
                    targetCategory: NpcMenuCategory.Social,
                    submenuCount: socialCount));
            }

            if (professionCount > 0)
            {
                rootEntries.Add(new NpcMenuEntry(
                    "Profesi & Misi",
                    default,
                    isSubmenu: true,
                    targetCategory: NpcMenuCategory.Profession,
                    submenuCount: professionCount));
            }

            if (tacticalCount > 0)
            {
                rootEntries.Add(new NpcMenuEntry(
                    "Taktis & Aksi",
                    default,
                    isSubmenu: true,
                    targetCategory: NpcMenuCategory.Tactical,
                    isHostile: true,
                    submenuCount: tacticalCount));
            }

            if (dismissOption.HasValue)
            {
                NpcCommandOption dis = dismissOption.Value;
                rootEntries.Add(new NpcMenuEntry(dis.Label, dis, isHostile: dis.IsHostile));
            }

            return rootEntries;
        }

        public static FloatingCardRect ComputeWorldSpaceCardPosition(
            float anchorX,
            float anchorY,
            float cardW,
            float cardH,
            float screenW,
            float screenH = 1080f)
        {
            const float horizontalOffset = 54f;
            const float marginX = 24f;
            const float marginTop = 24f;
            const float marginBottom = 48f;

            float x = anchorX + horizontalOffset;
            if (x + cardW > screenW - marginX)
            {
                x = anchorX - cardW - horizontalOffset;
            }

            float minX = marginX;
            float maxX = Math.Max(minX, screenW - cardW - marginX);
            if (x < minX) x = minX;
            if (x > maxX) x = maxX;

            float y = anchorY - cardH * 0.42f;
            float minY = marginTop;
            float maxY = Math.Max(minY, screenH - cardH - marginBottom);
            if (y < minY) y = minY;
            if (y > maxY) y = maxY;

            return new FloatingCardRect(x, y);
        }
    }
}
