using System;
using EvoV.Core;

namespace EvoV.UI
{
    public readonly struct SmartHudAlphaSnapshot
    {
        public SmartHudAlphaSnapshot(float vitalsAlpha, float moneyAlpha, float streetAlpha)
        {
            VitalsAlpha = EvoVMath.ClampFloat(vitalsAlpha, 0f, 1f);
            MoneyAlpha = EvoVMath.ClampFloat(moneyAlpha, 0f, 1f);
            StreetAlpha = EvoVMath.ClampFloat(streetAlpha, 0f, 1f);
        }

        public float VitalsAlpha { get; }
        public float MoneyAlpha { get; }
        public float StreetAlpha { get; }

        public static SmartHudAlphaSnapshot AllVisible => new SmartHudAlphaSnapshot(1f, 1f, 1f);
    }

    public readonly struct SmartHudSignalInput
    {
        public SmartHudSignalInput(
            int nowMs,
            bool smartHudEnabled,
            bool peekPressed,
            SurvivalHudSnapshot vitals,
            bool isAimingOrCombat,
            bool isSprintingOrSwimming,
            int cash,
            int bankBalance,
            bool inVehicle,
            string streetName,
            string zoneName)
        {
            NowMs = nowMs;
            SmartHudEnabled = smartHudEnabled;
            PeekPressed = peekPressed;
            Vitals = vitals;
            IsAimingOrCombat = isAimingOrCombat;
            IsSprintingOrSwimming = isSprintingOrSwimming;
            Cash = cash;
            BankBalance = bankBalance;
            InVehicle = inVehicle;
            StreetName = streetName ?? string.Empty;
            ZoneName = zoneName ?? string.Empty;
        }

        public int NowMs { get; }
        public bool SmartHudEnabled { get; }
        public bool PeekPressed { get; }
        public SurvivalHudSnapshot Vitals { get; }
        public bool IsAimingOrCombat { get; }
        public bool IsSprintingOrSwimming { get; }
        public int Cash { get; }
        public int BankBalance { get; }
        public bool InVehicle { get; }
        public string StreetName { get; }
        public string ZoneName { get; }
    }

    /// <summary>
    /// Balanced Smart HUD controller:
    /// - Minimap stays visible continuously.
    /// - Vitals (5 top-left rings) reveal on value change, combat/aiming, sprinting, low threshold, or Peek (Z).
    /// - Money (BANK | TUNAI) reveals on Cash/Bank balance change or Peek (Z).
    /// - Street strip reveals continuously while driving, or for 5s on street/zone change or Peek (Z).
    /// - All three groups smoothly fade in/out with frame-rate-independent alpha interpolation.
    /// </summary>
    public sealed class SmartHudVisibilityController
    {
        public const int PeekHoldMs = 5000;
        public const int VitalsChangeHoldMs = 5000;
        public const int MoneyChangeHoldMs = 6000;
        public const int StreetChangeHoldMs = 5000;
        public const int VehicleExitGraceMs = 3000;
        public const int FadeInMs = 220;
        public const int FadeOutMs = 550;

        public const float LowHealthThreshold = 0.85f;
        public const float LowHungerThreshold = 0.40f;
        public const float LowThirstThreshold = 0.40f;
        public const float LowEnergyThreshold = 0.35f;
        private const float VitalChangeEpsilon = 0.009f;

        private bool _initialized;
        private int _lastUpdateMs;

        private SurvivalHudSnapshot _lastVitals;
        private int _lastCash;
        private int _lastBank;
        private bool _lastInVehicle;
        private string _lastStreet = string.Empty;
        private string _lastZone = string.Empty;

        private int _vitalsHoldUntilMs;
        private int _moneyHoldUntilMs;
        private int _streetHoldUntilMs;

        private float _vitalsAlpha = 1f;
        private float _moneyAlpha = 1f;
        private float _streetAlpha = 1f;

        public void Reset()
        {
            _initialized = false;
            _lastUpdateMs = 0;
            _vitalsHoldUntilMs = 0;
            _moneyHoldUntilMs = 0;
            _streetHoldUntilMs = 0;
            _vitalsAlpha = 1f;
            _moneyAlpha = 1f;
            _streetAlpha = 1f;
            _lastStreet = string.Empty;
            _lastZone = string.Empty;
            _lastInVehicle = false;
        }

        public SmartHudAlphaSnapshot Update(SmartHudSignalInput input)
        {
            if (!input.SmartHudEnabled)
            {
                _vitalsAlpha = 1f;
                _moneyAlpha = 1f;
                _streetAlpha = 1f;
                _lastUpdateMs = input.NowMs;
                return SmartHudAlphaSnapshot.AllVisible;
            }

            if (!_initialized)
            {
                _initialized = true;
                _lastUpdateMs = input.NowMs;
                _lastVitals = input.Vitals;
                _lastCash = input.Cash;
                _lastBank = input.BankBalance;
                _lastInVehicle = input.InVehicle;
                _lastStreet = input.StreetName;
                _lastZone = input.ZoneName;

                // Brief welcome glance on Sandbox entry before smoothly fading out when idle.
                _vitalsHoldUntilMs = input.NowMs + VitalsChangeHoldMs;
                _moneyHoldUntilMs = input.NowMs + MoneyChangeHoldMs;
                _streetHoldUntilMs = input.NowMs + StreetChangeHoldMs;
                _vitalsAlpha = 1f;
                _moneyAlpha = 1f;
                _streetAlpha = 1f;
                return SmartHudAlphaSnapshot.AllVisible;
            }

            int dtMs = input.NowMs - _lastUpdateMs;
            if (dtMs < 0)
            {
                dtMs = 0;
            }
            else if (dtMs > 250)
            {
                dtMs = 250;
            }

            _lastUpdateMs = input.NowMs;

            // Detect vital changes
            if (HasVitalChanged(_lastVitals, input.Vitals))
            {
                _vitalsHoldUntilMs = Math.Max(_vitalsHoldUntilMs, input.NowMs + VitalsChangeHoldMs);
                _lastVitals = input.Vitals;
            }

            // Detect money changes
            if (input.Cash != _lastCash || input.BankBalance != _lastBank)
            {
                _moneyHoldUntilMs = Math.Max(_moneyHoldUntilMs, input.NowMs + MoneyChangeHoldMs);
                _lastCash = input.Cash;
                _lastBank = input.BankBalance;
            }

            // Detect street/zone changes or vehicle exit grace period
            if (!string.Equals(input.StreetName, _lastStreet, StringComparison.Ordinal) ||
                !string.Equals(input.ZoneName, _lastZone, StringComparison.Ordinal))
            {
                _streetHoldUntilMs = Math.Max(_streetHoldUntilMs, input.NowMs + StreetChangeHoldMs);
                _lastStreet = input.StreetName;
                _lastZone = input.ZoneName;
            }

            if (_lastInVehicle && !input.InVehicle)
            {
                _streetHoldUntilMs = Math.Max(_streetHoldUntilMs, input.NowMs + VehicleExitGraceMs);
            }

            _lastInVehicle = input.InVehicle;

            // Peek key (Z / D-Pad Down) reveals all HUD groups for 5 seconds
            if (input.PeekPressed)
            {
                int peekUntil = input.NowMs + PeekHoldMs;
                _vitalsHoldUntilMs = Math.Max(_vitalsHoldUntilMs, peekUntil);
                _moneyHoldUntilMs = Math.Max(_moneyHoldUntilMs, peekUntil);
                _streetHoldUntilMs = Math.Max(_streetHoldUntilMs, peekUntil);
            }

            bool vitalsLow = input.Vitals.HealthNorm < LowHealthThreshold ||
                             input.Vitals.HungerNorm < LowHungerThreshold ||
                             input.Vitals.ThirstNorm < LowThirstThreshold ||
                             input.Vitals.EnergyNorm < LowEnergyThreshold;

            bool wantVitals = vitalsLow ||
                              input.IsAimingOrCombat ||
                              input.IsSprintingOrSwimming ||
                              input.NowMs < _vitalsHoldUntilMs;

            bool wantMoney = input.NowMs < _moneyHoldUntilMs;

            _vitalsAlpha = StepAlpha(_vitalsAlpha, wantVitals ? 1f : 0f, dtMs);
            _moneyAlpha = StepAlpha(_moneyAlpha, wantMoney ? 1f : 0f, dtMs);
            _streetAlpha = 1f;

            return new SmartHudAlphaSnapshot(_vitalsAlpha, _moneyAlpha, _streetAlpha);
        }

        private static bool HasVitalChanged(SurvivalHudSnapshot a, SurvivalHudSnapshot b)
        {
            return Math.Abs(a.HealthNorm - b.HealthNorm) >= VitalChangeEpsilon ||
                   Math.Abs(a.ArmorNorm - b.ArmorNorm) >= VitalChangeEpsilon ||
                   Math.Abs(a.HungerNorm - b.HungerNorm) >= VitalChangeEpsilon ||
                   Math.Abs(a.ThirstNorm - b.ThirstNorm) >= VitalChangeEpsilon ||
                   Math.Abs(a.EnergyNorm - b.EnergyNorm) >= VitalChangeEpsilon;
        }

        private static float StepAlpha(float current, float target, int dtMs)
        {
            if (dtMs <= 0 || Math.Abs(current - target) < 0.0001f)
            {
                return current;
            }

            float step = target > current
                ? (float)dtMs / FadeInMs
                : (float)dtMs / FadeOutMs;

            if (target > current)
            {
                return Math.Min(target, current + step);
            }

            return Math.Max(target, current - step);
        }
    }
}
