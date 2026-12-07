# EvoV — Design Spec: Peningkatan Kesulitan `HotPursuit` Berbasis Prediksi `LastSeen`

**Date:** 2026-12-07  
**Status:** Approved  
**Touches:**
- `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`
- `src/EvoV/AI/BoloPatrolPlanner.cs`
- `src/EvoV/AI/NpcBrainModule.cs`
- `src/EvoV/AI/NpcBrainModule.Pursuit.cs`
- `src/EvoV/AI/NpcBrainModule.Evasion.cs`
- `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`
- `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs`

---

## 1. Intent & Why

Saat ini `HotPursuit` terasa terlalu mudah begitu pemain berhasil memutus garis pandang polisi (`ArePlayerStarsGreyedOut == true`, sehingga `livePursuit == false`). Meskipun mekanisme **terakhir kali dilihat (`LastSeen`)** sudah membeku dengan benar di `CrimeWitnessAndBoloEngine`, perilaku unit polisi custom saat fase kabur (`DispatchCarEvasionSearch` dan `DispatchFootEvasionSearch`) masih pasif:
- Mobil patroli hanya berputar di lingkaran statis radius `45f` m (`EvasionCarPatrolRadiusMeters`) dengan kecepatan santai `18f` (`DpoPatrolSpeed`) di sekitar `frozenLastSeen`.
- Polisi jalan kaki hanya berjalan lambat (`1.85f`) mengelilingi titik lama.
- Saat `HotPursuit` berakhir menjadi `BoloPhase.Searching` (`25 detik`), penyisiran juga belum memanfaatkan arah pelarian terakhir pemain.

Tujuan perubahan ini adalah **meningkatkan kesulitan `HotPursuit` dan `Searching` dengan membuat polisi menyisir lebih cerdas dan agresif berdasarkan deduksi arah kabur dari `LastSeen`**, **tanpa** membuat polisi memiliki penglihatan tembus pandang (*telepati/ESP*) saat bintang abu-abu.

---

## 2. Goals, Non-Goals & Anti-Goals

### Goals
1. **Pencatatan Vektor Pelarian `LastSeen` (`CrimeWitnessAndBoloEngine`):**
   - Selama polisi masih melihat pemain (`policeCurrentlySeePlayer == true` saat `HotPursuit`), rekam arah gerak 2D (`LastSeenDirX`, `LastSeenDirY`), estimasi kecepatan (`LastSeenSpeedMps`), status berkendara (`LastSeenInVehicle`), dan stempel waktu kontak terakhir (`LastSeenUpdatedMs`).
   - Pertahankan data vektor terakhir ini saat `HotPursuit` masuk ke fase evasion (`starsGreyed == true`) maupun saat berlanjut ke `BoloPhase.Searching`.
2. **Koridor Prediksi & Penyisiran Melebar (`BoloPatrolPlanner`):**
   - Menambahkan fungsi *pure-C#* untuk menghitung titik proyeksi maju (*predicted search anchor*) dari `frozenLastSeen` sepanjang vektor arah kabur terakhir berdasarkan waktu sejak kehilangan pandangan.
   - Menghasilkan urutan *waypoint* pola **kipas/zig-zag ke depan** (*forward cone sweep*) saat arah kabur diketahui, dan **spiral melebar dari jarak dekat** (*expanding ring*, mulai radius kecil `15 m` sebelum melebar) saat pemain stasioner saat terakhir terlihat.
3. **Penyisiran Evasion Lebih Agresif (`NpcBrainModule.Evasion.cs` & `NpcBrainModule.Pursuit.cs`):**
   - Mengganti pola putar lingkaran statis `45f` m / `18f` di `DispatchCarEvasionSearch` dengan koridor prediksi pada kecepatan `EvasionCarSearchSpeed = 26f` m/s.
   - Meningkatkan kecepatan penyisiran jalan kaki di `DispatchFootEvasionSearch` menjadi `EvasionFootSearchSpeed = 2.6f` mengikuti koridor prediksi yang sama.
   - Menerapkan penyisiran koridor prediksi yang sama pada `UpdatePatrolFootSweep` selama `BoloPhase.Searching` (sedangkan `BoloPhase.Investigating` tetap memakai patroli perimeter `ComputePatrolWaypoint` yang sudah ada).
4. **Re-Akuisisi `LastSeen` yang Jujur oleh Unit Custom:**
   - Saat `HotPursuit` aktif tetapi `starsGreyed == true`, jika pengemudi atau penumpang `_patrolCarUnit` memiliki `HasPedClearSightToPlayer == true` (baik sedang berjalan kaki maupun di dalam mobil), perbarui `LastSeen` dan vektor gerak pada tick tersebut, lalu reset waypoint evasion agar unit langsung mengejar ke posisi kontak terbaru.
5. **Pengujian Pure-C# Penuh:**
   - Menambah unit test di `EvoV.Tests` untuk pencatatan vektor `LastSeen` di `CrimeWitnessAndBoloEngine` dan algoritma waypoint koridor prediksi / spiral di `BoloPatrolPlanner`.

### Non-Goals
- Tidak menambah jumlah unit mobil patroli custom (`MaxSpawnedPatrolCops` tetap `2`; `_patrolCarUnit` tetap 1 unit mobil + 2 polisi).
- Tidak mengubah senjata, akurasi (`50`), combat attributes di `ConfigurePatrolCop`, ataupun durasi `SearchingDurationMs` (`25000 ms`) / `InvestigationDurationMs` (`45000 ms`).
- Tidak mengubah sistem DPO/DPK (`NpcBrainModule.DpoPatrol.cs`) maupun spawn stasiun (`PoliceStations.cs`).
- Tidak menambah UI baru atau opsi pengaturan baru di `EvoVConfig` / `MainMenuHubUi`.

### Anti-Goals
- **Dilarang memberi posisi real-time pemain kepada polisi saat `livePursuit == false`** kecuali salah satu ped polisi benar-benar lolos pemeriksaan `HasPedClearSightToPlayer`.
- **Dilarang menambah pemanggilan `World.GetNearbyPeds`** di luar `ScanNearbyPeds`.
- **Dilarang mem-bypass `StoryIsolationModule`** atau mengotak-atik logika `ShouldAllowVanillaWanted`.
- **Dilarang mengubah `LkpX/Y/Z` dari makna historisnya** ketika `HotPursuit` masuk `Searching` (`Lkp` tetap diinisialisasi ke `LastSeen` sehingga radius blip dan parkir awal unit tetap akurat; pergeseran pencarian dilakukan lewat *waypoint* planner).

---

## 3. Approaches Considered

1. **Pendekatan A — Prediksi Arah Kabur dari `LastSeen` *(Dipilih)*:**
   - Menambahkan pelacakan vektor gerak `LastSeen` di `CrimeWitnessAndBoloEngine` dan algoritma koridor prediksi + *expanding sweep* di `BoloPatrolPlanner`, serta mempercepat respon penyisiran unit custom di `NpcBrainModule.Evasion.cs` / `Pursuit.cs`.
   - *Alasan dipilih:* Memberikan peningkatan kesulitan yang adil, terasa cerdas, hemat performa (`i3-12100F / GTX 1650`), dan 100% mempertahankan integritas sistem `LastSeen`.
2. **Pendekatan B — Eskalasi Multi-Unit, Penyekatan & Tuning Tempur *(Ditolak)*:**
   - Menambah 2–3 unit patroli penyekat, menaikkan akurasi/senjata, dan menaikkan wanted minimum.
   - *Alasan ditolak:* Meningkatkan jumlah entity/CPU load dan tidak menyelesaikan masalah utama bahwa pola pencarian saat `starsGreyed` hanya berputar statis di tempat.
3. **Pendekatan C — Gabungan A + B *(Ditolak)*:**
   - Menggabungkan prediksi arah dengan penambahan unit kedua.
   - *Alasan ditolak:* Pengguna memilih untuk fokus pada Pendekatan A agar cakupan perubahan tetap ringkas dan berpusat pada kecerdasan `LastSeen`.

---

## 4. Detailed Design

### 4.1 Pelacakan Vektor `LastSeen` di `CrimeWitnessAndBoloEngine`

Tambahkan properti publik (read-only dari luar) pada `CrimeWitnessAndBoloEngine`:
- `public float LastSeenDirX { get; private set; }`
- `public float LastSeenDirY { get; private set; }`
- `public float LastSeenSpeedMps { get; private set; }`
- `public bool LastSeenInVehicle { get; private set; }`
- `public long LastSeenUpdatedMs { get; private set; }`

Perluas signature `CrimeWitnessAndBoloEngine.Update(...)` dengan parameter opsional (nilai default agar pemanggil & test lama tetap kompilasi tanpa perubahan):
- `bool playerInVehicle = false`
- `float fallbackDirX = 0f`
- `float fallbackDirY = 0f`

**Aturan pembaruan vektor (Pure C#, deterministik):**
1. **Saat inisialisasi `HotPursuit`** (baik dari `ReportCrime` langsung oleh polisi maupun transisi `Investigating`/`Searching`/`ActiveDpo` -> `HotPursuit`):
   - Set `LastSeenX/Y/Z` ke posisi kejadian/pemain saat terlihat.
   - Set `LastSeenUpdatedMs = nowMs`.
   - Reset `LastSeenDirX = 0f`, `LastSeenDirY = 0f`, `LastSeenSpeedMps = 0f`, `LastSeenInVehicle = suspect.WasInVehicle` (atau `currentAppearance.WasInVehicle`).
2. **Selama `CurrentBoloPhase == BoloPhase.HotPursuit` dan `vanillaWantedLevel > 0` dan `policeCurrentlySeePlayer == true`:**
   - Simpan `prevX = LastSeenX`, `prevY = LastSeenY`, `prevUpdatedMs = LastSeenUpdatedMs` sebelum menimpa `LastSeenX/Y/Z`.
   - Perbarui `LastSeenX/Y/Z` (prioritaskan `policeSpottedX/Y/Z` bila valid, selain itu `playerX/Y/Z`).
   - Hitung perpindahan `(dx, dy)` dari sampel terlihat sebelumnya ke sampel baru jika `prevUpdatedMs > 0` dan selang waktu `dtMs = nowMs - prevUpdatedMs` berada pada rentang `100 ms .. 3000 ms`:
     - `dist = sqrt(dx*dx + dy*dy)`
     - `instSpeed = dist / (dtMs / 1000f)`
     - Abaikan lonjakan tidak wajar (`instSpeed > 60f`, mis. teleport) agar vektor tidak rusak.
     - Jika `instSpeed >= 1.2f` (`MinTrackedEscapeSpeedMps`):
       - Normalisasi arah instan `nx = dx / dist`, `ny = dy / dist`.
       - Jika sebelumnya sudah ada arah (`LastSeenDirX != 0 || LastSeenDirY != 0`), haluskan dengan EMA (`alpha = 0.6f`) lalu normalisasi ulang agar belokan halus tidak langsung berbalik karena jitter satu tick; jika belum ada arah, langsung pakai `(nx, ny)`.
       - Set `LastSeenSpeedMps = Min(instSpeed, 45f)`.
     - Jika `instSpeed < 1.2f` (pemain melambat/berhenti):
       - Turunkan `LastSeenSpeedMps = instSpeed`, dan pertahankan `LastSeenDirX/Y` bila sebelumnya sudah bergerak, atau biarkan `(0, 0)` jika memang diam dari awal.
   - **Fallback 1-tick glimpse:** Bila `dtMs < 100` atau belum ada dua sampel dan `(LastSeenDirX == 0 && LastSeenDirY == 0)` serta `hypot(fallbackDirX, fallbackDirY) > 0.5f`, isi `LastSeenDirX/Y` dari `fallbackDirX/Y` yang dinormalisasi (dengan `LastSeenSpeedMps = playerInVehicle ? 14f : 3.5f`) sehingga kontak sangat singkat pun tetap memberi arah awal.
   - Set `LastSeenInVehicle = playerInVehicle` dan `LastSeenUpdatedMs = nowMs`.
3. **Saat `starsGreyed == true` (`policeCurrentlySeePlayer == false`) atau transisi `HotPursuit` -> `Searching`:**
   - **Jangan** ubah `LastSeenX/Y/Z`, `LastSeenDirX/Y`, `LastSeenSpeedMps`, `LastSeenInVehicle`, ataupun `LastSeenUpdatedMs`. Nilai membeku sebagai memori terakhir polisi.
4. **Saat reset / kembali ke `Idle`:**
   - Reset seluruh properti vektor `LastSeen*` ke `0` / `false` (pada `Reset()` maupun saat `Searching` berakhir ke `ActiveDpo` atau wanted dimatikan).

### 4.2 Perencanaan Koridor Prediksi & Expanding Sweep di `BoloPatrolPlanner`

Tambahkan helper pure-C# di `BoloPatrolPlanner`:

1. **Konstanta tuning:**
   - `MaxPredictionWindowSeconds = 14.0f`
   - `CarLeadSpeedFactor = 0.75f`, `MinCarLeadSpeedMps = 12.0f`, `MaxCarLeadSpeedMps = 28.0f`, `MaxCarLeadMeters = 160.0f`
   - `FootLeadSpeedFactor = 0.85f`, `MinFootLeadSpeedMps = 2.4f`, `MaxFootLeadSpeedMps = 6.0f`, `MaxFootLeadMeters = 45.0f`
   - `StationaryCarSweepRadii = { 18f, 35f, 55f }` (spiral melebar saat target diam)
   - `StationaryFootSweepRadii = { 10f, 22f, 36f }`

2. **`ComputePredictedEvasionAnchor(...)`:**
   - Input: `lastSeenX, lastSeenY, lastSeenZ, dirX, dirY, speedMps, inVehicle, elapsedSeconds`.
   - Jika `hypot(dirX, dirY) <= 0.5f`: kembalikan `(lastSeenX, lastSeenY, lastSeenZ)` langsung.
   - Jika ada arah:
     - `clampedSec = Clamp(elapsedSeconds, 0f, MaxPredictionWindowSeconds)`
     - Pilih skala kecepatan sesuai `inVehicle` (`Car*` vs `Foot*`), hitung `lead = Clamp(effectiveSpeed * clampedSec, 0f, maxLeadMeters)`.
     - Kembalikan `PatrolWaypoint(lastSeenX + nx * lead, lastSeenY + ny * lead, lastSeenZ)`.

3. **`ComputeEvasionSearchWaypoint(...)`:**
   - Input: `lastSeenX, lastSeenY, lastSeenZ, dirX, dirY, speedMps, inVehicle, elapsedSeconds, waypointIndex`.
   - Hitung `anchor = ComputePredictedEvasionAnchor(...)`.
   - **Bila ada arah (`hasDir == true`):**
     - `waypointIndex == 0`: kembalikan `anchor` langsung (unit langsung memotong ke titik prediksi depan).
     - `waypointIndex >= 1`: pola kipas simetris maju di sekitar `anchor` dengan offset sudut relatif terhadap `(nx, ny)`:
       - Siklus sudut: `[0°, +35°, -35°, +70°, -70°, +115°, -115°, 180°]` (indeks `(waypointIndex - 1) % 8`).
       - Putaran `cycle = (waypointIndex - 1) / 8`: radius sapuan mulai dari `baseSpread` (`32f` m untuk mobil, `16f` m untuk jalan kaki) dan melebar `+20f` m (mobil) / `+10f` m (jalan kaki) per siklus (dibatasi maks `90f` / `45f`).
   - **Bila tidak ada arah (`hasDir == false`, pemain diam saat terakhir terlihat):**
     - Pola **spiral melebar** mengelilingi `lastSeen` (6 titik per cincin, bergeser sudut `30°` tiap cincin agar celah tersisir) menggunakan `StationaryCarSweepRadii` atau `StationaryFootSweepRadii`.

### 4.3 Integrasi Runtime di `NpcBrainModule`

1. **Pengambilan `fallbackDir` & Re-Akuisisi `LastSeen` di `RunNpcTick` (`NpcBrainModule.cs`):**
   - Hitung `playerInVehicle = playerPed.IsInVehicle()`.
   - Ambil `Vector3 fwd = playerInVehicle && playerPed.CurrentVehicle != null ? playerPed.CurrentVehicle.ForwardVector : playerPed.ForwardVector;` sebagai `fallbackDirX = fwd.X, fallbackDirY = fwd.Y`.
   - Jika `_crimeEngine.CurrentBoloPhase == BoloPhase.HotPursuit && vanillaWanted > 0 && starsGreyed && _patrolCarUnit != null`:
     - Cek `HasPedClearSightToPlayer` untuk `DriverHandle` dan `PassengerHandle` (di batasi jarak `CopSeeingRangeMeters = 60f`).
     - Bila salah satu punya LOS jelas ke `playerPed`, set `policeSeePlayer = true` dan `wantedCentre = playerPos` pada tick ini sehingga `_crimeEngine.Update` langsung menyegarkan `LastSeen` & vektor pelarian secara jujur.
2. **Reset Evasion Ketika `LastSeen` Berpindah (`NpcBrainModule.Pursuit.cs` & `Evasion.cs`):**
   - Simpan `_evasionOriginLastSeenX/Y` saat evasion search aktif.
   - Jika `frozenLastSeen` bergeser `> 5.0f` m dari `_evasionOriginLastSeen` (mis. karena kontak ulang singkat sebelum hilang lagi), reset `_evasionCarWaypointIndex = 0`, `_evasionCarLastDispatchedMs = 0`, dan `_patrolUnitTrackers` agar unit langsung mengejar prediksi baru tanpa menghabiskan sisa waypoint lama.
3. **Update `DispatchCarEvasionSearch` (`NpcBrainModule.Evasion.cs`):**
   - Konstanta baru: `EvasionCarSearchSpeed = 26f` (naik dari `DpoPatrolSpeed = 18f`).
   - Jika `HasPedClearSightToPlayer` untuk driver atau passenger saat sedang di mobil evasion: langsung arahkan `TaskVehicleDriveToCoordLongrange` ke `frozenLastSeen` terbaru pada `PatrolCarPursuitSpeed` (`30f`) dan perbarui tracking evasion.
   - Jika tidak ada LOS: panggil `BoloPatrolPlanner.ComputeEvasionSearchWaypoint(...)` dengan parameter vektor dari `_crimeEngine` dan `elapsedSeconds = Math.Max(0f, (nowMs - _crimeEngine.LastSeenUpdatedMs) / 1000f)`. Tetap snap ke jalan via `EvoVNatives.TryGetClosestVehicleNode` sebelum memanggil `TaskVehicleDriveToCoordLongrange(..., EvasionCarSearchSpeed, ...)`.
4. **Update `DispatchFootEvasionSearch` (`NpcBrainModule.Evasion.cs`):**
   - Konstanta baru: `EvasionFootSearchSpeed = 2.6f` (naik dari `1.85f`).
   - Jika tidak ada `HasPedClearSightToPlayer`, arahkan tiap cop (`UnitIndex` `0` dan `1` bisa diberi offset indeks waypoint `tracker.WaypointIndex * 2 + tracker.UnitIndex` agar kedua polisi menyisir sisi berlawanan koridor, tidak menumpuk di satu titik yang sama) melalui `ComputeEvasionSearchWaypoint(..., inVehicle: _crimeEngine.LastSeenInVehicle, ...)`, lalu snap via `TryGetSafeCoordForPed` / `TryGetClosestVehicleNode` dan `TaskFollowNavMeshToCoord(..., EvasionFootSearchSpeed)`.
5. **Update `UpdatePatrolFootSweep` saat `BoloPhase.Searching` (`NpcBrainModule.Pursuit.cs`):**
   - Selama `CurrentBoloPhase == BoloPhase.Investigating`, pertahankan `BoloPatrolPlanner.ComputePatrolWaypoint` yang sudah ada.
   - Selama `CurrentBoloPhase == BoloPhase.Searching`, gunakan `BoloPatrolPlanner.ComputeEvasionSearchWaypoint` pada `AdvanceAndDispatchFootWaypoint` (dengan kecepatan `2.2f` dan offset per unit) agar transisi dari `HotPursuit` ke `Searching` tetap menyisir searah pelarian terakhir.

---

## 5. What's Left to the Builder

- Memilih nilai persis rasio offset sudut/radius kipas apabila hasil uji in-game dirasa terlalu lebar atau terlalu sempit, selama masih memenuhi kontrak pure-C# yang diuji.
- Menentukan apakah helper `AdvanceAndDispatchFootWaypoint` dipecah atau menerima delegasi/mode `useEvasionCorridor` agar tidak menduplikasi pemanggilan `TryGetSafeCoordForPed` + `TaskFollowNavMeshToCoord`.
- Menambahkan unit test baru di `tests/EvoV.Tests/AI/` untuk:
  - Pencatatan `LastSeenDirX/Y`, `LastSeenSpeedMps`, pembekuan saat `policeCurrentlySeePlayer == false`, perlindungan terhadap jump teleport, dan fallback 1-tick glimpse di `CrimeWitnessAndBoloEngine`.
  - Proyeksi `ComputePredictedEvasionAnchor` (clamp waktu & radius maks, fallback saat diam) serta pola kipas vs spiral di `ComputeEvasionSearchWaypoint`.
  - Memastikan seluruh suite `EvoV.Tests` yang ada (`Investigating`, `DpoPatrol`, `WitnessAndBoloTests`) tetap hijau tanpa regresi.
