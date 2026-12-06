# Police Investigation & Patrol Fixes Design

**Date:** 2026-12-07
**Status:** Draft — awaiting approval
**Scope:** Small change (bug fixes + radius tuning on Stage 1 & Stage 2)
**Touches:** `src/EvoV/AI/NpcBrainModule.cs`, `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`, `src/EvoV/AI/WitnessAndBoloModels.cs`, `src/EvoV/GameBridge/EvoVNatives.cs`, `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

## Intent & Why

Playtesting Stage 1 & Stage 2 surfaced five concrete issues in how BOLO investigating cops and DPO patrols behave:
1. Investigating cops hijack civilian cars ("like thugs") during foot sweep.
2. Cops fail to walk to the crime/LKP location after exiting the patrol car.
3. Investigation search radius needs to be **60 m**, while the patrol car drops cops off within **5 m** of the incident/center parking point.
4. DPO patrol area radius needs to be **5× larger** (**45 m → 225 m**).
5. `Searching` and `ActiveDpo` lock onto the **escape position** (where stars cleared) instead of the **last-seen position** (where police last had sight of the player).

## Goals & Non-Goals

- **Goals:**
  - Keep foot-sweeping cops strictly on foot using navmesh movement (never hijacking civilian vehicles).
  - Ensure the patrol car actually reaches within **5 m** of the parking target (ignoring red lights with siren on, no blind 10 s premature bail-out) and finishes disembarking before foot-sweep tasks are issued.
  - Set investigation radius blip to **60 m** (with proportional perimeter sweep inside 60 m, and first foot step heading to the LKP itself) and DPO patrol/blip radius to **225 m** (with car waypoint tolerances sized for 225 m).
  - Track `HotPursuit` last-seen coordinates from GTA V's police-spotted state so `Searching` and `DpoBulletin` center on where cops last saw the player, not where stars decayed to 0.
- **Non-Goals:**
  - No changes to witness timer (7 s), investigation duration (45 s), search duration (25 s), DPO active window (5 min), appearance matching thresholds, or Stage 1 pursuit fallback.

## Constraints

- Pure-C# logic in `CrimeWitnessAndBoloEngine` and `BoloPatrolPlanner` must remain unit-testable without GTA runtime natives.
- `NpcBrainModule` interacts with GTA V via `EvoVNatives` raw-hash P/Invoke calls (no unverified hashes).

## Approaches (Last-Seen LKP Tracking — Point 5)

- **Option A — Native GTA V `GET_PLAYER_WANTED_CENTRE_POSITION` + `ARE_PLAYER_STARS_GREYED_OUT` (CHOSEN).**
  While `vanillaWantedLevel > 0`, `NpcBrainModule` reads GTA V's police last-spotted centre (`GET_PLAYER_WANTED_CENTRE_POSITION`) and whether stars are greyed/flashing (`ARE_PLAYER_STARS_GREYED_OUT`), passing them into `CrimeWitnessAndBoloEngine.Update`. `_lastSeenX/Y/Z` only updates while stars are solid (or a valid police-spotted position is active) and freezes as soon as evasion/flashing begins.
  - *Why chosen:* Reflects **all** law enforcement units in the world (including helicopters or pursuit cars beyond our 45 m ped-scan radius) and keeps engine logic pure-C# and testable via parameters.
- **Option B — Local 45 m `ScanNearbyPeds` cop LOS only (REJECTED).**
  Only update `_lastSeen` when a cop inside `_copLosBuffer` has LOS. Fails during fast vehicle chases when cops/helicopters are >45 m away, causing `_lastSeen` to freeze prematurely.

## Design Decisions

1. **No civilian car hijacking (`EvoVNatives` + `NpcBrainModule`):**
   Replace `TaskGoToCoordAnyMeans` in `UpdatePatrolFootSweep` with `TASK_FOLLOW_NAV_MESH_TO_COORD` so foot patrol cops strictly walk on navmesh and never enter or steal civilian vehicles.
2. **Reliable 5 m arrival & clean vehicle exit (`BoloPatrolPlanner` + `NpcBrainModule`):**
   - Set `SceneArrivalRadiusMeters = 5.0f` and `PatrolCarParkRadius = 3.5f`.
   - Use `DrivingModeStopForVehiclesIgnoreLights` (`786475`) while siren-on approaching/pursuing/patrolling so the squad car does not stall at red lights.
   - Replace the blind 10 s spawn-to-arrival timer in `ShouldArriveAtScene` with **real movement/stall progress detection** (e.g., reset stall clock whenever the car makes meaningful progress toward `Park`, only bailing out if genuinely stuck for ~10 s or hitting a generous max cap like 30 s).
   - Add `PatrolCarPhase.Exiting` (or hold `SweepingOnFoot` until `!IsPedInVehicle` for both driver and passenger, with a short exit safety timeout) so `UpdatePatrolFootSweep` never overwrites `TaskLeaveVehicle` mid-exit.
   - In `ComputePatrolWaypoint`, make `safeStep == 0` direct cops to the LKP center (within `0–3 m`) first before walking the outer perimeter rings.
3. **60 m investigation area (`NpcBrainModule` + `BoloPatrolPlanner`):**
   - Set `InvestigationRadiusMeters = 60f` for the blue search blip (`Investigating` and `Searching`). Keep `CopSpawnDistanceMeters = 78f` (outside 60 m).
   - Scale foot sweep perimeter rings in `ComputePatrolWaypoint` to stay well inside 60 m (`30 m` for unit 0, `45 m` for unit 1).
4. **225 m DPO patrol area (`NpcBrainModule` + `BoloPatrolPlanner`):**
   - Set `DpoPatrolRadiusMeters = 225f` (`45f * 5`) for both `MaintainDpoPatrol` waypoints and the red DPO radius blip.
   - Add car-patrol-sized tolerances for `MaintainDpoPatrol` (e.g. `DpoCarArrivalRadiusMeters = 18.0f`, `DpoCarStallAdvanceMs = 25000`) in `BoloPatrolPlanner` so the car can actually drive ~172 m legs around the 225 m circle without prematurely skipping waypoints every 8 s.
5. **Last-seen LKP freeze on evasion (`CrimeWitnessAndBoloEngine` + `NpcBrainModule` + `EvoVNatives`):**
   - Add `GetPlayerWantedCentrePosition(int playerId)` and `ArePlayerStarsGreyedOut(int playerId)` in `EvoVNatives`.
   - Extend `CrimeWitnessAndBoloEngine.Update` (with backwards-compatible default/overload if helpful for existing tests) to accept `bool policeCurrentlySeePlayer` and optional `float? policeSpottedX/Y/Z`. During `HotPursuit`, `_lastSeenX/Y/Z` updates only when `policeCurrentlySeePlayer` is true (preferring the valid police-spotted coordinates when non-zero), preserving the last-seen coordinate when stars grey out until escape (`Searching`) and `DpoBulletin` activation.

## What's Left to the Builder

- Verify exact native hashes for `TASK_FOLLOW_NAV_MESH_TO_COORD`, `GET_PLAYER_WANTED_CENTRE_POSITION`, and `ARE_PLAYER_STARS_GREYED_OUT` from the repo's SHVDN reference headers/source before adding to `EvoVNatives.cs`.
- Update existing `WitnessAndBoloTests` expectations if any assert old constants (`8.0f` arrival, `22/32 m` waypoints) and add unit tests covering:
  - `HotPursuit` evasion (stars greyed out -> player moves far away -> stars clear -> `Lkp` and `ActiveDpo.LastSeen` stay at last-seen coordinate, not escape coordinate).
  - Real-progress stall detection vs smooth driving in `ShouldArriveAtScene`.
  - 5 m arrival radius, 60 m foot sweep rings, and 225 m DPO car patrol waypoint advance tolerances.
- Build and run the full test suite (`dotnet test`).
