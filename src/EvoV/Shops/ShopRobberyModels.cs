using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace EvoV.Shops
{
    /// <summary>
    /// Live behavioral state of a store clerk during normal service or an active holdup.
    /// </summary>
    public enum ClerkRobberyState
    {
        Calm = 0,
        Intimidated = 1,
        Surrendered = 2,
        Fleeing = 3,
        Incapacitated = 4
    }

    /// <summary>
    /// Persisted per-store robbery state saved per character profile so cooldowns
    /// survive reloads and prevent farming.
    /// </summary>
    [DataContract]
    public sealed class ShopRobberyStoreState
    {
        public const long DefaultCooldownSeconds = 900; // 15 minutes real-time

        [DataMember]
        public string StoreId { get; set; } = string.Empty;

        [DataMember]
        public long LastRobbedUnixSeconds { get; set; }

        [DataMember]
        public long CooldownDurationSeconds { get; set; } = DefaultCooldownSeconds;

        [DataMember]
        public bool SafeCracked { get; set; }

        [DataMember]
        public bool AlarmTriggered { get; set; }

        [DataMember]
        public bool ClerkKilled { get; set; }

        public bool IsOnCooldown(long nowUnixSeconds)
        {
            return RemainingCooldownSeconds(nowUnixSeconds) > 0;
        }

        public long RemainingCooldownSeconds(long nowUnixSeconds)
        {
            if (LastRobbedUnixSeconds <= 0)
            {
                return 0;
            }

            long duration = CooldownDurationSeconds > 0 ? CooldownDurationSeconds : DefaultCooldownSeconds;
            long expiresAt = LastRobbedUnixSeconds + duration;
            long remaining = expiresAt - nowUnixSeconds;
            return remaining > 0 ? remaining : 0;
        }
    }

    /// <summary>
    /// Root JSON container for per-profile store robbery states.
    /// </summary>
    [DataContract]
    public sealed class ShopRobberyPersistenceData
    {
        [DataMember]
        public List<ShopRobberyStoreState> Stores { get; set; } = new List<ShopRobberyStoreState>();

        public ShopRobberyStoreState Find(string storeId)
        {
            if (string.IsNullOrWhiteSpace(storeId) || Stores == null)
            {
                return null;
            }

            for (int i = 0; i < Stores.Count; i++)
            {
                ShopRobberyStoreState entry = Stores[i];
                if (entry != null && string.Equals(entry.StoreId, storeId, StringComparison.OrdinalIgnoreCase))
                {
                    return entry;
                }
            }

            return null;
        }

        public ShopRobberyStoreState GetOrCreate(string storeId)
        {
            ShopRobberyStoreState existing = Find(storeId);
            if (existing != null)
            {
                return existing;
            }

            if (Stores == null)
            {
                Stores = new List<ShopRobberyStoreState>();
            }

            var created = new ShopRobberyStoreState { StoreId = storeId ?? string.Empty };
            Stores.Add(created);
            return created;
        }

        public bool IsStoreOnCooldown(string storeId, long nowUnixSeconds)
        {
            ShopRobberyStoreState entry = Find(storeId);
            return entry != null && entry.IsOnCooldown(nowUnixSeconds);
        }

        public long GetRemainingCooldownSeconds(string storeId, long nowUnixSeconds)
        {
            ShopRobberyStoreState entry = Find(storeId);
            return entry != null ? entry.RemainingCooldownSeconds(nowUnixSeconds) : 0;
        }

        public void RecordRobbery(
            string storeId,
            long nowUnixSeconds,
            bool safeCracked,
            bool alarmTriggered,
            bool clerkKilled,
            long cooldownSeconds = ShopRobberyStoreState.DefaultCooldownSeconds)
        {
            ShopRobberyStoreState entry = GetOrCreate(storeId);
            entry.LastRobbedUnixSeconds = nowUnixSeconds;
            entry.CooldownDurationSeconds = cooldownSeconds > 0 ? cooldownSeconds : ShopRobberyStoreState.DefaultCooldownSeconds;
            entry.SafeCracked = safeCracked;
            entry.AlarmTriggered = alarmTriggered;
            entry.ClerkKilled = clerkKilled;
        }
    }

    /// <summary>
    /// Pure-C# state machine for an active convenience-store holdup: tracks clerk fear,
    /// register emptying progress, intimidation shot boosts, manual register forcing,
    /// silent-alarm timing, and dirty-money payout rolls.
    /// </summary>
    public sealed class ActiveRobberySession
    {
        public const string RobberyRewardItemName = "dirty_money";
        public const long ClerkRegisterEmptyMs = 10000;
        public const long ManualRegisterCrackMs = 8000;
        public const long LockpickRegisterCrackMs = 4500;
        public const string LockpickItemName = "lockpick";
        public const double LockpickBreakChanceOnMistakeFail = 0.70;
        public const double LockpickBreakChanceOnTimeout = 0.40;

        public static bool ShouldBreakLockpickOnFailure(double roll0To1, bool timedOut)
        {
            double clamped = roll0To1 < 0.0 ? 0.0 : (roll0To1 > 1.0 ? 1.0 : roll0To1);
            double threshold = timedOut ? LockpickBreakChanceOnTimeout : LockpickBreakChanceOnMistakeFail;
            return clamped < threshold;
        }
        public const long SilentAlarmDelayMs = 7000;
        public const long AimGraceBeforeFleeMs = 4500;
        public const float IntimidationShotBoost = 0.18f;
        public const int MaxIntimidationBoosts = 3;

        public ActiveRobberySession(ShopLocation store, long startedAtMs)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            StartedAtMs = startedAtMs;
            ClerkState = ClerkRobberyState.Intimidated;
        }

        public ShopLocation Store { get; }

        public long StartedAtMs { get; }

        public ClerkRobberyState ClerkState { get; private set; }

        public float RegisterProgress { get; private set; }

        public bool RegisterLooted { get; private set; }

        public bool SafeLooted { get; private set; }

        public bool AlarmTriggered { get; private set; }

        public bool LethalEscalation { get; private set; }

        public int IntimidationBoostsUsed { get; private set; }

        public long AlarmElapsedMs { get; private set; }

        public long AimLostElapsedMs { get; private set; }

        public bool ShouldTriggerAlarmNow { get; private set; }

        public bool ConsumeAlarmTrigger()
        {
            if (!ShouldTriggerAlarmNow)
            {
                return false;
            }

            ShouldTriggerAlarmNow = false;
            return true;
        }

        /// <summary>
        /// Advances the holdup state machine by <paramref name="dtMs"/>.
        /// Returns true on the exact tick the cash register finishes emptying.
        /// </summary>
        public bool Step(
            long dtMs,
            bool playerAimingAtClerkOrCounter,
            bool playerForcingRegister,
            bool playerHasLockpick,
            bool clerkAlive)
        {
            if (dtMs <= 0)
            {
                return false;
            }

            if (!clerkAlive && ClerkState != ClerkRobberyState.Incapacitated)
            {
                ClerkState = ClerkRobberyState.Incapacitated;
                TriggerAlarm(lethal: true);
            }

            if (!AlarmTriggered)
            {
                AlarmElapsedMs += dtMs;
                if (AlarmElapsedMs >= SilentAlarmDelayMs)
                {
                    TriggerAlarm(lethal: false);
                }
            }

            if (RegisterLooted)
            {
                return false;
            }

            if (ClerkState == ClerkRobberyState.Intimidated)
            {
                if (playerAimingAtClerkOrCounter)
                {
                    AimLostElapsedMs = 0;
                    RegisterProgress = Math.Min(1f, RegisterProgress + dtMs / (float)ClerkRegisterEmptyMs);
                }
                else
                {
                    AimLostElapsedMs += dtMs;
                    if (AimLostElapsedMs >= AimGraceBeforeFleeMs)
                    {
                        ClerkState = ClerkRobberyState.Fleeing;
                        TriggerAlarm(lethal: false);
                    }
                }
            }
            else if ((ClerkState == ClerkRobberyState.Incapacitated || ClerkState == ClerkRobberyState.Fleeing)
                     && playerForcingRegister)
            {
                long duration = playerHasLockpick ? LockpickRegisterCrackMs : ManualRegisterCrackMs;
                RegisterProgress = Math.Min(1f, RegisterProgress + dtMs / (float)duration);
            }

            if (RegisterProgress >= 1f)
            {
                RegisterProgress = 1f;
                RegisterLooted = true;
                if (ClerkState == ClerkRobberyState.Intimidated)
                {
                    ClerkState = ClerkRobberyState.Surrendered;
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Applies an intimidation gunshot inside the store: boosts clerk emptying speed
        /// up to <see cref="MaxIntimidationBoosts"/> times and triggers the alarm immediately.
        /// </summary>
        public bool NotifyIntimidationShot()
        {
            TriggerAlarm(lethal: false);
            if (RegisterLooted || ClerkState != ClerkRobberyState.Intimidated || IntimidationBoostsUsed >= MaxIntimidationBoosts)
            {
                return false;
            }

            IntimidationBoostsUsed++;
            RegisterProgress = Math.Min(1f, RegisterProgress + IntimidationShotBoost);
            if (RegisterProgress >= 1f)
            {
                RegisterLooted = true;
                ClerkState = ClerkRobberyState.Surrendered;
                return true;
            }

            return false;
        }

        public void NotifyClerkKilled()
        {
            ClerkState = ClerkRobberyState.Incapacitated;
            TriggerAlarm(lethal: true);
        }

        public void MarkSafeLooted()
        {
            SafeLooted = true;
            TriggerAlarm(lethal: false);
        }

        /// <summary>
        /// Marks the cash register as looted immediately after completing the manual
        /// register-forcing minigame.
        /// </summary>
        public bool CompleteRegisterLoot()
        {
            if (RegisterLooted)
            {
                return false;
            }

            RegisterProgress = 1f;
            RegisterLooted = true;
            TriggerAlarm(lethal: false);
            return true;
        }

        public int RollRegisterPayout(Random rng = null)
        {
            return RollRange(Store.RegisterPayoutMin, Store.RegisterPayoutMax, rng);
        }

        public int RollSafePayout(Random rng = null)
        {
            return RollRange(Store.SafePayoutMin, Store.SafePayoutMax, rng);
        }

        private void TriggerAlarm(bool lethal)
        {
            if (lethal)
            {
                LethalEscalation = true;
            }

            if (!AlarmTriggered || (lethal && !ShouldTriggerAlarmNow))
            {
                AlarmTriggered = true;
                ShouldTriggerAlarmNow = true;
            }
        }

        private static int RollRange(int min, int max, Random rng)
        {
            int safeMin = Math.Max(1, min);
            int safeMax = Math.Max(safeMin, max);
            if (safeMin == safeMax)
            {
                return safeMin;
            }

            Random r = rng ?? EvoV.Core.SharedRng.Instance;
            return r.Next(safeMin, safeMax + 1);
        }
    }
}
