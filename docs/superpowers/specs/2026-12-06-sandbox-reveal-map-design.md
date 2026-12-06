# EvoV — Short Design Spec: Sandbox Full Map Reveal (No Fog of War)

**Date:** 2026-12-06
**Size:** Small change
**Status:** Approved

---

## Intent & Why
Saat pemain masuk ke Sandbox Mode, seluruh peta (minimap & pause map) langsung terbuka tanpa area gelap (*Fog of War*) sehingga eksplorasi dan navigasi Sandbox terasa bebas sejak awal. Saat kembali ke Story Mode, tampilan Fog of War dikembalikan ke normal agar progres eksplorasi Story Mode tetap terisolasi.

## Goals, Non-Goals & Anti-Goals
- **Goals:**
  - Membuka seluruh Fog of War map secara otomatis saat Sandbox Mode aktif.
  - Menjaga status map tetap terbuka selama sesi Sandbox berjalan (termasuk setelah respawn atau pergantian profil Sandbox).
  - Mengembalikan status Fog of War ke normal saat keluar ke Story Mode atau saat script abort/unload.
- **Non-Goals:**
  - Tidak menambahkan pengaturan/checkbox di *World Settings* maupun field baru di `EvoVConfig` (sesuai pilihan Opsi A).
  - Tidak memodifikasi atau menimpa data eksplorasi permanen di file save Story Mode.
- **Anti-Goals:**
  - Kondisi map terbuka penuh tidak boleh bocor/tertinggal aktif setelah pemain keluar kembali ke Story Mode.

## Constraints
- Target runtime: **GTA V Enhanced (Gen9)** dengan **SHVDNE v1.1.0.6** (Single-Player only).
- Native hash harus terverifikasi di `context/gta5-nativedb-data/natives_gen9.json`:
  - `HUD::SET_MINIMAP_HIDE_FOW` (`0xF8DEE0A5600CBB93`, param `BOOL toggle`).

## Approaches Considered
1. **Dipilih — `HUD::SET_MINIMAP_HIDE_FOW(bool)` di `EvoVNatives` + `StoryIsolationModule`:**
   - Memanggil `SetMinimapHideFow(true)` di `StoryIsolationModule.OnSandboxEnter()`, mengulanginya ringan di `RunPeriodicSweep()` (interval 500 ms) agar tidak tertimpa reset state game, dan memanggil `SetMinimapHideFow(false)` di `OnSandboxExit()` (yang juga otomatis terpanggil lewat `ExitSandbox()` saat `OnAborted`).
   - *Trade-off:* Paling ringan (1 call tiap 500 ms di Sandbox), non-destruktif terhadap save Story Mode, dan otomatis bersih saat exit/abort.
2. **Ditolak — `HUD::SET_MINIMAP_FOW_REVEAL_COORDINATE` (`0x0923DBF87DFF735E`):**
   - Hanya membuka maksimal 8 koordinat per frame dan sifatnya menandai grid eksplorasi secara permanen, bukan toggle bersih khusus Sandbox.
3. **Ditolak — Toggle di `EvoVConfig` & *World Settings* (Opsi B):**
   - Menambah item konfigurasi dan UI yang saat ini tidak diperlukan karena perilaku diinginkan selalu aktif otomatis di Sandbox.

## What's Left to the Builder
- Tambah wrapper `EvoVNatives.SetMinimapHideFow(bool toggle)` di `src/EvoV/GameBridge/EvoVNatives.cs`.
- Integrasikan ke `StoryIsolationModule` (`OnSandboxEnter`, `RunPeriodicSweep`, `OnSandboxExit`) di `src/EvoV/Sandbox/StoryIsolationModule.cs`.
- Build project (`EvoV.sln`), jalankan test suite yang ada, dan verifikasi langsung di GTA V Enhanced (masuk Sandbox -> pause map terbuka penuh; keluar Sandbox -> Story Mode kembali normal).
