# NPC Hold-up Reaction — Implementation Plan

**Spec:** `docs/superpowers/specs/2026-12-13-npc-holdup-reaction-design.md`

## Task 1: Reaction roll (pure)

- [x] **Step 1:** Add `NpcReactionRollOutcome`, `NpcReactionWeights`, `NpcReactionRoll.GetWeights/Roll` with named constants.
- [x] **Step 2:** Add seeded bounds/modulation/reachability tests.

```bash
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [x] **Step 3:** Commit `feat(ai): add weighted npc holdup reaction roll`.

## Task 2: Latch + wiring

- [x] **Step 1:** Add `RecentRobberyUntilMs`, `RobberyCooldownMinutes` (default 10, clamp 1-120), latch helper.
- [x] **Step 2:** Replace the hold-up `Decide` call with the reaction roll behind a 1 s notice window.
- [x] **Step 3:** Extortion sets the latch; threat/extortion respect it; cash-drop logic unchanged.

```bash
dotnet build src/EvoV/EvoV.csproj
```

- [x] **Step 4:** Commit `feat(ai): wire holdup roll, robbery latch and kneel presentation`.

## Task 3: Presentation + docs

- [x] **Step 1:** Add `random@shop_robbery` kneel loop with 500 ms watchdog, get-up on release, and the upper-body player cash-grab anim, all dict-gated.
- [x] **Step 2:** Write this plan/spec and the SDD ledger; README Controls reflect the aim-threat trigger.

- [x] **Step 3:** Commit `docs(ai): document holdup reaction patterns`.
