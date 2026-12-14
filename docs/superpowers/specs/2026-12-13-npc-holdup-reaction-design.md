# NPC Hold-up Reaction Design (xt-robnpcs pattern adaptation)

**Date:** 2026-12-13
**Status:** Implemented
**Scope:** E-key hold-up reaction roll, robbery latch, surrender kneel/getup presentation, player cash-grab animation.

## Pattern references (no code copied)

- `xt-robnpcs` — unlicensed / all rights reserved. Used only as a behavioral pattern reference: notice delay, weighted hold-up reaction, surrender kneel loop, get-up transition, robbery cooldown.
- `StoreRobberyEnhanced` — restricted license. Used only as a pattern reference for the shop-robbery animation family and player cash-grab presentation.

Both are re-implemented from scratch as C#/SHVDN3 in EvoV. No source, assets, or code from either repository is copied.

`NpcThreatEvaluator.Decide` remains as a pure classifier for compatibility and tests, but it is not on the hold-up trigger path; the weighted roll decides the reaction.

## Trigger and flow

- Aim-threat reaction: while the player free-aims (right click) with the crosshair resting on an NPC, the NPC is frightened via the existing startle + hold-up roll. The fear is sticky for ~5 s after the last aimed-at frame and refreshes while the aim stays on the ped.
- Reaction roll / kneel / cash extortion are triggered by aiming at a specific NPC through the public API: `ThreatenPed(int handle, long nowMs)` and `ExtortPed(int handle, long nowMs)` (extortion is invoked from its own proximity path).
- The old E-keypress trigger and `FindClosest*` tick selectors are removed from the proximity flow.
- Startle sequence fires immediately on E: `TASK_TURN_PED_TO_FACE_ENTITY` to the player, a short 1500 ms `TASK_HANDS_UP`, and `PLAY_PED_AMBIENT_SPEECH_NATIVE` with `GENERIC_CURSE_MED` / `SPEECH_PARAMS_FORCE` (speech name marked for in-game confirmation; failure degrades to no audio). The 1 s notice/roll then resolves into kneel/flee/combat.
- Cash is dropped only by an explicit E extortion press on an already hands-up/kneeling ped. Surrender by itself never drops money.
- Unarmed/melee held: existing extortion flow.
- Firearm held: after a 600-1000 ms notice window (implemented as the 1 s per-ped cooldown), roll a hold-up reaction instead of using the deterministic threat matrix:
  - `Surrender` (majority): transition through the registry ladder, `TASK_HANDS_UP`, kneel loop while locked.
  - `Flee`: flee transition.
  - `Combat`: combat transition; ambient civilians remain unarmed (`TaskCombatPed` as today). EvoV intentionally does **not** arm ambient NPCs (deviation from xt; arming ambient peds breaks economy/safety assumptions).
- E on hands-up ped: existing cash extortion.
- E on wounded ped: wounded-surrender lock.
- Cops: excluded; police module owns them.

## Reaction weights (named constants)

Base: surrender 0.70, flee 0.20, combat 0.10.

- Low/Mid tier: surrender +0.10.
- High/HostileGang: surrender -0.15, split to flee/combat.
- LongGun: surrender +0.10, flee/combat -0.05 each.
- Melee: surrender -0.15, split to flee/combat.
- Wounded: surrender 0.90 / flee 0.10, never combat; wounded peds always take the dedicated wounded lock, never the generic `SurrenderLockSeconds` lock.
- The 6 s long-gun escalation clears the surrender lock before the forced flee; the lock otherwise lasts `SurrenderLockSeconds` (default 15, clamp 3-60).
- Previously robbed: flee +0.075, combat +0.075.

Weights are clamped at zero and normalized to sum 1. All three outcomes remain reachable across the context space. The roll is pure and seeded for deterministic tests.

## Robbery latch

- Extortion sets `RecentRobberyUntilMs = now + RobberyCooldownMinutes` (default 10, clamp 1-120).
- Active latch blocks re-roll and re-extortion; registry prune clears it naturally.
- `HasBeenExtorted` remains only for cash-drop/post-surrender report logic.

## Surrender presentation

- Dict: `random@shop_robbery`.
- Surrender: `TASK_HANDS_UP` plus `kneel_loop_p` (flag 1, duration -1, blendOut 0). A 500 ms watchdog refires the kneel only when `IS_ENTITY_PLAYING_ANIM` reports it is not playing.
- Release: `kneel_getup_p` (2200 ms, flag 0) before tasks restore.
- Player cash-grab: `robbery_action_b`, blend 2.0/2.0, ~3 s, flag 49 (upper body; movement not locked — intentional deviation from xt's full-body lock).
- All animation use is gated by `DOES_ANIM_DICT_EXIST` / `HAS_ANIM_DICT_LOADED`; missing dict = graceful no-op.

## Deviations from xt-robnpcs

1. Deterministic matrix replaced by weighted roll.
2. No weapons given to ambient NPCs.
3. Player robbery animation is upper-body only (49), not a full 5 s movement lock.
4. Cash-drop extortion stays EvoV-specific; xt's money-handling is not copied.

## Acceptance

- Reaction weights stay in [0,1], sum to 1, all outcomes reachable, wounded never combat.
- Latch is time-windowed and blocks both threat and extortion while active.
- Kneel/getup/player flags and durations are constant-tested.
- Existing extortion, murder chain and wound behavior stay green.

## Player weapon draw + aim-hold animations (WeaponAnimationMenuV2 pattern adaptation)

**Added:** 2026-12-13. Pattern reference: Andyyy7666/WeaponAnimationMenuV2 (FiveM Lua);
patterns only, no code copied. Touches: `src/EvoV/AI/PlayerWeaponAnimModule.cs`,
`src/EvoV/AI/PlayerWeaponAnimSpec.cs`, `src/EvoV/GameBridge/EvoVNatives.PlayerWeaponAnim.cs`,
`src/EvoV/EvoVScript.cs`, `tests/EvoV.Tests/AI/PlayerWeaponAnimModuleTests.cs`.

| Purpose | Dict | Clip | Blend in/out | Duration | Flag | Rate |
|---|---|---|---|---|---|---|
| Pistol draw (one-shot) | `combat@combat_reactions@pistol_1h_gang` | `0` | 8.0 / 2.0 | -1 | 50 | 1.0 |
| Aim hold (looped) | `combat@aim_variations@1h@gang` | `aim_variation_a` | 8.0 / -8.0 | -1 | 49 | 0 |

- Poll `Game.Player.Character.Weapons.Current.Hash` on a 100 ms cadence via `TickScheduler`.
- Draw fires only on unarmed/none -> pistol transitions (once per equip); the weapon is
  hidden for the first ~100 ms then revealed (SET_PED_CURRENT_WEAPON_VISIBLE, verified
  hash 0x0725A4CCFDED9A70).
- Aim-hold plays only while `IS_PLAYER_FREE_AIMING` (0x2E397FD2ECD37C87) with a pistol;
  exit blends out only that task (STOP_ANIM_TASK 0x97FF36A1D40EA00A), never ClearPedTasks.
- Busy guard (skip everything): in vehicle, swimming, climbing, ragdoll, in/melee combat,
  carrying a tracked body (registry IsBeingCarried + IS_ENTITY_ATTACHED_TO_ENTITY), or a
  menu open.
- All dicts gated by DOES_ANIM_DICT_EXIST / HAS_ANIM_DICT_LOADED with request; missing
  dict = no animation, logged once. Rifles/long guns are excluded (reference dicts are
  1h-only). Holster outro is deferred (v1 plays nothing on holstering).
