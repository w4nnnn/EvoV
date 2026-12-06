# Character Creator RP Studio UI, Mugshot Room & Safe Entry Flow Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the throwaway character creator UI prototype with a responsive RP-style 2D Studio UI featuring a 2D face morph grid, `Randomize` button, temporary `Lepas Baju` body preview, safe queued Mugshot Room entry/exit transitions for `New Character`, and fixed mouse cursor input for both `New Character` and `Edit Appearance`.

**Architecture:** Extract pure math, 2D face grid zone definitions, gender-safe appearance randomization, and undress-preview component definitions into `CreatorStudioMath.cs` (unit-tested on `net10.0`). Isolate Mugshot interior pinning, collision/scene loading, and fallback positioning inside `CreatorStudioEnvironment.cs`, route `New Character` transitions through `EvoVScript.QueuePostMenuAction` outside LemonUI's `ObjectPool.Process()`, and render the zero-GC 2D Studio UI in `CreatorStudioUi.cs` using selective `Control` disabling so `Control.CursorX`/`CursorY` stay active.

**Tech Stack:** C# (`.NET Framework 4.8`, `net48`, `x64`), `ScriptHookVDotNet3.dll` (SHVDNE `v1.1.0.6`), `LemonUI.SHVDN3.dll` (`v2.2`), xUnit (`EvoV.Tests` on `net10.0`).

**Spec:** [2026-12-06-character-creator-ui-design.md](file:///home/w4nn/Projects/EvoV/docs/superpowers/specs/2026-12-06-character-creator-ui-design.md)

## Global Constraints
- Target runtime: Grand Theft Auto V Enhanced (`GTA5_Enhanced.exe`, Gen9), SHVDNE `v1.1.0.6`, LemonUI `v2.2`, Single-Player only.
- Target hardware: GTX 1650 4GB / i3-12100F — zero per-frame object allocations in 2D UI drawing; cache tint palettes on `Open()`.
- Verified Gen9 natives only (`context/gta5-nativedb-data/natives_gen9.json`): never call `Model.Request` / `Script.Yield()` inside `ObjectPool.Process()`, and never disable `Control.CursorX` or `Control.CursorY` while the cursor UI is active.
- Keep `Profile.Name` and `Profile.Id` immutable in `Edit Appearance`, keep Heritage parent labels as numeric IDs (`0..45`), and never mutate saved outfit `Components`/`Props` during temporary `Lepas Baju` preview.
- Every commit includes `Co-authored-by: Gemini <gemini@google.com>` per `AGENT.md`.

## Review Focus
- **Non-finite or out-of-range 2D Grid cursor input** (`NaN`, `< 0`, `> 1`) -> `CreatorStudioMath` clamps normalized inputs to `[0..1]` and morph outputs to `[-1..+1]` quantized to `0.05` (pinned in Task 1).
- **`Randomize` producing cross-gender overlays or invisible torsos** (e.g., lipstick on male, beard on female, mismatched `Top`/`Torso`) -> `CreatorStudioMath.GenerateRandomAppearance` disables cross-gender overlays and selects outfit components/props from `CreatorPresets` for the active gender (pinned in Task 1).
- **`Lepas Baju` preview leaking into `_workingAppearance` or persisted JSON** -> `GetUndressPreviewOverrides` returns a separate preview dictionary/copy without mutating the source `CharacterAppearance` (pinned in Task 1 & Task 4).
- **Clicking `New Character` from Story Mode freezing inside `ObjectPool.Process()` or falling through an unloaded Mugshot interior** -> `EvoVMainMenu` queues new-character entry via `QueuePostMenuAction` with `Screen.FadeOut` / `Screen.FadeIn`, and `CreatorStudioEnvironment` polls `IS_INTERIOR_READY` with a bounded timeout and falls back safely if `interior == 0` (pinned in Task 3).
- **Initial click-through or frozen mouse cursor on Studio open** -> `CreatorStudioUi` selectively disables gameplay/camera/click controls while leaving `CursorX` and `CursorY` enabled, and waits for `CursorAccept` release on open before processing clicks (pinned in Task 4).

---

### Task 1: Pure C# Studio Math, 2D Face Grid Zones, Randomizer & Unit Tests

**Files:**
- Create: `src/EvoV/UI/CreatorStudioMath.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj`
- Modify: `tests/EvoV.Tests/UI/UiHelpersTests.cs`

**Interfaces:**
- Consumes: `EvoV.Core.CharacterGender`, `EvoV.Core.CharacterAppearance`, `EvoV.Character.AppearanceDataValidator`, `EvoV.Character.CreatorPresets`
- Produces:
  - `public readonly struct FaceGridZone` (`Id`, `Label`, `XAxisLabel`, `YAxisLabel`, `XMorphIndex`, `YMorphIndex`)
  - `public static class CreatorStudioMath`:
    - `public static IReadOnlyList<FaceGridZone> FaceGridZones { get; }`
    - `public static IReadOnlyList<int> FineSliderMorphIndices { get; }`
    - `public static float MapNormalizedToMorph(float norm01)`
    - `public static float MapMorphToNormalized(float morph)`
    - `public static int WrapIndex(int value, int count)`
    - `public static CharacterAppearance GenerateRandomAppearance(CharacterGender gender, int maxHairDrawables, int maxHairTextures, int maxHairTints, int maxMakeupTints, Random rng)`
    - `public static IReadOnlyDictionary<int, (int DrawableId, int TextureId)> GetUndressUpperBodyOverrides(CharacterGender gender)`

- [ ] **Step 1: Add `CreatorStudioMath.cs` link to `tests/EvoV.Tests/EvoV.Tests.csproj` and write failing unit tests in `tests/EvoV.Tests/UI/UiHelpersTests.cs`**

Add `<Compile Include="..\..\src\EvoV\UI\CreatorStudioMath.cs" Link="UI\CreatorStudioMath.cs" />` to `tests/EvoV.Tests/EvoV.Tests.csproj`, and add tests in `tests/EvoV.Tests/UI/UiHelpersTests.cs`:
- `MapNormalizedToMorph_ClampsQuantizesAndSanitizesNonFinite` (`0f -> -1f`, `0.5f -> 0f`, `1f -> 1f`, `float.NaN -> 0f`, `-2f -> -1f`, `2f -> 1f`, round-trips cleanly with `MapMorphToNormalized`)
- `FaceGridZones_And_FineSliderMorphIndices_CoverAllTwentyMorphsWithoutDuplicates` (assert union covers `0..19` exactly once each)
- `GenerateRandomAppearance_RespectsGenderOverlaysBoundsAndValidOutfit` (test both `Male` and `Female`, verify `HairDrawable < maxHairDrawables`, `HairColor < maxHairTints`, `MicroMorphs` within `[-0.75f, 0.75f]`, Male has `Makeup(4)/Blush(5)/Lipstick(8)` disabled `255`, Female has `FacialHair(1)/ChestHair(10)` disabled `255`, and outfit matches a preset from `CreatorPresets.GetPresets(gender)`)
- `GetUndressUpperBodyOverrides_CoversUpperBodySlotsForBothGenders` (verify slots `11, 8, 3, 7` returned without mutating any `CharacterAppearance`)

- [ ] **Step 2: Run unit tests to verify they fail**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: FAIL because `CreatorStudioMath` does not exist yet.

- [ ] **Step 3: Implement `src/EvoV/UI/CreatorStudioMath.cs`**

Implement `FaceGridZone` and `CreatorStudioMath` covering the 6 paired 2D facial zones (`Nose Tip`: `0` × `1`; `Nose Bridge`: `2` × `4`; `Eyebrows`: `7` × `6`; `Cheekbones`: `9` × `8`; `Jaw`: `13` × `14`; `Chin`: `17` × `16`) and the 8 remaining fine sliders (`3, 5, 10, 11, 12, 15, 18, 19`), `0.05` step quantization in `MapNormalizedToMorph`, gender-filtered `GenerateRandomAppearance`, and `GetUndressUpperBodyOverrides` (`Top=15, Undershirt=15, Torso=15, Accessories=0`).

- [ ] **Step 4: Run unit tests to verify they pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --verbosity normal`
Expected: PASS (`0` failures).

- [ ] **Step 5: Commit Task 1**

```bash
git add tests/EvoV.Tests/EvoV.Tests.csproj tests/EvoV.Tests/UI/UiHelpersTests.cs src/EvoV/UI/CreatorStudioMath.cs
git commit -m "feat(ui): add CreatorStudioMath with 2D face grid zones, randomizer, and tests" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 2: Add Gen9 Interior & Input Control Natives to `EvoVNatives`

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs`

**Interfaces:**
- Produces:
  - `public static void EnableControlAction(int padIndex, int control, bool enableRelatedActions = true)` (`0x351220255D64C155UL`)
  - `public static int GetInteriorAtCoords(float x, float y, float z)` (`0xB0F7F8663821D9C3UL`)
  - `public static void PinInteriorInMemory(int interior)` (`0x2CA429C029CCF247UL`)
  - `public static void UnpinInterior(int interior)` (`0x261CCE7EED010641UL`)
  - `public static bool IsInteriorReady(int interior)` (`0x6726BDCCC1932F0EUL`)
  - `public static void RefreshInterior(int interior)` (`0x41F37C3427C75AE0UL`)
  - `public static void LoadScene(float x, float y, float z)` (`0x4448EB75B4904BDBUL`)

- [ ] **Step 1: Add verified Gen9 hash constants and static wrappers in `src/EvoV/GameBridge/EvoVNatives.cs`**

Verify each hash against `context/gta5-nativedb-data/natives_gen9.json` and guard `interior <= 0` in `PinInteriorInMemory`, `UnpinInterior`, `IsInteriorReady`, and `RefreshInterior`.

- [ ] **Step 2: Build `EvoV.csproj` (`Release`) to verify compilation**

Run: `dotnet build src/EvoV/EvoV.csproj -c Release --no-restore`
Expected: Build succeeded (`0` errors, `0` warnings).

- [ ] **Step 3: Commit Task 2**

```bash
git add src/EvoV/GameBridge/EvoVNatives.cs
git commit -m "feat(bridge): add Gen9 interior streaming and EnableControlAction wrappers" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 3: Mugshot Studio Environment & Safe Queued `New Character` Transitions

**Files:**
- Create: `src/EvoV/UI/CreatorStudioEnvironment.cs`
- Modify: `src/EvoV/UI/EvoVMainMenu.cs`
- Modify: `src/EvoV/EvoVScript.cs`
- Modify: `src/EvoV/UI/CharacterCreatorMenu.cs`

**Interfaces:**
- Consumes: `EvoVNatives` (Task 2), `EvoVLogger`
- Produces:
  - `internal sealed class CreatorStudioEnvironment`:
    - `public bool IsInMugshotRoom { get; }`
    - `public void EnterMugshotRoom(bool captureRestorePosition)`
    - `public void EnsurePedAtStudioAnchor(Ped ped)`
    - `public void ExitStudio(bool restorePosition, bool allowWait)`

- [ ] **Step 1: Implement `src/EvoV/UI/CreatorStudioEnvironment.cs`**

Manage the GTA Online Mugshot / Line-up Room (`402.89f, -996.87f, -99.00f`, heading `180.0f`):
- Optionally snapshot player's `(X, Y, Z, Heading)` before teleporting (used when cancelling `New Character` from within Sandbox).
- Call `GetInteriorAtCoords`, `PinInteriorInMemory`, `RefreshInterior`, `RequestCollisionAtCoord`, `LoadScene`, and poll `IsInteriorReady` up to `1500 ms` via `Script.Wait(50)`.
- If `interior <= 0` or readiness times out, log a warning and fall back cleanly to the player's current position with `IsPositionFrozen = true`.
- `ExitStudio(restorePosition, allowWait)` unpins `_pinnedInterior` (non-throwing, safe during `OnAborted`), restores `IsPositionFrozen = false`, and teleports back if `restorePosition` is true.

- [ ] **Step 2: Queue `New Character` through `EvoVScript.QueuePostMenuAction` with `Screen.FadeOut` / `Screen.FadeIn`**

- Update `EvoVMainMenu` to accept `Action onRequestNewCharacter = null` and invoke it inside `OnNewCharacterActivated` after `_pool.HideAll()`.
- Wire `onRequestNewCharacter: () => QueuePostMenuAction(HandleNewCharacterRequest)` in `EvoVScript.cs`.
- Implement `HandleNewCharacterRequest()` in `EvoVScript.cs`:
  - `Screen.FadeOut(TransitionFadeMs)` + `Wait(TransitionFadeMs + 50)`.
  - Call `HandleBeforeNewCharacter()`.
  - Open `_creatorMenu.OpenForNewProfile(...)` (which prepares `CreatorStudioEnvironment.EnterMugshotRoom` and switches ped to Freemode while faded out).
  - `Screen.FadeIn(TransitionFadeMs)` in `finally` if not already faded in (recover safely on error so screen never stays black).
- Ensure `HandleCancelNewCharacter()` and `EnterSandbox(..., isNewCharacter: true)` handle fade transitions and `CreatorStudioEnvironment` cleanup (`CharacterCreatorMenu.Dismiss()` passes `allowWait: !_isAborting` so `OnAborted` never calls `Wait()`).

- [ ] **Step 3: Build `EvoV.csproj` (`Release`) and run `EvoV.Tests`**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore && dotnet build src/EvoV/EvoV.csproj -c Release --no-restore`
Expected: All tests pass and Release build succeeds with `0` warnings and `0` errors.

- [ ] **Step 4: Commit Task 3**

```bash
git add src/EvoV/UI/CreatorStudioEnvironment.cs src/EvoV/UI/EvoVMainMenu.cs src/EvoV/EvoVScript.cs src/EvoV/UI/CharacterCreatorMenu.cs
git commit -m "fix(creator): queue New Character flow with fade transition and Mugshot Studio room" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 4: Graduate `CreatorStudioUi.cs` (Fix Cursor Input, Add 2D Face Grid, Randomize & `Lepas Baju`)

**Files:**
- Create: `src/EvoV/UI/CreatorStudioUi.cs`
- Delete: `src/EvoV/UI/CreatorStudioPrototypeUi.cs`
- Modify: `src/EvoV/UI/CharacterCreatorMenu.cs`

**Interfaces:**
- Consumes: `CreatorStudioMath` (Task 1), `EvoVNatives`, `CreatorCameraController`, `ICreatorStudioHost`
- Produces: `internal sealed class CreatorStudioUi` (`Open()`, `Close()`, `UpdateAndDraw()`, `IsOpen`)

- [ ] **Step 1: Create `src/EvoV/UI/CreatorStudioUi.cs` replacing `CreatorStudioPrototypeUi.cs`**

Carry over the Obsidian + Teal left panel, 5 tabs, floating bottom camera bar, 360° mouse drag orbit, and cached native hair/makeup palettes, with these spec fixes and additions:
1. **Fix Mouse Input:** Replace `DisableAllControlActions(0)` with a pre-built static `Control[]` array excluding `Control.CursorX` and `Control.CursorY` (matching `NativeMenu`), calling `EvoVNatives.DisableControlAction(0, (int)ctrl, true)` per frame plus `GameScreen.ShowCursorThisFrame()` and a `_waitAcceptRelease` flag on `Open()` so initial click never clicks through.
2. **Header Action Row:** Add **`Randomize`** and **`Lepas Baju`** toggle pills cleanly in the header alongside `Male` | `Female`.
3. **`Face` Tab 2D Grid Pad:** Add zone selector pills (`Nose Tip`, `Nose Bridge`, `Eyebrows`, `Cheekbones`, `Jaw`, `Chin`), an interactive square 2D Grid Pad (`DrawGridPad`) with axis labels, crosshair, draggable dot, and numeric X/Y readout mapped via `CreatorStudioMath.MapNormalizedToMorph`, plus scrollable fine sliders for `CreatorStudioMath.FineSliderMorphIndices` and `Reset Face Morphs`.
4. **Temporary `Lepas Baju` Preview:** Route toggle through `ICreatorStudioHost.ToggleUndressPreview()` / `IsUndressPreviewActive`; auto-disable preview when `Outfit` steppers or `Randomize` are triggered, and always clear on `Close()`.

- [ ] **Step 2: Wire `CreatorStudioUi` and host methods in `src/EvoV/UI/CharacterCreatorMenu.cs` and delete `CreatorStudioPrototypeUi.cs`**

Implement `IsUndressPreviewActive`, `ToggleUndressPreview()`, `RandomizeWorkingAppearance()`, and `ApplyWorkingAppearanceToPed()` (applying `CreatorStudioMath.GetUndressUpperBodyOverrides(_workingGender)` on the ped only when `_isUndressPreviewActive` is true, without mutating `_workingAppearance`). Also pass `useMugshotRoom: true` in `OpenForNewProfile` and `false` in `OpenForEdit`, ensuring `SetGender` keeps the ped anchored in the Mugshot Room when `IsInMugshotRoom` is true.

- [ ] **Step 3: Build & run full test suite via `./tools/build.sh`**

Run: `./tools/build.sh`
Expected: All `EvoV.Tests` pass (`0` failures) and `src/EvoV/bin/Release/EvoV.dll` builds cleanly (`0` warnings, `0` errors).

- [ ] **Step 4: Commit Task 4**

```bash
git add src/EvoV/UI/CreatorStudioUi.cs src/EvoV/UI/CharacterCreatorMenu.cs
git rm src/EvoV/UI/CreatorStudioPrototypeUi.cs
git commit -m "feat(ui): add RP Character Studio UI with fixed cursor, 2D face grid, Randomize, and body preview" -m "Co-authored-by: Gemini <gemini@google.com>"
```
