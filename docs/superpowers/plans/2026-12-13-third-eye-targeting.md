# Third-Eye Targeting — Implementation Plan

**Spec:** `docs/superpowers/specs/2026-12-13-third-eye-targeting-design.md`

## Task 1: Pure spec (options, layout, hit-test)

- [x] **Step 1:** Add `ThirdEyeOptionKind`, `ThirdEyeOptionRow`, `ThirdEyeTargetSnapshot`, `ThirdEyeSpec` with named constants and camera-direction math.
- [x] **Step 2:** Add seeded filter/layout/hit-test tests.

```bash
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [x] **Step 3:** Commit `feat(ai): add pure third-eye option filtering and hit-test spec`.

## Task 2: Verified native wrappers

- [x] **Step 1:** Add `EvoVNatives.ThirdEye.cs` with `StartShapeTestLosProbe`, `GetShapeTestResult`, `GetFinalRenderedCamCoord/Rot`, `DisablePlayerFiring`, `SetMouseCursorThisFrame`, `GetControlNormal`.
- [x] **Step 2:** Verify every hash against `context/gta5-nativedb-data/natives_gen9.json`.

```bash
dotnet build src/EvoV/EvoV.csproj
```

- [x] **Step 3:** Commit `feat(gamebridge): add verified third-eye raycast and cursor native wrappers`.

## Task 3: Raycast module

- [x] **Step 1:** Add `ThirdEyeRaycaster` with the 511 → 26 retry probe cycle, 200 ms timeout, ped-only resolution.
- [x] **Step 2:** Commit `feat(ai): add third-eye camera raycast probe module`.

## Task 4: Carry entry

- [x] **Step 1:** Add `NpcCarryModule.CarryPed(int pedHandle)` reusing pose selection, distance clamp and streaming attach; drop in-progress carry first.
- [x] **Step 2:** Commit `feat(ai): expose third-eye CarryPed entry on NpcCarryModule`.

## Task 5: Targeting module

- [x] **Step 1:** Add `ThirdEyeTargetingModule`: Alt-hold lifecycle, per-frame control disabling, eye dot, option list, cursor hit-test, execute-and-close, 250 ms target-lost grace, 400 ms re-entry block.
- [x] **Step 2:** Expose `NpcBrainModule.Config` internal accessor.
- [x] **Step 3:** Commit `feat(ai): add third-eye targeting module with cursor option list`.

## Task 6: Script wiring + config

- [x] **Step 1:** Register the module in `EvoVScript`, clean up on abort; add `EnableThirdEye` + `TargetingKey` config with normalization; README controls + ox_target MIT attribution.
- [x] **Step 2:** Commit `feat(evov): wire third-eye targeting into sandbox script and config`.

## Task 7: Docs + final validation

- [x] **Step 1:** Write spec, plan and SDD ledger.

```bash
dotnet build src/EvoV/EvoV.csproj
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj
```

- [x] **Step 2:** Commit `docs(ai): document third-eye targeting design`.
