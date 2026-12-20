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
    /// Status of the back-room combination safe cracking minigame.
    /// </summary>
    public enum SafeCrackStatus
    {
        Idle = 0,
        Active = 1,
        Unlocked = 2,
        FailedTimeout = 3,
        Cancelled = 4
    }

    /// <summary>
    /// Outcome of pressing the lock/confirm button on the safe dial.
    /// </summary>
    public enum SafePinAttemptResult
    {
        Ignored = 0,
        Miss = 1,
        PinUnlocked = 2,
        SafeUnlocked = 3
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

            Random r = rng ?? new Random();
            return r.Next(safeMin, safeMax + 1);
        }
    }

    /// <summary>
    /// Pure-C# combination dial safe-cracking minigame state machine (Tahap 2).
    /// Supports 3-4 pin combinations, alternating CW/CCW direction hints, sweet-spot
    /// proximity feedback, fine-control turning, and miss time penalties.
    /// </summary>
    public sealed class SafeCrackMinigameState
    {
        public const float DialMax = 100f;
        public const float NormalTurnSpeedPerSec = 36f;
        public const float FineTurnSpeedPerSec = 13f;
        public const float SweetSpotTolerance = 3.5f;
        public const long MissTimePenaltyMs = 3000;
        public const long DefaultThreePinTimeMs = 45000;
        public const long DefaultFourPinTimeMs = 55000;

        private int[] _targets = Array.Empty<int>();
        private bool[] _unlocked = Array.Empty<bool>();

        public SafeCrackStatus Status { get; private set; } = SafeCrackStatus.Idle;

        public float CurrentDial { get; private set; }

        public int CurrentPinIndex { get; private set; }

        public long TimeLimitMs { get; private set; }

        public long TimeRemainingMs { get; private set; }

        public int MissCount { get; private set; }

        public IReadOnlyList<int> Targets => _targets;

        public IReadOnlyList<bool> UnlockedPins => _unlocked;

        public int PinCount => _targets.Length;

        /// <summary>True when the active pin expects clockwise (right / D) rotation.</summary>
        public bool ExpectsClockwise => (CurrentPinIndex % 2) == 0;

        public int ActiveTarget =>
            CurrentPinIndex >= 0 && CurrentPinIndex < _targets.Length ? _targets[CurrentPinIndex] : 0;

        public void Start(int pinCount, long? timeLimitMs = null, Random rng = null, int[] fixedTargets = null)
        {
            int count = Math.Max(3, Math.Min(4, pinCount));
            Random r = rng ?? new Random();

            _targets = new int[count];
            _unlocked = new bool[count];
            for (int i = 0; i < count; i++)
            {
                if (fixedTargets != null && i < fixedTargets.Length)
                {
                    _targets[i] = WrapInt(fixedTargets[i]);
                }
                else
                {
                    int candidate = r.Next(8, 92);
                    // Ensure consecutive pins are at least 18 units apart so the dial feels tactile.
                    if (i > 0 && CircularDistance(candidate, _targets[i - 1]) < 18f)
                    {
                        candidate = WrapInt(candidate + 35);
                    }

                    _targets[i] = candidate;
                }
            }

            CurrentDial = 0f;
            CurrentPinIndex = 0;
            MissCount = 0;
            TimeLimitMs = timeLimitMs ?? (count >= 4 ? DefaultFourPinTimeMs : DefaultThreePinTimeMs);
            TimeRemainingMs = TimeLimitMs;
            Status = SafeCrackStatus.Active;
        }

        public void Cancel()
        {
            if (Status == SafeCrackStatus.Active)
            {
                Status = SafeCrackStatus.Cancelled;
            }
        }

        public void Step(long dtMs, float turnInput, bool fineControl)
        {
            if (Status != SafeCrackStatus.Active || dtMs <= 0)
            {
                return;
            }

            TimeRemainingMs = Math.Max(0, TimeRemainingMs - dtMs);
            if (TimeRemainingMs <= 0)
            {
                Status = SafeCrackStatus.FailedTimeout;
                return;
            }

            if (Math.Abs(turnInput) > 0.001f)
            {
                float clamped = Math.Max(-1f, Math.Min(1f, turnInput));
                float speed = fineControl ? FineTurnSpeedPerSec : NormalTurnSpeedPerSec;
                float delta = clamped * speed * (dtMs / 1000f);
                CurrentDial = WrapFloat(CurrentDial + delta);
            }
        }

        public bool IsInSweetSpot()
        {
            if (Status != SafeCrackStatus.Active || CurrentPinIndex >= _targets.Length)
            {
                return false;
            }

            return CircularDistance(CurrentDial, _targets[CurrentPinIndex]) <= SweetSpotTolerance;
        }

        /// <summary>
        /// Normalized 0..1 proximity to the current target sweet-spot (1.0 = dead center).
        /// </summary>
        public float GetProximity01()
        {
            if (Status != SafeCrackStatus.Active || CurrentPinIndex >= _targets.Length)
            {
                return 0f;
            }

            float dist = CircularDistance(CurrentDial, _targets[CurrentPinIndex]);
            const float senseRadius = 22f;
            if (dist >= senseRadius)
            {
                return 0f;
            }

            return Math.Max(0f, Math.Min(1f, 1f - dist / senseRadius));
        }

        public SafePinAttemptResult TryLockCurrentPin()
        {
            if (Status != SafeCrackStatus.Active || CurrentPinIndex >= _targets.Length)
            {
                return SafePinAttemptResult.Ignored;
            }

            if (IsInSweetSpot())
            {
                _unlocked[CurrentPinIndex] = true;
                CurrentPinIndex++;
                if (CurrentPinIndex >= _targets.Length)
                {
                    Status = SafeCrackStatus.Unlocked;
                    return SafePinAttemptResult.SafeUnlocked;
                }

                return SafePinAttemptResult.PinUnlocked;
            }

            MissCount++;
            TimeRemainingMs = Math.Max(0, TimeRemainingMs - MissTimePenaltyMs);
            CurrentDial = WrapFloat(CurrentDial + (ExpectsClockwise ? -8f : 8f));
            if (TimeRemainingMs <= 0)
            {
                Status = SafeCrackStatus.FailedTimeout;
            }

            return SafePinAttemptResult.Miss;
        }

        public static float CircularDistance(float a, float b)
        {
            float diff = Math.Abs(WrapFloat(a) - WrapFloat(b));
            return Math.Min(diff, DialMax - diff);
        }

        private static float WrapFloat(float v)
        {
            float m = v % DialMax;
            return m < 0f ? m + DialMax : m;
        }

        private static int WrapInt(int v)
        {
            int m = v % 100;
            return m < 0 ? m + 100 : m;
        }
    }
}
