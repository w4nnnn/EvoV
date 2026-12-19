using System;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Survival;
using GTA;

namespace EvoV.Sandbox
{
    /// <summary>
    /// Layer 4 Sandbox guard that detects external ped model drift back to Story Mode peds
    /// and reapplies the active character's freemode model, appearance, and loadout.
    /// </summary>
    public sealed class SandboxDriftGuardModule : IEvoVModule
    {
        private const string ModuleName = "SandboxDriftGuard";

        private readonly AppearanceService _appearanceService;
        private readonly SurvivalStateService _survivalState;
        private readonly Func<bool> _isSandboxActive;
        private readonly Func<bool> _isCreatorOpen;
        private readonly EvoVLogger _logger;

        private long _lastRecoveryAttemptMs = -1;

        public SandboxDriftGuardModule(
            AppearanceService appearanceService,
            SurvivalStateService survivalState,
            Func<bool> isSandboxActive,
            Func<bool> isCreatorOpen,
            EvoVLogger logger = null)
        {
            _appearanceService = appearanceService ?? throw new ArgumentNullException(nameof(appearanceService));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _isSandboxActive = isSandboxActive ?? throw new ArgumentNullException(nameof(isSandboxActive));
            _isCreatorOpen = isCreatorOpen ?? throw new ArgumentNullException(nameof(isCreatorOpen));
            _logger = logger;
        }

        public string Name => ModuleName;

        public int IntervalMs => 1500;

        public void OnSandboxEnter()
        {
            _lastRecoveryAttemptMs = -1;
        }

        public void OnSandboxExit()
        {
            _lastRecoveryAttemptMs = -1;
        }

        public void Update(long nowMs)
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile == null)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            bool isPedAlive = ped != null && ped.Exists() && !ped.IsDead && !Game.Player.IsDead;
            uint expectedModelHash = StringHash.AtStringHashUtf8(AppearanceDataValidator.GetModelName(profile.Gender));
            uint actualModelHash = isPedAlive ? unchecked((uint)ped.Model.Hash) : 0u;

            if (!SandboxDriftGuardMath.ShouldReapplyFreemodeModel(
                _isSandboxActive(),
                _isCreatorOpen(),
                isPedAlive,
                expectedModelHash,
                actualModelHash,
                nowMs,
                _lastRecoveryAttemptMs))
            {
                return;
            }

            _lastRecoveryAttemptMs = nowMs;
            _logger?.Warn(
                ModuleName,
                $"Ped model drift detected (expected=0x{expectedModelHash:X8}, actual=0x{actualModelHash:X8}). Restoring Sandbox freemode character.");

            if (_appearanceService.SwitchToFreemodeAndApply(profile))
            {
                _survivalState.ApplyLoadoutToPed();
                EvoVNatives.SetPlayerCanCollectDroppedMoney(Game.Player.Handle, true);
                EvoVNatives.SetAmbientPedsDropMoney(false);
            }
        }
    }
}
