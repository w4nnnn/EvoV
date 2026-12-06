# EvoV — Step 1 Design Spec: Custom Freemode Character & Hard Sandbox Isolation

**Date:** 2026-12-06
**Project:** EvoV (RDR2 & GTA 6-inspired modular gameplay framework for GTA V Enhanced)
**Scope:** Step 1 Foundation — Isolated Freemode Character, Character Creator, Hard Story Mode Isolation, and Hardcore Survival Loop

---

## 1. Project Context & Vision
EvoV aims to bring Red Dead Redemption 2 (RDR2) and GTA 6-inspired gameplay mechanics into **GTA V Enhanced (Gen9, Steam AppID `3240220`)** step-by-step inside a single modular C# framework (`EvoV.dll`) running on **ScriptHookVDotNetEnhanced (SHVDNE) v1.1.0.6** and **LemonUI v2.2** targeting `.NET Framework 4.8` (`net48`, `x64`), running on Arch Linux via Steam Proton (`GTX 1650 4GB`, `i3-12100F`, `16GB RAM`).

Step 1 establishes the clean sandbox foundation required before adding RDR2/GTA 6 systems (such as restricted weapon carry/holsters, witness/crime systems, cores/needs, or custom shops) in future steps.

---

## 2. Locked Design Decisions (from `/grill-me` Interview)

### 2.1 Entry Flow & Sandbox Activation
- **Manual Activation:** The game loads normally into Story Mode (Michael/Franklin/Trevor). The user enters or exits Sandbox Mode manually via the unified EvoV LemonUI menu (`F7` default hotkey, configurable in `config.json`).
- **Story Mode Snapshot & Restore:** Entering Sandbox snapshots the active Story Mode character's model, position, heading, health, and armor in memory so exiting Sandbox cleanly restores Story Mode without corrupting Rockstar saves.

### 2.2 Multi-Slot Profiles & JSON Persistence
- **Multi-Slot Profiles:** Supports multiple custom character slots (`mp_m_freemode_01` and `mp_f_freemode_01`), each stored in its own JSON file under `scripts/EvoV/characters/<id>.json`.
- **Zero External Dependencies:** Uses built-in `.NET Framework 4.8` libraries only (`System.Runtime.Serialization.Json.DataContractJsonSerializer`), requiring zero extra DLLs beyond `ScriptHookVDotNet3.dll` and `LemonUI.SHVDN3.dll`.
- **Atomic Saves:** All config/profile writes write to a temporary file first and atomically replace the target file to prevent corruption during crashes.

### 2.3 Character Creator (LemonUI)
- **Full Step 1 Creator + Presets:** Includes ready-to-use Male/Female starter presets plus full customization menus for:
  - Gender (`mp_m_freemode_01` / `mp_f_freemode_01`)
  - Heritage / Genetics (`SET_PED_HEAD_BLEND_DATA`)
  - 20 Face Micro-Morph features (`SET_PED_MICRO_MORPH`)
  - Hair, Hair Color & Highlight (`SET_PED_HAIR_TINT`)
  - Eye Color (`SET_HEAD_BLEND_EYE_COLOR`)
  - Head Overlays: Blemishes, Facial Hair, Eyebrows, Ageing, Makeup, Blush, Complexion, Sun Damage, Lipstick, Moles/Freckles, Chest Hair, Body Blemishes (`SET_PED_HEAD_OVERLAY`, `SET_PED_HEAD_OVERLAY_TINT`)
  - Clothing Components (`SET_PED_COMPONENT_VARIATION`) & Props (`SET_PED_PROP_INDEX`, `CLEAR_PED_PROP`)
- **In-Place Preview Camera:** Orbits and zooms (Face / Full-Body) around the player's current world position with a subtle fill-light (`DRAW_LIGHT_WITH_RANGE`), without teleporting to an interior studio.
- **Selectable First Spawn:** When finalizing a newly created character, the player chooses an initial spawn point from preset world locations.

### 2.4 Hard Story Mode Isolation & World Simulation
- **Hard Isolation:** While Sandbox is active:
  - Character Switch Wheel controls are disabled every frame and any active player switch is stopped.
  - Story Mode mission triggers, character controllers, phone/random event/story shop/activity scripts are terminated via `TERMINATE_ALL_SCRIPTS_WITH_THIS_NAME` (carefully excluding core session scripts like `main` / `main_persistent`).
  - Story Mode mission blips are hidden (`SET_BLIP_DISPLAY`).
  - Vanilla autosave triggers are cleared (`CLEAR_CODE_REQUESTED_AUTOSAVE`).
  - Vanilla death/arrest hospital restart is suppressed (`PAUSE_DEATH_ARREST_RESTART(true)`, `IGNORE_NEXT_RESTART(true)`, `SET_FADE_OUT_AFTER_DEATH(false)`, `SET_FADE_OUT_AFTER_ARREST(false)`).
- **Configurable Living World:**
  - Ambient pedestrians and vehicles remain active with configurable density multipliers (`0.0f`–`1.0f`) in `EvoV` settings to optimize CPU/GPU frame time on GTX 1650 + i3-12100F.
  - Police / Wanted Level is active by default and toggleable on/off from the EvoV menu.

### 2.5 Hardcore Survival Economy, Respawn & HUD
- **Hardcore Starter State:** Brand-new profiles start with `\$0` cash and empty hands (no weapons).
- **Auto-Save Only:** No manual save button (prevents save-scumming). Auto-saves periodically (`30s` default), on profile creation/edit, on respawn, on profile switch, and when exiting Sandbox or unloading scripts.
- **Structured Loadout Schema:** Saved weapons record `WeaponHash`, `Ammo`, and component/tint hashes in a structured list ready for future RDR2/GTA 6 carry-limit/holster rules.
- **Custom Hardcore Respawn:** When the player dies in Sandbox, EvoV handles death directly (preventing infinite loading or model reset): screen fades out, player resurrects (`RESURRECT_PED` / `NETWORK_RESURRECT_LOCAL_PLAYER`) at the nearest hospital, appearance is re-applied, wanted level is cleared, and **Hardcore Full Penalty** wipes carried `Cash` (`0`) and `Weapons` (empty) before auto-saving and fading back in.
- **Lightweight Survival HUD:** Displays isolated `$Cash` and `[SANDBOX]` status using LemonUI `ScaledText`, while hiding vanilla Story Mode cash HUD components (`HIDE_HUD_COMPONENT_THIS_FRAME`) so Story Mode money never leaks onto screen.

### 2.6 Diagnostics, Logging & Debug Tooling
- **Structured File Logging (`evov.log`):** All lifecycle events (`Info`), recoverable anomalies (`Warn`), and exceptions with full stack traces (`Error`) are logged to `scripts/EvoV/logs/evov.log` with automatic log rotation (`evov.prev.log` when exceeding `MaxLogFileSizeKb`).
- **Verbose Debug Mode:** `EnableDebugLog` (toggleable in `config.json` and the `F7` menu) enables granular `Debug` traces for native calls, script sweeps, auto-save timing, and respawn transitions without spamming disk during normal play.
- **Exception & Crash Diagnostics:** `TickScheduler` isolates per-module exceptions, tracks per-module error counts and tick execution timing, and `EvoVScript` logs unhandled/lifecycle errors with current Sandbox & Ped context.
- **In-Game Debug Submenu & Overlay:** The `F7` menu includes a `Debug & Diagnostics` submenu to toggle verbose logging, toggle a lightweight on-screen telemetry overlay (FPS/tick time, active profile/model, error count, recent errors), and dump a full state snapshot to `evov.log`.

### 2.7 Open-Source Licensing & Verification Rules
- Architectural patterns for isolated Freemode identity, separate wallet/loadout, and persistent appearance follow `KernelPryanic/FreemodeIdentity` (MIT License) rewritten cleanly for EvoV's modular framework, with proper credit and MIT notice in `README.md`.
- Do not copy code from non-MIT/BSD/zlib repositories (e.g., verify `AmeliePick/CustomPlayer` license before any direct code reuse; prefer clean-room Gen9 implementation).
- Every native hash and SHVDNE/LemonUI API must be verified against `context/gta5-nativedb-data/natives_gen9.json`, `context/docs/ScriptHookVDotNet3.xml`, and `context/docs/LemonUI.SHVDN3.xml`.

---

## 3. Future Roadmap Context (Beyond Step 1)
1. **Step 1 (This Spec):** Isolated Freemode Character, Character Creator, Hard Story Isolation, Hardcore Survival Respawn & Auto-Save.
2. **Step 2 (Planned):** RDR2/GTA 6 Limited Weapon Carry / Holster & Trunk Stash (reusing `WeaponLoadoutEntry` schema from Step 1).
3. **Step 3 (Planned):** Custom Economy, Survival Needs/Cores, & Custom World Interactions/Shops (replacing disabled vanilla shops).
4. **Step 4 (Planned):** Witness/Crime System & Centralized `NpcState` Registry (`ped.Handle`-keyed state machine).
