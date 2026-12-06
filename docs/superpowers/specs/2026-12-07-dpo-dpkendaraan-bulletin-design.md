# DPO / DPKendaraan Bulletin — Lost-Pursuit Search & Persistent Wanted Record

**Date:** 2026-12-07
**Status:** Draft — awaiting builder check, then approval
**Depends on:** `2026-12-07-police-car-arrival-departure-design.md` (Stage 1: police car + pursuit realism). Reuses the 2-cop car unit and its natives.
**Touches:** `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`, `src/EvoV/AI/WitnessAndBoloModels.cs`, `src/EvoV/AI/NpcBrainModule.cs`, `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

## Intent & Why

When a BOLO `HotPursuit` is lost because the player breaks line of sight (enters an alley / leaves no trace), cops today just let the vanilla wanted fade and the EvoV search units are quietly despawned — the suspect is forgotten immediately. The desired behavior: police first **search the area** where the player was last seen; if that fails, designate a **persistent DPO (Daftar Pencarian Orang) / DPKendaraan (wanted vehicle)** record with a **map indicator**, and keep that record on file so the suspect can be re-identified later — by a cop sighting, or by a rare NPC witness report whose BOLO matches the record.

## Goals

- On `HotPursuit` lost (vanilla wanted decays to 0, cops lose LOS): transition to a **`Searching`** phase that sweeps the player's **last-seen position** (not the original crime LKP), using the Stage-1 car unit (2 cops, 1 car) + foot sweep.
- If the search finds the player → back to `HotPursuit`.
- If the search times out without finding the player → activate a **DPO/DPKendaraan bulletin**:
  - **5-minute real-time active window**: a radius blip on the map at the last-seen position + the 2-cop car **patrols the area** (driving patrol of the radius).
  - **After 5 minutes**: blip + car patrol stand down, but the **DPO/DPK record persists** (option (a): persistent until resolved).
- **Re-trigger** to `HotPursuit` from the persistent record via either:
  - any cop gaining LOS to a player whose appearance/vehicle matches the record, or
  - a **rare NPC witness report**: when an NPC reports a crime whose BOLO matches the active DPO/DPK (small probability gate), seed a fresh investigation that **escalates faster** to HotPursuit (cops have prior info).
- The record clears when the player changes appearance/vehicle enough to break `EvaluateAppearanceMatch`.

## Non-Goals / Anti-Goals

- No geometry/alley detection — "lost" is signaled by vanilla wanted decaying to 0 (LOS loss), not by recognizing alley geometry.
- No multiple simultaneous DPOs — at most one person DPO + one vehicle DPK active; a newer one replaces an older one.
- No scripted pursuit driving — pursuit stays vanilla GTA 5 cop AI (Stage 1 D9).
- No change to witness reporting basics, appearance matching rules, or the 45 s investigation duration of a normal BOLO.

## Constraints

- The engine (`CrimeWitnessAndBoloEngine`) is pure C# and unit-tested; new state/logic must stay pure-C# and testable.
- `SuspectAppearanceSnapshot` already carries both person (ModelHash, MaskDrawable, TopDrawable, TopTexture, PantsDrawable, PantsTexture, HatProp, GlassesProp) and vehicle (WasInVehicle, VehicleHandle, VehicleModelHash, VehiclePrimaryColor, VehiclePlate) fields — reused as-is for DPO/DPK.
- Stage 1 must land first: the `Searching` patrol and the 5-min car patrol reuse the Stage-1 car unit + its natives.

## Approaches (persistence model)

- **(a) Persistent until resolved — CHOSEN.** Record stays on file after the 5-min active window; cleared only by appearance/vehicle change beyond the match threshold, or by re-trigger to HotPursuit (which restarts the loop). A 5-min active blip+patrol window gives the "hot" search feel; the persistent tail gives the "on file" feel.
- **(b) Time-limited only — rejected.** Loses the "wanted person on file" realism the user asked for.
- **(c) Persistent + hard time cap — rejected.** Unnecessary complexity; (a)'s appearance-change clearing is sufficient and more realistic.

## How (decisions)

- **E1 — New phase `BoloPhase.Searching`.** Engine transitions `HotPursuit → Searching` (instead of `→ Idle`) when vanilla wanted decays to 0 and the pursuit was active. `Searching → HotPursuit` on recognition; `Searching → Idle` on timeout, and **activates the DPO/DPK bulletin** as a side effect.
- **E2 — Last-seen LKP.** While in `HotPursuit`, the engine records the player's position each tick as `_lastSeenPlayerPos`; on transition to `Searching`, that becomes the search LKP (the sweep + 5-min patrol center there). The original crime LKP is no longer used for the search.
- **E3 — DPO/DPK record (persistent, outlives BoloPhase).** New `DpoBulletin` record in the engine: `{ SuspectAppearanceSnapshot, Vector3 LastSeenPos, long ActivatedMs, bool IsActive }`. At most one person-DPO + one vehicle-DPK; a new one replaces a prior one of the same kind. Exposed via `engine.ActiveDpo` / `engine.ActiveDpk` (nullable). `BoloPhase` can be `Idle` while a DPO/DPK is active.
- **E4 — 5-min active window + car patrol.** On bulletin activation, `NpcBrainModule` spawns/maintains the Stage-1 2-cop car unit to **drive-patrol the radius** (`TaskVehicleDriveToCoordLongrange` to waypoints circling `LastSeenPos`, radius ~45 m) and shows the radius blip (`AddBlipForRadius`, already used for `Investigating`). After `DpoPatrolDurationMs` (5 min real-time), the car+blip stand down (car drives off / despawn as in Stage 1 Departing); the record stays.
- **E5 — Cop re-trigger.** While a DPO/DPK is active, the existing `Investigating` cop-LOS appearance match (engine lines 219-237) is generalized: any cop with LOS to the player whose appearance matches the **active DPO/DPK** (not just the active BOLO) → `HotPursuit`. Works even when `BoloPhase == Idle`.
- **E6 — NPC re-trigger (rare, probability-gated).** In the witness-report path (`CompleteActiveWitness` / `ReportCrime`), when a new BOLO is about to be created, if it matches the active DPO/DPK, roll `DpoNpcReportChance` (small, e.g. 0.08). On success, the resulting investigation is flagged `FastEscalation = true` → cops recognize the player at a longer distance / fewer items-changed threshold → quicker `HotPursuit`. On failure, the BOLO proceeds as a normal investigation.
- **E7 — Clearing.** Each tick while a DPO/DPK is active and the player is visible to some cop (or otherwise observable), re-evaluate `EvaluateAppearanceMatch` against the player's **current** appearance; if the player has changed enough that it no longer matches (existing "2+ items changed" logic), the record clears. (One cop sighting that does NOT match can clear it — realistic "that's not them after all.")
- **E8 — "Lost" trigger confirmation.** Transition to `Searching` only fires when vanilla wanted hits 0 **and** the engine had `_sawPositiveVanillaWanted` (a real pursuit occurred), so a never-engaged BOLO doesn't spawn a DPO. A BOLO that times out in `Investigating` without ever going `HotPursuit` follows the Stage-1 "no signs → drive away" path, not the DPO path.

### New pure-C# planning (tested)

- `BoloPhase.Searching` enum value.
- `DpoBulletin` record + match/escalation helpers: `DpoBulletin.TryMatch(snapshot, currentAppearance, distance, holdingFirearm)`, `DpoBulletin.ShouldClear(currentAppearance, ...)`, `DpoBulletin.RollNpcReport(random, chance)`.
- `BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(center, radius, index, step)` for the 5-min driving patrol (circle the radius), and `ShouldAdvanceWaypoint` reuse.

### New EvoVNatives

None beyond Stage 1's set — the 5-min patrol uses `TaskVehicleDriveToCoordLongrange` + `SetVehicleSirenOn` + `SetVehicleAsNoLongerNeeded` (all in Stage 1). Map blip uses existing `AddBlipForRadius`/`RemoveBlip`.

## What's left to the builder

- Tuning: `Searching` duration (~20-30 s), `DpoPatrolDurationMs` (5 min = 300000), `DpoNpcReportChance` (~0.05-0.10), fast-escalation distance/threshold boost, radius-patrol spacing.
- Exact `BoloTickResult` additions: a `Searching`/`DpoActivated`/`DpoCleared` signal so `NpcBrainModule` knows when to start/stop the 5-min patrol and blip without polling.
- Decide whether the 5-min patrol car, on stand-down, drives off dramatically (Stage-1 Departing) or just despawns quietly — lean toward Departing for consistency.
- Wire `DpoBulletin` into `Reset()` and `OnSandboxExit` cleanup.
- Build + run existing tests; add new planner/bulletin tests.

## Testing

- Unit tests (pure C#, `WitnessAndBoloTests.cs`):
  - `HotPursuit` lost (wanted→0, saw positive) → `Searching`, LKP = last-seen pos.
  - `Searching` finds player (cop LOS match) → `HotPursuit`.
  - `Searching` timeout → `Idle` **and** DPO/DPK activated with correct snapshot + last-seen pos.
  - DPO active + cop LOS match while `Idle` → `HotPursuit` (re-trigger).
  - NPC report matching DPO: probability gate (seeded RNG) → `FastEscalation` flag set on success, normal on failure.
  - DPO clears when current appearance no longer matches; persists when player out of sight.
  - `ComputeRadiusPatrolWaypoint` produces distinct circling waypoints.
- NpcBrainModule native interactions (5-min patrol, blip lifecycle) stay untested by unit tests, consistent with the current split.

## Builder-check resolutions (settled as design calls)

- **[Q1 — HIGH] Widen the Investigating-only gates (required for Stage 2 to function).** Three gates today are `Investigating`-only and must be extended, or `Searching`/DPO-re-trigger are silent dead code:
  - **Engine recognition loop** (`CrimeWitnessAndBoloEngine.cs` lines 206-244) runs for `Investigating || Searching`, and `ActiveBolo` is **preserved** on the `HotPursuit → Searching` transition (the existing `ActiveBolo = null` at line 268 is skipped on the `→ Searching` path). Without this, the search can never recognize the player and always times out → always produces a DPO.
  - **Module cop-LOS scan** (`NpcBrainModule.cs` line 297, `evaluateCopLos`) is widened to `Investigating || Searching || DpoActive` so `_copLosBuffer` is populated during the search and the DPO-active `Idle` tail (needed by E5 re-trigger and E7 clearing).
  - **Module patrol dispatch** (line 283) is widened so `MaintainBoloPatrolUnits` (Stage 1) / the search sweep runs during `Searching` (and the 5-min DPO patrol runs during DPO-active `Idle`), not only `Investigating`.
- **[Q3] FastEscalation widens BOTH coupled gates.** `EvaluateAppearanceMatch` is `static` and hard-rejects `distanceToCopMeters > GeneralBoloLosMeters` (28 m, engine line 289); the module scan admits cops only within 28 m (line 339). Add an `EvaluateAppearanceMatch` overload taking a `FastEscalation` flag that raises the distance cap AND loosens the change-count threshold, AND raise the module scan-admit radius when a DPO is active + FastEscalation applies. Both must widen or E6 is a no-op.
- **[Q4] Last-seen LKP overwrites `LkpX/Y/Z`.** On `HotPursuit → Searching`, the engine overwrites `LkpX/Y/Z` with the tracked last-seen player position, so the existing patrol (lines 789-791) and radius blip (line 855) re-center automatically with no new accessor. `DpoBulletin.LastSeenPos` (E3) becomes a snapshot of `Lkp` taken at bulletin activation.
- **[Q5] One bulletin, not two slots.** Replace E3's "two nullables (ActiveDpo + ActiveDpk)" with a **single** `DpoBulletin` holding one `SuspectAppearanceSnapshot` (which already carries person + vehicle fields). Matching reuses the existing `EvaluateAppearanceMatch` (it branches on `WasInVehicle`): a vehicle pursuit yields a bulletin that matches on vehicle + appearance; a foot pursuit matches on appearance alone. One radius blip. (Replaces the earlier "max 1 person + 1 vehicle" framing.)
- **[Q2 — RESOLVED] Pursuit hand-off fallback** — inherited from Stage 1 D9: cops are real police members from spawn (D10, `SetPedRelationshipGroupHash`); the user-approved Pilihan-1 native drive-task fallback applies if native AI doesn't engage. See Stage 1 doc.
