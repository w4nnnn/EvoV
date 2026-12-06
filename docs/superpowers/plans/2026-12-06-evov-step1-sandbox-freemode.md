# EvoV Step 1 (Freemode Sandbox & Hard Isolation) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build Step 1 of EvoV: an isolated GTA Online-style Freemode character framework in GTA V Enhanced with a full LemonUI Character Creator, multi-slot zero-dependency JSON auto-save persistence, Hard Story Mode script isolation, configurable world density/wanted controls, and Hardcore Survival hospital respawn.

**Architecture:** One unified `net48` assembly (`EvoV.dll`) structured around a modular `TickScheduler` that dispatches per-module intervals (`0 ms` per-frame control/HUD/density, `250 ms` death watch, `500 ms` Story Mode script sweep, `30000 ms` periodic auto-save) with exception isolation. Pure C# domain models, validators, JSON codec, math, and rules live in game-agnostic files compiled by both `EvoV.csproj` (`net48`, `x64`) and `EvoV.Tests.csproj` (`net10.0` xUnit on Linux), while `GameBridge/`, `UI/`, and `EvoVScript.cs` wrap verified Gen9 natives (`natives_gen9.json`), SHVDNE `v1.1.0.6`, and LemonUI `v2.2`.

**Tech Stack:** C# (`.NET Framework 4.8`, `net48`, `x64`), `ScriptHookVDotNet3.dll` (SHVDNE `v1.1.0.6`), `LemonUI.SHVDN3.dll` (`v2.2`), `System.Runtime.Serialization.Json.DataContractJsonSerializer`, `xUnit` on `.NET 10` (`net10.0`) for host unit testing.

**Spec:** [2026-12-06-evov-step1-sandbox-freemode-design.md](file:///home/w4nn/Projects/EvoV/docs/superpowers/specs/2026-12-06-evov-step1-sandbox-freemode-design.md)

## Global Constraints

- **Target Game & Runtime:** Grand Theft Auto V Enhanced (`GTA5_Enhanced.exe`, Gen9, Steam AppID `3240220`), ScriptHookVDotNetEnhanced `v1.1.0.6`, LemonUI `v2.2`.
- **Single Unified Assembly:** All runtime code compiles into a single `EvoV.dll` (`net48`, `x64`) deployed to `<GameDir>/scripts/EvoV.dll`; zero external NuGet runtime DLLs in `scripts/` (pure `.NET Framework 4.8` + `libs/ScriptHookVDotNet3.dll` + `libs/LemonUI.SHVDN3.dll`).
- **Single-Player Only:** Never add GTA Online hooks, bypasses, or network-session exploits.
- **Verified Gen9 APIs Only:** Every native hash must match `context/gta5-nativedb-data/natives_gen9.json` and every SHVDNE/LemonUI symbol must match `context/docs/ScriptHookVDotNet3.xml` / `context/docs/LemonUI.SHVDN3.xml` (`ped != null && ped.Exists()` guards required before ped operations). No hardcoded Legacy memory offsets.
- **Hardcore Survival Rules:** New characters start at `$0` with empty hands; auto-save only (no manual save UI); death applies Hardcore Full Penalty (nearest hospital respawn, `$0` cash, weapons cleared, appearance preserved).
- **Licensing & Attribution:** Clean-room modular implementation adapting architectural concepts from `KernelPryanic/FreemodeIdentity` (MIT) with credit and MIT notice in `README.md`; no GPLv3 code copied.

## Review Focus

- **Corrupt or truncated JSON on disk** (e.g., power loss mid-save or bad manual edit) -> `ConfigStore` and `ProfileStore` use atomic temp-file writes and quarantine/skip corrupt files without crashing `EvoVScript` (pinned in Task 2).
- **Out-of-range or NaN/invalid appearance values in JSON** (e.g., `ShapeMix = 5.0f`, negative component ID, unknown gender) -> `AppearanceDataValidator` clamps floats/indices and falls back to `mp_m_freemode_01` (pinned in Task 4).
- **Unsafe profile ID / path traversal characters** (e.g., `../bad`, empty name, duplicate slot names) -> `ProfileStore.SanitizeProfileId` strips unsafe chars and guarantees unique valid filenames (pinned in Task 2).
- **Core engine script termination vs Story script termination** -> `StoryScriptCatalog` explicitly excludes critical session scripts (`main`, `main_persistent`, `startup`) while listing story/shop/mission/phone scripts safe to terminate (pinned in Task 5).
- **Script abort or model switch race condition** (e.g., SHVDNE reloads while creator camera is active or player ped handle is regenerating) -> `EvoVScript.Aborted` restores `World.RenderingCamera`, unlocks controls, restores Story Mode snapshot, and flushes auto-save; `AppearanceService` checks `ped != null && ped.Exists()` and `IsHuman` before applying natives (pinned in Task 3 & Task 8).

---

## File Structure

### Build, Docs & Tests
- `EvoV.sln`: Solution containing `src/EvoV/EvoV.csproj` and `tests/EvoV.Tests/EvoV.Tests.csproj`.
- `src/EvoV/EvoV.csproj`: `net48` (`x64`) library project referencing `libs/ScriptHookVDotNet3.dll`, `libs/LemonUI.SHVDN3.dll`, `System.Runtime.Serialization`, `System.Windows.Forms`, and `Microsoft.NETFramework.ReferenceAssemblies`.
- `tests/EvoV.Tests/EvoV.Tests.csproj`: `net10.0` xUnit test project compiling pure-C# source files from `src/EvoV/` (no SHVDNE/LemonUI dependency).
- `tools/build.sh`: Compiles `EvoV.dll` (`Release`) and optionally copies `EvoV.dll` to `$GTA5_ENHANCED_DIR/scripts/`.
- `README.md`: Build/deploy instructions, controls (`F7`), Hardcore Sandbox overview, and MIT attribution for `KernelPryanic/FreemodeIdentity` pattern inspiration.

### `src/EvoV/Core/` (Pure C# + Framework Contracts)
- `EvoVConfig.cs`: Global settings (`ToggleMenuKey = "F7"`, `AutoSaveIntervalSeconds = 30`, `PedDensity = 0.7f`, `VehicleDensity = 0.7f`, `EnableWanted = true`, `EnableDebugLog = false`, `ShowDebugOverlay = false`, `MaxLogFileSizeKb = 1024`, `LastActiveProfileId`).
- `CharacterProfile.cs`: Multi-slot profile data contract (`Id`, `Name`, `Gender`, `Appearance`, `Cash`, `Health`, `Armor`, `SpawnX/Y/Z/Heading`, `Weapons`, `Stats`, `IsInitialized`, `CreatedUtc`, `UpdatedUtc`).
- `SpawnPresets.cs`: Selectable first-time spawn coordinates (Airport, Downtown, Sandy Shores, Paleto Bay, Vespucci Beach).
- `IEvoVModule.cs`: Module contract (`Name`, `IntervalMs`, `OnSandboxEnter()`, `OnSandboxExit()`, `Update(long nowMs)`).
- `TickScheduler.cs`: Interval dispatcher with per-module elapsed-time gating and exception isolation callback.
- `StorySnapshot.cs`: In-memory Story Mode character snapshot (model hash, coordinates, heading, health, armor) captured on Sandbox enter and restored on exit.

### `src/EvoV/Diagnostics/` (Pure C#)
- `EvoVLogger.cs`: Thread-safe rotating file logger (`scripts/EvoV/logs/evov.log`, rotates to `evov.prev.log` at `MaxLogFileSizeKb`), `LogLevel` (`Debug`, `Info`, `Warn`, `Error`), in-memory recent-entries ring buffer (last 50 entries), exception stack-trace formatting, and never-throw disk safety.

### `src/EvoV/Persistence/` (Pure C#)
- `JsonCodec.cs`: Zero-dependency `DataContractJsonSerializer` wrapper (`Serialize<T>`, `Deserialize<T>`).
- `ConfigStore.cs`: Loads/saves `config.json` with atomic write and fallback defaults on corrupt JSON.
- `ProfileStore.cs`: Multi-slot CRUD (`ListProfiles`, `LoadProfile`, `SaveProfile`, `CreateNewProfile`, `DeleteProfile`, `SanitizeProfileId`) with atomic writes and corrupt-file quarantine.

### `src/EvoV/Character/` (Pure Validator/Presets + SHVDNE Bridge)
- `AppearanceDataValidator.cs`: Pure C# validation/clamping for head blend, 20 micro-morphs, hair/eye tints, 13 head overlays, 12 component slots, 9 prop slots, and model hash lookup.
- `CreatorPresets.cs`: Default Male (`mp_m_freemode_01`) and Female (`mp_f_freemode_01`) starter appearance presets.
- `AppearanceService.cs`: Applies `CharacterAppearance` to `Ped` via `EvoVNatives` and handles safe `Player.ChangeModel` + component/overlay re-application.

### `src/EvoV/GameBridge/` (SHVDNE & Verified Gen9 Natives)
- `EvoVNatives.cs`: Thin typed wrappers around verified `natives_gen9.json` hashes (`SET_PED_HEAD_BLEND_DATA`, `SET_PED_MICRO_MORPH`, `SET_PED_HAIR_TINT`, `SET_HEAD_BLEND_EYE_COLOR`, `SET_PED_HEAD_OVERLAY`, `SET_PED_HEAD_OVERLAY_TINT`, `SET_PED_COMPONENT_VARIATION`, `SET_PED_PROP_INDEX`, `CLEAR_PED_PROP`, `TERMINATE_ALL_SCRIPTS_WITH_THIS_NAME`, `PAUSE_DEATH_ARREST_RESTART`, `IGNORE_NEXT_RESTART`, `SET_FADE_OUT_AFTER_DEATH`, `SET_FADE_OUT_AFTER_ARREST`, `RESURRECT_PED`, `REVIVE_INJURED_PED`, `SET_MAX_WANTED_LEVEL`, density multipliers, `DRAW_LIGHT_WITH_RANGE`, `HIDE_HUD_COMPONENT_THIS_FRAME`, `CLEAR_CODE_REQUESTED_AUTOSAVE`).

### `src/EvoV/Sandbox/`
- `StoryScriptCatalog.cs`: Pure C# catalog of Story Mode mission/controller/phone/shop/activity script names safe to terminate and core session script names explicitly protected.
- `StoryIsolationModule.cs`: `0 ms` switch-wheel/autosave suppression + `500 ms` story script termination, blip hiding, random event suppression, and wanted level enforcement.
- `WorldDensityModule.cs`: Pure C# multiplier clamping + `0 ms` frame application of ped/vehicle/scenario density multipliers.

### `src/EvoV/Survival/`
- `HospitalLocations.cs`: Pure C# table of 5 GTA V hospitals + `FindNearest(float x, float y, float z)`.
- `DeathPenaltyCalculator.cs`: Pure C# Hardcore Full Penalty transition (`Cash = 0`, `Weapons.Clear()`, `Health = 200`, `Armor = 0`, spawn set to nearest hospital).
- `SurvivalStateService.cs`: Syncs live `Ped` position, health, armor, and `WeaponCollection` <-> `CharacterProfile` and triggers auto-save on dirty/interval/lifecycle events.
- `RespawnManager.cs`: `250 ms` death monitor in Sandbox; suppresses vanilla restart, fades out, resurrects freemode ped at nearest hospital, re-applies appearance, applies Hardcore penalty, flushes auto-save, fades in.

### `src/EvoV/UI/`
- `CreatorCameraMath.cs`: Pure C# camera position/yaw offset calculator for Face vs Full-Body orbit preview.
- `CreatorCameraController.cs`: Manages scripted `Camera` (`World.CreateCamera`) and `DRAW_LIGHT_WITH_RANGE` fill-light in-place, always restoring `World.RenderingCamera = null` on close/abort.
- `CharacterCreatorMenu.cs`: Full LemonUI `NativeMenu` tree (Preset, Gender, Heritage, 20 Micro-Morphs, Hair/Beard/Eyebrows/Eyes/Makeup, Clothing/Props, Starting Spawn selector, Confirm & Save).
- `EvoVMainMenu.cs`: Unified `F7` LemonUI menu (Enter/Exit Sandbox, Profile Selector, Open Creator, World Density & Wanted Settings, Status readout).
- `HudFormatter.cs` & `SurvivalHud.cs`: Pure currency/status formatter + LemonUI `ScaledText` HUD overlay (`$Cash`, `[SANDBOX]`) + hides vanilla cash HUD components.

### `src/EvoV/` (Entrypoint)
- `EvoVScript.cs`: `GTA.Script` entrypoint wiring `ObjectPool`, `TickScheduler`, stores, services, menus, `KeyDown`, `Tick`, and `Aborted` cleanup.

---

## Tasks

### Task 1: Project Scaffolding, Core Models & Pure-C# Test Harness

**Files:**
- Create: `EvoV.sln`
- Create: `src/EvoV/EvoV.csproj`
- Create: `tests/EvoV.Tests/EvoV.Tests.csproj`
- Create: `src/EvoV/Core/EvoVConfig.cs`
- Create: `src/EvoV/Core/CharacterProfile.cs`
- Create: `src/EvoV/Core/SpawnPresets.cs`
- Test: `tests/EvoV.Tests/Core/CoreModelsTests.cs`

**Interfaces:**
- Consumes: none
- Produces:
  - `EvoVConfig` (`ToggleMenuKey`, `AutoSaveIntervalSeconds`, `PedDensity`, `VehicleDensity`, `EnableWanted`, `EnableDebugLog`, `ShowDebugOverlay`, `MaxLogFileSizeKb`, `LastActiveProfileId`, `static EvoVConfig CreateDefault()`)
  - `CharacterProfile`, `CharacterAppearance`, `HeadBlendData`, `HeadOverlayEntry`, `ComponentVariationEntry`, `PropEntry`, `WeaponLoadoutEntry`, `CharacterStatsData` (`static CharacterProfile CreateNewHardcore(string id, string name, CharacterGender gender, SpawnPointPreset spawn)`)
  - `SpawnPointPreset`, `SpawnPresets.All`, `SpawnPresets.Default`

- [ ] **Step 1: Initialize git repository (if not already initialized) and scaffold `.csproj` / `.sln` files**

Check if `.git` exists; if not, initialize git with `.gitignore` ignoring `bin/`, `obj/`, `.vs/`, and NuGet user artifacts (keeping `.codegraph/`, `context/`, `libs/` untouched).
Create `src/EvoV/EvoV.csproj` targeting `net48` (`PlatformTarget=x64`, `LangVersion=latest`, `AssemblyName=EvoV`, `AppendTargetFrameworkToOutputPath=false`, referencing `Microsoft.NETFramework.ReferenceAssemblies` `1.0.3`, `System.Runtime.Serialization`, `System.Windows.Forms`, `..\..\libs\ScriptHookVDotNet3.dll` with `Private=false`, `..\..\libs\LemonUI.SHVDN3.dll` with `Private=false`).
Create `tests/EvoV.Tests/EvoV.Tests.csproj` targeting `net10.0` (`xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`) compiling `..\..\src\EvoV\Core\*.cs` (exclude `IEvoVModule` or include pure files explicitly as tasks grow).
Create `EvoV.sln` linking both projects.

- [ ] **Step 2: Write the failing tests in `tests/EvoV.Tests/Core/CoreModelsTests.cs`**

```csharp
using EvoV.Core;
using Xunit;

namespace EvoV.Tests.Core
{
    public class CoreModelsTests
    {
        [Fact]
        public void CreateDefaultConfig_UsesExpectedHardcoreAndHardwareDefaults()
        {
            EvoVConfig config = EvoVConfig.CreateDefault();

            Assert.Equal("F7", config.ToggleMenuKey);
            Assert.Equal(30, config.AutoSaveIntervalSeconds);
            Assert.InRange(config.PedDensity, 0.5f, 1.0f);
            Assert.InRange(config.VehicleDensity, 0.5f, 1.0f);
            Assert.True(config.EnableWanted);
            Assert.False(config.EnableDebugLog);
            Assert.False(config.ShowDebugOverlay);
            Assert.Equal(1024, config.MaxLogFileSizeKb);
        }

        [Fact]
        public void CreateNewHardcoreProfile_StartsWithZeroCashAndNoWeapons()
        {
            SpawnPointPreset spawn = SpawnPresets.Default;
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, spawn);

            Assert.Equal("slot-1", profile.Id);
            Assert.Equal("Nomad", profile.Name);
            Assert.Equal(CharacterGender.Male, profile.Gender);
            Assert.Equal(0, profile.Cash);
            Assert.Empty(profile.Weapons);
            Assert.Equal(200, profile.Health);
            Assert.Equal(0, profile.Armor);
            Assert.Equal(spawn.X, profile.SpawnX);
            Assert.Equal(spawn.Y, profile.SpawnY);
            Assert.Equal(spawn.Z, profile.SpawnZ);
            Assert.Equal(20, profile.Appearance.MicroMorphs.Length);
            Assert.Equal(13, profile.Appearance.Overlays.Length);
            Assert.Equal(12, profile.Appearance.Components.Length);
            Assert.Equal(9, profile.Appearance.Props.Length);
        }

        [Fact]
        public void SpawnPresets_ProvidesMultipleValidStartingLocations()
        {
            Assert.True(SpawnPresets.All.Count >= 4);
            Assert.NotNull(SpawnPresets.Default);
        }
    }
}
```

- [ ] **Step 3: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: FAIL with compile errors (`EvoV.Core` types do not exist). (Note: first `dotnet restore` may require network access if NuGet cache is empty.)

- [ ] **Step 4: Implement `EvoVConfig.cs`, `CharacterProfile.cs`, and `SpawnPresets.cs` in `src/EvoV/Core/`**

Use `[DataContract]` / `[DataMember]` attributes from `System.Runtime.Serialization` on all serializable model types so `DataContractJsonSerializer` serializes cleanly across both `net48` and `net10.0`.
In `CharacterProfile.CreateNewHardcore(...)`, initialize `MicroMorphs` (`float[20]`), `Overlays` (`HeadOverlayEntry[13]` with `Index = 255` meaning disabled), `Components` (`ComponentVariationEntry[12]`), `Props` (`PropEntry[9]` with `DrawableId = -1` meaning none), `Weapons` (`List<WeaponLoadoutEntry>` empty), `Cash = 0`, `Health = 200`, `Armor = 0`.
Define `SpawnPresets.All` with 5 GTA V locations (Los Santos International Airport, Legion Square / Downtown, Vespucci Beach, Sandy Shores Airfield, Paleto Bay).

- [ ] **Step 5: Run tests and verify `EvoV.csproj` builds**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS (`3 passed`).
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: Build succeeded, `EvoV.dll` emitted.

- [ ] **Step 6: Commit**

```bash
git add EvoV.sln .gitignore src/EvoV/EvoV.csproj src/EvoV/Core/ tests/EvoV.Tests/
git commit -m "feat(core): scaffold EvoV solution, models, and pure C# test harness"
```

---

### Task 2: Zero-Dependency JSON Storage, Logger & Auto-Save Persistence (`EvoVLogger`, `ConfigStore`, `ProfileStore`)

**Files:**
- Create: `src/EvoV/Diagnostics/EvoVLogger.cs`
- Create: `src/EvoV/Persistence/JsonCodec.cs`
- Create: `src/EvoV/Persistence/ConfigStore.cs`
- Create: `src/EvoV/Persistence/ProfileStore.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (compile `..\..\src\EvoV\Diagnostics\*.cs` and `..\..\src\EvoV\Persistence\*.cs`)
- Test: `tests/EvoV.Tests/Persistence/PersistenceTests.cs`

**Interfaces:**
- Consumes: `EvoVConfig`, `CharacterProfile`, `SpawnPresets` (Task 1)
- Produces:
  - `LogLevel` (`Debug`, `Info`, `Warn`, `Error`), `LogEntry` (`TimestampUtc`, `Level`, `Component`, `Message`)
  - `EvoVLogger(string logFilePath, Func<bool> debugEnabledProvider = null, int maxFileSizeKb = 1024)`: `Debug(string component, string message)`, `Info(string component, string message)`, `Warn(string component, string message)`, `Error(string component, string message, Exception ex = null)`, `IReadOnlyList<LogEntry> GetRecentEntries(int maxCount = 20)`, `string FormatDiagnosticsHeader()`
  - `JsonCodec.Serialize<T>(T value)` -> `string`; `JsonCodec.Deserialize<T>(string json)` -> `T`
  - `ConfigStore(string configPath, EvoVLogger logger = null)`: `LoadOrCreate()` -> `EvoVConfig`, `Save(EvoVConfig config)` -> `void`
  - `ProfileStore(string profilesDir, EvoVLogger logger = null)`: `ListProfiles()` -> `IReadOnlyList<CharacterProfile>`, `LoadProfile(string id)` -> `CharacterProfile` (null if missing/corrupt), `SaveProfile(CharacterProfile profile)` -> `void`, `DeleteProfile(string id)` -> `bool`, `static string SanitizeProfileId(string rawName)`

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/Persistence/PersistenceTests.cs`**

Cover round-trip JSON serialization, atomic save overwrite, Review Focus #1 (corrupt/truncated config & profile JSON fallback/quarantine without throwing), and Review Focus #3 (`SanitizeProfileId` stripping `../`, slashes, spaces, and empty fallback).

```csharp
using System;
using System.IO;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests.Persistence
{
    public class PersistenceTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "evov-tests-" + Guid.NewGuid().ToString("N"));

        public PersistenceTests() => Directory.CreateDirectory(_tempDir);
        public void Dispose() { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); }

        [Fact]
        public void ConfigStore_RoundTripAndCorruptFallback_WorksWithoutThrowing()
        {
            string path = Path.Combine(_tempDir, "config.json");
            var store = new ConfigStore(path);

            EvoVConfig cfg = store.LoadOrCreate();
            cfg.ToggleMenuKey = "F9";
            cfg.PedDensity = 0.45f;
            store.Save(cfg);

            EvoVConfig reloaded = store.LoadOrCreate();
            Assert.Equal("F9", reloaded.ToggleMenuKey);
            Assert.Equal(0.45f, reloaded.PedDensity);

            File.WriteAllText(path, "{ broken json !!!");
            EvoVConfig recovered = store.LoadOrCreate();
            Assert.Equal("F7", recovered.ToggleMenuKey);
            Assert.NotEmpty(Directory.GetFiles(_tempDir, "config.json.corrupt.*"));
        }

        [Fact]
        public void ProfileStore_MultiSlotCrudAndCorruptProfileQuarantine()
        {
            string dir = Path.Combine(_tempDir, "characters");
            var store = new ProfileStore(dir);

            CharacterProfile p1 = CharacterProfile.CreateNewHardcore("slot-alpha", "Alpha", CharacterGender.Male, SpawnPresets.Default);
            p1.Cash = 250;
            store.SaveProfile(p1);

            CharacterProfile p2 = CharacterProfile.CreateNewHardcore("slot-beta", "Beta", CharacterGender.Female, SpawnPresets.Default);
            store.SaveProfile(p2);

            File.WriteAllText(Path.Combine(dir, "broken.json"), "not-json");

            var list = store.ListProfiles();
            Assert.Equal(2, list.Count);
            Assert.Equal(250, store.LoadProfile("slot-alpha").Cash);
            Assert.Null(store.LoadProfile("broken"));
            Assert.True(store.DeleteProfile("slot-beta"));
            Assert.Single(store.ListProfiles());
        }

        [Theory]
        [InlineData("../../etc/passwd", "etc-passwd")]
        [InlineData("   ", "character")]
        [InlineData("John Doe!@#", "john-doe")]
        public void SanitizeProfileId_ProducesSafeFilenameSlug(string input, string expectedPrefix)
        {
            string slug = ProfileStore.SanitizeProfileId(input);
            Assert.DoesNotContain("..", slug);
            Assert.DoesNotContain("/", slug);
            Assert.DoesNotContain("\\", slug);
            Assert.StartsWith(expectedPrefix, slug);
        }

        [Fact]
        public void EvoVLogger_FiltersDebugLogsRotatesAndCapturesExceptions()
        {
            string logPath = Path.Combine(_tempDir, "logs", "evov.log");
            bool debugEnabled = false;
            var logger = new EvoVLogger(logPath, () => debugEnabled, maxFileSizeKb: 1);

            logger.Debug("Test", "hidden-debug");
            logger.Info("Test", "visible-info");
            logger.Error("Test", "failure", new InvalidOperationException("bad state"));

            string content = File.ReadAllText(logPath);
            Assert.DoesNotContain("hidden-debug", content);
            Assert.Contains("visible-info", content);
            Assert.Contains("InvalidOperationException: bad state", content);

            debugEnabled = true;
            for (int i = 0; i < 40; i++)
            {
                logger.Debug("Stress", new string('x', 80));
            }

            Assert.True(File.Exists(Path.Combine(_tempDir, "logs", "evov.prev.log")));
            Assert.NotEmpty(logger.GetRecentEntries(10));
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: FAIL (`EvoV.Persistence` namespace missing).

- [ ] **Step 3: Implement `EvoVLogger.cs`, `JsonCodec.cs`, `ConfigStore.cs`, and `ProfileStore.cs`**

In `EvoVLogger`, lock around writes, skip `LogLevel.Debug` when `debugEnabledProvider?.Invoke() != true`, rotate `evov.log` -> `evov.prev.log` (overwrite) before appending when file length `>= maxFileSizeKb * 1024`, maintain a bounded 50-item ring buffer (`GetRecentEntries`), and swallow I/O exceptions safely so logging never crashes the game.
In `JsonCodec`, use `DataContractJsonSerializer` with `DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }` and UTF-8 encoding.
Implement atomic file write helper (`WriteFileAtomic(string path, string content)`): write `<path>.tmp`, then `File.Copy(tmp, path, overwrite: true)` + `File.Delete(tmp)` (or `File.Replace` when target exists, falling back cleanly under Wine/Proton filesystems).
When `LoadOrCreate` / `LoadProfile` fails deserialization or reads `null`, log a `Warn` via `EvoVLogger` and rename the corrupt file to `<path>.corrupt.<timestamp>` so diagnostics are preserved and startup continues cleanly.

- [ ] **Step 4: Run tests and verify `EvoV.csproj` builds**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS (`6 passed`).
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: Build succeeded.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/Diagnostics/ src/EvoV/Persistence/ tests/EvoV.Tests/
git commit -m "feat(persistence): add rotating EvoVLogger and zero-dependency JSON stores"
```

---

### Task 3: Modular Tick Scheduler & Story Mode Snapshot (`TickScheduler`, `IEvoVModule`, `StorySnapshot`)

**Files:**
- Create: `src/EvoV/Core/IEvoVModule.cs`
- Create: `src/EvoV/Core/TickScheduler.cs`
- Create: `src/EvoV/Core/StorySnapshot.cs`
- Test: `tests/EvoV.Tests/Core/TickSchedulerTests.cs`

**Interfaces:**
- Consumes: none
- Produces:
  - `IEvoVModule`: `string Name { get; }`, `int IntervalMs { get; }`, `void OnSandboxEnter()`, `void OnSandboxExit()`, `void Update(long nowMs)`
  - `ModuleDiagnostics`: `string Name`, `int ErrorCount`, `string LastError`, `long LastDurationMs`
  - `TickScheduler(Action<string, Exception> onError = null)`: `void Register(IEvoVModule module)`, `void NotifySandboxEnter()`, `void NotifySandboxExit()`, `void Tick(long nowMs)`, `IReadOnlyList<ModuleDiagnostics> GetDiagnostics()`
  - `StorySnapshot`: `int ModelHash`, `float X`, `float Y`, `float Z`, `float Heading`, `int Health`, `int Armor`, `bool IsCaptured`, `void Capture(int modelHash, float x, float y, float z, float heading, int health, int armor)`, `void Clear()`

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/Core/TickSchedulerTests.cs`**

```csharp
using System;
using EvoV.Core;
using Xunit;

namespace EvoV.Tests.Core
{
    public class TickSchedulerTests
    {
        private sealed class FakeModule : IEvoVModule
        {
            public string Name { get; set; }
            public int IntervalMs { get; set; }
            public int UpdateCount { get; private set; }
            public bool ThrowOnUpdate { get; set; }
            public bool Entered { get; private set; }
            public bool Exited { get; private set; }

            public void OnSandboxEnter() => Entered = true;
            public void OnSandboxExit() => Exited = true;
            public void Update(long nowMs)
            {
                if (ThrowOnUpdate) throw new InvalidOperationException("boom");
                UpdateCount++;
            }
        }

        [Fact]
        public void Tick_RespectsModuleIntervalsAndIsolatesExceptions()
        {
            string erroredModule = null;
            var scheduler = new TickScheduler((name, _) => erroredModule = name);
            var fast = new FakeModule { Name = "fast", IntervalMs = 0 };
            var slow = new FakeModule { Name = "slow", IntervalMs = 500 };
            var broken = new FakeModule { Name = "broken", IntervalMs = 0, ThrowOnUpdate = true };

            scheduler.Register(broken);
            scheduler.Register(fast);
            scheduler.Register(slow);
            scheduler.NotifySandboxEnter();

            scheduler.Tick(1000);
            scheduler.Tick(1200);
            scheduler.Tick(1500);

            Assert.True(fast.Entered && slow.Entered);
            Assert.Equal("broken", erroredModule);
            Assert.Equal(3, fast.UpdateCount);
            Assert.Equal(2, slow.UpdateCount);
            Assert.Contains(scheduler.GetDiagnostics(), d => d.Name == "broken" && d.ErrorCount == 3 && d.LastError.Contains("boom"));
        }

        [Fact]
        public void StorySnapshot_CapturesAndClearsState()
        {
            var snap = new StorySnapshot();
            Assert.False(snap.IsCaptured);
            snap.Capture(12345, 10f, 20f, 30f, 90f, 200, 50);
            Assert.True(snap.IsCaptured);
            Assert.Equal(12345, snap.ModelHash);
            snap.Clear();
            Assert.False(snap.IsCaptured);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: FAIL (`TickScheduler`, `IEvoVModule`, `StorySnapshot` missing).

- [ ] **Step 3: Implement `IEvoVModule.cs`, `TickScheduler.cs`, and `StorySnapshot.cs`**

Keep `TickScheduler` purely time-driven via `long nowMs` (`Environment.TickCount` / stopwatch ms passed in by caller) so unit tests are deterministic without `Thread.Sleep`.
Ensure `NotifySandboxEnter()` and `NotifySandboxExit()` also wrap each module in `try/catch` forwarding to `onError` so a lifecycle failure never leaves the game stuck.

- [ ] **Step 4: Run tests and verify `EvoV.csproj` builds**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS.
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: Build succeeded.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/Core/IEvoVModule.cs src/EvoV/Core/TickScheduler.cs src/EvoV/Core/StorySnapshot.cs tests/EvoV.Tests/Core/TickSchedulerTests.cs
git commit -m "feat(core): add interval TickScheduler with exception isolation and StorySnapshot"
```

---

### Task 4: Verified Gen9 Native Bridge & Ped Appearance Applicator (`EvoVNatives`, `AppearanceDataValidator`, `CreatorPresets`, `AppearanceService`)

**Files:**
- Create: `src/EvoV/GameBridge/EvoVNatives.cs`
- Create: `src/EvoV/Character/AppearanceDataValidator.cs`
- Create: `src/EvoV/Character/CreatorPresets.cs`
- Create: `src/EvoV/Character/AppearanceService.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (compile `AppearanceDataValidator.cs` and `CreatorPresets.cs`)
- Test: `tests/EvoV.Tests/Character/AppearanceValidatorTests.cs`

**Interfaces:**
- Consumes: `CharacterProfile`, `CharacterAppearance`, `CharacterGender` (Task 1)
- Produces:
  - `AppearanceDataValidator.Sanitize(CharacterAppearance input)` -> `CharacterAppearance` (clamped floats/indices, non-null arrays), `AppearanceDataValidator.GetModelName(CharacterGender gender)` -> `"mp_m_freemode_01"` or `"mp_f_freemode_01"`
  - `CreatorPresets.GetPresets(CharacterGender gender)` -> `IReadOnlyList<CreatorPreset>`
  - `EvoVNatives` (verified Gen9 native calls)
  - `AppearanceService`: `bool SwitchToFreemodeAndApply(CharacterProfile profile)`, `void ApplyAppearance(Ped ped, CharacterProfile profile)`

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/Character/AppearanceValidatorTests.cs`**

Cover Review Focus #2 (out-of-range / `NaN` / negative blend & micro-morph floats, short/null arrays, invalid overlay/component/prop entries) and `CreatorPresets.GetPresets` returning valid sanitized presets for both `Male` and `Female`.

```csharp
using EvoV.Character;
using EvoV.Core;
using Xunit;

namespace EvoV.Tests.Character
{
    public class AppearanceValidatorTests
    {
        [Fact]
        public void Sanitize_ClampsOutOfRangeAndNaNValues()
        {
            var raw = new CharacterAppearance
            {
                HeadBlend = new HeadBlendData { ShapeFirstId = -5, ShapeSecondId = 999, ShapeMix = float.NaN, SkinMix = 2.5f, ThirdMix = -1.0f },
                MicroMorphs = new[] { 3.5f, -4.0f, float.PositiveInfinity },
                Overlays = null,
                Components = null,
                Props = null
            };

            CharacterAppearance clean = AppearanceDataValidator.Sanitize(raw);

            Assert.InRange(clean.HeadBlend.ShapeFirstId, 0, 45);
            Assert.InRange(clean.HeadBlend.ShapeSecondId, 0, 45);
            Assert.Equal(0.5f, clean.HeadBlend.ShapeMix);
            Assert.Equal(1.0f, clean.HeadBlend.SkinMix);
            Assert.Equal(0.0f, clean.HeadBlend.ThirdMix);
            Assert.Equal(20, clean.MicroMorphs.Length);
            Assert.Equal(1.0f, clean.MicroMorphs[0]);
            Assert.Equal(-1.0f, clean.MicroMorphs[1]);
            Assert.Equal(0.0f, clean.MicroMorphs[2]);
            Assert.Equal(13, clean.Overlays.Length);
            Assert.Equal(12, clean.Components.Length);
            Assert.Equal(9, clean.Props.Length);
        }

        [Theory]
        [InlineData(CharacterGender.Male, "mp_m_freemode_01")]
        [InlineData(CharacterGender.Female, "mp_f_freemode_01")]
        public void GetModelName_MapsGenderToFreemodeModel(CharacterGender gender, string expected)
        {
            Assert.Equal(expected, AppearanceDataValidator.GetModelName(gender));
        }

        [Fact]
        public void CreatorPresets_ProvideValidPresetsForBothGenders()
        {
            Assert.NotEmpty(CreatorPresets.GetPresets(CharacterGender.Male));
            Assert.NotEmpty(CreatorPresets.GetPresets(CharacterGender.Female));
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: FAIL (`AppearanceDataValidator`, `CreatorPresets` missing).

- [ ] **Step 3: Implement `AppearanceDataValidator.cs`, `CreatorPresets.cs`, `EvoVNatives.cs`, and `AppearanceService.cs`**

Pin exact verified Gen9 hashes in `EvoVNatives.cs` (matching `natives_gen9.json` & `NativeHashes.cs`):
- `SET_PED_HEAD_BLEND_DATA` (`0x9414E18B9434C2FE`)
- `SET_PED_MICRO_MORPH` (`0x71A5C1DBA060049E`)
- `SET_PED_HAIR_TINT` (`0x4CFFC65454C93A49`)
- `SET_HEAD_BLEND_EYE_COLOR` (`0x50B56988B170AFDF`)
- `SET_PED_HEAD_OVERLAY` (`0x48F44967FA05CC1E`)
- `SET_PED_HEAD_OVERLAY_TINT` (`0x497BF74A7B9CB952`)
- `SET_PED_COMPONENT_VARIATION` (`0x262B14F48D29DE80`)
- `SET_PED_DEFAULT_COMPONENT_VARIATION` (`0x45EEE61580806D63`)
- `SET_PED_PROP_INDEX` (`0x93376B65A266EB5F`), `CLEAR_PED_PROP` (`0x0943E5B8E078E76E`)
- `GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS` (`0x27561561732A7842`), `GET_NUMBER_OF_PED_TEXTURE_VARIATIONS` (`0x8F7156A3142A6BAD`)
- `GET_NUMBER_OF_PED_PROP_DRAWABLE_VARIATIONS` (`0x5FAF9754E789FB47`), `GET_NUMBER_OF_PED_PROP_TEXTURE_VARIATIONS` (`0xA6E7F1CEB523E171`)
- `GET_NUM_PED_HAIR_TINTS` (`0xE5C0CF872C2AD150`), `GET_NUM_PED_MAKEUP_TINTS` (`0xD1F7CA1535D22818`), `GET_PED_HEAD_OVERLAY_NUM` (`0xCF1CE768BB43480E`)

In `AppearanceService.SwitchToFreemodeAndApply(profile)`:
1. Call `Game.Player.ChangeModel(new Model(AppearanceDataValidator.GetModelName(profile.Gender)))` (verify `Model.Request(1000)` succeeded).
2. Re-acquire `Ped ped = Game.Player.Character;` and guard `if (ped == null || !ped.Exists()) return false;`.
3. Call `SET_PED_DEFAULT_COMPONENT_VARIATION` first so freemode skeleton/clothes initialize cleanly (pattern from `FreemodeIdentity`), then call `ApplyAppearance(ped, profile)` applying head blend -> micro-morphs -> hair/eye color -> overlays + overlay tints -> components -> props (or `CLEAR_PED_PROP` when `DrawableId < 0`).

- [ ] **Step 4: Run tests and verify `EvoV.csproj` builds**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS.
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: Build succeeded.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/GameBridge/EvoVNatives.cs src/EvoV/Character/ tests/EvoV.Tests/
git commit -m "feat(character): add verified Gen9 native bridge, validator, presets, and appearance applicator"
```

---

### Task 5: Hard Story Mode Isolation & World Density Controller (`StoryScriptCatalog`, `StoryIsolationModule`, `WorldDensityModule`)

**Files:**
- Create: `src/EvoV/Sandbox/StoryScriptCatalog.cs`
- Create: `src/EvoV/Sandbox/WorldDensityModule.cs`
- Create: `src/EvoV/Sandbox/StoryIsolationModule.cs`
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs` (add isolation/world/wanted/blip/autosave natives)
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (compile `StoryScriptCatalog.cs` and pure density math)
- Test: `tests/EvoV.Tests/Sandbox/SandboxIsolationTests.cs`

**Interfaces:**
- Consumes: `EvoVConfig` (Task 1), `IEvoVModule` (Task 3), `EvoVNatives` (Task 4)
- Produces:
  - `StoryScriptCatalog.ProtectedCoreScripts`, `StoryScriptCatalog.TerminatedStoryScripts`, `StoryScriptCatalog.IsSafeToTerminate(string scriptName)`
  - `WorldDensityModule(EvoVConfig config) : IEvoVModule` (`static float ClampDensity(float value)`)
  - `StoryIsolationModule(EvoVConfig config) : IEvoVModule`

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/Sandbox/SandboxIsolationTests.cs`**

```csharp
using EvoV.Sandbox;
using Xunit;

namespace EvoV.Tests.Sandbox
{
    public class SandboxIsolationTests
    {
        [Theory]
        [InlineData("main", false)]
        [InlineData("main_persistent", false)]
        [InlineData("startup", false)]
        [InlineData("freemode", false)]
        [InlineData("mission_triggerer_a", true)]
        [InlineData("clothes_shop_sp", true)]
        [InlineData("gunclub_shop", true)]
        [InlineData("cellphone_controller", true)]
        public void IsSafeToTerminate_ProtectsCoreScriptsAndAllowsStoryScripts(string scriptName, bool expectedSafe)
        {
            Assert.Equal(expectedSafe, StoryScriptCatalog.IsSafeToTerminate(scriptName));
        }

        [Theory]
        [InlineData(-0.5f, 0.0f)]
        [InlineData(0.65f, 0.65f)]
        [InlineData(2.5f, 1.0f)]
        [InlineData(float.NaN, 0.7f)]
        public void ClampDensity_BoundsMultiplierToValidRange(float input, float expected)
        {
            Assert.Equal(expected, WorldDensityModule.ClampDensity(input), 3);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: FAIL (`StoryScriptCatalog`, `WorldDensityModule` missing).

- [ ] **Step 3: Implement `StoryScriptCatalog.cs`, `WorldDensityModule.cs`, `StoryIsolationModule.cs`, and native wrappers**

In `StoryIsolationModule`:
- Split execution cleanly:
  - `IntervalMs` for per-frame isolation (`0 ms` via a lightweight frame module or `StoryIsolationFrameModule` + `500 ms` `StoryIsolationSweepModule` registered on `TickScheduler` — keep `StoryIsolationModule` at `0 ms` and run heavy script/blip sweep only when `nowMs - _lastSweepMs >= 500`!).
  - Every frame while active: disable Character Switch controls (`Control.CharacterWheel`, `Control.SelectCharacterMichael`, `Control.SelectCharacterFranklin`, `Control.SelectCharacterTrevor`, `Control.SelectCharacterMultiplayer` via `DISABLE_CONTROL_ACTION`), stop active player switch (`IS_PLAYER_SWITCH_IN_PROGRESS` -> `STOP_PLAYER_SWITCH`), clear autosave requests (`CLEAR_CODE_REQUESTED_AUTOSAVE`), suppress vanilla death/arrest restart (`PAUSE_DEATH_ARREST_RESTART(true)`, `IGNORE_NEXT_RESTART(true)`, `SET_FADE_OUT_AFTER_DEATH(false)`, `SET_FADE_OUT_AFTER_ARREST(false)`).
  - Every `500 ms`: `SET_MISSION_FLAG(false)`, `SET_RANDOM_EVENT_FLAG(false)`, iterate `StoryScriptCatalog.TerminatedStoryScripts` calling `TERMINATE_ALL_SCRIPTS_WITH_THIS_NAME` only when `IsSafeToTerminate(name)` is true, hide story/shop/mission blips via `GET_FIRST_BLIP_INFO_ID` / `GET_NEXT_BLIP_INFO_ID` + `SET_BLIP_DISPLAY(blip, 0)` (excluding player/hospital/user waypoint blips), and apply `EnableWanted` (`SET_MAX_WANTED_LEVEL(config.EnableWanted ? 5 : 0)` + `CLEAR_PLAYER_WANTED_LEVEL` when false).
  - On `OnSandboxExit()`: restore `PAUSE_DEATH_ARREST_RESTART(false)`, `IGNORE_NEXT_RESTART(false)`, `SET_FADE_OUT_AFTER_DEATH(true)`, `SET_FADE_OUT_AFTER_ARREST(true)`, `SET_RANDOM_EVENT_FLAG(true)`, `SET_MAX_WANTED_LEVEL(5)`.
In `WorldDensityModule` (`IntervalMs = 0`):
- Clamp `config.PedDensity` and `config.VehicleDensity` to `[0f, 1f]` and call `SET_PED_DENSITY_MULTIPLIER_THIS_FRAME`, `SET_SCENARIO_PED_DENSITY_MULTIPLIER_THIS_FRAME`, `SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME`, `SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME`, `SET_PARKED_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME`.

- [ ] **Step 4: Run tests and verify `EvoV.csproj` builds**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS.
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: Build succeeded.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/Sandbox/ src/EvoV/GameBridge/EvoVNatives.cs tests/EvoV.Tests/
git commit -m "feat(sandbox): implement Hard Story Mode script isolation and world density controls"
```

---

### Task 6: Hardcore Survival Economy, Loadout Sync & Custom Hospital Respawn (`HospitalLocations`, `DeathPenaltyCalculator`, `SurvivalStateService`, `RespawnManager`)

**Files:**
- Create: `src/EvoV/Survival/HospitalLocations.cs`
- Create: `src/EvoV/Survival/DeathPenaltyCalculator.cs`
- Create: `src/EvoV/Survival/SurvivalStateService.cs`
- Create: `src/EvoV/Survival/RespawnManager.cs`
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs` (add `RESURRECT_PED`, `REVIVE_INJURED_PED`, `IS_PED_INJURED`, `IS_PLAYER_DEAD`)
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (compile `HospitalLocations.cs`, `DeathPenaltyCalculator.cs`)
- Test: `tests/EvoV.Tests/Survival/SurvivalRulesTests.cs`

**Interfaces:**
- Consumes: `CharacterProfile`, `WeaponLoadoutEntry` (Task 1), `ProfileStore` (Task 2), `IEvoVModule` (Task 3), `AppearanceService`, `EvoVNatives` (Task 4)
- Produces:
  - `HospitalLocation`, `HospitalLocations.All`, `HospitalLocations.FindNearest(float x, float y, float z)`
  - `DeathPenaltyCalculator.ApplyHardcorePenalty(CharacterProfile profile, HospitalLocation respawnHospital)` -> `void`
  - `SurvivalStateService(ProfileStore profileStore, EvoVConfig config) : IEvoVModule`: `void BindProfile(CharacterProfile profile)`, `void SyncFromPed()`, `void ApplyLoadoutToPed()`, `void ForceAutoSave(string reason)`
  - `RespawnManager(SurvivalStateService survival, AppearanceService appearance) : IEvoVModule` (`IntervalMs = 250`)

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/Survival/SurvivalRulesTests.cs`**

```csharp
using EvoV.Core;
using EvoV.Survival;
using Xunit;

namespace EvoV.Tests.Survival
{
    public class SurvivalRulesTests
    {
        [Fact]
        public void FindNearestHospital_ReturnsClosestFacility()
        {
            HospitalLocation paleto = HospitalLocations.FindNearest(-240f, 6320f, 32f);
            HospitalLocation pillbox = HospitalLocations.FindNearest(300f, -580f, 43f);

            Assert.Equal("Paleto Bay Medical", paleto.Name);
            Assert.Equal("Pillbox Hill Medical", pillbox.Name);
        }

        [Fact]
        public void ApplyHardcorePenalty_WipesCashAndWeaponsWhilePreservingAppearance()
        {
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Female, SpawnPresets.Default);
            profile.Cash = 5400;
            profile.Armor = 75;
            profile.Health = 0;
            profile.Appearance.HairDrawable = 14;
            profile.Weapons.Add(new WeaponLoadoutEntry { WeaponHash = 0x1B06D571, Ammo = 48 });

            HospitalLocation hospital = HospitalLocations.FindNearest(300f, -580f, 43f);
            DeathPenaltyCalculator.ApplyHardcorePenalty(profile, hospital);

            Assert.Equal(0, profile.Cash);
            Assert.Empty(profile.Weapons);
            Assert.Equal(200, profile.Health);
            Assert.Equal(0, profile.Armor);
            Assert.Equal(hospital.X, profile.SpawnX);
            Assert.Equal(14, profile.Appearance.HairDrawable);
            Assert.Equal(CharacterGender.Female, profile.Gender);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: FAIL (`HospitalLocations`, `DeathPenaltyCalculator` missing).

- [ ] **Step 3: Implement `HospitalLocations.cs`, `DeathPenaltyCalculator.cs`, `SurvivalStateService.cs`, and `RespawnManager.cs`**

In `SurvivalStateService`:
- `ApplyLoadoutToPed()`: calls `ped.Weapons.RemoveAll()`, then iterates `profile.Weapons` giving each weapon with `Ammo` and components/tint, sets `ped.Health = profile.Health` (clamped `>= 100` if alive) and `ped.Armor = profile.Armor`.
- `SyncFromPed()`: reads `ped.Position`, `ped.Heading`, `ped.Health`, `ped.Armor`, and `ped.Weapons.GetAllWeaponHashes()` (excluding `WeaponHash.Unarmed` and `"OBJECT"`) with `Ammo` and component hashes into `profile`.
- `Update(long nowMs)` (`IntervalMs = 5000` check; saves when `elapsed >= config.AutoSaveIntervalSeconds * 1000`): syncs from ped and calls `profileStore.SaveProfile(profile)`.
In `RespawnManager` (`IntervalMs = 250`):
- Detect death via `Game.Player.IsDead || ped.IsDead || EvoVNatives.IsPedInjured(ped.Handle)` while not already respawning.
- Execute custom respawn flow: `Screen.FadeOut(800)` -> wait fade -> find `HospitalLocations.FindNearest` -> `EvoVNatives.ResurrectPed` / `ReviveInjuredPed` + `NetworkResurrectLocalPlayer` fallback or `ped.Position = hospital` -> `ClearPlayerWantedLevel` -> `DeathPenaltyCalculator.ApplyHardcorePenalty(profile, hospital)` -> `appearance.ApplyAppearance(ped, profile)` -> `survival.ApplyLoadoutToPed()` -> `survival.ForceAutoSave("respawn")` -> `Screen.FadeIn(800)`.

- [ ] **Step 4: Run tests and verify `EvoV.csproj` builds**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS.
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: Build succeeded.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/Survival/ src/EvoV/GameBridge/EvoVNatives.cs tests/EvoV.Tests/
git commit -m "feat(survival): add Hardcore death penalty, hospital respawn manager, and auto-save sync"
```

---

### Task 7: Character Creator Camera, LemonUI Menus & Lightweight Survival HUD

**Files:**
- Create: `src/EvoV/UI/CreatorCameraMath.cs`
- Create: `src/EvoV/UI/HudFormatter.cs`
- Create: `src/EvoV/UI/CreatorCameraController.cs`
- Create: `src/EvoV/UI/CharacterCreatorMenu.cs`
- Create: `src/EvoV/UI/EvoVMainMenu.cs`
- Create: `src/EvoV/UI/SurvivalHud.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (compile `CreatorCameraMath.cs`, `HudFormatter.cs`)
- Test: `tests/EvoV.Tests/UI/UiHelpersTests.cs`

**Interfaces:**
- Consumes: `EvoVConfig`, `CharacterProfile`, `SpawnPresets`, `StorySnapshot` (Task 1, 3), `EvoVLogger`, `ProfileStore`, `ConfigStore` (Task 2), `TickScheduler` (Task 3), `AppearanceService`, `CreatorPresets`, `AppearanceDataValidator`, `EvoVNatives` (Task 4), `SurvivalStateService` (Task 6)
- Produces:
  - `CreatorCameraMath.ComputeOrbitPosition(float px, float py, float pz, float headingDeg, float yawOffsetDeg, float distance, float heightOffset)` -> `(float X, float Y, float Z)`
  - `HudFormatter.FormatCash(long cash)` -> `string` (e.g. `"$0"`, `"$1,250"`)
  - `CreatorCameraController`: `void Open(Ped target)`, `void Close()`, `void UpdateTick()`, `void SetFocusMode(CreatorCameraFocus focus)`, `void RotateYaw(float deltaDeg)`
  - `CharacterCreatorMenu`: `NativeMenu RootMenu`, `void OpenForNewProfile(Action<CharacterProfile, SpawnPointPreset> onConfirm)`, `void OpenForEdit(CharacterProfile existing, Action<CharacterProfile> onConfirm)`
  - `EvoVMainMenu`: `NativeMenu RootMenu`, `void ToggleVisible()`
  - `SurvivalHud`: `void Draw(bool isSandboxActive, CharacterProfile activeProfile, EvoVConfig config, IReadOnlyList<ModuleDiagnostics> diagnostics, IReadOnlyList<LogEntry> recentLogs)`

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/UI/UiHelpersTests.cs`**

```csharp
using EvoV.UI;
using Xunit;

namespace EvoV.Tests.UI
{
    public class UiHelpersTests
    {
        [Theory]
        [InlineData(0, "$0")]
        [InlineData(1250, "$1,250")]
        [InlineData(-50, "$0")]
        public void FormatCash_FormatsIsolatedWalletSafely(long cash, string expected)
        {
            Assert.Equal(expected, HudFormatter.FormatCash(cash));
        }

        [Fact]
        public void ComputeOrbitPosition_PlacesCameraAtExpectedDistanceAndHeight()
        {
            var (x, y, z) = CreatorCameraMath.ComputeOrbitPosition(0f, 0f, 10f, 0f, 0f, 2.0f, 0.6f);
            Assert.Equal(0f, x, 3);
            Assert.Equal(2.0f, y, 3);
            Assert.Equal(10.6f, z, 3);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: FAIL (`CreatorCameraMath`, `HudFormatter` missing).

- [ ] **Step 3: Implement `CreatorCameraMath.cs`, `HudFormatter.cs`, `CreatorCameraController.cs`, `CharacterCreatorMenu.cs`, `EvoVMainMenu.cs`, and `SurvivalHud.cs`**

Key LemonUI v2.2 & Gen9 rules:
- In `CreatorCameraMath.ComputeOrbitPosition`, follow GTA V heading convention (`0°` faces `+Y`, `90°` faces `-X`, i.e., `rad = (headingDeg + yawOffsetDeg) * PI / 180`, `x = px - sin(rad) * distance`, `y = py + cos(rad) * distance`, `z = pz + heightOffset`).
- Register every `NativeMenu` and submenu into the single shared `ObjectPool` (`pool.Add(menu)`) once in constructor.
- `CharacterCreatorMenu` exposes:
  - Starter Preset selector (`CreatorPresets.GetPresets`)
  - Gender (`Male` / `Female`, triggers model switch + preset/appearance refresh)
  - Heritage submenu (`ShapeFirstId`, `ShapeSecondId`, `SkinFirstId`, `SkinSecondId`, `ShapeMix` `0.0..1.0`, `SkinMix` `0.0..1.0`)
  - Face Micro-Morph submenu (all 20 GTAO morph indices `0..19` with `-1.0..1.0` step `0.1f`)
  - Hair, Eyes & Overlays submenu (Hair drawable/color/highlight, Eye color `0..31`, Head Overlays `0..12` index + opacity + tint)
  - Clothing & Props submenu (Top/Undershirt/Pants/Shoes/Accessories/Hat/Glasses drawables & textures queried dynamically via `GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS` / `GET_NUMBER_OF_PED_TEXTURE_VARIATIONS`)
  - Camera Zoom (`Face` / `Full Body`) + Rotate Left/Right controls
  - Starting Spawn selector (visible only during New Character creation)
  - Confirm & Save button (writes auto-save via `ProfileStore`, closes `CreatorCameraController`)
- `EvoVMainMenu` exposes:
  - Enter / Exit Sandbox Mode toggle
  - Characters submenu (New Character, Switch Profile, Delete Profile)
  - Edit Current Character Appearance (opens `CharacterCreatorMenu`)
  - World Settings submenu (Ped Density `0.0..1.0`, Vehicle Density `0.0..1.0`, Police / Wanted `bool`, saves `config.json` on change)
  - Debug & Diagnostics submenu (Toggle `Verbose Debug Logging` -> `config.EnableDebugLog`, Toggle `Debug HUD Overlay` -> `config.ShowDebugOverlay`, `Dump State Snapshot to Log` button writing `TickScheduler.GetDiagnostics()`, `StorySnapshot`, `EvoVConfig`, and current ped state to `evov.log`)
  - Note: **No manual save button** (auto-save only per Hardcore Survival spec).
- `SurvivalHud`:
  - Draws `ScaledText` top-right showing `HudFormatter.FormatCash(profile.Cash)` and `[EVOV SANDBOX]` when Sandbox is active.
  - When `config.ShowDebugOverlay` is true, renders a compact left-aligned telemetry block (Sandbox state, ped handle/model hash, module error count, and up to 3 recent `Warn`/`Error` entries from `EvoVLogger.GetRecentEntries`).
  - Calls `HIDE_HUD_COMPONENT_THIS_FRAME` for vanilla cash components (`HudComponent.Cash` = `3`, `HudComponent.MpCash` = `4`, `HudComponent.CashChange` = `13`) while Sandbox is active so Michael/Franklin/Trevor's money never leaks onto screen.

- [ ] **Step 4: Run tests and verify `EvoV.csproj` builds**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`
Expected: PASS.
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: Build succeeded.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/UI/ tests/EvoV.Tests/
git commit -m "feat(ui): add Character Creator menu, orbit camera, main sandbox menu, and survival HUD"
```

---

### Task 8: Main Entrypoint (`EvoVScript`), Build Script, README & End-to-End Verification

**Files:**
- Create: `src/EvoV/EvoVScript.cs`
- Create: `tools/build.sh`
- Create: `README.md`
- Test: `tests/EvoV.Tests/` (full test suite run + clean Release build verification)

**Interfaces:**
- Consumes: All `Core`, `Persistence`, `Character`, `Sandbox`, `Survival`, and `UI` modules (Tasks 1–7)
- Produces: `EvoV.EvoVScript : GTA.Script` compiling to `EvoV.dll`

- [ ] **Step 1: Implement `src/EvoV/EvoVScript.cs`**

Wire all components inside `EvoVScript`:
- Storage root: `Path.Combine(Path.GetDirectoryName(typeof(EvoVScript).Assembly.Location) ?? "scripts", "EvoV")` so `config.json`, `characters/*.json`, and `logs/evov.log` always live next to `EvoV.dll` inside `scripts/EvoV/`.
- Diagnostics wiring: initialize `EvoVLogger` first, subscribe `AppDomain.CurrentDomain.UnhandledException` (logging any fatal crash details safely), pass `(name, ex) => _logger.Error("Scheduler:" + name, "Module tick failed", ex)` into `TickScheduler`, and wrap `OnTick`, `OnKeyDown`, `EnterSandbox`, `ExitSandbox`, and `OnAborted` with structured `EvoVLogger.Error(...)` context logging.
- `EnterSandbox(CharacterProfile profile, bool isNewCharacter)`:
  1. Capture `StorySnapshot` from current `Game.Player.Character` (`Model.Hash`, `Position`, `Heading`, `Health`, `Armor`).
  2. Switch to freemode + apply appearance (`AppearanceService.SwitchToFreemodeAndApply`).
  3. If `isNewCharacter`, teleport ped to `profile.SpawnX/Y/Z/Heading`; else restore saved `profile.SpawnX/Y/Z/Heading`.
  4. Bind profile to `SurvivalStateService`, apply loadout/health/armor, set `IsSandboxActive = true`, `TickScheduler.NotifySandboxEnter()`, save `config.LastActiveProfileId`.
- `ExitSandbox()`:
  1. Flush `SurvivalStateService.ForceAutoSave("exit-sandbox")`.
  2. Set `IsSandboxActive = false`, `TickScheduler.NotifySandboxExit()`.
  3. Restore `StorySnapshot` (`Game.Player.ChangeModel(new Model(snapshot.ModelHash))`, position, heading, health, armor) and clear snapshot.
- `OnTick`: call `_pool.Process()`, update `_cameraController.UpdateTick()` when creator is open, draw `SurvivalHud` when Sandbox is active, run `_scheduler.Tick(stopwatchMs)` when Sandbox is active.
- `OnKeyDown`: parse `config.ToggleMenuKey` (`System.Windows.Forms.Keys`) and toggle `_mainMenu` visibility (disabled/guarded cleanly if creator camera is locked).
- `OnAborted` (Review Focus #5): close `CreatorCameraController`, restore `Game.Player.SetControlState(true)`, flush auto-save, and call `ExitSandbox()` if Sandbox was active so reloading SHVDNE scripts never leaves the game stuck.

- [ ] **Step 2: Create `tools/build.sh` and `README.md`**

- `tools/build.sh`: runs `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj`, builds `src/EvoV/EvoV.csproj -c Release`, and if `$1` (or `$GTA5_ENHANCED_SCRIPTS_DIR`) is provided, copies `EvoV.dll` there.
- `README.md`: documents project goal, build/install steps (`scripts/EvoV.dll`), hotkey (`F7`), Hardcore Survival rules, and MIT credit notice for `KernelPryanic/FreemodeIdentity` (MIT) architectural inspiration.

- [ ] **Step 3: Run full test suite and Release build**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --verbosity normal`
Expected: All unit tests PASS (`0 failed`, `0 skipped`).
Run: `dotnet build src/EvoV/EvoV.csproj -c Release`
Expected: `0 Warning(s)` (or zero errors), `EvoV.dll` generated in `src/EvoV/bin/x64/Release/` (verify exact output path).

- [ ] **Step 4: Commit**

```bash
git add src/EvoV/EvoVScript.cs tools/build.sh README.md
git commit -m "feat(app): wire EvoVScript entrypoint, build script, and documentation"
```

---

## In-Game Verification Checklist (Manual in GTA V Enhanced)
1. Launch Story Mode -> verify Michael/Franklin/Trevor loads normally, no crash in `ScriptHookVDotNet.log`.
2. Press `F7` -> open EvoV Menu -> create a new Male or Female character -> verify in-place camera orbit/zoom, fill-light, sliders, clothing/props, starting spawn selection, `$0` cash, and empty weapon wheel.
3. Confirm Story Mode isolation: Character Switch Wheel (`Alt`) disabled, no Story Mode mission blips/triggers/phone calls, `scripts/EvoV/characters/<id>.json` created.
4. Test density sliders & Police/Wanted toggle in `F7` -> World Settings.
5. Test Hardcore death: die -> verify no infinite loading -> respawn at nearest hospital with appearance intact, `$0` cash, and cleared weapons.
6. Test Exit Sandbox & SHVDNE `F4` Reload() -> verify clean return to Story Mode ped and camera restoration.
