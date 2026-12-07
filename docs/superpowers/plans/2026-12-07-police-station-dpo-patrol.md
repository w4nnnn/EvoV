# Police Station Dispatch & 3-Car DPO Sector Patrol Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Spawn investigation squad cars from the nearest police station, and patrol the DPO last-seen zone with up to 3 recruited police cars that each sweep a 120° sector of a 500 m ring.

**Architecture:** Two pure-C# additions (`PoliceStations` catalog, `BoloPatrolPlanner.ComputeSectorPatrolWaypoint`) carry all testable logic. A new `NpcBrainModule.DpoPatrol.cs` partial owns a `List<DpoPatrolUnit>` (max 3) that is separate from the single `_patrolCarUnit` used by Investigating/Searching/HotPursuit, so the pursuit state machine is untouched. `TryCreatePatrolCarUnit` swaps its 78 m ring spawn for a station spawn with the old ring as fallback.

**Tech Stack:** C# (net48 game assembly / net10.0 test host), ScriptHookVDotNetEnhanced, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-07-police-station-spawn-dpo-recruit-design.md`

## Global Constraints

- `DpoPatrolRadiusMeters = 500f` (driving ring) and `DpoBlipRadiusMeters = 500f` (map blip).
- `MaxDpoPatrolUnits = 3`; the 3 cars split the ring into `sectorCount = 3` sectors of 120°, `waypointsPerSector = 4`.
- `DpoRecruitRadiusMeters = 500f`, recruitment scan throttled to `DpoRecruitScanIntervalMs = 2000`.
- `DpoCarArrivalRadiusMeters = 18f` / `DpoCarStallAdvanceMs = 25000` stay unchanged.
- `CrimeWitnessAndBoloEngine` and `BoloPatrolPlanner` stay pure C# with zero GTA runtime calls.
- `_patrolCarUnit` stays a single unit for Investigating / Searching / HotPursuit. DPO logic must not read or write it.
- Recruited (ambient) cars are handed back to the world on release — never `SetVehicleAsNoLongerNeeded` them.
- Every task ends with `dotnet build src/EvoV/EvoV.csproj -c Release` (0 errors) and `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj` (188+ passing), then a commit with the trailer `Co-authored-by: Gemini <gemini@google.com>`.
- Baseline test count is **188**; a drop means a test was lost.

## Review Focus

- **Station spawn inside the 35 m player guard:** a station can legitimately be within 35 m of the player, so the investigation spawn must not be discarded by the old ring-only distance guard — it applies only to the ring fallback.
- **Ambient car that is the investigation unit:** recruitment must skip `_patrolCarUnit.CarHandle`, or the same car ends up in two state machines.
- **Recruited car despawn pop:** releasing an ambient car must only clear tasks/blips, never mark it no-longer-needed, or the car vanishes from traffic.
- **Sector wrap:** `waypointIndex == waypointsPerSector` must return the sector's first waypoint, not drift into the next sector.
- **DPO teardown ordering:** when `ActiveDpo` becomes null, DPO units must be released even though `MaintainDpoPatrol` is no longer called.

---

### Task 1: `PoliceStations` catalog

**Files:**
- Create: `src/EvoV/AI/PoliceStations.cs`
- Create: `tests/EvoV.Tests/AI/PoliceStationsTests.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj`

**Interfaces:**
- Produces:
  - `EvoV.AI.PoliceStation` — sealed class with `Id`, `Name`, `X`, `Y`, `Z`, `Heading` (all read-only).
  - `EvoV.AI.PoliceStations` — static class with `IReadOnlyList<PoliceStation> All`, `PoliceStation Default`, `PoliceStation FindNearest(float x, float y, float z)`.

- [ ] **Step 1: Write the failing test**

`tests/EvoV.Tests/AI/PoliceStationsTests.cs`:

```csharp
using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class PoliceStationsTests
    {
        [Fact]
        public void FindNearest_ReturnsMissionRow_ForDowntownCoordinates()
        {
            PoliceStation station = PoliceStations.FindNearest(300f, -600f, 30f);
            Assert.Equal("mission-row", station.Id);
        }

        [Fact]
        public void FindNearest_ReturnsPaleto_ForNorthWestCoordinates()
        {
            PoliceStation station = PoliceStations.FindNearest(-240f, 6320f, 32f);
            Assert.Equal("paleto-bay", station.Id);
        }

        [Fact]
        public void FindNearest_ReturnsDefault_ForNonFiniteInput()
        {
            Assert.Same(PoliceStations.Default, PoliceStations.FindNearest(float.NaN, 0f, 0f));
            Assert.Same(PoliceStations.Default, PoliceStations.FindNearest(0f, float.PositiveInfinity, 0f));
        }

        [Fact]
        public void All_IsNonEmpty_AndHasUniqueIds()
        {
            Assert.NotEmpty(PoliceStations.All);
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (PoliceStation station in PoliceStations.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(station.Id));
                Assert.True(seen.Add(station.Id), $"duplicate station id: {station.Id}");
            }
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "FullyQualifiedName~PoliceStationsTests"`
Expected: build error — `PoliceStations` / `PoliceStation` do not exist.

- [ ] **Step 3: Create `src/EvoV/AI/PoliceStations.cs`**

Mirror `src/EvoV/Survival/HospitalLocations.cs` exactly: `PoliceStation` sealed class with a `(name,x,y,z,heading)` ctor delegating to `(id,name,x,y,z,heading)`, `PoliceStations` static class with `Array.AsReadOnly(new[] { ... })`, `All => Facilities`, `Default => Facilities[0]`, `FindNearest` with the non-finite guard and squared-distance loop.

Catalog (approximate GTA V coordinates; builder verifies in-game and adjusts without touching tests, since tests assert ids by relative geography):

```csharp
new PoliceStation("mission-row", "Mission Row Police Station", 441.8f, -982.1f, 30.7f, 180.0f),
new PoliceStation("vespucci", "Vespucci Police Station", -1092.0f, -828.0f, 19.0f, 130.0f),
new PoliceStation("la-mesa", "La Mesa Police Station", 826.0f, -1290.0f, 28.0f, 270.0f),
new PoliceStation("vinewood", "Vinewood Police Station", 638.0f, 1.0f, 82.0f, 20.0f),
new PoliceStation("paleto-bay", "Paleto Bay Sheriff", -449.0f, 6017.0f, 31.7f, 320.0f),
new PoliceStation("sandy-shores", "Sandy Shores Sheriff", 1853.0f, 3689.0f, 34.0f, 210.0f)
```

- [ ] **Step 4: Link the new source file into the test project**

In `tests/EvoV.Tests/EvoV.Tests.csproj`, after the `BoloPatrolPlanner.cs` line, add:

```xml
    <Compile Include="..\..\src\EvoV\AI\PoliceStations.cs" Link="AI\PoliceStations.cs" />
```

(The new test file is under the project directory, so SDK globbing picks it up automatically.)

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "FullyQualifiedName~PoliceStationsTests"`
Expected: PASS, 4 tests.

- [ ] **Step 6: Build + full suite + commit**

```bash
dotnet build src/EvoV/EvoV.csproj -c Release
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
git add src/EvoV/AI/PoliceStations.cs tests/EvoV.Tests/AI/PoliceStationsTests.cs tests/EvoV.Tests/EvoV.Tests.csproj
git commit -m "feat(ai): add police station catalog with nearest lookup

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 2: `BoloPatrolPlanner.ComputeSectorPatrolWaypoint`

**Files:**
- Modify: `src/EvoV/AI/BoloPatrolPlanner.cs` (add after `ComputeRadiusPatrolWaypoint`, ~line 70)
- Create: `tests/EvoV.Tests/AI/BoloSectorPatrolTests.cs`

**Interfaces:**
- Produces: `public static PatrolWaypoint ComputeSectorPatrolWaypoint(float centerX, float centerY, float centerZ, float radius, int sectorIndex, int sectorCount, int waypointIndex, int waypointsPerSector)`

- [ ] **Step 1: Write the failing test**

`tests/EvoV.Tests/AI/BoloSectorPatrolTests.cs`:

```csharp
using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class BoloSectorPatrolTests
    {
        private static float Distance2D(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx;
            float dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        [Fact]
        public void SectorWaypoints_LieOnRadius_AndStartAtSectorAngles()
        {
            PatrolWaypoint s0 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, sectorIndex: 0, sectorCount: 3, waypointIndex: 0, waypointsPerSector: 4);
            PatrolWaypoint s1 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, sectorIndex: 1, sectorCount: 3, waypointIndex: 0, waypointsPerSector: 4);
            PatrolWaypoint s2 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, sectorIndex: 2, sectorCount: 3, waypointIndex: 0, waypointsPerSector: 4);

            Assert.InRange(Distance2D(0f, 0f, s0.X, s0.Y), 499f, 501f);
            Assert.InRange(Distance2D(0f, 0f, s1.X, s1.Y), 499f, 501f);
            Assert.InRange(Distance2D(0f, 0f, s2.X, s2.Y), 499f, 501f);

            // sector 0 -> 0deg (east), sector 1 -> 120deg, sector 2 -> 240deg
            Assert.InRange(s0.X, 499f, 501f);
            Assert.InRange(s0.Y, -1f, 1f);
            Assert.InRange(s1.X, -251f, -249f);
            Assert.InRange(s1.Y, 432f, 434f);
            Assert.InRange(s2.X, -251f, -249f);
            Assert.InRange(s2.Y, -434f, -432f);
        }

        [Fact]
        public void SectorWaypoints_AdvanceWithinSector_AndWrapAtSectorLength()
        {
            PatrolWaypoint first = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(100f, 200f, 30f, 500f, 0, 3, 0, 4);
            PatrolWaypoint second = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(100f, 200f, 30f, 500f, 0, 3, 1, 4);
            PatrolWaypoint wrapped = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(100f, 200f, 30f, 500f, 0, 3, 4, 4);

            Assert.True(Distance2D(first.X, first.Y, second.X, second.Y) > 100f);
            Assert.InRange(Distance2D(first.X, first.Y, wrapped.X, wrapped.Y), 0f, 0.5f);

            // sector 0's last step (3) must stay below sector 1's first step (120deg)
            PatrolWaypoint last0 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, 0, 3, 3, 4);
            PatrolWaypoint first1 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, 1, 3, 0, 4);
            Assert.True(last0.Y < first1.Y);
        }

        [Fact]
        public void SectorWaypoints_ClampNegativeAndOverflowInputs()
        {
            PatrolWaypoint negativeSector = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, -1, 3, -1, 4);
            PatrolWaypoint expected = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, 2, 3, 3, 4);
            Assert.InRange(Distance2D(negativeSector.X, negativeSector.Y, expected.X, expected.Y), 0f, 0.5f);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "FullyQualifiedName~BoloSectorPatrolTests"`
Expected: build error — `ComputeSectorPatrolWaypoint` does not exist.

- [ ] **Step 3: Implement the planner method**

In `BoloPatrolPlanner`, after `ComputeRadiusPatrolWaypoint`:

```csharp
public static PatrolWaypoint ComputeSectorPatrolWaypoint(
    float centerX,
    float centerY,
    float centerZ,
    float radius,
    int sectorIndex,
    int sectorCount,
    int waypointIndex,
    int waypointsPerSector)
{
    int safeSectorCount = sectorCount <= 0 ? 1 : sectorCount;
    int safeSteps = waypointsPerSector <= 0 ? 1 : waypointsPerSector;
    int safeSector = ((sectorIndex % safeSectorCount) + safeSectorCount) % safeSectorCount;
    int safeStep = ((waypointIndex % safeSteps) + safeSteps) % safeSteps;

    double angle = (safeSector + (safeStep / (double)safeSteps)) * (Math.PI * 2.0 / safeSectorCount);
    float safeRadius = radius <= 0f ? 45.0f : radius;
    return new PatrolWaypoint(
        centerX + (float)(Math.Cos(angle) * safeRadius),
        centerY + (float)(Math.Sin(angle) * safeRadius),
        centerZ);
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "FullyQualifiedName~BoloSectorPatrolTests"`
Expected: PASS, 3 tests.

- [ ] **Step 5: Build + full suite + commit**

```bash
dotnet build src/EvoV/EvoV.csproj -c Release
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
git add src/EvoV/AI/BoloPatrolPlanner.cs tests/EvoV.Tests/AI/BoloSectorPatrolTests.cs
git commit -m "feat(ai): add sector-split patrol waypoint planner

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 3: Constants, fields, DPO unit type, and 500 m DPO blip

**Files:**
- Create: `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs` (type declarations only; methods land in Task 4)
- Modify: `src/EvoV/AI/NpcBrainModule.cs:43` (`DpoPatrolRadiusMeters`) and constants block `:26-58`
- Modify: `src/EvoV/AI/NpcBrainModule.cs:94-147` (fields)
- Modify: `src/EvoV/AI/NpcBrainModule.Blips.cs:59`

**Interfaces:**
- Produces (used by Task 4):
  - `private const float DpoPatrolRadiusMeters = 500f;`
  - `private const float DpoBlipRadiusMeters = 500f;`
  - `private const int MaxDpoPatrolUnits = 3;`
  - `private const float DpoRecruitRadiusMeters = 500f;`
  - `private const long DpoRecruitScanIntervalMs = 2000;`
  - `private readonly List<DpoPatrolUnit> _dpoPatrolUnits = new List<DpoPatrolUnit>(MaxDpoPatrolUnits);`
  - `private long _dpoRecruitLastScanMs;`
  - `private enum DpoPatrolPhase { Patrolling, Departing }`
  - `private sealed class DpoPatrolUnit` with fields `CarHandle`, `DriverHandle`, `PassengerHandle`, `IsRecruited`, `SectorIndex`, `Phase`, `WaypointIndex`, `TargetX`, `TargetY`, `LastDispatchedMs`, `DespawnX`, `DespawnY`, `LastTickMs`.

- [ ] **Step 1: Update the radius constant and add the new constants**

Change `private const float DpoPatrolRadiusMeters = 225f;` to `500f`, and add the four new constants beside it.

- [ ] **Step 2: Add the fields**

Next to `_patrolCarUnit` / `_dpoPatrolTargetY` in `NpcBrainModule.cs`, add `_dpoPatrolUnits` and `_dpoRecruitLastScanMs`.

- [ ] **Step 3: Create the DPO partial with the unit type**

Create `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs` containing only the standard usings, namespace `EvoV.AI`, `public sealed partial class NpcBrainModule`, the `DpoPatrolPhase` enum, and the `DpoPatrolUnit` class (all fields with default values, no methods). This keeps the build green before Task 4 adds behavior.

- [ ] **Step 4: Use the new blip radius**

In `NpcBrainModule.Blips.cs:59`:

```csharp
float desiredBlipRadius = useDpoPos ? DpoBlipRadiusMeters : InvestigationRadiusMeters;
```

- [ ] **Step 5: Build + full suite + commit**

```bash
dotnet build src/EvoV/EvoV.csproj -c Release
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
git add src/EvoV/AI/NpcBrainModule.cs src/EvoV/AI/NpcBrainModule.Blips.cs src/EvoV/AI/NpcBrainModule.DpoPatrol.cs
git commit -m "feat(ai): add DPO patrol constants, unit type, and 500m blip

Co-authored-by: Gemini <gemini@google.com>"
```

Expected: 0 errors, 195 tests passing.

---

### Task 4: DPO patrol units (recruit, sector patrol, teardown)

**Files:**
- Create: `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs`
- Modify: `src/EvoV/AI/NpcBrainModule.Evasion.cs:156-250` (delete old `MaintainDpoPatrol`)
- Modify: `src/EvoV/AI/NpcBrainModule.cs:352-405` (tick dispatch) and `:410-450` (`ResetRuntimeState`)
- Modify: `src/EvoV/AI/NpcBrainModule.PatrolCar.cs:478-511` (`ReleaseSpawnedPatrolUnits`)

**Interfaces:**
- Consumes: `PoliceStations.FindNearest`, `BoloPatrolPlanner.ComputeSectorPatrolWaypoint`, `BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint`, `BoloPatrolPlanner.ShouldDespawnAfterDepart`, the constants/fields/`DpoPatrolUnit` type from Task 3.
- Produces:
  - `private void MaintainDpoPatrol(long nowMs, Vector3 playerPos)`
  - `private void UpdateDpoPatrolTeardown(long nowMs)`
  - `private void ReleaseDpoPatrolUnits()`
  - `private bool TryResolveStationSpawnPos(PoliceStation station, float towardX, float towardY, out Vector3 spawnPos, out float heading)`

- [ ] **Step 1: Implement the DPO partial methods**

Extend `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs` (created in Task 3) with:

1. `MaintainDpoPatrol(long nowMs, Vector3 playerPos)`:
   - Prune dead/invalid units (`IsDpoUnitAlive`: car exists, driver+passenger alive); remove blips and drop them from the list.
   - If `nowMs - _dpoRecruitLastScanMs >= DpoRecruitScanIntervalMs` and `_dpoPatrolUnits.Count < MaxDpoPatrolUnits`: set `_dpoRecruitLastScanMs = nowMs`, call `TryRecruitDpoUnits(...)`, then `TrySpawnDpoUnitsFromStation(...)` to fill remaining slots.
   - For each `Patrolling` unit: compute the next waypoint with `ComputeSectorPatrolWaypoint(LastSeenX/Y/Z, DpoPatrolRadiusMeters, unit.SectorIndex, sectorCount: 3, unit.WaypointIndex, waypointsPerSector: 4)`; if `ShouldAdvanceDpoCarWaypoint(carX, carY, unit.TargetX, unit.TargetY, unit.LastDispatchedMs, nowMs)` then resolve the road node (`TryGetClosestVehicleNode`), increment `WaypointIndex`, store the target, and dispatch `TaskVehicleDriveToCoordLongrange(driver, car, target, DpoPatrolSpeed, PatrolCarDrivingStyle, PatrolCarParkRadius)`. Keep the siren on.
   - For each `Departing` unit: dispatch toward `DespawnX/Y` once, then release when `ShouldDespawnAfterDepart(...)` is true or after `PatrolCarBoardTimeoutMs`.
2. `TryRecruitDpoUnits`: `World.GetNearbyVehicles(new Vector3(dpo.LastSeenX, dpo.LastSeenY, dpo.LastSeenZ), DpoRecruitRadiusMeters)`; keep vehicles with a live cop driver (`IsCopPed`), `!car.IsDead`, handle `!= _patrolCarUnit?.CarHandle`, and not already in `_dpoPatrolUnits`; take the nearest free-slot count; assign `SectorIndex` from the lowest unused index in `{0,1,2}`; `IsRecruited = true`; `AttachPatrolCopBlip` for driver and passenger.
3. `TrySpawnDpoUnitsFromStation`: while `_dpoPatrolUnits.Count < MaxDpoPatrolUnits`, spawn car+cops at the nearest station (`TryResolveStationSpawnPos`) with `ConfigurePatrolCop`, `IsRecruited = false`, next unused sector. If model load is pending, return without adding so the next tick retries.
4. `IsCopPed(int handle)`: `pedType == 6 || pedType == 27 || _copRelHashes.Contains(EvoVNatives.GetPedRelationshipGroupHash(handle))`.
5. `BeginDpoDeparture(unit, nowMs)`: set despawn point 120 m from the player along the car's outward direction, `Phase = Departing`, `LastTickMs = nowMs`.
6. `ReleaseDpoPatrolUnits()`: for each unit, remove blips; if `IsRecruited` → `ClearPedTasks(driver)` + `ClearPedTasks(passenger)` only (hand back to the world); else → `SetVehicleAsNoLongerNeeded` + both `SetPedAsNoLongerNeeded`. Clear the list and reset `_dpoRecruitLastScanMs = 0`.
7. `UpdateDpoPatrolTeardown(long nowMs)`: if any unit is `Patrolling`, call `BeginDpoDeparture`; then `UpdateDpoDeparting` until all released.
8. `TryResolveStationSpawnPos(PoliceStation station, float towardX, float towardY, out Vector3 spawnPos, out float heading)`: `TryGetClosestVehicleNode` → `TryGetSafeCoordForPed` → raw station coords; heading = `Atan2(-(towardX - spawnX), towardY - spawnY)` in degrees.

- [ ] **Step 2: Delete the old `MaintainDpoPatrol`**

Remove lines 156–250 of `NpcBrainModule.Evasion.cs` (the whole old method). Nothing else in that file references it.

- [ ] **Step 3: Wire the tick and cleanup**

In `NpcBrainModule.cs` `RunNpcTick`, keep the existing `else if (_crimeEngine.ActiveDpo != null) { MaintainDpoPatrol(nowMs, playerPos); }` branch, and after the if/else chain (before the `Departing` update) add:

```csharp
if (_crimeEngine.ActiveDpo == null && _dpoPatrolUnits.Count > 0)
{
    UpdateDpoPatrolTeardown(nowMs);
}
```

In `ResetRuntimeState`, add `ReleaseDpoPatrolUnits();` beside `ReleaseSpawnedPatrolUnits();`.

In `ReleaseSpawnedPatrolUnits` (`NpcBrainModule.PatrolCar.cs`), call `ReleaseDpoPatrolUnits();` at the top.

- [ ] **Step 4: Build + full suite**

```bash
dotnet build src/EvoV/EvoV.csproj -c Release
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

Expected: 0 errors, 195 tests passing (188 + 4 + 3).

- [ ] **Step 5: Commit (folds Task 3)**

```bash
git add src/EvoV/AI/NpcBrainModule.cs src/EvoV/AI/NpcBrainModule.Blips.cs src/EvoV/AI/NpcBrainModule.Evasion.cs src/EvoV/AI/NpcBrainModule.PatrolCar.cs src/EvoV/AI/NpcBrainModule.DpoPatrol.cs
git commit -m "feat(ai): 3-car DPO sector patrol recruited from nearby police

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 5: Investigation spawn from the nearest police station

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.PatrolCar.cs:124-248` (`TryCreatePatrolCarUnit`)

**Interfaces:**
- Consumes: `PoliceStations.FindNearest`, `TryResolveStationSpawnPos` (Task 4).

- [ ] **Step 1: Replace the ring spawn with a station spawn + ring fallback**

In `TryCreatePatrolCarUnit`, after the park point is resolved:

```csharp
PoliceStation station = PoliceStations.FindNearest(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ);
bool haveStation = station != null &&
    TryResolveStationSpawnPos(station, parkX, parkY, out Vector3 spawnPos, out float spawnHeading);
bool usedFallbackRing = false;

if (!haveStation)
{
    // Existing 78 m ring logic becomes the fallback.
    double spawnAngle = 0.5 + ((_patrolSpawnAngleIndex % 4) * (Math.PI * 0.5));
    _patrolSpawnAngleIndex = (_patrolSpawnAngleIndex + 1) % 4;
    float targetX = _crimeEngine.LkpX + (float)Math.Cos(spawnAngle) * CopSpawnDistanceMeters;
    float targetY = _crimeEngine.LkpY + (float)Math.Sin(spawnAngle) * CopSpawnDistanceMeters;
    float targetZ = _crimeEngine.LkpZ;

    if (!(EvoVNatives.TryGetClosestVehicleNode(targetX, targetY, targetZ, out spawnPos) ||
          EvoVNatives.TryGetSafeCoordForPed(targetX, targetY, targetZ, out spawnPos)))
    {
        ReleasePendingPatrolModels();
        return;
    }

    spawnHeading = (float)(Math.Atan2(-(parkX - spawnPos.X), parkY - spawnPos.Y) * (180.0 / Math.PI));
    usedFallbackRing = true;
}

// The 35 m guard protects the ring fallback only; a station can legitimately be near the player.
if (usedFallbackRing && Vector3.Distance(spawnPos, playerPos) < 35f)
{
    ReleasePendingPatrolModels();
    return;
}
```

The remainder of the method (model load, `CreateVehicle`, `CreatePed`, `ConfigurePatrolCop`, `SetPedIntoVehicle`, blips, unit creation, drive task) is unchanged and uses `spawnPos` / `spawnHeading`.

- [ ] **Step 2: Build + full suite**

```bash
dotnet build src/EvoV/EvoV.csproj -c Release
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

Expected: 0 errors, 195 tests passing.

- [ ] **Step 3: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.PatrolCar.cs
git commit -m "feat(ai): dispatch investigation squad cars from the nearest police station

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 6: Whole-branch verification

**Files:** none (verification only)

- [ ] **Step 1: Full build + tests**

```bash
dotnet build src/EvoV/EvoV.csproj -c Release
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

Expected: 0 errors, 0 warnings, 195 tests passing.

- [ ] **Step 2: Confirm no file exceeds 520 lines**

```bash
find src tests -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' -exec wc -l {} + | sort -rn | awk '$1>520 && $2!="total"'
```

Expected: no output.

- [ ] **Step 3: Confirm the old DPO path is gone**

```bash
grep -rn "DpoPatrolRadiusMeters\|MaintainDpoPatrol\|_dpoPatrolUnits" src --include=*.cs
```

Expected: `DpoPatrolRadiusMeters` only in `NpcBrainModule.cs` + `NpcBrainModule.DpoPatrol.cs`; exactly one `MaintainDpoPatrol` definition (DpoPatrol.cs); `_dpoPatrolUnits` only in the DPO partial, `NpcBrainModule.cs`, and `NpcBrainModule.PatrolCar.cs` cleanup.

- [ ] **Step 4: Request a whole-branch review**

Use `superpowers:requesting-code-review` against the branch base, focusing on the five Review Focus items above.
