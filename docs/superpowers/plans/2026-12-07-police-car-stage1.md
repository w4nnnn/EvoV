# Police Car Arrival/Departure + Pursuit Realism Implementation Plan (Stage 1)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the 2-cop foot patrol during BOLO `Investigating` with a police-car unit that drives in, parks, sweeps on foot, and — on investigation timeout — drives away; and make the spawned cops real police members that pursue by car during `HotPursuit` (native AI, with a native drive-task fallback).

**Architecture:** A new per-unit state machine (`PatrolCarPhase: Approaching → SweepingOnFoot → Departing`) lives in `NpcBrainModule`; pure-C# arrival/depart detection helpers and the `InvestigationExpired` signal live in the engine/planner (unit-tested). 18 new `EvoVNatives` wrappers (Gen9 hashes) provide vehicle + real-cop/realism primitives. Cops are configured as real police members at spawn (relationship-group + realism config).

**Tech Stack:** C# / .NET 10, GTA V Enhanced (Gen9) via ScriptHookVDotNet (SHVDN), xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-07-police-car-arrival-departure-design.md` (read it — the plan argues from it).

## Global Constraints

- **Gen9 natives:** every new `EvoVNatives` wrapper uses a native hash verified against `natives_gen9.json` / SHVDNE (the existing convention, see `EvoVNatives.cs` class doc comment). Legacy GTA V hashes are wrong here.
- **Test boundary:** `tests/EvoV.Tests/EvoV.Tests.csproj` compiles ONLY pure-C# files via `<Compile Include>` links — it includes `CrimeWitnessAndBoloEngine.cs` and `WitnessAndBoloModels.cs`, but NOT `NpcBrainModule.cs` or `EvoVNatives.cs`. Pure-C# changes are TDD via `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`; native/module changes are verified by `dotnet build src/EvoV/EvoV.csproj` + manual in-game.
- `MaxSpawnedPatrolCops` stays `2`; exactly one shared car per BOLO.
- `CopGroupNames = { "COP", "ARMY" }` (NpcBrainModule.cs:30) — the police relationship group hash is `EvoVNatives.GetHashKey("COP")`.
- EvoVNatives wrapper pattern: `private const ulong HashX = 0x…UL;` then `public static … M(int handle, …) { if (handle == 0) return; Function.Call((Hash)HashX, args); }`.
- TDD: every pure-C# change gets a failing test first, then minimal code, then green, then commit.

## Review Focus

Input classes / failure modes the spec implies but no unit test exercises — each pinned to a manual-verify step in the owning task:

1. **Car destroyed or cop killed mid-flow** → unit must fall back to quiet release, not hang. → Task 6 manual-verify.
2. **LKP refresh mid-investigation (new witness report)** → car/patrol must re-center to the new LKP, not freeze at the old one. → Task 5 manual-verify (the existing `lkpMoved` reset must apply to the car unit).
3. **`HotPursuit` triggers before the car has parked (unit still `Approaching`)** → `MaintainBoloPursuitUnits` must no-op gracefully (no boarding a moving car). → Task 7 manual-verify.
4. **Native cop AI doesn't engage the boarded real-cop unit** → Pilihan-1 fallback drive-task loop must activate so pursuit isn't silent. → Task 7 manual-verify.
5. **`InvestigationExpired` fires while the car is still `Approaching`** (hasn't parked) → must NOT `Depart`; quiet-release instead (D5 requires `SweepingOnFoot`). → Task 6 manual-verify.

---

## Task 1: Pure-C# arrival & depart detection helpers

**Files:**
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` (append to `BoloPatrolPlanner`)
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Produces: `BoloPatrolPlanner.SceneArrivalRadiusMeters` (`8f`), `BoloPatrolPlanner.ApproachStallMs` (`10000L`), `BoloPatrolPlanner.DepartDespawnRadiusMeters` (`8f`), `BoloPatrolPlanner.DepartStallMs` (`12000L`); `public static bool ShouldArriveAtScene(float carX, float carY, float parkX, float parkY, long lastDispatchedMs, long nowMs)`; `public static bool ShouldDespawnAfterDepart(float carX, float carY, float despawnX, float despawnY, long departedMs, long nowMs)`. Shape mirrors the existing `ShouldAdvanceWaypoint` (distance ≤ radius **or** stall-timeout).

- [ ] **Step 1: Write the failing test**

```csharp
[Fact]
public void BoloPatrolPlanner_ArrivesAtScene_OnArrivalOrStall_AndDespawnsAfterDepart()
{
    // Arrived: within radius -> true
    Assert.True(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 5f, 0f, lastDispatchedMs: 1000, nowMs: 2000));
    // Far + not stalled -> false
    Assert.False(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 50f, 0f, lastDispatchedMs: 1000, nowMs: 2000));
    // Far + stalled (>= ApproachStallMs) -> true
    Assert.True(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 50f, 0f, lastDispatchedMs: 1000, nowMs: 11001));
    // lastDispatchedMs <= 0 -> true (dispatch immediately)
    Assert.True(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 50f, 0f, lastDispatchedMs: 0, nowMs: 500));

    // Despawn: reached despawn -> true
    Assert.True(BoloPatrolPlanner.ShouldDespawnAfterDepart(0f, 0f, 5f, 0f, departedMs: 1000, nowMs: 2000));
    // Far + not stalled -> false
    Assert.False(BoloPatrolPlanner.ShouldDespawnAfterDepart(0f, 0f, 200f, 0f, departedMs: 1000, nowMs: 5000));
    // Far + stalled (>= DepartStallMs) -> true
    Assert.True(BoloPatrolPlanner.ShouldDespawnAfterDepart(0f, 0f, 200f, 0f, departedMs: 1000, nowMs: 13001));
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "BoloPatrolPlanner_ArrivesAtScene"`
Expected: FAIL — `ShouldArriveAtScene` / `ShouldDespawnAfterDepart` not defined.

- [ ] **Step 3: Implement the two helpers + 4 constants in `BoloPatrolPlanner`**

Same distance-or-stall logic as `ShouldAdvanceWaypoint` (lines ~484-498): `if (lastDispatchedMs <= 0 || now-last >= stallMs) return true;` then `dx*dx+dy*dy <= radius*radius`.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "BoloPatrolPlanner_ArrivesAtScene"`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/CrimeWitnessAndBoloEngine.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.cs
git commit -m "feat(ai): add BoloPatrolPlanner car arrival/depart detection helpers"
```

---

## Task 2: `InvestigationExpired` signal (timeout-only)

**Files:**
- Modify: `src/EvoV/AI/WitnessAndBoloModels.cs` (`BoloTickResult`, ~line 144)
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` (`Update`, ~line 149-280)
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Consumes: existing `BoloTickResult` constructor + the engine's `clearUnits` timeout branch (~line 246-251) and `!enableWanted` branch (~line 196-203).
- Produces: `BoloTickResult.InvestigationExpired` (`bool`, get-only) + a new constructor param `investigationExpired` inserted before `status`; engine sets it `true` ONLY on the investigation-timeout branch.

- [ ] **Step 1: Write the failing test**

```csharp
[Fact]
public void InvestigationExpired_TrueOnlyOnTimeout_NotOnWantedDisableOrPursuitEnd()
{
    var engine = new CrimeWitnessAndBoloEngine();
    // Drive into Investigating via a witness report (reuse the setup pattern from
    // WitnessGraceWindow_CompletesToInvestigating_OrCancelsOnIntimidateEscapeOrDeath).
    engine.ReportCrime(nowMs: 1000, /* witness + foot appearance, enableWanted:true */ …);
    // tick past the witness grace window so phase == Investigating
    var investigating = engine.Update(/* nowMs so Investigating, enableWanted:true */ …);
    Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);

    // Advance past 45s -> timeout
    var timedOut = engine.Update(/* nowMs = +46s, enableWanted:true, no cop recognizes */ …);
    Assert.True(timedOut.ShouldClearEvoVSearchUnits);
    Assert.True(timedOut.InvestigationExpired);   // timeout -> expired

    // New engine: disable wanted mid-investigation -> clear but NOT expired
    var engine2 = new CrimeWitnessAndBoloEngine();
    engine2.ReportCrime(/* … enableWanted:true */ …);
    engine2.Update(/* -> Investigating */ …);
    var disabled = engine2.Update(/* nowMs small, enableWanted:false */ …);
    Assert.True(disabled.ShouldClearEvoVSearchUnits);
    Assert.False(disabled.InvestigationExpired);  // wanted-disable -> not expired
}
```
(Fill the `…` from the existing test helpers `MakeFootAppearance` + the `ReportCrime`/`Update` call shape used in `WitnessGraceWindow_…` and `Investigating_PausesDuringCreatorOpen_…`.)

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "InvestigationExpired_TrueOnlyOnTimeout"`
Expected: FAIL — `InvestigationExpired` not defined.

- [ ] **Step 3: Implement**

- `WitnessAndBoloModels.cs`: add `bool investigationExpired` param to `BoloTickResult` ctor (before `WitnessStatusSnapshot status`), store to `InvestigationExpired { get; }`.
- `CrimeWitnessAndBoloEngine.cs Update`: add `bool investigationExpired = false;` near `clearUnits` (line ~169); set `investigationExpired = true;` on the timeout branch only (line ~248-250, where `_investigationRemainingMs <= 0`); leave the `!enableWanted` branch (~196-203) and HotPursuit-end branch (~265-270) with it `false`; pass `investigationExpired` into the `new BoloTickResult(...)` call (line ~280).

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "InvestigationExpired_TrueOnlyOnTimeout"`
Expected: PASS. (Also run the full suite to confirm no other `BoloTickResult` ctor call broke.)
Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: all PASS.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/WitnessAndBoloModels.cs src/EvoV/AI/CrimeWitnessAndBoloEngine.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.cs
git commit -m "feat(ai): add InvestigationExpired signal (timeout-only) to BoloTickResult"
```

---

## Task 3: Vehicle natives (8) in EvoVNatives

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs`

**Interfaces:**
- Produces (all `public static`, Gen9 hashes verified against `natives_gen9.json`/SHVDNE; guard `if (handle == 0) return;` on ped/vehicle-handle args):
  - `int CreateVehicle(uint modelHash, float x, float y, float z, float heading, bool isNetwork, bool netMissionEntity)` → vehicle handle
  - `void SetPedIntoVehicle(int pedHandle, int vehicleHandle, int seatIndex)`
  - `void TaskEnterVehicle(int pedHandle, int vehicleHandle, int timeout, int seat, float speed, int enterFlag)`
  - `void TaskLeaveVehicle(int pedHandle, int vehicleHandle, int leaveFlag)`
  - `void TaskVehicleDriveToCoordLongrange(int driverHandle, int vehicleHandle, float x, float y, float z, float speed, int drivingStyle, float targetRadius)`
  - `bool IsPedInVehicle(int pedHandle, int vehicleHandle, bool atGetIn)`
  - `void SetVehicleSirenOn(int vehicleHandle, bool toggle)`
  - `void SetVehicleAsNoLongerNeeded(int vehicleHandle)`

- [ ] **Step 1: Add the 8 hash consts + wrapper methods**

Follow the existing pattern (`HashXxx = 0x…UL` const among the others; method body `Function.Call((Hash)HashXxx, args)`). For each, look up the Gen9 native hash by name (CREATE_VEHICLE, SET_PED_INTO_VEHICLE, TASK_ENTER_VEHICLE, TASK_LEAVE_VEHICLE, TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, IS_PED_IN_VEHICLE, SET_VEHICLE_SIREN_ON, SET_VEHICLE_AS_NO_LONGER_NEEDED). Seat convention: driver `-1`, passenger `0`.

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build src/EvoV/EvoV.csproj`
Expected: BUILD SUCCESS (no compile errors; SHVDN reference resolves).

- [ ] **Step 3: Commit**

```bash
git add src/EvoV/GameBridge/EvoVNatives.cs
git commit -m "feat(bridge): add 8 vehicle native wrappers (Gen9)"
```

---

## Task 4: Real-cop + pursuit-realism natives (10) in EvoVNatives

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs`

**Interfaces:**
- Produces (Gen9 hashes verified):
  - `void SetPedRelationshipGroupHash(int pedHandle, uint groupHash)` (D10)
  - `void SetEntityAsMissionEntity(int entityHandle, bool p1, bool p2)` (persistence)
  - `void SetDriverAggressiveness(int driverHandle, float aggressiveness)` (0.0–1.0)
  - `void SetDriverAbility(int driverHandle, float ability)` (0.0–1.0)
  - `void SetPedCanDriveby(int pedHandle, bool toggle)`
  - `void SetPedCombatAttributes(int pedHandle, int attributeIndex, bool toggle)`
  - `void SetPedCombatMovement(int pedHandle, int combatMovement)` (0=stationary,1=advance,2=retreat)
  - `void SetPedCombatRange(int pedHandle, int combatRange)` (0=close,1=medium,2=far)
  - `void SetPedAccuracy(int pedHandle, int accuracy)` (0–100)
  - `void SetPedFiringPattern(int pedHandle, uint patternHash)`

- [ ] **Step 1: Add the 10 hash consts + wrapper methods**

Same pattern as Task 3. Look up Gen9 hashes by name. (Combat-attribute indices for "use vehicle / always-fight / can-charge" come from SHVDN's `CombatAttributeFlags` — verify there; the plan states intent, the builder picks the verified indices.)

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build src/EvoV/EvoV.csproj`
Expected: BUILD SUCCESS.

- [ ] **Step 3: Commit**

```bash
git add src/EvoV/GameBridge/EvoVNatives.cs
git commit -m "feat(bridge): add 10 real-cop/pursuit-realism native wrappers (Gen9)"
```

---

## Task 5: Car-unit state machine — Approaching → SweepingOnFoot (+ D1, D6, D8, D10)

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs` (`MaintainBoloPatrolUnits` ~line 659; spawn block ~722-762; fields ~62-100; `OnSandboxEnter` hash init ~1160-1180)
- Modify: `src/EvoV/AI/WitnessAndBoloModels.cs` (add `PatrolCarPhase { Approaching, SweepingOnFoot, Departing }` enum)

**Interfaces:**
- Consumes: Task 1 (`ShouldArriveAtScene`), Task 3 (vehicle natives), Task 4 (realism natives), existing `BoloPatrolPlanner.ComputePatrolWaypoint`/`ShouldAdvanceWaypoint`, existing `_copModelHash = GetHashKey("s_m_y_cop_01")`, `CopGroupNames`/"COP".
- Produces: a `PatrolCarUnit` tracker (fields: `CarHandle`, `DriverHandle`, `PassengerHandle`, `Phase`, `ParkX/Y/Z`, `DespawnX/Y/Z`, `LastTickMs`) maintained by the rewritten `MaintainBoloPatrolUnits`; a new `_copCarModelHash` (`GetHashKey("police")`) + `_pendingCopCarModel` flag; `_patrolCarUnit` field. D1: the `_recruitedAmbientCopHandles` recruitment block (~698-720) is removed.

- [ ] **Step 1: Add `PatrolCarPhase` enum to `WitnessAndBoloModels.cs`**

`public enum PatrolCarPhase { Approaching, SweepingOnFoot, Departing }` (place near the other AI enums).

- [ ] **Step 2: Add the car-unit tracker + fields to `NpcBrainModule`**

Add a private `PatrolCarUnit` class (fields above) + `private PatrolCarUnit _patrolCarUnit;` + `private uint _copCarModelHash;` + `private bool _pendingCopCarModel;`. In `OnSandboxEnter` hash init, also `_copCarModelHash = EvoVNatives.GetHashKey("police");`.

- [ ] **Step 3: Rewrite `MaintainBoloPatrolUnits` for the car flow**

Behavior (Spec D2/D3/D6/D7/D8/D10):
- **Dead-handle cleanup** (existing ~661-682): extend to also remove the car unit if `CarHandle` dead → drop car + both cops (quiet release).
- **No ambient recruitment** (D1): remove the `_recruitedAmbientCopHandles` block.
- **Create unit once** when `Investigating` and no `_patrolCarUnit`:
  - Pick spawn point: vehicle node ≥ `CopSpawnDistanceMeters` (78 m) from LKP, ≥35 m from player (existing `TryGetClosestVehicleNode`/`TryGetSafeCoordForPed`).
  - Pick parking point: `TryGetClosestVehicleNode` near LKP (radius ~15 m) once, store as `ParkX/Y/Z`.
  - Request + load `_copCarModelHash` (`RequestModel`/`HasModelLoaded`, with `_pendingCopCarModel`), then `CreateVehicle`. Request + load cop model as today.
  - Create 2 cop peds (`CreatePed(6, _copModelHash, …)`), `SetPedAsCop(true)`, `GiveWeaponToPed` pistol, then **D10**: `SetPedRelationshipGroupHash(handle, GetHashKey("COP"))`, `SetEntityAsMissionEntity` (car + both cops), and realism config (`SetDriverAggressiveness`/`SetDriverAbility` on the driver ~1.0, `SetPedCanDriveby(passenger,true)`, combat attributes/movement=advance/range=medium, `SetPedAccuracy` ~50, `SetPedFiringPattern` burst).
  - `SetPedIntoVehicle(driver, car, -1)` + `SetPedIntoVehicle(passenger, car, 0)`.
  - `SetVehicleSirenOn(car, true)` (D6, Approaching). `AttachPatrolCopBlip` on both cops (+ optionally the car).
  - `TaskVehicleDriveToCoordLongrange(driver, car, ParkX, ParkY, ParkZ, speed, drivingStyle, targetRadius)`; `Phase = Approaching`.
- **Approaching → SweepingOnFoot**: when `ShouldArriveAtScene(car.X, car.Y, ParkX, ParkY, LastTickMs, nowMs)` → `TaskLeaveVehicle` both cops, `SetVehicleSirenOn(car, false)`, `Phase = SweepingOnFoot`, init per-cop `PatrolUnitTracker` (UnitIndex 0/1, WaypointIndex -1) for the existing foot sweep.
- **SweepingOnFoot**: run the existing perimeter sweep (`ComputePatrolWaypoint` + `TaskGoToCoordAnyMeans`) per cop (the loop at ~765-811, unchanged logic).
- **lkpMoved** (existing ~684-696): on LKP change, reset the car unit (re-park) — re-center parking to the new LKP and re-`Approaching` (do not strand cops at the old LKP). (Review Focus #2.)

- [ ] **Step 4: Build to verify it compiles**

Run: `dotnet build src/EvoV/EvoV.csproj`
Expected: BUILD SUCCESS.

- [ ] **Step 5: Manual in-game verify**

Checklist: trigger a BOLO investigation (commit a witnessed crime, let the witness grace window complete) and confirm: (a) a police car spawns ~78 m away and drives to the LKP with siren; (b) both cops exit and walk the perimeter; (c) cops are real police members (relationship-group) — verify by getting a wanted level nearby and seeing them react; (d) re-triggering with a new witness refresh moves the patrol to the new LKP. Also confirm no ambient cops are recruited.

- [ ] **Step 6: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.cs src/EvoV/AI/WitnessAndBoloModels.cs
git commit -m "feat(ai): police car arrives, parks, sweeps on foot (real-cop unit, D1/D6/D7/D8/D10)"
```

---

## Task 6: Departing transition (D5/Q6) + cleanup safety

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs` (`RunNpcTick` ~279-286; `ReleaseSpawnedPatrolUnits` ~877-901)

**Interfaces:**
- Consumes: Task 2 (`boloResult.InvestigationExpired`), Task 1 (`ShouldDespawnAfterDepart`), Task 5 (`_patrolCarUnit`, `PatrolCarPhase`), Task 3 (`TaskEnterVehicle`, `TaskVehicleDriveToCoordLongrange`, `SetVehicleAsNoLongerNeeded`). Also `_preTickBoloPhase` captured at the top of `RunNpcTick` (before `_crimeEngine.Update`).
- Produces: `_preTickBoloPhase` field; the Departing branch in the clear-units handling.

- [ ] **Step 1: Capture `_preTickBoloPhase`**

At the top of `RunNpcTick` (before `_crimeEngine.Update`), set `_preTickBoloPhase = _crimeEngine.CurrentBoloPhase;`.

- [ ] **Step 2: Wire the D5 clear-units branch**

In `RunNpcTick` where `boloResult.ShouldClearEvoVSearchUnits` (line ~279), replace the unconditional `ReleaseSpawnedPatrolUnits()` with:
- If `_preTickBoloPhase == Investigating && _patrolCarUnit != null && _patrolCarUnit.Phase == SweepingOnFoot && boloResult.InvestigationExpired` → transition the unit to `Departing`: `TaskEnterVehicle` both cops (driver `-1`, passenger `0`); set `DespawnX/Y/Z` to a vehicle node ≥120 m from the player; mark `Phase = Departing`, `LastTickMs = nowMs`. Do NOT release yet.
- Else → existing quiet `ReleaseSpawnedPatrolUnits()` (also handles Review Focus #5: expired-while-Approaching → quiet release).

- [ ] **Step 3: Drive the Departing phase in `MaintainBoloPatrolUnits`**

When `_patrolCarUnit.Phase == Departing`: once both `IsPedInVehicle(car)` → `SetVehicleSirenOn(car, true)`, `TaskVehicleDriveToCoordLongrange(driver, car, DespawnX/Y/Z, …)`, `LastTickMs = nowMs`. When `ShouldDespawnAfterDepart(car.X, car.Y, DespawnX/Y/Z, LastTickMs, nowMs)` → `ReleaseSpawnedPatrolUnits()` (extended to also `SetVehicleAsNoLongerNeeded(car)` + `SetPedAsNoLongerNeeded` both cops + clear `_patrolCarUnit`). Survivors of a destroyed car/dead cop (Review Focus #1) also route here via the dead-handle cleanup.

- [ ] **Step 4: Build to verify it compiles**

Run: `dotnet build src/EvoV/EvoV.csproj`
Expected: BUILD SUCCESS.

- [ ] **Step 5: Manual in-game verify**

Checklist: (a) trigger BOLO, let 45 s investigation timeout without recognition → cops walk back to the car, board, siren on, drive off, despawn off-scene; (b) toggle wanted OFF mid-investigation → quiet immediate release (no drive-away); (c) end a `HotPursuit` (let wanted fade) → quiet release; (d) destroy the police car mid-investigation → survivors quietly released, no hang.

- [ ] **Step 6: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.cs
git commit -m "feat(ai): cops drive away on investigation timeout (D5/Q6) + cleanup safety"
```

---

## Task 7: HotPursuit hand-off — re-board & native pursuit + Pilihan-1 fallback (D9)

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs` (`RunNpcTick` dispatch ~283-286; new `MaintainBoloPursuitUnits`)

**Interfaces:**
- Consumes: Task 3 (`TaskEnterVehicle`, `IsPedInVehicle`, `TaskVehicleDriveToCoordLongrange`), Task 4 (realism config — already applied at spawn), `playerPed.IsInVehicle()` (already used ~line 358), existing `TaskCombatPed`. `_patrolCarUnit` + `PatrolCarPhase` from Task 5.
- Produces: `MaintainBoloPursuitUnits(long nowMs, Ped playerPed)`; the new `else if (HotPursuit)` dispatch branch.

- [ ] **Step 1: Add the `else if (HotPursuit)` branch**

In `RunNpcTick`, after `else if (_crimeEngine.CurrentBoloPhase == BoloPhase.Investigating) MaintainBoloPatrolUnits(...)`, add `else if (_crimeEngine.CurrentBoloPhase == BoloPhase.HotPursuit) MaintainBoloPursuitUnits(nowMs, playerPed);`.

- [ ] **Step 2: Implement `MaintainBoloPursuitUnits`**

Behavior (Spec D9):
- If `_patrolCarUnit == null` or `Phase != SweepingOnFoot` → return (Review Focus #3: no boarding a moving/nonexistent car).
- If `playerPed.IsInVehicle()` and not both boarded → `TaskEnterVehicle` both cops (driver `-1`, passenger `0`); track a `_pursuitBoardedMs` (set when both `IsPedInVehicle` becomes true).
- Once both boarded: native AI engages (cops are real police members from spawn). Track car↔player distance each tick.
- **Pilihan-1 fallback** (Review Focus #4): if `nowMs - _pursuitBoardedMs >= 2500` AND the car-player distance is not decreasing over the last ~2 s → start the drive-task loop: each tick `TaskVehicleDriveToCoordLongrange(driver, car, playerPed.Position.X/Y/Z, speed, drivingStyle, targetRadius)` until `HotPursuit` ends or player leaves vehicle.
- If player on foot → leave cops on foot; if they don't engage within a grace, `TaskCombatPed(handle, playerPed.Handle)` (existing fallback).

- [ ] **Step 3: Build to verify it compiles**

Run: `dotnet build src/EvoV/EvoV.csproj`
Expected: BUILD SUCCESS.

- [ ] **Step 4: Manual in-game verify**

Checklist: trigger a BOLO, get recognized (`HotPursuit`) while in a vehicle → cops board the squad car and pursue; if native AI engages, no drive-task loop needed (verify they actually chase); if they sit parked, confirm the fallback kicks in ~2.5 s later and the car drives toward the player; get recognized while on foot → cops chase on foot. Confirm the car is NOT despawned during `HotPursuit`.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.cs
git commit -m "feat(ai): HotPursuit car pursuit hand-off with native drive-task fallback (D9)"
```

---

## Self-Review notes

- **Spec coverage:** A→Approaching (Task 5), SweepingOnFoot (Task 5), Departing (Task 6); D1 drop ambient (Task 5); D2 state machine (Task 5); D3 boarding (Task 5 spawn + Task 6 depart); D4 detection (Task 1); D5/Q6 drive-away vs quiet (Task 6); D6 siren (Task 5/6); D7 car model (Task 5); D8 park/despawn points (Task 5/6); D9 pursuit (Task 7); D10 real cops from spawn (Task 5); Bundle 1+2 realism (Task 4 natives + Task 5 apply). All covered.
- **Type consistency:** `PatrolCarPhase` (WitnessAndBoloModels) used in NpcBrainModule; `ShouldArriveAtScene`/`ShouldDespawnAfterDepart` (BoloPatrolPlanner) consumed by Tasks 5/6; `InvestigationExpired` (BoloTickResult) consumed by Task 6. Names match across tasks.
- **Review Focus:** all 5 items pinned to manual-verify steps in Tasks 5/6/7 (no unit test possible for module/native behavior — consistent with the test boundary).
- **Plan 2 (Stage 2)** will be written after Stage 1 lands, since it consumes Stage 1's concrete `_patrolCarUnit`/`PatrolCarPhase`/native interfaces.
