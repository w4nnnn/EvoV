using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Survival;
using GTA;
using GTA.Math;
using GTA.UI;

namespace EvoV.AI
{
    /// <summary>
    /// Centralized runtime AI module executing a single 200ms NPC scan feeding NpcRegistry,
    /// socio-tiered extortion, witness reporting, and GTA 6-style BOLO police investigation.
    /// </summary>
    public sealed class NpcBrainModule : IEvoVModule
    {
        private const string ModuleName = "NpcBrain";
        private const long ScanIntervalMs = 200;
        private const float NpcScanRadiusMeters = 70f;
        private const float FirearmExtortionRangeMeters = 14f;
        private const float UnarmedExtortionRangeMeters = 3.5f;
        private const float WitnessIntimidateRangeMeters = 10f;
        private const float SurrenderDropDelayMs = 1000f;
        private const int MaxSpawnedPatrolCops = 2;
        private const float CopSpawnDistanceMeters = 78f;
        private const uint CopPistolWeaponHash = 0x1B06D571u;

        private const float PatrolCarApproachSpeed = 22f;
        private const int PatrolCarDrivingStyle = 786471;
        private const float PatrolCarParkRadius = 3.5f;
        private const float InvestigationRadiusMeters = 60f;
        private const int MaxApproachRetries = 2;
        private const float MaxReParkDistanceMeters = 100f;
        private const float PatrolCarDepartSpeed = 24f;
        private const float PatrolCarDespawnDistanceMeters = 120f;
        private const long PatrolCarBoardTimeoutMs = 10000;
        private const long PatrolCarExitTimeoutMs = 4000;
        private const long PatrolCarPursuitGraceMs = 2500;
        private const long PatrolCarEnterReissueMs = 1500;
        private const long PatrolCarPursuitSampleMs = 2000;
        private const float DpoPatrolRadiusMeters = 225f;
        private const float DpoPatrolSpeed = 18f;
        private const float PatrolCarPursuitSpeed = 30f;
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
        private const float EvasionCarPatrolRadiusMeters = 45f;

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
            "SECURITY_GUARD",
            "PRIVATE_SECURITY"
        };

        private readonly EvoVConfig _config;
        private readonly SurvivalStateService _survivalState;
        private readonly PedCashPickupModule _cashPickupModule;
        private readonly Func<bool> _isCreatorOpen;
        private readonly Func<bool> _isMenuOpen;
        private readonly EvoVLogger _logger;

        private readonly NpcRegistry _registry = new NpcRegistry();
        private readonly CrimeWitnessAndBoloEngine _crimeEngine = new CrimeWitnessAndBoloEngine();

        private readonly List<NpcObservation> _scanBuffer = new List<NpcObservation>(48);
        private readonly Dictionary<int, Ped> _pedByHandleBuffer = new Dictionary<int, Ped>(48);
        private readonly List<WitnessCandidate> _witnessBuffer = new List<WitnessCandidate>(48);
        private readonly List<CopLosObservation> _copLosBuffer = new List<CopLosObservation>(16);
        private sealed class PatrolUnitTracker
        {
            public int UnitIndex;
            public int WaypointIndex = -1;
            public float TargetX;
            public float TargetY;
            public float TargetZ;
            public long LastDispatchedMs;
        }

        private sealed class PatrolCarUnit
        {
            public int CarHandle;
            public int DriverHandle;
            public int PassengerHandle;
            public PatrolCarPhase Phase;
            public float ParkX;
            public float ParkY;
            public float ParkZ;
            public float DespawnX;
            public float DespawnY;
            public float DespawnZ;
            public long LastTickMs;
            public long StartedMs;
            public float BestDistSq = -1f;
            public long LastProgressMs;
            public long ExitStartedMs;
            public int ApproachRetries;
        }

        private readonly List<int> _spawnedPatrolCopHandles = new List<int>(4);
        private readonly List<int> _recruitedAmbientCopHandles = new List<int>(4);
        private readonly Dictionary<int, PatrolUnitTracker> _patrolUnitTrackers = new Dictionary<int, PatrolUnitTracker>(4);
        private readonly Dictionary<int, int> _spawnedCopBlips = new Dictionary<int, int>(4);
        private readonly HashSet<int> _protectedBlipHandles = new HashSet<int>();
        private readonly Dictionary<int, long> _extortionCooldowns = new Dictionary<int, long>(16);
        private readonly Dictionary<int, long> _copSightingStartedMs = new Dictionary<int, long>(16);
        private readonly HashSet<int> _seenCopHandlesBuffer = new HashSet<int>();
        private readonly List<int> _staleCopSightingBuffer = new List<int>(16);
        private PatrolCarUnit _patrolCarUnit;
        private uint _copCarModelHash;
        private bool _pendingCopCarModel;

        private HashSet<uint> _copRelHashes;
        private HashSet<uint> _gangRelHashes;
        private uint _copModelHash;
        private bool _hasInitializedHashes;

        private long _lastScanMs;
        private bool _contextIntimidateQueued;
        private bool _gunfireCrimeQueued;
        private bool _jackCrimeQueued;
        private bool _assaultCrimeQueued;
        private bool _pendingCopSpawnModel;
        private int _activeWitnessBlipHandle;
        private int _activeWitnessPedBlipTarget;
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
        private int _dpoPatrolWaypointIndex;
        private long _dpoPatrolLastDispatchedMs;
        private float _dpoPatrolTargetX;
        private float _dpoPatrolTargetY;
        private bool _pursuitEvasionSearchActive;
        private int _evasionCarWaypointIndex;
        private long _evasionCarLastDispatchedMs;
        private float _evasionCarTargetX;
        private float _evasionCarTargetY;
        private int _patrolSpawnAngleIndex;

        public NpcBrainModule(
            EvoVConfig config,
            SurvivalStateService survivalState,
            PedCashPickupModule cashPickupModule,
            Func<bool> isCreatorOpen = null,
            Func<bool> isMenuOpen = null,
            EvoVLogger logger = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _cashPickupModule = cashPickupModule ?? throw new ArgumentNullException(nameof(cashPickupModule));
            _isCreatorOpen = isCreatorOpen;
            _isMenuOpen = isMenuOpen;
            _logger = logger;
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public WitnessStatusSnapshot CurrentStatusSnapshot { get; private set; } = WitnessStatusSnapshot.Empty;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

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
            _contextIntimidateQueued = false;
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
                if (_crimeEngine.CurrentBoloPhase != BoloPhase.Idle || _crimeEngine.ActiveWitnessPedHandle != 0)
                {
                    ResetRuntimeState();
                }

                CurrentContextPrompt = string.Empty;
                CurrentStatusSnapshot = WitnessStatusSnapshot.Empty;
                return;
            }

            if (!menuOpen)
            {
                if (Game.IsControlJustPressed(Control.Context))
                {
                    _contextIntimidateQueued = true;
                }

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
            _contextIntimidateQueued = false;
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

            if (!menuOpen)
            {
                ProcessSurrenderedDropTimers(nowMs, playerPed, playerPos);
                HandleExtortionAndPrompt(nowMs, playerPed, playerId, playerPos, playerHoldingFirearm);
                DetectDirectPlayerCrimes(nowMs, playerPed, playerId, playerPos);
            }
            else
            {
                CurrentContextPrompt = string.Empty;
            }

            DispatchPendingNpcTasks(nowMs, playerPed);

            SuspectAppearanceSnapshot playerAppearance = CapturePlayerSnapshot(playerPed);
            WitnessCandidate activeWitnessState = BuildActiveWitnessObservation(playerPos);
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
                currentWitnessState: activeWitnessState,
                nearbyCops: _copLosBuffer,
                policeCurrentlySeePlayer: policeSeePlayer,
                policeSpottedX: wantedCentre.X,
                policeSpottedY: wantedCentre.Y,
                policeSpottedZ: wantedCentre.Z);

            CurrentStatusSnapshot = boloResult.Status;

            if (boloResult.DpoActivatedThisTick)
            {
                _dpoPatrolWaypointIndex = 0;
                _dpoPatrolLastDispatchedMs = 0;
                _dpoPatrolTargetX = 0f;
                _dpoPatrolTargetY = 0f;
                _patrolUnitLostThisInvestigation = false;
            }

            if (boloResult.TriggerHotPursuitThisTick && _config.EnableWanted)
            {
                EvoVNatives.SetMaxWantedLevel(5);
                int targetStars = Math.Max(boloResult.DesiredInitialWantedLevel, EvoVNatives.GetPlayerWantedLevel(playerId));
                EvoVNatives.SetPlayerWantedLevel(playerId, targetStars, disableNoMission: false);
                EvoVNatives.SetPlayerWantedLevelNow(playerId);
                Notification.PostTicker("~r~EvoV: Police identified you! Wanted active.", false);
            }
            else if (boloResult.PoliceDidNotRecognizeThisTick)
            {
                Notification.PostTicker("~b~EvoV: Patrol passed without recognizing you.", false);
            }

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

            SyncWitnessAndBoloBlips();
        }

        private void MaintainBoloPursuitUnits(long nowMs, Ped playerPed, int vanillaWanted, bool starsGreyed, Vector3 wantedCentre)
        {
            if (_patrolCarUnit == null ||
                (_patrolCarUnit.Phase != PatrolCarPhase.SweepingOnFoot &&
                 _patrolCarUnit.Phase != PatrolCarPhase.Exiting &&
                 _patrolCarUnit.Phase != PatrolCarPhase.Approaching))
            {
                return;
            }

            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            bool livePursuit = BoloPatrolPlanner.ShouldUseLivePursuitTracking(vanillaWanted, starsGreyed);
            Vector3 frozenLastSeen = new Vector3(_crimeEngine.LastSeenX, _crimeEngine.LastSeenY, _crimeEngine.LastSeenZ);
            if (frozenLastSeen == Vector3.Zero)
            {
                frozenLastSeen = wantedCentre != Vector3.Zero
                    ? wantedCentre
                    : new Vector3(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ);
            }

            if (!livePursuit)
            {
                _pursuitFallbackActive = false;
                _pursuitBoardedMs = 0;
                _pursuitSampleMs = 0;
                _pursuitSampleDistSq = -1f;
            }
            else
            {
                _pursuitEvasionSearchActive = false;
                _evasionCarWaypointIndex = 0;
                _evasionCarLastDispatchedMs = 0;
                _evasionCarTargetX = 0f;
                _evasionCarTargetY = 0f;
            }

            if (!playerPed.IsInVehicle())
            {
                _pursuitFallbackActive = false;
                _pursuitBoardedMs = 0;
                _pursuitEnterDispatchedMs = 0;
                _pursuitBoardingStartMs = 0;
                _pursuitSampleMs = 0;
                _pursuitSampleDistSq = -1f;

                EngageFootPursuitOrEvasion(nowMs, unit, playerPed, livePursuit, frozenLastSeen);
                return;
            }

            bool driverBoarded = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, false);
            bool passengerBoarded = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, false);

            if (!(driverBoarded && passengerBoarded))
            {
                if (_pursuitBoardingStartMs <= 0)
                {
                    _pursuitBoardingStartMs = nowMs;
                }

                if (nowMs >= _pursuitBoardingStartMs &&
                    (nowMs - _pursuitBoardingStartMs) >= PatrolCarBoardTimeoutMs)
                {
                    EngageFootPursuitOrEvasion(nowMs, unit, playerPed, livePursuit, frozenLastSeen);
                    return;
                }

                if (_pursuitEnterDispatchedMs <= 0 ||
                    (nowMs >= _pursuitEnterDispatchedMs && (nowMs - _pursuitEnterDispatchedMs) >= PatrolCarEnterReissueMs))
                {
                    if (!driverBoarded)
                    {
                        EvoVNatives.TaskEnterVehicle(unit.DriverHandle, unit.CarHandle, 8000, -1, 2.0f, 1);
                    }

                    if (!passengerBoarded)
                    {
                        EvoVNatives.TaskEnterVehicle(unit.PassengerHandle, unit.CarHandle, 8000, 0, 2.0f, 1);
                    }

                    _pursuitEnterDispatchedMs = nowMs;
                }

                return;
            }

            _pursuitEnterDispatchedMs = 0;
            _pursuitBoardingStartMs = 0;

            if (!livePursuit)
            {
                DispatchCarEvasionSearch(nowMs, unit, car, frozenLastSeen);
                return;
            }

            if (_pursuitBoardedMs <= 0)
            {
                _pursuitBoardedMs = nowMs;
                _pursuitSampleMs = 0;
                _pursuitSampleDistSq = -1f;
            }

            Vector3 carPos = car.Position;
            Vector3 playerPos = playerPed.Position;
            float dx = carPos.X - playerPos.X;
            float dy = carPos.Y - playerPos.Y;
            float dz = carPos.Z - playerPos.Z;
            float distSq = (dx * dx) + (dy * dy) + (dz * dz);

            if (!_pursuitFallbackActive && (nowMs - _pursuitBoardedMs) >= PatrolCarPursuitGraceMs)
            {
                if (_pursuitSampleMs <= 0 || _pursuitSampleDistSq <= 0f)
                {
                    _pursuitSampleMs = nowMs;
                    _pursuitSampleDistSq = distSq;
                }
                else if (nowMs >= _pursuitSampleMs && (nowMs - _pursuitSampleMs) >= PatrolCarPursuitSampleMs)
                {
                    // Car is not closing if it failed to reduce distance by >2 m over the sample window.
                    bool notClosing = distSq >= (_pursuitSampleDistSq - 4.0f);
                    if (notClosing)
                    {
                        _pursuitFallbackActive = true;
                    }

                    _pursuitSampleMs = nowMs;
                    _pursuitSampleDistSq = distSq;
                }
            }

            if (_pursuitFallbackActive)
            {
                Vector3 pursuitTarget = wantedCentre != Vector3.Zero ? wantedCentre : frozenLastSeen;
                EvoVNatives.TaskVehicleDriveToCoordLongrange(
                    unit.DriverHandle,
                    unit.CarHandle,
                    pursuitTarget.X,
                    pursuitTarget.Y,
                    pursuitTarget.Z,
                    PatrolCarPursuitSpeed,
                    PatrolCarDrivingStyle,
                    PatrolCarParkRadius);
            }
        }

        private void EngageFootPursuitOrEvasion(long nowMs, PatrolCarUnit unit, Ped playerPed, bool livePursuit, Vector3 frozenLastSeen)
        {
            if (livePursuit)
            {
                foreach (int handle in new[] { unit.DriverHandle, unit.PassengerHandle })
                {
                    var cop = Entity.FromHandle(handle) as Ped;
                    if (cop != null && cop.Exists() && !cop.IsDead && !cop.IsInCombat)
                    {
                        EvoVNatives.TaskCombatPed(handle, playerPed.Handle);
                    }
                }
            }
            else
            {
                DispatchFootEvasionSearch(nowMs, unit, playerPed, frozenLastSeen);
            }
        }

        private void DispatchCarEvasionSearch(long nowMs, PatrolCarUnit unit, Vehicle car, Vector3 frozenLastSeen)
        {
            if (!_pursuitEvasionSearchActive)
            {
                _pursuitEvasionSearchActive = true;
                _evasionCarWaypointIndex = 0;
                _evasionCarLastDispatchedMs = 0;
                EvoVNatives.ClearPedTasks(unit.DriverHandle);
            }

            Vector3 carPos = car.Position;
            float checkX = _evasionCarLastDispatchedMs > 0 ? _evasionCarTargetX : frozenLastSeen.X;
            float checkY = _evasionCarLastDispatchedMs > 0 ? _evasionCarTargetY : frozenLastSeen.Y;

            if (!BoloPatrolPlanner.ShouldAdvanceWaypoint(
                    carPos.X,
                    carPos.Y,
                    checkX,
                    checkY,
                    _evasionCarLastDispatchedMs,
                    nowMs))
            {
                return;
            }

            _evasionCarWaypointIndex = (_evasionCarWaypointIndex + 1) % 8;
            PatrolWaypoint next = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(
                frozenLastSeen.X,
                frozenLastSeen.Y,
                frozenLastSeen.Z,
                EvasionCarPatrolRadiusMeters,
                _evasionCarWaypointIndex);

            float destX = next.X;
            float destY = next.Y;
            float destZ = next.Z;
            if (EvoVNatives.TryGetClosestVehicleNode(next.X, next.Y, next.Z, out Vector3 safePos))
            {
                destX = safePos.X;
                destY = safePos.Y;
                destZ = safePos.Z;
            }

            _evasionCarTargetX = destX;
            _evasionCarTargetY = destY;
            _evasionCarLastDispatchedMs = nowMs;
            EvoVNatives.TaskVehicleDriveToCoordLongrange(
                unit.DriverHandle,
                unit.CarHandle,
                destX,
                destY,
                destZ,
                DpoPatrolSpeed,
                PatrolCarDrivingStyle,
                PatrolCarParkRadius);
        }

        private void DispatchFootEvasionSearch(long nowMs, PatrolCarUnit unit, Ped playerPed, Vector3 frozenLastSeen)
        {
            if (!_pursuitEvasionSearchActive)
            {
                _pursuitEvasionSearchActive = true;
                _patrolUnitTrackers.Clear();
                _patrolUnitTrackers[unit.DriverHandle] = new PatrolUnitTracker { UnitIndex = 0 };
                _patrolUnitTrackers[unit.PassengerHandle] = new PatrolUnitTracker { UnitIndex = 1 };

                foreach (int handle in new[] { unit.DriverHandle, unit.PassengerHandle })
                {
                    var cop = Entity.FromHandle(handle) as Ped;
                    if (cop != null && cop.Exists() && !cop.IsDead && !HasPedClearSightToPlayer(cop, playerPed))
                    {
                        EvoVNatives.ClearPedTasks(handle);
                    }
                }
            }

            foreach (int handle in new[] { unit.DriverHandle, unit.PassengerHandle })
            {
                var cop = Entity.FromHandle(handle) as Ped;
                if (cop == null || !cop.Exists() || cop.IsDead)
                {
                    continue;
                }

                if (HasPedClearSightToPlayer(cop, playerPed))
                {
                    if (_patrolUnitTrackers.TryGetValue(handle, out PatrolUnitTracker activeTracker))
                    {
                        activeTracker.LastDispatchedMs = 0;
                    }

                    if (!cop.IsInCombat)
                    {
                        EvoVNatives.TaskCombatPed(handle, playerPed.Handle);
                    }

                    continue;
                }

                if (cop.IsInCombat)
                {
                    EvoVNatives.ClearPedTasks(handle);
                }

                if (!_patrolUnitTrackers.TryGetValue(handle, out PatrolUnitTracker tracker))
                {
                    tracker = new PatrolUnitTracker { UnitIndex = handle == unit.DriverHandle ? 0 : 1 };
                    _patrolUnitTrackers[handle] = tracker;
                }

                AdvanceAndDispatchFootWaypoint(
                    nowMs,
                    handle,
                    cop,
                    tracker,
                    frozenLastSeen.X,
                    frozenLastSeen.Y,
                    frozenLastSeen.Z,
                    1.85f);
            }
        }

        private void MaintainDpoPatrol(long nowMs, Vector3 playerPos)
        {
            DpoBulletin dpo = _crimeEngine.ActiveDpo;
            if (dpo == null)
            {
                return;
            }

            if (_patrolCarUnit != null && !IsPatrolCarUnitAlive(_patrolCarUnit))
            {
                // The patrol car was wrecked or its crew died: release it so a fresh
                // unit can be dispatched instead of leaving the DPO patrol dead.
                ReleasePatrolCarUnit();
                _patrolUnitLostThisInvestigation = false;
                _dpoPatrolLastDispatchedMs = 0;
                _dpoPatrolTargetX = 0f;
                _dpoPatrolTargetY = 0f;
            }

            if (!dpo.IsActive)
            {
                if (_patrolCarUnit != null && _patrolCarUnit.Phase != PatrolCarPhase.Departing)
                {
                    BeginPatrolCarDeparture(nowMs, playerPos);
                }

                return;
            }

            if (_patrolCarUnit == null)
            {
                if (!_patrolUnitLostThisInvestigation)
                {
                    TryCreatePatrolCarUnit(playerPos);
                }

                return;
            }

            PatrolCarUnit unit = _patrolCarUnit;
            if (unit.Phase == PatrolCarPhase.Departing)
            {
                return;
            }

            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);

            Vector3 carPos = car.Position;
            float checkX = _dpoPatrolLastDispatchedMs > 0 ? _dpoPatrolTargetX : dpo.LastSeenX;
            float checkY = _dpoPatrolLastDispatchedMs > 0 ? _dpoPatrolTargetY : dpo.LastSeenY;

            if (!BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(
                    carPos.X,
                    carPos.Y,
                    checkX,
                    checkY,
                    _dpoPatrolLastDispatchedMs,
                    nowMs))
            {
                return;
            }

            _dpoPatrolWaypointIndex = (_dpoPatrolWaypointIndex + 1) % 8;
            PatrolWaypoint next = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(
                dpo.LastSeenX, dpo.LastSeenY, dpo.LastSeenZ, DpoPatrolRadiusMeters, _dpoPatrolWaypointIndex);

            float destX = next.X;
            float destY = next.Y;
            float destZ = next.Z;
            if (EvoVNatives.TryGetClosestVehicleNode(next.X, next.Y, next.Z, out Vector3 safePos))
            {
                destX = safePos.X;
                destY = safePos.Y;
                destZ = safePos.Z;
            }

            _dpoPatrolTargetX = destX;
            _dpoPatrolTargetY = destY;
            _dpoPatrolLastDispatchedMs = nowMs;
            EvoVNatives.TaskVehicleDriveToCoordLongrange(
                unit.DriverHandle,
                unit.CarHandle,
                destX,
                destY,
                destZ,
                DpoPatrolSpeed,
                PatrolCarDrivingStyle,
                PatrolCarParkRadius);
        }

        private void BeginPatrolCarDeparture(long nowMs, Vector3 playerPos)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            EvoVNatives.TaskEnterVehicle(unit.DriverHandle, unit.CarHandle, 8000, -1, 2.0f, 1);
            EvoVNatives.TaskEnterVehicle(unit.PassengerHandle, unit.CarHandle, 8000, 0, 2.0f, 1);

            float despawnX = playerPos.X + PatrolCarDespawnDistanceMeters;
            float despawnY = playerPos.Y;
            float despawnZ = playerPos.Z;
            if (EvoVNatives.TryGetClosestVehicleNode(despawnX, despawnY, despawnZ, out Vector3 despawnPos) ||
                EvoVNatives.TryGetSafeCoordForPed(despawnX, despawnY, despawnZ, out despawnPos))
            {
                despawnX = despawnPos.X;
                despawnY = despawnPos.Y;
                despawnZ = despawnPos.Z;
            }

            unit.DespawnX = despawnX;
            unit.DespawnY = despawnY;
            unit.DespawnZ = despawnZ;
            unit.Phase = PatrolCarPhase.Departing;
            unit.LastTickMs = nowMs;
        }

        private void UpdatePatrolCarDeparting(long nowMs, Vector3 playerPos)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                ReleaseSpawnedPatrolUnits();
                return;
            }

            bool driverBoarded = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, false);
            bool passengerBoarded = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, false);
            if (driverBoarded && passengerBoarded)
            {
                EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);
                EvoVNatives.TaskVehicleDriveToCoordLongrange(
                    unit.DriverHandle,
                    unit.CarHandle,
                    unit.DespawnX,
                    unit.DespawnY,
                    unit.DespawnZ,
                    PatrolCarDepartSpeed,
                    PatrolCarDrivingStyle,
                    PatrolCarParkRadius);

                Vector3 carPos = car.Position;
                if (BoloPatrolPlanner.ShouldDespawnAfterDepart(
                        carPos.X,
                        carPos.Y,
                        unit.DespawnX,
                        unit.DespawnY,
                        unit.LastTickMs,
                        nowMs))
                {
                    ReleaseSpawnedPatrolUnits();
                }
            }
            else if (unit.LastTickMs > 0 && nowMs >= unit.LastTickMs &&
                     (nowMs - unit.LastTickMs) >= PatrolCarBoardTimeoutMs)
            {
                ReleaseSpawnedPatrolUnits();
            }
        }

        private void ScanNearbyPeds(long nowMs, Ped playerPed, Vector3 playerPos, bool playerHoldingFirearm)
        {
            _scanBuffer.Clear();
            _pedByHandleBuffer.Clear();
            _copLosBuffer.Clear();
            _seenCopHandlesBuffer.Clear();

            bool evaluateCopLos = _crimeEngine.CurrentBoloPhase == BoloPhase.Investigating ||
                                  _crimeEngine.CurrentBoloPhase == BoloPhase.Searching ||
                                  _crimeEngine.ActiveDpo != null;
            if (!evaluateCopLos && _copSightingStartedMs.Count > 0)
            {
                _copSightingStartedMs.Clear();
            }

            float copLosAdmitMeters = _crimeEngine.FastEscalationActive
                ? CrimeWitnessAndBoloEngine.FastEscalationDistanceMeters
                : CrimeWitnessAndBoloEngine.GeneralBoloLosMeters;

            Ped[] nearby = World.GetNearbyPeds(playerPed, NpcScanRadiusMeters);
            if (nearby != null)
            {
                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped p = nearby[i];
                    if (p == null || !p.Exists() || p.IsPlayer || !p.IsHuman)
                    {
                        continue;
                    }

                    int handle = p.Handle;
                    Vector3 pos = p.Position;
                    int pedType = EvoVNatives.GetPedType(handle);
                    uint relHash = EvoVNatives.GetPedRelationshipGroupHash(handle);
                    bool isCop = pedType == 6 || pedType == 27 || _copRelHashes.Contains(relHash);
                    bool isGang = !isCop && (pedType == 20 || pedType == 29 || _gangRelHashes.Contains(relHash));
                    bool isDeadOrInjured = p.IsDead || p.IsInjured;
                    Weapon curWep = p.Weapons?.Current;
                    bool hasWeapon = curWep != null && curWep.Hash != WeaponHash.Unarmed;
                    int money = Math.Max(0, p.Money);
                    string zone = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);

                    _pedByHandleBuffer[handle] = p;
                    _scanBuffer.Add(new NpcObservation(
                        handle,
                        pos.X,
                        pos.Y,
                        pos.Z,
                        isDeadOrInjured,
                        isCop,
                        isGang,
                        hasWeapon,
                        pedType,
                        money,
                        zone));

                    if (isCop && !isDeadOrInjured && evaluateCopLos)
                    {
                        float dist = Vector3.Distance(playerPos, pos);
                        if (dist <= copLosAdmitMeters)
                        {
                            _seenCopHandlesBuffer.Add(handle);
                            bool hasRawLos = HasPedClearSightToPlayer(p, playerPed, dist);
                            long firstSeenMs = _copSightingStartedMs.TryGetValue(handle, out long prevSeenMs) ? prevSeenMs : 0;
                            bool confirmedLos = BoloPatrolPlanner.UpdateCopSightingStreak(
                                hasRawLos,
                                dist,
                                playerHoldingFirearm,
                                _crimeEngine.FastEscalationActive,
                                ref firstSeenMs,
                                nowMs);
                            if (firstSeenMs > 0)
                            {
                                _copSightingStartedMs[handle] = firstSeenMs;
                            }
                            else
                            {
                                _copSightingStartedMs.Remove(handle);
                            }

                            _copLosBuffer.Add(new CopLosObservation(handle, dist, confirmedLos));
                        }
                    }
                }
            }

            if (evaluateCopLos && _copSightingStartedMs.Count > 0)
            {
                _staleCopSightingBuffer.Clear();
                foreach (int trackedHandle in _copSightingStartedMs.Keys)
                {
                    if (!_seenCopHandlesBuffer.Contains(trackedHandle))
                    {
                        _staleCopSightingBuffer.Add(trackedHandle);
                    }
                }

                for (int i = 0; i < _staleCopSightingBuffer.Count; i++)
                {
                    _copSightingStartedMs.Remove(_staleCopSightingBuffer[i]);
                }
            }

            _registry.BeginScanFrame(nowMs, _scanBuffer, playerPos.X, playerPos.Y, playerPos.Z);
        }

        private static bool HasPedClearSightToPlayer(Ped observerPed, Ped playerPed, float precomputedDist = -1f)
        {
            if (observerPed == null || !observerPed.Exists() || playerPed == null || !playerPed.Exists())
            {
                return false;
            }

            Vector3 obsPos = observerPed.Position;
            Vector3 plyPos = playerPed.Position;
            float dist = precomputedDist >= 0f ? precomputedDist : Vector3.Distance(obsPos, plyPos);
            Vector3 fwd = observerPed.ForwardVector;
            if (!BoloPatrolPlanner.IsWithinVisionCone(fwd.X, fwd.Y, plyPos.X - obsPos.X, plyPos.Y - obsPos.Y, dist))
            {
                return false;
            }

            int traceType = (observerPed.IsInVehicle() || playerPed.IsInVehicle())
                ? LosFlagsInVehicle
                : LosFlagsOnFoot;
            return EvoVNatives.HasEntityClearLosToEntityAdjustForCover(observerPed.Handle, playerPed.Handle, traceType);
        }

        private void HandleExtortionAndPrompt(
            long nowMs,
            Ped playerPed,
            int playerId,
            Vector3 playerPos,
            bool playerHoldingFirearm)
        {
            if (playerPed.IsInVehicle())
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            int aimedHandle = 0;
            bool isAimThreat = false;
            if (playerHoldingFirearm && EvoVNatives.IsPlayerFreeAiming(playerId) &&
                EvoVNatives.TryGetEntityPlayerIsFreeAimingAt(playerId, out int freeAimHandle))
            {
                aimedHandle = freeAimHandle;
                isAimThreat = true;
            }
            else if (Game.Player.TargetedEntity is Ped targetedPed && targetedPed.Exists() && !targetedPed.IsPlayer)
            {
                aimedHandle = targetedPed.Handle;
                isAimThreat = playerHoldingFirearm || EvoVNatives.IsPlayerFreeAiming(playerId);
            }
            else if (Game.Player.LockedOnEntity is Ped lockedPed && lockedPed.Exists() && !lockedPed.IsPlayer)
            {
                aimedHandle = lockedPed.Handle;
                isAimThreat = playerHoldingFirearm;
            }

            int witnessCloseHandle = FindWitnessForIntimidation(playerPed, playerPos);
            int closeCandidateHandle = witnessCloseHandle != 0
                ? witnessCloseHandle
                : FindClosestEligibleExtortionTarget(playerPed, playerPos);

            if (witnessCloseHandle != 0)
            {
                CurrentContextPrompt = "[E] Intimidate Witness";
            }
            else if (!playerHoldingFirearm && closeCandidateHandle != 0)
            {
                CurrentContextPrompt = "[E] Intimidate Target";
            }
            else
            {
                CurrentContextPrompt = string.Empty;
            }

            int triggerHandle = 0;
            if (isAimThreat && aimedHandle != 0)
            {
                triggerHandle = aimedHandle;
            }
            else if (_contextIntimidateQueued && (aimedHandle != 0 || closeCandidateHandle != 0))
            {
                triggerHandle = aimedHandle != 0 ? aimedHandle : closeCandidateHandle;
            }

            if (triggerHandle == 0 ||
                !_registry.TryGetState(triggerHandle, out NpcTrackedState target) ||
                !_pedByHandleBuffer.TryGetValue(triggerHandle, out Ped targetPed) ||
                !targetPed.Exists())
            {
                return;
            }

            bool targetingActiveWitness = target.PedHandle == _crimeEngine.ActiveWitnessPedHandle;
            float maxRange = targetingActiveWitness
                ? WitnessIntimidateRangeMeters
                : (isAimThreat && playerHoldingFirearm ? FirearmExtortionRangeMeters : UnarmedExtortionRangeMeters);
            float dist = Vector3.Distance(playerPos, targetPed.Position);
            if (dist > maxRange)
            {
                return;
            }

            // Active intimidation toward a reporting witness stops the witness report immediately.
            if (targetingActiveWitness)
            {
                _registry.RequestStateTransition(target.PedHandle, NpcBehaviorState.Fleeing, nowMs, 7000, forceOverride: true);
                target.HasBeenExtorted = true;
                Notification.PostTicker("~g~EvoV: Witness intimidated!", false);
                return;
            }

            if (target.HasBeenExtorted || target.CurrentState != NpcBehaviorState.Idle)
            {
                return;
            }

            if (_extortionCooldowns.TryGetValue(target.PedHandle, out long cooldownUntil) && nowMs < cooldownUntil)
            {
                return;
            }

            if (!EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, targetPed.Handle))
            {
                return;
            }

            _extortionCooldowns[target.PedHandle] = nowMs + 1500;

            bool alliesOrCopsNear = HasNearbyAlliesOrCops(target, distLimit: 15f);
            ExtortionResolution resolution = NpcExtortionEvaluator.EvaluateExtortion(
                target,
                target.SocioTier,
                playerHoldingFirearm,
                alliesOrCopsNear,
                seed: (int)(nowMs / 250));

            if (!resolution.IsEligible)
            {
                return;
            }

            switch (resolution.Reaction)
            {
                case ExtortionReaction.Surrender:
                    target.HasBeenExtorted = true;
                    target.CashDroppedForExtortion = false;
                    target.PendingExtortionDropAmount = resolution.DropAmount;
                    _registry.RequestStateTransition(target.PedHandle, NpcBehaviorState.Surrendered, nowMs, 9000);
                    break;
                case ExtortionReaction.Retaliate:
                    target.HasBeenExtorted = true;
                    _registry.RequestStateTransition(target.PedHandle, NpcBehaviorState.Combat, nowMs, 15000);
                    break;
                case ExtortionReaction.Flee:
                default:
                    target.HasBeenExtorted = true;
                    _registry.RequestStateTransition(target.PedHandle, NpcBehaviorState.Fleeing, nowMs, 9000);
                    break;
            }

            TriggerCrimeReport(nowMs, CrimeEventKind.Extortion, playerPed, targetPed.Position, excludedPedHandle: target.PedHandle);
        }

        private void ProcessSurrenderedDropTimers(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState st = pair.Value;
                if (st.CurrentState != NpcBehaviorState.Surrendered ||
                    st.CashDroppedForExtortion ||
                    st.PendingExtortionDropAmount <= 0 ||
                    st.IsDeadOrInjured)
                {
                    continue;
                }

                float dist = Vector3.Distance(playerPos, new Vector3(st.X, st.Y, st.Z));
                bool readyByTime = (nowMs - st.SurrenderedAtMs) >= SurrenderDropDelayMs;
                if (!readyByTime && dist > UnarmedExtortionRangeMeters && !_contextIntimidateQueued)
                {
                    continue;
                }

                st.CashDroppedForExtortion = true;
                int amount = st.PendingExtortionDropAmount;
                EvoVNatives.SetPedMoney(st.PedHandle, 0);
                EvoVNatives.CreateMoneyPickups(st.X, st.Y, st.Z, amount, amount: 1, modelHash: 0);
                _cashPickupModule.RegisterExternalCashDrop(nowMs, st.X, st.Y, st.Z, amount, sourcePedHandle: st.PedHandle);
                Notification.PostTicker($"~g~EvoV: Target dropped ${amount}.", false);
            }
        }

        private void DetectDirectPlayerCrimes(long nowMs, Ped playerPed, int playerId, Vector3 playerPos)
        {
            if (_gunfireCrimeQueued && (nowMs - _lastGunfireCrimeMs) >= 1500)
            {
                _lastGunfireCrimeMs = nowMs;
                TriggerCrimeReport(nowMs, CrimeEventKind.Gunfire, playerPed, playerPos);
                return;
            }

            if (_jackCrimeQueued && (nowMs - _lastJackCrimeMs) >= 2500)
            {
                _lastJackCrimeMs = nowMs;
                TriggerCrimeReport(nowMs, CrimeEventKind.VehicleTheft, playerPed, playerPos, preferTryingVehicle: true);
                return;
            }

            if (_assaultCrimeQueued && (nowMs - _lastAssaultCrimeMs) >= 2000)
            {
                _lastAssaultCrimeMs = nowMs;
                TriggerCrimeReport(nowMs, CrimeEventKind.Assault, playerPed, playerPos);
            }
        }

        private void TriggerCrimeReport(
            long nowMs,
            CrimeEventKind kind,
            Ped playerPed,
            Vector3 crimePos,
            int excludedPedHandle = 0,
            bool preferTryingVehicle = false)
        {
            BuildWitnessCandidates(playerPed, crimePos, kind, excludedPedHandle);
            SuspectAppearanceSnapshot snapshot = CapturePlayerSnapshot(playerPed, preferTryingVehicle);
            _crimeEngine.ReportCrime(
                nowMs,
                kind,
                crimePos.X,
                crimePos.Y,
                crimePos.Z,
                snapshot,
                _witnessBuffer,
                _config.EnableWanted);

            if (_crimeEngine.ActiveWitnessPedHandle != 0)
            {
                _registry.RequestStateTransition(
                    _crimeEngine.ActiveWitnessPedHandle,
                    NpcBehaviorState.ReportingCrime,
                    nowMs,
                    8000,
                    forceOverride: true);
            }
        }

        private void BuildWitnessCandidates(Ped playerPed, Vector3 crimePos, CrimeEventKind kind, int excludedPedHandle)
        {
            _witnessBuffer.Clear();
            float maxCheckDist = kind == CrimeEventKind.Gunfire
                ? Math.Max(CrimeWitnessAndBoloEngine.MaxWitnessSightMeters, CrimeWitnessAndBoloEngine.MaxGunfireAudibleMeters)
                : CrimeWitnessAndBoloEngine.MaxWitnessSightMeters;

            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.PedHandle == 0 || obs.PedHandle == excludedPedHandle || obs.IsDeadOrInjured)
                {
                    continue;
                }

                if (!_registry.TryGetState(obs.PedHandle, out NpcTrackedState state))
                {
                    continue;
                }

                if (state.HasBeenExtorted ||
                    state.CurrentState == NpcBehaviorState.Surrendered ||
                    state.CurrentState == NpcBehaviorState.Fleeing ||
                    state.CurrentState == NpcBehaviorState.Combat ||
                    state.CurrentState == NpcBehaviorState.ReportingCrime)
                {
                    continue;
                }

                float dist = Vector3.Distance(crimePos, new Vector3(obs.X, obs.Y, obs.Z));
                if (dist > maxCheckDist)
                {
                    continue;
                }

                bool hasLos = _pedByHandleBuffer.TryGetValue(obs.PedHandle, out Ped obsPed)
                    ? HasPedClearSightToPlayer(obsPed, playerPed, dist)
                    : EvoVNatives.HasEntityClearLosToEntityAdjustForCover(obs.PedHandle, playerPed.Handle, LosFlagsOnFoot);
                _witnessBuffer.Add(new WitnessCandidate(
                    obs.PedHandle,
                    obs.X,
                    obs.Y,
                    obs.Z,
                    !obs.IsDeadOrInjured,
                    obs.IsCop,
                    hasLos,
                    dist,
                    isIntimidatedOrBroken: false));
            }
        }

        private void DispatchPendingNpcTasks(long nowMs, Ped playerPed)
        {
            int playerHandle = playerPed.Handle;
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                int handle = pair.Key;
                if (!_registry.NeedsTaskDispatch(handle, out NpcBehaviorState state))
                {
                    continue;
                }

                if (!_pedByHandleBuffer.TryGetValue(handle, out Ped ped) || !ped.Exists() || ped.IsDead)
                {
                    continue;
                }

                switch (state)
                {
                    case NpcBehaviorState.Surrendered:
                        EvoVNatives.TaskHandsUp(handle, 9000, playerHandle, 9000);
                        break;
                    case NpcBehaviorState.ReportingCrime:
                        // Flee away from crime scene while call timer counts down (do not overwrite primary flee task with phone task).
                        EvoVNatives.TaskReactAndFleePed(handle, playerHandle);
                        break;
                    case NpcBehaviorState.Fleeing:
                        EvoVNatives.TaskReactAndFleePed(handle, playerHandle);
                        break;
                    case NpcBehaviorState.Combat:
                        EvoVNatives.TaskCombatPed(handle, playerHandle);
                        break;
                }

                _registry.MarkTaskDispatched(handle, nowMs);
            }
        }

        private void MaintainBoloPatrolUnits(long nowMs, Vector3 playerPos, bool forceRelocate = false)
        {
            if (_patrolCarUnit != null && !IsPatrolCarUnitAlive(_patrolCarUnit))
            {
                ReleasePatrolCarUnit();
                _patrolUnitLostThisInvestigation = true;
            }

            for (int i = _spawnedPatrolCopHandles.Count - 1; i >= 0; i--)
            {
                int handle = _spawnedPatrolCopHandles[i];
                if (!IsPedHandleAlive(handle))
                {
                    RemoveCopBlip(handle);
                    _patrolUnitTrackers.Remove(handle);
                    EvoVNatives.SetPedAsNoLongerNeeded(handle);
                    _spawnedPatrolCopHandles.RemoveAt(i);
                }
            }

            for (int i = _recruitedAmbientCopHandles.Count - 1; i >= 0; i--)
            {
                int handle = _recruitedAmbientCopHandles[i];
                if (!IsPedHandleAlive(handle))
                {
                    RemoveCopBlip(handle);
                    _patrolUnitTrackers.Remove(handle);
                    _recruitedAmbientCopHandles.RemoveAt(i);
                }
            }

            bool lkpMoved = !_hasSyncedBoloLkp ||
                            Math.Abs(_syncedBoloLkpX - _crimeEngine.LkpX) > 1.0f ||
                            Math.Abs(_syncedBoloLkpY - _crimeEngine.LkpY) > 1.0f ||
                            Math.Abs(_syncedBoloLkpZ - _crimeEngine.LkpZ) > 1.0f;

            if (lkpMoved || forceRelocate)
            {
                foreach (PatrolUnitTracker tracker in _patrolUnitTrackers.Values)
                {
                    tracker.WaypointIndex = -1;
                    tracker.LastDispatchedMs = 0;
                }

                if (_patrolCarUnit != null)
                {
                    ReParkPatrolCarUnit(nowMs);
                }
            }

            if (_patrolCarUnit == null)
            {
                if (!_patrolUnitLostThisInvestigation)
                {
                    TryCreatePatrolCarUnit(playerPos);
                }

                return;
            }

            if (_patrolCarUnit.Phase == PatrolCarPhase.Approaching)
            {
                UpdatePatrolCarApproaching(nowMs);
            }
            else if (_patrolCarUnit.Phase == PatrolCarPhase.Exiting)
            {
                UpdatePatrolCarExiting(nowMs);
            }
            else if (_patrolCarUnit.Phase == PatrolCarPhase.SweepingOnFoot)
            {
                UpdatePatrolFootSweep(nowMs);
            }
        }

        private bool IsPatrolCarUnitAlive(PatrolCarUnit unit)
        {
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists() || car.IsDead)
            {
                return false;
            }

            return IsPedHandleAlive(unit.DriverHandle) && IsPedHandleAlive(unit.PassengerHandle);
        }

        private void TryCreatePatrolCarUnit(Vector3 playerPos)
        {
            if (_spawnedPatrolCopHandles.Count >= MaxSpawnedPatrolCops)
            {
                return;
            }

            int carModel = unchecked((int)_copCarModelHash);
            int copModel = unchecked((int)_copModelHash);
            if (!_pendingCopCarModel)
            {
                EvoVNatives.RequestModel(carModel);
                _pendingCopCarModel = true;
            }

            if (!_pendingCopSpawnModel)
            {
                EvoVNatives.RequestModel(copModel);
                _pendingCopSpawnModel = true;
            }

            if (!EvoVNatives.HasModelLoaded(carModel) || !EvoVNatives.HasModelLoaded(copModel))
            {
                return;
            }

            float parkX = _crimeEngine.LkpX;
            float parkY = _crimeEngine.LkpY;
            float parkZ = _crimeEngine.LkpZ;
            if (EvoVNatives.TryGetClosestVehicleNode(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ, out Vector3 parkPos))
            {
                parkX = parkPos.X;
                parkY = parkPos.Y;
                parkZ = parkPos.Z;
            }

            double spawnAngle = 0.5 + ((_patrolSpawnAngleIndex % 4) * (Math.PI * 0.5));
            _patrolSpawnAngleIndex = (_patrolSpawnAngleIndex + 1) % 4;
            float targetX = _crimeEngine.LkpX + (float)Math.Cos(spawnAngle) * CopSpawnDistanceMeters;
            float targetY = _crimeEngine.LkpY + (float)Math.Sin(spawnAngle) * CopSpawnDistanceMeters;
            float targetZ = _crimeEngine.LkpZ;

            if (!(EvoVNatives.TryGetClosestVehicleNode(targetX, targetY, targetZ, out Vector3 spawnPos) ||
                  EvoVNatives.TryGetSafeCoordForPed(targetX, targetY, targetZ, out spawnPos)) ||
                Vector3.Distance(spawnPos, playerPos) < 35f)
            {
                ReleasePendingPatrolModels();
                return;
            }

            float spawnHeading = (float)(Math.Atan2(-(parkX - spawnPos.X), parkY - spawnPos.Y) * (180.0 / Math.PI));
            int carHandle = EvoVNatives.CreateVehicle(_copCarModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, spawnHeading, true, true);
            if (carHandle == 0)
            {
                ReleasePendingPatrolModels();
                return;
            }

            int driverHandle = EvoVNatives.CreatePed(6, _copModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
            int passengerHandle = EvoVNatives.CreatePed(6, _copModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
            if (driverHandle == 0 || passengerHandle == 0)
            {
                EvoVNatives.SetVehicleAsNoLongerNeeded(carHandle);
                if (driverHandle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(driverHandle);
                }

                if (passengerHandle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(passengerHandle);
                }

                ReleasePendingPatrolModels();
                return;
            }

            uint copGroupHash = EvoVNatives.GetHashKey("COP");
            ConfigurePatrolCop(driverHandle, copGroupHash, isDriver: true);
            ConfigurePatrolCop(passengerHandle, copGroupHash, isDriver: false);

            EvoVNatives.SetPedIntoVehicle(driverHandle, carHandle, -1);
            EvoVNatives.SetPedIntoVehicle(passengerHandle, carHandle, 0);

            EvoVNatives.SetVehicleSirenOn(carHandle, true);
            EvoVNatives.SetEntityAsMissionEntity(carHandle, true, true);
            AttachPatrolCopBlip(driverHandle);
            AttachPatrolCopBlip(passengerHandle);

            var unit = new PatrolCarUnit
            {
                CarHandle = carHandle,
                DriverHandle = driverHandle,
                PassengerHandle = passengerHandle,
                Phase = PatrolCarPhase.Approaching,
                ParkX = parkX,
                ParkY = parkY,
                ParkZ = parkZ,
                LastTickMs = 0,
                StartedMs = 0,
                BestDistSq = -1f,
                LastProgressMs = 0,
                ExitStartedMs = 0,
                ApproachRetries = 0
            };
            _patrolCarUnit = unit;

            EvoVNatives.TaskVehicleDriveToCoordLongrange(
                driverHandle,
                carHandle,
                parkX,
                parkY,
                parkZ,
                PatrolCarApproachSpeed,
                PatrolCarDrivingStyle,
                PatrolCarParkRadius);

            _spawnedPatrolCopHandles.Add(driverHandle);
            _spawnedPatrolCopHandles.Add(passengerHandle);

            EvoVNatives.SetModelAsNoLongerNeeded(carModel);
            EvoVNatives.SetModelAsNoLongerNeeded(copModel);
            _pendingCopCarModel = false;
            _pendingCopSpawnModel = false;
        }

        private void ReleasePendingPatrolModels()
        {
            if (_pendingCopCarModel && _copCarModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copCarModelHash));
                _pendingCopCarModel = false;
            }

            if (_pendingCopSpawnModel && _copModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copModelHash));
                _pendingCopSpawnModel = false;
            }
        }

        private void ConfigurePatrolCop(int copHandle, uint copGroupHash, bool isDriver)
        {
            EvoVNatives.SetPedAsCop(copHandle, true);
            EvoVNatives.GiveWeaponToPed(copHandle, CopPistolWeaponHash, 60, isHidden: false, forceInHand: true);
            EvoVNatives.SetPedRelationshipGroupHash(copHandle, copGroupHash);
            EvoVNatives.SetEntityAsMissionEntity(copHandle, true, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrCanUseVehicles, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrCanDoDrivebys, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrAlwaysFight, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrDisableFleeFromCombat, true);
            EvoVNatives.SetPedCombatMovement(copHandle, CombatMovementAdvance);
            EvoVNatives.SetPedCombatRange(copHandle, CombatRangeMedium);
            EvoVNatives.SetPedAccuracy(copHandle, 50);
            EvoVNatives.SetPedFiringPattern(copHandle, FiringPatternBurstFire);
            EvoVNatives.SetPedSeeingRange(copHandle, CopSeeingRangeMeters);
            EvoVNatives.SetPedHearingRange(copHandle, CopHearingRangeMeters);
            EvoVNatives.SetPedVisualFieldAngles(copHandle, -CopVisualFieldHalfAngleDeg, CopVisualFieldHalfAngleDeg);

            if (isDriver)
            {
                EvoVNatives.SetDriverAggressiveness(copHandle, 1.0f);
                EvoVNatives.SetDriverAbility(copHandle, 1.0f);
            }
        }

        private void UpdatePatrolCarApproaching(long nowMs)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            Vector3 carPos = car.Position;
            if (unit.StartedMs <= 0)
            {
                unit.StartedMs = nowMs;
            }

            ApproachOutcome outcome = BoloPatrolPlanner.EvaluateApproach(
                carPos.X,
                carPos.Y,
                unit.ParkX,
                unit.ParkY,
                ref unit.BestDistSq,
                ref unit.LastProgressMs,
                unit.StartedMs,
                nowMs);

            if (outcome == ApproachOutcome.KeepDriving)
            {
                return;
            }

            if (outcome == ApproachOutcome.StalledFar)
            {
                if (unit.ApproachRetries < MaxApproachRetries &&
                    (nowMs - unit.StartedMs) < BoloPatrolPlanner.ApproachMaxDurationMs)
                {
                    unit.ApproachRetries++;
                    unit.LastProgressMs = nowMs;
                    unit.BestDistSq = -1f;
                    EvoVNatives.TaskVehicleDriveToCoordLongrange(
                        unit.DriverHandle,
                        unit.CarHandle,
                        unit.ParkX,
                        unit.ParkY,
                        unit.ParkZ,
                        PatrolCarApproachSpeed,
                        PatrolCarDrivingStyle,
                        PatrolCarParkRadius);
                }
                else
                {
                    // Never drop cops outside the investigation radius: release the stuck unit
                    // so a fresh unit spawns from a different approach road node.
                    ReleasePatrolCarUnit();
                }

                return;
            }

            EvoVNatives.TaskLeaveVehicle(unit.DriverHandle, unit.CarHandle, 0);
            EvoVNatives.TaskLeaveVehicle(unit.PassengerHandle, unit.CarHandle, 0);
            EvoVNatives.SetVehicleSirenOn(unit.CarHandle, false);

            unit.Phase = PatrolCarPhase.Exiting;
            unit.LastTickMs = 0;
            unit.ExitStartedMs = nowMs;
            _patrolUnitTrackers.Clear();
        }

        private void UpdatePatrolCarExiting(long nowMs)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            bool driverInCar = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, true);
            bool passengerInCar = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, true);

            bool timedOut = unit.ExitStartedMs > 0 &&
                            nowMs >= unit.ExitStartedMs &&
                            (nowMs - unit.ExitStartedMs) >= PatrolCarExitTimeoutMs;

            if ((driverInCar || passengerInCar) && !timedOut)
            {
                return;
            }

            unit.Phase = PatrolCarPhase.SweepingOnFoot;
            unit.LastTickMs = 0;

            _patrolUnitTrackers.Clear();
            _patrolUnitTrackers[unit.DriverHandle] = new PatrolUnitTracker { UnitIndex = 0 };
            _patrolUnitTrackers[unit.PassengerHandle] = new PatrolUnitTracker { UnitIndex = 1 };
        }

        private void ReParkPatrolCarUnit(long nowMs)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car != null && car.Exists())
            {
                float distToLkp = Vector3.Distance(
                    car.Position,
                    new Vector3(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ));
                if (distToLkp > MaxReParkDistanceMeters)
                {
                    ReleasePatrolCarUnit();
                    return;
                }
            }

            float parkX = _crimeEngine.LkpX;
            float parkY = _crimeEngine.LkpY;
            float parkZ = _crimeEngine.LkpZ;
            if (EvoVNatives.TryGetClosestVehicleNode(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ, out Vector3 parkPos))
            {
                parkX = parkPos.X;
                parkY = parkPos.Y;
                parkZ = parkPos.Z;
            }

            unit.ParkX = parkX;
            unit.ParkY = parkY;
            unit.ParkZ = parkZ;

            bool driverInCar = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, true);
            bool passengerInCar = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, true);
            PatrolCarPhase resolvedPhase = BoloPatrolPlanner.ResolveRelocatePhase(unit.Phase, driverInCar, passengerInCar);
            unit.Phase = resolvedPhase;

            if (resolvedPhase == PatrolCarPhase.Approaching)
            {
                if (!passengerInCar)
                {
                    EvoVNatives.TaskEnterVehicle(unit.PassengerHandle, unit.CarHandle, 8000, 0, 2.0f, 1);
                }

                EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);
                _patrolUnitTrackers.Clear();
                unit.LastTickMs = 0;
                unit.StartedMs = 0;
                unit.BestDistSq = -1f;
                unit.LastProgressMs = 0;
                unit.ApproachRetries = 0;
                EvoVNatives.TaskVehicleDriveToCoordLongrange(
                    unit.DriverHandle,
                    unit.CarHandle,
                    parkX,
                    parkY,
                    parkZ,
                    PatrolCarApproachSpeed,
                    PatrolCarDrivingStyle,
                    PatrolCarParkRadius);
            }
            else if (resolvedPhase == PatrolCarPhase.Exiting && passengerInCar)
            {
                EvoVNatives.TaskLeaveVehicle(unit.PassengerHandle, unit.CarHandle, 0);
                unit.ExitStartedMs = nowMs;
                _patrolUnitTrackers.Clear();
            }
        }

        private void UpdatePatrolFootSweep(long nowMs)
        {
            foreach (KeyValuePair<int, PatrolUnitTracker> pair in _patrolUnitTrackers)
            {
                int handle = pair.Key;
                PatrolUnitTracker tracker = pair.Value;
                var copPed = Entity.FromHandle(handle) as Ped;
                if (copPed == null || !copPed.Exists() || copPed.IsDead)
                {
                    continue;
                }

                if (_patrolCarUnit != null && EvoVNatives.IsPedInVehicle(handle, _patrolCarUnit.CarHandle, false))
                {
                    continue;
                }

                AdvanceAndDispatchFootWaypoint(
                    nowMs,
                    handle,
                    copPed,
                    tracker,
                    _crimeEngine.LkpX,
                    _crimeEngine.LkpY,
                    _crimeEngine.LkpZ,
                    1.65f);
            }
        }

        private static void AdvanceAndDispatchFootWaypoint(
            long nowMs,
            int handle,
            Ped copPed,
            PatrolUnitTracker tracker,
            float centerX,
            float centerY,
            float centerZ,
            float moveSpeed)
        {
            Vector3 copPos = copPed.Position;
            if (!BoloPatrolPlanner.ShouldAdvanceWaypoint(
                    copPos.X,
                    copPos.Y,
                    tracker.TargetX,
                    tracker.TargetY,
                    tracker.LastDispatchedMs,
                    nowMs))
            {
                return;
            }

            tracker.WaypointIndex++;
            PatrolWaypoint nextWp = BoloPatrolPlanner.ComputePatrolWaypoint(
                centerX,
                centerY,
                centerZ,
                tracker.UnitIndex,
                tracker.WaypointIndex);

            float destX = nextWp.X;
            float destY = nextWp.Y;
            float destZ = nextWp.Z;
            if (EvoVNatives.TryGetSafeCoordForPed(nextWp.X, nextWp.Y, nextWp.Z, out Vector3 safePos) ||
                EvoVNatives.TryGetClosestVehicleNode(nextWp.X, nextWp.Y, nextWp.Z, out safePos))
            {
                destX = safePos.X;
                destY = safePos.Y;
                destZ = safePos.Z;
            }

            tracker.TargetX = destX;
            tracker.TargetY = destY;
            tracker.TargetZ = destZ;
            tracker.LastDispatchedMs = nowMs;
            EvoVNatives.TaskFollowNavMeshToCoord(handle, destX, destY, destZ, moveSpeed);
        }

        private void SyncWitnessAndBoloBlips()
        {
            int targetWitness = _crimeEngine.ActiveWitnessPedHandle;
            if (targetWitness != _activeWitnessPedBlipTarget)
            {
                if (_activeWitnessBlipHandle != 0)
                {
                    EvoVNatives.RemoveBlip(_activeWitnessBlipHandle);
                    _protectedBlipHandles.Remove(_activeWitnessBlipHandle);
                    _activeWitnessBlipHandle = 0;
                }

                _activeWitnessPedBlipTarget = targetWitness;
                if (targetWitness != 0)
                {
                    int blip = EvoVNatives.AddBlipForEntity(targetWitness);
                    if (blip != 0)
                    {
                        EvoVNatives.SetBlipSprite(blip, 280);
                        EvoVNatives.SetBlipColour(blip, 5);
                        _activeWitnessBlipHandle = blip;
                        _protectedBlipHandles.Add(blip);
                    }
                }
            }

            bool wantSearchBlip = _crimeEngine.CurrentBoloPhase == BoloPhase.Investigating ||
                                  _crimeEngine.CurrentBoloPhase == BoloPhase.Searching;
            DpoBulletin activeDpo = _crimeEngine.ActiveDpo;
            bool wantDpoBlip = activeDpo != null && activeDpo.IsActive;
            bool wantRadiusBlip = wantSearchBlip || wantDpoBlip;

            // Prefer the live search position; only fall back to the persisted DPO
            // last-seen when there is no active search (Idle tail).
            bool useDpoPos = wantDpoBlip && !wantSearchBlip;
            float blipX = useDpoPos ? activeDpo.LastSeenX : _crimeEngine.LkpX;
            float blipY = useDpoPos ? activeDpo.LastSeenY : _crimeEngine.LkpY;
            float blipZ = useDpoPos ? activeDpo.LastSeenZ : _crimeEngine.LkpZ;

            bool lkpMoved = _hasSyncedBoloLkp &&
                            (Math.Abs(_syncedBoloLkpX - blipX) > 1.0f ||
                             Math.Abs(_syncedBoloLkpY - blipY) > 1.0f ||
                             Math.Abs(_syncedBoloLkpZ - blipZ) > 1.0f);
            int desiredBlipColour = wantDpoBlip ? 1 : 3;
            float desiredBlipRadius = useDpoPos ? DpoPatrolRadiusMeters : InvestigationRadiusMeters;
            bool colourChanged = _hasSyncedBoloLkp && _syncedBoloBlipColour != desiredBlipColour;
            bool radiusChanged = _hasSyncedBoloLkp && Math.Abs(_syncedBoloBlipRadius - desiredBlipRadius) > 0.5f;

            if (wantRadiusBlip && (_boloRadiusBlipHandle == 0 || lkpMoved || colourChanged || radiusChanged))
            {
                if (_boloRadiusBlipHandle != 0)
                {
                    EvoVNatives.RemoveBlip(_boloRadiusBlipHandle);
                    _protectedBlipHandles.Remove(_boloRadiusBlipHandle);
                    _boloRadiusBlipHandle = 0;
                }

                int searchBlip = EvoVNatives.AddBlipForRadius(blipX, blipY, blipZ, desiredBlipRadius);
                if (searchBlip != 0)
                {
                    EvoVNatives.SetBlipColour(searchBlip, desiredBlipColour);
                    EvoVNatives.SetBlipAlpha(searchBlip, 95);
                    _boloRadiusBlipHandle = searchBlip;
                    _protectedBlipHandles.Add(searchBlip);
                    _syncedBoloLkpX = blipX;
                    _syncedBoloLkpY = blipY;
                    _syncedBoloLkpZ = blipZ;
                    _syncedBoloBlipColour = desiredBlipColour;
                    _syncedBoloBlipRadius = desiredBlipRadius;
                    _hasSyncedBoloLkp = true;
                }
            }
            else if (!wantRadiusBlip && _boloRadiusBlipHandle != 0)
            {
                EvoVNatives.RemoveBlip(_boloRadiusBlipHandle);
                _protectedBlipHandles.Remove(_boloRadiusBlipHandle);
                _boloRadiusBlipHandle = 0;
                _hasSyncedBoloLkp = false;
                _syncedBoloBlipColour = 0;
                _syncedBoloBlipRadius = 0f;
            }
        }

        private void ReleasePatrolCarUnit()
        {
            if (_patrolCarUnit == null)
            {
                return;
            }

            RemoveCopBlip(_patrolCarUnit.DriverHandle);
            RemoveCopBlip(_patrolCarUnit.PassengerHandle);
            EvoVNatives.SetVehicleAsNoLongerNeeded(_patrolCarUnit.CarHandle);
            EvoVNatives.SetPedAsNoLongerNeeded(_patrolCarUnit.DriverHandle);
            EvoVNatives.SetPedAsNoLongerNeeded(_patrolCarUnit.PassengerHandle);
            _spawnedPatrolCopHandles.Remove(_patrolCarUnit.DriverHandle);
            _spawnedPatrolCopHandles.Remove(_patrolCarUnit.PassengerHandle);
            _patrolUnitTrackers.Remove(_patrolCarUnit.DriverHandle);
            _patrolUnitTrackers.Remove(_patrolCarUnit.PassengerHandle);
            _patrolCarUnit = null;
            _pursuitBoardedMs = 0;
            _pursuitFallbackActive = false;
            _pursuitEnterDispatchedMs = 0;
            _pursuitBoardingStartMs = 0;
            _pursuitSampleMs = 0;
            _pursuitSampleDistSq = -1f;
            _pursuitEvasionSearchActive = false;
            _evasionCarWaypointIndex = 0;
            _evasionCarLastDispatchedMs = 0;
            _evasionCarTargetX = 0f;
            _evasionCarTargetY = 0f;
        }

        private void ReleaseSpawnedPatrolUnits()
        {
            ReleasePatrolCarUnit();
            _patrolUnitLostThisInvestigation = false;

            for (int i = 0; i < _spawnedPatrolCopHandles.Count; i++)
            {
                int handle = _spawnedPatrolCopHandles[i];
                RemoveCopBlip(handle);
                EvoVNatives.SetPedAsNoLongerNeeded(handle);
            }

            for (int i = 0; i < _recruitedAmbientCopHandles.Count; i++)
            {
                int handle = _recruitedAmbientCopHandles[i];
                RemoveCopBlip(handle);
                _registry.ClearStateToIdle(handle);
            }

            _spawnedPatrolCopHandles.Clear();
            _recruitedAmbientCopHandles.Clear();
            _patrolUnitTrackers.Clear();
            if (_pendingCopSpawnModel && _copModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copModelHash));
                _pendingCopSpawnModel = false;
            }

            if (_pendingCopCarModel && _copCarModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copCarModelHash));
                _pendingCopCarModel = false;
            }
        }

        private void AttachPatrolCopBlip(int copHandle)
        {
            if (copHandle == 0 || _spawnedCopBlips.ContainsKey(copHandle))
            {
                return;
            }

            int copBlip = EvoVNatives.AddBlipForEntity(copHandle);
            if (copBlip != 0)
            {
                EvoVNatives.SetBlipSprite(copBlip, 60);
                EvoVNatives.SetBlipColour(copBlip, 3);
                _spawnedCopBlips[copHandle] = copBlip;
                _protectedBlipHandles.Add(copBlip);
            }
        }

        private void RemoveCopBlip(int copHandle)
        {
            if (_spawnedCopBlips.TryGetValue(copHandle, out int blip))
            {
                EvoVNatives.RemoveBlip(blip);
                _protectedBlipHandles.Remove(blip);
                _spawnedCopBlips.Remove(copHandle);
            }
        }

        private void ResetRuntimeState()
        {
            if (_activeWitnessBlipHandle != 0)
            {
                EvoVNatives.RemoveBlip(_activeWitnessBlipHandle);
                _protectedBlipHandles.Remove(_activeWitnessBlipHandle);
                _activeWitnessBlipHandle = 0;
            }

            _activeWitnessPedBlipTarget = 0;

            if (_boloRadiusBlipHandle != 0)
            {
                EvoVNatives.RemoveBlip(_boloRadiusBlipHandle);
                _protectedBlipHandles.Remove(_boloRadiusBlipHandle);
                _boloRadiusBlipHandle = 0;
            }

            ReleaseSpawnedPatrolUnits();
            _protectedBlipHandles.Clear();
            _extortionCooldowns.Clear();
            _copSightingStartedMs.Clear();
            _seenCopHandlesBuffer.Clear();
            _staleCopSightingBuffer.Clear();
            _registry.Reset();
            _crimeEngine.Reset();
            CurrentStatusSnapshot = WitnessStatusSnapshot.Empty;
            CurrentContextPrompt = string.Empty;
            _contextIntimidateQueued = false;
            _gunfireCrimeQueued = false;
            _jackCrimeQueued = false;
            _assaultCrimeQueued = false;
            _hasSyncedBoloLkp = false;
            _syncedBoloBlipColour = 0;
            _syncedBoloBlipRadius = 0f;
            _dpoPatrolWaypointIndex = 0;
            _dpoPatrolLastDispatchedMs = 0;
            _dpoPatrolTargetX = 0f;
            _dpoPatrolTargetY = 0f;
            _lastScanMs = 0;
        }

        private SuspectAppearanceSnapshot CapturePlayerSnapshot(Ped playerPed, bool preferTryingVehicle = false)
        {
            int handle = playerPed.Handle;
            uint modelHash = unchecked((uint)playerPed.Model.Hash);
            int maskDrawable = EvoVNatives.GetPedDrawableVariation(handle, 1);
            int topDrawable = EvoVNatives.GetPedDrawableVariation(handle, 11);
            int topTexture = EvoVNatives.GetPedTextureVariation(handle, 11);
            int pantsDrawable = EvoVNatives.GetPedDrawableVariation(handle, 4);
            int pantsTexture = EvoVNatives.GetPedTextureVariation(handle, 4);
            int hatProp = EvoVNatives.GetPedPropIndex(handle, 0);
            int glassesProp = EvoVNatives.GetPedPropIndex(handle, 1);

            Vehicle veh = playerPed.IsInVehicle() ? playerPed.CurrentVehicle : null;
            if (veh == null && preferTryingVehicle)
            {
                veh = playerPed.VehicleTryingToEnter;
            }

            bool inVeh = veh != null && veh.Exists();
            int vehHandle = 0;
            uint vehModel = 0;
            int vehColor = 0;
            string vehPlate = string.Empty;
            if (inVeh)
            {
                vehHandle = veh.Handle;
                vehModel = unchecked((uint)veh.Model.Hash);
                EvoVNatives.GetVehicleColours(vehHandle, out vehColor, out _);
                vehPlate = EvoVNatives.GetVehicleNumberPlateText(vehHandle);
            }

            return new SuspectAppearanceSnapshot(
                modelHash,
                maskDrawable,
                topDrawable,
                topTexture,
                pantsDrawable,
                pantsTexture,
                hatProp,
                glassesProp,
                inVeh,
                vehHandle,
                vehModel,
                vehColor,
                vehPlate);
        }

        private WitnessCandidate BuildActiveWitnessObservation(Vector3 playerPos)
        {
            int wHandle = _crimeEngine.ActiveWitnessPedHandle;
            if (wHandle == 0)
            {
                return default;
            }

            if (_pedByHandleBuffer.TryGetValue(wHandle, out Ped wPed) && wPed.Exists())
            {
                Vector3 pos = wPed.Position;
                bool broken = wPed.IsDead || wPed.IsInjured;
                if (_registry.TryGetState(wHandle, out NpcTrackedState st))
                {
                    broken |= st.CurrentState == NpcBehaviorState.Surrendered || st.HasBeenExtorted;
                }

                return new WitnessCandidate(
                    wHandle,
                    pos.X,
                    pos.Y,
                    pos.Z,
                    !wPed.IsDead,
                    false,
                    true,
                    Vector3.Distance(playerPos, pos),
                    broken);
            }

            if (_registry.TryGetState(wHandle, out NpcTrackedState cached))
            {
                return new WitnessCandidate(
                    wHandle,
                    cached.X,
                    cached.Y,
                    cached.Z,
                    !cached.IsDeadOrInjured,
                    cached.IsCop,
                    false,
                    Vector3.Distance(playerPos, new Vector3(cached.X, cached.Y, cached.Z)),
                    cached.HasBeenExtorted || cached.CurrentState == NpcBehaviorState.Surrendered);
            }

            return new WitnessCandidate(wHandle, 0f, 0f, 0f, isAlive: false, false, false, 999f, isIntimidatedOrBroken: true);
        }

        private int FindWitnessForIntimidation(Ped playerPed, Vector3 playerPos)
        {
            int wHandle = _crimeEngine.ActiveWitnessPedHandle;
            if (wHandle == 0 || !_pedByHandleBuffer.TryGetValue(wHandle, out Ped wPed) || !wPed.Exists() || wPed.IsDead)
            {
                return 0;
            }

            float dist = Vector3.Distance(playerPos, wPed.Position);
            if (dist <= WitnessIntimidateRangeMeters &&
                EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, wHandle))
            {
                return wHandle;
            }

            return 0;
        }

        private int FindClosestEligibleExtortionTarget(Ped playerPed, Vector3 playerPos)
        {
            int bestHandle = 0;
            float bestDist = UnarmedExtortionRangeMeters;

            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.IsDeadOrInjured || obs.IsCop)
                {
                    continue;
                }

                if (!_registry.TryGetState(obs.PedHandle, out NpcTrackedState st) ||
                    st.HasBeenExtorted ||
                    st.CurrentState != NpcBehaviorState.Idle)
                {
                    continue;
                }

                float dist = Vector3.Distance(playerPos, new Vector3(obs.X, obs.Y, obs.Z));
                if (dist <= bestDist && EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, obs.PedHandle))
                {
                    bestDist = dist;
                    bestHandle = obs.PedHandle;
                }
            }

            return bestHandle;
        }

        private bool HasNearbyAlliesOrCops(NpcTrackedState target, float distLimit)
        {
            float limitSq = distLimit * distLimit;
            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.PedHandle == target.PedHandle || obs.IsDeadOrInjured)
                {
                    continue;
                }

                if (!obs.IsCop && !(target.IsGangOrSecurity && obs.IsGangOrSecurity))
                {
                    continue;
                }

                float dx = obs.X - target.X;
                float dy = obs.Y - target.Y;
                float dz = obs.Z - target.Z;
                if ((dx * dx + dy * dy + dz * dz) <= limitSq)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsHoldingFirearm(Ped ped)
        {
            Weapon current = ped.Weapons?.Current;
            if (current == null || current.Hash == WeaponHash.Unarmed)
            {
                return false;
            }

            WeaponGroup group = current.Group;
            return group != WeaponGroup.Unarmed &&
                   group != WeaponGroup.Melee &&
                   group != WeaponGroup.Thrown;
        }

        private static bool IsPedHandleAlive(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return false;
            }

            var ped = Entity.FromHandle(pedHandle) as Ped;
            return ped != null && ped.Exists() && !ped.IsDead;
        }

        private void EnsureHashesInitialized()
        {
            if (_hasInitializedHashes)
            {
                return;
            }

            _hasInitializedHashes = true;
            _copModelHash = EvoVNatives.GetHashKey("s_m_y_cop_01");
            _copCarModelHash = EvoVNatives.GetHashKey("police");

            _copRelHashes = new HashSet<uint>();
            for (int i = 0; i < CopGroupNames.Length; i++)
            {
                _copRelHashes.Add(EvoVNatives.GetHashKey(CopGroupNames[i]));
            }

            _gangRelHashes = new HashSet<uint>();
            for (int i = 0; i < GangOrSecurityGroupNames.Length; i++)
            {
                _gangRelHashes.Add(EvoVNatives.GetHashKey(GangOrSecurityGroupNames[i]));
            }
        }
    }
}
