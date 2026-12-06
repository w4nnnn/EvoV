# Sandbox Full Map Reveal Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Automatically reveal the entire minimap and pause map (hide Fog of War) when entering Sandbox Mode and restore normal Fog of War on Sandbox exit/abort.

**Architecture:** Add a typed Gen9 native wrapper `SetMinimapHideFow(bool toggle)` in `EvoVNatives` and invoke it in `StoryIsolationModule` lifecycle hooks (`OnSandboxEnter`, `RunPeriodicSweep`, and `OnSandboxExit`).

**Tech Stack:** C# (`.NET Framework 4.8`, `net48`), ScriptHookVDotNetEnhanced (`SHVDNE v1.1.0.6`), GTA V Enhanced (`natives_gen9.json`), xUnit (`EvoV.Tests`).

**Spec:** `docs/superpowers/specs/2026-12-06-sandbox-reveal-map-design.md`

## Global Constraints
- Target runtime: GTA V Enhanced (Gen9) + SHVDNE `v1.1.0.6`, Single-Player only.
- Native hash verified against `context/gta5-nativedb-data/natives_gen9.json`: `HUD::SET_MINIMAP_HIDE_FOW` = `0xF8DEE0A5600CBB93UL`, param `BOOL toggle`, return `void`.
- No `EvoVConfig` or menu changes (Opsi A: always enabled in Sandbox).

## Review Focus
- Exiting Sandbox or unloading/aborting SHVDNE while Sandbox is active must call `SetMinimapHideFow(false)` so Story Mode Fog of War never leaks.
- Respawning or game-state resets while in Sandbox must keep the map revealed via the 500 ms periodic sweep.

---

### Task 1: Add `SetMinimapHideFow` to `EvoVNatives` and wire into `StoryIsolationModule`

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs`
- Modify: `src/EvoV/Sandbox/StoryIsolationModule.cs`

**Interfaces:**
- Produces: `public static void EvoVNatives.SetMinimapHideFow(bool toggle)`

- [x] **Step 1: Add Gen9 hash constant and static wrapper in `src/EvoV/GameBridge/EvoVNatives.cs`**

Add `private const ulong HashSetMinimapHideFow = 0xF8DEE0A5600CBB93UL;` and `public static void SetMinimapHideFow(bool toggle)` calling `Function.Call((Hash)HashSetMinimapHideFow, toggle);`.

- [x] **Step 2: Call `EvoVNatives.SetMinimapHideFow` in `src/EvoV/Sandbox/StoryIsolationModule.cs`**

Call `EvoVNatives.SetMinimapHideFow(true);` in `OnSandboxEnter()` and `RunPeriodicSweep()`, and `EvoVNatives.SetMinimapHideFow(false);` in `OnSandboxExit()`.

- [x] **Step 3: Run unit tests and build `EvoV.dll`**

Run: `./tools/build.sh`
Expected: All existing xUnit tests pass (`0` failures) and `src/EvoV/bin/Release/EvoV.dll` builds with exit code `0`.
