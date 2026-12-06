# Police Investigation & Patrol Fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix investigating cops hijacking civilian cars and failing to walk to the LKP after exiting, set investigation radius to 60 m with 5 m car drop-off, expand DPO patrol radius 5× to 225 m, and freeze `HotPursuit` last-seen coordinates on GTA V police sight rather than escape position.

**Architecture:** Keep all planning, arrival/stall math, and LKP/DPO state transitions pure C# inside `BoloPatrolPlanner` and `CrimeWitnessAndBoloEngine` so unit tests cover every rule deterministically. Wire GTA V native calls (`TASK_FOLLOW_NAV_MESH_TO_COORD`, `GET_PLAYER_WANTED_CENTRE_POSITION`, `ARE_PLAYER_STARS_GREYED_OUT`) through `EvoVNatives` and drive the runtime vehicle/ped state machine (`Approaching -> Exiting -> SweepingOnFoot`) in `NpcBrainModule`.

**Tech Stack:** C# (.NET Framework / .NET 10 test host), ScriptHookVDotNetEnhanced, xUnit (`tests/EvoV.Tests/EvoV.Tests.csproj`).

**Spec:** [2026-12-07-police-investigation-patrol-fixes-design.md](file:///home/w4nn/Projects/EvoV/docs/superpowers/specs/2026-12-07-police-investigation-patrol-fixes-design.md)

## Global Constraints

- Investigation blip radius: `60f` m (`Investigating` and `Searching`); patrol car spawn distance stays `78f` m (outside 60 m).
- Patrol car scene arrival radius: `5.0f` m (`SceneArrivalRadiusMeters = 5.0f`, `PatrolCarParkRadius = 3.5f`).
- DPO patrol radius and red DPO blip radius: `225f` m (`45f * 5`).
- Foot patrol cops must never hijack/enter civilian vehicles (`TASK_FOLLOW_NAV_MESH_TO_COORD` only, never `TaskGoToCoordAnyMeans`).
- `CrimeWitnessAndBoloEngine` and `BoloPatrolPlanner` must remain pure C# with zero GTA runtime calls; `NpcBrainModule` uses `EvoVNatives` P/Invoke wrappers with verified Gen9 hashes.

## Review Focus

- **Exit timeout / stuck cop:** If `TaskLeaveVehicle` stalls or one cop fails to finish exiting, `Exiting` must transition to `SweepingOnFoot` after `PatrolCarExitTimeoutMs` (`4000` ms) rather than stalling indefinitely.
- **Zero / uninitialized `GET_PLAYER_WANTED_CENTRE_POSITION`:** When `HotPursuit` starts or before vanilla police spot the player, `GET_PLAYER_WANTED_CENTRE_POSITION` may return `(0, 0, 0)`; `CrimeWitnessAndBoloEngine` must ignore zero/non-finite spotted coordinates and fall back to `playerX/Y/Z` only while `policeCurrentlySeePlayer` is true.
- **HotPursuit triggered mid-`Exiting`:** If the player is spotted while the squad car is in `PatrolCarPhase.Exiting`, `MaintainBoloPursuitUnits` must still engage (re-board if player is in a vehicle, or combat on foot).
- **Approach stall vs smooth driving:** Small traffic jitter (< `2.0f` m) must not indefinitely reset the approach stall clock, while genuine progress toward `Park` resets the stall timer up to a hard approach cap (`30000` ms).
- **225 m DPO waypoint spacing & blip resize:** When transitioning between 60 m (`Searching`) and 225 m (`ActiveDpo`), `SyncWitnessAndBoloBlips` must recreate the radius blip on radius change even if position/color logic changes, and `MaintainDpoPatrol` must use `225 m`-appropriate car arrival/stall tolerances (`18.0f` m / `25000` ms).

---

### Task 1: Pure-C# `PatrolCarPhase.Exiting`, 5 m Arrival, Real-Progress Stall, 60 m Sweep, and 225 m DPO Tolerances

**Files:**
- Modify: `src/EvoV/AI/WitnessAndBoloModels.cs:19-24`
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs:642-758`
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs:243-325,498-508`

**Interfaces:**
- Produces:
  - `PatrolCarPhase.Exiting` in `src/EvoV/AI/WitnessAndBoloModels.cs`
  - `BoloPatrolPlanner.SceneArrivalRadiusMeters = 5.0f`
  - `BoloPatrolPlanner.ApproachMaxDurationMs = 30000`
  - `BoloPatrolPlanner.ApproachProgressMinMeters = 2.0f`
  - `BoloPatrolPlanner.DpoCarArrivalRadiusMeters = 18.0f`
  - `BoloPatrolPlanner.DpoCarStallAdvanceMs = 25000`
  - `BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(float carX, float carY, float parkX, float parkY, ref float bestDistSq, ref long lastProgressMs, long startedMs, long nowMs)` returning `bool`
  - `BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(float carX, float carY, float targetX, float targetY, long lastDispatchedMs, long nowMs)` returning `bool`
  - `BoloPatrolPlanner.ComputePatrolWaypoint(...)`: `safeStep == 0` uses `initialRadius = 2.0f` (LKP center), `safeStep >= 1` uses `30.0f + ((safeUnit % 2) * 15.0f)` (`30 m` / `45 m`, inside `60 m`).

- [ ] **Step 1: Write failing tests and update stale radius expectations in `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`**

Update `BoloPatrolPlanner_GeneratesDistinctPerimeterWaypoints_AndAdvancesOnArrivalOrStall`, `BoloPatrolPlanner_ArrivesAtScene_OnArrivalOrStall_AndDespawnsAfterDepart`, and `BoloPatrolPlanner_IsWithinArrivalRadius_IgnoresStall`, and add new tests for progress-based arrival and 225 m DPO waypoint advance:

```csharp
// In BoloPatrolPlanner_GeneratesDistinctPerimeterWaypoints_AndAdvancesOnArrivalOrStall:
Assert.InRange(dist0, 0f, 3f);
Assert.InRange(dist1, 28f, 47f);
Assert.InRange(dist1Unit1, 28f, 47f);

// In BoloPatrolPlanner_ArrivesAtScene_OnArrivalOrStall_AndDespawnsAfterDepart:
Assert.True(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 5f, 0f, lastDispatchedMs: 1000, nowMs: 2000));
Assert.False(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 6f, 0f, lastDispatchedMs: 1000, nowMs: 2000));

[Fact]
public void BoloPatrolPlanner_ShouldArriveAtSceneWithProgress_ResetsStallOnRealProgress_AndCapsAtMaxDuration()
{
    float bestDistSq = -1f;
    long lastProgressMs = 0;

    // 78m away at t=1000: initializes tracking, does not arrive.
    Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(78f, 0f, 0f, 0f, ref bestDistSq, ref lastProgressMs, startedMs: 1000, nowMs: 1000));
    // Making steady progress at t=11000 (30m away, >10s since start): still moving -> false!
    Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(30f, 0f, 0f, 0f, ref bestDistSq, ref lastProgressMs, startedMs: 1000, nowMs: 11000));
    // Small 0.5m jitter at t=21001 (>=10s since lastProgressMs=11000): stalled -> true.
    Assert.True(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(29.5f, 0f, 0f, 0f, ref bestDistSq, ref lastProgressMs, startedMs: 1000, nowMs: 21001));

    // Continuous slow progress exceeding ApproachMaxDurationMs (30000ms) -> true.
    float best2 = -1f;
    long prog2 = 0;
    Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(78f, 0f, 0f, 0f, ref best2, ref prog2, startedMs: 1000, nowMs: 1000));
    Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(50f, 0f, 0f, 0f, ref best2, ref prog2, startedMs: 1000, nowMs: 16000));
    Assert.True(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(20f, 0f, 0f, 0f, ref best2, ref prog2, startedMs: 1000, nowMs: 31001));

    // Within 5m -> true immediately.
    float best3 = -1f;
    long prog3 = 0;
    Assert.True(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(4.5f, 0f, 0f, 0f, ref best3, ref prog3, startedMs: 1000, nowMs: 1200));
}

[Fact]
public void BoloPatrolPlanner_DpoCarWaypoint_UsesLargerRadiusAndStallWindow()
{
    var w0 = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(100f, 200f, 30f, 225f, 0);
    Assert.InRange(Distance2D(100f, 200f, w0.X, w0.Y), 224f, 226f);

    // 15m from waypoint at 10s elapsed -> arrives (within 18m).
    Assert.True(BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(w0.X + 15f, w0.Y, w0.X, w0.Y, lastDispatchedMs: 1000, nowMs: 11000));
    // 50m from waypoint at 10s elapsed -> keeps driving (stall window is 25s, not 8s).
    Assert.False(BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(w0.X + 50f, w0.Y, w0.X, w0.Y, lastDispatchedMs: 1000, nowMs: 11000));
    // 50m from waypoint at 26s elapsed -> stalled, advances.
    Assert.True(BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(w0.X + 50f, w0.Y, w0.X, w0.Y, lastDispatchedMs: 1000, nowMs: 26001));
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "FullyQualifiedName~BoloPatrolPlanner"`
Expected: FAIL (missing `ShouldArriveAtSceneWithProgress`, `ShouldAdvanceDpoCarWaypoint`, and old radius assertions fail).

- [ ] **Step 3: Implement `PatrolCarPhase.Exiting` and `BoloPatrolPlanner` updates**

1. In `src/EvoV/AI/WitnessAndBoloModels.cs`, add `Exiting` to `PatrolCarPhase`:
   `Approaching = 0, Exiting = 1, SweepingOnFoot = 2, Departing = 3`.
2. In `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` (`BoloPatrolPlanner`):
   - Update `SceneArrivalRadiusMeters = 5.0f`.
   - Update `ComputePatrolWaypoint`: when `safeStep == 0`, set `initialRadius = 2.0f`; when `safeStep >= 1`, set `float radius = 30.0f + ((safeUnit % 2) * 15.0f);`.
   - Add `ApproachMaxDurationMs = 30000`, `ApproachProgressMinMeters = 2.0f`, `DpoCarArrivalRadiusMeters = 18.0f`, `DpoCarStallAdvanceMs = 25000`.
   - Implement `ShouldArriveAtSceneWithProgress`:
     - If within `SceneArrivalRadiusMeters`, return `true`.
     - If `lastProgressMs <= 0 || bestDistSq < 0f`, initialize `bestDistSq = distSq`, `lastProgressMs = nowMs`, return `false`.
     - If `Math.Sqrt(bestDistSq) - Math.Sqrt(distSq) >= ApproachProgressMinMeters`, update `bestDistSq = distSq`, `lastProgressMs = nowMs`.
     - If `startedMs > 0 && nowMs >= startedMs && (nowMs - startedMs) >= ApproachMaxDurationMs`, return `true`.
     - Return `nowMs >= lastProgressMs && (nowMs - lastProgressMs) >= ApproachStallMs`.
   - Implement `ShouldAdvanceDpoCarWaypoint`: returns `true` if `lastDispatchedMs <= 0`, elapsed `>= DpoCarStallAdvanceMs`, or 2D distance `<= DpoCarArrivalRadiusMeters`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS (all tests green).

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/WitnessAndBoloModels.cs src/EvoV/AI/CrimeWitnessAndBoloEngine.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.cs
git commit -m "feat(ai): 5m arrival progress tracking, 60m foot sweep, 225m DPO planner, Exiting phase"
```

---

### Task 2: Pure-C# `HotPursuit` Last-Seen LKP Tracking (Option A)

**Files:**
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs:75-120,167-276`
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Consumes: `CrimeWitnessAndBoloEngine.Update(...)` callers in `NpcBrainModule.cs` and `WitnessAndBoloTests.cs`.
- Produces:
  - `CrimeWitnessAndBoloEngine.Update(..., bool policeCurrentlySeePlayer = true, float? policeSpottedX = null, float? policeSpottedY = null, float? policeSpottedZ = null)` (optional parameters preserve existing 11-argument call sites).
  - Helper `IsValidSpottedCoord(float? x, float? y, float? z)` rejecting null, non-finite, or `(0, 0, 0)` coordinates.

- [ ] **Step 1: Write failing tests in `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`**

Add two tests covering evasion freeze and invalid `(0, 0, 0)` spotted fallback:

```csharp
[Fact]
public void HotPursuit_EvasionFreezesLastSeen_InsteadOfUsingEscapeLocation()
{
    var engine = new CrimeWitnessAndBoloEngine();
    SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
    var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
    engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);

    // Police actively see player at (120, 240, 30) while wanted > 0.
    engine.Update(1500, false, true, 1, 125f, 245f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
        policeCurrentlySeePlayer: true, policeSpottedX: 120f, policeSpottedY: 240f, policeSpottedZ: 30f);

    // Stars grey out (police lost sight) and player flees to (900, 900, 30) before stars clear.
    engine.Update(3000, false, true, 1, 500f, 500f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
        policeCurrentlySeePlayer: false, policeSpottedX: 120f, policeSpottedY: 240f, policeSpottedZ: 30f);

    // Stars clear at (900, 900, 30) -> Searching LKP must remain (120, 240, 30), NOT (900, 900, 30).
    engine.Update(5000, false, true, 0, 900f, 900f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
        policeCurrentlySeePlayer: false);

    Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
    Assert.Equal(120f, engine.LkpX, 1);
    Assert.Equal(240f, engine.LkpY, 1);

    // Searching times out -> DPO bulletin also records (120, 240, 30).
    engine.Update(31000, false, true, 0, 900f, 900f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
        policeCurrentlySeePlayer: false);

    Assert.NotNull(engine.ActiveDpo);
    Assert.Equal(120f, engine.ActiveDpo.LastSeenX, 1);
    Assert.Equal(240f, engine.ActiveDpo.LastSeenY, 1);
}

[Fact]
public void HotPursuit_IgnoresZeroSpottedCoord_AndFallsBackToPlayerPosWhenSeen()
{
    var engine = new CrimeWitnessAndBoloEngine();
    SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
    var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
    engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);

    engine.Update(1500, false, true, 1, 75f, 85f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
        policeCurrentlySeePlayer: true, policeSpottedX: 0f, policeSpottedY: 0f, policeSpottedZ: 0f);
    engine.Update(5000, false, true, 0, 400f, 400f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
        policeCurrentlySeePlayer: false);

    Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
    Assert.Equal(75f, engine.LkpX, 1);
    Assert.Equal(85f, engine.LkpY, 1);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "FullyQualifiedName~HotPursuit_EvasionFreezesLastSeen"`
Expected: FAIL (compile error — new optional parameters do not exist yet).

- [ ] **Step 3: Implement Option A tracking in `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`**

1. Whenever `HotPursuit` starts (`ReportCrime` cop detection, `Investigating` recognition, `Searching` recognition, or `ActiveDpo` re-trigger), initialize `_lastSeenX/Y/Z` to the crime/LKP/player position (where `ReportCrime` already has `crimeX/Y/Z`, and in `Update` initialize to `playerX/Y/Z` at the moment `HotPursuit` starts).
2. Add optional parameters to `Update`:
   `bool policeCurrentlySeePlayer = true, float? policeSpottedX = null, float? policeSpottedY = null, float? policeSpottedZ = null`
3. In the `CurrentBoloPhase == BoloPhase.HotPursuit` branch (replacing the unconditional `_lastSeenX = playerX; ...`):
   - Only update `_lastSeenX/Y/Z` when `vanillaWantedLevel > 0 && policeCurrentlySeePlayer`.
   - If `policeSpottedX/Y/Z` are finite and not all near-zero (`Math.Abs(x) > 0.01f || Math.Abs(y) > 0.01f || Math.Abs(z) > 0.01f`), set `_lastSeenX/Y/Z` from `policeSpotted*`; otherwise set `_lastSeenX/Y/Z` from `playerX/Y/Z`.

- [ ] **Step 4: Run tests to verify all pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS (all tests green).

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/CrimeWitnessAndBoloEngine.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.cs
git commit -m "fix(ai): track HotPursuit last-seen LKP only while police have sight"
```

---

### Task 3: `EvoVNatives` P/Invoke Additions (NavMesh Walk + Wanted Centre + Greyed Stars)

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs:52-58,136-150,500-512,1060-1075`

**Interfaces:**
- Produces:
  - `EvoVNatives.TaskFollowNavMeshToCoord(int pedHandle, float x, float y, float z, float moveBlendRatio = 1.65f, int timeBeforeWarp = -1)`
  - `EvoVNatives.GetPlayerWantedCentrePosition(int playerId)` returning `Vector3`
  - `EvoVNatives.ArePlayerStarsGreyedOut(int playerId)` returning `bool`

- [ ] **Step 1: Add verified Gen9 native hashes and wrappers to `src/EvoV/GameBridge/EvoVNatives.cs`**

Add constants (verified against `context/gta5-nativedb-data/natives_gen9.json`):
- `private const ulong HashTaskFollowNavMeshToCoord = 0x15D3A79D4E44B913UL;`
- `private const ulong HashGetPlayerWantedCentrePosition = 0x0C92BA89F1AF26F8UL;`
- `private const ulong HashArePlayerStarsGreyedOut = 0x0A6EB355EE14A2DBUL;`

Add methods:
- `TaskFollowNavMeshToCoord(int pedHandle, float x, float y, float z, float moveBlendRatio = 1.65f, int timeBeforeWarp = -1)`: calls `HashTaskFollowNavMeshToCoord` with `(pedHandle, x, y, z, moveBlendRatio, timeBeforeWarp, 0.25f, 0, 40000.0f)` (matching `TaskInvoker.FollowNavMeshTo` default radius/flags/finalHeading; guards `pedHandle == 0`).
- `GetPlayerWantedCentrePosition(int playerId)`: calls `Function.Call<Vector3>((Hash)HashGetPlayerWantedCentrePosition, playerId)`.
- `ArePlayerStarsGreyedOut(int playerId)`: calls `Function.Call<bool>((Hash)HashArePlayerStarsGreyedOut, playerId)`.

- [ ] **Step 2: Build the full solution to verify compilation**

Run: `dotnet build EvoV.sln`
Expected: Build succeeded with 0 errors.

- [ ] **Step 3: Commit**

```bash
git add src/EvoV/GameBridge/EvoVNatives.cs
git commit -m "feat(natives): add TaskFollowNavMeshToCoord, GetPlayerWantedCentrePosition, ArePlayerStarsGreyedOut"
```

---

### Task 4: `NpcBrainModule` Integration (No Hijacking, `Exiting` Gate, 5 m Parking, 60 m / 225 m Radii, Last-Seen Wiring)

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs:26-49,92-148,290-398,523-613,1056-1488,1605-1611`

**Interfaces:**
- Consumes:
  - `PatrolCarPhase.Exiting` (Task 1)
  - `BoloPatrolPlanner.ShouldArriveAtSceneWithProgress`, `BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint` (Task 1)
  - `CrimeWitnessAndBoloEngine.Update` Option A parameters (Task 2)
  - `EvoVNatives.TaskFollowNavMeshToCoord`, `GetPlayerWantedCentrePosition`, `ArePlayerStarsGreyedOut` (Task 3)

- [ ] **Step 1: Update constants, `PatrolCarUnit` fields, and `ResetRuntimeState` in `src/EvoV/AI/NpcBrainModule.cs`**

1. Constants:
   - `PatrolCarDrivingStyle = 786475` (`DrivingModeStopForVehiclesIgnoreLights` — obeys traffic avoidance, ignores red lights when siren is active)
   - `PatrolCarParkRadius = 3.5f`
   - `InvestigationRadiusMeters = 60f`
   - `DpoPatrolRadiusMeters = 225f`
   - `PatrolCarExitTimeoutMs = 4000`
2. Add tracking fields to `PatrolCarUnit`: `StartedMs`, `BestDistSq`, `LastProgressMs`, `ExitStartedMs` (and initialize `BestDistSq = -1f` on creation).
3. Add `private float _syncedBoloBlipRadius;` and reset it in `ResetRuntimeState()` and blip teardown.

- [ ] **Step 2: Wire `HotPursuit` last-seen natives into `RunNpcTick`**

In `RunNpcTick` (before `_crimeEngine.Update`):
- When `vanillaWanted > 0`, query `bool starsGreyed = EvoVNatives.ArePlayerStarsGreyedOut(playerId);` and `Vector3 wantedCentre = EvoVNatives.GetPlayerWantedCentrePosition(playerId);`.
- Pass `policeCurrentlySeePlayer: vanillaWanted > 0 && !starsGreyed`, `policeSpottedX: wantedCentre.X`, `policeSpottedY: wantedCentre.Y`, `policeSpottedZ: wantedCentre.Z` to `_crimeEngine.Update(...)`.

- [ ] **Step 3: Implement `Exiting` gate, 5 m progress arrival, navmesh foot sweep, 225 m DPO tolerances, and 60 m / 225 m blips**

1. `TryCreatePatrolCarUnit` & `ReParkPatrolCarUnit`: reset `StartedMs = 0`, `BestDistSq = -1f`, `LastProgressMs = 0`, `ExitStartedMs = 0`.
2. `UpdatePatrolCarApproaching`:
   - If `unit.StartedMs <= 0`, set `unit.StartedMs = nowMs`.
   - Call `BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(carPos.X, carPos.Y, unit.ParkX, unit.ParkY, ref unit.BestDistSq, ref unit.LastProgressMs, unit.StartedMs, nowMs)`.
   - On arrival: call `TaskLeaveVehicle` on driver and passenger, turn off siren, set `unit.Phase = PatrolCarPhase.Exiting`, `unit.ExitStartedMs = nowMs` (do **not** populate `_patrolUnitTrackers` or set `SweepingOnFoot` yet).
3. Add `UpdatePatrolCarExiting(long nowMs)` called from `MaintainBoloPatrolUnits` when `unit.Phase == PatrolCarPhase.Exiting`:
   - Check `bool driverInCar = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, true);` and `bool passengerInCar = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, true);`.
   - If `(!driverInCar && !passengerInCar)` OR `(unit.ExitStartedMs > 0 && nowMs >= unit.ExitStartedMs && (nowMs - unit.ExitStartedMs) >= PatrolCarExitTimeoutMs)`:
     transition `unit.Phase = PatrolCarPhase.SweepingOnFoot; unit.LastTickMs = 0;` and populate `_patrolUnitTrackers` with `UnitIndex = 0` (driver) and `UnitIndex = 1` (passenger).
4. `MaintainBoloPursuitUnits`: include `PatrolCarPhase.Exiting` alongside `Approaching` and `SweepingOnFoot`.
5. `UpdatePatrolFootSweep`:
   - Skip dispatching if `_patrolCarUnit != null && EvoVNatives.IsPedInVehicle(handle, _patrolCarUnit.CarHandle, false)` is true.
   - Replace `EvoVNatives.TaskGoToCoordAnyMeans(handle, destX, destY, destZ, 1.65f);` with `EvoVNatives.TaskFollowNavMeshToCoord(handle, destX, destY, destZ, 1.65f);`.
6. `MaintainDpoPatrol`: replace `BoloPatrolPlanner.ShouldAdvanceWaypoint` with `BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint`.
7. `SyncWitnessAndBoloBlips`:
   - Compute `float desiredBlipRadius = useDpoPos ? DpoPatrolRadiusMeters : InvestigationRadiusMeters;` (`225f` vs `60f`).
   - Check `bool radiusChanged = _hasSyncedBoloLkp && Math.Abs(_syncedBoloBlipRadius - desiredBlipRadius) > 0.5f;`.
   - Recreate blip when `wantRadiusBlip && (_boloRadiusBlipHandle == 0 || lkpMoved || colourChanged || radiusChanged)`, calling `AddBlipForRadius(blipX, blipY, blipZ, desiredBlipRadius)` and storing `_syncedBoloBlipRadius = desiredBlipRadius`.

- [ ] **Step 4: Build solution and run full test suite**

Run: `dotnet build EvoV.sln && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: Build succeeded with 0 errors and all tests PASS.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.cs
git commit -m "fix(ai): navmesh foot patrol, Exiting gate, 5m arrival, 60m/225m blips, native last-seen LKP"
```
