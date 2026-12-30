using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Survival;
using GTA;
using GTA.Math;
using GTA.UI;
using EvoV.UI;

namespace EvoV.AI
{
    /// <summary>
    /// Centralized runtime AI module executing a single 200ms NPC scan feeding NpcRegistry,
    /// socio-tiered extortion, witness reporting, and GTA 6-style BOLO police investigation.
    /// </summary>
    public sealed partial class NpcBrainModule : IEvoVModule
    {
        private const string ModuleName = "NpcBrain";
        private const long ScanIntervalMs = 200;
        private const float NpcScanRadiusMeters = 210f;
        private const float UnarmedExtortionRangeMeters = 3.5f;
        private const int MaxSpawnedPatrolCops = 2;
        private const float CopSpawnDistanceMeters = 78f;
        private const uint CopPistolWeaponHash = 0x1B06D571u;

        private const float PatrolCarApproachSpeed = 35f;
        private const int PatrolCarDrivingStyle = 786471;
        private const int PursuitDrivingStyle = 4 | 32 | 64 | 256 | 512 | 262144 | 524288 | 33554432;
        private const float PatrolCarParkRadius = 3.5f;
        private const float InvestigationRadiusMeters = 120f;
        private const int MaxApproachRetries = 2;
        private const float MaxReParkDistanceMeters = 100f;
        private const float PatrolCarDepartSpeed = 24f;
        private const float PatrolCarDespawnDistanceMeters = 120f;
        private const long PatrolCarBoardTimeoutMs = 10000;
        private const long PatrolCarExitTimeoutMs = 4000;
        private const long PatrolCarPursuitGraceMs = 1000;
        private const long PatrolCarEnterReissueMs = 1500;
        private const long PatrolCarPursuitSampleMs = 1000;
        private const float DpoPatrolRadiusMeters = DpoPatrolTuning.PatrolRadiusMeters;
        private const float DpoBlipRadiusMeters = DpoPatrolTuning.BlipRadiusMeters;
        private const int MaxDpoPatrolUnits = DpoPatrolTuning.MaxPatrolUnits;
        private const float DpoRecruitRadiusMeters = DpoPatrolTuning.RecruitRadiusMeters;
        private const long DpoRecruitScanIntervalMs = 2000;
        private const int DpoWaypointsPerSector = DpoPatrolTuning.WaypointsPerSector;
        private const float MinStationCarSpacingMeters = 12.0f;
        private const float StationRemoteFallbackMeters = 220.0f;
        private const float DpoPatrolSpeed = 22f;
        private const float PatrolCarPursuitSpeed = 52f;
        private const float PatrolCarChaseIdealDistanceMeters = 8.0f;
        private const int CombatAttrCanUseVehicles = 1;
        private const int CombatAttrCanDoDrivebys = 2;
        private const int CombatAttrAlwaysFight = 5;
        private const int CombatAttrDisableFleeFromCombat = 58;
        private const int CombatMovementAdvance = 2;
        private const int CombatRangeMedium = 1;
        private const uint FiringPatternBurstFire = 0xD6FF6D61u;
        private const int LosFlagsOnFoot = 275;
        private const int LosFlagsInVehicle = 273;
        private const float CopSeeingRangeMeters = 60f;
        private const float CopHearingRangeMeters = 15f;
        private const float CopVisualFieldHalfAngleDeg = 55f;
        private const float EvasionCarSearchSpeed = 40f;
        private const float EvasionFootSearchSpeed = 2.6f;
        private const float SearchingFootSweepSpeed = 2.2f;
        private const float EvasionLastSeenResetMeters = 5.0f;

        private static readonly string[] CopGroupNames = { "COP", "ARMY" };
        private static readonly string[] GangOrSecurityGroupNames =
        {
            "AMBIENT_GANG_BALLAS",
            "AMBIENT_GANG_FAMILY",
            "AMBIENT_GANG_MEXICAN",
            "AMBIENT_GANG_LOST",
            "AMBIENT_GANG_SALVA",
            "AMBIENT_GANG_WEICHENG",
            "AMBIENT_GANG_CULT",
            "GANG_1",
            "GANG_2",
            "GANG_9",
            "GANG_10",
            "EVOV_WAR_ALLY",
            "EVOV_WAR_ENEMY",
            "SECURITY_GUARD",
            "PRIVATE_SECURITY"
        };

        private readonly EvoVConfig _config;
        private readonly SurvivalStateService _survivalState;
        private readonly PedCashPickupModule _cashPickupModule;
        private readonly Func<bool> _isCreatorOpen;
        private readonly Func<bool> _isMenuOpen;
        private readonly Func<int, bool> _isExternalManagedPed;
        private readonly EvoVLogger _logger;

        private readonly NpcRegistry _registry = new NpcRegistry();
        private readonly CrimeWitnessAndBoloEngine _crimeEngine = new CrimeWitnessAndBoloEngine();
        private readonly NpcZoneHeatTracker _zoneHeat = new NpcZoneHeatTracker();

        public NpcZoneHeatTracker ZoneHeat => _zoneHeat;

        private readonly List<NpcObservation> _scanBuffer = new List<NpcObservation>(48);
        private readonly Dictionary<int, Ped> _pedByHandleBuffer = new Dictionary<int, Ped>(48);
        private readonly List<WitnessCandidate> _witnessBuffer = new List<WitnessCandidate>(48);
        private readonly List<WitnessCandidate> _activeWitnessObsBuffer = new List<WitnessCandidate>(CrimeWitnessAndBoloEngine.MaxParallelWitnesses);
        private readonly List<CopLosObservation> _copLosBuffer = new List<CopLosObservation>(16);


        private readonly List<int> _spawnedPatrolCopHandles = new List<int>(4);
        private readonly Dictionary<int, PatrolUnitTracker> _patrolUnitTrackers = new Dictionary<int, PatrolUnitTracker>(4);
        private readonly HashSet<int> _protectedBlipHandles = new HashSet<int>();
        private readonly Dictionary<int, long> _copSightingStartedMs = new Dictionary<int, long>(16);
        private readonly HashSet<int> _seenCopHandlesBuffer = new HashSet<int>();
        private readonly List<int> _staleCopSightingBuffer = new List<int>(16);
        private PatrolCarUnit _patrolCarUnit;
        private readonly List<DpoPatrolUnit> _dpoPatrolUnits = new List<DpoPatrolUnit>(MaxDpoPatrolUnits);
        private long _dpoRecruitLastScanMs;
        private uint _copCarModelHash;
        private bool _pendingCopCarModel;

        private HashSet<uint> _copRelHashes;
        private HashSet<uint> _gangRelHashes;
        private uint _copModelHash;
        private bool _hasInitializedHashes;

        private long _lastScanMs;
        private bool _gunfireCrimeQueued;
        private bool _jackCrimeQueued;
        private bool _assaultCrimeQueued;
        private bool _pendingCopSpawnModel;
        private readonly Dictionary<int, int> _activeWitnessBlips = new Dictionary<int, int>(CrimeWitnessAndBoloEngine.MaxParallelWitnesses);
        private readonly List<int> _witnessBlipStaleBuffer = new List<int>(CrimeWitnessAndBoloEngine.MaxParallelWitnesses);
        private int _boloRadiusBlipHandle;
        private bool _hasSyncedBoloLkp;
        private int _syncedBoloBlipColour;
        private float _syncedBoloBlipRadius;
        private float _syncedBoloLkpX;
        private float _syncedBoloLkpY;
        private float _syncedBoloLkpZ;
        private long _lastGunfireCrimeMs;
        private long _lastAssaultCrimeMs;
        private long _lastJackCrimeMs;
        private BoloPhase _preTickBoloPhase;
        private long _pursuitBoardedMs;
        private bool _pursuitFallbackActive;
        private bool _patrolUnitLostThisInvestigation;
        private long _pursuitEnterDispatchedMs;
        private long _pursuitBoardingStartMs;
        private long _pursuitSampleMs;
        private float _pursuitSampleDistSq = -1f;
        private bool _pursuitEvasionSearchActive;
        private int _evasionCarWaypointIndex;
        private long _evasionCarLastDispatchedMs;
        private float _evasionCarTargetX;
        private float _evasionCarTargetY;
        private float _evasionOriginLastSeenX;
        private float _evasionOriginLastSeenY;
        private bool _pursuitChaseTaskActive;
        private bool _evasionChaseTaskActive;
        private int _patrolSpawnAngleIndex;

        public NpcBrainModule(
            EvoVConfig config,
            SurvivalStateService survivalState,
            PedCashPickupModule cashPickupModule,
            Func<bool> isCreatorOpen = null,
            Func<bool> isMenuOpen = null,
            EvoVLogger logger = null,
            Func<int, bool> isExternalManagedPed = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _cashPickupModule = cashPickupModule ?? throw new ArgumentNullException(nameof(cashPickupModule));
            _isCreatorOpen = isCreatorOpen;
            _isMenuOpen = isMenuOpen;
            _isExternalManagedPed = isExternalManagedPed;
            _logger = logger;
            NpcRegistry.ZoneResolver = (x, y, z) => EvoVNatives.GetNameOfZone(x, y, z);
        }

        public string Name => ModuleName;

        internal NpcRegistry Registry => _registry;

        internal EvoVConfig Config => _config;

        public int IntervalMs => 0;

        public WitnessStatusSnapshot CurrentStatusSnapshot { get; private set; } = WitnessStatusSnapshot.Empty;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        /// <summary>
        /// Lets the loot module publish the context prompt for the currently searchable NPC.
        /// Runs after the brain tick each frame, so its set wins over the brain's own clears.
        /// </summary>
        internal void SetContextPrompt(string prompt)
        {
            CurrentContextPrompt = prompt ?? string.Empty;
        }

        public bool ShouldAllowNaturalWanted()
        {
            return _crimeEngine.ShouldAllowVanillaWanted(_config.EnableWanted);
        }

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0 && _protectedBlipHandles.Contains(blipHandle);
        }

        public void NotifyCreatorPauseTick(long nowMs)
        {
            _crimeEngine.NotifyCreatorOpenTick(nowMs);
            _lastScanMs = nowMs;
            _gunfireCrimeQueued = false;
            _jackCrimeQueued = false;
            _assaultCrimeQueued = false;
            CurrentContextPrompt = string.Empty;
        }

        public void OnSandboxEnter()
        {
            EnsureHashesInitialized();
            ResetRuntimeState();
            _logger?.Debug(ModuleName, "NpcBrainModule initialized for Sandbox session.");
        }

        public void OnSandboxExit()
        {
            ResetRuntimeState();
            _logger?.Debug(ModuleName, "NpcBrainModule cleaned up on Sandbox exit.");
        }

        public void Update(long nowMs)
        {
            EnsureHashesInitialized();

            bool creatorOpen = _isCreatorOpen != null && _isCreatorOpen();
            bool menuOpen = _isMenuOpen != null && _isMenuOpen();
            if (creatorOpen)
            {
                NotifyCreatorPauseTick(nowMs);
                return;
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (playerPed.IsDead || Game.Player.IsDead)
            {
                ResetSurrenderLocksForPlayerDeath();
                if (_crimeEngine.CurrentBoloPhase != BoloPhase.Idle || _crimeEngine.ActiveWitnessCount != 0)
                {
                    ResetRuntimeState();
                }

                CurrentContextPrompt = string.Empty;
                CurrentStatusSnapshot = WitnessStatusSnapshot.Empty;
                return;
            }

            if (!menuOpen)
            {
                if (EvoVNatives.IsPedShooting(playerPed.Handle))
                {
                    _gunfireCrimeQueued = true;
                }

                if (EvoVNatives.IsPedJacking(playerPed.Handle))
                {
                    _jackCrimeQueued = true;
                }

                if (playerPed.IsInMeleeCombat || playerPed.IsPerformingMeleeAction)
                {
                    _assaultCrimeQueued = true;
                }
            }

            if (_lastScanMs > 0 && nowMs >= _lastScanMs && (nowMs - _lastScanMs) < ScanIntervalMs)
            {
                return;
            }

            _lastScanMs = nowMs;
            RunNpcTick(nowMs, playerPed, menuOpen);
            _gunfireCrimeQueued = false;
            _jackCrimeQueued = false;
            _assaultCrimeQueued = false;
        }

        private void RunNpcTick(long nowMs, Ped playerPed, bool menuOpen)
        {
            Vector3 playerPos = playerPed.Position;
            bool playerHoldingFirearm = IsHoldingFirearm(playerPed);
            int playerId = Game.Player.Handle;
            _preTickBoloPhase = _crimeEngine.CurrentBoloPhase;

            ScanNearbyPeds(nowMs, playerPed, playerPos, playerHoldingFirearm);
            UpdateWoundedNpcs(nowMs, playerPed, playerPos);
            UpdateSurrenderPresentation(nowMs);
            UpdateRestrainedPresentation(nowMs);

            if (!menuOpen)
            {
                ProcessSurrenderedDropTimers(nowMs, playerPed, playerPos);
                HandleAimThreatReaction(nowMs, playerPed);
                DetectDirectPlayerCrimes(nowMs, playerPed, playerId, playerPos);
            }
            else
            {
                CurrentContextPrompt = string.Empty;
            }

            DispatchPendingNpcTasks(nowMs, playerPed);
            ProcessPendingPostSurrenderReports(nowMs, playerPed, playerPos);

            SuspectAppearanceSnapshot playerAppearance = CapturePlayerSnapshot(playerPed);
            BuildActiveWitnessObservations(playerPos);
            int vanillaWanted = EvoVNatives.GetPlayerWantedLevel(playerId);
            bool starsGreyed = false;
            bool policeSeePlayer = false;
            Vector3 wantedCentre = Vector3.Zero;
            if (vanillaWanted > 0)
            {
                starsGreyed = EvoVNatives.ArePlayerStarsGreyedOut(playerId);
                policeSeePlayer = !starsGreyed;
                if (policeSeePlayer)
                {
                    wantedCentre = EvoVNatives.GetPlayerWantedCentrePosition(playerId);
                }
            }

            bool playerInVehicle = playerPed.IsInVehicle();
            Vector3 fallbackFwd = playerInVehicle && playerPed.CurrentVehicle != null && playerPed.CurrentVehicle.Exists()
                ? playerPed.CurrentVehicle.ForwardVector
                : playerPed.ForwardVector;

            // Honest LastSeen re-acquisition: the custom patrol unit can keep eyes on the
            // player during the greyed-star escape phase, so refresh LastSeen from that sighting.
            if (_crimeEngine.CurrentBoloPhase == BoloPhase.HotPursuit &&
                vanillaWanted > 0 && starsGreyed && _patrolCarUnit != null &&
                HasPatrolUnitClearSightToPlayer(_patrolCarUnit, playerPed, playerPos))
            {
                policeSeePlayer = true;
                wantedCentre = playerPos;
            }

            BoloTickResult boloResult = _crimeEngine.Update(
                nowMs,
                isCreatorOpen: false,
                enableWanted: _config.EnableWanted,
                vanillaWantedLevel: vanillaWanted,
                playerX: playerPos.X,
                playerY: playerPos.Y,
                playerZ: playerPos.Z,
                playerHoldingFirearm: playerHoldingFirearm,
                currentAppearance: playerAppearance,
                currentWitnessState: default,
                nearbyCops: _copLosBuffer,
                policeCurrentlySeePlayer: policeSeePlayer,
                policeSpottedX: wantedCentre.X,
                policeSpottedY: wantedCentre.Y,
                policeSpottedZ: wantedCentre.Z,
                playerInVehicle: playerInVehicle,
                fallbackDirX: fallbackFwd.X,
                fallbackDirY: fallbackFwd.Y,
                currentWitnessStates: _activeWitnessObsBuffer);

            CurrentStatusSnapshot = boloResult.Status;

            if (boloResult.DpoActivatedThisTick)
            {
                _patrolUnitLostThisInvestigation = false;
            }

            if (boloResult.TriggerHotPursuitThisTick && _config.EnableWanted)
            {
                EvoVNatives.SetMaxWantedLevel(5);
                int targetStars = Math.Max(boloResult.DesiredInitialWantedLevel, EvoVNatives.GetPlayerWantedLevel(playerId));
                EvoVNatives.SetPlayerWantedLevel(playerId, targetStars, disableNoMission: false);
                EvoVNatives.SetPlayerWantedLevelNow(playerId);
                EvoVToast.Post("~r~EvoV: Police identified you! Wanted active.", false);
            }
            else if (boloResult.PoliceDidNotRecognizeThisTick)
            {
                EvoVToast.Post("~b~EvoV: Patrol passed without recognizing you.", false);
            }

            bool dpoMaintainedThisTick = false;

            if (boloResult.ShouldClearEvoVSearchUnits)
            {
                if (_preTickBoloPhase == BoloPhase.Investigating &&
                    boloResult.InvestigationExpired &&
                    _patrolCarUnit != null &&
                    (_patrolCarUnit.Phase == PatrolCarPhase.SweepingOnFoot ||
                     _patrolCarUnit.Phase == PatrolCarPhase.Exiting))
                {
                    BeginPatrolCarDeparture(nowMs, playerPos);
                }
                else
                {
                    ReleaseSpawnedPatrolUnits();
                }
            }
            else if (_crimeEngine.CurrentBoloPhase == BoloPhase.Investigating)
            {
                bool phaseChanged = _preTickBoloPhase != BoloPhase.Investigating;
                if (phaseChanged)
                {
                    _patrolUnitLostThisInvestigation = false;
                }

                MaintainBoloPatrolUnits(nowMs, playerPos, phaseChanged);
            }
            else if (_crimeEngine.CurrentBoloPhase == BoloPhase.Searching)
            {
                bool phaseChanged = _preTickBoloPhase != BoloPhase.Searching;
                if (phaseChanged)
                {
                    _patrolUnitLostThisInvestigation = false;
                }

                MaintainBoloPatrolUnits(nowMs, playerPos, phaseChanged);
            }
            else if (_crimeEngine.CurrentBoloPhase == BoloPhase.HotPursuit)
            {
                MaintainBoloPursuitUnits(nowMs, playerPed, vanillaWanted, starsGreyed, wantedCentre);
            }
            else if (_crimeEngine.ActiveDpo != null)
            {
                MaintainDpoPatrol(nowMs, playerPos);
                dpoMaintainedThisTick = true;
            }
            else if (_patrolCarUnit != null && _patrolCarUnit.Phase != PatrolCarPhase.Departing)
            {
                // DPO was cleared (suspect changed appearance) while Idle: let the
                // patrol car drive off instead of orphaning it in the world.
                BeginPatrolCarDeparture(nowMs, playerPos);
            }

            if (_patrolCarUnit != null && _patrolCarUnit.Phase == PatrolCarPhase.Departing)
            {
                UpdatePatrolCarDeparting(nowMs, playerPos);
            }

            if (!dpoMaintainedThisTick && _dpoPatrolUnits.Count > 0)
            {
                // No active DPO branch this tick (record cleared, or a new investigation /
                // pursuit took over): retire the cars instead of leaving them circling.
                UpdateDpoPatrolTeardown(nowMs);
            }

            SyncWitnessAndBoloBlips();
        }































        private void ResetRuntimeState()
        {
            foreach (KeyValuePair<int, int> pair in _activeWitnessBlips)
            {
                EvoVNatives.RemoveBlip(pair.Value);
                _protectedBlipHandles.Remove(pair.Value);
            }

            _activeWitnessBlips.Clear();
            _witnessBlipStaleBuffer.Clear();

            if (_boloRadiusBlipHandle != 0)
            {
                EvoVNatives.RemoveBlip(_boloRadiusBlipHandle);
                _protectedBlipHandles.Remove(_boloRadiusBlipHandle);
                _boloRadiusBlipHandle = 0;
            }

            ReleaseSpawnedPatrolUnits();
            _protectedBlipHandles.Clear();
            _threatIntimidateCooldowns.Clear();
            _aimThreatUntilMs.Clear();
            _aimThreatLastReissueMs.Clear();
            _aimThreatStaleBuffer.Clear();
            _murderReportedVictimHandles.Clear();
            _murderVictimPruneBuffer.Clear();
            _copSightingStartedMs.Clear();
            _seenCopHandlesBuffer.Clear();
            _staleCopSightingBuffer.Clear();
            ResetWoundRuntimeState();
            ResetSurrenderPresentation();
            ResetRestrainedPresentation();
            _registry.Reset();
            _crimeEngine.Reset();
            _zoneHeat.Reset();
            CurrentStatusSnapshot = WitnessStatusSnapshot.Empty;
            CurrentContextPrompt = string.Empty;
            _gunfireCrimeQueued = false;
            _jackCrimeQueued = false;
            _assaultCrimeQueued = false;
            _hasSyncedBoloLkp = false;
            _syncedBoloBlipColour = 0;
            _syncedBoloBlipRadius = 0f;
            _evasionOriginLastSeenX = 0f;
            _evasionOriginLastSeenY = 0f;
            _pursuitChaseTaskActive = false;
            _evasionChaseTaskActive = false;
            _lastScanMs = 0;
        }








    }
}
