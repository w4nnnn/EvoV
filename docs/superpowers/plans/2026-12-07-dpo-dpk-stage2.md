# DPO/DPKendaraan Bulletin (Stage 2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (inline) or superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax.

**Goal:** When a `HotPursuit` is lost (vanilla wanted decays to 0), police sweep the **last-seen** position; if the suspect isn't found, open a **persistent DPO/DPKendaraan** record — a 5-minute real-time blip + car patrol, then a standing record that can re-trigger `HotPursuit` via a cop sighting or a rare NPC report, and clears when the player changes appearance/vehicle enough.

**Architecture:** Extend the pure-C# engine (`CrimeWitnessAndBoloEngine`) with a `Searching` phase and a `DpoBulletin` record, plus a radius-patrol planner. Extend `NpcBrainModule` to widen its phase gates, run the search sweep and the 5-minute car patrol with the Stage-1 car unit, and drive the DPO blip. No new natives beyond Stage 1.

**Tech Stack:** C# / .NET 10, GTA V Enhanced (Gen9) via SHVDN, xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-07-dpo-dpkendaraan-bulletin-design.md` (read it). **Depends on:** Stage 1 (`2026-12-07-police-car-arrival-departure-design.md`), already implemented.

## Global Constraints

- **Test boundary:** `tests/EvoV.Tests/EvoV.Tests.csproj` compiles ONLY pure-C# files (`CrimeWitnessAndBoloEngine.cs`, `WitnessAndBoloModels.cs`, …) via `<Compile Include>` links — NOT `NpcBrainModule.cs`. Pure-C# changes are TDD via `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`; module wiring is verified by `dotnet build src/EvoV/EvoV.csproj` + manual in-game.
- No new natives beyond Stage 1's 17 wrappers.
- `BoloPhase` gets a new value; existing `Idle=0, Investigating=1, HotPursuit=2` must keep their numeric values.
- DPO/DPK is a **single** record (`DpoBulletin`) holding one `SuspectAppearanceSnapshot` (person + vehicle), matching via the existing `EvaluateAppearanceMatch`.
- `HotPursuit → Searching` must **preserve** `ActiveBolo` and overwrite `LkpX/Y/Z` with the last-seen player position.
- The 45 s `Investigating` timeout behavior (Stage 1 drive-away) is unchanged; the DPO path is reached only from a real pursuit (E8).

## Review Focus

Module/native behavior no unit test covers — pin each to a manual-verify step:
1. Search sweep actually runs during `Searching` (gate widened) and recognizes the player → `HotPursuit`.
2. DPO 5-min patrol spawns a car that circles the last-seen radius, blip visible, then stands down after 5 min while the record persists.
3. Cop LOS to a matching player while `BoloPhase == Idle` (DPO active) re-triggers `HotPursuit`.
4. Appearance change beyond threshold clears the record (and removes blip/patrol).
5. Creator-open / wanted-disabled must not activate or run the DPO patrol.

---

## Task 1: `BoloPhase.Searching` + `DpoBulletin` model (pure C#)

**Files:**
- Modify: `src/EvoV/AI/WitnessAndBoloModels.cs`
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Produces: `BoloPhase.Searching = 3`.
- Produces: `public sealed class DpoBulletin` with ctor `(SuspectAppearanceSnapshot snapshot, float lastSeenX, float lastSeenY, float lastSeenZ, long activatedMs, bool isActive)`; get-only props `Snapshot, LastSeenX, LastSeenY, LastSeenZ, ActivatedMs, IsActive`; `internal void Deactivate()` (sets `IsActive=false`); `public static bool RollNpcReport(Random random, double chance)`; `public bool ShouldClear(SuspectAppearanceSnapshot currentAppearance, float distanceToCopMeters, bool playerHoldingFirearm)` (delegates to `CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(Snapshot, currentAppearance, distance, playerHoldingFirearm)` and returns `!match`); `public bool TryMatch(SuspectAppearanceSnapshot currentAppearance, float distanceToCopMeters, bool playerHoldingFirearm)` (returns the match).

- [ ] **Step 1: Write failing tests**

```csharp
[Fact]
public void DpoBulletin_RollNpcReport_RespectsChance()
{
    var always = new Random(1234);
    Assert.True(DpoBulletin.RollNpcReport(always, 1.0));
    var never = new Random(1234);
    Assert.False(DpoBulletin.RollNpcReport(never, 0.0));
}

[Fact]
public void DpoBulletin_ShouldClear_WhenAppearanceChangesEnough()
{
    SuspectAppearanceSnapshot bolo = MakeFootAppearance(mask: 12, top: 15);
    var dpo = new DpoBulletin(bolo, 10f, 20f, 30f, activatedMs: 1000, isActive: true);

    // Same appearance -> still matches -> not cleared.
    Assert.False(dpo.ShouldClear(MakeFootAppearance(mask: 12, top: 15), 15f, false));

    // Two+ items changed -> cleared.
    Assert.True(dpo.ShouldClear(MakeFootAppearance(mask: 0, top: 88, hat: 9), 15f, false));
}
```

- [ ] **Step 2: Run to verify FAIL** — `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --filter "DpoBulletin"` → types not defined.

- [ ] **Step 3: Implement** the enum value + `DpoBulletin` class in `WitnessAndBoloModels.cs` (`RollNpcReport` = `random != null && random.NextDouble() < chance`; `ShouldClear`/`TryMatch` delegate to the engine static matcher).

- [ ] **Step 4: Run to verify PASS** + full suite.

- [ ] **Step 5: Commit** `feat(ai): add BoloPhase.Searching and DpoBulletin model`.

---

## Task 2: Engine — `HotPursuit → Searching`, last-seen LKP, DPO activation/clear (pure C#)

**Files:**
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` (Update ~255-273; fields; Reset)
- Modify: `src/EvoV/AI/WitnessAndBoloModels.cs` (`BoloTickResult`)
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Produces: `public DpoBulletin ActiveDpo { get; }` (nullable).
- Produces: `BoloTickResult` new get-only props `bool DpoActivatedThisTick`, `bool DpoClearedThisTick`, inserted as ctor params before `status`.
- Consumes: `DpoBulletin` (Task 1), existing `_sawPositiveVanillaWanted`, `HotPursuitStarGraceMs`.
- Constants: `public const float SearchingDurationSeconds = 25f;` `private const long SearchingDurationMs = 25000;` `public const double DpoNpcReportChance = 0.08;` `public const long DpoPatrolDurationMs = 300000;`

- [ ] **Step 1: Write failing tests**

```csharp
[Fact]
public void HotPursuit_Lost_TransitionsToSearching_WithLastSeenLkp()
{
    var engine = new CrimeWitnessAndBoloEngine();
    SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
    var cop = new WitnessCandidate(500, 12f, 20f, 30f, true, isCop: true, true, 5f, false);
    engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
    Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);
    engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>()); // wanted>0, records last-seen 40,50
    var lost = engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
    Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
    Assert.Equal(40f, engine.LkpX, 1);
    Assert.Equal(50f, engine.LkpY, 1);
    Assert.NotNull(engine.ActiveBolo); // preserved
    Assert.False(lost.DpoActivatedThisTick);
}

[Fact]
public void Searching_Timeout_ActivatesDpo_AndClearsUnits()
{
    // ... drive to Searching (above), then advance past SearchingDurationMs with no matching cop ...
    var timedOut = engine.Update(5000 + 26000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
    Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
    Assert.True(timedOut.DpoActivatedThisTick);
    Assert.NotNull(engine.ActiveDpo);
    Assert.True(engine.ActiveDpo.IsActive);
    Assert.Equal(40f, engine.ActiveDpo.LastSeenX, 1);
}

[Fact]
public void DpoActive_Idle_CopSightingMatch_RetriggersHotPursuit_AndAppearanceChangeClears()
{
    // ... after DPO active, feed a matching cop LOS while Idle ...
    var retrigger = engine.Update(60000, false, true, 0, 40f, 50f, 30f, false, app, default,
        new[] { new CopLosObservation(901, 15f, true) });
    Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);

    // fresh engine -> DPO active, then appearance changed beyond threshold clears it
    // ... then Update with a very different appearance -> DpoClearedThisTick true, ActiveDpo null ...
}
```

- [ ] **Step 2: Run to verify FAIL.**

- [ ] **Step 3: Implement**
  - Add `_searchingRemainingMs`, `_lastSeenX/Y/Z`, `ActiveDpo` (private set), `_dpoPatrolUntilMs`.
  - In `HotPursuit` branch: each tick store `_lastSeenX/Y/Z = playerX/Y/Z`; on the wanted-decay-to-0 condition, instead of `Idle`, set `CurrentBoloPhase = Searching`, `_searchingRemainingMs = SearchingDurationMs`, **overwrite** `LkpX/Y/Z = _lastSeen*`, keep `ActiveBolo`, `clearUnits = false`.
  - Add a `Searching` branch (mirror the `Investigating` recognition loop, but use `LkpX/Y/Z`; on a matching cop LOS → `HotPursuit`; on `_searchingRemainingMs <= 0` → `Idle`, `clearUnits = true`, activate `ActiveDpo = new DpoBulletin(ActiveBolo, _lastSeen*, nowMs, true)`, `_dpoPatrolUntilMs = nowMs + DpoPatrolDurationMs`, set `DpoActivatedThisTick = true`).
  - While `ActiveDpo != null`: if `nowMs >= _dpoPatrolUntilMs && ActiveDpo.IsActive` → `ActiveDpo.Deactivate()`. Cop-LOS matching to `ActiveDpo.Snapshot` while phase `Idle` → `HotPursuit` (re-trigger). If `ActiveDpo.ShouldClear(currentAppearance, nearestCopDistance, playerHoldingFirearm)` for any cop LOS → `ActiveDpo = null`, `DpoClearedThisTick = true`.
  - Widen the `Investigating` recognition gate to `Investigating || Searching` (Q1); on `HotPursuit → Searching` skip `ActiveBolo = null`.
  - `Reset()` clears `ActiveDpo`, `_searchingRemainingMs`, `_dpoPatrolUntilMs`, last-seen.

- [ ] **Step 4: Run to verify PASS** + full suite.

- [ ] **Step 5: Commit** `feat(ai): Searching phase, last-seen LKP, DPO activation/retrigger/clear`.

---

## Task 3: `EvaluateAppearanceMatch` FastEscalation overload + radius-patrol planner (pure C#)

**Files:**
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` (`EvaluateAppearanceMatch`, `BoloPatrolPlanner`)
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Produces: `public static bool EvaluateAppearanceMatch(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current, float distanceToCopMeters, bool playerHoldingFirearm, bool fastEscalation)` — when `fastEscalation`, use `FastEscalationDistanceMeters = 42f` as the cap and require `< 3` changes instead of `< 2`. Existing 4-arg overload delegates with `false`.
- Produces: `public const float FastEscalationDistanceMeters = 42f;`
- Produces: `public static PatrolWaypoint ComputeRadiusPatrolWaypoint(float centerX, float centerY, float centerZ, float radius, int index)` — circles `center` at `radius`, distinct per index (`angle = index * 2π/8`).

- [ ] **Step 1: Write failing tests**

```csharp
[Fact]
public void EvaluateAppearanceMatch_FastEscalation_WidensDistanceAndThreshold()
{
    SuspectAppearanceSnapshot bolo = MakeFootAppearance(mask: 12, top: 15, pants: 21);
    SuspectAppearanceSnapshot oneChanged = MakeFootAppearance(mask: 12, top: 77, pants: 21); // 1 change
    // 35 m: normal rejects (cap 28), fast accepts (cap 42)
    Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 35f, false));
    Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 35f, false, fastEscalation: true));
}

[Fact]
public void BoloPatrolPlanner_ComputeRadiusPatrolWaypoint_CirclesRadius()
{
    var w0 = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(100f, 200f, 30f, 45f, 0);
    var w2 = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(100f, 200f, 30f, 45f, 2);
    Assert.InRange(Distance2D(100f, 200f, w0.X, w0.Y), 44f, 46f);
    Assert.InRange(Distance2D(100f, 200f, w2.X, w2.Y), 44f, 46f);
    Assert.True(Math.Abs(w0.X - w2.X) > 1f || Math.Abs(w0.Y - w2.Y) > 1f);
}
```

- [ ] **Step 2: Run to verify FAIL.**

- [ ] **Step 3: Implement** the overload (factor the cap + `changes < N` into a private core) and `ComputeRadiusPatrolWaypoint`.

- [ ] **Step 4: Run to verify PASS** + full suite.

- [ ] **Step 5: Commit** `feat(ai): FastEscalation matcher overload and radius-patrol waypoints`.

---

## Task 4: Module — widen phase gates + search sweep + DPO car patrol/blip (build-verified)

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs` (`ScanNearbyPeds` gate ~566; dispatch ~335-347; `SyncWitnessAndBoloBlips` ~1309; `MaintainBoloPatrolUnits` reuse; `ResetRuntimeState`)

**Interfaces:**
- Consumes: `engine.CurrentBoloPhase == Searching`, `engine.ActiveDpo`, `boloResult.DpoActivatedThisTick`, `BoloPatrolPlanner.ComputeRadiusPatrolWaypoint`, Stage-1 car unit + natives.

- [ ] **Step 1: Widen the cop-LOS scan gate.** `bool evaluateCopLos = phase is Investigating || Searching || (engine.ActiveDpo != null);` and raise the admit radius to `FastEscalationDistanceMeters` when a DPO is active (Q3).

- [ ] **Step 2: Widen the dispatch.**
  - `Searching` → run the Stage-1 foot sweep against `LkpX/Y/Z` (reuse `MaintainBoloPatrolUnits`; treat like `Investigating` for the sweep only — do NOT trigger the Investigating drive-away logic).
  - DPO-active + `Idle` → `MaintainDpoPatrol(nowMs, playerPos)`: ensure one car unit exists (reuse `TryCreatePatrolCarUnit`), drive it around `ComputeRadiusPatrolWaypoint(ActiveDpo.LastSeen*, 45f, index)` advancing on arrival/stall, siren on. After `nowMs >= engine`'s patrol-until (or when `ActiveDpo.IsActive` becomes false) → Stage-1 `BeginPatrolCarDeparture` then release.

- [ ] **Step 3: DPO blip.** In `SyncWitnessAndBoloBlips`, show a radius blip at `ActiveDpo.LastSeen*` (radius 45 m, colour distinct) while `ActiveDpo != null && ActiveDpo.IsActive`; remove when the record clears or the active window ends. Reuse `_boloRadiusBlipHandle`/`_protectedBlipHandles`.

- [ ] **Step 4: Cleanup.** `ResetRuntimeState` already calls `ReleaseSpawnedPatrolUnits`; ensure the DPO blip handle is removed there too (it already removes `_boloRadiusBlipHandle`).

- [ ] **Step 5: Build** `dotnet build src/EvoV/EvoV.csproj` → BUILD SUCCESS.

- [ ] **Step 6: Manual in-game verify** (Review Focus 1-5): lose a pursuit → cops search last-seen → 5-min blip+car patrol → stand down but record persists → cop sighting re-triggers pursuit → change outfit/vehicle clears it; confirm creator-open/wanted-off never starts the patrol.

- [ ] **Step 7: Commit** `feat(ai): search sweep, 5-min DPO car patrol and blip (Stage 2)`.

---

## Task 5: NPC rare re-trigger → FastEscalation investigation (build-verified)

**Files:**
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` (`CompleteActiveWitness`/`ReportCrime`)
- Modify: `src/EvoV/AI/NpcBrainModule.cs` (pass/read the flag)
- Test: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Produces: `BoloTickResult` / engine state `bool FastEscalationActive` (get) set when an investigation is created from an NPC report whose BOLO matches `ActiveDpo` and `DpoBulletin.RollNpcReport(_rng, DpoNpcReportChance)` succeeds; cleared when the investigation ends.
- Consumes: `ActiveDpo`, `DpoNpcReportChance`, `EvaluateAppearanceMatch` overload.

- [ ] **Step 1: Failing test**

```csharp
[Fact]
public void NpcReport_MatchingDpo_WithForcedRng_SetsFastEscalation()
{
    var engine = new CrimeWitnessAndBoloEngine(random: new AlwaysZeroRandom()); // inject RNG or expose a test hook
    // ... activate DPO with snapshot app ...
    // ... a fresh witness report with a matching BOLO ...
    // assert engine.FastEscalationActive == true and a cop at 35 m recognizes (widened cap)
}
```
(If constructor injection is intrusive, add an internal `Func<double> _rollOverride` settable in tests.)

- [ ] **Step 2: Run to verify FAIL.**

- [ ] **Step 3: Implement** the probability gate + `FastEscalationActive` flag; the recognition loop uses the `fastEscalation` overload when the flag is set.

- [ ] **Step 4: Run to verify PASS** + full suite.

- [ ] **Step 5: Build** `dotnet build src/EvoV/EvoV.csproj`.

- [ ] **Step 6: Commit** `feat(ai): rare NPC report re-triggers DPO with fast escalation`.

---

## Self-Review notes

- **Spec coverage:** E1 (Task 2), E2 (Task 2), E3 (Task 1), E4 (Task 4), E5 (Task 2 + Task 4 gate), E6 (Task 5), E7 (Task 2), E8 (Task 2, gated on `_sawPositiveVanillaWanted`). Q1 (Task 2 engine gate + Task 4 module gates), Q3 (Task 3 overload + Task 4 admit radius), Q4 (Task 2 LKP overwrite), Q5 (single bulletin, Task 1). All covered.
- **Type consistency:** `DpoBulletin` (Task 1) used by Tasks 2/4/5; `DpoActivatedThisTick`/`DpoClearedThisTick` (Task 2) consumed by Task 4; `ComputeRadiusPatrolWaypoint` (Task 3) consumed by Task 4; `FastEscalationActive` (Task 5) consumed by Task 2's recognition loop.
- **Review Focus** items 1-5 pinned to Task 4 Step 6 manual-verify.
