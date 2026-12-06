# EvoV — Design Spec: RP-Style Character Studio UI, Mugshot Room & Safe Entry Flow

**Date:** 2026-12-06
**Branch:** `feat/character-creator-ui`
**Status:** Approved

---

## 1. Intent & Why
Mengganti menu teks standar LemonUI pada Character Creator EvoV menjadi antarmuka studio modern bergaya server Roleplay yang bersih, responsif terhadap mouse (klik, drag slider, drag 2D grid wajah, putar kamera 360°), dan berjalan 100% native di C# (`SHVDNE v1.1.0.6` + `LemonUI v2.2` di **GTA V Enhanced / Gen9**) tanpa memerlukan NUI/CEF FiveM.

Sekaligus memperbaiki dua masalah yang ditemukan pada prototipe awal:
1. **Freeze saat klik `New Character` dari Story Mode:** Terjadi karena `OnNewCharacterActivated` langsung memanggil `SwitchToFreemodeAndApply` (`Model.Request` / `Script.Yield()` / `ChangeModel`) secara sinkron di dalam `ObjectPool.Process()` tanpa antrean `QueuePostMenuAction` dan tanpa transisi fade.
2. **UI tidak bisa diklik dengan mouse saat `Edit Appearance`:** Terjadi karena `DisableAllControlActions(0)` ikut mematikan `Control.CursorX` dan `Control.CursorY`, sementara `LemonUI.Tools.GameScreen.Cursor` membaca `GET_CONTROL_NORMAL` yang hanya aktif jika kontrol cursor tidak di-disable.

---

## 2. Goals, Non-Goals & Anti-Goals
- **Goals:**
  - Alur masuk `New Character` berjalan aman melalui `QueuePostMenuAction` dengan transisi `Screen.FadeOut` / `Screen.FadeIn`.
  - `New Character` memindahkan pemain sementara ke **Ruang Mugshot GTA Online** (`402.89, -996.87, -99.00`, heading `180°`) dengan interior pinning & scene loading yang aman serta fallback otomatis jika interior gagal dimuat.
  - `Edit Appearance` tetap dibuka di posisi pemain saat ini (*in-place*) agar cepat dan praktis.
  - UI Studio 2D modern (Obsidian + aksen Teal) dengan dukungan mouse penuh (klik, drag slider, **2D Grid Pad** wajah ala GTAO, color swatch rambut asli dari native, 360° drag-to-orbit, dan scroll wheel) serta tetap mendukung `Q`/`E` atau `LB`/`RB` dan `F7` untuk menutup.
  - Menyertakan tombol **`Randomize`** dan toggle **`Lepas Baju` (Preview Body)** sementara tanpa merusak pakaian yang disimpan.
  - Heritage tetap menggunakan angka ID (`0..45`) sesuai preferensi pengguna.
- **Non-Goals:**
  - Tidak membuat ASI plugin C++ / hook DirectX 12 / CEF browser untuk menjalankan NUI HTML/CSS FiveM (`illenium-appearance`).
  - Tidak mengubah skema penyimpanan JSON `CharacterProfile` atau perilaku `EvoVMainMenu` / `SurvivalHud`.
- **Anti-Goals:**
  - Tidak boleh melakukan `Model.Request` / `Script.Yield()` di dalam `ObjectPool.Process()`.
  - Tidak boleh meninggalkan radar tersembunyi, interior ter-pin, atau pakaian preview "lepas baju" tersimpan ke profil saat Cancel, Confirm, atau script abort.

---

## 3. Technical Constraints
- Runtime: **GTA V Enhanced (Gen9)**, **SHVDNE v1.1.0.6**, **LemonUI v2.2**, `.NET Framework 4.8` (`net48`, `x64`), Single-Player only.
- Target hardware: GTX 1650 4GB / i3-12100F — rendering 2D wajib *zero-allocation* per frame (reuse instance `ScaledRectangle` & `ScaledText`, cache palet warna saat `Open()`).
- Semua native hash harus terverifikasi di `context/gta5-nativedb-data/natives_gen9.json`:
  - Input & Cursor: `DISABLE_CONTROL_ACTION` (`0xFE99B66D079CF6BC`), `IS_DISABLED_CONTROL_JUST_PRESSED` (`0x91AEF906BCA88877`), `IS_DISABLED_CONTROL_PRESSED` (`0xE2587F8CBBD87B1D`) — **jangan** memblokir `Control.CursorX` & `Control.CursorY` agar `GameScreen.Cursor` selalu terupdate.
  - Warna rambut & makeup: `GET_PED_HAIR_TINT_COLOR` (`0x4852FC386E2E1BB5`), `GET_PED_MAKEUP_TINT_COLOR` (`0x013E5CFC38CD5387`).
  - Interior Mugshot Room: `GET_INTERIOR_AT_COORDS` (`0xB0F7F8663821D9C3`), `PIN_INTERIOR_IN_MEMORY` (`0x2CA429C029CCF247`), `UNPIN_INTERIOR` (`0x261CCE7EED010641`), `IS_INTERIOR_READY` (`0x6726BDCCC1932F0E`), `REFRESH_INTERIOR` (`0x41F37C3427C75AE0`), `LOAD_SCENE` (`0x4448EB75B4904BDB`).

---

## 4. Approaches Considered
1. **Dipilih — Custom Native C# Studio UI (`LemonUI` 2D Elements + Selective Control Disabling) + Mugshot Room Transition:**
   - Dibangun di atas `CreatorStudioUi` menggunakan `ScaledRectangle`, `ScaledText`, dan `GameScreen.Cursor`.
   - Menghindari `DisableAllControlActions(0)`; sebagai gantinya menonaktifkan daftar kontrol gameplay/kamera/menu secara selektif (mengikuti pola `NativeMenu` di LemonUI) sehingga `CursorX` & `CursorY` tetap aktif sementara `CursorAccept`, `Attack`, `Aim`, `Move*`, `Look*`, `Frontend*`, dan `CursorScroll*` ditangani penuh oleh UI Studio.
   - *Trade-off:* 100% aman di Proton/Gen9, bebas dependensi eksternal, terasa modern seperti server RP, namun semua komponen 2D (tab, slider, 2D grid, swatch) ditulis di C#.
2. **Ditolak — `NativeMenu` + `NativeGridPanel` / `NativeColorPanel` standar LemonUI:**
   - Lebih cepat dirakit, tetapi tetap berbentuk daftar vertikal klasik GTAO, tidak punya tab horizontal, tidak mendukung tombol cepat modern / drag-to-orbit 360° yang bebas.
3. **Ditolak — NUI / CEF / ImGui C++ Hook eksternal:**
   - Butuh hook DX12 khusus `GTA5_Enhanced.exe` + proses CEF yang berat di GTX 1650 / Proton dan melanggar arsitektur single `EvoV.dll`.

---

## 5. Architecture & Key Behaviors

### 5.1 Safe Lifecycle, Transitions & Mugshot Studio Room
- **New Character (`EvoVMainMenu` -> `QueuePostMenuAction`):**
  1. `OnNewCharacterActivated` menyembunyikan menu (`_pool.HideAll()`) lalu mengantrekan aksi melalui `QueuePostMenuAction` (pola yang sama dengan `EnterSandbox` / `SwitchProfile`) agar pergantian model terjadi di luar `_pool.Process()`.
  2. `Screen.FadeOut(350)` + `Wait(400)`.
  3. Tangkap `StorySnapshot` (jika berasal dari Story Mode) atau auto-save profil Sandbox aktif.
  4. Teleport & siapkan **Mugshot Room** (`402.89f, -996.87f, -99.00f`, heading `180.0f`) melalui helper `CreatorStudioEnvironment`:
     - Panggil `GET_INTERIOR_AT_COORDS`, `PIN_INTERIOR_IN_MEMORY`, `REFRESH_INTERIOR`, `REQUEST_COLLISION_AT_COORD`, dan `LOAD_SCENE`.
     - Poll `IS_INTERIOR_READY` dengan batas waktu aman (maks ~1500 ms). Jika gagal (`interior == 0` atau timeout), *fallback* aman ke posisi pemain sebelumnya (dibekukan posisinya) dan catat warning ke `evov.log`.
  5. Switch ke model Freemode (`mp_m_freemode_01`) + apply preset awal, buka `CreatorStudioUi` + `CreatorCameraController`, lalu `Screen.FadeIn(350)`.
- **Gender Swap di Studio:** Tetap menjaga posisi/heading di Mugshot Room (atau posisi in-place saat Edit) dan `IsPositionFrozen = true` sebelum/sesudah `SwitchToFreemodeAndApply`.
- **Confirm / Cancel:**
  - **Confirm New Character:** `Screen.FadeOut` -> lepaskan pin interior Mugshot -> simpan profil -> `EnterSandbox(profile, isNewCharacter: true)` (teleport ke `SpawnPointPreset` pilihan, `WaitForCollisionLoad`, `FadeIn`).
  - **Cancel New Character:** `Screen.FadeOut` -> lepaskan pin interior Mugshot -> restore `StorySnapshot` atau profil Sandbox aktif + teleport kembali -> `FadeIn`.
  - **Edit Appearance:** Tetap *in-place* (tanpa pindah ke Mugshot Room), tidak memakai antrean panjang karena model sudah Freemode; cukup simpan atau kembalikan appearance cadangan pada ped.

### 5.2 Mouse Input Fix & Selective Control Blocking
- Pada setiap frame saat `CreatorStudioUi` aktif:
  - Panggil `GameScreen.ShowCursorThisFrame()`.
  - Nonaktifkan kontrol gameplay, kamera (`LookUpDown`, `LookLeftRight`), senjata, menu pause, dan `CursorAccept` / `CursorCancel` / `CursorScrollUp` / `CursorScrollDown` — **kecuali `Control.CursorX` dan `Control.CursorY`**.
  - Gunakan guard *release-on-open* (`_waitAcceptRelease`) selama tombol klik/accept masih ditahan dari menu sebelumnya agar tidak memicu klik nyasar di frame pertama Studio terbuka.
  - `CursorAccept` (`IsDisabledControlJustPressed` / `IsDisabledControlPressed`) menangani klik tombol, drag slider, drag 2D grid, dan drag 360° pada area kosong di luar panel/bar kamera.

### 5.3 UI Studio Layout & Controls (`CreatorStudioUi`)
- **Panel Kiri (`Obsidian + Teal`):**
  - **Header:** Judul `EVOV STUDIO`, badge mode (`NEW CHARACTER` / `EDIT APPEARANCE`), toggle pill `Male` | `Female`, serta 2 tombol aksi cepat: **`Randomize`** dan **`Lepas Baju` (Preview Body)**!
  - **5 Tab Kategori:**
    1. **Identity:** `Character Name` (klik untuk input nama — **hanya di `New Character`**), `Starting Spawn` stepper (**hanya di `New Character`**), `Starter Preset` stepper, ringkasan kontrol studio. *(Di mode `Edit Appearance`, `Profile.Name` & `Profile.Id` bersifat tetap seperti perilaku `CharacterCreatorMenu` sebelumnya, sedangkan `Male | Female` dan `Starter Preset` tetap tersedia di kedua mode.)*
    2. **Heritage:** `Mother / Shape 1` (`ID 0..45`), `Father / Shape 2` (`ID 0..45`), `Skin Tone 1` (`ID 0..45`), `Skin Tone 2` (`ID 0..45`), slider `Shape Resemblance` (`0%..100%`), slider `Skin Tone Mix` (`0%..100%`). *(Tetap memakai angka ID sesuai permintaan.)*
    3. **Face (2D Grid + Fine Sliders):**
       - Pemilih zona wajah di atas: `Nose`, `Brows / Cheeks`, `Jaw / Chin`, `Fine Sliders`.
       - **Interactive 2D Grid Pad** (kotak X/Y yang bisa diklik & di-drag ala `NativeGridPanel` untuk memodifikasi pasangan morph secara bersamaan, misal `Nose Width` × `Nose Peak Height`, `Nose Peak Length` × `Nose Peak Lowering`, `Eyebrow Forward` × `Eyebrow Height`, `Cheekbone Width` × `Cheekbone Height`, `Jaw Width` × `Jaw Back`, `Chin Width` × `Chin Length`).
       - Slider presisi untuk morph tunggal (`Nose Bone Height`, `Nose Bone Twist`, `Cheeks Width`, `Eyes Opening`, `Lips Thickness`, `Chin Lowering`, `Chin Cleft`, `Neck Thickness`) + tombol `Reset Face Morphs`.
    4. **Hair:** `Hair Style`, `Hair Texture`, palet warna visual `Hair Color` (`GET_PED_HAIR_TINT_COLOR`), `Hair Highlight` + swatch preview, `Eye Color`, serta `Overlay Layer` (`0..12`), `Overlay Style`, slider `Overlay Opacity`, dan `Overlay Tint`.
    5. **Outfit:** Daftar scrollable `Top`, `Undershirt`, `Torso / Arms`, `Pants`, `Shoes`, `Accessories`, `Hat`, `Glasses` (Model + Color stepper). *(Jika toggle `Lepas Baju` aktif saat user mengubah pakaian di tab Outfit, otomatis matikan mode preview telanjang agar perubahan baju langsung terlihat.)*
  - **Footer:** `Cancel` dan `Save & Spawn` (`Save Changes`).
- **Bar Kamera Mengambang (Bawah-Tengah):** `Full Body`, `Face`, `⟲ -30°`, `+30° ⟳`, dan petunjuk `Drag outside panel to orbit 360°`.
- **Mode Preview `Lepas Baju`:** Hanya memanggil native komponen sementara di ped preview (mis. atasan/undershirt/torso kosong sesuai gender + celana dalam/pendek netral) **tanpa mengubah `_workingAppearance`**. Ketika toggle dimatikan, tab Outfit diubah, atau saat Save/Cancel, appearance penuh dikembalikan.
- **Perilaku Tombol `Randomize` (Design Call):**
  - Mempertahankan `WorkingGender`, `WorkingName`, dan `Starting Spawn` yang sedang aktif.
  - Mengacak `HeadBlend` (`0..45`, mix `0.0..1.0`), 20 `MicroMorphs` (rentang natural `-0.75..+0.75`), `EyeColor` (`0..31`), `HairDrawable`/`HairTexture`/`HairColor`/`HairHighlightColor` sesuai batas native ped, serta overlay yang sesuai gender (`Eyebrows` untuk kedua gender, `Facial Hair` opsional khusus `Male`, `Makeup/Lipstick` tipis opsional khusus `Female`).
  - Untuk `Components`/`Props`, mengambil kombinasi pakaian dari entri `CreatorPresets` acak sesuai gender aktif agar kombinasi `Top`/`Undershirt`/`Torso` tidak pernah tembus/hilang dada. Jika toggle `Lepas Baju` sedang aktif, otomatis dimatikan agar hasil acak langsung terlihat.

### 5.4 Testable Pure Logic Separation
- Ekstrak fungsi matematika/logika murni ke `CreatorStudioMath.cs` (clamping/mapping koordinat 2D Grid `[-1..+1]` <-> `[0..1]`, pembungkusan indeks, generator random appearance yang tervalidasi oleh `AppearanceDataValidator`, dan daftar kontrol/zona morph) sehingga bisa diuji penuh oleh `EvoV.Tests`.
