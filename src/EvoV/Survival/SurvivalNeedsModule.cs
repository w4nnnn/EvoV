using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.UI;
using EvoV.UI;

namespace EvoV.Survival
{
    /// <summary>
    /// Runtime module that drives real-time Hunger, Thirst, and Energy decay on the active
    /// sandbox character profile, applies graduated stamina/regen/HP consequences, and surfaces
    /// one-shot threshold warnings.
    /// </summary>
    public sealed class SurvivalNeedsModule : IEvoVModule
    {
        private const string ComponentName = "SurvivalNeeds";
        private const int PollIntervalMs = 1000;
        private const float MaxTickDeltaSeconds = 5.0f;

        private readonly EvoVConfig _config;
        private readonly SurvivalStateService _survivalState;
        private readonly Func<bool> _isBlocked;
        private readonly EvoVLogger _logger;
        private readonly SurvivalNeedsEvaluator _evaluator = new SurvivalNeedsEvaluator();

        private long _lastTickMs = -1;
        private string _lastProfileId;
        private bool _sprintDisabled;
        private bool _healthRegenDisabled;
        private bool _devInvincibilityApplied;

        public SurvivalNeedsModule(
            EvoVConfig config,
            SurvivalStateService survivalState,
            Func<bool> isBlocked,
            EvoVLogger logger)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _isBlocked = isBlocked ?? (() => false);
            _logger = logger;
        }

        public string Name => ComponentName;

        public int IntervalMs => PollIntervalMs;

        public void OnSandboxEnter()
        {
            _lastTickMs = -1;
            _lastProfileId = null;
            _evaluator.Reset();
            ResetRuntimeOverrides();
        }

        public void OnSandboxExit()
        {
            _lastTickMs = -1;
            _lastProfileId = null;
            _evaluator.Reset();
            ResetRuntimeOverrides();
            ClearDevInvincibility();
        }

        /// <summary>
        /// Immediately applies or clears Dev Mode invincibility and full vitals when toggled in settings.
        /// </summary>
        public void SyncDevModeImmediate()
        {
            if (_config.DevModeEnabled)
            {
                ApplyDevModeVitalsAndGodMode(_survivalState.ActiveProfile);
            }
            else
            {
                ClearDevInvincibility();
            }
        }

        public void Update(long nowMs)
        {
            CharacterProfile profile = _survivalState.ActiveProfile;

            if (_config.DevModeEnabled)
            {
                ApplyDevModeVitalsAndGodMode(profile);
                _lastTickMs = nowMs;
                ResetRuntimeOverrides();
                return;
            }

            if (_devInvincibilityApplied)
            {
                ClearDevInvincibility();
            }

            if (!_config.EnableSurvivalNeeds || profile == null || _isBlocked())
            {
                _lastTickMs = nowMs;
                ResetRuntimeOverrides();
                return;
            }

            Player player = Game.Player;
            Ped ped = player?.Character;
            if (ped == null || !ped.Exists() || ped.IsDead)
            {
                _lastTickMs = nowMs;
                if (ped != null && ped.Exists() && ped.IsDead)
                {
                    _evaluator.Reset();
                }

                ResetRuntimeOverrides();
                return;
            }

            if (!string.Equals(_lastProfileId, profile.Id, StringComparison.Ordinal))
            {
                _lastProfileId = profile.Id;
                _evaluator.Reset();
                _lastTickMs = nowMs;
                return;
            }

            if (_lastTickMs < 0)
            {
                _lastTickMs = nowMs;
                return;
            }

            float deltaSeconds = (nowMs - _lastTickMs) / 1000f;
            _lastTickMs = nowMs;
            if (deltaSeconds <= 0.01f)
            {
                return;
            }

            if (deltaSeconds > MaxTickDeltaSeconds)
            {
                deltaSeconds = MaxTickDeltaSeconds;
            }

            SurvivalActivityState activity = DetectActivity(ped);
            SurvivalNeedsTickResult result = _evaluator.Tick(profile, activity, deltaSeconds, _config.NeedsDrainScale);

            ApplyRuntimeEffects(player.Handle, ped, result);
            EmitThresholdWarnings(result);
        }

        public void ResetRuntimeOverrides()
        {
            if (!_sprintDisabled && !_healthRegenDisabled)
            {
                return;
            }

            try
            {
                Player player = Game.Player;
                if (player != null)
                {
                    if (_sprintDisabled)
                    {
                        EvoVNatives.SetPlayerSprint(player.Handle, true);
                    }

                    if (_healthRegenDisabled)
                    {
                        EvoVNatives.SetPlayerHealthRechargeMultiplier(player.Handle, 1.0f);
                    }
                }
            }
            catch
            {
                // Best-effort cleanup on abort or sandbox exit.
            }
            finally
            {
                _sprintDisabled = false;
                _healthRegenDisabled = false;
            }
        }

        private void ApplyDevModeVitalsAndGodMode(CharacterProfile profile)
        {
            if (profile != null)
            {
                profile.Hunger = 100f;
                profile.Thirst = 100f;
                profile.Energy = 100f;
            }

            try
            {
                Player player = Game.Player;
                Ped ped = player?.Character;
                if (ped != null && ped.Exists() && !ped.IsDead)
                {
                    ped.IsInvincible = true;
                    if (ped.Health < ped.MaxHealth)
                    {
                        ped.Health = ped.MaxHealth;
                    }

                    int maxArmor = Math.Max(100, player.MaxArmor);
                    if (ped.Armor < maxArmor)
                    {
                        ped.Armor = maxArmor;
                    }

                    _devInvincibilityApplied = true;
                }
            }
            catch
            {
                // Best-effort runtime sync.
            }
        }

        private void ClearDevInvincibility()
        {
            if (!_devInvincibilityApplied)
            {
                return;
            }

            try
            {
                Ped ped = Game.Player?.Character;
                if (ped != null && ped.Exists())
                {
                    ped.IsInvincible = false;
                }
            }
            catch
            {
                // Best-effort cleanup.
            }
            finally
            {
                _devInvincibilityApplied = false;
            }
        }

        private static SurvivalActivityState DetectActivity(Ped ped)
        {
            if (ped.IsSprinting || ped.IsSwimming || ped.IsInMeleeCombat)
            {
                return SurvivalActivityState.SprintingOrExerting;
            }

            if (ped.IsInVehicle())
            {
                return SurvivalActivityState.InVehicle;
            }

            if (ped.Speed > 0.35f)
            {
                return SurvivalActivityState.Walking;
            }

            return SurvivalActivityState.Idle;
        }

        private void ApplyRuntimeEffects(int playerHandle, Ped ped, SurvivalNeedsTickResult result)
        {
            if (result.DisableSprint)
            {
                EvoVNatives.SetPlayerSprint(playerHandle, false);
                _sprintDisabled = true;
            }
            else if (_sprintDisabled)
            {
                EvoVNatives.SetPlayerSprint(playerHandle, true);
                _sprintDisabled = false;
            }

            if (result.DisableHealthRegen)
            {
                EvoVNatives.SetPlayerHealthRechargeMultiplier(playerHandle, 0.0f);
                _healthRegenDisabled = true;
            }
            else if (_healthRegenDisabled)
            {
                EvoVNatives.SetPlayerHealthRechargeMultiplier(playerHandle, 1.0f);
                _healthRegenDisabled = false;
            }

            if (result.BoostStamina)
            {
                EvoVNatives.RestorePlayerStamina(playerHandle, 8.0f);
            }

            if (result.HealthDrain > 0 && !ped.IsDead)
            {
                int nextHealth = Math.Max(0, ped.Health - result.HealthDrain);
                ped.Health = nextHealth;
            }
        }

        private void EmitThresholdWarnings(SurvivalNeedsTickResult result)
        {
            if (result.EnteredHungerCritical)
            {
                EvoVToast.Post("~r~Kelaparan!~s~ Segera makan sebelum kesehatan menurun.", isImportant: true);
                _logger?.Info(ComponentName, "Player entered critical hunger.");
            }
            else if (result.EnteredHungerWarning)
            {
                EvoVToast.Post("~o~Perut mulai lapar.~s~ Cari makanan.", isImportant: false);
            }

            if (result.EnteredThirstCritical)
            {
                EvoVToast.Post("~r~Dehidrasi berat!~s~ Segera minum air.", isImportant: true);
                _logger?.Info(ComponentName, "Player entered critical thirst.");
            }
            else if (result.EnteredThirstWarning)
            {
                EvoVToast.Post("~o~Tenggorokan kering.~s~ Minum air.", isImportant: false);
            }

            if (result.EnteredEnergyCritical)
            {
                EvoVToast.Post("~r~Kelelahan!~s~ Tidak bisa berlari kencang. Minum kopi atau energy drink.", isImportant: true);
                _logger?.Info(ComponentName, "Player entered critical energy.");
            }
            else if (result.EnteredEnergyWarning)
            {
                EvoVToast.Post("~o~Energi mulai menipis.~s~ Istirahat atau minum kopi.", isImportant: false);
            }
        }
    }
}
