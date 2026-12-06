# EvoV — Design Spec: Centralized NPC Core (`NpcRegistry`), Dynamic Extortion & GTA 6-Style Witness/BOLO Search

**Date:** 2026-12-06  
**Branch:** `feat/npc-core-ai`  
**Status:** Approved

---

## 1. Intent & Why
Membuat dunia Single-Player Hardcore Sandbox di `EvoV` terasa hidup dan reaktif seperti **RDR2** dan konsep **GTA 6**, sekaligus memecahkan ketimpangan awal permainan (`$0`, tanpa senjata) melalui loop kriminal berisiko yang adil dan bebas "polisi telepati":

1. **`NpcRegistry` Terpusat:** Satu state machine berprioritas per `ped.Handle` sesuai arsitektur [AGENT.md](file:///home/w4nn/Projects/EvoV/AGENT.md#L31) agar perilaku AI, pemerasan, saksi mata, dan pengecekan polisi tidak saling menimpa `Task` ped maupun melakukan pemindaian ganda di CPU i3-12100F / GTX 1650.
2. **Pemerasan Dinamis Berbasis Latar Belakang NPC:** Mengancam/menodong warga memicu tiga reaksi realistis (*Kabur*, *Melawan*, atau *Menyerah*), di mana warga yang menyerah menjatuhkan uang sesuai latar belakang ekonomi & zona lokasi ped.
3. **Witness & Pencarian BOLO Polisi ala GTA 6:** Kejahatan tidak lagi memunculkan bintang wanted secara instan tanpa saksi. Saksi yang berhasil melapor mengunci ciri-ciri pelaku (`SuspectBOLO`: pakaian/masker/topi/kacamata & kendaraan) serta *Last Known Position* (LKP). Polisi datang menyisir area LKP dan hanya mengaktifkan Wanted Level jika melihat pelaku yang ciri-cirinya cocok (*Positive ID*)—termasuk pengecekan jarak dekat jika hanya kendaraan yang diganti.
4. **Dukungan Slot `Mask` di Creator:** Menambahkan slot `Mask (Comp 1)` ke `CharacterCreatorMenu` & `CreatorStudioUi` agar skenario penyamaran topeng saat merampok dan melepaskannya di `Edit Appearance` dapat langsung dimainkan & diuji di branch ini.

---

## 2. Goals, Non-Goals & Anti-Goals
- **Goals:**
  - Membangun `NpcRegistry` + `NpcBrainModule` (`IEvoVModule`, interval `200 ms`, 1x scan radius `45 m`) dengan hierarki prioritas perilaku yang deterministik dan auto-prune ped mati/jauh.
  - Membangun sistem pemerasan (*Holdup/Extortion*): `Surrender` (`TASK_HANDS_UP` + drop cash), `Flee` (`TASK_REACT_AND_FLEE_PED`), atau `Retaliate` (*combat*), dengan besaran drop berjenjang (`Low`, `Mid`, `High`, `HostileGang`) berdasarkan zona peta, grup/tipe ped, dan `Ped.Money`.
  - Mencegah eksploit *double-farming* uang: ped yang sudah diperas ditandai `HasBeenExtorted` dan `Ped.Money` diset `0`; drop uang pemerasan dikoordinasikan langsung dengan `PedCashPickupModule` agar nominal tier tetap akurat saat dipungut dan tidak men-drop uang kedua kalinya jika ped dilumpuhkan.
  - Membangun sistem **Saksi (`Witness`)**: mendeteksi kejahatan (penodongan/pemerasan, penembakan, pembajakan kendaraan, serangan jarak dekat) dalam mode Sandbox aktif (hidup & di luar Creator/Menu), menugaskan saksi terdekat dengan LOS/jangkauan dengar, menampilkan blip & timer telepon (`7 detik`) yang bisa dicegat/diintimidasi sebelum laporan terkirim.
  - Tetap menjalankan reaksi saksi (`7 detik` menelepon + blip + HUD) meski `EvoVConfig.EnableWanted == false` untuk menjaga imersi NPC—namun ketika laporan selesai dan `EnableWanted == false`, laporan **tidak diproses menjadi pencarian BOLO / Wanted Level polisi**.
  - Membangun **Police BOLO Search** (ketika `EnableWanted == true`): kunci `SuspectBOLO` + `Lkp`, kirim/arahkan unit patroli ke `Lkp` selama durasi investigasi (`45 detik`), lakukan pengecekan Line-of-Sight + `MatchesBolo()` (termasuk aturan ganti kendaraan vs jarak dekat `<= 10 m`), dan buka Wanted Level (`Positive ID`) hanya jika ciri cocok atau pemain bersenjata/berulah di depan polisi.
  - Menambahkan slot **`Mask` (`Component 1`)** ke daftar slot outfit di `CharacterCreatorMenu` & `CreatorStudioUi` (`Outfit` tab) tanpa merusak layout kartu scroll yang sudah ada.
  - Berkoordinasi bersih dengan `StoryIsolationModule` melalui *wanted gate* bersama (`IWantedPolicyGate`) dan pengecualian blip EvoV pada `HideStoryBlips()`.
  - Menjaga status investigasi BOLO tetap **dijeda (*paused*)** ketika `CharacterCreatorMenu.IsOpen` aktif agar pengujian ubah baju/masker di `Edit Appearance` tidak memutus investigasi secara tiba-tiba.
- **Non-Goals (Eksplisit untuk Branch Berikutnya):**
  - Toko baju, sistem beli pakaian, dan ganti baju lewat bagasi mobil (pengetesan penyamaran pada branch ini memakai ganti kendaraan dan `Edit Appearance`).
  - Mekanik luka kritis / pincang / *disarm* serta interaksi sosial *Greet / Antagonize* (dibangun di branch lanjutan di atas `NpcRegistry` yang sama).
  - Aset `.rpf`, voice line custom, atau animasi non-vanilla (murni memakai C# SHVDNE + native Gen9 & animasi/speech bawaan GTA V).
- **Anti-Goals:**
  - Dilarang melakukan `World.GetNearbyPeds` terpisah di modul Witness/Extortion/BOLO (semua membaca satu hasil scan `NpcBrainModule`).
  - Dilarang memanggil `SetMaxWantedLevel` tanpa sinkronisasi dengan `StoryIsolationModule`.
  - Dilarang membiarkan `StoryIsolationModule.HideStoryBlips()` menyembunyikan blip saksi atau blip investigasi BOLO milik EvoV.
  - Dilarang memakai native/pattern Legacy yang tidak terverifikasi di `natives_gen9.json` / `ScriptHookVDotNet3.xml`.

---

## 3. Technical Constraints & Ground-Truth APIs
- **Runtime:** GTA V Enhanced (Gen9), SHVDNE `v1.1.0.6`, `.NET Framework 4.8` (`net48/x64`), Single-Player only.
- **Performa (GTX 1650 4GB / i3-12100F):**
  - Scan NPC utama berjalan maksimal setiap `200 ms` (`5 Hz`), radius `45 m`, prune ped invalid atau berjarak `> 65 m`.
  - Logika evaluasi temperamen, tier ekonomi, state machine prioritas, timer saksi, dan pencocokan `SuspectBOLO` ditulis sebagai **Pure C#** agar ringan dan teruji penuh oleh `EvoV.Tests` (`net10.0`).
- **Native Gen9 Terverifikasi (`natives_gen9.json`):**
  - Aim / Target: `GET_ENTITY_PLAYER_IS_FREE_AIMING_AT` (`0x2975C866E6713290`), `IS_PLAYER_FREE_AIMING` (`0x2E397FD2ECD37C87`), `IS_PLAYER_TARGETTING_ANYTHING` (`0x78CFE51896B6B8A4`).
  - Ped & Zona: `GET_PED_TYPE` (`0xFF059E1E4C01E63C`), `GET_NAME_OF_ZONE` (`0xCD90657D4C30E1CA`), `SET_PED_MONEY` (`0xA9C8960E8684C1B5`), `CREATE_MONEY_PICKUPS` (`0x0589B5E791CE9B2B`).
  - Crime & LOS: `IS_PED_SHOOTING` (`0x34616828CD07F1A1`), `IS_PED_JACKING` (`0x4AE4FF911DFB61DA`), `HAS_ENTITY_CLEAR_LOS_TO_ENTITY_IN_FRONT` (`0x0267D00AF114F17A`).
  - Tasks: `TASK_HANDS_UP` (`0xF2EAB31979A7F910`), `TASK_REACT_AND_FLEE_PED` (`0x72C896464915D1B1`), `TASK_USE_MOBILE_PHONE_TIMED` (`0x5EE02954A14C69DB`), `TASK_GO_TO_COORD_ANY_MEANS` (`0x5BC448CB78FA3E88`).
  - Penampilan BOLO & Creator Mask: `GET_PED_DRAWABLE_VARIATION` (`0x67F3780DD425D4FC`), `GET_PED_TEXTURE_VARIATION` (`0x04A355E041E004E6`), `GET_PED_PROP_INDEX` (`0x898CC20EA75BACD8`), `GET_PED_PROP_TEXTURE_INDEX` (`0xE131A28626F81AB2`).
  - Wanted gate: `SetMaxWantedLevel` (`0xAA5F02DB48D704B9`) & `ClearPlayerWantedLevel` (`0xB302540597885499`) yang sudah ada di `EvoVNatives`.

---

## 4. Approaches Considered
1. **Opsi 1 — Full Scope Sekaligus (`NpcRegistry` + Pemerasan + Witness/BOLO + Luka/Disarm + Greet/Antagonize):**
   - Menyatukan seluruh 4 pilar perilaku dalam satu rilis besar.
   - *Trade-off:* Cakupan test manual & risiko interaksi task antar-subsistem sekaligus terlalu besar untuk satu branch.
2. **Opsi 2 (Dipilih) — Satu `NpcRegistry` Terpusat, Fokus Loop Kriminal Inti + Mask Creator:**
   - Membangun fondasi penuh `NpcRegistry` + `NpcBrainModule`, menuntaskan satu alur terhubung (**Pemerasan Dinamis -> Saksi -> Pencarian BOLO Polisi**), dan menambahkan slot `Mask (Comp 1)` ke Creator UI agar skenario penyamaran masker dapat langsung dites. Fitur Luka/Disarm & *Greet/Antagonize* tetap di branch mini berikutnya di atas `NpcRegistry` yang sama.
   - *Alasan Pilihan:* Paling langsung terasa untuk Sandbox start `$0`, menjaga perubahan tetap teruji rapi, dan sesuai pilihan pengguna.
3. **Ditolak — Modul NPC Terpisah Tanpa `NpcRegistry`:**
   - Ditolak karena pemindaian `World.GetNearbyPeds` ganda dan konflik `Task` antar-modul.

---

## 5. Architecture & Module Design

### 5.1 Centralized `NpcRegistry` & Priority State Machine
- **`NpcBehaviorState` (Prioritas Tertinggi -> Terendah):**
  1. `Surrendered` (menyerah saat pemerasan/intimidasi, angkat tangan menghadap pemain)
  2. `ReportingCrime` (saksi mata sedang menjauh & menelepon polisi)
  3. `Combat` (memilih melawan / menembak balik atau polisi yang sedang beraksi)
  4. `Fleeing` (kabur panik menjauhi pemain)
  5. `PoliceInvestigating` (unit polisi BOLO yang diarahkan ke LKP)
  6. `Idle` (warga normal)
- **Temperament & Latar Belakang (`NpcSocioTier`: `Low`, `Mid`, `High`, `HostileGang`):**
  - Deterministik saat ped pertama terdaftar dari kombinasi kode zona (`GET_NAME_OF_ZONE`, mis. `ROCKF`/`VINE`/`RICHM`/`CHU` -> `High`; `SANDY`/`PALETO`/`GRAPES`/`DESRT` -> `Low`), `PedType` / grup hubungan (geng/keamanan -> `HostileGang`), dan `Ped.Money`.
- **Edge-Triggered Task Execution:** Hanya mengirim native `TASK_*` saat state berubah atau durasi task habis.

### 5.2 Dynamic Extortion / Pemerasan & `PedCashPickupModule` Handshake
- **Trigger:**
  - Pemain dalam mode Sandbox aktif (hidup, di luar `CharacterCreatorMenu` / Hub `F7`), membidik (`free aim` / `target`) ped manusia non-polisi yang belum `HasBeenExtorted` dalam jarak `<= 14 m` dengan LOS, **atau** menekan `Control.Context` (`E`) pada jarak `<= 3.5 m` ke ped target saat tidak bersenjata api.
- **Resolusi Reaksi (`NpcExtortionEvaluator` — Pure C#):**
  - Faktor penimbang deterministik (senjata pemain, tier/temperamen ped, keberadaan ped/polisi dalam `15 m`).
  - **Hasil:**
    - `Flee`: masuk `Fleeing` (`TASK_REACT_AND_FLEE_PED`).
    - `Retaliate`: masuk `Combat` (melee atau senjata bawaan ped).
    - `Surrender`: masuk `Surrendered` (`TASK_HANDS_UP`, 9 detik); dalam `1.0 s` atau saat pemain mendekat `<= 3.5 m` / menekan `[E]`, ped menjatuhkan uang di tanah (`CREATE_MONEY_PICKUPS`) sesuai nominal tier:
      - `Low`: `$18 – $55`
      - `Mid`: `$55 – $130`
      - `High`: `$140 – $360`
      - `HostileGang`: `$90 – $220`
- **Pencegahan Double-Farming & Integrasi Pickup:**
  - Saat ped men-drop uang pemerasan, set `HasBeenExtorted = true`, jalankan `SET_PED_MONEY(ped, 0)`, dan beritahukan nominal drop ke `PedCashPickupModule` (`RegisterExternalCashDrop(pedHandle, pos, amount)`) agar pickup langsung memberi kredit nominal tier yang benar dan tidak memicu drop kedua bila ped dilumpuhkan sesudahnya.

### 5.3 Witness & Crime Reporting
- **Deteksi Kejahatan oleh Pemain (`CrimeEventKind`):**
  - Berlaku ketika pemain dalam Sandbox aktif, hidup, dan tidak sedang di dalam `CharacterCreatorMenu` / menu Hub (tidak ada katalog zona aman geografis terpisah).
  - Pemicu: `Extortion`, `Gunfire` (`IS_PED_SHOOTING`), `VehicleTheft` (`IS_PED_JACKING`), dan `Assault` (menyerang/melukai ped manusia).
- **Pemilihan Saksi & Timer (`CrimeWitnessEvaluator` — Pure C#):**
  - Ped manusia hidup (bukan korban `Surrendered`, bukan sekutu geng yang sedang `Combat`) terdekat dalam `32 m` dengan LOS (`18 m` radius suara tembakan).
  - Jika **Polisi** menyaksikan langsung dan `EnableWanted == true`, lewati timer saksi dan langsung picu `Positive ID`.
  - **Jendela Interupsi (`7.0 s`):** Saksi masuk state `ReportingCrime` (`TASK_USE_MOBILE_PHONE_TIMED` + bergerak menjauh), diberi blip saksi (dikecualikan dari `HideStoryBlips`) dan status HUD `WITNESS REPORTING`. Batal jika saksi dilumpuhkan, diintimidasi `<= 10 m`, atau pemain kabur `> 55 m`.
- **Saat `EvoVConfig.EnableWanted == false`:**
  - Saksi tetap panik dan menjalankan animasi/timer laporan `7.0 s` untuk menjaga imersi dunia, tetapi ketika timer selesai laporan **berhenti tanpa membentuk BOLO maupun memicu polisi** (status HUD menampilkan pesan singkat non-intrusif atau langsung selesai bersih).

### 5.4 GTA 6-Style Police BOLO Search & Wanted Gate
- **Koordinasi `StoryIsolationModule` (`IWantedPolicyGate` + Blip Exemption):**
  - `StoryIsolationModule` berkonsultasi dengan gate: jika `!EnableWanted` atau `BoloPhase != HotPursuit`, tahan `MaxWantedLevel(0)` & bersihkan wanted agar dispatch instan GTA V tidak membajak fase pra-laporan atau penyisiran BOLO. Ketika `HotPursuit` aktif, buka `MaxWantedLevel(5)` dan set wanted level awal (`>= 1` atau `2` untuk tembak-menembak).
  - `StoryIsolationModule.HideStoryBlips()` mengecualikan handle blip yang terdaftar milik sistem Witness / BOLO EvoV.
- **Snapshot `SuspectBoloProfile`:**
  - Direkam saat laporan saksi selesai (ketika `EnableWanted == true`): `Lkp`, stempel waktu, `WasInVehicle`, `ModelHash`, `PedDrawableMask` (`Comp 1`), `PedDrawableTop` (`Comp 11` + texture), `PedDrawablePants` (`Comp 4` + texture), `PedPropHat` (`Prop 0`), `PedPropGlasses` (`Prop 1`), serta `VehicleHandle`, `VehicleModelHash`, `VehiclePrimaryColor`, `VehiclePlate`.
- **Truth Table `BoloMatcher.EvaluateAppearanceMatch` (Pure C#):**
  - Evaluasi saat unit polisi patroli punya LOS ke pemain dalam jarak `<= 28 m` (jarak dekat kendaraan/pejalan kaki `<= 10 m` dicatat terpisah):
    1. **Ancaman Terbuka:** Pemain memegang/membidik senjata api secara terbuka dalam `<= 18 m` -> `Matches = true` (*Positive ID*).
    2. **Kejahatan Dilakukan di Kendaraan (`WasInVehicle == true`):**
       - Masih mengendarai/berada di **kendaraan BOLO yang sama** -> `Matches = true` (walaupun masker dilepas, karena plat/mobil dikenali).
       - **Berganti ke kendaraan lain** (*ganti mobil/motor*):
         - Pada jarak **normal (`> 10 m`)** -> `Matches = false` (penyamaran kendaraan berhasil mengelabui patroli!).
         - Pada jarak **dekat (`<= 10 m` dengan LOS)**: polisi memeriksa pengemudi lewat kaca! Jika penampilan pengemudi **masih cocok** (tidak lepas masker dan `< 2` perubahan pakaian/topi/kacamata) -> `Matches = true` (*Positive ID*); jika pengemudi **sudah ganti penampilan/lepas masker** -> `Matches = false`.
       - **Keluar dari kendaraan dan berjalan kaki** -> turun ke aturan penampilan jalan kaki (#3) di seluruh radius `<= 28 m`.
    3. **Kejahatan / Pengecekan Berjalan Kaki:**
       - Jika laporan mencatat pelaku memakai **Masker (`MaskDrawable > 0`)** dan kini pemain **tanpa masker** (`0`) atau ganti masker lain -> `Matches = false`.
       - Jika minimal **2 elemen kunci** (`Top`, `Pants`, `Hat`, `Glasses`, `ModelHash`) berubah sejak `SuspectBoloProfile` -> `Matches = false`.
       - Selain kondisi di atas -> `Matches = true`.
- **Siklus `BoloPhase` & Kejadian Susulan:**
  - **`Investigating` (`45.0 s`, jeda otomatis selama `CharacterCreatorMenu.IsOpen`):** 1–2 unit polisi diarahkan menyisir `Lkp` (`TASK_GO_TO_COORD_ANY_MEANS`). Jika ada **saksi baru menyelesaikan laporan lagi saat fase `Investigating` masih berjalan**, perbarui `SuspectBoloProfile` ke penampilan/kendaraan pemain terbaru saat dilihat saksi baru itu, pindahkan `Lkp`, dan reset timer investigasi ke `45.0 s`.
  - **`HotPursuit`:** Aktif pada *Positive ID*; jika bintang wanted turun kembali ke `0` secara alami, BOLO selesai ke `Idle`.
  - **`Cooldown / Cleanup`:** Saat timer `45.0 s` habis tanpa *Positive ID*, atau `OnSandboxExit` / kematian pemain, bersihkan state BOLO, blip, dan lepaskan unit polisi EvoV (`MarkAsNoLongerNeeded`).

### 5.5 Penambahan Slot `Mask` (`Comp 1`) di Character Creator (`CreatorStudioUi` & `CharacterCreatorMenu`)
- Menambahkan slot **`Mask` (`ComponentId = 1`)** pada daftar slot pakaian di `CharacterCreatorMenu.ClothingSlots` dan `CreatorStudioUi.OutfitSlots` (scrollable `Outfit` tab), lengkap dengan batas drawable/texture native (`0` = tanpa masker / default valid) dan pengaman validasi di `AppearanceService` / `AppearanceDataValidator` (serta memastikan `Lepas Baju` tetap mengembalikan masker bila ada atau menjaga slot tetap bersih saat confirm).

### 5.6 Lightweight HUD Integration (`SurvivalHud`)
- Prompt kontekstual tipis di bawah-tengah saat membidik/mendekati target eligible tanpa senjata: `[E] Intimidate Target`.
- Status badge ringkas di area kanan-atas di bawah Sandbox badge:
  - `WITNESS: Reporting (Xs)` (amber)
  - `BOLO SEARCH: Suspect Match (XXs)` / `BOLO SEARCH: Disguise Active (XXs)` (teal/slate)
  - `PURSUIT: Suspect Identified` (merah) saat `HotPursuit`.

---

## 6. Keputusan Builder (*Settled Defaults* & Ruang Eksplorasi Builder)
- **Keputusan yang Diselesaikan bersama Penulis Spec:**
  - Jarak dekat pengenalan pengemudi di kendaraan pengganti ditetapkan `<= 10.0 m` (dengan jarak pandang BOLO umum `<= 28.0 m`).
  - Saksi baru yang berhasil melapor saat `Investigating` berlangsung akan memperbarui `SuspectBoloProfile` + `Lkp` dan me-reset timer `45.0 s`.
  - Tidak ada katalog zona aman geografis terpisah untuk deteksi tembakan (cukup `Sandbox Active && Player Alive && !CreatorOpen && !HubOpen`).
  - `PedCashPickupModule` mendapat hook registrasi drop eksternal untuk menyalurkan nominal tier pemerasan tanpa *double-drop*.
- **Diserahkan ke Builder (dengan verifikasi `natives_gen9.json` & `ScriptHookVDotNet3.xml` saat Planning):**
  - Pemilihan exact model polisi patroli Gen9 (`s_m_y_cop_01` / cruiser spawn fallback) & flag `TaskGoToCoordAnyMeans`.
  - Pembobotan probabilitas tepat untuk `Surrender` / `Flee` / `Retaliate`.
  - Penamaan namespace modul (`src/EvoV/AI/`) & suite unit test di `tests/EvoV.Tests/AI/`.
