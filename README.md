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
| Aim-triggered NPC fear (hands-up startle, flee / surrender / combat), wound/limp state, sticky surrender | ✅ Working (in-code verified 2026-12-15; 495 unit tests) — in-game tuning remains |
| Slot-based inventory: weight, stacks, hotbar, drag-drop UI, data-driven consumables | ✅ Working |
| NPC inventory looting on surrender (E to search) | ✅ Working (ephemeral loot; persistence planned) |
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

## Inventory & NPC Looting

- **Slot-Based Inventory (`I`):** 30-slot grid (5×6) with a 45 kg weight budget, stacking/splitting/moving, drag-and-drop with an item detail panel, a `1`–`5` hotbar, and per-profile persistence at `scripts/EvoV/characters/<id>.inventory.json`.
- **Item Definitions:** `scripts/EvoV/inventory/items.json` (auto-seeded with defaults) defines item labels, weights, stack limits, and consumable effects (`HealAmount` / `ArmorAmount`); edit it to add items without code changes.
- **Weapons as Items:** Equipping a weapon item hands it to the player ped and mirrors it into the profile loadout; unequipping returns the remaining ammo to the item instance.
- **Consumables with Cooldown:** Medkits, first aid, food/drink, and armor apply their data-driven effects with a 1 s cooldown between uses.
- **NPC Looting on Surrender:** Aim at an NPC to frighten it; once it surrenders, stand within 1.5 m and press `E` to open a split-screen loot UI (your inventory on the left, the NPC's on the right). Transfer items individually or use `TAKE ALL`. Loot is ephemeral per NPC and the UI closes automatically when you walk away or the NPC recovers.

---

## Requirements

EvoV ships as two editions built from the same source:

| Edition | Game | Runtime | Reference assemblies |
|---|---|---|---|
| **Enhanced** (default) | GTA V Enhanced | ScriptHookV + **SHVDNE v1.1.0.6** (`ScriptHookVDotNet3.dll`) | `libs/ScriptHookVDotNet3.dll`, `libs/LemonUI.SHVDN3.dll` |
| **Legacy** | GTA V Legacy | ScriptHookV + **SHVDN nightly v3.7.0-nightly.212+** (`ScriptHookVDotNet3.dll`) | `libs/legacy/ScriptHookVDotNet3.dll`, `libs/legacy/LemonUI.SHVDN3.dll` (see `libs/legacy/README.md`) |

Both editions use **LemonUI v2.2** and target **.NET Framework 4.8** (`net48`, `x64` — e.g. `dotnet48` in a Proton/Wine prefix on Linux).

- **Grand Theft Auto V** — Enhanced (`GTA5_Enhanced.exe`, Steam AppID `3240220`) or Legacy
- **ScriptHookV** (`dinput8.dll` ASI loader — the official zip ships `dinput8.dll` as its loader; use only one loader and delete `dsound.dll` / `xinput1_4.dll` from the game root if present, to avoid double-loading)
- **ScriptHookVDotNet** — SHVDNE `v1.1.0.6` (Enhanced) or SHVDN nightly `v3.7.0-nightly.212+` (Legacy), both providing `ScriptHookVDotNet3.dll`
- **LemonUI v2.2** (`LemonUI.SHVDN3.dll`)

> **Game build note:** ScriptHookV supports **Enhanced `1.0.1158.13`** and **Legacy `1.0.3889.0`**. Enhanced game build **`1.0.1158.16` is not supported** by ScriptHookV yet; do not update to it until ScriptHookV ships support.

---

## Build & Installation

### Build from Source

`tools/build.sh` builds one edition at a time and runs the unit tests first.

```bash
chmod +x tools/build.sh

# Enhanced (default)
./tools/build.sh
# -> src/EvoV/bin/Release-Enhanced/EvoV.dll

# Legacy (requires the DLLs in libs/legacy/, see libs/legacy/README.md)
./tools/build.sh legacy
# -> src/EvoV/bin/Release-Legacy/EvoV.dll
```

Deploy to a GTA V `scripts/` folder by passing it as the second argument (no second
argument means no deploy):

```bash
./tools/build.sh enhanced "/path/to/Grand Theft Auto V Enhanced/scripts"
./tools/build.sh legacy   "/path/to/Grand Theft Auto V/scripts"

# or via environment variables:
GTA5_ENHANCED_SCRIPTS_DIR="/path/to/.../scripts" ./tools/build.sh
GTA5_LEGACY_SCRIPTS_DIR="/path/to/.../scripts"   ./tools/build.sh legacy
```

Manual `dotnet` commands (per edition):

```bash
dotnet restore EvoV.sln
dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --verbosity normal

# Enhanced
dotnet build src/EvoV/EvoV.csproj -c Release -p:Edition=Enhanced --no-restore

# Legacy (fails with a clear EvoV: error until libs/legacy/ DLLs are present)
dotnet build src/EvoV/EvoV.csproj -c Release -p:Edition=Legacy --no-restore
```

`Edition` defaults to `Enhanced`. Output is written to an edition-specific folder
(`bin/Release-Enhanced/` or `bin/Release-Legacy/`) so the two artifacts never
overwrite each other. The assembly name is `EvoV` for both editions.

> **Hot reload:** set `ReloadKeyBinding=F5` in `ScriptHookVDotNet.ini`, rebuild `EvoV.dll`, then press `F5` in-game to reload all scripts without restarting GTA V.

### Install into GTA V

1. Install the runtime for your edition:
   - **Enhanced:** ScriptHookV, SHVDNE `v1.1.0.6` (`ScriptHookVDotNet3.dll`), and LemonUI `v2.2` (`LemonUI.SHVDN3.dll`).
   - **Legacy:** ScriptHookV, SHVDN nightly `v3.7.0-nightly.212+` (`ScriptHookVDotNet3.dll`), and LemonUI `v2.2` SHVDN3 (`LemonUI.SHVDN3.dll`).
2. Copy the matching build into your `scripts/` folder as `EvoV.dll`:
   - Enhanced: `src/EvoV/bin/Release-Enhanced/EvoV.dll`
   - Legacy: `src/EvoV/bin/Release-Legacy/EvoV.dll`
3. Launch Story Mode. EvoV creates its data folder next to the DLL at `scripts/EvoV/`:
   - `scripts/EvoV/config.json` — global settings (`ToggleMenuKey`, density, wanted, auto-save, debug flags)
   - `scripts/EvoV/characters/*.json` — per-character persistent profiles
   - `scripts/EvoV/inventory/items.json` — item catalog (auto-seeded with defaults)
   - `scripts/EvoV/logs/evov.log` — diagnostic & crash log

---

## Linux / Proton Installation (verified)

Verified working on 2026-12-13: GTA V Legacy `1.0.3889.0` on Proton Experimental (GE-Proton11.3 also verified), no launch options. The .NET/Mono workaround comes from [ScriptHookVDotNetEnhanced Discussion #17](https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced/discussions/17).

1. Set the game's Steam compatibility to **Proton Experimental** (GE-Proton11.3 also works).
2. Launch the game once so Steam creates the prefix `~/.local/share/Steam/steamapps/compatdata/271590/pfx`.
3. Install the runtimes into the prefix:

   ```bash
   protontricks 271590 dotnet48 vcrun2022
   ```

   If `dotnet48` fails (`FDICopy failed ... netfx_core.mzz`, error 1603), use winetricks directly:

   ```bash
   export WINEPREFIX="$HOME/.local/share/Steam/steamapps/compatdata/271590/pfx"
   winetricks -q dotnet48
   winetricks win10
   ```

4. Place the runtime files at the game root (next to `GTA5.exe`): `dinput8.dll`, `ScriptHookV.dll`, `ScriptHookVDotNet-Loader.asi`, `ScriptHookVDotNet.ini`, `ScriptHookVDotNet.dll`, `ScriptHookVDotNet2.dll`, `ScriptHookVDotNet3.dll`.
5. **No launch options are required** on this setup (verified 2026-12-13). Fallback if the loader does not start: add `WINEDLOVERRIDES="dinput8=n,b" %command%` to the launch options.
6. On first launch, accept the `rundll32.exe` popup — do not kill it.
7. **Legacy-only:** create a lowercase `scripts/` folder in the game root and put `EvoV.dll` and `LemonUI.SHVDN3.dll` there. EvoV data lands in `scripts/EvoV/` on first run.
8. Verify: `F7` opens the EvoV menu. Logs are at `scripts/EvoV/logs/evov.log`, plus `asiloader.log` / `ScriptHookVDotNet.log` in the game root.

> This method also applies to Enhanced `1.0.1158.13` with SHVDNE (the Discussion #17 method). Enhanced `1.0.1158.16` remains unsupported by ScriptHookV.

---

## Controls

| Key / Control | Action |
|---|---|
| `F7` (default, `ToggleMenuKey` in `config.json`) | Open / close EvoV Sandbox Menu (also dismisses Creator if open) |
| `Q` / `E` or `LB` / `RB` (in Character Creator) | Orbit Creator camera around character |
| `Esc` / Back (in Character Creator) | Cancel Creator and restore previous character / Story Mode |
| `I` (`InventoryToggleKey` in `config.json`) | Open / close inventory |
| `1`–`5` | Hotbar: quick-use an inventory slot |
| `E` (Context) | Search a surrendered NPC (loot) / extortion: cash grab on a hands-up NPC, or wounded-surrender lock |
| `G` (`CarryBodyKey` in `config.json`) | Pick up / drop a surrendered, wounded, or dead body |
| Right click (aim) at an NPC | The NPC gets frightened: hands-up startle and a hold-up reaction (flee / surrender / combat). The fear lingers ~5 s after you stop aiming. |

---

## License

EvoV is released under the **MIT License** — see [LICENSE](LICENSE).

### Open-Source Attribution

EvoV's Step 1 architecture is a clean-room `.NET Framework 4.8` / GTA V Enhanced (Gen9) implementation inspired by the architectural patterns of **[KernelPryanic/FreemodeIdentity](https://github.com/KernelPryanic/FreemodeIdentity)** (MIT License) — specifically the isolated Freemode identity model, Story Mode state snapshot/restore lifecycle, separate wallet/loadout persistence, and `SET_PED_DEFAULT_COMPONENT_VARIATION` freemode initialization order.
