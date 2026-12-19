using System;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;
using GTA.UI;

namespace EvoV.Survival
{
    /// <summary>
    /// Non-blocking state machine handling Sandbox player death detection, Hardcore penalty, hospital respawn, and screen fades.
    /// </summary>
    public sealed class RespawnManager : IEvoVModule
    {
        private enum RespawnState
        {
            Idle = 0,
            WaitingFadeOut = 1,
            Resurrecting = 2,
            WaitingFadeIn = 3
        }

        private const string ComponentName = "RespawnManager";
        private const int PollIntervalMs = 250;
        private const int FadeDurationMs = 800;
        private const int MaxFadeWaitMs = 2500;
        private const int EmergencyFadeInMs = 250;

        private readonly SurvivalStateService _survival;
        private readonly AppearanceService _appearance;
        private readonly Func<Inventory.InventoryService> _inventoryProvider;
        private readonly EvoVLogger _logger;

        private RespawnState _state = RespawnState.Idle;
        private long _stateEnteredMs;
        private HospitalLocation _targetHospital;
        private bool _penaltyApplied;

        public RespawnManager(SurvivalStateService survival, AppearanceService appearance, EvoVLogger logger = null, Func<Inventory.InventoryService> inventoryProvider = null)
        {
            _survival = survival ?? throw new ArgumentNullException(nameof(survival));
            _appearance = appearance ?? throw new ArgumentNullException(nameof(appearance));
            _inventoryProvider = inventoryProvider;
            _logger = logger;
        }

        public string Name => ComponentName;

        public int IntervalMs => PollIntervalMs;

        public bool IsRespawning => _state != RespawnState.Idle;

        public void OnSandboxEnter()
        {
            ResetState();

            if (!Screen.IsFadedIn && !Screen.IsFadingIn)
            {
                Screen.FadeIn(EmergencyFadeInMs);
            }
        }

        public void OnSandboxExit()
        {
            if (_state != RespawnState.Idle)
            {
                if (!Screen.IsFadedIn && !Screen.IsFadingIn)
                {
                    Screen.FadeIn(EmergencyFadeInMs);
                }
            }
            else
            {
                Ped ped = Game.Player?.Character;
                if (IsPlayerDead(ped))
                {
                    ApplyPenaltyIfNeeded(ped);
                }
            }

            ResetState();
        }

        public void Update(long nowMs)
        {
            switch (_state)
            {
                case RespawnState.Idle:
                    HandleIdle(nowMs);
                    break;

                case RespawnState.WaitingFadeOut:
                    HandleWaitingFadeOut(nowMs);
                    break;

                case RespawnState.Resurrecting:
                    HandleResurrecting(nowMs);
                    break;

                case RespawnState.WaitingFadeIn:
                    HandleWaitingFadeIn(nowMs);
                    break;
            }
        }

        private void HandleIdle(long nowMs)
        {
            Ped ped = Game.Player?.Character;
            if (!IsPlayerDead(ped))
            {
                return;
            }

            Vector3 deathPos = ped.Position;
            _targetHospital = HospitalLocations.FindNearest(deathPos.X, deathPos.Y, deathPos.Z);
            _penaltyApplied = false;

            ApplyPenaltyIfNeeded(ped);

            Screen.FadeOut(FadeDurationMs);
            _state = RespawnState.WaitingFadeOut;
            _stateEnteredMs = nowMs;

            _logger?.Info(ComponentName, $"Player death detected. Fading out for respawn at {_targetHospital.Name}.");
        }

        private void HandleWaitingFadeOut(long nowMs)
        {
            long elapsed = GetElapsedMs(nowMs);
            if (!Screen.IsFadedOut && elapsed < MaxFadeWaitMs)
            {
                return;
            }

            HospitalLocation hospital = _targetHospital ?? HospitalLocations.Default;
            EvoVNatives.RequestCollisionAtCoord(hospital.X, hospital.Y, hospital.Z);

            _state = RespawnState.Resurrecting;
            _stateEnteredMs = nowMs;
        }

        private void HandleResurrecting(long nowMs)
        {
            HospitalLocation hospital = _targetHospital ?? HospitalLocations.Default;
            Ped ped = Game.Player?.Character;

            if (ped == null || !ped.Exists())
            {
                EvoVNatives.NetworkResurrectLocalPlayer(hospital.X, hospital.Y, hospital.Z, hospital.Heading);
                ped = Game.Player?.Character;
                if (ped == null || !ped.Exists())
                {
                    if (GetElapsedMs(nowMs) >= MaxFadeWaitMs)
                    {
                        _logger?.Warn(ComponentName, "Player ped unavailable during resurrection timeout; restoring screen fade.");
                        FinishToFadeIn(nowMs);
                    }

                    return;
                }
            }

            ResurrectPlayerPed(ped, hospital);

            ped = Game.Player?.Character;
            if (ped != null && ped.Exists())
            {
                EvoVNatives.ForceGameStatePlaying();
                EvoVNatives.SetPauseMenuActive(false);
                EvoVNatives.DisplayHud(true);
                EvoVNatives.DisplayRadar(true);
                EvoVNatives.ClearPlayerWantedLevel();
                Game.Player.SetControlState(true);

                CharacterProfile profile = _survival.ActiveProfile;
                if (profile != null)
                {
                    if (!_penaltyApplied)
                    {
                        Inventory.InventoryService inv = _inventoryProvider?.Invoke();
                        DeathPenaltyCalculator.ApplyHardcorePenalty(profile, hospital, inv?.Inventory);
                        inv?.ClearEquippedWeaponState();
                        inv?.SyncCashMirror();
                        inv?.SaveNow("death-penalty");
                        _penaltyApplied = true;
                    }

                    RestoreAppearanceIfNeeded(ped, profile);
                    _survival.ApplyLoadoutToPed();
                    _survival.ForceAutoSave("respawn");
                }
            }

            _logger?.Info(
                ComponentName,
                $"Respawned at {hospital.Name} ({hospital.X:F1}, {hospital.Y:F1}, {hospital.Z:F1}).");

            FinishToFadeIn(nowMs);
        }

        private void HandleWaitingFadeIn(long nowMs)
        {
            long elapsed = GetElapsedMs(nowMs);
            if (!Screen.IsFadedIn && elapsed < MaxFadeWaitMs)
            {
                return;
            }

            if (!Screen.IsFadedIn && !Screen.IsFadingIn)
            {
                Screen.FadeIn(EmergencyFadeInMs);
            }

            ResetState();
        }

        private void ResurrectPlayerPed(Ped ped, HospitalLocation hospital)
        {
            EvoVNatives.ClearPedTasksImmediately(ped.Handle);
            EvoVNatives.RequestCollisionAtCoord(hospital.X, hospital.Y, hospital.Z);
            EvoVNatives.SetEntityCoordsNoOffset(ped.Handle, hospital.X, hospital.Y, hospital.Z);
            EvoVNatives.SetEntityHeading(ped.Handle, hospital.Heading);

            if (EvoVNatives.IsPlayerDead() || Game.Player.IsDead || ped.IsDead)
            {
                EvoVNatives.ResurrectPed(ped.Handle);
            }

            EvoVNatives.ReviveInjuredPed(ped.Handle);

            if (EvoVNatives.IsPlayerDead() || Game.Player.IsDead || ped.IsDead || EvoVNatives.IsPedInjured(ped.Handle))
            {
                _logger?.Debug(ComponentName, "Using NETWORK_RESURRECT_LOCAL_PLAYER fallback for player death state.");
                EvoVNatives.NetworkResurrectLocalPlayer(hospital.X, hospital.Y, hospital.Z, hospital.Heading);
            }

            Ped revivedPed = Game.Player?.Character;
            if (revivedPed == null || !revivedPed.Exists())
            {
                return;
            }

            EvoVNatives.SetEntityCoordsNoOffset(revivedPed.Handle, hospital.X, hospital.Y, hospital.Z);
            EvoVNatives.SetEntityHeading(revivedPed.Handle, hospital.Heading);
            EvoVNatives.ClearPedTasksImmediately(revivedPed.Handle);
            EvoVNatives.ResetPedVisibleDamage(revivedPed.Handle);
            EvoVNatives.ClearPedBloodDamage(revivedPed.Handle);

            int targetMaxHealth = Math.Max(DeathPenaltyCalculator.RespawnHealth, revivedPed.MaxHealth);
            if (revivedPed.MaxHealth < targetMaxHealth)
            {
                revivedPed.MaxHealth = targetMaxHealth;
            }

            EvoVNatives.SetEntityHealth(revivedPed.Handle, DeathPenaltyCalculator.RespawnHealth);
        }

        private void RestoreAppearanceIfNeeded(Ped ped, CharacterProfile profile)
        {
            string expectedModelName = AppearanceDataValidator.GetModelName(profile.Gender);
            uint expectedModelHash = StringHash.AtStringHashUtf8(expectedModelName);
            if ((uint)ped.Model.Hash != expectedModelHash)
            {
                _logger?.Warn(ComponentName, $"Ped model drifted during death (0x{(uint)ped.Model.Hash:X8}); restoring '{expectedModelName}'.");
                _appearance.SwitchToFreemodeAndApply(profile);
                return;
            }

            _appearance.ApplyAppearance(ped, profile);
        }

        private void ApplyPenaltyIfNeeded(Ped ped)
        {
            if (_penaltyApplied)
            {
                return;
            }

            CharacterProfile profile = _survival.ActiveProfile;
            if (profile == null)
            {
                return;
            }

            HospitalLocation hospital = _targetHospital;
            if (hospital == null)
            {
                if (ped != null && ped.Exists())
                {
                    Vector3 pos = ped.Position;
                    hospital = HospitalLocations.FindNearest(pos.X, pos.Y, pos.Z);
                }
                else
                {
                    hospital = HospitalLocations.Default;
                }

                _targetHospital = hospital;
            }

            Inventory.InventoryService inv = _inventoryProvider?.Invoke();
            DeathPenaltyCalculator.ApplyHardcorePenalty(profile, hospital, inv?.Inventory);
            inv?.ClearEquippedWeaponState();
            inv?.SyncCashMirror();
            _penaltyApplied = true;
            _survival.ForceAutoSave("death-penalty");
            inv?.SaveNow("death-penalty");
        }

        private void FinishToFadeIn(long nowMs)
        {
            Screen.FadeIn(FadeDurationMs);
            _state = RespawnState.WaitingFadeIn;
            _stateEnteredMs = nowMs;
        }

        private void ResetState()
        {
            _state = RespawnState.Idle;
            _stateEnteredMs = 0;
            _targetHospital = null;
            _penaltyApplied = false;
        }

        private long GetElapsedMs(long nowMs)
        {
            return nowMs < _stateEnteredMs ? MaxFadeWaitMs : nowMs - _stateEnteredMs;
        }

        private static bool IsPlayerDead(Ped ped)
        {
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            return Game.Player.IsDead || EvoVNatives.IsPlayerDead() || ped.IsDead || EvoVNatives.IsPedInjured(ped.Handle);
        }
    }
}
