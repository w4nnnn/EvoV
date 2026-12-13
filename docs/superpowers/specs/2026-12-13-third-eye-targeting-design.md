# Third-Eye Targeting Design (ox_target pattern adaptation)

**Date:** 2026-12-13
**Status:** Implemented
**Scope:** Hold-Left-Alt third-eye targeting with camera raycast, center eye indicator, filtered option list (`[Rampas]` / `[Ancam]` / `[Gendong]`) and mouse-click selection.

## Pattern references (no code copied)

- `CommunityOx/ox_target` — MIT License. Used only as an interaction-pattern reference: hold-to-aim crosshair raycast, per-target filtered option list, click-to-execute, mode exits after execution. Re-implemented from scratch as C#/SHVDN3 in EvoV. No source, assets, or code from ox_target is copied.

## Trigger and flow

- Holding `Left Alt` (`TargetingKey` in config, default `LMenu`) enters third-eye mode; releasing it exits. The player can walk while active.
- While active: firing, aiming and melee are blocked every frame via `DISABLE_PLAYER_FIRING` (player-scoped) plus `DISABLE_CONTROL_ACTION` on Aim (25), Attack (26), MeleeAttackLight (140), MeleeAttackHeavy (141), MeleeAttackAlternate (142). Hashes verified against SHVDN3's `Control` enum and natives_gen9.json.
- Camera raycast every 100 ms from `GET_FINAL_RENDERED_CAM_COORD` along the `GET_FINAL_RENDERED_CAM_ROT` forward direction, 20 m, player excluded. `START_SHAPE_TEST_LOS_PROBE` (0x7EE9F5D83DD4F90E) with `IntersectFlags.Everything` (511); when that pass hits world-only, a retry pass with entity flags (26) runs and the closer entity result wins. Probes poll `GET_SHAPE_TEST_RESULT` across ticks with a 200 ms timeout; a stale probe is dropped and the next cycle re-probes.
- LOS validation: a hit is confirmed with `HAS_ENTITY_CLEAR_LOS_TO_ENTITY` before an option list is offered.
- The eye indicator at screen center is a dim dot when nothing is targeted and a bright teal dot when an NPC is targeted.
- The mode closes on: Alt release, ray losing the target for 250 ms, option executed, sandbox exit or script abort. The F7 menu key also closes the mode, and the G carry toggle is suppressed while the mode is active (both via `IsActive`). The world and NPCs are never frozen.

## Interaction-UI suppression

While the mode is open, `ThirdEyeTargetingModule.IsInteractionUiOpen` (static, set on open/close) is checked by the proximity-view reaction gate (`NpcBrainModule.Threat.HandleProximityViewReaction`), so nearby NPCs do not startle or show the "Warga memperhatikanmu" prompt while the player is aiming the targeting cursor.

## Options (filtered per frame)

Distance gate 2 m for `[Rampas]`/`[Ancam]`, the carry distance config for `[Gendong]`. Failing options are hidden entirely.

| Option | Eligibility | Action |
|---|---|---|
| `[Rampas]` | Alive, not cop, not wounded, not carried, state Idle or Surrendered, robbery latch (`RecentRobberyUntilMs`) expired, within 2 m | `NpcBrainModule.ExtortPed(handle, gameTime)` |
| `[Ancam]` | Alive, not cop, not wounded, not carried, state Idle, robbery latch expired, within 2 m | `NpcBrainModule.ThreatenPed(handle, gameTime)` |
| `[Gendong]` | Surrendered, wounded or dead (valid `NpcCarryEvaluator.ChoosePose`), not already carried, within carry distance, `EnableBodyCarry` on | `NpcCarryModule.CarryPed(handle)` (new public entry) |

The filter mirrors the cheapest guards of the execution entries so no offered option is a
silent no-op: the robbery latch gates both `[Rampas]` and `[Ancam]` (both `ExtortPed` and
`ThreatenPed` reject latched targets), and `EnableBodyCarry` gates `[Gendong]`. Deeper
guards remain execution-side by design: `[Rampas]` may still bounce off an active witness,
the 1.5 s extortion cooldown or missing front LOS, and `[Ancam]` off the 1 s intimidate
cooldown or a pending notice. Reproducing those per frame would need registry/cooldown
state in the pure spec; they are documented here as accepted click-through risk instead.

## Selection

Mouse click is primary (owner preference). While the option list is visible, `SET_MOUSE_CURSOR_THIS_FRAME` shows the cursor; `GameScreen.Cursor` (GET_CONTROL_NORMAL 239/240 via LemonUI) drives a screen-space hit-test over the option rows. A click on a row executes the option and closes the mode. A 400 ms re-entry block prevents a held Alt from instantly reopening after execution.

## Carry module entry

`NpcCarryModule.CarryPed(int pedHandle)` was added as the minimal public third-eye entry: it reuses the existing pose selection, distance clamp and streaming-attach pipeline, drops an in-progress carry first (so the option always resolves the targeted NPC), and applies the same guards as `ToggleCarry` (config enabled, menu closed, player able to carry, valid pose, within distance).

## Config

- `EnableThirdEye` (default true) gates the module.
- `TargetingKey` (default `LMenu`, normalized to the default when blank or not a valid `Keys` value) and read per frame by the module; remapping is honored without a restart.

## Files

- `src/EvoV/AI/ThirdEyeSpec.cs` — pure option filtering, layout and hit-test.
- `src/EvoV/AI/ThirdEyeRaycaster.cs` — async probe cycle binding.
- `src/EvoV/AI/ThirdEyeTargetingModule.cs` — mode lifecycle, controls, HUD, selection.
- `src/EvoV/GameBridge/EvoVNatives.ThirdEye.cs` — verified native wrappers.
- `src/EvoV/AI/NpcCarryModule.cs` — new `CarryPed` public entry.
- `src/EvoV/AI/NpcBrainModule.cs` — internal `Config` accessor.
- `src/EvoV/EvoVScript.cs` — registration, abort cleanup.
- `tests/EvoV.Tests/AI/ThirdEyeSpecTests.cs` — 20 pure tests.

## Deviations from ox_target

1. ox_target targets any entity via its own raycast utility; EvoV targets tracked civilians only (cops excluded by design, matching the police module split).
2. ox_target's server-side option callbacks are replaced by direct calls into the local EvoV AI modules.
3. The option list renders as 2D LemonUI primitives (project convention), not NUI.

## Acceptance

- Mode enters on Alt hold, exits on release/lost target/execution/abort, restoring all blocked controls.
- Option list matches the state matrix above; failing options are hidden.
- Every native hash used is verified in natives_gen9.json.
- Pure logic (filter, layout, hit-test, direction math) is unit-tested.
