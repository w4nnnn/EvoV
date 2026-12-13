# Weapon Intimidation, Wounds & Carry — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (inline) or superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax. Execute tasks in order; Phase 1 only in this plan pass.

**Goal:** Replace the `[E] Intimidate Witness` keypress with automatic free-aim weapon intimidation, then (later phases) visual wounds and body carry.

**Architecture:** A pure `NpcThreatEvaluator` owns the decision matrix. A new `NpcBrainModule.Threat.cs` partial reads free-aim/LOS natives, tracks dwell + cooldown in `NpcTrackedState`, and routes the response through the existing `NpcRegistry` state ladder and task dispatcher. Config toggles live in `EvoVConfig`.

**Tech Stack:** C# / .NET Framework 4.8 (game), C# / .NET 10 (tests), GTA V Enhanced (Gen9) via SHVDN, xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-13-weapon-intimidation-wounds-carry-design.md` (read it).

## Global Constraints

- Test project links only pure C# files; module/native wiring is verified by `dotnet build` + in-game.
- Every `Hash.*` must exist in `context/gta5-nativedb-data/natives_gen9.json`.
- `NpcBehaviorState` numeric values stay unchanged.
- No unused native wrappers.

---

## Task 1: Docs + ledger

**Files:**
- Create: `docs/superpowers/specs/2026-12-13-weapon-intimidation-wounds-carry-design.md`
- Create: `docs/superpowers/plans/2026-12-13-weapon-intimidation-wounds-carry.md`
- Create: `.superpowers/sdd/2026-12-13-weapon-intimidation-wounds-carry/progress.md`

- [ ] **Step 1:** Write spec (3 phases, native table, risk hard constraints, acceptance criteria).
- [ ] **Step 2:** Write this plan.
- [ ] **Step 3:** Create ledger in the existing `# SDD ledger — plan: <abs path>` format.
- [ ] **Step 4:** Verify files exist.

```bash
test -f docs/superpowers/specs/2026-12-13-weapon-intimidation-wounds-carry-design.md
test -f docs/superpowers/plans/2026-12-13-weapon-intimidation-wounds-carry.md
test -f .superpowers/sdd/2026-12-13-weapon-intimidation-wounds-carry/progress.md
```

- [ ] **Step 5:** Commit `docs(ai): specify weapon intimidation, wounds and carry phases`.

---

## Task 2: `NpcThreatEvaluator` + tests (pure C#)

**Files:**
- Create: `src/EvoV/AI/NpcThreatEvaluator.cs`
- Create: `tests/EvoV.Tests/AI/NpcThreatEvaluatorTests.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj`
- Create: `tests/EvoV.Tests/GTA/WeaponGroupStub.cs`

- [ ] **Step 1:** Add `WeaponThreat`, `ThreatResponse`, `Classify(WeaponGroup)`, `Decide(...)` with named distance constants.
- [ ] **Step 2:** Add the pure file link + minimal `GTA.WeaponGroup` stub for tests.
- [ ] **Step 3:** Add `[Theory]/[InlineData]` coverage: full matrix, wounded-never-combat, cop rule, distance boundaries.

```bash
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [ ] **Step 4:** Commit `feat(ai): add npc threat evaluator decision matrix`.

---

## Task 3: Config toggles

**Files:**
- Modify: `src/EvoV/Core/EvoVConfig.cs`
- Modify: `src/EvoV/Persistence/ConfigStore.cs`

- [ ] **Step 1:** Add `EnableWeaponIntimidation` (true), `ThreatRadiusMeters` (15f), `ThreatAimDwellMs` (400) with `[DataMember]` + `CreateDefault`.
- [ ] **Step 2:** Clamp radius (1–100) and dwell (0–5000) in `ConfigStore.Normalize`.

```bash
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [ ] **Step 3:** Commit `feat(core): add weapon intimidation config`.

---

## Task 4: Verified LOS native wrapper

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.PedTasks.cs`

- [ ] **Step 1:** Confirm `HAS_ENTITY_CLEAR_LOS_TO_ENTITY` hash in `context/gta5-nativedb-data/natives_gen9.json`.
- [ ] **Step 2:** Add `HasEntityClearLosToEntity(int, int, int)` only (no unused wrappers).

```bash
dotnet build src/EvoV/EvoV.csproj
```

- [ ] **Step 3:** Commit `feat(gamebridge): add clear los entity native`.

---

## Task 5: Automated intimidation tick

**Files:**
- Create: `src/EvoV/AI/NpcBrainModule.Threat.cs`
- Modify: `src/EvoV/AI/NpcBehaviorModels.cs` (add `ThreatAimSinceMs`, `LastThreatResponseMs`)
- Modify: `src/EvoV/AI/NpcBrainModule.cs` (wire tick, reset dwell)

- [ ] **Step 1:** Per-tick free-aim → validate → LOS → dwell 400 ms → 1000 ms cooldown.
- [ ] **Step 2:** Apply `Surrendered`/`Fleeing`/`Combat` with 6000–9000 ms durations and `forceOverride:false`.
- [ ] **Step 3:** Silence an active witness on surrender (grace semantics preserved).
- [ ] **Step 4:** Clear dwell on creator pause, menu open, and reset.

```bash
dotnet build src/EvoV/EvoV.csproj
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [ ] **Step 5:** Commit `feat(ai): automate weapon intimidation tick`.

---

## Task 6: Remove `[E] Intimidate Witness`

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.Crime.cs`
- Modify: `src/EvoV/AI/NpcBrainModule.Blips.cs`
- Modify: `src/EvoV/AI/NpcBrainModule.cs`

- [ ] **Step 1:** Delete the witness prompt and the witness keypress branch; keep unarmed-target extortion + cash-drop.
- [ ] **Step 2:** Let `HandleWeaponThreat` own active witnesses; drop the now-dead witness finder/range constant, and make the crime flow bail on active witnesses.
- [ ] **Step 3:** Verify no test asserted the old prompt.

```bash
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [ ] **Step 4:** Commit `feat(ai): remove manual witness intimidation prompt`.

---

## Task 7: Phase 1 verification

- [ ] **Step 1:** Full test suite.

```bash
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [ ] **Step 2:** Full build (0 errors, 0 warnings).

```bash
dotnet build src/EvoV/EvoV.csproj
```

- [ ] **Step 3:** Manual in-game: pistol >5 m civilian surrenders; pistol cop ignored; hostile gang near fights; survivor cash-drop still works.
- [ ] **Step 4:** Update the ledger with commit range + exact counts.

---

## Phase 2 — Wounds (complete)

- [x] **Task 8:** Add pure `NpcWoundEvaluator` (limb bone detection, wounded decision matrix, wound-floor clamp) plus `NpcTrackedState` wound/lock fields and registry-level surrender-lock guards. Tests: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`.
- [x] **Task 9:** Add `NpcMaxHealthMultiplier` / `WoundedHealthFraction` / `WoundedSurrenderLockSeconds` config and verified Gen9 native wrappers for max health, last damage bone, critical hits, movement clipset, move rate, ragdoll and blocking events. Test: `dotnet build src/EvoV/EvoV.csproj`.
- [x] **Task 10:** Wire `NpcBrainModule.Wounds.cs`: health scaling on registry entry, per-tick damage detection, wounded floor pinning, limp clipset/knockdown, slow flee and sticky surrender while aimed. Test: `dotnet build src/EvoV/EvoV.csproj` + `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`.

## Phase 3 — Carry (complete)

- [x] **Task 11:** Add pure "can carry" predicate (dead/incapacitated, not active cop) + attach/detach simulation with fallback. Test: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`.
- [x] **Task 12:** Wire carry input/task, reject trunk-seat assumptions. Test: `dotnet build src/EvoV/EvoV.csproj`.

## Repair round — reviewer findings (complete)

- [x] **Task 13:** Legacy `config.json` defaults (OnDeserializing), `ThreatAimDwellMs` 50 ms lower clamp, and proportional/idempotent NPC max-health scaling. Tests: legacy JSON defaults + dwell clamp.
- [x] **Task 14:** Clamp-only wound entry (never drains health), limb-wound persistence, full native teardown on prune/reset/sandbox exit, 200 ms wound cadence with cached `OutputArgument`. Tests: evaluator clamp/scale/teardown helpers.
- [x] **Task 15:** Time-windowed `ThreatSilencedUntilMs`, surrender clears `PendingPostSurrenderReport`, wounded cop stays on police handling, single `IsWounded` threshold, spec updated to the shipped binary wound model.

## In-game defect repair round (complete)

- [x] **Task 17:** Leg-shot survival: `SET_PED_DIES_WHEN_INJURED` wrapper, entry pins health to `max(floor, 25)`, pass re-arms die-on-injured/critical flags, teardown restores them, non-limb low-health drops enter wounded (supersedes the earlier clamp-only entry wording in Task 14).
- [x] **Task 18:** Pistol aim always produces hands-up first; extortion requires the E-key context and never auto-fires from aiming; sustained long-gun aim after 6 s escalates a surrendered ped to flee.
- [x] **Task 19:** `CrimeEventKind.Murder` routes player kills through witness registration and the normal investigating/searching/identification chain instead of the report-time cop hot-pursuit shortcut.
- [x] **Task 20:** Review fixes: wound entry never reduces healthy HP, murder uses `GET_PED_SOURCE_OF_DEATH`, cop witnesses enter the murder chain, same-tick gunfire cannot close the murder chain, surrender->flee escalation is force-overridden, armed/hands-up extortion is reachable, witness-chain wanted levels use the shared helper, and murder bookkeeping is per-victim.
