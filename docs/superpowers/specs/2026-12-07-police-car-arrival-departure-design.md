# Police Car Arrival & Departure for BOLO Investigation

**Date:** 2026-12-07
**Status:** Draft — awaiting approval
**Touches:** `src/EvoV/AI/NpcBrainModule.cs`, `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` (BoloPatrolPlanner), `src/EvoV/GameBridge/EvoVNatives.cs`, `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

## Intent & Why

Today, when a BOLO enters the `Investigating` phase, `MaintainBoloPatrolUnits` spawns **2 cops on foot** ~78 m from the LKP and walks them along a perimeter sweep (`TaskGoToCoordAnyMeans`). When the 45 s investigation ends without recognizing the player, the cops are simply marked `SetPedAsNoLongerNeeded` and despawn in place.

The desired behavior: the 2 cops **arrive in a police car**, **get out and patrol on foot** (sweep preserved), and — **if no signs of the suspect** — **get back in the car and drive away**. More grounded and readable than cops materializing on foot and vanishing.

## Goals

- Police car + 2 cops (driver + passenger) spawn at a vehicle node ≥78 m from LKP, **drive to a parking point near the LKP**, exit, then run the existing foot perimeter sweep.
- On investigation timeout **without recognition** ("no signs"): cops **re-board the car and drive away**, then despawn off-scene.
- On recognition → `HotPursuit`: the cops are **real police members from spawn** (D10), so if the **player is in a vehicle** they **re-board their squad car** and vanilla GTA 5 cop AI pursues; if native AI still doesn't engage, a **native drive-task fallback** (Pilihan 1, user-approved) guarantees the car chases. If the player is on foot, cops stay on foot and native AI chases on foot.
- Preserve the existing perimeter-sweep waypoint logic (`BoloPatrolPlanner.ComputePatrolWaypoint` / `ShouldAdvanceWaypoint`) unchanged during the on-foot phase.
- Keep all pure-C# planning logic unit-testable (mirrors the existing `BoloPatrolPlanner` test pattern).

## Non-Goals / Anti-Goals

- No **custom pursuit chase AI** — pursuit is vanilla GTA 5 native cop AI (cops are real police members from spawn, D10). The only scripted driving is the **Pilihan-1 fallback** (`TaskVehicleDriveToCoordLongrange` toward the player, refreshed each tick), which fires only if native AI doesn't engage the boarded unit.
- No change to witness reporting, appearance matching, wanted-level logic, or the 45 s investigation duration.
- No recruiting of ambient cops into the car unit (see Decision D1) — the car arrives with exactly 2 cops.

## Constraints

- `EvoVNatives` currently has **no vehicle-creation or vehicle-task natives** (only `GetVehicleColours` / `GetVehicleNumberPlateText`). New natives must follow the existing P/Invoke native-hash pattern.
- Exactly one shared car for the 2-cop unit; `MaxSpawnedPatrolCops` stays `2`.
- Must distinguish "investigation expired without recognition" (→ drive away) from "HotPursuit ended" (→ quiet despawn), using only signals already available.

## Approaches

- **(A) Drive from off-screen — CHOSEN.** Car + 2 cops spawn at a distant vehicle node, drive to a parking point near LKP, exit → sweep → re-board → drive to a despawn point → mark no-longer-needed. Matches "naik/pergi naik mobil polisi" literally; needs driving + arrival detection.
- **(B) Spawn at scene — rejected.** Car spawns at LKP with cops already inside, they just exit/sweep/re-enter/drive-off. Simpler but the arrival is not visible/dramatic and undercuts the requested feel.

## How (decisions)

- **D1 — Drop ambient cop recruitment for this flow.** The car is a self-contained 2-cop unit (driver + passenger). The `_recruitedAmbientCopHandles` path is removed from `MaintainBoloPatrolUnits`. *(My call; reversible if you object.)*
- **D2 — Single car unit state machine.** Introduce `PatrolCarPhase { Approaching, SweepingOnFoot, Departing }` and a car-unit tracker holding `CarHandle`, `DriverHandle`, `PassengerHandle`, `ParkX/Y/Z`, `DespawnX/Y/Z`, phase, and timestamps. Per-cop `PatrolUnitTracker` (waypoints) is retained **only for the SweepingOnFoot phase**.
- **D3 — Boarding.** On spawn, place both cops into the car with `SetPedIntoVehicle` (driver seat `-1`, passenger seat `0`) — instant, no walk-up. On departure, use `TaskEnterVehicle` so cops visibly walk back and board.
- **D4 — Arrival/departure detection.** Pure-C# helpers in `BoloPatrolPlanner`: `ShouldArriveAtScene(carPos, park, lastMs, nowMs)` and `ShouldDespawnAfterDepart(carPos, despawn, departedMs, nowMs)` — distance ≤ radius **or** stall-timeout, same shape as the existing `ShouldAdvanceWaypoint`. Both board checks use `IsPedInVehicle`.
- **D5 — Triggering the drive-away vs quiet release.** Capture `_preTickBoloPhase = _crimeEngine.CurrentBoloPhase` at the top of `RunNpcTick` (before `_crimeEngine.Update`). When `boloResult.ShouldClearEvoVSearchUnits`:
  - `_preTickBoloPhase == Investigating` **and** car unit is `SweepingOnFoot` → transition to `Departing` (drive away). This is exactly the "no signs" timeout.
  - otherwise (was `HotPursuit`, or unit not sweepable) → existing quiet `ReleaseSpawnedPatrolUnits` (mark car + cops no-longer-needed; no driving). The car is kept through `HotPursuit` and only released when it ends.
  Zero change to the engine.
- **D9 — HotPursuit hand-off to native pursuit (with Pilihan-1 fallback).** Add an `else if (_crimeEngine.CurrentBoloPhase == BoloPhase.HotPursuit)` branch in `RunNpcTick` (after the `Investigating` branch) calling a new `MaintainBoloPursuitUnits(nowMs, playerPed)`:
  - If the car unit exists **and** `playerPed.IsInVehicle()` (already used in the module) **and** cops are not yet boarded → `TaskEnterVehicle` both cops back into the squad car (driver seat `-1`, passenger seat `0`).
  - Once both report `IsPedInVehicle`: because the cops are **real police members from spawn** (D10), vanilla GTA 5 cop AI engages them in the pursuit automatically. Ensure the Bundle 1+2 realism config is active (driver aggressiveness/ability, drive-by, combat attributes, accuracy).
  - **Fallback (Pilihan 1, user-approved):** if, after a short grace (~2-3 s) post-boarding, the car is not closing on the player, invoke a **native drive-task loop** — `TaskVehicleDriveToCoordLongrange(driver, car, playerPos, speed, drivingStyle, targetRadius)` refreshed each tick while `HotPursuit` + player in vehicle — so the car reliably pursues. Native-based but a scripted chase loop; activates only when native AI doesn't engage.
  - If the player is **on foot**: cops stay on foot; native AI chases on foot (fallback `TaskCombatPed` if they don't engage).
  - No driving is scripted by us **except** the Pilihan-1 fallback above.
- **D6 — Siren.** `SetVehicleSirenOn` ON during `Approaching` and `Departing`; OFF while `SweepingOnFoot` (parked, lights off so the sweep is the focus).
- **D7 — Car model.** `GetHashKey("police")` (standard LSPD squad car), requested/loaded via the same `RequestModel`/`HasModelLoaded`/`SetModelAsNoLongerNeeded` pattern + a `_pendingCopCarModel` flag, exactly like `_copModelHash`.
- **D8 — Parking & despawn points.** Parking point = `TryGetClosestVehicleNode` near LKP (fallback `TryGetSafeCoordForPed`), chosen once when the unit is created. Despawn point = a vehicle node ≥120 m from the player; after the car reaches it (or a stall timeout), mark car + both cops no-longer-needed.
- **D10 — Real cops from spawn (user request).** At spawn time (`MaintainBoloPatrolUnits` cop creation), beyond the existing `SetPedAsCop(true)` + cop model + weapon + blip, also assign the **police relationship-group hash** via new native `SetPedRelationshipGroupHash(handle, policeGroupHash)` so the spawned cops are true members of the police faction from the start — native cop AI treats them as real cops throughout (investigation, sweep, pursuit). `policeGroupHash` = `GetHashKey("COP")` (or the primary entry already loaded in `_copRelHashes`; builder confirms the right group). The Bundle 1+2 realism config (driver ability/aggressiveness, drive-by, combat attributes, accuracy, mission-entity persistence) is also applied at spawn so the unit is competent and persistent from the moment it appears. This is the primary mechanism that makes the D9 pursuit hand-off mostly automatic.

### New EvoVNatives (P/Invoke, native-hash pattern)

**Vehicle (8):** `CreateVehicle`, `SetPedIntoVehicle`, `TaskEnterVehicle`, `TaskLeaveVehicle`, `TaskVehicleDriveToCoordLongrange`, `IsPedInVehicle`, `SetVehicleSirenOn`, `SetVehicleAsNoLongerNeeded`.

**Real-cop config + pursuit realism, Bundle 1+2 + D10 (10):** `SetPedRelationshipGroupHash` (D10, real cop from spawn), `SetEntityAsMissionEntity` (persist car+cops through pursuit — no mid-chase despawn), `SetDriverAggressiveness` + `SetDriverAbility` (competent/aggressive driver), `SetPedCanDriveby` (passenger shoots from window), `SetPedCombatAttributes` + `SetPedCombatMovement` + `SetPedCombatRange` (smart combat: use vehicle, advance, don't flee), `SetPedAccuracy` + `SetPedFiringPattern` (balanced, non-instakill shooting).

**Total: 18 new natives.**

Already present (reused, no addition): `TaskGoToCoordAnyMeans`, `TaskCombatPed` (D9 on-foot fallback), `ClearPedTasksImmediately` (D9 hand-off), `RequestModel`/`HasModelLoaded`/`SetModelAsNoLongerNeeded`, `SetPedAsCop`, `GiveWeaponToPed`, `AddBlipForEntity`/`SetBlipSprite`/`SetBlipColour`/`RemoveBlip`. Player-in-vehicle detection uses SHVDN `playerPed.IsInVehicle()` (already used in the module).

### New pure-C# planning (tested)

`PatrolCarPhase` enum; `BoloPatrolPlanner.ShouldArriveAtScene(...)`; `BoloPatrolPlanner.ShouldDespawnAfterDepart(...)`; `BoloPatrolPlanner.ShouldDespawnPoint(...)` offset helper if needed.

## What's left to the builder

- Exact native hashes + signatures for the 8 new natives (verify against current SHVDN/native DB).
- Tuning: arrival radius (~8 m), stall timeouts (approach ~10 s, depart ~12 s), parking offset distance from LKP (~15 m), despawn distance (≥120 m from player).
- Cleanup safety: if the car is destroyed or a cop dies mid-flow, fall back to quiet release of survivors (extend the existing dead-handle cleanup loop).
- Build + run existing test suite; add the new planner tests.

## Testing

- Unit tests (pure C#, in `WitnessAndBoloTests.cs`): `ShouldArriveAtScene` advances on arrival-or-stall; `ShouldDespawnAfterDepart` advances on reach-or-stall; phase enum values stable. Mirror the existing `BoloPatrolPlanner_GeneratesDistinctPerimeterWaypoints_AndAdvancesOnArrivalOrStall` test.
- NpcBrainModule native interactions stay untested by unit tests (they touch the game), consistent with the current split between pure engine/planner tests and the module.

## Builder-check resolutions (settled as design calls)

- **[Q6] Tighten D5 drive-away to the timeout case only.** Add an `InvestigationExpired` signal to `BoloTickResult`, set only on the investigation-timeout path (engine `CrimeWitnessAndBoloEngine.cs` ~line 250), NOT on the `!enableWanted` disable path (~line 196). D5's dramatic `Departing` drive-away is gated on `_preTickBoloPhase == Investigating && carUnit == SweepingOnFoot && boloResult.InvestigationExpired`; otherwise (wanted disabled mid-investigation, or HotPursuit end) → quiet `ReleaseSpawnedPatrolUnits`. Fixes the drive-away firing when the player toggles wanted off.
- **[Q2 — RESOLVED: user chose Pilihan 1 + real cops from spawn] Pursuit hand-off (D9).** Builder flagged that vanilla cop AI may not reliably engage script-created `SetPedAsCop` cops in the car. Resolution: cops are made **real police members at spawn** via `SetPedRelationshipGroupHash` (new decision D10) — primary mechanism, fully native. If that's still insufficient in-game, the **user-approved Pilihan-1 fallback** activates a native drive-task loop (`TaskVehicleDriveToCoordLongrange` toward the player, refreshed per tick) so the car reliably pursues. The earlier strict "no scripted driving" non-goal is relaxed to allow this one fallback. `TaskCombatPed` retained only for the on-foot engagement fallback.
