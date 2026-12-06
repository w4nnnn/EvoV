# EvoV — Design Spec: Centered 2D RP Hub UI (F7 Main Menu) & Shared UI Primitives

**Date:** 2026-12-06
**Branch:** `feat/main-menu-ui`
**Status:** Approved

---

## 1. Intent & Why
Mengganti menu `F7` berbasis `NativeMenu` LemonUI pada [EvoVMainMenu.cs](file:///home/w4nn/Projects/EvoV/src/EvoV/UI/EvoVMainMenu.cs) menjadi **Centered 2D RP Dashboard Hub** yang konsisten dengan sistem desain [DESIGN.md](file:///home/w4nn/Projects/EvoV/DESIGN.md) (*Obsidian Glass + Teal Accent*), sehingga pengalaman pengguna dari menu utama `F7` hingga `CreatorStudioUi` terasa menyatu, modern, mendukung klik/drag mouse penuh, dan bebas submenu bertumpuk.

Sekaligus mengekstrak token warna, isolasi kontrol mouse selektif, dan primitive rendering *zero-GC* (`ScaledRectangle`/`ScaledText`) ke helper bersama agar `CreatorStudioUi` dan `MainMenuHubUi` tidak menduplikasi logika rendering.

---

## 2. Goals, Non-Goals & Anti-Goals
- **Goals:**
  - Menu `F7` tampil sebagai **Centered Hub Card** (`820 x 620 px` pada skala `1080p`, terpusat horizontal & vertikal) di atas **backdrop gelap transparan** (`Color.FromArgb(120, 0, 0, 0)`).
  - Seluruh fitur `EvoVMainMenu` saat ini tersedia dalam 1 layar terorganisir (Header + Banner Status Karakter Aktif + 3 Tab: `Characters`, `World Settings`, `Debug & Diagnostics`).
  - Mendukung interaksi mouse penuh (klik tab, kartu karakter, tombol aksi, drag slider `Ped Density` & `Vehicle Density`, scroll wheel) serta tetap menutup bersih dengan tombol `F7` (`ToggleMenuKey`) atau tombol `[ Close ]`.
  - Mengekstrak helper rendering & kontrol bersama (`EvoVUiPrimitives` / `EvoVUiTheme`) yang dipakai ulang oleh `CreatorStudioUi` dan `MainMenuHubUi`.
  - Menambahkan aturan tata letak *Centered Modal Hub* ke [DESIGN.md](file:///home/w4nn/Projects/EvoV/DESIGN.md) agar dokumen sistem desain tetap sinkron.
- **Non-Goals:**
  - Tidak mengubah kontrak logika penyimpanan `ProfileStore`, `ConfigStore`, `StorySnapshot`, `TickScheduler`, atau `SurvivalHud`.
  - Tidak mengubah perilaku atau layout `CreatorStudioUi` (hanya me-refactor primitive gambar & isolasi kontrol yang dipakai bersama tanpa mengubah perilaku visualnya).
- **Anti-Goals:**
  - Tidak boleh memanggil `DisableAllControlActions(0)` (harus menjaga `Control.CursorX` dan `Control.CursorY` tetap aktif).
  - Tidak boleh memakai karakter Unicode non-Latin di `ChaletLondon` (bebas kotak `[]`).
  - Tidak boleh menutup Hub secara tidak sengaja saat pemain klik kanan (`CursorCancel`/`FrontendCancel`).
  - Tidak boleh menghapus karakter yang sedang aktif di Sandbox Mode, dan penghapusan profil tetap wajib melewati konfirmasi 2-klik.

---

## 3. Technical Constraints
- Runtime: **GTA V Enhanced (Gen9)**, **SHVDNE v1.1.0.6**, **LemonUI v2.2**, `.NET Framework 4.8` (`net48`, `x64`), Single-Player only.
- Target hardware: GTX 1650 4GB / i3-12100F — *zero-allocation* per-frame pada primitive `ScaledRectangle` & `ScaledText`; daftar profil di-refresh hanya saat Hub dibuka atau setelah aksi `Delete`/`Switch`/`Save` (bukan membaca disk tiap frame!).
- Referensi UI: [DESIGN.md](file:///home/w4nn/Projects/EvoV/DESIGN.md) (*Obsidian Glass + Teal Accent*, font `ChaletComprimeCologne` & `ChaletLondon`, label ASCII `Up`/`Dn`/`Close`).

---

## 4. Approaches Considered
1. **Dipilih — Centered 2D RP Hub (`MainMenuHubUi`) + Shared `EvoVUiPrimitives`:**
   - Menyatukan seluruh kontrol `F7` ke satu dashboard terpusat dengan backdrop gelap tipis dan 3 tab, sambil memfaktorkan warna, isolasi kontrol, dan widget dasar (`DrawRect`, `DrawText`, `DrawPillButton`, `DrawActionButton`, `DrawCompactButton`, `DrawSliderRow`, `DrawScrollbar`) agar dibagi dengan `CreatorStudioUi`.
   - *Trade-off:* Pemain tidak dapat berjalan/mengemudi saat menu `F7` terbuka (fokus tablet RP), namun visual & UX seragam dengan Character Studio dan menghindari duplikasi kode UI.
2. **Ditolak — Panel Kiri 2D atau Restyle `NativeMenu`:**
   - Pengguna secara eksplisit memilih **Opsi 1** dengan tata letak **card di tengah**.

---

## 5. Architecture & UI Layout

### 5.1 Centered Hub Card Layout (`820 x 620 px`, `1080p` Scaled)
- **Full-Screen Dimmed Backdrop:** `DrawRect(0, 0, screenW, 1080f, Color.FromArgb(120, 0, 0, 0))` — meredupkan latar dunia tanpa menghapus konteks tempat pemain berada.
- **Centered Card Coordinates:**
  - `CardW = 820f`, `CardH = 620f`
  - `CardX = (screenW - CardW) * 0.5f` (550f pada 16:9), `CardY = (1080f - CardH) * 0.5f` (`230f`)
  - Garis aksen atas `4px` (`AccentTeal`).
- **Header (`h = 68px`):**
  - Kiri: `EVOV // SANDBOX HUB` (`ChaletComprimeCologne`, `0.56f`).
  - Kanan: Badge mode (`SANDBOX ACTIVE` dalam teal atau `STORY MODE` dalam muted slate) + tombol `[ Close ]`.
- **Active Character / Quick Action Banner (`h = 84px`):**
  - Kiri: Ringkasan status (`Active: <Name> (<Gender>)` atau `Last Profile: <Name>` / `No Saved Character`, plus `$Cash • HP <x> • Armor <y>`).
  - Kanan: Tombol utama **`Enter Sandbox`** (Emerald) / **`Exit Sandbox`** (Cancel Red) + tombol **`Edit Appearance`** (aktif hanya saat Sandbox aktif & ada profil aktif).
- **Tab Bar (`h = 44px`, 3 Tab):**
  - **`Characters`** | **`World Settings`** | **`Debug & Diagnostics`**
- **Tab Content Area (`h = 372px`):**
  1. **Tab `Characters`:**
     - Bar atas: `[ + New Character ]` (aksen Teal) + counter profil (`N Profiles`) + tombol scroll `Up` / `Dn` (plus mouse wheel).
     - Grid 2 kolom kartu profil (maks 4 kartu terlihat sekaligus = 2 baris × 2 kolom; scrollable jika > 4 profil):
       - Tiap kartu menampilkan `Name`, `Gender • Cash`, `HP • Armor • Deaths`, dan 2 tombol di bagian bawah kartu:
         - `[ Play ]` / `[ Switch ]` (atau badge `[ ACTIVE ]` non-aktif jika sedang dipakai di Sandbox).
         - `[ Delete ]` -> klik pertama berubah menjadi `[ Confirm? ]` (kuning/merah); klik di luar/pindah tab/tutup Hub mereset status konfirmasi. Non-aktif jika profil sedang dipakai di Sandbox.
  2. **Tab `World Settings`:**
     - Draggable slider `Ped Density` (`0.0` – `1.0`, step `0.1`, auto-save `config.json` saat nilai berubah).
     - Draggable slider `Vehicle Density` (`0.0` – `1.0`, step `0.1`, auto-save `config.json` saat nilai berubah).
     - Toggle card `Police / Wanted Level` (`ON` / `OFF`, auto-save `config.json`).
  3. **Tab `Debug & Diagnostics`:**
     - Toggle card `Verbose Debug Log` (`EnableDebugLog`, auto-save `config.json`).
     - Toggle card `Telemetry Overlay` (`ShowDebugOverlay`, auto-save `config.json`).
     - Action card `[ Dump State Snapshot to Log ]` (menulis snapshot ke `evov.log` + notifikasi ticker).
- **Footer (`h = 48px`):** Hint ringkas (`Press F7 or click Close to resume`), versi/status auto-save.

### 5.2 Lifecycle, Input & Wiring (`EvoVMainMenu` & `EvoVScript`)
- `EvoVMainMenu` tetap mempertahankan signature publik yang kompatibel dengan `EvoVScript.cs`:
  - `ToggleVisible()`, `RefreshState()`, `IsMenuReopenSuppressed`, plus metode baru `Update()` yang dipanggil setiap frame di `EvoVScript.OnTick()`, `IsOpen`, dan `Close()` (dipanggil di `OnAborted`).
- **Perilaku Reopen Setelah Creator:**
  - Batal dari `New Character` (`!_suppressMenuReopenOnDismiss`) membuka Hub kembali langsung ke tab **`Characters`**.
  - Batal dari `Edit Appearance` (`!_suppressMenuReopenOnDismiss`) membuka Hub kembali.
- **Anti-Click-Through & Selective Controls:** Memakai helper kontrol selektif bersama (`Control.CursorX` & `Control.CursorY` tetap aktif) + guard `_waitAcceptRelease` saat Hub baru dibuka.
- **Zero-Disk-Spam:** Daftar profil dari `_profileStore.ListProfiles()` di-cache ke list di memori ketika Hub dibuka (`Open`) atau setelah profil dihapus/diubah (`RefreshProfiles()`).

### 5.3 Shared Primitives & Pure Math Tests
- `src/EvoV/UI/EvoVUiPrimitives.cs`: Shared `DESIGN.md` color tokens, selective control isolation (`DisableGameplayControlsKeepingCursor()`), dan reusable zero-GC 2D primitives (`DrawRect`, `DrawText`, `DrawPillButton`, `DrawActionButton`, `DrawCompactButton`, `DrawSliderRow`, `DrawScrollbar`, `Hit`).
- `src/EvoV/UI/MainMenuHubMath.cs`: Pure-C# helpers untuk perhitungan grid layout/paging (`ComputeCenteredBounds`, `ComputeTotalRows`, `ClampScrollRow`), formatting ringkasan kartu profil, dan step clamping `DensityStep` (`0.0..1.0` step `0.1`) agar dapat diuji langsung di `EvoV.Tests`.
