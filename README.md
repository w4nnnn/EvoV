# EvoV

**A living-world gameplay framework for Grand Theft Auto V Enhanced — chasing the depth of Red Dead Redemption 2, the freedom of a roleplay server, and the promise of GTA 6, one module at a time.**

> [!WARNING]
> **Work in Progress (WIP).** EvoV is under active development. Only **Step 1** (isolated freemode sandbox + hardcore survival) is functional today; everything else on the roadmap is planned, in progress, or experimental. Expect breaking changes, incomplete systems, and bugs. Use it on a backed-up save.

> **Single-Player Only:** EvoV is strictly for GTA V Enhanced Story Mode / Single-Player. It contains no GTA Online hooks, bypasses, or multiplayer features.

---

## Vision

EvoV is a **modular C# gameplay framework** for GTA V Enhanced (Gen9 / Single-Player) that aims to grow into a deep, systems-driven sandbox:

- **RDR2-grade world reactivity** — living NPCs, believable witnesses, consequences.
- **Roleplay-server depth** — profiles, economy, survival, and identity, without a server.
- **A GTA 6-style "next-gen" feel** — smarter AI law enforcement and a world that remembers.

None of that is finished. The goal is to build it **incrementally and in the open**, one tested step at a time, inside a single unified script (`EvoV.dll`).

---

## Current Status

| Area | Status |
|---|---|
| Isolated freemode sandbox & story snapshot | ✅ Working (Step 1) |
| Multi-slot freemode profiles & in-game character creator | ✅ Working (Step 1) |
| Hardcore survival economy, auto-save, hospital respawn | ✅ Working (Step 1) |
| NPC AI, witnesses, BOLO/DPO search & pursuit | 🚧 In progress |
| Deeper world simulation / roleplay systems | 🗺️ Planned |

---

## Step 1 Features: Isolated Freemode Sandbox & Hardcore Survival

- **Manual Sandbox Entry & Story Snapshot (`F7`):** Launch into Story Mode normally, then toggle into isolated Sandbox Mode via the `EvoV` menu (`F7` by default, configurable in `config.json`). Entering Sandbox snapshots your active Story Mode character's model, coordinates, heading, health, and armor in memory and cleanly restores them when exiting Sandbox or reloading SHVDNE.
- **Multi-Slot Freemode Profiles:** Create, switch, edit, and delete multiple `mp_m_freemode_01` / `mp_f_freemode_01` character slots persisted atomically under `scripts/EvoV/characters/<id>.json`.
- **In-Place LemonUI Character Creator:** Customize Gender, Starter Presets, Heritage (parent shape/skin genetics), 20 Face Micro-Morphs, Hair & Tints, Eye Color, 13 Head Overlays & Tints, Clothing Components & Props, and Starting Spawn with an in-place orbit camera (`Q`/`E` or `LB`/`RB` / menu rotate), Face/Full-Body zoom, and soft fill lighting.
- **Hard Story Mode Isolation:** While Sandbox is active, Character Switch Wheel controls are disabled, Story Mode mission/event/activity/vanilla shop scripts are swept and terminated (excluding core session scripts), Story Mode mission blips are hidden, vanilla autosaves are cleared, and vanilla death/arrest restarts are suppressed.
- **World Simulation Settings:** Adjust pedestrian and vehicle density multipliers (`0.0`–`1.0`) and toggle Police / Wanted levels directly from `F7 -> World Settings`.
- **Hardcore Survival Economy & Respawn:**
  - New characters start with **`$0` cash** and **empty hands (no weapons)**.
  - **Auto-Save Only** (no manual save button) — saves periodically (`30s` default), on character creation/edit/switch, on respawn, and on Sandbox exit or script abort.
  - **Hardcore Death Penalty:** Dying in Sandbox fades out, resurrects your freemode character at the nearest hospital with appearance intact, clears wanted level, wipes carried **Cash to `$0`** and **Weapons to empty**, auto-saves, and fades back in.
- **Diagnostics & Telemetry:** Rotating log file (`scripts/EvoV/logs/evov.log` / `evov.prev.log`), per-module `TickScheduler` exception isolation, and `F7 -> Debug & Diagnostics` for verbose debug logging, an on-screen telemetry overlay, and full state snapshot dumps.

---

## Requirements

- **Grand Theft Auto V Enhanced** (`GTA5_Enhanced.exe`, Steam AppID `3240220`)
- **ScriptHookV** (`xinput1_4.dll` ASI loader)
- **ScriptHookVDotNetEnhanced (SHVDNE) v1.1.0.6** (`ScriptHookVDotNet3.dll`)
- **LemonUI v2.2** (`LemonUI.SHVDN3.dll`)
- **.NET Framework 4.8** (`net48`, `x64` — e.g. `dotnet48` in Proton/Wine prefix on Linux)

---

## Build & Installation

### Build from Source

Run the unit tests and build `EvoV.dll` (`Release`, `net48` / `x64`):

```bash
chmod +x tools/build.sh
./tools/build.sh
```

Or deploy directly into your GTA V Enhanced `scripts/` directory:

```bash
./tools/build.sh "/path/to/Grand Theft Auto V Enhanced/scripts"
# or:
GTA5_ENHANCED_SCRIPTS_DIR="/path/to/Grand Theft Auto V Enhanced/scripts" ./tools/build.sh
```

Manual `dotnet` commands:

```bash
dotnet restore EvoV.sln
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --verbosity normal
dotnet build src/EvoV/EvoV.csproj -c Release --no-restore
```

### Install into GTA V Enhanced

1. Install ScriptHookV, SHVDNE `v1.1.0.6` (`ScriptHookVDotNet3.dll`), and LemonUI `v2.2` (`LemonUI.SHVDN3.dll`) into your GTA V Enhanced installation / `scripts/` folder.
2. Copy `src/EvoV/bin/Release/EvoV.dll` to `<GTA V Enhanced>/scripts/EvoV.dll`.
3. Launch Story Mode. EvoV creates its data folder next to the DLL at `scripts/EvoV/`:
   - `scripts/EvoV/config.json` — global settings (`ToggleMenuKey`, density, wanted, auto-save, debug flags)
   - `scripts/EvoV/characters/*.json` — per-character persistent profiles
   - `scripts/EvoV/logs/evov.log` — diagnostic & crash log

---

## Controls

| Key / Control | Action |
|---|---|
| `F7` (default, `ToggleMenuKey` in `config.json`) | Open / close EvoV Sandbox Menu (also dismisses Creator if open) |
| `Q` / `E` or `LB` / `RB` (in Character Creator) | Orbit Creator camera around character |
| `Esc` / Back (in Character Creator) | Cancel Creator and restore previous character / Story Mode |

---

## License

EvoV is released under the **MIT License** — see [LICENSE](LICENSE).

### Open-Source Attribution

EvoV's Step 1 architecture is a clean-room `.NET Framework 4.8` / GTA V Enhanced (Gen9) implementation inspired by the architectural patterns of **[KernelPryanic/FreemodeIdentity](https://github.com/KernelPryanic/FreemodeIdentity)** (MIT License) — specifically the isolated Freemode identity model, Story Mode state snapshot/restore lifecycle, separate wallet/loadout persistence, and `SET_PED_DEFAULT_COMPONENT_VARIATION` freemode initialization order.
