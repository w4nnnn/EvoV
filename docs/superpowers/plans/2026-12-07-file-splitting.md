# File Splitting (>500 Lines) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Split every source/test file over 500 lines into focused files of ~500 lines or less, with zero behavior or public-API change.

**Architecture:** Mechanical decomposition only. C# `partial class`/`partial static class` for types that hold shared private state; separate top-level types moved into their own files. Members are moved verbatim — no rewriting, no renaming, no accessibility changes. Each task ends with a green `dotnet build` + `dotnet test` and a line-count check.

**Tech Stack:** C# / .NET Framework 4.8 (`src/EvoV`, SDK-style globbing — new files compile automatically) and .NET 10 xUnit (`tests/EvoV.Tests`, explicit `<Compile Include>` links — new files MUST be added to the csproj).

**Spec:** none — this is a pure refactor requested directly by the user ("pecah file yang lebih dari 500 baris", "semuanya saja"). The binding constraints are in `AGENT.md` §5 and the observed build/test setup.

## Global Constraints

- **No behavior change.** Move member bodies byte-for-byte. Do not rename, reorder logic inside a body, change modifiers, or "clean up" anything while moving.
- **Every part of a split type declares `partial`** and keeps the same namespace, accessibility, and base type/interface list on exactly one part (or all — harmless — but `: IEvoVModule` etc. must appear at least once).
- **`src/EvoV/EvoV.csproj` uses SDK default globbing** — new `.cs` files under `src/` need no csproj edit.
- **`tests/EvoV.Tests/EvoV.Tests.csproj` uses explicit `<Compile Include>` links** — any new file that the test project needs must be added there, or the test build breaks.
- **Line budget:** target ≤ 500 lines per file (the user's threshold). Slight overshoot (≤ ~520) is acceptable if splitting further would scatter tightly-coupled code; note it in the commit body.
- **Verification gate per task:** `dotnet build src/EvoV/EvoV.csproj -c Release` → `0 errors`; `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj` → all pass. Baseline today: build `0 errors, 0 warnings`; treat any new warning as a failure to investigate.
- **Commit trailer (AGENT.md §6):**
  ```
  Co-authored-by: Gemini <gemini@google.com>
  ```
- **Use CodeGraph first** (AGENT.md §5.1) if you need to re-confirm a member's callers before moving it.

## Review Focus

A refactor's failure mode is silent behavior change. These are the ways it happens here, most likely first; each is pinned to a check in the owning task:

1. **A member was left in two files or dropped entirely** when moved → duplicate-definition compile error, or a missing member the compiler catches. Each task ends with a full `dotnet build` that would fail on either.
2. **A `private` member moved to a `partial` file that no longer has access** — cannot happen if both parts are the same type, but a member accidentally moved to a *sibling* class (e.g. into `BoloPatrolPlanner` instead of `CrimeWitnessAndBoloEngine`) breaks compile. Same build gate.
3. **Test project fails to compile because a moved file was not added to `EvoV.Tests.csproj`** → `dotnet test` build step fails. Task 5 and Task 8 explicitly edit the csproj.
4. **A `const`/`static readonly` used by several members is left behind while its users move** — harmless (same class), but if a *whole nested type* is moved without its referenced constants, compile fails. Build gate.
5. **`partial` keyword omitted on one part** → CS0260. Build gate.

No new unit tests are written for a refactor; the existing 9 test files are the behavioral net and must stay green.

---

## File Structure (target end state)

```
src/EvoV/AI/
  NpcBrainModule.cs              fields, ctor, public API, Update, RunNpcTick, hashes, reset
  NpcBrainModule.PatrolCar.cs    car spawn/park/depart lifecycle + PatrolCarUnit/PatrolUnitTracker
  NpcBrainModule.Pursuit.cs      BOLO pursuit, patrol rotation, foot sweep, waypoint dispatch
  NpcBrainModule.Evasion.cs      evasion car/foot search, DPO patrol
  NpcBrainModule.Crime.cs        ped scan, extortion, witness build, crime detect, task dispatch
  NpcBrainModule.Blips.cs        blip sync, snapshot capture, target lookup, hash init
  CrimeWitnessAndBoloEngine.cs   engine core (state machine, ReportCrime, Update, matchers)
  BoloPatrolPlanner.cs           PatrolWaypoint struct + BoloPatrolPlanner static class
src/EvoV/UI/
  CharacterCreatorMenu.cs        fields, ctor, public API, Update, session control
  CharacterCreatorMenu.Menus.cs  menu builders
  CharacterCreatorMenu.Presets.cs spawn/preset option tables
  CharacterCreatorMenu.Events.cs item-change/confirm handlers
  CharacterCreatorMenu.Preview.cs preview apply + dynamic limits + focus
  CharacterCreatorMenu.Naming.cs  name/id suggestions
  CharacterCreatorMenu.Options.cs nested option structs
  CreatorStudioUi.cs             fields, ctor, Open/Close/UpdateAndDraw, shell/header/tabs/footer/camera
  CreatorStudioUi.IdentityHeritage.cs  DrawIdentityTab, DrawHeritageTab
  CreatorStudioUi.Face.cs        DrawFaceTab, DrawFaceGridPad
  CreatorStudioUi.Hair.cs        DrawHairTab
  CreatorStudioUi.Outfit.cs      DrawOutfitTab
  CreatorStudioUi.Steppers.cs    DrawWideStepperCard, DrawStepperRow, DrawMiniStepper, FormatSignedMorph
  MainMenuHubUi.cs               enum/interface/consts/fields, Open/Close/RefreshProfiles, UpdateAndDraw, header/banner/tabs/footer, CachedProfileCard
  MainMenuHubUi.Tabs.cs          DrawCharactersTab, DrawWorldSettingsTab, DrawDebugTab, DrawToggleRow
src/EvoV/GameBridge/
  EvoVNatives.cs                 class doc + ped appearance wrappers + their hashes
  EvoVNatives.Controls.cs        control actions, player switch, mission/random flags, script terminate
  EvoVNatives.WantedBlips.cs     wanted level, blip inspection/display, density multipliers
  EvoVNatives.World.cs           models, HUD/radar, collision, stats, interiors, zones, scene
  EvoVNatives.PedTasks.cs        LOS, tasks, money, entity coords/health, weapons, snapshot getters
  EvoVNatives.Vehicles.cs        vehicle wrappers + ped realism/combat wrappers
src/EvoV/
  EvoVScript.cs                  fields, ctor, OnTick, OnKeyDown, OnAborted, queue, diagnostics
  EvoVScript.Sandbox.cs          new/enter/exit/edit/cancel sandbox + collision wait
  EvoVScript.StorySnapshot.cs    story snapshot capture/restore, initial profile, spawn teleport, key parse
src/EvoV/Survival/
  PedCashPickupTracker.cs        tracker (unchanged logic)
  PedCashPickupModels.cs         PedCashObservation, PickupPropObservation, CashPickupTickResult
tests/EvoV.Tests/AI/
  WitnessAndBoloTests.cs         shared Make* helpers + witness-flow tests
  WitnessAndBoloTests.Planner.cs BoloPatrolPlanner_* tests
  WitnessAndBoloTests.Dpo.cs     Dpo*/HotPursuit*/Searching*/WantedDisabled*/NpcReport* tests
  WitnessAndBoloTests.Match.cs   EvaluateAppearanceMatch* / ReportCrime* tests
```

---

## Task 1: Split `NpcBrainModule.cs` (2253 lines)

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs`
- Create: `src/EvoV/AI/NpcBrainModule.PatrolCar.cs`, `NpcBrainModule.Pursuit.cs`, `NpcBrainModule.Evasion.cs`, `NpcBrainModule.Crime.cs`, `NpcBrainModule.Blips.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `public sealed partial class NpcBrainModule : IEvoVModule` (base list on `NpcBrainModule.cs`; other parts bare `partial`). All members keep their current accessibility; `private` members remain reachable across parts.

- [ ] **Step 1: Confirm baseline is green**

Run: `cd /home/w4nn/Projects/EvoV && dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: `0 errors`.

- [ ] **Step 2: Add `partial` and split off the car lifecycle**

In `NpcBrainModule.cs` change `public sealed class NpcBrainModule` → `public sealed partial class NpcBrainModule`. Create `NpcBrainModule.PatrolCar.cs` with `public sealed partial class NpcBrainModule` in `namespace EvoV.AI`, same `using` set the moved members need, and move these members verbatim (cut from the original, paste into the new file):

`PatrolUnitTracker`, `PatrolCarUnit` (nested classes); `BeginPatrolCarDeparture`, `UpdatePatrolCarDeparting`, `IsPatrolCarUnitAlive`, `TryCreatePatrolCarUnit`, `ReleasePendingPatrolModels`, `ConfigurePatrolCop`, `UpdatePatrolCarApproaching`, `UpdatePatrolCarExiting`, `ReParkPatrolCarUnit`, `ReleasePatrolCarUnit`, `ReleaseSpawnedPatrolUnits`.

Keep in `NpcBrainModule.cs`: all consts, static readonly arrays, fields, ctor, `Name`, `IntervalMs`, `CurrentStatusSnapshot`, `CurrentContextPrompt`, `ShouldAllowNaturalWanted`, `IsProtectedBlipHandle`, `NotifyCreatorPauseTick`, `OnSandboxEnter`, `OnSandboxExit`, `Update`, `RunNpcTick`, `ResetRuntimeState`.

- [ ] **Step 3: Split off BOLO pursuit + patrol rotation**

Create `NpcBrainModule.Pursuit.cs` (`public sealed partial class NpcBrainModule`, `namespace EvoV.AI`) and move: `MaintainBoloPursuitUnits`, `MaintainBoloPatrolUnits`, `UpdatePatrolFootSweep`, `AdvanceAndDispatchFootWaypoint`.

- [ ] **Step 4: Split off evasion + DPO patrol**

Create `NpcBrainModule.Evasion.cs` and move: `EngageFootPursuitOrEvasion`, `DispatchCarEvasionSearch`, `DispatchFootEvasionSearch`, `MaintainDpoPatrol`.

- [ ] **Step 5: Split off crime/witness**

Create `NpcBrainModule.Crime.cs` and move: `ScanNearbyPeds`, `HasPedClearSightToPlayer`, `HandleExtortionAndPrompt`, `ProcessSurrenderedDropTimers`, `DetectDirectPlayerCrimes`, `TriggerCrimeReport`, `BuildWitnessCandidates`, `DispatchPendingNpcTasks`.

- [ ] **Step 6: Split off blips/snapshot/lookups**

Create `NpcBrainModule.Blips.cs` and move: `SyncWitnessAndBoloBlips`, `AttachPatrolCopBlip`, `RemoveCopBlip`, `CapturePlayerSnapshot`, `BuildActiveWitnessObservation`, `FindWitnessForIntimidation`, `FindClosestEligibleExtortionTarget`, `HasNearbyAlliesOrCops`, `IsHoldingFirearm`, `IsPedHandleAlive`, `EnsureHashesInitialized`.

- [ ] **Step 7: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: build `0 errors`; tests all pass (the test project does not link `NpcBrainModule.cs`, so this task is verified by the main build only — tests guard the rest of the solution).

- [ ] **Step 8: Verify line counts**

Run: `wc -l src/EvoV/AI/NpcBrainModule*.cs`
Expected: every file ≤ 520 lines.

- [ ] **Step 9: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule*.cs
git commit -m "refactor(ai): split NpcBrainModule into partial files by concern

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 2: Split `CharacterCreatorMenu.cs` (1677 lines)

**Files:**
- Modify: `src/EvoV/UI/CharacterCreatorMenu.cs`
- Create: `CharacterCreatorMenu.Menus.cs`, `CharacterCreatorMenu.Presets.cs`, `CharacterCreatorMenu.Events.cs`, `CharacterCreatorMenu.Preview.cs`, `CharacterCreatorMenu.Naming.cs`, `CharacterCreatorMenu.Options.cs` (all in `src/EvoV/UI/`)

**Interfaces:**
- Consumes: nothing new.
- Produces: `public sealed partial class CharacterCreatorMenu : ICreatorStudioHost` (base list on `CharacterCreatorMenu.cs`).

- [ ] **Step 1: Baseline build green** (same command as Task 1 Step 1).

- [ ] **Step 2: Mark partial and split menu builders**

`CharacterCreatorMenu.cs` → `public sealed partial class CharacterCreatorMenu`. Create `CharacterCreatorMenu.Menus.cs` and move: `RebuildRootItems`, `BuildHeritageMenu`, `BuildMorphMenu`, `BuildHairOverlaysMenu`, `BuildClothingMenu`, `CreateCyclicIntItem`.

Keep in `CharacterCreatorMenu.cs`: consts, static readonly slot arrays, all fields, ctor, `RootMenu`, `IsOpen`, `OpenForNewProfile`, `OpenForEdit`, `Dismiss`, `Update`, `BeginCameraAndMenuSession`, `CancelSession`.

- [ ] **Step 3: Split off preset data tables**

Create `CharacterCreatorMenu.Presets.cs` and move `BuildSpawnOptions`, `BuildPresetOptions` (the large preset table).

- [ ] **Step 4: Split off events**

Create `CharacterCreatorMenu.Events.cs` and move: `OnNameItemActivated`, `OnGenderChanged`, `OnPresetChanged`, `OnCameraZoomChanged`, `OnConfirmActivated`, `FinishSessionAndCloseCamera`, `ClearSessionCallbacks`.

- [ ] **Step 5: Split off preview/limits/focus**

Create `CharacterCreatorMenu.Preview.cs` and move: `ApplyModelAndAppearancePreview`, `ApplyWorkingAppearanceToPed`, `RefreshDynamicLimitsAndSyncUi`, `SyncActiveOverlayControls`, `GetActiveOverlayMaxTints`, `RefreshPresetOptions`, `SetFocusAndSyncUi`, `IsAnyCreatorMenuVisible`, `HideAllCreatorMenus`.

- [ ] **Step 6: Split off naming**

Create `CharacterCreatorMenu.Naming.cs` and move: `SuggestDefaultName`, `GenerateUniqueProfileId`, `CollectExistingProfileIds`.

- [ ] **Step 7: Split off nested option structs**

Create `CharacterCreatorMenu.Options.cs` and move the nested types: `SpawnPresetOption`, `PresetOption`, `CameraFocusOption`, `OverlaySlotInfo`, `ClothingSlotInfo`, `PropSlotInfo`, `PercentStep`, `MorphStep`, `OverlayStyleOption`, `PropDrawableOption`.

- [ ] **Step 8: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: `0 errors`, all pass.

- [ ] **Step 9: Verify line counts**

Run: `wc -l src/EvoV/UI/CharacterCreatorMenu*.cs`
Expected: every file ≤ 520 lines.

- [ ] **Step 10: Commit**

```bash
git add src/EvoV/UI/CharacterCreatorMenu*.cs
git commit -m "refactor(ui): split CharacterCreatorMenu into partial files

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 3: Split `EvoVNatives.cs` (1466 lines)

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs`
- Create: `EvoVNatives.Controls.cs`, `EvoVNatives.WantedBlips.cs`, `EvoVNatives.World.cs`, `EvoVNatives.PedTasks.cs`, `EvoVNatives.Vehicles.cs` (all in `src/EvoV/GameBridge/`)

**Interfaces:**
- Consumes: nothing new.
- Produces: `public static partial class EvoVNatives` (all parts `partial`). Every `public static` wrapper keeps its exact signature; `private static` helpers stay `private static` in whichever part now holds them. Each `private const ulong HashX` must move to the **same file** as the wrapper(s) that use it.

- [ ] **Step 1: Baseline build green.**

- [ ] **Step 2: Mark partial and keep ped-appearance wrappers in the root file**

`EvoVNatives.cs` → `public static partial class EvoVNatives`; keep the class doc comment, the `using` directives, and the ped-appearance block: hashes `HashSetPedHeadBlendData … HashGetPedHeadOverlayNum`, and methods `SetPedHeadBlendData`, `SetPedMicroMorph`, `SetPedHairTint`, `SetHeadBlendEyeColor`, `SetPedHeadOverlay`, `SetPedHeadOverlayTint`, `SetPedComponentVariation`, `SetPedDefaultComponentVariation`, `SetPedPropIndex`, `ClearPedProp`, `IsPedComponentVariationValid`, `GetNumDrawableVariations`, `GetNumTextureVariations`, `GetNumPropDrawableVariations`, `GetNumPropTextureVariations`, `GetNumHairTints`, `GetNumMakeupTints`, `GetPedHairTintColor`, `GetPedMakeupTintColor`, `ClampByte`, `GetHeadOverlayNum`.

- [ ] **Step 3: Split off controls/switch/script**

Create `EvoVNatives.Controls.cs` and move hashes `HashDisableControlAction … HashGetNumberOfThreadsRunningScriptWithThisHash` with methods `DisableControlAction`, `EnableControlAction`, `DisableAllControlActions`, `IsDisabledControlJustPressed`, `IsDisabledControlPressed`, `IsPlayerSwitchInProgress`, `StopPlayerSwitch`, `ClearCodeRequestedAutosave`, `PauseDeathArrestRestart`, `IgnoreNextRestart`, `SetFadeOutAfterDeath`, `SetFadeOutAfterArrest`, `SetMissionFlag`, `SetRandomEventFlag`, `TerminateAllScriptsWithThisName`, `GetNumberOfThreadsRunningScriptWithThisHash`.

- [ ] **Step 4: Split off wanted/blips/density**

Create `EvoVNatives.WantedBlips.cs` and move hashes `HashSetMaxWantedLevel … HashSetParkedVehicleDensityMultiplierThisFrame` with methods `SetMaxWantedLevel`, `GetPlayerId`, `ClearPlayerWantedLevel` (both overloads), `GetFirstBlipInfoId`, `GetNextBlipInfoId`, `DoesBlipExist`, `GetBlipSprite`, `GetBlipInfoIdDisplay`, `SetBlipDisplay`, `SetPedDensityMultiplierThisFrame`, `SetScenarioPedDensityMultiplierThisFrame`, `SetVehicleDensityMultiplierThisFrame`, `SetRandomVehicleDensityMultiplierThisFrame`, `SetParkedVehicleDensityMultiplierThisFrame`.

- [ ] **Step 5: Split off world/streaming/stats/interiors**

Create `EvoVNatives.World.cs` and move hashes `HashResurrectPed … HashLoadScene` with methods `ResurrectPed`, `ReviveInjuredPed`, `NetworkResurrectLocalPlayer`, `IsPedInjured`, `IsPlayerDead` (both), `SetEntityCoordsNoOffset`, `SetEntityHeading`, `SetEntityHealth`, `ClearPedTasksImmediately`, `ClearPedTasks`, `ResetPedVisibleDamage`, `ClearPedBloodDamage`, `RequestCollisionAtCoord`, `GiveWeaponComponentToPed`, `DoesWeaponTakeWeaponComponent`, `SetPedAmmo`, `DrawLightWithRange`, `HideHudComponentThisFrame`, `RequestModel`, `HasModelLoaded`, `SetPlayerModel`, `SetModelAsNoLongerNeeded`, `ForceGameStatePlaying`, `SetPauseMenuActive`, `DisplayHud`, `DisplayRadar`, `SetMinimapHideFow`, `HasCollisionLoadedAroundEntity`, `TryStatGetInt`, `StatSetInt`, `StatSetBlockSaves`, `SetPlayerCanCollectDroppedMoney`, `SetAmbientPedsDropMoney`, `GetInteriorAtCoords`, `PinInteriorInMemory`, `UnpinInterior`, `IsInteriorReady`, `RefreshInterior`, `LoadScene`.

- [ ] **Step 6: Split off ped tasks/LOS/money/blips-create**

Create `EvoVNatives.PedTasks.cs` and move hashes `HashGetEntityPlayerIsFreeAimingAt … HashSetPedAsCop` with methods `TryGetEntityPlayerIsFreeAimingAt`, `IsPlayerFreeAiming`, `IsPlayerTargetingAnything`, `GetPedType`, `GetPedRelationshipGroupHash`, `GetPedDrawableVariation`, `GetPedTextureVariation`, `GetPedPropIndex`, `GetPedPropTextureIndex`, `GetNameOfZone`, `SetPedMoney`, `CreateMoneyPickups`, `IsPedShooting`, `IsPedJacking`, `HasEntityClearLosToEntityInFront`, `HasEntityClearLosToEntityAdjustForCover`, `TaskHandsUp`, `TaskReactAndFleePed`, `TaskUseMobilePhoneTimed`, `TaskGoToCoordAnyMeans`, `TaskFollowNavMeshToCoord`, `TaskCombatPed`, `GetVehicleColours`, `GetVehicleNumberPlateText`, `CreatePed`, `TryGetClosestVehicleNode`, `TryGetSafeCoordForPed`, `SetPlayerWantedLevel`, `SetPlayerWantedLevelNow`, `GetPlayerWantedLevel`, `GetPlayerWantedCentrePosition`, `ArePlayerStarsGreyedOut`, `SetPedAsNoLongerNeeded`, `AddBlipForEntity`, `AddBlipForRadius`, `SetBlipSprite`, `SetBlipColour`, `SetBlipAlpha`, `RemoveBlip`, `GetHashKey`, `GiveWeaponToPed`, `SetPedAsCop`.

- [ ] **Step 7: Split off vehicles + realism/combat**

Create `EvoVNatives.Vehicles.cs` and move hashes `HashCreateVehicle … HashSetPedVisualFieldMaxAngle` with methods `CreateVehicle`, `SetPedIntoVehicle`, `TaskEnterVehicle`, `TaskLeaveVehicle`, `TaskVehicleDriveToCoordLongrange`, `IsPedInVehicle`, `SetVehicleSirenOn`, `SetVehicleAsNoLongerNeeded`, `SetPedRelationshipGroupHash`, `SetEntityAsMissionEntity`, `SetDriverAggressiveness`, `SetDriverAbility`, `SetPedCombatAttributes`, `SetPedCombatMovement`, `SetPedCombatRange`, `SetPedAccuracy`, `SetPedFiringPattern`, `SetPedSeeingRange`, `SetPedHearingRange`, `SetPedVisualFieldAngles`.

- [ ] **Step 8: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: `0 errors`, all pass. (Test project does not link `EvoVNatives.cs`.)

- [ ] **Step 9: Verify line counts**

Run: `wc -l src/EvoV/GameBridge/EvoVNatives*.cs`
Expected: every file ≤ 520 lines.

- [ ] **Step 10: Commit**

```bash
git add src/EvoV/GameBridge/EvoVNatives*.cs
git commit -m "refactor(gamebridge): split EvoVNatives into partial files by native group

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 4: Split `CreatorStudioUi.cs` (1058 lines)

**Files:**
- Modify: `src/EvoV/UI/CreatorStudioUi.cs`
- Create: `CreatorStudioUi.IdentityHeritage.cs`, `CreatorStudioUi.Face.cs`, `CreatorStudioUi.Hair.cs`, `CreatorStudioUi.Outfit.cs`, `CreatorStudioUi.Steppers.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `internal sealed partial class CreatorStudioUi`. `ICreatorStudioHost` interface, `StudioTab` enum, all consts and static readonly arrays stay in `CreatorStudioUi.cs`.

- [ ] **Step 1: Baseline build green.**

- [ ] **Step 2: Mark partial and split identity/heritage tabs**

`CreatorStudioUi.cs` → `internal sealed partial class CreatorStudioUi`. Create `CreatorStudioUi.IdentityHeritage.cs` and move `DrawIdentityTab`, `DrawHeritageTab`.

Keep in `CreatorStudioUi.cs`: interface, enum, consts, static readonly arrays, fields, ctor, `IsOpen`, `Open`, `Close`, `UpdateAndDraw`, `RefreshColorPalettes`, `HandleBackgroundOrbitDrag`, `DrawPanelShell`, `DrawHeader`, `DrawTabs`, `SwitchTab`, `DrawActiveTabContent`, `DrawFooterButtons`, `DrawCameraBar`, `ComputeCameraBarBounds`.

- [ ] **Step 3: Split face tab**

Create `CreatorStudioUi.Face.cs` and move `DrawFaceTab`, `DrawFaceGridPad`.

- [ ] **Step 4: Split hair tab**

Create `CreatorStudioUi.Hair.cs` and move `DrawHairTab`.

- [ ] **Step 5: Split outfit tab**

Create `CreatorStudioUi.Outfit.cs` and move `DrawOutfitTab`.

- [ ] **Step 6: Split steppers/format helper**

Create `CreatorStudioUi.Steppers.cs` and move `DrawWideStepperCard`, `DrawStepperRow`, `DrawMiniStepper`, `FormatSignedMorph`.

- [ ] **Step 7: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: `0 errors`, all pass.

- [ ] **Step 8: Verify line counts**

Run: `wc -l src/EvoV/UI/CreatorStudioUi*.cs`
Expected: every file ≤ 520 lines.

- [ ] **Step 9: Commit**

```bash
git add src/EvoV/UI/CreatorStudioUi*.cs
git commit -m "refactor(ui): split CreatorStudioUi into partial tab files

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 5: Split `CrimeWitnessAndBoloEngine.cs` (1016 lines) + update test csproj

**Files:**
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`
- Create: `src/EvoV/AI/BoloPatrolPlanner.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (add `<Compile Include>` for the new planner file)

**Interfaces:**
- Consumes: nothing new.
- Produces: `public sealed class CrimeWitnessAndBoloEngine` (unchanged, engine core only); `public readonly struct PatrolWaypoint` and `public static class BoloPatrolPlanner` moved to `BoloPatrolPlanner.cs` with identical signatures/consts.

- [ ] **Step 1: Baseline build + test green.**

- [ ] **Step 2: Move `PatrolWaypoint` and `BoloPatrolPlanner` to their own file**

Create `src/EvoV/AI/BoloPatrolPlanner.cs` with `using System;` + `using System.Collections.Generic;` (whichever the moved code needs), `namespace EvoV.AI`, and move verbatim: the `PatrolWaypoint` readonly struct (ctor + `X`/`Y`/`Z`) and the entire `BoloPatrolPlanner` static class (all consts and methods `ComputePatrolWaypoint` … `ShouldDespawnAfterDepart`). Remove them from `CrimeWitnessAndBoloEngine.cs`. Leave the engine class and its closing braces intact.

- [ ] **Step 3: Add the new file to the test project**

In `tests/EvoV.Tests/EvoV.Tests.csproj`, add alongside the existing AI links:
```xml
<Compile Include="..\..\src\EvoV\AI\BoloPatrolPlanner.cs" Link="AI\BoloPatrolPlanner.cs" />
```

- [ ] **Step 4: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: `0 errors`; all `BoloPatrolPlanner_*` tests still pass (they now compile from the new linked file).

- [ ] **Step 5: Verify line counts**

Run: `wc -l src/EvoV/AI/CrimeWitnessAndBoloEngine.cs src/EvoV/AI/BoloPatrolPlanner.cs`
Expected: both ≤ 520.

- [ ] **Step 6: Commit**

```bash
git add src/EvoV/AI/CrimeWitnessAndBoloEngine.cs src/EvoV/AI/BoloPatrolPlanner.cs tests/EvoV.Tests/EvoV.Tests.csproj
git commit -m "refactor(ai): extract BoloPatrolPlanner from CrimeWitnessAndBoloEngine

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 6: Split `EvoVScript.cs` (890 lines)

**Files:**
- Modify: `src/EvoV/EvoVScript.cs`
- Create: `src/EvoV/EvoVScript.Sandbox.cs`, `src/EvoV/EvoVScript.StorySnapshot.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `public sealed partial class EvoVScript : Script` (base list on `EvoVScript.cs`).

- [ ] **Step 1: Baseline build green.**

- [ ] **Step 2: Mark partial and split sandbox flow**

`EvoVScript.cs` → `public sealed partial class EvoVScript`. Create `EvoVScript.Sandbox.cs` and move: `HandleNewCharacterRequest`, `HandleEnterSandboxRequest`, `HandleOpenEditAppearance`, `HandleBeforeNewCharacter`, `HandleCancelNewCharacter`, `EnterSandbox`, `ExitSandbox`, `WaitForCollisionLoad`.

Keep in `EvoVScript.cs`: consts, fields, ctor, `OnTick`, `OnKeyDown`, `OnAborted`, `QueuePostMenuAction`, `OnUnhandledException`, `BuildDiagnosticContext`.

- [ ] **Step 3: Split story snapshot + misc**

Create `EvoVScript.StorySnapshot.cs` and move: `CaptureStorySnapshot`, `RestoreStorySnapshot`, `ResolveInitialProfile`, `PersistLastActiveProfileId`, `TeleportPedToProfileSpawn`, `GetToggleMenuKey`, `ParseToggleMenuKey`.

- [ ] **Step 4: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: `0 errors`, all pass.

- [ ] **Step 5: Verify line counts**

Run: `wc -l src/EvoV/EvoVScript*.cs`
Expected: every file ≤ 520 lines.

- [ ] **Step 6: Commit**

```bash
git add src/EvoV/EvoVScript*.cs
git commit -m "refactor(core): split EvoVScript into partial files

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 7: Split `MainMenuHubUi.cs` (668 lines)

**Files:**
- Modify: `src/EvoV/UI/MainMenuHubUi.cs`
- Create: `src/EvoV/UI/MainMenuHubUi.Tabs.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `internal sealed partial class MainMenuHubUi`. `HubTab` enum, `IMainMenuHubHost` interface, consts, fields, and `CachedProfileCard` stay in `MainMenuHubUi.cs`.

- [ ] **Step 1: Baseline build green.**

- [ ] **Step 2: Mark partial and split tab renderers**

`MainMenuHubUi.cs` → `internal sealed partial class MainMenuHubUi`. Create `MainMenuHubUi.Tabs.cs` and move: `DrawCharactersTab`, `DrawWorldSettingsTab`, `DrawDebugTab`, `DrawToggleRow`.

Keep in `MainMenuHubUi.cs`: enum, interface, consts, static readonly arrays, fields, ctor, `IsOpen`, `Open`, `Close`, `RefreshProfiles`, `UpdateAndDraw`, `DrawHeader`, `DrawQuickActionBanner`, `DrawTabs`, `DrawFooter`, `CachedProfileCard`.

- [ ] **Step 3: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: `0 errors`, all pass.

- [ ] **Step 4: Verify line counts**

Run: `wc -l src/EvoV/UI/MainMenuHubUi*.cs`
Expected: every file ≤ 520 lines.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/UI/MainMenuHubUi*.cs
git commit -m "refactor(ui): split MainMenuHubUi tab renderers into partial file

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 8: Split `PedCashPickupTracker.cs` (571 lines) + update test csproj

**Files:**
- Modify: `src/EvoV/Survival/PedCashPickupTracker.cs`
- Create: `src/EvoV/Survival/PedCashPickupModels.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (add `<Compile Include>` for the new models file)

**Interfaces:**
- Consumes: nothing new.
- Produces: `PedCashObservation`, `PickupPropObservation`, `CashPickupTickResult` move to `PedCashPickupModels.cs` with identical public shape; `PedCashPickupTracker` keeps its full API.

- [ ] **Step 1: Baseline build + test green.**

- [ ] **Step 2: Move the observation/result types out**

Create `src/EvoV/Survival/PedCashPickupModels.cs` with `using System.Collections.Generic;`, `namespace EvoV.Survival`, and move verbatim: `PedCashObservation` struct, `PickupPropObservation` struct, `CashPickupTickResult` class. Remove them from `PedCashPickupTracker.cs`, leaving `PedCashPickupTracker` and its nested entry classes intact.

- [ ] **Step 3: Add the new file to the test project**

In `tests/EvoV.Tests/EvoV.Tests.csproj`, add next to the existing `PedCashPickupTracker.cs` link:
```xml
<Compile Include="..\..\src\EvoV\Survival\PedCashPickupModels.cs" Link="Survival\PedCashPickupModels.cs" />
```

- [ ] **Step 4: Build and test**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release && dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: `0 errors`, all pass (survival tests still compile against the moved types).

- [ ] **Step 5: Verify line counts**

Run: `wc -l src/EvoV/Survival/PedCashPickup*.cs`
Expected: both ≤ 520.

- [ ] **Step 6: Commit**

```bash
git add src/EvoV/Survival/PedCashPickupTracker.cs src/EvoV/Survival/PedCashPickupModels.cs tests/EvoV.Tests/EvoV.Tests.csproj
git commit -m "refactor(survival): extract cash pickup model types

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Task 9: Split `WitnessAndBoloTests.cs` (742 lines)

**Files:**
- Modify: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`
- Create: `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs`, `WitnessAndBoloTests.Dpo.cs`, `WitnessAndBoloTests.Match.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `public sealed partial class WitnessAndBoloTests` in `namespace EvoV.Tests.AI`. The `MakeFootAppearance` / `MakeVehicleAppearance` / `Distance2D` helpers stay in `WitnessAndBoloTests.cs` and are used by all parts.

- [ ] **Step 1: Baseline test green.**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: all pass.

- [ ] **Step 2: Mark partial and split planner tests**

`WitnessAndBoloTests.cs` → `public sealed partial class WitnessAndBoloTests`. Create `WitnessAndBoloTests.Planner.cs` (same `using`s, `namespace EvoV.Tests.AI`, `public sealed partial class WitnessAndBoloTests`) and move every test whose name starts with `BoloPatrolPlanner_` (11 tests) verbatim.

- [ ] **Step 3: Split DPO/pursuit/state tests**

Create `WitnessAndBoloTests.Dpo.cs` and move: `DpoBulletin_RollNpcReport_RespectsChance`, `DpoBulletin_ShouldClear_WhenAppearanceChangesEnough`, `HotPursuit_Lost_TransitionsToSearching_PreservesBoloAndLastSeenLkp`, `HotPursuit_EvasionFreezesLastSeen_InsteadOfUsingEscapeLocation`, `HotPursuit_IgnoresZeroSpottedCoord_AndFallsBackToPlayerPosWhenSeen`, `Searching_Timeout_ActivatesDpo_AndClearsUnits`, `DpoActive_CopSightingMatch_RetriggersHotPursuit`, `DpoActive_AfterFiveMinutes_DeactivatesButPersists`, `WantedDisabled_ClearsExistingDpo_EvenWhenIdle`, `HotPursuit_LostWithoutPositiveWanted_BailsToIdle_NoDpo`, `DpoActive_AppearanceChanged_ClearsRecord`, `NpcReport_MatchingDpo_SetsFastEscalation_AndWidensCopRecognition`.

- [ ] **Step 4: Split match/report tests**

Create `WitnessAndBoloTests.Match.cs` and move: `ReportCrime_WithNoWitnesses_LeavesBoloIdleAndSuppressesWanted`, `WitnessGraceWindow_CompletesToInvestigating_OrCancelsOnIntimidateEscapeOrDeath`, `EnableWantedFalse_StillRunsWitnessReportTimer_ButDoesNotStartPoliceBolo`, `DirectCopWitness_SkipsWitnessTimerAndTriggersImmediateHotPursuit`, `EvaluateAppearanceMatch_EnforcesMaskOutfitVehicleAndCloseRangeRules`, `Investigating_PausesDuringCreatorOpen_AndRefreshesOnNewWitnessReport`, `EvaluateAppearanceMatch_RejectsNegativeAndInfiniteDistances`, `Investigating_NotifiesDisguiseMissedOncePerCopPerCycle_WithoutSpammingEveryTick`, `InvestigationExpired_TrueOnlyOnTimeout_NotOnWantedDisable`, `EvaluateAppearanceMatch_FastEscalation_WidensDistanceAndThreshold`.

- [ ] **Step 5: Test**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: same total test count as baseline, all pass. If the count dropped, a test was lost in a move — fix before committing.

- [ ] **Step 6: Verify line counts**

Run: `wc -l tests/EvoV.Tests/AI/WitnessAndBoloTests*.cs`
Expected: every file ≤ 520 lines.

- [ ] **Step 7: Commit**

```bash
git add tests/EvoV.Tests/AI/WitnessAndBoloTests*.cs
git commit -m "test(ai): split WitnessAndBoloTests into partial files

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Final Verification (after all tasks)

- [ ] Run the full pipeline: `./tools/build.sh`
  Expected: unit tests pass, `Build succeeded: .../EvoV.dll`.
- [ ] Confirm no file over 520 lines remains: `find src tests -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' -exec wc -l {} + | sort -rn | awk '$1>520 && $2!="total"'`
  Expected: no output.
