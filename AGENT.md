# AGENT.md — Project EvoV

## 1. Identitas & Visi Project
- **Nama Project:** `EvoV`
- **Tujuan:** Mengimplementasikan mekanik gameplay terinspirasi **Red Dead Redemption 2 (RDR2)** dan **GTA 6** ke dalam **GTA V** (Legacy & Enhanced, dual-target) secara modular dan bertahap (*step-by-step*).
- **Mode Target:** Single-Player / Story Mode saja. **Dilarang menyentuh GTA Online.**

---

## 2. Konteks Teknis & Runtime
- **Game:** GTA V **Legacy** (Steam AppID `271590`, `GTA5.exe`, build `1.0.3889.0`) — install aktif saat ini. GTA V Enhanced (Steam AppID `3240220`, `GTA5_Enhanced.exe`) tetap didukung oleh build dual-target, namun saat ini terblokir karena ScriptHookV belum mendukung build `1.0.1158.16`.
- **Direktori Game:** `/home/w4nn/.local/share/Steam/steamapps/common/Grand Theft Auto V` (Legacy, install aktif)
  - Output build script diletakkan di subfolder `scripts/` (buat folder `scripts/` lowercase di root game).
  - Path sekunder/alternatif (Enhanced): `/home/w4nn/.steam/steam/steamapps/common/Grand Theft Auto V Enhanced`
- **OS & Layer:** Arch Linux via Steam Proton (**Proton Experimental**, tanpa launch options; diverifikasi 2026-12-13). Setup runtime Linux/Proton yang terverifikasi:
  - `protontricks 271590 dotnet48 vcrun2022`
  - Jika `dotnet48` gagal dengan `FDICopy failed ... netfx_core.mzz` (error 1603), pakai winetricks langsung dengan `WINEPREFIX=$HOME/.local/share/Steam/steamapps/compatdata/271590/pfx`: `winetricks -q dotnet48`, lalu `winetricks win10`, tambahkan `PROTON_USE_XALIA=0` + reboot, dan terima popup `rundll32.exe` saat launch pertama.
  - Referensi: https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced/discussions/17 — prosedur copy-paste lengkap ada di README.md bagian **"Linux / Proton Installation (verified)"** (sumber kanonik).
- **Runtime Mod (dual-target):** EvoV dapat dibangun dalam dua edisi dari source yang sama:
  - **Legacy (aktif saat ini):**
    - ScriptHookV (ASI loader `dinput8.dll` — gunakan tepat satu loader; hapus duplikat `dsound.dll`/`xinput1_4.dll` dari root game bila ada)
    - **ScriptHookVDotNet (nightly) `v3.7.0-nightly.212` atau lebih baru** (`ScriptHookVDotNet3.dll`)
    - Referensi kompilasi: `libs/legacy/ScriptHookVDotNet3.dll` & `libs/legacy/LemonUI.SHVDN3.dll` (lihat `libs/legacy/README.md`; build Legacy gagal dengan error jelas sampai file ini tersedia)
  - **Enhanced (sekunder/alternatif):**
    - ScriptHookV (ASI loader `dinput8.dll` — gunakan tepat satu loader; hapus duplikat `dsound.dll`/`xinput1_4.dll` dari root game bila ada)
    - **ScriptHookVDotNetEnhanced (SHVDNE) v1.1.0.6** (`ScriptHookVDotNet3.dll`)
    - Referensi kompilasi: `libs/ScriptHookVDotNet3.dll` & `libs/LemonUI.SHVDN3.dll`
  - UI Library (kedua edisi): **LemonUI v2.2** (`LemonUI.SHVDN3.dll`)
  - Pilih edisi saat build: `./tools/build.sh` (Enhanced) atau `./tools/build.sh legacy`, atau `dotnet build src/EvoV/EvoV.csproj -c Release -p:Edition=Legacy`. Output terpisah: `bin/Release-Enhanced/` dan `bin/Release-Legacy/`.
  - **Build game yang didukung:** Legacy `1.0.3889.0` didukung ScriptHookV (install aktif); Enhanced `1.0.1158.13` juga didukung, namun Enhanced `1.0.1158.16` **belum** didukung ScriptHookV.
- **Bahasa, Build & Testing:**
  - C# menargetkan **.NET Framework 4.8** (`net48`)
  - Build di Linux menggunakan `dotnet` SDK + `Microsoft.NETFramework.ReferenceAssemblies`, mereferensikan DLL di `libs/`
  - Unit test di `tests/EvoV.Tests/EvoV.Tests.csproj` (xUnit, saat ini 887 test) menargetkan `net10.0` dengan `<RollForward>Major</RollForward>` agar `./tools/build.sh` dan `dotnet test` berjalan mulus di host .NET 10 maupun .NET 11+.
  - CI workflow tersedia di `.github/workflows/build.yml`.
  - Jangan memakai DLL jadi atau API yang hanya ada di SHVDN nightly upstream jika tidak tersedia di SHVDNE `v1.1.0.6` (misalnya tetap pertahankan `Ped.Money` dibanding `Ped.MoneyCarried`).
- **Target Hardware:** NVIDIA GTX 1650 4GB, Intel Core i3-12100F, RAM 16GB
  - Wajib menjaga efisiensi CPU & frame time (gunakan *tick throttling*, *spatial scanning* radius terbatas, dan *entity pooling/caching*).

---

## 3. Arsitektur Framework & Struktur Direktori (`EvoV`)
Kembangkan semua fitur di dalam `src/EvoV/` sebagai **satu framework modular terpadu**, bukan script `.dll` terpisah yang saling bertabrakan:
- **Core Loop & Tick Scheduler:** Mengatur interval update per modul (`Core/TickScheduler.cs`, misal pemindaian NPC setiap 250–500 ms, bukan tiap frame) agar FPS tetap stabil.
- **Centralized NPC Registry / State Machine:** Satu registry `NpcState` berdasarkan `ped.Handle` dengan prioritas perilaku sehingga antar-modul tidak saling menimpa `Task` atau `CombatAttributes` milik `Ped` yang sama.
- **UI Custom Canvas HUD & Centralized Toast:** Menu utama F7 (`MainMenuHubUi`), Character Creator (`CreatorStudioUi`), Inventory (`InventoryUi`), NPC Loot (`NpcLootUi`), HUD Radial + Smart HUD (`SurvivalHud`), serta prompt/menu *Borderless Sharp Shard* (`WorldPromptUi`, `ContextActionMenuUi`, `InteriorUnitPickerUi`, `NpcInteractionUi`) memakai **custom canvas HUD** di atas `EvoVUiCanvas` (`UI/Common/EvoVUiPrimitives.cs`) dan kit zero-GC `EvoV.UI.Kit` — bukan `NativeMenu` legacy. Seluruh notifikasi gameplay terpusat lewat `EvoVToast.Post(...)` (menggantikan `Notification.PostTicker`).
- **Keybind & Config Manager:** Simpan konfigurasi modul, keybind, dan state persistent ke format JSON (`Persistence/`).
- **Helper Bersama (hindari duplikasi):**
  - `Core/EvoVMath.cs` — gunakan `ClampInt`, `ClampFloat`, `IsNonFinite`, `DistanceSq`/`Distance`, dan `FindNearest<T>` daripada menulis ulang helper matematika/jarak per modul.
  - `UI/Common/EvoVUiPrimitives.cs` — gunakan `EvoVUiCanvas.SuppressCombatDuringGrace(ref long, long)` untuk menahan klik penutup UI agar tidak bocor menjadi tembakan/serangan.

### Peta Struktur `src/EvoV/`
| Folder | Tanggung Jawab |
|---|---|
| `src/EvoV/` (root) | Entrypoint script (`EvoVScript*.cs`) dan proyek `EvoV.csproj` |
| `AI/Police/` | BOLO, witness, DPO/DPK patrol, patrol car spawn/update, `PoliceStations`, `NpcBrainModule` inti |
| `AI/Threat/` | Aim-threat, holdup reaction roll, surrender anim & extortion evaluator |
| `AI/WoundsAndCarry/` | Sistem luka/pincang (`NpcWoundEvaluator`) dan angkat tubuh (`NpcCarry*`, `CarryLoadTracker`) |
| `AI/Loot/` | Model & modul penggeledahan NPC menyerah (`NpcLoot`, `NpcLootModule`) |
| `AI/WeaponAnim/` | Animasi senjata pemain (`PlayerWeaponAnim*`) |
| `UI/Creator/` | Host `CharacterCreatorMenu*`, `CreatorStudioUi*`, kamera & mugshot studio |
| `UI/MainMenu/` | Hub F7 (`EvoVMainMenu`, `MainMenuHub*`, `MainMenuLayout`) |
| `UI/Hud/` | Radial Smart HUD (`SurvivalHud`, `SurvivalStatusHudLayout`, `SmartHudVisibilityController`), toast terpusat (`EvoVToast`, `EvoVToastFeed`), `HudFormatter`, serta `assets/` (11 sprite PNG 256×256 anti-aliased) |
| `UI/Kit/` | Token & komponen UI zero-GC bersama (`UiTokens`, `UiComponents` — Matcha Noir & Hot Pink) |
| `UI/Common/` | Kanvas UI & tema bersama (`EvoVUiPrimitives`) |
| `Inventory/` & `Inventory/UI/` | Domain inventory, catalog `items.json`, ikon PNG (`icons/`), dan UI grid/loot (`Inventory/UI/`) |
| `Character/`, `Core/`, `Diagnostics/`, `GameBridge/`, `Persistence/`, `Sandbox/`, `Survival/` | Validasi tampilan, model inti & math, logger, wrapper native (`EvoVNatives.*.cs`), penyimpanan JSON, isolasi sandbox, ekonomi & respawn |

**Konvensi struktur & test:**
- *Namespace* C# tetap datar per modul utama (`EvoV.AI`, `EvoV.UI`, `EvoV.Inventory`, dst.) meski file dipisah ke subfolder.
- Setiap penambahan file C# baru yang terikat runtime GTA/SHVDN/LemonUI wajib ditambahkan ke daftar `<Compile Remove=... />` di `tests/EvoV.Tests/EvoV.Tests.csproj` (logika murni C# otomatis terkompilasi oleh proyek test).

---

## 4. Referensi Ground Truth Lokal (`context/` & `libs/`)
Sebelum menulis atau memodifikasi kode, **wajib memverifikasi simbol, signature, dan native** dari file lokal berikut (jangan menebak dari ingatan):

| Path | Isi & Kegunaan |
|---|---|
| `context/docs/ScriptHookVDotNet3.xml` | **Buku API utama SHVDNE v1.1.0.6.** Cek class, method, property, dan enum SHVDN3 di sini. |
| `context/docs/LemonUI.SHVDN3.xml` | Dokumentasi XML resmi **LemonUI v2.2** untuk SHVDN3. |
| `context/gta5-nativedb-data/natives_gen9.json` | **Native DB GTA V Enhanced (Gen9)** — hash, namespace, parameter, dan return type native. |
| `context/gta5-nativedb-data/natives.json` | Native DB GTA V (referensi tambahan / `schema.json`). |
| `context/ScriptHookVDotNetEnhanced/` | Source code SHVDNE (verifikasi implementasi wrapper & perilaku Enhanced). |
| `context/scripthookvdotnet/` | Source code SHVDN upstream (referensi perilaku API). |
| `context/LemonUI/` & `context/LemonUI-Examples/` | Source code dan contoh penggunaan LemonUI. |
| `context/GameplayFixesV-ScriptHookV/` | Referensi open-source kompatibel Legacy + Enhanced. |
| `context/NoBoundaryLimitsEnhanced/` | Contoh kode ringkas yang sudah sadar **GTA V Enhanced**. |
| `libs/ScriptHookVDotNet3.dll` & `libs/LemonUI.SHVDN3.dll` | Assembly referensi **Enhanced** untuk kompilasi C#. |
| `libs/legacy/ScriptHookVDotNet3.dll` & `libs/legacy/LemonUI.SHVDN3.dll` | Assembly referensi **Legacy** (SHVDN nightly + LemonUI SHVDN3). Wajib diunduh pengguna; lihat `libs/legacy/README.md`. Build Legacy gagal dengan error jelas bila tidak ada. |

---

## 5. Aturan Keras (Hard Rules)
1. **Eksplorasi kode via CodeGraph MCP (bila tersedia di sesi aktif):** Jika MCP `codegraph` (`codegraph_explore`) tersedia, gunakan terlebih dahulu sebelum membaca atau meng-grep file secara manual (tambahkan kata kunci `ScriptHookVDotNetEnhanced` atau `src` agar hasil terfokus). Bila tidak tersedia, gunakan pencarian terarah per subfolder/simbol di `src/EvoV/` dan `context/`. Untuk data non-kode seperti `natives_gen9.json` atau XML docs di `context/docs/`, gunakan filter terarah per namespace atau simbol.
2. **Penggunaan Context7 MCP & Referensi Lokal:** Gunakan referensi lokal (`context/docs/ScriptHookVDotNet3.xml`, `context/docs/LemonUI.SHVDN3.xml`, `context/gta5-nativedb-data/natives_gen9.json`) sebagai *ground truth* utama API GTA V Enhanced, SHVDNE `v1.1.0.6`, dan LemonUI `v2.2`. Bila MCP `context7` tersedia (`resolve-library-id` lalu `query-docs`), manfaatkan untuk dokumentasi `.NET Framework`, library C# umum/pihak ketiga, atau ringkasan SHVDNE (`/chiheb-bacha/scripthookvdotnetenhanced`).
3. **Hemat *context window* & penggunaan `context-mode` (bila tersedia):** Hindari dump mentah file/log besar. Bila MCP `context-mode` (`ctx_search`, `ctx_execute`, `ctx_batch`) tersedia, prioritaskan untuk pencarian terarah (dengan path absolut `/home/w4nn/Projects/EvoV/...`, serta `reverse: true` untuk `evov.log`) dan parsing dataset > 100 KB (`natives_gen9.json`, XML docs). Bila tidak tersedia, baca file secara terarah dengan rentang baris (`start_line`/`end_line`) atau skrip filter ringkas.
4. **DILARANG mengarang native, hash, enum, atau API.** Gunakan hanya native yang tercantum di `natives_gen9.json` / `natives.json` dan API yang ada di `ScriptHookVDotNet3.xml` atau source `ScriptHookVDotNetEnhanced`. GTA 6 tidak memiliki SDK/native docs publik, dan native RDR2 tidak bisa dijalankan di GTA V—mekaniknya hanya boleh diaproksimasi menggunakan API/native GTA V yang valid. Jika tidak yakin, periksa file di `context/` atau nyatakan belum terverifikasi.
5. **DILARANG memakai memory pattern / offset hardcoded GTA V Legacy untuk Enhanced.** Jika suatu fitur memerlukan akses memori tingkat rendah, wajib meminta atau menggunakan pattern yang sudah diverifikasi khusus untuk `GTA5_Enhanced.exe` (Gen9).
6. **Output kode C# inkremental per modul yang bisa dikompilasi.** Sertakan validasi entity yang aman (`ped != null && ped.Exists()`, `IsAlive`, null-check) dan tangani exception agar tidak membuat SHVDNE atau game crash.
7. **Patuhi lisensi open-source.** Utamakan adaptasi kode berlisensi **MIT / zlib / BSD**. Hindari menyalin kode **GPLv3** (misal MenyooSP) kecuali seluruh project `EvoV` diniatkan berlisensi GPLv3. Wajib cantumkan kredit dan notice lisensi asli untuk setiap kode yang diadaptasi.
8. **Single-Player saja.** Jangan menambahkan fitur, bypass, atau hook yang menyentuh GTA Online.
9. **Jujur terhadap batasan scripting.** Jika sebuah mekanik membutuhkan aset baru di luar kemampuan script C# (animasi baru, model 3D, file `.meta`/`.rpf`, atau audio baru via CodeWalker / OpenRPF / Sollumz), nyatakan secara eksplisit bahwa bagian tersebut berada di luar scripting dan jelaskan kebutuhan asetnya—jangan dipaksakan dengan kode fiktif.
10. **Konvensi HUD, Toast & Batas Tekstur ScriptHookV.** Selalu kirim notifikasi gameplay melalui `EvoVToast.Post(...)` (jangan panggil `Notification.PostTicker` secara langsung). Saat merender custom texture ScriptHookV (`drawTexture`), patuhi batas maksimum **64 draw per tekstur per frame** (alasan gauge radial HUD memakai dekomposisi busur `{180°, 90°, 30°}` maksimal 4 draw per ring).

---

## 6. Aturan Git Commit
- Commit ditulis sebagai **w4nnnn** (repo-local: `git config user.name "w4nnnn"` dan `git config user.email "w4nnnn@users.noreply.github.com"`; jangan ubah global).
- Gunakan format pesan commit yang ringkas dan jelas (gaya *Conventional Commits*, misalnya `feat(sandbox): ...` atau `fix(survival): ...`).
- Setiap commit yang dibuat atau dibantu oleh agen **wajib menyertakan trailer co-author** di bagian akhir pesan commit:
  ```text
  Co-authored-by: w4nnnn <w4nnnn@users.noreply.github.com>
  ```
- Dilarang menambahkan trailer model/vendor lain (misalnya Gemini, Claude, GPT, dsb.) ke pesan commit.
