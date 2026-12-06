# Centered 2D RP Hub UI (F7 Main Menu) & Shared UI Primitives Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the `F7` LemonUI `NativeMenu` in `EvoVMainMenu` with a centered `820x620` Obsidian + Teal 2D RP Hub (`MainMenuHubUi`) over a dimmed backdrop, backed by shared zero-GC 2D rendering and selective cursor isolation primitives (`EvoVUiPrimitives`) reused by both `CreatorStudioUi` and `MainMenuHubUi`.

**Architecture:** Extract pure-C# layout math, scroll bounds, density quantization, and profile card summary formatting into `MainMenuHubMath.cs` (unit-tested in `EvoV.Tests`). Factor shared `DESIGN.md` palette tokens, selective control blocking (preserving `Control.CursorX`/`CursorY`), and zero-GC `ScaledRectangle`/`ScaledText` draw helpers into `EvoVUiPrimitives.cs`, refactor `CreatorStudioUi.cs` onto it without changing appearance/behavior, then implement `MainMenuHubUi.cs` and wire `EvoVMainMenu` + `EvoVScript` (`Update()`, `IsOpen`, `Close()`).

**Tech Stack:** C# (`.NET Framework 4.8`, `net48`, `x64`), `ScriptHookVDotNet3.dll` (SHVDNE `v1.1.0.6`), `LemonUI.SHVDN3.dll` (`v2.2`), xUnit (`EvoV.Tests` on `net10.0`).

**Spec:** [2026-12-06-main-menu-hub-ui-design.md](file:///home/w4nn/Projects/EvoV/docs/superpowers/specs/2026-12-06-main-menu-hub-ui-design.md)

## Global Constraints
- Target runtime: Grand Theft Auto V Enhanced (`GTA5_Enhanced.exe`, Gen9), SHVDNE `v1.1.0.6`, LemonUI `v2.2`, Single-Player only.
- Follow `DESIGN.md` color tokens, `1080p` scaled grid, `ChaletComprimeCologne`/`ChaletLondon` fonts, ASCII-only button/arrow labels (`Up`/`Dn`, `Close`), and zero per-frame allocations.
- Never call `DisableAllControlActions(0)`; leave `Control.CursorX` and `Control.CursorY` enabled and guard opens with `_waitAcceptRelease`.
- Do not allow deleting the active Sandbox character; require 2-click confirmation (`[ Confirm? ]`) for deleting inactive profiles, and reset confirmation on tab switch, card deselect, or Hub close.
- Every commit includes `Co-authored-by: Gemini <gemini@google.com>` per `AGENT.md`.

## Review Focus
- **Non-finite or extreme aspect ratio inputs in `ComputeCenteredBounds`** (`NaN`, `0`, ultrawide `21:9`, narrow `4:3`) -> `MainMenuHubMath.ComputeCenteredBounds` sanitizes aspect ratio and centers cleanly without negative coordinates (pinned in Task 1).
- **Floating-point drift or out-of-range `PedDensity`/`VehicleDensity` slider values** (`< 0`, `> 1`, `NaN`, `0.30000004`) -> `MainMenuHubMath.QuantizeDensity` clamps to `[0.0f..1.0f]` and rounds cleanly to `0.1` steps (pinned in Task 1).
- **Accidental profile deletion or deleting active Sandbox character** -> `MainMenuHubUi` disables `Delete` on active Sandbox card, requires 2 clicks (`[ Confirm? ]`) on inactive cards, and clears `_pendingDeleteProfileId` on tab switch/close/scroll (pinned in Task 3).
- **Cursor freeze, click-through on open, or right-click accidentally closing F7 Hub** -> `EvoVUiPrimitives` preserves `CursorX`/`CursorY`, `MainMenuHubUi` ignores `CursorCancel`, and `_waitAcceptRelease` blocks first-frame held clicks (pinned in Task 2 & Task 3).
- **Stale profile list or disk I/O spam every frame** -> `MainMenuHubUi` caches `_cachedProfiles` on `Open()` and `RefreshProfiles()` after mutations rather than reading JSON on every tick (pinned in Task 3).

---

### Task 1: Pure-C# `MainMenuHubMath.cs` & Unit Tests

**Files:**
- Create: `src/EvoV/UI/MainMenuHubMath.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj`
- Modify: `tests/EvoV.Tests/UI/UiHelpersTests.cs`

**Interfaces:**
- Consumes: `EvoV.Core.CharacterProfile`, `EvoV.UI.HudFormatter`
- Produces:
  - `public static class MainMenuHubMath`:
    - `public const float HubWidth = 820f;`
    - `public const float HubHeight = 620f;`
    - `public static (float ScreenW, float CardX, float CardY, float CardW, float CardH) ComputeCenteredBounds(float aspectRatio)`
    - `public static int ComputeTotalRows(int itemCount, int columns)`
    - `public static int ClampScrollRow(int scrollRow, int totalRows, int visibleRows)`
    - `public static float QuantizeDensity(float value)`
    - `public static string FormatProfileMetaLine(CharacterProfile profile)`

- [ ] **Step 1: Link `MainMenuHubMath.cs` in `tests/EvoV.Tests/EvoV.Tests.csproj` and add failing unit tests in `tests/EvoV.Tests/UI/UiHelpersTests.cs`**

Add `<Compile Include="..\..\src\EvoV\UI\MainMenuHubMath.cs" Link="UI\MainMenuHubMath.cs" />` to `EvoV.Tests.csproj` and add tests in `UiHelpersTests.cs`:
- `ComputeCenteredBounds_HandlesStandardUltrawideAndInvalidAspectRatios` (`16/9 -> ScreenW ~ 1920, CardX ~ 550, CardY = 230`; `21/9 -> centered`; `NaN/0 -> clamped safe aspect >= 1.0f` and `CardX >= 0`)
- `ComputeTotalRows_And_ClampScrollRow_HandleEmptyExactAndOverflowCounts` (`(0,2)->0`, `(1,2)->1`, `(4,2)->2`, `(5,2)->3`; `ClampScrollRow` clamps to `[0, max(0, totalRows - visibleRows)]`)
- `QuantizeDensity_ClampsRoundsToTenthsAndSanitizesNonFinite` (`-0.2f -> 0f`, `0.74f -> 0.7f`, `0.76f -> 0.8f`, `1.5f -> 1.0f`, `float.NaN -> 0.7f`)
- `FormatProfileMetaLine_FormatsGenderHealthArmorDeathsAndHandlesNull` (verifies `Male | HP 200 | Armor 50 | Deaths 2` and safe fallback for `null`)

- [ ] **Step 2: Run unit tests to verify RED failure**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: FAIL because `MainMenuHubMath` does not exist yet.

- [ ] **Step 3: Implement `src/EvoV/UI/MainMenuHubMath.cs`**

Implement `ComputeCenteredBounds` (`safeAspect = IsFinite(aspectRatio) ? Math.Max(1.0f, aspectRatio) : 16f / 9f`, `screenW = 1080f * safeAspect`, `cardW = Math.Min(HubWidth, screenW - 32f)`), `ComputeTotalRows`, `ClampScrollRow`, `QuantizeDensity` (`0.7f` fallback on non-finite, clamped `[0..1]`, rounded to `0.1f`), and `FormatProfileMetaLine`.

- [ ] **Step 4: Run unit tests to verify GREEN pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --verbosity normal`
Expected: PASS (`0` failures).

- [ ] **Step 5: Commit Task 1**

```bash
git add tests/EvoV.Tests/EvoV.Tests.csproj tests/EvoV.Tests/UI/UiHelpersTests.cs src/EvoV/UI/MainMenuHubMath.cs
git commit -m "feat(ui): add MainMenuHubMath layout, density, and profile card helpers with tests" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 2: Extract Shared `EvoVUiPrimitives.cs` and Refactor `CreatorStudioUi.cs`

**Files:**
- Create: `src/EvoV/UI/EvoVUiPrimitives.cs`
- Modify: `src/EvoV/UI/CreatorStudioUi.cs`

**Interfaces:**
- Consumes: `EvoVNatives`, `LemonUI.Elements.ScaledRectangle`, `LemonUI.Elements.ScaledText`, `LemonUI.Tools.GameScreen`
- Produces:
  - `internal static class EvoVUiTheme` (all `DESIGN.md` `Color` constants: `BgPanel`, `BgHeader`, `BgCard`, `BgCardHover`, `BgControl`, `BgControlHover`, `BgInset`, `AccentTeal`, `AccentTealDim`, `AccentConfirm`, `AccentConfirmHover`, `AccentCancel`, `AccentCancelHover`, `BorderSubtle`, `GridGuide`, `TextPrimary`, `TextMuted`, `TextDisabled`)
  - `internal sealed class EvoVUiCanvas`:
    - `public PointF Cursor { get; }`
    - `public bool LeftJustPressed { get; }`
    - `public bool LeftPressed { get; }`
    - `public bool ScrollUp { get; }`
    - `public bool ScrollDown { get; }`
    - `public string ActiveSliderId { get; set; }`
    - `public void BeginFrame(bool waitAcceptRelease, out bool isAcceptStillHeld)`
    - `public void ResetInputState()`
    - `public bool Hit(float x, float y, float w, float h)`
    - `public void DrawRect(float x, float y, float w, float h, Color color)`
    - `public void DrawText(string content, float x, float y, float scale, Color color, Alignment alignment, Font font)`
    - `public bool DrawPillButton(string label, float x, float y, float w, float h, bool active)`
    - `public bool DrawActionButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg)`
    - `public bool DrawCompactButton(string label, float x, float y, float w, float h, bool enabled)`
    - `public bool DrawSliderRow(string sliderId, string label, float currentValue, float min, float max, bool bipolar, int quantizeSteps, string valueText, float x, float y, float w, out float newValue)`
    - `public void DrawScrollbar(float x, float y, float h, int scroll, int maxScroll)`

- [ ] **Step 1: Implement `src/EvoV/UI/EvoVUiPrimitives.cs`**

Move the `DESIGN.md` color tokens into `EvoVUiTheme`, selective `DisabledControls` (all `Control` values except `CursorX` & `CursorY`) + `BeginFrame` input polling into `EvoVUiCanvas`, and the reusable zero-GC `DrawRect`, `DrawText`, button, slider, and scrollbar primitives into `EvoVUiCanvas`.

- [ ] **Step 2: Refactor `src/EvoV/UI/CreatorStudioUi.cs` to use `EvoVUiTheme` and `EvoVUiCanvas`**

Replace duplicate color fields, `DisabledControls`, `_rect`/`_text`, `Hit`, `DrawRect`, `DrawText`, `DrawPillButton`, `DrawActionButton`, `DrawCompactButton`, `DrawSliderRow`, and `DrawScrollbar` in `CreatorStudioUi.cs` with calls to `_ui` (`EvoVUiCanvas`) and `EvoVUiTheme`, preserving identical coordinates, colors, and behavior.

- [ ] **Step 3: Build & run unit tests via `./tools/build.sh`**

Run: `./tools/build.sh`
Expected: All `EvoV.Tests` pass and `EvoV.dll` Release builds with `0` warnings and `0` errors.

- [ ] **Step 4: Commit Task 2**

```bash
git add src/EvoV/UI/EvoVUiPrimitives.cs src/EvoV/UI/CreatorStudioUi.cs
git commit -m "refactor(ui): extract shared EvoVUiPrimitives and theme tokens for 2D UIs" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 3: Build `MainMenuHubUi.cs`, Wire `EvoVMainMenu` & `EvoVScript`, and Sync `DESIGN.md`

**Files:**
- Create: `src/EvoV/UI/MainMenuHubUi.cs`
- Modify: `src/EvoV/UI/EvoVMainMenu.cs`
- Modify: `src/EvoV/EvoVScript.cs`
- Modify: `DESIGN.md`

**Interfaces:**
- Consumes: `EvoVUiTheme`, `EvoVUiCanvas` (Task 2), `MainMenuHubMath` (Task 1), `EvoVConfig`, `CharacterProfile`, `TickScheduler`, `StorySnapshot`, `EvoVLogger`
- Produces:
  - `internal interface IMainMenuHubHost`
  - `internal sealed class MainMenuHubUi` (`IsOpen`, `Open(HubTab initialTab)`, `Close()`, `RefreshProfiles()`, `UpdateAndDraw()`)
  - `public bool EvoVMainMenu.IsOpen { get; }`
  - `public void EvoVMainMenu.Update()`
  - `public void EvoVMainMenu.Close()`

- [ ] **Step 1: Implement `src/EvoV/UI/MainMenuHubUi.cs`**

Render the centered `820x620` Hub over a full-screen dimmed backdrop (`Color.FromArgb(120, 0, 0, 0)`):
- Header (`EVOV // SANDBOX HUB`, mode badge `SANDBOX ACTIVE` / `STORY MODE`, `[ Close ]` button).
- Quick Action Banner (Active/Last character summary + `[ Enter Sandbox ]` / `[ Exit Sandbox ]` + `[ Edit Appearance ]`).
- 3 Tabs (`Characters`, `World Settings`, `Debug & Diagnostics`):
  - `Characters`: `[ + New Character ]` button, profile counter, `Up`/`Dn` + mouse wheel scrolling, 2-column profile cards (`Name`, `Gender • Cash`, `MainMenuHubMath.FormatProfileMetaLine`, `[ Play ]`/`[ Switch ]` or `[ ACTIVE ]`, `[ Delete ]` -> 2-click `[ Confirm? ]` reset on tab change/close/scroll).
  - `World Settings`: `Ped Density` & `Vehicle Density` draggable sliders (`quantizeSteps: 10`, `MainMenuHubMath.QuantizeDensity`), `Police / Wanted Level` toggle card.
  - `Debug & Diagnostics`: `Verbose Debug Log` toggle, `Telemetry Overlay` toggle, `[ Dump State Snapshot to Log ]` action button.
- Ignore `CursorCancel` (right-click never closes Hub); only `[ Close ]` button or `F7` closes Hub.

- [ ] **Step 2: Refactor `src/EvoV/UI/EvoVMainMenu.cs` to host `MainMenuHubUi` and update `src/EvoV/EvoVScript.cs`**

- Replace `NativeMenu` menu visibility management in `EvoVMainMenu.cs` with `MainMenuHubUi` (`IMainMenuHubHost` implementation), preserving all constructor parameters, `ToggleVisible()`, `RefreshState()`, `IsMenuReopenSuppressed`, `BeginNewCharacterCreator()`, and adding `IsOpen`, `Update()`, `Close()`.
- On cancel from `New Character` (`!_suppressMenuReopenOnDismiss`), reopen Hub directly on `Characters` tab; on cancel from `Edit Appearance`, reopen Hub on default tab; when `HandleEnterSandboxRequest` reports no profile found, call `_mainMenu.Open(openCharactersTab: true)` (or `_mainMenu.ShowCharactersTab()`).
- In `EvoVScript.cs`: call `_mainMenu.Update()` inside `OnTick()` (after `_creatorMenu.Update()`), and call `_mainMenu.Close()` in `OnAborted()` cleanly. Ensure `HandleEnterSandboxRequest` opens `_mainMenu` cleanly instead of `RootMenu.Visible = true` (or keep `RootMenu` synchronized/deprecated cleanly if any reference remains).
- Update `DESIGN.md` Section 4 to document the Centered Modal Hub (`820x620` + dimmed backdrop `alpha 120`) standard alongside the Left Side Panel.

- [ ] **Step 3: Build & run full test suite via `./tools/build.sh`**

Run: `./tools/build.sh`
Expected: All `EvoV.Tests` pass (`0` failures) and `src/EvoV/bin/Release/EvoV.dll` builds cleanly (`0` warnings, `0` errors).

- [ ] **Step 4: Commit Task 3**

```bash
git add src/EvoV/UI/MainMenuHubUi.cs src/EvoV/UI/EvoVMainMenu.cs src/EvoV/EvoVScript.cs DESIGN.md
git commit -m "feat(ui): replace F7 NativeMenu with centered 2D RP Hub matching DESIGN.md" -m "Co-authored-by: Gemini <gemini@google.com>"
```
