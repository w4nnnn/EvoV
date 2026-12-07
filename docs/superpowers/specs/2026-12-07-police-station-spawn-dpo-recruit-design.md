# Police Station Dispatch & DPO Patrol Recruitment

**Date:** 2026-12-07
**Status:** Draft — awaiting approval
**Touches:** `src/EvoV/AI/NpcBrainModule.cs`, `src/EvoV/AI/NpcBrainModule.PatrolCar.cs`, `src/EvoV/AI/NpcBrainModule.Evasion.cs`, `src/EvoV/AI/NpcBrainModule.Blips.cs`, new `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs`, new `src/EvoV/AI/PoliceStations.cs`, `tests/EvoV.Tests/EvoV.Tests.csproj`, `tests/EvoV.Tests/AI/`

## Intent & Why

Two grounding changes requested by the user:

1. **Investigation cops should come from the nearest police station.** Today `TryCreatePatrolCarUnit` spawns the squad car on a 78 m ring around the crime LKP, so police appear out of thin air next to the scene. They should instead start at the nearest police station and drive to the scene.
2. **The DPO patrol (last-seen zone) should use the police already in the area, not fresh spawns.** Today `MaintainDpoPatrol` reuses the investigation car unit and spawns it if missing. It should instead **recruit existing nearby police cars** and patrol with **2 cars** over a **larger area**, falling back to a station spawn only when no police are nearby.

The user explicitly chose the **"hampir seperti sekarang"** shape: the car still drives to the scene and the foot sweep is unchanged; only the origin of the spawn changes.

## Goals

- Investigation dispatch: car + 2 cops spawn at the **nearest police station**, then drive to the LKP park point exactly as today (same arrival/stall logic).
- DPO patrol: **recruit up to 3 existing police cars** within a recruitment radius of the DPO last-seen point; the 3 cars **split the 500 m search area into 3 sectors** and each patrols its own arc with siren.
- DPO search area: **500 m radius** for both the map blip and the driving patrol.
- Fallback: if no police car can be recruited, spawn from the **nearest police station** so the patrol never silently disappears.
- Keep `CrimeWitnessAndBoloEngine` and `BoloPatrolPlanner` pure C# and untouched by game calls.
- No behavior change to witness reporting, appearance matching, HotPursuit hand-off, or the on-foot sweep.

## Non-Goals / Anti-Goals

- No multi-unit refactor of the investigation/pursuit path. `_patrolCarUnit` stays a single unit for Investigating / Searching / HotPursuit (Approach A).
- No custom driving AI beyond the existing `TaskVehicleDriveToCoordLongrange` loop.
- No change to investigation radius (60 m) or DPO active window (5 min).
- No recruiting of police who are the player's vehicle occupants, dead, or already assigned to another DPO unit.
- Recruited (ambient) cars are **not** despawned or marked no-longer-needed on release; they are handed back to the world.

## Decisions

- **D1 — New static catalog `PoliceStations` (mirrors `HospitalLocations`).** `PoliceStation` record (`Id`, `Name`, `X`, `Y`, `Z`, `Heading`) + `All` / `Default` / `FindNearest(x, y, z)`. Pure C#, unit-tested. Lives in `src/EvoV/AI/PoliceStations.cs`, namespace `EvoV.AI`. Initial catalog (coordinates to be verified in-game by the builder): Mission Row, Vespucci, La Mesa, Vinewood, Paleto Bay Sheriff, Sandy Shores Sheriff.
- **D2 — Station spawn point resolution.** New helper `ResolveStationSpawnPos(station, out spawnPos, out heading)` inside the module: `TryGetClosestVehicleNode` near the station coordinates, falling back to `TryGetSafeCoordForPed`, falling back to the raw station coordinates. Heading points from spawn toward the LKP. Placed in the new `NpcBrainModule.DpoPatrol.cs` partial so `NpcBrainModule.PatrolCar.cs` (currently 513 lines) does not grow past the 520-line budget.
- **D3 — Investigation spawn origin.** In `TryCreatePatrolCarUnit`, replace the 78 m ring computation with: `station = PoliceStations.FindNearest(Lkp)` → `ResolveStationSpawnPos` → spawn car/cops there → `TaskVehicleDriveToCoordLongrange` to the existing park point. If station resolution fails, fall back to the current ring logic (keeps `CopSpawnDistanceMeters`/`_patrolSpawnAngleIndex` in use as a safety net). The existing `Vector3.Distance(spawnPos, playerPos) < 35f` guard stays.
- **D4 — DPO patrol gets its own unit list (Approach A).** New `List<DpoPatrolUnit> _dpoPatrolUnits` (capacity `MaxDpoPatrolUnits = 3`) managed entirely in `NpcBrainModule.DpoPatrol.cs`. `DpoPatrolUnit` holds `CarHandle`, `DriverHandle`, `PassengerHandle`, `IsRecruited`, `SectorIndex`, `Phase { Patrolling, Departing }`, `WaypointIndex`, `TargetX/Y`, `LastDispatchedMs`, `DespawnX/Y/Z`, `LastTickMs`. `_patrolCarUnit` is untouched by DPO logic.
- **D5 — Recruitment.** On each DPO maintenance tick (throttled to ~2 s), if `_dpoPatrolUnits.Count < MaxDpoPatrolUnits`, scan `World.GetNearbyVehicles(new Vector3(dpo.LastSeenX, dpo.LastSeenY, dpo.LastSeenZ), DpoRecruitRadiusMeters = 500f)`, keep vehicles whose driver is a live cop (`pedType == 6 || pedType == 27 || _copRelHashes.Contains(relHash)`), not the player's vehicle, not already recruited. Take the nearest candidates up to the free slots; assign each new unit the next free `SectorIndex` (0, 1, 2).
- **D6 — Fallback spawn.** If a recruitment pass finds nothing **and** the list is empty, spawn units from the nearest police station (same `ResolveStationSpawnPos`), marked `IsRecruited = false`, until 3 units exist. If only one or two ambient cars were recruited, the remaining slots are filled by station spawns so the 3-car target is met.
- **D7 — Sector-split patrol motion.** The 3 cars **divide the 500 m circle into 3 sectors of 120° each**, and each car patrols only its own arc. New pure-C# planner:
  `BoloPatrolPlanner.ComputeSectorPatrolWaypoint(float centerX, float centerY, float centerZ, float radius, int sectorIndex, int sectorCount, int waypointIndex, int waypointsPerSector)` with
  `angle = (sectorIndex + waypointIndex / (float)waypointsPerSector) * (2π / sectorCount)`.
  Defaults: `sectorCount = 3`, `waypointsPerSector = 4` (so 12 waypoints around the ring, 30° apart; each car advances through 4 waypoints spanning its 120° sector, then wraps to its sector start). Each unit advances with `ShouldAdvanceDpoCarWaypoint`. Siren on while patrolling.
- **D8 — Radius = 500 m for both blip and driving ring.** `DpoPatrolRadiusMeters = 500f` (driving ring) and `DpoBlipRadiusMeters = 500f` (map blip). The 3-sector split keeps cars on their own arc instead of all circling the full ring, so the large radius does not stack travel time. `DpoCarArrivalRadiusMeters`/`DpoCarStallAdvanceMs` stay as-is (18 m / 25 s).
- **D9 — Release semantics.** When the DPO record clears or expires: recruited units get `ClearPedTasks(driver)` + blip removal and are handed back to the world (no `SetVehicleAsNoLongerNeeded`); spawned units drive to a despawn point (`BeginDpoDeparture`, reusing `BoloPatrolPlanner.ShouldDespawnAfterDepart`) then are released like the investigation unit.
- **D10 — DPO teardown when the record disappears.** `MaintainDpoPatrol` is only called while `ActiveDpo != null`. Add a guard at the top of the police section in `RunNpcTick`: if `ActiveDpo == null && _dpoPatrolUnits.Count > 0`, begin DPO departure/release. Also `ReleaseSpawnedPatrolUnits`/`ResetRuntimeState` must clear `_dpoPatrolUnits` (recruited units handed back, spawned units released).
- **D11 — Blips for DPO cars.** Reuse `AttachPatrolCopBlip`/`RemoveCopBlip` for both occupants of each DPO unit so the 3 cars are visible on the map; remove them on release.

## Files

- **New** `src/EvoV/AI/PoliceStations.cs` — catalog + `FindNearest`.
- **New** `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs` — `DpoPatrolUnit`, `DpoPatrolPhase`, `MaintainDpoPatrol`, `TryRecruitDpoUnits`, `TrySpawnDpoUnitFromStation`, `BeginDpoDeparture`, `UpdateDpoDeparting`, `ReleaseDpoPatrolUnits`, `IsCopPed`, `ResolveStationSpawnPos`.
- **Modify** `src/EvoV/AI/NpcBrainModule.PatrolCar.cs` — `TryCreatePatrolCarUnit` uses the station spawn with ring fallback.
- **Modify** `src/EvoV/AI/NpcBrainModule.Evasion.cs` — remove the old `MaintainDpoPatrol` (moved).
- **Modify** `src/EvoV/AI/NpcBrainModule.cs` — constants (`DpoPatrolRadiusMeters = 500f`, `DpoBlipRadiusMeters = 500f`, `MaxDpoPatrolUnits = 3`, `DpoRecruitRadiusMeters`, `DpoRecruitScanIntervalMs`), field `_dpoPatrolUnits`, `_dpoRecruitLastScanMs`, DPO teardown guard in `RunNpcTick`, cleanup in `ResetRuntimeState`.
- **Modify** `src/EvoV/AI/BoloPatrolPlanner.cs` — add `ComputeSectorPatrolWaypoint`.
- **Modify** `src/EvoV/AI/NpcBrainModule.Blips.cs` — `desiredBlipRadius` uses `DpoBlipRadiusMeters` for the DPO case.
- **New** `tests/EvoV.Tests/AI/PoliceStationsTests.cs` (or a partial of `WitnessAndBoloTests`) — station lookup + 3-sector waypoint split.
- **Modify** `tests/EvoV.Tests/EvoV.Tests.csproj` — link the new source/test files.

## Testing

Pure-C# (unit tests):
- `PoliceStations.FindNearest` returns Mission Row for a downtown coordinate, Paleto for a north-west coordinate, and `Default` for NaN/Infinity.
- `PoliceStations.All` is non-empty and has unique ids.
- `ComputeSectorPatrolWaypoint(center, 500, sector, 3, step, 4)`: each sector's 4 waypoints lie on the 500 m ring; the 3 sectors' angle spans do not overlap; sector 0 step 0 is at 0°, sector 1 at 120°, sector 2 at 240°; advancing `waypointsPerSector` steps returns to the sector start angle.
- `DpoBlipRadiusMeters == 500f` and `DpoPatrolRadiusMeters == 500f` (guards the requested map/patrol size).

Not unit-tested (touches the game, consistent with the existing split): recruitment scan, station spawn natives, drive tasks, blip lifecycle. Verified by build + existing 188-test suite + in-game checklist.

## In-game verification checklist

- Commit a witnessed crime → a squad car **appears at the nearest police station**, drives to the scene with siren, parks, 2 cops exit and sweep. No car materializes next to the LKP.
- Let the investigation time out → car departs; DPO activates. Within ~2 s, **up to 3 police cars already in the area** start patrolling with siren, each on its own 120° sector of the 500 m ring; the map shows a **500 m** radius blip.
- Repeat in an area with no ambient police → 3 cars spawn from the nearest station and split the sectors instead.
- After the 5-minute DPO window, recruited cars resume normal traffic (no despawn pop), spawned cars drive off.
- Trigger a DPO with the player standing next to a police car → that car is recruited, not duplicated.
