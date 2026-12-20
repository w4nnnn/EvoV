using System;
using EvoV.Core;

namespace EvoV.Survival
{
    public enum SurvivalActivityState
    {
        Idle = 0,
        Walking = 1,
        InVehicle = 2,
        SprintingOrExerting = 3
    }

    public enum NeedSeverity
    {
        Well = 0,
        Normal = 1,
        Warning = 2,
        Critical = 3,
        Depleted = 4
    }

    public readonly struct SurvivalNeedsTickResult
    {
        public SurvivalNeedsTickResult(
            float hunger,
            float thirst,
            float energy,
            NeedSeverity hungerSeverity,
            NeedSeverity thirstSeverity,
            NeedSeverity energySeverity,
            int healthDrain,
            bool disableSprint,
            bool disableHealthRegen,
            bool boostStamina,
            bool enteredHungerWarning,
            bool enteredHungerCritical,
            bool enteredThirstWarning,
            bool enteredThirstCritical,
            bool enteredEnergyWarning,
            bool enteredEnergyCritical)
        {
            Hunger = hunger;
            Thirst = thirst;
            Energy = energy;
            HungerSeverity = hungerSeverity;
            ThirstSeverity = thirstSeverity;
            EnergySeverity = energySeverity;
            HealthDrain = healthDrain;
            DisableSprint = disableSprint;
            DisableHealthRegen = disableHealthRegen;
            BoostStamina = boostStamina;
            EnteredHungerWarning = enteredHungerWarning;
            EnteredHungerCritical = enteredHungerCritical;
            EnteredThirstWarning = enteredThirstWarning;
            EnteredThirstCritical = enteredThirstCritical;
            EnteredEnergyWarning = enteredEnergyWarning;
            EnteredEnergyCritical = enteredEnergyCritical;
        }

        public float Hunger { get; }
        public float Thirst { get; }
        public float Energy { get; }
        public NeedSeverity HungerSeverity { get; }
        public NeedSeverity ThirstSeverity { get; }
        public NeedSeverity EnergySeverity { get; }
        public int HealthDrain { get; }
        public bool DisableSprint { get; }
        public bool DisableHealthRegen { get; }
        public bool BoostStamina { get; }
        public bool EnteredHungerWarning { get; }
        public bool EnteredHungerCritical { get; }
        public bool EnteredThirstWarning { get; }
        public bool EnteredThirstCritical { get; }
        public bool EnteredEnergyWarning { get; }
        public bool EnteredEnergyCritical { get; }
    }

    /// <summary>
    /// Pure-C# survival needs simulation (Hunger, Thirst, Energy) with activity-scaled decay,
    /// severity edge detection, graduated gameplay effects, and consumable restoration.
    /// </summary>
    public sealed class SurvivalNeedsEvaluator
    {
        public const float MinNeed = 0f;
        public const float MaxNeed = 100f;

        public const float WellThreshold = 80f;
        public const float WarningThreshold = 30f;
        public const float CriticalThreshold = 15f;

        // Base per-second drain rates while walking (~52m Hunger, ~38m Thirst, ~66m Energy from 100 -> 0).
        public const float BaseHungerDrainPerSec = 0.032f;
        public const float BaseThirstDrainPerSec = 0.044f;
        public const float BaseEnergyDrainPerSec = 0.025f;

        // Gradual HP drain per second when a vital need reaches 0.
        public const float StarvationHealthDrainPerSec = 0.35f;
        public const float DehydrationHealthDrainPerSec = 0.50f;

        private float _healthDrainAccumulator;
        private NeedSeverity _lastHungerSeverity = NeedSeverity.Well;
        private NeedSeverity _lastThirstSeverity = NeedSeverity.Well;
        private NeedSeverity _lastEnergySeverity = NeedSeverity.Well;
        private bool _hasBaseline;

        public void Reset()
        {
            _healthDrainAccumulator = 0f;
            _lastHungerSeverity = NeedSeverity.Well;
            _lastThirstSeverity = NeedSeverity.Well;
            _lastEnergySeverity = NeedSeverity.Well;
            _hasBaseline = false;
        }

        public static NeedSeverity Classify(float value)
        {
            float clamped = SanitizeNeed(value);
            if (clamped <= 0f)
            {
                return NeedSeverity.Depleted;
            }

            if (clamped <= CriticalThreshold)
            {
                return NeedSeverity.Critical;
            }

            if (clamped <= WarningThreshold)
            {
                return NeedSeverity.Warning;
            }

            if (clamped >= WellThreshold)
            {
                return NeedSeverity.Well;
            }

            return NeedSeverity.Normal;
        }

        public static float SanitizeNeed(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return MaxNeed;
            }

            return EvoVMath.ClampFloat(value, MinNeed, MaxNeed);
        }

        public static void ApplyConsumable(CharacterProfile profile, int hungerDelta, int thirstDelta, int energyDelta)
        {
            if (profile == null)
            {
                return;
            }

            profile.Hunger = EvoVMath.ClampFloat(SanitizeNeed(profile.Hunger) + hungerDelta, MinNeed, MaxNeed);
            profile.Thirst = EvoVMath.ClampFloat(SanitizeNeed(profile.Thirst) + thirstDelta, MinNeed, MaxNeed);
            profile.Energy = EvoVMath.ClampFloat(SanitizeNeed(profile.Energy) + energyDelta, MinNeed, MaxNeed);
        }

        public SurvivalNeedsTickResult Tick(
            CharacterProfile profile,
            SurvivalActivityState activity,
            float deltaSeconds,
            float drainScale = 1.0f)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            float safeDelta = (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds < 0f)
                ? 0f
                : deltaSeconds;
            float safeScale = (float.IsNaN(drainScale) || float.IsInfinity(drainScale) || drainScale < 0f)
                ? 0f
                : EvoVMath.ClampFloat(drainScale, 0f, 10f);

            float hunger = SanitizeNeed(profile.Hunger);
            float thirst = SanitizeNeed(profile.Thirst);
            float energy = SanitizeNeed(profile.Energy);

            if (!_hasBaseline)
            {
                _lastHungerSeverity = Classify(hunger);
                _lastThirstSeverity = Classify(thirst);
                _lastEnergySeverity = Classify(energy);
                _hasBaseline = true;
            }

            GetActivityMultipliers(activity, out float hungerMult, out float thirstMult, out float energyMult);

            hunger = EvoVMath.ClampFloat(hunger - (BaseHungerDrainPerSec * hungerMult * safeScale * safeDelta), MinNeed, MaxNeed);
            thirst = EvoVMath.ClampFloat(thirst - (BaseThirstDrainPerSec * thirstMult * safeScale * safeDelta), MinNeed, MaxNeed);
            energy = EvoVMath.ClampFloat(energy - (BaseEnergyDrainPerSec * energyMult * safeScale * safeDelta), MinNeed, MaxNeed);

            profile.Hunger = hunger;
            profile.Thirst = thirst;
            profile.Energy = energy;

            NeedSeverity hungerSeverity = Classify(hunger);
            NeedSeverity thirstSeverity = Classify(thirst);
            NeedSeverity energySeverity = Classify(energy);

            float drainRate = 0f;
            if (hungerSeverity == NeedSeverity.Depleted)
            {
                drainRate += StarvationHealthDrainPerSec;
            }

            if (thirstSeverity == NeedSeverity.Depleted)
            {
                drainRate += DehydrationHealthDrainPerSec;
            }

            int healthDrain = 0;
            if (drainRate > 0f && safeDelta > 0f)
            {
                _healthDrainAccumulator += drainRate * safeDelta;
                if (_healthDrainAccumulator >= 1f)
                {
                    healthDrain = (int)Math.Floor(_healthDrainAccumulator);
                    _healthDrainAccumulator -= healthDrain;
                }
            }
            else if (drainRate <= 0f)
            {
                _healthDrainAccumulator = 0f;
            }

            bool disableSprint = energySeverity >= NeedSeverity.Critical || thirstSeverity >= NeedSeverity.Critical;
            bool disableHealthRegen = hungerSeverity >= NeedSeverity.Critical || thirstSeverity >= NeedSeverity.Critical;
            bool boostStamina = hungerSeverity == NeedSeverity.Well &&
                                thirstSeverity == NeedSeverity.Well &&
                                energySeverity == NeedSeverity.Well;

            bool enteredHungerWarning = _lastHungerSeverity < NeedSeverity.Warning && hungerSeverity == NeedSeverity.Warning;
            bool enteredHungerCritical = _lastHungerSeverity < NeedSeverity.Critical && hungerSeverity >= NeedSeverity.Critical;
            bool enteredThirstWarning = _lastThirstSeverity < NeedSeverity.Warning && thirstSeverity == NeedSeverity.Warning;
            bool enteredThirstCritical = _lastThirstSeverity < NeedSeverity.Critical && thirstSeverity >= NeedSeverity.Critical;
            bool enteredEnergyWarning = _lastEnergySeverity < NeedSeverity.Warning && energySeverity == NeedSeverity.Warning;
            bool enteredEnergyCritical = _lastEnergySeverity < NeedSeverity.Critical && energySeverity >= NeedSeverity.Critical;

            _lastHungerSeverity = hungerSeverity;
            _lastThirstSeverity = thirstSeverity;
            _lastEnergySeverity = energySeverity;

            return new SurvivalNeedsTickResult(
                hunger,
                thirst,
                energy,
                hungerSeverity,
                thirstSeverity,
                energySeverity,
                healthDrain,
                disableSprint,
                disableHealthRegen,
                boostStamina,
                enteredHungerWarning,
                enteredHungerCritical,
                enteredThirstWarning,
                enteredThirstCritical,
                enteredEnergyWarning,
                enteredEnergyCritical);
        }

        private static void GetActivityMultipliers(
            SurvivalActivityState activity,
            out float hungerMult,
            out float thirstMult,
            out float energyMult)
        {
            switch (activity)
            {
                case SurvivalActivityState.Idle:
                    hungerMult = 0.55f;
                    thirstMult = 0.60f;
                    energyMult = 0.25f;
                    break;
                case SurvivalActivityState.InVehicle:
                    hungerMult = 0.75f;
                    thirstMult = 0.85f;
                    energyMult = 0.55f;
                    break;
                case SurvivalActivityState.SprintingOrExerting:
                    hungerMult = 1.75f;
                    thirstMult = 2.20f;
                    energyMult = 2.80f;
                    break;
                default: // Walking
                    hungerMult = 1.00f;
                    thirstMult = 1.00f;
                    energyMult = 1.00f;
                    break;
            }
        }
    }
}
