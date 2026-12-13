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
- **Runtime Mod (dual-target):** EvoV dapat dibangun dalam dua edisi dari source yang sama:
  - **Enhanced (default):**
    - ScriptHookV (ASI loader `xinput1_4.dll`)
    - **ScriptHookVDotNetEnhanced (SHVDNE) v1.1.0.6** (`ScriptHookVDotNet3.dll`)
    - Referensi kompilasi: `libs/ScriptHookVDotNet3.dll` & `libs/LemonUI.SHVDN3.dll`
  - **Legacy:**
    - ScriptHookV (ASI loader `xinput1_4.dll`)
    - **ScriptHookVDotNet (nightly) `v3.7.0-nightly.212` atau lebih baru** (`ScriptHookVDotNet3.dll`)
    - Referensi kompilasi: `libs/legacy/ScriptHookVDotNet3.dll` & `libs/legacy/LemonUI.SHVDN3.dll` (lihat `libs/legacy/README.md`; build Legacy gagal dengan error jelas sampai file ini tersedia)
  - UI Library (kedua edisi): **LemonUI v2.2** (`LemonUI.SHVDN3.dll`)
  - Pilih edisi saat build: `./tools/build.sh` (Enhanced) atau `./tools/build.sh legacy`, atau `dotnet build src/EvoV/EvoV.csproj -c Release -p:Edition=Legacy`. Output terpisah: `bin/Release-Enhanced/` dan `bin/Release-Legacy/`.
  - **Build game yang didukung:** Enhanced `1.0.1158.13` dan Legacy `1.0.3889.0` didukung ScriptHookV; Enhanced `1.0.1158.16` **belum** didukung ScriptHookV.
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
| `libs/ScriptHookVDotNet3.dll` & `libs/LemonUI.SHVDN3.dll` | Assembly referensi **Enhanced** untuk kompilasi C#. |
| `libs/legacy/ScriptHookVDotNet3.dll` & `libs/legacy/LemonUI.SHVDN3.dll` | Assembly referensi **Legacy** (SHVDN nightly + LemonUI SHVDN3). Wajib diunduh pengguna; lihat `libs/legacy/README.md`. Build Legacy gagal dengan error jelas bila tidak ada. |

---

## 5. Aturan Keras (Hard Rules)
1. **Eksplorasi kode wajib lewat CodeGraph MCP:** Jika ingin mengeksplorasi, mencari simbol, atau memahami alur kode di `src/` maupun repo di `context/`, **gunakan tools MCP `codegraph` (`codegraph_explore`)** terlebih dahulu sebelum membaca atau meng-grep file secara manual (tambahkan kata kunci `ScriptHookVDotNetEnhanced` atau `src` agar hasil terfokus). Untuk data non-kode seperti `natives_gen9.json` atau XML docs di `context/docs/`, gunakan pencarian/filter terarah per namespace atau simbol.
2. **Penggunaan Context7 MCP & Referensi Lokal:** Gunakan referensi lokal (`context/docs/ScriptHookVDotNet3.xml`, `context/docs/LemonUI.SHVDN3.xml`, `context/gta5-nativedb-data/natives_gen9.json`) sebagai *ground truth* utama API GTA V Enhanced, SHVDNE `v1.1.0.6`, dan LemonUI `v2.2`. Gunakan **tools MCP `context7`** (`resolve-library-id` lalu `query-docs`) untuk dokumentasi `.NET Framework`, library C# umum/pihak ketiga, atau ringkasan SHVDNE (`/chiheb-bacha/scripthookvdotnetenhanced`).
3. **Penggunaan Plugin `context-mode`:** Lindungi *context window* dari dump output atau file berukuran besar dengan selalu memanfaatkan MCP tools `context-mode` (`ctx_search`, `ctx_execute`, `ctx_batch`):
   - **Pencarian terarah (`ctx_search`):** Prioritaskan `ctx_search(queries: [...], path: "...")` saat mencari simbol, error, atau bagian tertentu pada direktori/file besar di `context/`, `src/`, atau log game (`evov.log`). Selalu sertakan `path` absolut agar file baru/terubah langsung terindeks secara JIT, dan gunakan `reverse: true` saat memeriksa file log agar entri/error terbaru di bagian akhir muncul lebih dulu.
   - **Parsing file besar & dataset (`ctx_execute`):** Untuk memfilter `natives_gen9.json`, `ScriptHookVDotNet3.xml`, `LemonUI.SHVDN3.xml`, atau file log/data > 100 KB, jalankan skrip ringkas lewat `ctx_execute` (ingat working directory default `ctx_execute` berada di folder plugin, jadi pakai path absolut `/home/w4nn/Projects/EvoV/...`) dan cetak hanya ringkasan/hasil yang dibutuhkan.
   - **Tanpa dump mentah & hemat tool call:** Dilarang memanggil `read_file` penuh tanpa `StartLine`/`EndLine` pada file besar maupun menjalankan dump terminal mentah (`cat`, `Get-Content`, log tak terpotong). Gunakan `ctx_batch` saat menjalankan beberapa perintah baca/inspeksi sekaligus, baca file terarah dengan `StartLine`/`EndLine` bila rentang barisnya sudah pasti, dan cek status/limit aktif lewat `ctx_stats` atau `ctx_doctor` bila perlu.
4. **DILARANG mengarang native, hash, enum, atau API.** Gunakan hanya native yang tercantum di `natives_gen9.json` / `natives.json` dan API yang ada di `ScriptHookVDotNet3.xml` atau source `ScriptHookVDotNetEnhanced`. GTA 6 tidak memiliki SDK/native docs publik, dan native RDR2 tidak bisa dijalankan di GTA V—mekaniknya hanya boleh diaproksimasi menggunakan API/native GTA V yang valid. Jika tidak yakin, periksa file di `context/` atau nyatakan belum terverifikasi.
5. **DILARANG memakai memory pattern / offset hardcoded GTA V Legacy untuk Enhanced.** Jika suatu fitur memerlukan akses memori tingkat rendah, wajib meminta atau menggunakan pattern yang sudah diverifikasi khusus untuk `GTA5_Enhanced.exe` (Gen9).
6. **Output kode C# inkremental per modul yang bisa dikompilasi.** Sertakan validasi entity yang aman (`ped != null && ped.Exists()`, `IsAlive`, null-check) dan tangani exception agar tidak membuat SHVDNE atau game crash.
7. **Patuhi lisensi open-source.** Utamakan adaptasi kode berlisensi **MIT / zlib / BSD**. Hindari menyalin kode **GPLv3** (misal MenyooSP) kecuali seluruh project `EvoV` diniatkan berlisensi GPLv3. Wajib cantumkan kredit dan notice lisensi asli untuk setiap kode yang diadaptasi.
8. **Single-Player saja.** Jangan menambahkan fitur, bypass, atau hook yang menyentuh GTA Online.
9. **Jujur terhadap batasan scripting.** Jika sebuah mekanik membutuhkan aset baru di luar kemampuan script C# (animasi baru, model 3D, file `.meta`/`.rpf`, atau audio baru via CodeWalker / OpenRPF / Sollumz), nyatakan secara eksplisit bahwa bagian tersebut berada di luar scripting dan jelaskan kebutuhan asetnya—jangan dipaksakan dengan kode fiktif.

---

## 6. Aturan Git Commit
- Gunakan format pesan commit yang ringkas dan jelas (gaya *Conventional Commits*, misalnya `feat(sandbox): ...` atau `fix(survival): ...`).
- Setiap commit yang dibuat atau dibantu oleh agen **wajib menyertakan trailer co-author** di bagian akhir pesan commit:
  ```text
  Co-authored-by: Gemini <gemini@google.com>
  ```
