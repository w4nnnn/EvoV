using System;
using System.Collections.Generic;

namespace EvoV.Inventory
{
    /// <summary>Semantic category of an instant bottom-center item toast notification.</summary>
    public enum ItemToastKind
    {
        Used = 0,
        Equipped = 1,
        Holstered = 2,
        Dropped = 3,
        Received = 4,
        Cancelled = 5
    }

    /// <summary>Category of a timed player item/weapon action with progress bar and animation.</summary>
    public enum ItemActionCategory
    {
        None = 0,
        Medical = 1,
        Armor = 2,
        Eat = 3,
        Drink = 4,
        Reload = 5
    }

    /// <summary>Outcome of one tick of <see cref="ItemActionProgress"/>.</summary>
    public enum ItemActionTickResult
    {
        Idle = 0,
        InProgress = 1,
        Completed = 2,
        Cancelled = 3
    }

    /// <summary>Immutable visual + animation specification for a timed item action.</summary>
    public readonly struct ItemActionSpec
    {
        public const int UpperBodyLoopAnimFlag = 49; // Loop (1) | UpperBodyOnly (16) | AllowRotation (32)

        public ItemActionSpec(
            ItemActionCategory category,
            long durationMs,
            string progressLabel,
            string animDict,
            string animClip,
            int animFlag)
        {
            Category = category;
            DurationMs = durationMs;
            ProgressLabel = progressLabel ?? string.Empty;
            AnimDict = animDict ?? string.Empty;
            AnimClip = animClip ?? string.Empty;
            AnimFlag = animFlag;
        }

        public ItemActionCategory Category { get; }
        public long DurationMs { get; }
        public string ProgressLabel { get; }
        public string AnimDict { get; }
        public string AnimClip { get; }
        public int AnimFlag { get; }

        public bool HasScriptedAnimation => !string.IsNullOrEmpty(AnimDict) && !string.IsNullOrEmpty(AnimClip);

        /// <summary>
        /// Maps a consumable <see cref="ItemDef"/> to its timed progress bar and GTA V
        /// base-game upper-body animation spec.
        /// </summary>
        public static ItemActionSpec ResolveConsumable(ItemDef def)
        {
            if (def == null)
            {
                return new ItemActionSpec(ItemActionCategory.None, 0, string.Empty, string.Empty, string.Empty, 0);
            }

            string name = (def.Name ?? string.Empty).Trim().ToLowerInvariant();
            string label = string.IsNullOrWhiteSpace(def.Label) ? def.Name : def.Label.Trim();

            // 1. Armor
            if (def.ArmorAmount > 0 || name == "armor" || name.Contains("armor") || name.Contains("vest"))
            {
                return new ItemActionSpec(
                    ItemActionCategory.Armor,
                    durationMs: 3200,
                    progressLabel: $"Memasang {label}...",
                    animDict: "clothingshirt",
                    animClip: "try_shirt_positive_d",
                    animFlag: UpperBodyLoopAnimFlag);
            }

            // 2. Drink
            if (name == "water" || name == "coffee" || name == "energy_drink" || name == "cola" ||
                name.Contains("drink") || name.Contains("water") || name.Contains("coffee"))
            {
                return new ItemActionSpec(
                    ItemActionCategory.Drink,
                    durationMs: 2000,
                    progressLabel: $"Meminum {label}...",
                    animDict: "mp_player_intdrink",
                    animClip: "loop_bottle",
                    animFlag: UpperBodyLoopAnimFlag);
            }

            // 3. Eat
            if (name == "burger" || name == "snack" || name == "sandwich" ||
                name.Contains("burger") || name.Contains("snack") || name.Contains("food"))
            {
                long eatDuration = name == "burger" || name == "sandwich" ? 2400 : 1800;
                return new ItemActionSpec(
                    ItemActionCategory.Eat,
                    durationMs: eatDuration,
                    progressLabel: $"Memakan {label}...",
                    animDict: "mp_player_inteat@burger",
                    animClip: "mp_player_int_eat_burger",
                    animFlag: UpperBodyLoopAnimFlag);
            }

            // 4. Medical (medkit, bandage, painkillers, or any other healing consumable)
            if (name == "medkit" || name == "firstaid")
            {
                return new ItemActionSpec(
                    ItemActionCategory.Medical,
                    durationMs: 4000,
                    progressLabel: $"Menggunakan {label}...",
                    animDict: "missmic4",
                    animClip: "michael_tux_fidget",
                    animFlag: UpperBodyLoopAnimFlag);
            }

            if (name == "painkillers")
            {
                return new ItemActionSpec(
                    ItemActionCategory.Medical,
                    durationMs: 1800,
                    progressLabel: $"Meminum {label}...",
                    animDict: "mp_player_intdrink",
                    animClip: "loop_bottle",
                    animFlag: UpperBodyLoopAnimFlag);
            }

            return new ItemActionSpec(
                ItemActionCategory.Medical,
                durationMs: 2600,
                progressLabel: $"Menggunakan {label}...",
                animDict: "missmic4",
                animClip: "michael_tux_fidget",
                animFlag: UpperBodyLoopAnimFlag);
        }

        /// <summary>
        /// Resolves an estimated reload progress duration (ms) for a firearm so the reload
        /// progress bar ramps smoothly while GTA V's native reload animation plays.
        /// </summary>
        public static long ResolveReloadDurationMs(ItemDef weaponDef)
        {
            string name = (weaponDef?.Name ?? string.Empty).Trim().ToLowerInvariant();
            switch (name)
            {
                case "pistol":
                case "microsmg":
                    return 1400;
                case "smg":
                    return 1700;
                case "carbine":
                case "assaultrifle":
                case "sniperrifle":
                    return 2100;
                case "pumpshotgun":
                    return 2400;
                default:
                    return 1600;
            }
        }

        /// <summary>Formats a concise effect summary for the post-use toast (e.g. "+25 HP / +45 Lapar").</summary>
        public static string FormatConsumableEffect(ItemDef def)
        {
            if (def == null)
            {
                return string.Empty;
            }

            var parts = new List<string>(5);
            if (def.HealAmount > 0)
            {
                parts.Add($"+{def.HealAmount} HP");
            }

            if (def.ArmorAmount > 0)
            {
                parts.Add($"+{def.ArmorAmount} AP");
            }

            if (def.HungerAmount != 0)
            {
                parts.Add(FormatSignedEffect(def.HungerAmount, "Lapar"));
            }

            if (def.ThirstAmount != 0)
            {
                parts.Add(FormatSignedEffect(def.ThirstAmount, "Haus"));
            }

            if (def.EnergyAmount != 0)
            {
                parts.Add(FormatSignedEffect(def.EnergyAmount, "Energi"));
            }

            return parts.Count > 0 ? string.Join(" / ", parts) : string.Empty;
        }

        private static string FormatSignedEffect(int delta, string label)
        {
            return delta > 0 ? $"+{delta} {label}" : $"{delta} {label}";
        }
    }

    /// <summary>One active toast notification entry rendered by the bottom-center HUD.</summary>
    public sealed class ItemToastEntry
    {
        public string DefName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string IconName { get; set; } = string.Empty;
        public string ItemType { get; set; } = ItemDef.TypeItem;
        public ItemToastKind Kind { get; set; }
        public string ActionBadge { get; set; } = string.Empty;
        public string DetailText { get; set; } = string.Empty;
        public int Count { get; set; } = 1;
        public long CreatedAtMs { get; set; }
        public long ExpiresAtMs { get; set; }
    }

    /// <summary>
    /// Bounded, pure-C# queue of bottom-center instant item toast notifications with
    /// deduplication/stacking for repeated actions and smooth fade-out math.
    /// </summary>
    public sealed class ItemToastQueue
    {
        public const long DefaultDurationMs = 2400;
        public const long FadeOutMs = 350;
        public const int MaxVisible = 3;

        private readonly List<ItemToastEntry> _entries = new List<ItemToastEntry>(MaxVisible + 1);

        public IReadOnlyList<ItemToastEntry> Entries => _entries;

        public void Clear()
        {
            _entries.Clear();
        }

        public void Push(
            long nowMs,
            string defName,
            string label,
            string iconName,
            string itemType,
            ItemToastKind kind,
            string actionBadge,
            string detailText = "",
            long durationMs = DefaultDurationMs)
        {
            Prune(nowMs);
            long safeDuration = durationMs > 0 ? durationMs : DefaultDurationMs;
            string safeDef = defName ?? string.Empty;
            string safeLabel = string.IsNullOrWhiteSpace(label) ? safeDef : label.Trim();

            bool isEquipToggle = kind == ItemToastKind.Equipped || kind == ItemToastKind.Holstered;
            if (isEquipToggle)
            {
                ItemToastKind opposite = kind == ItemToastKind.Equipped
                    ? ItemToastKind.Holstered
                    : ItemToastKind.Equipped;
                for (int i = _entries.Count - 1; i >= 0; i--)
                {
                    if (_entries[i].Kind == opposite &&
                        string.Equals(_entries[i].DefName, safeDef, StringComparison.OrdinalIgnoreCase))
                    {
                        _entries.RemoveAt(i);
                    }
                }
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                ItemToastEntry existing = _entries[i];
                if (existing.Kind == kind &&
                    string.Equals(existing.DefName, safeDef, StringComparison.OrdinalIgnoreCase))
                {
                    if (!isEquipToggle)
                    {
                        existing.Count++;
                    }
                    existing.ActionBadge = actionBadge ?? existing.ActionBadge;
                    existing.DetailText = string.IsNullOrEmpty(detailText)
                        ? (existing.Count > 1 ? $"x{existing.Count}" : string.Empty)
                        : detailText;
                    existing.CreatedAtMs = nowMs;
                    existing.ExpiresAtMs = nowMs + safeDuration;
                    return;
                }
            }

            if (_entries.Count >= MaxVisible)
            {
                _entries.RemoveAt(0);
            }

            _entries.Add(new ItemToastEntry
            {
                DefName = safeDef,
                Label = safeLabel,
                IconName = iconName ?? string.Empty,
                ItemType = string.IsNullOrEmpty(itemType) ? ItemDef.TypeItem : itemType,
                Kind = kind,
                ActionBadge = actionBadge ?? string.Empty,
                DetailText = detailText ?? string.Empty,
                Count = 1,
                CreatedAtMs = nowMs,
                ExpiresAtMs = nowMs + safeDuration
            });
        }

        public void Prune(long nowMs)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _entries[i].ExpiresAtMs)
                {
                    _entries.RemoveAt(i);
                }
            }
        }

        public static float ComputeAlpha(ItemToastEntry entry, long nowMs)
        {
            if (entry == null || nowMs >= entry.ExpiresAtMs)
            {
                return 0f;
            }

            long remaining = entry.ExpiresAtMs - nowMs;
            if (remaining >= FadeOutMs)
            {
                return 1f;
            }

            return Math.Max(0f, Math.Min(1f, (float)remaining / FadeOutMs));
        }
    }

    /// <summary>
    /// Pure progress and cancellation state machine for timed consumable usage (medical,
    /// armor, eat, drink). Cancels immediately on death/ragdoll, combat/shooting, sprint/jump,
    /// entering a blocked UI, missing slot item, or explicit cancel (Esc).
    /// </summary>
    public sealed class ItemActionProgress
    {
        private bool _awaitingAttackRelease;

        public bool IsActive { get; private set; }
        public int Slot { get; private set; } = -1;
        public string DefName { get; private set; } = string.Empty;
        public string Label { get; private set; } = string.Empty;
        public string IconName { get; private set; } = string.Empty;
        public string ItemType { get; private set; } = ItemDef.TypeConsumable;
        public ItemActionSpec Spec { get; private set; }
        public long StartedAtMs { get; private set; }
        public long DurationMs { get; private set; }
        public float Progress { get; private set; }

        public void Begin(int slot, ItemDef def, ItemActionSpec spec, long nowMs, bool requireAttackRelease = false)
        {
            if (slot < 0 || def == null || spec.DurationMs <= 0)
            {
                Cancel();
                return;
            }

            IsActive = true;
            _awaitingAttackRelease = requireAttackRelease;
            Slot = slot;
            DefName = def.Name ?? string.Empty;
            Label = string.IsNullOrWhiteSpace(def.Label) ? DefName : def.Label;
            IconName = def.IconName ?? string.Empty;
            ItemType = def.Type ?? ItemDef.TypeConsumable;
            Spec = spec;
            StartedAtMs = nowMs;
            DurationMs = spec.DurationMs;
            Progress = 0f;
        }

        public void Cancel()
        {
            IsActive = false;
            _awaitingAttackRelease = false;
            Slot = -1;
            DefName = string.Empty;
            Label = string.Empty;
            IconName = string.Empty;
            ItemType = ItemDef.TypeConsumable;
            Spec = default;
            StartedAtMs = 0;
            DurationMs = 0;
            Progress = 0f;
        }

        public ItemActionTickResult Tick(
            long nowMs,
            bool slotStillHasItem,
            bool playerDeadOrRagdoll,
            bool playerAttackingOrAiming,
            bool playerSprintingOrJumping,
            bool isBlocked,
            bool cancelRequested = false)
        {
            if (!IsActive)
            {
                return ItemActionTickResult.Idle;
            }

            bool cancelByAttack = playerAttackingOrAiming;
            if (_awaitingAttackRelease)
            {
                if (playerAttackingOrAiming)
                {
                    cancelByAttack = false;
                }
                else
                {
                    _awaitingAttackRelease = false;
                }
            }

            if (!slotStillHasItem ||
                playerDeadOrRagdoll ||
                cancelByAttack ||
                playerSprintingOrJumping ||
                isBlocked ||
                cancelRequested)
            {
                Cancel();
                return ItemActionTickResult.Cancelled;
            }

            long elapsed = nowMs >= StartedAtMs ? nowMs - StartedAtMs : 0L;
            Progress = Math.Max(0f, Math.Min(1f, (float)elapsed / DurationMs));
            if (elapsed >= DurationMs)
            {
                Progress = 1f;
                return ItemActionTickResult.Completed;
            }

            return ItemActionTickResult.InProgress;
        }
    }

    /// <summary>
    /// Pure timer/fade state machine for the Tab hotbar peek HUD.
    /// </summary>
    public sealed class HotbarPeekState
    {
        public const long DefaultVisibleDurationMs = 3000;
        public const long FadeOutMs = 350;

        public long VisibleUntilMs { get; private set; }

        public void Trigger(long nowMs, long durationMs = DefaultVisibleDurationMs)
        {
            long safeDuration = durationMs > 0 ? durationMs : DefaultVisibleDurationMs;
            VisibleUntilMs = Math.Max(VisibleUntilMs, nowMs + safeDuration);
        }

        public void Hide()
        {
            VisibleUntilMs = 0;
        }

        public bool IsVisible(long nowMs) => VisibleUntilMs > 0 && nowMs < VisibleUntilMs;

        public float ComputeAlpha(long nowMs)
        {
            if (!IsVisible(nowMs))
            {
                return 0f;
            }

            long remaining = VisibleUntilMs - nowMs;
            if (remaining >= FadeOutMs)
            {
                return 1f;
            }

            return Math.Max(0f, Math.Min(1f, (float)remaining / FadeOutMs));
        }
    }
}
