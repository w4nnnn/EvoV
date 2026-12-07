# Pursuit Driving & DPO Station Spawn Fix Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Mengatasi AI menyetir polisi yang pasif/lambat saat `HotPursuit` dengan `TASK_VEHICLE_CHASE` + `PursuitDrivingStyle` + `police3`, serta memperbaiki bug unit patroli DPO stuck di kantor polisi dengan spawn node jalan aktif anti-tumpuk dan deteksi macet aktif.

**Architecture:** `BoloPatrolPlanner` ditambah evaluator pure-C# (`EvaluateDpoCarStep`) untuk mendeteksi mobil DPO macet lebih cepat (4.5s reissue vs 25s stall). `EvoVNatives` menyediakan wrapper native pursuit (`TASK_VEHICLE_CHASE`), kontrol gaya/kecepatan berkendara, pencarian node jalan aktif (`nodeFlags = 0`), streaming path node, dan penempatan kendaraan di tanah (`SET_VEHICLE_ON_GROUND_PROPERLY`). `NpcBrainModule` mengorkestrasi chase non-spam di `Pursuit`/`Evasion` dan spawn node terpisah di `DpoPatrol.Station`/`DpoPatrol`.

**Tech Stack:** C# (`.NET Framework 4.8` / `net48` untuk `EvoV`, `.NET 10` / `xUnit` untuk `EvoV.Tests`), SHVDNE `v1.1.0.6`.

**Spec:** [2026-12-07-pursuit-driving-and-dpo-station-spawn-fix-design.md](file:///home/w4nn/Projects/EvoV/docs/superpowers/specs/2026-12-07-pursuit-driving-and-dpo-station-spawn-fix-design.md)

## Global Constraints

- Target `src/EvoV/EvoV.csproj` adalah `.NET Framework 4.8` (`net48/x64`), Single-Player saja; target `tests/EvoV.Tests/EvoV.Tests.csproj` adalah `net10.0`.
- Dilarang memakai posisi real-time `playerPos` pada `DispatchCarEvasionSearch` ketika `HasPatrolUnitClearSightToPlayer` bernilai `false`.
- Dilarang spawn mobil polisi di koordinat bangunan/off-road mentah saat resolusi node jalan aktif gagal.
- Dilarang memanggil ulang `TaskVehicleChase` atau `ClearPedTasks` setiap tick `200 ms` saat driver sedang mengejar target yang sama.
- Tidak mengubah mekanisme `LastSeen` vector tracking, UI, `EvoVConfig`, atau koordinat katalog `PoliceStations`.
- Setiap commit wajib memakai Conventional Commits dan trailer `Co-authored-by: Gemini <gemini@google.com>`.

## Review Focus

- **Mobil DPO macet saat awal spawn / di persimpangan (`< 2.5 m` selama `4.5 s`):** `EvaluateDpoCarStep` wajib mengembalikan `ReissueTask` dan mereset timer progres tanpa langsung membuang waypoint sebelum timeout `25 s`. Dites di Task 1.
- **Jam mundur atau inisialisasi awal (`nowMs < lastProgressMs` atau `bestDistSq < 0`):** `EvaluateDpoCarStep` tidak boleh underflow atau salah memicu `ReissueTask` pada frame pertama setelah `AdvanceWaypoint`. Dites di Task 1.
- **Spam `TaskVehicleChase` tiap 200 ms atau tertinggal flag saat keluar fase:** `_pursuitChaseTaskActive` dan `_evasionChaseTaskActive` wajib direset saat keluar `livePursuit`, turun ke jalan kaki, lepas LOS, `ReleasePatrolCarUnit()`, dan `ResetRuntimeState()`. Diverifikasi di Task 3.
- **Stasiun jauh atau 3 mobil DPO bertumpuk di 1 node jalan:** Resolusi node harus memakai `nodeFlags = 0`, mencoba `nthClosest` berbeda dengan jarak minimal `12 m` antar-mobil, dan membatalkan spawn (`return false`) jika node aktif di stasiun maupun fallback `220 m` tidak tersedia (retry di scan berikutnya). Diverifikasi di Task 4.
- **Kompatibilitas `TryGetClosestVehicleNode` eksisting:** Mengubah default `nodeFlags = 0` menjaga seluruh pemanggil DPO/evasion/park/despawn menghindari node parkiran tertutup tanpa merusak signature pemanggilan yang ada. Diverifikasi di Task 2 & Task 4.

---

### Task 1: Pure-C# `EvaluateDpoCarStep` Stuck Detection di `BoloPatrolPlanner`

**Files:**
- Modify: `src/EvoV/AI/BoloPatrolPlanner.cs:119-145`
- Modify: `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs:85-100`

**Interfaces:**
- Produces in namespace `EvoV.AI`:
  - `public enum DpoCarStepAction { KeepDriving = 0, ReissueTask = 1, AdvanceWaypoint = 2 }`
  - `BoloPatrolPlanner.DpoCarStuckReissueMs = 4500L`
  - `BoloPatrolPlanner.DpoCarProgressMinMeters = 2.5f`
  - `BoloPatrolPlanner.EvaluateDpoCarStep(float carX, float carY, float targetX, float targetY, long lastDispatchedMs, ref float bestDistSq, ref long lastProgressMs, long nowMs)`

- [ ] **Step 1: Write the failing test in `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs`**

```csharp
        [Fact]
        public void BoloPatrolPlanner_EvaluateDpoCarStep_ReissuesOnEarlyStallAndAdvancesOnArrivalOrMaxStall()
        {
            float bestDistSq = -1f;
            long lastProgressMs = 0;

            // 1. Initial un-dispatched state -> AdvanceWaypoint and reset progress tracking
            Assert.Equal(DpoCarStepAction.AdvanceWaypoint,
                BoloPatrolPlanner.EvaluateDpoCarStep(0f, 0f, 100f, 0f, lastDispatchedMs: 0, ref bestDistSq, ref lastProgressMs, nowMs: 1000));
            Assert.Equal(-1f, bestDistSq);
            Assert.Equal(1000L, lastProgressMs);

            // 2. First check at 100m -> initializes bestDistSq, KeepDriving
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(0f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 1200));

            // 3. Steady progress (moves 10m closer) -> KeepDriving and updates bestDistSq/lastProgressMs
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(10f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 3000));
            Assert.Equal(3000L, lastProgressMs);

            // 4. Stalled (< 2.5m progress for >= 4500ms, still < 25s) -> ReissueTask & refreshes lastProgressMs
            Assert.Equal(DpoCarStepAction.ReissueTask,
                BoloPatrolPlanner.EvaluateDpoCarStep(11f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 7600));
            Assert.Equal(7600L, lastProgressMs);

            // 5. Immediately after reissue -> KeepDriving (does not spam ReissueTask)
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(11f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 8000));

            // 6. Clock safety (nowMs < lastProgressMs) -> KeepDriving
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(11f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 5000));

            // 7. Arrival within 18m -> AdvanceWaypoint
            Assert.Equal(DpoCarStepAction.AdvanceWaypoint,
                BoloPatrolPlanner.EvaluateDpoCarStep(85f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 9000));

            // 8. Total stall >= 25000ms -> AdvanceWaypoint
            Assert.Equal(DpoCarStepAction.AdvanceWaypoint,
                BoloPatrolPlanner.EvaluateDpoCarStep(50f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 26001));
        }
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --filter FullyQualifiedName~EvaluateDpoCarStep`
Expected: FAIL with compile error (`DpoCarStepAction`, `EvaluateDpoCarStep` not defined).

- [ ] **Step 3: Implement `DpoCarStepAction` and `EvaluateDpoCarStep` in `src/EvoV/AI/BoloPatrolPlanner.cs`**

1. Add `public enum DpoCarStepAction { KeepDriving = 0, ReissueTask = 1, AdvanceWaypoint = 2 }` next to `ApproachOutcome` or `PatrolWaypoint` in `BoloPatrolPlanner.cs`.
2. Add constants `public const long DpoCarStuckReissueMs = 4500;` and `public const float DpoCarProgressMinMeters = 2.5f;`.
3. Implement `EvaluateDpoCarStep`:
   - If `ShouldAdvanceDpoCarWaypoint(carX, carY, targetX, targetY, lastDispatchedMs, nowMs)`: set `bestDistSq = -1f; lastProgressMs = nowMs; return DpoCarStepAction.AdvanceWaypoint;`.
   - Compute `distSq = (carX - targetX)^2 + (carY - targetY)^2`.
   - If `bestDistSq < 0f` or `(Math.Sqrt(bestDistSq) - Math.Sqrt(distSq)) >= DpoCarProgressMinMeters`: set `bestDistSq = distSq; lastProgressMs = nowMs; return DpoCarStepAction.KeepDriving;`.
   - If `lastProgressMs <= 0`: set `lastProgressMs = nowMs; return DpoCarStepAction.KeepDriving;`.
   - If `nowMs >= lastProgressMs && (nowMs - lastProgressMs) >= DpoCarStuckReissueMs`: set `lastProgressMs = nowMs; return DpoCarStepAction.ReissueTask;`.
   - Return `DpoCarStepAction.KeepDriving;`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --filter FullyQualifiedName~WitnessAndBoloTests`
Expected: PASS (all `WitnessAndBoloTests` pass).

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/BoloPatrolPlanner.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs
git commit -m "feat(ai): add active stuck detection evaluator for DPO patrol cars

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 2: Native Wrappers untuk `TASK_VEHICLE_CHASE`, Node Jalan Aktif & Ground Placement

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.Vehicles.cs:9-89`
- Modify: `src/EvoV/GameBridge/EvoVNatives.PedTasks.cs:35-36,235-244`
- Modify: `src/EvoV/GameBridge/EvoVNatives.World.cs:40-57,380-426`

**Interfaces:**
- Produces on `EvoVNatives`:
  - `TaskVehicleChase(int driverHandle, int targetPedHandle)` (`0x3C08A8E30363B353`)
  - `SetTaskVehicleChaseBehaviorFlag(int pedHandle, int flag, bool enabled)` (`0xCC665AAC360D31E7`)
  - `SetTaskVehicleChaseIdealPursuitDistance(int pedHandle, float distance)` (`0x639B642FACBE4EDD`)
  - `SetDriveTaskMaxCruiseSpeed(int pedHandle, float speed, bool updateBaseTask = true)` (`0x404A5AA9B9F0B746`)
  - `SetDriveTaskDrivingStyle(int pedHandle, int drivingStyle)` (`0xDACE1BE37D88AF67`)
  - `SetVehicleOnGroundProperly(int vehicleHandle)` (`0x49733E92263139D1`)
  - `TryGetClosestVehicleNode(float x, float y, float z, out Vector3 position, int nodeFlags = 0)`
  - `TryGetNthClosestActiveVehicleNodeWithHeading(float x, float y, float z, int nthClosest, out Vector3 position, out float heading)` (`0x80CA6A8B6C094CC4`)
  - `RequestPathNodesInAreaThisFrame(float x1, float y1, float x2, float y2)` (`0x07FB139B592FA687`)

- [ ] **Step 1: Add pursuit & ground wrappers in `src/EvoV/GameBridge/EvoVNatives.Vehicles.cs`**

Add verified Gen9 hashes (`0x3C08A8E30363B353UL`, `0xCC665AAC360D31E7UL`, `0x639B642FACBE4EDDUL`, `0x404A5AA9B9F0B746UL`, `0xDACE1BE37D88AF67UL`, `0x49733E92263139D1UL`) and zero-guard wrapper methods. For `SetVehicleOnGroundProperly(int vehicleHandle)`, call `Function.Call<bool>((Hash)HashSetVehicleOnGroundProperly, vehicleHandle, 5.0f)`.

- [ ] **Step 2: Update `TryGetClosestVehicleNode` & add `TryGetNthClosestActiveVehicleNodeWithHeading` in `src/EvoV/GameBridge/EvoVNatives.PedTasks.cs`**

1. Add `private const ulong HashGetNthClosestVehicleNodeWithHeading = 0x80CA6A8B6C094CC4UL;`.
2. Update `TryGetClosestVehicleNode(float x, float y, float z, out Vector3 position, int nodeFlags = 0)` to pass `nodeFlags` (default `0`, active road nodes only).
3. Add `TryGetNthClosestActiveVehicleNodeWithHeading(float x, float y, float z, int nthClosest, out Vector3 position, out float heading)` using `outPos`, `outHeading`, and `outLanes` `OutputArgument` instances with `nthClosest = Math.Max(1, nthClosest)`, `nodeFlags = 0`, `zMeasureMult = 3.0f`, `zTolerance = 0f`.

- [ ] **Step 3: Add `RequestPathNodesInAreaThisFrame` in `src/EvoV/GameBridge/EvoVNatives.World.cs`**

Add `private const ulong HashRequestPathNodesInAreaThisFrame = 0x07FB139B592FA687UL;` and `public static bool RequestPathNodesInAreaThisFrame(float x1, float y1, float x2, float y2)` (passing normalized min/max X and Y bounds).

- [ ] **Step 4: Build `EvoV.csproj` to verify compilation**

Run: `dotnet build src/EvoV/EvoV.csproj --no-restore`
Expected: `0 errors, 0 warnings`.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/GameBridge/EvoVNatives.Vehicles.cs src/EvoV/GameBridge/EvoVNatives.PedTasks.cs src/EvoV/GameBridge/EvoVNatives.World.cs
git commit -m "feat(bridge): add Gen9 pursuit chase, active road node, and ground natives

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 3: AI Menyetir Agresif, `TASK_VEHICLE_CHASE` & `police3` Cruiser di `NpcBrainModule`

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs:30-68,138-153,480-495`
- Modify: `src/EvoV/AI/NpcBrainModule.Blips.cs:320-335`
- Modify: `src/EvoV/AI/NpcBrainModule.PatrolCar.Release.cs:30-43`
- Modify: `src/EvoV/AI/NpcBrainModule.Pursuit.cs:40-69,145-166`
- Modify: `src/EvoV/AI/NpcBrainModule.Evasion.cs:30-146`

**Interfaces:**
- Consumes from Task 2: `TaskVehicleChase`, `SetTaskVehicleChaseBehaviorFlag`, `SetTaskVehicleChaseIdealPursuitDistance`, `SetDriveTaskMaxCruiseSpeed`, `SetDriveTaskDrivingStyle`.

- [ ] **Step 1: Update constants, state flags, and cruiser model in `NpcBrainModule.cs`, `NpcBrainModule.Blips.cs`, and `NpcBrainModule.PatrolCar.Release.cs`**

1. In `NpcBrainModule.cs`:
   - Add `private const int PursuitDrivingStyle = 4 | 32 | 64 | 256 | 512 | 262144 | 524288 | 33554432;` (`34341732`) and `private const float PatrolCarChaseIdealDistanceMeters = 8.0f;`.
   - Update: `PatrolCarPursuitGraceMs = 1000`, `PatrolCarPursuitSampleMs = 1000`, `DpoPatrolSpeed = 22f`, `PatrolCarPursuitSpeed = 52f`, `EvasionCarSearchSpeed = 40f`.
   - Add `private bool _pursuitChaseTaskActive;` and `private bool _evasionChaseTaskActive;`, and clear both in `ResetRuntimeState()`.
2. In `NpcBrainModule.Blips.cs:329`: change `_copCarModelHash = EvoVNatives.GetHashKey("police3");`.
3. In `NpcBrainModule.PatrolCar.Release.cs`: clear `_pursuitChaseTaskActive = false; _evasionChaseTaskActive = false;` in `ReleasePatrolCarUnit()`.

- [ ] **Step 2: Implement `StartAggressiveVehicleChase` & wire into `MaintainBoloPursuitUnits` and `DispatchCarEvasionSearch`**

1. Add `private static void StartAggressiveVehicleChase(int driverHandle, Ped targetPed)` in `NpcBrainModule.Pursuit.cs` calling `TaskVehicleChase(driverHandle, targetPed.Handle)`, `SetTaskVehicleChaseIdealPursuitDistance(driverHandle, PatrolCarChaseIdealDistanceMeters)`, `SetTaskVehicleChaseBehaviorFlag(driverHandle, 8, false)`, `SetTaskVehicleChaseBehaviorFlag(driverHandle, 32, false)`, `SetDriveTaskMaxCruiseSpeed(driverHandle, PatrolCarPursuitSpeed, true)`, and `SetDriveTaskDrivingStyle(driverHandle, PursuitDrivingStyle)`.
2. In `MaintainBoloPursuitUnits` (`NpcBrainModule.Pursuit.cs`):
   - Reset `_pursuitChaseTaskActive = false;` in the `!livePursuit` branch (L41-47) and in the `!playerPed.IsInVehicle()` branch (L59-70).
   - Reset `_evasionChaseTaskActive = false;` in the `else` (`livePursuit`) branch (L48-57).
   - When `_pursuitFallbackActive` is true (L152-164): call `StartAggressiveVehicleChase(unit.DriverHandle, playerPed); _pursuitChaseTaskActive = true;` **only when `!_pursuitChaseTaskActive`** (replacing the per-tick `TaskVehicleDriveToCoordLongrange` spam).
3. In `DispatchCarEvasionSearch` (`NpcBrainModule.Evasion.cs`):
   - When `HasPatrolUnitClearSightToPlayer(unit, playerPed, playerPed.Position)` is true: if `!_evasionChaseTaskActive`, call `StartAggressiveVehicleChase(unit.DriverHandle, playerPed); _evasionChaseTaskActive = true;`; always update `_pursuitEvasionSearchActive = true`, `_evasionOriginLastSeenX/Y`, `_evasionCarTargetX/Y`, `_evasionCarLastDispatchedMs = nowMs` without re-issuing `TaskVehicleChase` every 200 ms, then `return`.
   - When LOS is lost: if `_evasionChaseTaskActive` was `true`, set `_evasionChaseTaskActive = false` and force reset `_evasionCarWaypointIndex = 0; _evasionCarLastDispatchedMs = 0;`.
   - On `TaskVehicleDriveToCoordLongrange` dispatch (L136-144): pass `EvasionCarSearchSpeed` (`40f`) and `PursuitDrivingStyle` (`34341732`), followed by `EvoVNatives.SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, EvasionCarSearchSpeed, true)`.

- [ ] **Step 3: Build `EvoV.csproj` and run all `EvoV.Tests`**

Run:
1. `dotnet build src/EvoV/EvoV.csproj --no-restore` -> Expected: `0 errors, 0 warnings`.
2. `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore` -> Expected: all tests pass.

- [ ] **Step 4: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.cs src/EvoV/AI/NpcBrainModule.Blips.cs src/EvoV/AI/NpcBrainModule.PatrolCar.Release.cs src/EvoV/AI/NpcBrainModule.Pursuit.cs src/EvoV/AI/NpcBrainModule.Evasion.cs
git commit -m "feat(ai): use TASK_VEHICLE_CHASE, aggressive pursuit driving style, and police3 interceptor

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 4: Fix Spawn Node Jalan Aktif Stasiun, Anti-Tumpuk, & Stuck Recovery DPO

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs:48-52`
- Modify: `src/EvoV/AI/NpcBrainModule.DpoPatrol.Station.cs:44-160,228-271`
- Modify: `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs:22-37,116-173,255-278`

**Interfaces:**
- Consumes from Task 1: `BoloPatrolPlanner.DpoCarStepAction`, `BoloPatrolPlanner.EvaluateDpoCarStep`.
- Consumes from Task 2: `TryGetNthClosestActiveVehicleNodeWithHeading`, `TryGetClosestVehicleNode(..., nodeFlags = 0)`, `RequestPathNodesInAreaThisFrame`, `RequestCollisionAtCoord`, `SetVehicleOnGroundProperly`, `SetDriveTaskMaxCruiseSpeed`.

- [ ] **Step 1: Add station spacing/fallback constants in `NpcBrainModule.cs` & progress fields in `DpoPatrolUnit`**

1. In `NpcBrainModule.cs`: add `private const float MinStationCarSpacingMeters = 12.0f;` and `private const float StationRemoteFallbackMeters = 220.0f;`.
2. In `DpoPatrolUnit` (`NpcBrainModule.DpoPatrol.cs:22-37`): add `public float TargetZ;`, `public float BestDistSq = -1f;`, and `public long LastProgressMs;`.

- [ ] **Step 2: Fix `TryResolveStationSpawnPos` & `TrySpawnOneDpoUnitFromStation` in `NpcBrainModule.DpoPatrol.Station.cs`**

1. Update `TryResolveStationSpawnPos(PoliceStation station, float towardX, float towardY, out Vector3 spawnPos, out float heading, int nthNode = 1)`:
   - Call `EvoVNatives.RequestPathNodesInAreaThisFrame(station.X - 150f, station.Y - 150f, station.X + 150f, station.Y + 150f)`.
   - Call `bool resolved = EvoVNatives.TryGetNthClosestActiveVehicleNodeWithHeading(station.X, station.Y, station.Z, nthNode, out spawnPos, out heading);`.
   - If `!resolved`, set `spawnPos = Vector3.Zero; heading = 0f; return false;` (never fall back to raw building coordinates!).
   - If `resolved`, keep heading if `(dx*dx + dy*dy) < 1f` or point along road/toward target (keep `TryGetNthClosestActiveVehicleNodeWithHeading` road heading so spawned cars align with road lanes and don't spawn sideways into curbs!).
2. Update `TrySpawnOneDpoUnitFromStation(PoliceStation station, int slotOffset)`:
   - Add helper `IsDpoSpawnClear(Vector3 candidate, Vector3 playerPos)` ensuring `>= 35f` m from `playerPos` (when valid) and `>= MinStationCarSpacingMeters` (`12f` m) from every car in `_dpoPatrolUnits`.
   - Try `nth = 1 + (slotOffset * 2)` up to `1 + (slotOffset * 2) + 6` via `TryResolveStationSpawnPos(station, ..., out spawnPos, out spawnHeading, nth)` until `IsDpoSpawnClear(spawnPos, playerPos)` is true.
   - If station resolution failed (e.g., station > streaming range), compute a point `StationRemoteFallbackMeters` (`220f` m) from `(_crimeEngine.LastSeenX, _crimeEngine.LastSeenY, _crimeEngine.LastSeenZ)` toward `(station.X, station.Y)` (or `playerPos` toward station if closer), call `RequestPathNodesInAreaThisFrame` around it (`±150 m`), and probe `TryGetNthClosestActiveVehicleNodeWithHeading` (`nth = 1 + (slotOffset * 2)` up to `+6`) checking `IsDpoSpawnClear`.
   - If no valid active road node is found from either path, `return false;` (retry cleanly on the next 2s DPO scan instead of spawning stuck inside a building).
   - Call `EvoVNatives.RequestCollisionAtCoord(spawnPos.X, spawnPos.Y, spawnPos.Z)` before `CreateVehicle`, and `EvoVNatives.SetVehicleOnGroundProperly(carHandle)` right after `CreateVehicle`.

- [ ] **Step 3: Wire `EvaluateDpoCarStep` and remove siren spam in `NpcBrainModule.DpoPatrol.cs`**

1. In `TryRecruitDpoUnits` (`NpcBrainModule.DpoPatrol.cs:270`): call `EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);` once upon recruitment.
2. In `UpdateDpoPatrollingUnit`:
   - Remove the per-tick `EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);` call at line 124.
   - Call `BoloPatrolPlanner.DpoCarStepAction step = BoloPatrolPlanner.EvaluateDpoCarStep(carPos.X, carPos.Y, unit.TargetX, unit.TargetY, unit.LastDispatchedMs, ref unit.BestDistSq, ref unit.LastProgressMs, nowMs);`.
   - If `step == DpoCarStepAction.KeepDriving`: `return;`.
   - If `step == DpoCarStepAction.ReissueTask`: call `EvoVNatives.TaskVehicleDriveToCoordLongrange(unit.DriverHandle, unit.CarHandle, unit.TargetX, unit.TargetY, unit.TargetZ, DpoPatrolSpeed, PatrolCarDrivingStyle, PatrolCarParkRadius);` + `EvoVNatives.SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, DpoPatrolSpeed, true);` and `return;`.
   - If `step == DpoCarStepAction.AdvanceWaypoint`: compute `next = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(...)`, call `EvoVNatives.RequestPathNodesInAreaThisFrame(next.X - 100f, next.Y - 100f, next.X + 100f, next.Y + 100f)`, snap via `TryGetClosestVehicleNode` (`nodeFlags = 0`) / `TryGetSafeCoordForPed`, store `unit.TargetX/Y/Z` and `unit.LastDispatchedMs = nowMs`, increment `unit.WaypointIndex`, and call `TaskVehicleDriveToCoordLongrange` + `SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, DpoPatrolSpeed, true)`.

- [ ] **Step 4: Build `EvoV.csproj` and run full `EvoV.Tests`**

Run:
1. `dotnet build src/EvoV/EvoV.csproj --no-restore` -> Expected: `0 errors, 0 warnings`.
2. `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore` -> Expected: all tests pass, `0 failed`.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.cs src/EvoV/AI/NpcBrainModule.DpoPatrol.Station.cs src/EvoV/AI/NpcBrainModule.DpoPatrol.cs
git commit -m "fix(ai): spawn DPO units on distinct active road nodes and recover stalled patrol cars

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Verification Checklist (Post-Implementation)

1. `dotnet build src/EvoV/EvoV.csproj --no-restore` — 0 errors, 0 warnings.
2. `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore` — seluruh unit test lulus tanpa regresi.
3. Uji in-game manual (GTA V Enhanced):
   - Picu `HotPursuit` dalam kendaraan: `police3` (Interceptor) mengejar agresif dengan `TASK_VEHICLE_CHASE`, berani menyalip di jalan berlawanan, dan tidak melambat/ragu setiap 200 ms.
   - Putus pandangan sampai `HotPursuit -> Searching -> DPO` aktif: cek blip 3 unit patroli DPO di radar—ketiga mobil muncul terpisah di jalan raya terdekat stasiun (atau road node 220 m jika stasiun jauh) dan langsung melaju menyisir sektor 500 m masing-masing tanpa tersangkut di halaman/gedung kantor polisi.
