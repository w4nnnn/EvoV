# DESIGN.md — EvoV UI/UX Design System

Panduan desain UI/UX resmi untuk **EvoV** (GTA V Enhanced / SHVDNE `v1.1.0.6` / LemonUI `v2.2`). Semua layar UI baru—baik HUD, menu pengaturan, maupun studio interaktif 2D—wajib mengikuti standar di dokumen ini agar tampilan dan interaksi di seluruh modul tetap konsisten, terbaca jelas, dan ringan pada target hardware (`GTX 1650 4GB`, `i3-12100F`).

---

## 1. Filosofi & Prinsip Desain
- **World-First Framing:** Layar UI live-preview diletakkan di sisi kiri (`PanelW = 456px`) atau bar ringkas di bawah-tengah agar **70%+ area layar** tetap bebas melihat karakter/dunia, sedangkan menu utama `F7` memakai modal terpusat (`MainMenuHubUi`, `820 x 620 px`) dengan backdrop gelap semi-transparan agar konteks lokasi tetap terlihat.
- **Obsidian Glass + Teal Accent:** Permukaan gelap semi-transparan dengan hirarki kedalaman bertingkat (*Panel -> Header/Footer -> Card -> Control -> Inset Track*) dan satu warna aksen utama (`Teal`) untuk fokus aktif.
- **Zero-Allocation Frame Loop:** Semua komponen 2D memakai ulang (*reuse*) instance `ScaledRectangle` dan `ScaledText` tanpa alokasi objek per-frame; hanya perbarui `.Text` jika string berubah, dan cache data palet/daftar native saat UI dibuka (`Open()`).
- **Direct Manipulation:** Kontrol visual yang sering diatur (slider, 2D face grid, palet warna, orbit kamera 360°) harus bisa di-klik dan digeser langsung dengan mouse, bukan sekadar daftar angka.

---

## 2. Color Tokens

### 2.1 Surface & Border (Obsidian Glass)
| Token | ARGB (`Color.FromArgb`) | Hex | Kegunaan |
|---|---|---|---|
| `BgPanel` | `(232, 13, 17, 24)` | `#0D1118` | Latar belakang utama panel & bar mengambang |
| `BgHeader` | `(240, 17, 23, 33)` | `#111721` | Header panel, footer aksi, dan mini-card sekunder |
| `BgCard` | `(215, 22, 29, 41)` | `#161D29` | Kartu item normal (`Stepper`, `Slider`, `Outfit`) |
| `BgCardHover` | `(235, 31, 41, 57)` | `#1F2939` | Kartu item saat cursor hover atau slider aktif |
| `BgControl` | `(230, 34, 44, 62)` | `#222C3E` | Tombol sekunder, pill non-aktif, tombol `<` / `>` |
| `BgControlHover` | `(245, 48, 63, 88)` | `#303F58` | Tombol kontrol saat cursor hover |
| `BgInset` | `(240, 11, 15, 22)` | `#0B0F16` | Track slider dan area kotak 2D Grid |
| `BorderSubtle` | `(140, 56, 70, 92)` | `#38465C` | Garis pemisah tipis (`1px`) antar-zona |
| `GridGuide` | `(120, 75, 92, 118)` | `#4B5C76` | Garis bantu crosshair 2D Grid |

### 2.2 Accent, Status & Text
| Token | ARGB (`Color.FromArgb`) | Hex | Kegunaan |
|---|---|---|---|
| `AccentTeal` | `(255, 45, 212, 191)` | `#2DD4BF` | Aksen utama, garis atas `4px`, pill aktif, nilai fokus, dot grid |
| `AccentTealDim` | `(70, 45, 212, 191)` | `#2DD4BF` | Latar badge mode (`NEW CHARACTER` / `EDIT APPEARANCE`) |
| `AccentConfirm` / `Hover` | `(235, 16, 185, 129)` / `(255, 34, 211, 153)` | `#10B981` | Tombol konfirmasi / simpan utama |
| `AccentCancel` / `Hover` | `(215, 127, 29, 39)` / `(245, 185, 45, 58)` | `#7F1D27` | Tombol batal / keluar |
| `TextPrimary` | `(255, 244, 247, 251)` | `#F4F7FB` | Label utama dan teks tombol aktif |
| `TextMuted` | `(255, 148, 163, 184)` | `#94A3B8` | Sub-judul, petunjuk kontrol, label tab non-aktif |
| `TextDisabled` | `(140, 100, 116, 139)` | `#64748B` | Tombol/opsi yang tidak tersedia |

### 2.3 Gameplay HUD Tokens (`SurvivalHud` — Radial Smart HUD & Centralized `EvoVToast`)
- **Top-Left Vital Rings (`SurvivalStatusHudLayout`):** 5 gauge lingkaran (*Borderless Radial*) — `Health` (`42px`) & `Armor` (`42px`) | garis pemisah vertikal `1px` | `Hunger` (`35px`), `Thirst` (`35px`), `Energy` (`35px`). Dirender dari 11 sprite PNG `256x256` RGBA (*4× supersampled* dari `1024x1024`) di `scripts/EvoV/hud/icons/` (`ring_bg.png`, `ring_arc_180/90/30.png`, dan 7 ikon *full-bleed* `ico_*.png` pada skala `0.48×` diameter). Dekomposisi busur rakus `{180°, 90°, 30°}` (2 draw untuk 100%, maks 4 draw/ring) agar jauh di bawah batas **64 draw/tekstur/frame** ScriptHookV.
- **Top-Right Dual-Shard Ekonomi & Status:** `BANK` + `TUNAI` bergaya *Borderless Sharp Shard* (tanpa badge `SANDBOX`), diikuti banner kontekstual *Dual-Shard* `PURSUIT` / `SAKSI` / `BOLO` saat aktif.
- **Bottom-Left Street Strip & Vehicle Gauges:** Terletak sejajar penuh di atas minimap native (`MinimapWidthPx = 270px`, `MinimapHeightPx = 165px`, celah `3px`). Strip Jalan/Kompas (`N | STREET | ZONE`, beralih ke `SPEED KM/H | GEAR` saat mengemudi) **selalu tampil**, ditemani 2 pill lingkaran `MESIN` & `BENSIN` tepat di atasnya saat mengemudi. Komponen vanilla `AreaName` & `StreetName` disembunyikan tiap frame.
- **Smart HUD (Mode Balanced — `SmartHudVisibilityController`):** Minimap dan Strip Jalan tetap tampil permanen; 5 ring vital & `BANK | TUNAI` auto-hide dengan fade halus (`220ms` in / `550ms` out) saat aman/idle. Vital muncul otomatis saat nilai berubah, combat/aiming, sprint/berenang, atau tetap terlihat (*sticky*) bila `Health < 85%`, `Hunger/Thirst < 40%`, atau `Energy < 35%`; `BANK | TUNAI` muncul 6 detik saat saldo berubah. Tombol **`Z`** (`Control.MultiplayerInfo` / D-Pad Down) melakukan *peek* 5 detik untuk seluruh grup HUD; dapat dimatikan/nyalakan lewat **`SmartHudEnabled`** di `F7 → Pengaturan → Umum`.
- **Centralized `EvoVToast` (Top-Right Unified Single-Header Panel):** Menggantikan seluruh `Notification.PostTicker` (maks 3 toast aktif, juga tampil di Story Mode, meluncur naik otomatis saat `BANK | TUNAI` tersembunyi). Seluruh toast aktif digabung dalam **1 kontainer rata kiri-kanan** (`248px`–`344px`, border tipis `1px` merata di keempat sisi, tanpa border tebal satu sisi dan tanpa footer):
  - **1 Unified Header (`26px`):** Latar gelap `(240, 11, 13, 17)`, judul `NOTIFIKASI` di kiri (`Font.ChaletLondon` `0.21f`), dan badge jumlah item aktif di kanan (`0.19f`).
  - **Stacked Item Rows (menyatu langsung di bawah header):** Latar `(218, 16, 19, 24)`, tiap baris (`30px` untuk 1 baris / `44px` untuk 2 baris, pemisah tipis `1px`) berisi dot status `6x6px` berwarna tone di kiri, teks pesan (`Font.ChaletLondon` `0.22f`, maks 2 baris, prefix sumber non-generik tetap dipertahankan seperti `DYNASTY 8: ...`), pill tag kanan (`0.19f` untuk nominal mata uang atau `OK`/`WARN`/`ALERT`/`INFO`/`NEW`), serta progress bar lifetime ultra-tipis `2px` di dasar tiap baris (*fade-out* `350ms`). Auto-parse tag warna GTA `~g~/~r~/~y~/~o~/~b~/~p~`, normalisasi dash, tidak memecah tanda `:` di dalam tanda kurung, dan memakai nama label manusiawi (mis. `Pintu Gudang` lewat `ShopCatalog.ResolveDoorDisplayName`) alih-alih hash mentah.
- **Telemetry Overlay:** backdrop `(140, 10, 14, 20)`, teks normal `(245, 235, 240, 245)`, `[WRN]` `(255, 255, 220, 120)`, `[ERR]` `(255, 255, 115, 115)`.

### 2.4 HUD & Menu Tokens (`EvoV.UI.Kit` / `UiColors` — Matcha Noir & Hot Pink)
Seluruh menu & HUD EvoV (`SurvivalHud`, `MainMenuHubUi`, `InventoryUi`, `NpcLootUi`, `StashUi`, `BankingUi`, `ShopUi`, `FishingShopUi`, `PhoneUi`, `NpcInteractionUi`, `WorldPromptUi`, `ContextActionMenuUi`, `InteriorUnitPickerUi`, serta HUD Minigame) memakai komponen terpusat zero-GC `EvoV.UI.Kit` (`UiTokens.cs`, `UiComponents.cs`) dengan palet **Matcha Noir & Hot Pink** semi-transparan agar dunia game di belakang HUD tetap terlihat jelas tanpa mengurangi keterbacaan teks.

| Token | ARGB (`Color.FromArgb`) | Hex | Kegunaan |
|---|---|---|---|
| `Backdrop` | `(70, 8, 12, 9)` | `#080C09` | Tint layar penuh tipis di belakang card |
| `Bg` / `BgSolid` | `(165, 16, 20, 17)` / `(215, 16, 20, 17)` | `#101411` | Shell card utama (~65%) / kotak pratinjau & badge (~84%) |
| `SurfaceElevated` | `(145, 20, 26, 22)` | `#141A16` | Kontainer grid item (~57%) |
| `Surface` | `(175, 26, 33, 28)` | `#1A211C` | Panel inspektor, panel tas, header pill (~69%) |
| `Slot` / `Hover` / `Active` | `(185, 32, 41, 35)` / `(215, 42, 54, 46)` / `(230, 52, 67, 57)` | `#202923`–`#344339` | Sel item normal, hover, dan aktif terpilih |
| `EmptySlot` | `(75, 16, 20, 17)` | `#101411` | Sel kosong grid (~29%) |
| `ShardKeyBg` / `ShardBodyBg` | `(232, 9, 16, 13)` / `(218, 14, 24, 19)` | `#09100D` / `#0E1813` | Keycap/sub-shard gelap & strip body idle tanpa border (Menu NPC & `WorldPromptUi`) |
| `ShardActiveBg` / `ShardActiveText` | `(248, 244, 247, 251)` / `(255, 10, 17, 14)` | `#F4F7FB` / `#0A110E` | Strip body aktif kontras tinggi pada *Sharp Shard* tanpa border |
| `Text` / `TextSecondary` / `TextMuted` | `(255, 232, 238, 232)` / `(255, 191, 214, 190)` / `(255, 134, 156, 137)` | `#E8EEE8` / `#BFD6BE` / `#869C89` | Teks utama, sekunder mint lembut, dan hint sage |
| `Outline` / `OutlineVariant` | `(255, 103, 156, 63)` / `(255, 68, 89, 73)` | `#679C3F` / `#445949` | Outline hover Matcha green dan border moss standar |
| `Accent` / `AccentHover` / `OnAccent` | `(255, 255, 75, 136)` / `(255, 255, 110, 158)` / `(255, 27, 0, 11)` | `#FF4B88` / `#FF6E9E` / `#1B000B` | Seleksi aktif, tab aktif, scrollbar, tombol primer, badge `GELEDAH` |
| `Success` / `Matcha` | `(255, 124, 232, 117)` / `(255, 103, 156, 63)` | `#7CE875` / `#679C3F` | Uang tunai, efek heal/armor, bar muatan tas, tone safehouse |
| `Destructive` / `Hover` | `(255, 147, 0, 10)` / `(255, 185, 28, 28)` | `#93000A` / `#B91C1C` | Tombol buang/jatuhkan item |

---

## 3. Tipografi & Aturan Glyph (Wajib GTA V)
- **Skala & Font Standar (`1080p` scaled):**
  - **Judul Panel Utama / Angka Besar HUD:** `Font.ChaletComprimeCologne`, scale `>= 0.28f` (mis. judul `0.56f`, saldo `$240,388`, speedometer). **Wajib diingat:** `ChaletComprimeCologne` terlihat gepeng/burik (*aliased*) pada skala kecil (`<= 0.26f`), sehingga **dilarang** dipakai untuk header kecil, badge, atau label mikro.
  - **Micro Label / Header & Badge Toast / Axis Hint:** `Font.ChaletLondon`, scale `0.19f` – `0.26f`.
  - **Body / Tab / Tombol / Nilai:** `Font.ChaletLondon`, scale `0.27f` – `0.31f`.
  - **Nilai Menonjol (mis. Nama Karakter):** `Font.ChaletLondon`, scale `0.38f`.
- **Aturan Karakter Bebas Tofu (`[]`):**
  - Font bawaan GTA V (`ChaletLondon`) hanya mendukung karakter ASCII/Latin dasar serta simbol seperti `°`, `+`, `-`, `<`, `>`, `•`. Normalisasi karakter *em-dash* / *en-dash* (`—`/`–`) menjadi `-` biasa.
  - **DILARANG** memakai simbol panah/ikon Unicode non-Latin seperti `▲`, `▼`, `⟲`, `⟳`, `✓`, `✕`, atau emoji di teks `ScaledText` karena akan tampil sebagai kotak kosong (`[]`).
  - Gunakan label ASCII yang jelas: `Up` / `Dn`, `<` / `>`, `<< -30°` / `+30° >>`.

---

## 4. Grid Koordinat, Layout & Spacing
- **Sistem Koordinat 2D:** Seluruh elemen `ScaledRectangle` dan `ScaledText` memakai koordinat skala tinggi `1080f` dan lebar dinamis `1080f * Math.Max(1.0f, GameScreen.AspectRatio)` (`1920f` pada 16:9).
- **Panel Samping Standar (`CreatorStudioUi`):**
  - Posisi & ukuran: `X = 42f`, `Y = 36f`, `W = 456f`, `H = 1004f`.
  - Padding dalam: `Pad = 20f` (`InnerX = 62f`, `InnerW = 416f`).
  - Garis aksen atas: tinggi `4px` penuh selebar panel (`AccentTeal`).
  - Header: tinggi `132px`; Strip Tab: tinggi `44px` dengan indikator aktif `3px` di bawah; Footer aksi: tinggi `86px` dengan pemisah `1px`.
- **Bar Kontrol Mengambang (Bawah):**
  - Diletakkan di tengah ruang terbuka sebelah kanan panel (`[PanelX + PanelW + 24 .. screenW]`), `Y = 986f`, `H = 50f`, dengan garis aksen atas `2px`.
- **Centered Modal Hub (`MainMenuHubUi` — Menu `F7`):**
  - Memakai card terpusat `1040 x 740 px` (setara ukuran jendela Inventory & Loot) dengan palet transparan **Matcha Noir & Hot Pink** (`InventoryPalette`) dan dua tampilan terintegrasi:
    1) **Switch Karakter (`switch_pengaturan_tombol_pojok`):** Header (`< Kembali`, `+ KARAKTER BARU`, tombol pojok hijau `PENGATURAN MOD`), grid karakter 4 kolom × 2 baris scrollable dengan filter gender (`Semua | Pria | Wanita`) dan scrollbar pink `6px`, serta panel inspektor kanan (avatar bust, nama, kotak `KONDISI & RIWAYAT` + `UANG TUNAI` hijau, CTA `MASUK SANDBOX` / `SWITCH SEKARANG` / `KELUAR SANDBOX`, `EDIT PENAMPILAN`, dan `HAPUS` 2-klik).
    2) **Pengaturan Mod (`pengaturan_mod`):** Header (`< Kembali`, `PENGATURAN MOD`, badge status `TERSIMPAN`, CTA hijau `SIMPAN PENGATURAN`), sidebar kategori kiri bergaya LemonUI dengan banner pink `KATEGORI` (`4 / 4`: `Umum & Tombol`, `Dunia & AI`, `Mekanik & Carry`, `Data & Diagnostik`), dan panel opsi kanan scrollable (keybind anti-tabrakan, toggle `Smart HUD (Auto-Hide)`, segmented selector, slider, toggle switch, snapshot log, serta `RESET DEFAULT` 2-klik).
  - Tombol `Esc` keluar dari `Pengaturan Mod` ke `Switch Karakter`, lalu menutup menu utama tanpa memicu menu pause bawaan GTA.
- **Inventory & NPC Loot HUD (`InventoryUi` & `NpcLootUi` — `InventoryUiLayout`):**
  - Kedua jendela berbagi dimensi card terpusat yang sama persis (`1040 x 740 px` pada `16:9`, `Pad = 24px`, border `1px` `OutlineVariant`) dengan latar `Matcha Noir` semi-transparan tanpa footer keycap bawah (`Kembali` + `ESC` menutup jendela).
  - **`InventoryUi`:** Header (`< Kembali`, pill `MUATAN` hijau Matcha, `$Cash`), kolom kiri (`Akses Cepat` 5 slot persegi 1:1 sejajar kolom grid, tab kategori `SEMUA` | `SENJATA` | `KONSUMSI` | `LAINNYA`, grid connected `5x4` scrollable ke 30 slot + scrollbar `6px`), dan panel kanan Inspektor (kategori, nama + `x{qty}`, kotak pratinjau `200px`, deskripsi word-wrap, strip 3 statistik, tombol aksi + menu konteks dinamis).
  - **`NpcLootUi`:** Dua panel simetris (`TAS ANDA` kiri, `TAS TARGET` kanan), masing-masing memakai grid connected `5x5` scrollable ke seluruh 30 slot + scrollbar `6px`, mendukung transfer 2 arah (`Player <-> NPC`) via drag-and-drop, klik-cepat item NPC, klik-kanan kirim cepat, tombol `TARUH ->`, dan `AMBIL SEMUA` / `SPACE`.
- **Shop & Market Modal Standard (`ShopUi` & `FishingShopUi` — Selaras dengan `InventoryUi`):**
  - **Tombol `< Kembali` Kiri Tanpa Border:** Wajib memakai pola navigasi keluar yang identik dengan `InventoryUi` di sisi kiri header (`InventoryPalette.DrawChevronLeft` + teks `"Kembali"` `0.28f` `ChaletComprimeCologne`, tanpa background/border, warna `TextSecondary` normal dan `Accent` saat hover), diikuti garis pemisah vertikal tipis (`1px` `Divider`, tinggi `22px`) sebelum judul toko. Dilarang menaruh tombol `TUTUP [ESC]` ber-border di sisi kanan header.
  - **Tanpa Footer Permanen (Footerless Card + Transient Toast):** Card modal tidak memiliki strip footer bawah; area grid kiri dan panel detail kanan memanjang penuh hingga padding bawah card (`OuterPad = 18px`). Feedback transaksi sementara ditampilkan sebagai toast mengambang ringkas di bawah card (`cardY + CardHeight + 12f`) hanya saat aktif.
  - **Pill Status Rata Kanan:** Indikator ekonomi dan muatan (`TUNAI`, `DIRTY`, `TAS`/`MUATAN`) selalu diletakkan rata kanan di header, disusun dari kanan ke kiri tanpa terhalang tombol tutup.
  - **Label CTA Aksi Massal Eksplisit:** Tombol aksi utama untuk transaksi massal wajib menyatakan jenis aksi, jumlah unit, dan dampak mata uang secara langsung (contoh: `JUAL SEMUA IKAN XX EKOR (+$XXX TUNAI)`).
- **World-Space Prompt & Context Menu Standard (`WorldPromptUi`, `ContextActionMenuUi`, `InteriorUnitPickerUi`, `NpcInteractionUi` — Borderless Sharp Shard):**
  - **Tanpa Border Luar & Tanpa Garis Aksen Tebal 1 Sisi:** Prompt interaksi dunia (`WorldPromptUi`), menu konteks (`ContextActionMenuUi`), pemilih unit properti (`InteriorUnitPickerUi`), dan seluruh 7 sub-view `NpcInteractionUi` dilarang memakai outline penuh ataupun border aksen tebal satu sisi (`leftAccentWidth`). Gunakan bidang persegi panjang tajam tanpa border yang bersih dan langsung terbaca di segala kondisi cahaya.
  - **Dual-Shard Stagger (`WorldPromptUi`):** Baris utama setinggi `32px` terdiri dari *detached keycap* (`32x32px`, `Font.ChaletComprimeCologne`, warna tone `Accent` / `Matcha` / `Warning`) terpisah celah `3px` dari strip label putih kontras tinggi (`ShardActiveBg` + `ShardActiveText`, atau `ShardBodyBg` untuk status pasif tanpa tombol). Jika terdapat subtitle, tampilkan sebagai *sub-shard* gelap (`ShardKeyBg` + `TextSecondary`, tinggi `22px`) dengan celah vertikal `3px` dan *stagger* horizontal `-4px` agar menyatu 1:1 saat bertransisi ke Menu Interaksi NPC.
- **Minigame HUD Standard (`TensionRingMinigameUi` & sejenisnya):**
  - **World-First Tanpa Backdrop Gelap Penuh:** Minigame real-time tidak boleh menggambar backdrop gelap menutupi layar agar aksi karakter/lingkungan tetap terlihat.
  - **Pembeda Visual Dual-Bar:** Jika minigame menampilkan dua metrik berbeda (mis. Progres vs Tensi), gunakan arah pengisian berbeda agar terbaca dalam sekejap — bar progres mengisi **kiri ke kanan**, sedangkan bar tensi/risiko mengisi **simetris dari tengah melebar ke kanan & kiri** lengkap dengan garis pusat dan penanda ambang bahaya.
- **HUD Pojok (Non-Modal):** Wajib memakai `SafeZone.TopLeft` / `SafeZone.TopRight` dengan margin `24px`.

---

## 5. Pola Komponen & Anti-Overflow

| Komponen | Tinggi | Kapan Dipakai | Aturan Penting |
|---|---|---|---|
| **Single-Row Stepper** (`DrawStepperRow`) | `58px` | Nilai singkat: angka/indeks (`ID 12`, `#4`, `Preset 3`, `Style 0`, `Off`) | Area teks nilai di antara `<` dan `>` hanya ~`100px`; jangan dipakai untuk kalimat panjang |
| **Wide 2-Row Stepper Card** (`DrawWideStepperCard`) | `82px` | Nilai teks panjang: nama spawn (`Los Santos International Airport`), nama lokasi, item panjang | Judul di baris atas (`0.25f`), `<`, nilai terpusat (~`320px` bebas), dan `>` di baris bawah |
| **Action / Info Card** | `74px` | Field klik-untuk-edit seperti `CHARACTER NAME` | Garis aksen kiri `3px` (`AccentTeal`) + petunjuk aksi di sisi kanan |
| **Slider Row** (`DrawSliderRow`) | `60px` | Nilai kontinu `0..1` atau bipolar `-1..+1` | Track `8px` (`BgInset`), kuantisasi `0.05`, tangani `-0.00` agar selalu tampil `0.00`, support drag lewat `_activeSliderId` |
| **2D Face Grid Pad** (`DrawFaceGridPad`) | `206px` | Pasangan morph X/Y wajah | Kotak `180x180`, crosshair tengah, drag dot `14px`, readout X/Y di sisi kanan + tombol reset `Center 0.0` |
| **Color Swatch Grid** | `92px` | Palet warna rambut/makeup dari native | Pastikan `N * swatchSize + (N - 1) * gap <= InnerW - 24` (12 swatch: `27px`, gap `5.8px`) |
| **Scrollable Card List** | Dinamis | Daftar panjang (`Fine Sliders`, `Outfit`) | Tampilkan rentang `a-b / total`, tombol `Up`/`Dn`, scrollbar `4px` di kanan, dan dukungan mouse wheel |

---

## 6. Aturan Interaksi, Input & Transisi
1. **Isolasi Input Mouse 2D:**
   - **Jangan** memanggil `DisableAllControlActions(0)` saat memakai `GameScreen.Cursor` / `ShowCursorThisFrame()`, karena mematikan `Control.CursorX` & `Control.CursorY` akan membekukan pembacaan posisi mouse.
   - Nonaktifkan seluruh kontrol lain secara selektif (gameplay, kamera `Look*`, senjata, pause, `CursorAccept`, `CursorScroll*`) kecuali `Control.CursorX` dan `Control.CursorY`.
   - Terapkan guard *release-on-open* (`_waitAcceptRelease`) selama tombol klik/accept dari menu sebelumnya masih ditahan.
2. **Transisi Model & Interior Aman:**
   - Aksi yang memicu `Model.Request`, `Script.Yield()`, `ChangeModel`, atau `PinInteriorInMemory` **wajib** dijalankan di luar `ObjectPool.Process()` (via `QueuePostMenuAction`) dan dibungkus `Screen.FadeOut` / `Screen.FadeIn`.
   - Setiap resource sementara (`DisplayRadar(false)`, interior pin, mode preview `Lepas Baju`) wajib dikembalikan ke kondisi normal pada seluruh jalur keluar: *Confirm*, *Cancel*, `F7` dismiss, dan `OnAborted`.

---

## 7. Kapan Memakai Visor HUD React (Ultralight), Custom 2D UI (`EvoV.UI.Kit`), vs `NativeMenu` LemonUI
- **Visor HUD 3D — Ultralight + React (`EvoV.Overlay.asi`):** Standar utama baru untuk UI kaya/interaktif, peta polygon vektor (TurfNet), Phone OS modern, dashboard kompleks, serta HUD 3D bergaya *Visor / One-Point Perspective*.
- **Custom 2D UI (`EvoV.UI.Kit` + `EvoVUiPrimitives`):** Digunakan oleh modul SHVDN eksisting yang belum dimigrasi:
  - *Obsidian Glass + Teal Accent* (`EvoVUiTheme` + `UiKit`): *Character Studio* (`CreatorStudioUi`) serta *Clothing/Barber Shop*.
  - *Matcha Noir & Hot Pink* (`UiColors` + `UiKit`): *Radial Smart HUD & Centralized Toast* (`SurvivalHud`), *F7 Character Switch & Mod Settings* (`MainMenuHubUi`), *Inventory & Feedback HUD* (`InventoryUi`, `InventoryFeedbackHud`, `StashUi`), *NPC Loot HUD* (`NpcLootUi`), *Store, Banking & Tackle Shop HUD* (`ShopUi`, `FishingShopUi`, `BankingUi`), *Phone OS* (`PhoneUi`), *World Prompt & Context Menus* (`WorldPromptUi`, `ContextActionMenuUi`, `InteriorUnitPickerUi`, `NpcInteractionUi`), dan *Minigame HUD* (`TensionRingMinigameUi`, `CircleClickMinigameUi`, `SafeDialMinigameUi`).
- **LemonUI `NativeMenu` (Fallback Ringkas):** Gunakan hanya untuk daftar utilitas cepat satu-tingkat atau debug menu sementara yang tidak membutuhkan kartu, slider mouse, atau tata letak dashboard khusus.

---

## 8. Standar Visor HUD 3D (Ultralight + React)

### 8.1 Geometri Perspektif Satu Titik Hilang (*One-Point Perspective* / *Curved Visor*)
- **Titik Hilang Terpusat (`50%, 50%`):** Seluruh elemen HUD dan card 3D mengarah ke satu titik hilang di pusat pandangan pemain (tengah layar), menciptakan sensasi *Helmet Visor / Spatial HUD*:
  - **Panel / Card Sisi Kiri:** Tepi kiri lebih dekat/tinggi, mengecil secara perspektif ke arah kanan menuju pusat layar.
  - **Panel / Card Sisi Kanan:** Simetris—tepi kanan lebih dekat/tinggi, mengecil ke arah kiri menuju pusat layar.
  - **Overlay Penuh (*Curved Visor*):** Memakai proyeksi silinder/perspektif di **Vertex Shader DX11** agar seluruh elemen pinggir kiri dan kanan melengkung halus ke arah mata pemain.
- **Batas Sudut Keterbacaan:** Pertahankan sudut kemiringan efektif pada rentang **`12°–18°`** (rasio tinggi tepi jauh sekitar **`78%–85%`** dari tepi dekat). Hindari sudut `> 24°` agar teks kecil dan ikon tidak terdistorsi berlebihan.
- **Proyeksi di GPU DX11 (Bukan CSS 3D Semata):** Efek perspektif 3D wajib dirender pada level **Vertex Shader DirectX 11** (`EvoV.Overlay.asi`) disertai *inverse unprojection* koordinat mouse, karena Ultralight mode CPU (`is_accelerated = 0`) meratakan CSS `rotateY`/`perspective` menjadi 2D.

### 8.2 Estetika, Transparansi & Keterbacaan
- **World-First Transparency:** Root container (`html`, `body`, `.overlay-root`) wajib `background: transparent` tanpa backdrop gelap layar penuh agar card 3D melayang langsung di atas dunia GTA V.
- **Konsistensi Token Warna:** Pertahankan identitas visual **Matcha Noir & Hot Pink** (untuk HUD/Menu/TurfNet) atau **Obsidian Glass + Teal** (untuk panel taktis/studio), dengan border tipis tegas (`1.5px–2px`), sudut membulat (`16px–26px`), dan outer glow halus agar siluet 3D terpisah jelas dari cahaya siang/malam Los Santos.
- **Tipografi & Vektor Tajam:** Gunakan font sans-serif bersih ukuran minimum `11px–12px` (kontras tinggi, `font-weight >= 600` untuk label HUD) dan **SVG/Canvas vektor** untuk peta polygon, garis batas wilayah, serta ikon agar tetap tajam pada berbagai resolusi.
- **Kursor Taktis Custom:** Saat mode interaktif aktif (mis. menu/peta dibuka), UI React wajib menggambar kursor SVG custom (`pointer-events: none`) mengikuti posisi mouse hasil *unprojection*, sementara `EvoV.Overlay.asi` memblokir `WM_INPUT` agar kamera GTA V tidak ikut bergerak.

### 8.3 Workflow Build & Reload UI (Offline Build Only di In-Game)
- **Standar In-Game (`npm run build:deploy` + `F5`):**
  - `EvoV.Overlay.asi` **selalu** memuat bundle produksi offline `file:///ui/index.html` menggunakan format script klasik (**IIFE** / `<script defer>`, tanpa ES-module `type="module"` yang diblokir CORS di protokol `file://` WebKit Ultralight) dan tanpa ketergantungan CDN eksternal.
  - **Dilarang** mengarahkan Ultralight di dalam GTA V/Proton ke Vite dev server (`npm run dev` / HMR) karena dapat menyebabkan freeze pada render thread DX11 saat startup.
  - Untuk iterasi cepat tanpa restart GTA V, jalankan `npm run build:deploy` di folder `ui/` (~0,4 detik) lalu tekan **`F5`** di dalam game untuk memuat ulang bundle terbaru.
- **Preview Cepat di Browser Luar:**
  - `npm run dev` (`http://127.0.0.1:5173/?preview=1`) hanya digunakan untuk pratinjau layout cepat di browser desktop biasa, bukan untuk dihubungkan ke GTA V.
