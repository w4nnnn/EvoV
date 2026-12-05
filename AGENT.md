# AGENT.md — Project EvoV

## 1. Identitas & Visi Project
- **Nama Project:** `EvoV`
- **Tujuan:** Mengimplementasikan mekanik gameplay terinspirasi **Red Dead Redemption 2 (RDR2)** dan **GTA 6** ke dalam **GTA V Enhanced** secara modular dan bertahap (*step-by-step*).
- **Mode Target:** Single-Player / Story Mode saja. **Dilarang menyentuh GTA Online.**

---

## 2. Konteks Teknis & Runtime
- **Game:** Grand Theft Auto V Enhanced (Steam AppID `3240220`, build Gen9 / `GTA5_Enhanced.exe`)
- **Direktori Game:** `/home/w4nn/.steam/steam/steamapps/common/Grand Theft Auto V Enhanced`
  - Output build script diletakkan di subfolder `scripts/`
- **OS & Layer:** Arch Linux via Steam Proton (`dotnet48`, `winecfg` Windows 10 + DLL overrides)
- **Runtime Mod:**
  - ScriptHookV (ASI loader `xinput1_4.dll`)
  - **ScriptHookVDotNetEnhanced (SHVDNE) v1.1.0.6** (`ScriptHookVDotNet3.dll`)
  - UI Library: **LemonUI v2.2** (`LemonUI.SHVDN3.dll`)
- **Bahasa & Build:**
  - C# menargetkan **.NET Framework 4.8** (`net48`)
  - Build di Linux menggunakan `dotnet` SDK + `Microsoft.NETFramework.ReferenceAssemblies`, mereferensikan DLL di `libs/`
  - Jangan memakai DLL jadi atau API yang hanya ada di SHVDN nightly upstream jika tidak tersedia di SHVDNE `v1.1.0.6`
- **Target Hardware:** NVIDIA GTX 1650 4GB, Intel Core i3-12100F, RAM 16GB
  - Wajib menjaga efisiensi CPU & frame time (gunakan *tick throttling*, *spatial scanning* radius terbatas, dan *entity pooling/caching*).

---

## 3. Arsitektur Framework (`EvoV`)
Kembangkan semua fitur di dalam `src/` sebagai **satu framework modular terpadu**, bukan script `.dll` terpisah yang saling bertabrakan:
- **Core Loop & Tick Scheduler:** Mengatur interval update per modul (misal pemindaian NPC setiap 250–500 ms, bukan tiap frame) agar FPS tetap stabil.
- **Centralized NPC Registry / State Machine:** Satu registry `NpcState` berdasarkan `ped.Handle` dengan prioritas perilaku sehingga antar-modul tidak saling menimpa `Task` atau `CombatAttributes` milik `Ped` yang sama.
- **UI Terpusat:** Gunakan **LemonUI** (`LemonUI.SHVDN3`) untuk menu pengaturan dan HUD ringan.
- **Keybind & Config Manager:** Simpan konfigurasi modul, keybind, dan state persistent ke format JSON.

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
| `libs/ScriptHookVDotNet3.dll` & `libs/LemonUI.SHVDN3.dll` | Assembly referensi untuk kompilasi C#. |

---

## 5. Aturan Keras (Hard Rules)
1. **Eksplorasi kode wajib lewat CodeGraph MCP:** Jika ingin mengeksplorasi, mencari simbol, atau memahami alur kode di `src/` maupun repo di `context/`, **gunakan tools MCP `codegraph` (`codegraph_explore`)** terlebih dahulu sebelum membaca atau meng-grep file secara manual (tambahkan kata kunci `ScriptHookVDotNetEnhanced` atau `src` agar hasil terfokus). Untuk data non-kode seperti `natives_gen9.json` atau XML docs di `context/docs/`, gunakan pencarian/filter terarah per namespace atau simbol.
2. **Penggunaan Context7 MCP & Referensi Lokal:** Gunakan referensi lokal (`context/docs/ScriptHookVDotNet3.xml`, `context/docs/LemonUI.SHVDN3.xml`, `context/gta5-nativedb-data/natives_gen9.json`) sebagai *ground truth* utama API GTA V Enhanced, SHVDNE `v1.1.0.6`, dan LemonUI `v2.2`. Gunakan **tools MCP `context7`** (`resolve-library-id` lalu `query-docs`) untuk dokumentasi `.NET Framework`, library C# umum/pihak ketiga, atau ringkasan SHVDNE (`/chiheb-bacha/scripthookvdotnetenhanced`).
3. **DILARANG mengarang native, hash, enum, atau API.** Gunakan hanya native yang tercantum di `natives_gen9.json` / `natives.json` dan API yang ada di `ScriptHookVDotNet3.xml` atau source `ScriptHookVDotNetEnhanced`. GTA 6 tidak memiliki SDK/native docs publik, dan native RDR2 tidak bisa dijalankan di GTA V—mekaniknya hanya boleh diaproksimasi menggunakan API/native GTA V yang valid. Jika tidak yakin, periksa file di `context/` atau nyatakan belum terverifikasi.
4. **DILARANG memakai memory pattern / offset hardcoded GTA V Legacy untuk Enhanced.** Jika suatu fitur memerlukan akses memori tingkat rendah, wajib meminta atau menggunakan pattern yang sudah diverifikasi khusus untuk `GTA5_Enhanced.exe` (Gen9).
5. **Output kode C# inkremental per modul yang bisa dikompilasi.** Sertakan validasi entity yang aman (`ped != null && ped.Exists()`, `IsAlive`, null-check) dan tangani exception agar tidak membuat SHVDNE atau game crash.
6. **Patuhi lisensi open-source.** Utamakan adaptasi kode berlisensi **MIT / zlib / BSD**. Hindari menyalin kode **GPLv3** (misal MenyooSP) kecuali seluruh project `EvoV` diniatkan berlisensi GPLv3. Wajib cantumkan kredit dan notice lisensi asli untuk setiap kode yang diadaptasi.
7. **Single-Player saja.** Jangan menambahkan fitur, bypass, atau hook yang menyentuh GTA Online.
8. **Jujur terhadap batasan scripting.** Jika sebuah mekanik membutuhkan aset baru di luar kemampuan script C# (animasi baru, model 3D, file `.meta`/`.rpf`, atau audio baru via CodeWalker / OpenRPF / Sollumz), nyatakan secara eksplisit bahwa bagian tersebut berada di luar scripting dan jelaskan kebutuhan asetnya—jangan dipaksakan dengan kode fiktif.
