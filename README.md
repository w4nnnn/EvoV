# EvoV

**English** | [Bahasa Indonesia](README.id.md)

**Bringing a taste of Red Dead Redemption 2's living world, roleplay freedom, and the dream of GTA 6 into Grand Theft Auto V Single-Player — one update at a time.**

> [!WARNING]
> **Work in Progress (WIP):** EvoV is still under active development. Expect unfinished features, ongoing tuning, and occasional bugs. Always keep a backup of your Story Mode save.

> **Single-Player Only:** EvoV is strictly for GTA V Story Mode / Single-Player. It does not touch GTA Online in any way.

---

## Why EvoV Exists

I really want to play **GTA 6** — to walk through a city that feels genuinely alive, where people react like real humans, choices have weight, and surviving on the streets feels grounded like **Red Dead Redemption 2**.

The problem is **hardware limitations**. Even when GTA 6 finally releases, my PC most likely will not be able to run it.

Instead of just waiting, **EvoV** is my way of bringing a piece of that experience into **GTA V**, a game my PC can actually run today. It is built slowly, step by step, purely for Single-Player — so anyone who wants a deeper, more reactive Los Santos without needing a high-end PC or an online roleplay server can try it too.

---

## What Is EvoV?

EvoV adds an optional **Sandbox Mode** inside GTA V Story Mode. You can turn it on whenever you want and switch back to regular Story Mode without losing your Story progress.

### What You Can Do Right Now

- **Separate Sandbox Mode (`F7`):** Press `F7` in Story Mode to open the EvoV menu and enter Sandbox Mode. Your Story Mode character (position, money, weapons, and progress) is safely kept aside and restored when you exit.
- **Your Own Characters:** Create, customize, and save multiple custom characters in an in-game character studio (face, hair, outfits, and starting location).
- **Start From Nothing (Hardcore Survival):**
  - Every new character starts with **`$0`**, **empty hands**, and a basic starter pack (**10x Bottled Water** and **10x Burger**).
  - Progress **auto-saves** automatically — there is no manual save scumming.
  - If you die, you wake up at the nearest hospital with your appearance intact, but your **cash resets to `$0`** and **all carried inventory items and weapons are lost**.
- **Bag / Inventory & Quick Slots (`I`, `1`–`5`, `Tab`):** Carry items (including cash, dirty money, and ammo) in a 30-slot bag with a weight limit and custom item icons. Drag and drop items, split or partially drop stacks with the quantity slider, tap `Tab` to peek your `1`–`5` hotbar, use food, drinks, bandages, painkillers, medkits, and armor with timed animations, progress bars, and toast notifications, and manage weapons with live ammo sync.
- **Smart Radial HUD, Vehicle Gauges & Centralized Toasts (`Z`):** Clean top-left circular gauges (Health, Armor, Hunger, Thirst, Energy), top-right `BANK | TUNAI` shards (plus contextual Pursuit, Witness, and BOLO alerts), and an always-visible bottom-left Street/Compass strip that switches to a Speedometer + Gear readout with circular Engine & Fuel gauges while driving. **Balanced Smart HUD** smoothly auto-hides vitals and Bank/Cash when safe/idle while keeping the minimap and street strip visible; tap `Z` (`D-Pad Down`) anytime for a 5-second peek, or toggle auto-hide in `F7 → Pengaturan → Umum`. All notifications appear as staggered 2-panel top-right toasts with color-coded headers, badges, and timer bars.
- **Survival Needs & Shops (`E`):** Manage Hunger, Thirst, and Energy by buying food, drinks, and light bandages at 24/7 & Rob's Liquor convenience stores, or visit 5 **Hospital Pharmacies** for full medical supplies (bandages, painkillers, and medkits).
- **Store Robberies & Minigames (`Aim` / `E`):** Hold up convenience store clerks to loot the register, force the register manually with a circular **Circle Click / Lockpick** minigame, and crack the back-room safe with a **Safe Dial** minigame for Dirty Money while risking police dispatch.
- **Fishing, Gear Upgrades & Black Market (`E` / `Space`):** Equip a fishing rod at Freshwater, Coastal, or Deep Sea waters (with dynamic hotspots), pick from 5 bait types, and reel in 20 fish species + 7 mystery loot items via the **Tension Ring** minigame. Sell legal fish or upgrade your Rod, Line, Hook, and Bobber at Fish Markets, or visit the **Illegal Fence / Black Market** for protected fish sales, Dirty-Money contraband upgrades (Lv.4–5), and Chum Lure.
- **Rob & Search NPCs (`Aim` + `E`):** Aim a weapon at an NPC and they will react dynamically — panicking, putting their hands up, running away, or fighting back depending on the situation. Walk up to a **surrendered or dead** NPC and press `E` to run a timed body search for role-based loot (civilian, gang, or police gear), transfer items both ways, or demand cash.
- **Wounds & Body Carry (`G`):** Injured NPCs can enter a wounded/limping state instead of instantly dying, and you can press `G` to pick up and carry a surrendered, wounded, or dead body over your shoulder.
- **In-Game Smartphone (`P`):** Open the EvoV Mobile HUD to read **SMS Messages** (including GPS waypoints and rental expiry alerts), check your **Maze Bank** balance and ledger, browse **Dynasty 8 Real Estate**, or adjust wallpapers and Silent/Airplane modes.
- **Properties, Interiors & Tiered Stashes (`E`):** Explore walk-in public interiors and 22 managed safehouses/DLC properties (Low/Medium/High-End apartments, DLC Eclipse Penthouse Suites, Motel, Stilt Houses, Executive Offices, and Diamond Casino Penthouse). Properties stay locked with hidden map blips until you **Survey/View**, **Rent** (in-game day timer with 25%/10% SMS reminders and hardcore expiry), or **Buy** them via Dynasty 8 — complete with persistent tiered **Stashes** and automatic interior restore on rejoin.
- **World Controls & Dev Tools (`F7`):** Adjust pedestrian density, traffic density, toggle police response, toggle Smart HUD auto-hide, or use the Dev tab (cash/bank, item spawns, vitals refill, and coordinate logger) directly from the in-game settings menu.

### Controls

| Key / Control | What It Does |
|---|---|
| `F7` | Open / close the EvoV Menu (also closes Character Creator) |
| `Q` / `E` or `LB` / `RB` | Rotate camera in Character Creator |
| `Esc` | Close active EvoV menu / cancel Character Creator |
| `I` | Open / close Inventory bag |
| `P` | Open / close Smartphone (Messages, Maze Bank, Dynasty 8, Settings) |
| `1`–`5` | Quick-use items in hotbar slots |
| `Tab` | Peek hotbar strip (`1`–`5`) |
| `Z` / `D-Pad Down` | Peek Smart HUD (temporarily show vitals & Bank/Cash for 5 seconds) |
| `Right Click` (Aim) | Intimidate an NPC (startle, surrender, flee, or fight back) |
| `E` | Search a surrendered or dead NPC (loot UI), demand cash, enter/exit interior doors, or open property Stash |
| `G` | Pick up / drop a surrendered, wounded, or dead body |
| `T` | Restrain / release a surrendered NPC |

*(Default keys can be changed in `scripts/EvoV/config.json`.)*

---

## How to Install & Build

EvoV supports both **GTA V Legacy** and **GTA V Enhanced**. Make sure you use the files that match your game edition.

### Requirements

| Edition | Game | Required Mod Loader & Libraries |
|---|---|---|
| **Legacy** | GTA V Legacy (`1.0.3889.0`) | ScriptHookV (`dinput8.dll`) + **ScriptHookVDotNet nightly** (`v3.7.0-nightly.212+`) + **LemonUI v2.2** (`LemonUI.SHVDN3.dll`) |
| **Enhanced** | GTA V Enhanced (`1.0.1158.13`) | ScriptHookV (`dinput8.dll`) + **ScriptHookVDotNetEnhanced** (`v1.1.0.6`) + **LemonUI v2.2** (`LemonUI.SHVDN3.dll`) |

> **Important notes:**
> - Use **only one** ASI loader (`dinput8.dll`) in your game folder. Remove duplicate loaders (`dsound.dll` or `xinput1_4.dll`) if present.
> - **GTA V Enhanced build `1.0.1158.16`** is **not** supported by ScriptHookV yet. Avoid updating Enhanced to that build until ScriptHookV supports it.

### Install Steps (Windows)

1. Install **ScriptHookV** and the matching **ScriptHookVDotNet** version for your edition into your main GTA V folder (next to `GTA5.exe` or `GTA5_Enhanced.exe`).
2. Create a lowercase `scripts/` folder inside your GTA V folder if it does not exist yet.
3. Place **`EvoV.dll`** (matching your edition) and **`LemonUI.SHVDN3.dll`** inside `scripts/`.
4. *(Recommended)* Copy the default asset folders into `scripts/EvoV/`:
   - `scripts/EvoV/inventory/items.json` and `scripts/EvoV/inventory/icons/*.png`
   - `scripts/EvoV/hud/icons/*.png` (256x256 anti-aliased radial HUD rings & icons)
   - `scripts/EvoV/minigames/assets/` and `scripts/EvoV/phone/icons/`
   *(Running `./tools/build.sh <edition> <scripts-dir>` copies all assets automatically.)*
5. Launch **Story Mode** and press **`F7`** to open EvoV.
   - EvoV automatically creates its settings, saves, and logs inside `scripts/EvoV/`.

### Install on Linux / Steam Proton (Verified)

Verified working on **GTA V Legacy `1.0.3889.0`** with **Proton Experimental** (GE-Proton11.3 also works), no launch options needed. Based on [ScriptHookVDotNetEnhanced Discussion #17](https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced/discussions/17).

1. Set GTA V's Steam compatibility tool to **Proton Experimental**.
2. Launch the game once so Steam generates the Proton prefix (`~/.local/share/Steam/steamapps/compatdata/271590/pfx`).
3. Install the required Windows runtimes into the prefix:
   ```bash
   protontricks 271590 dotnet48 vcrun2022
   ```
   <details>
   <summary>If <code>dotnet48</code> fails with error 1603 (<code>FDICopy failed ... netfx_core.mzz</code>)</summary>

   Run `winetricks` directly against the prefix:
   ```bash
   export WINEPREFIX="$HOME/.local/share/Steam/steamapps/compatdata/271590/pfx"
   winetricks -q dotnet48
   winetricks win10
   ```
   </details>
4. Place `dinput8.dll`, `ScriptHookV.dll`, `ScriptHookVDotNet-Loader.asi`, `ScriptHookVDotNet.ini`, `ScriptHookVDotNet.dll`, `ScriptHookVDotNet2.dll`, and `ScriptHookVDotNet3.dll` in your GTA V root folder.
5. **No launch options are required.** If the loader does not start, try adding:
   ```bash
   WINEDLLOVERRIDES="dinput8=n,b" %command%
   ```
6. On first launch, accept the `rundll32.exe` popup — do not close/kill it.
7. Create a lowercase `scripts/` folder in the game root and place `EvoV.dll`, `LemonUI.SHVDN3.dll`, and the `EvoV/` assets (`inventory/`, `hud/icons/`, `minigames/`, `phone/`) inside it.
8. Launch Story Mode and press **`F7`**. Logs are saved to `scripts/EvoV/logs/evov.log`.

<details>
<summary><strong>Build from Source (for developers or manual compiling)</strong></summary>

1. Make sure the `.NET` SDK is installed.
2. For **Legacy** builds, place `ScriptHookVDotNet3.dll` and `LemonUI.SHVDN3.dll` in `libs/legacy/` (see `libs/legacy/README.md`).
3. Run the build script (builds `EvoV.dll` and optionally copies the DLL + `items.json` + inventory, HUD, minigame, and phone icons into your `scripts/` folder):

```bash
chmod +x tools/build.sh

# Build Enhanced (default)
./tools/build.sh

# Build Legacy
./tools/build.sh legacy

# Build & copy directly into your GTA V scripts folder
./tools/build.sh legacy "$HOME/.local/share/Steam/steamapps/common/Grand Theft Auto V/scripts"
./tools/build.sh enhanced "/path/to/Grand Theft Auto V Enhanced/scripts"
```

> **Tip:** Set `ReloadKeyBinding=F5` in `ScriptHookVDotNet.ini` so you can reload `EvoV.dll` in-game after rebuilding without restarting GTA V.

</details>

---

## Development Progress

| Feature | Status | Notes |
|---|---|---|
| Separate Sandbox Mode & safe Story Mode return (`F7`) | ✅ Playable Now | Story character is restored on exit |
| Custom character slots & Creator Studio | ✅ Playable Now | Face, hair, outfits, and spawn presets |
| Hardcore survival economy, auto-save & hospital respawn | ✅ Playable Now | Starts at `$0`, loses cash & weapons on death |
| Smart Radial HUD, Vehicle Gauges & Centralized Toasts (`Z`) | ✅ Playable Now | High-res 256x256 circular survival & vehicle rings, Balanced Smart HUD auto-hide with `Z` peek, always-on Street/Compass/Speedometer strip, and staggered 2-panel top-right toasts |
| Bag / Inventory (`I`), hotbar (`1`–`5`, `Tab`), consumables & icons | ✅ Playable Now | Custom icons, cash & dirty money items, live ammo sync, stack split & partial drop slider, timed animations, 3-row toasts & DXVK-safe throttled texture cache |
| Survival needs, Convenience Stores & Hospital Pharmacies (`E`) | ✅ Playable Now | Hunger/Thirst/Energy HUD; food, drinks & light bandages at 24/7 & Rob's Liquor; full medical stock at 5 Hospital Pharmacies |
| Store robberies & circular minigames (`Aim` / `E`) | ✅ Playable Now | Clerk holdup, manual register forcing (`Circle Click` with trailing grace), back-room `Safe Dial` cracking & Dirty Money payouts |
| Fishing system, 5-level gear upgrades & Black Market Fence | ✅ Playable Now | 20 fish species + 7 mystery loot, 5 baits (Dirty-Money Chum Lure), `Tension Ring` reeling, dynamic hotspots, Fish Market & Black Market Lv.4–5 upgrades |
| Search & loot surrendered / dead NPCs (`E`) | ✅ Playable Now | Timed body search, role-based loot (civilian/gang/police), two-way bag transfer + `TAKE ALL` |
| Aim intimidation, NPC fear reactions & wound/limp state | ✅ Playable Now | Ongoing in-game balance & tuning |
| Pick up & carry NPC bodies (`G`) | ✅ Playable Now | Works on surrendered, wounded, and dead NPCs |
| Restrain / release surrendered NPCs (`T`) | ✅ Playable Now | Tie up surrendered NPCs on foot |
| Crime witnesses, police BOLO & wanted/DPO patrols | ✅ Playable Now | Witness reporting, police search zones & persistent DPO |
| Properties, interiors & tiered Stashes (`E`, Dynasty 8) | ✅ Playable Now | 22 managed safehouses/DLC properties (Survey/Rent/Buy), persistent tiered Stashes & walk-in public interiors |
| Deeper living-world & single-player roleplay systems | 🗺️ Planned | Future updates |

---

## License

EvoV is released under the **MIT License** — see [LICENSE](LICENSE).
