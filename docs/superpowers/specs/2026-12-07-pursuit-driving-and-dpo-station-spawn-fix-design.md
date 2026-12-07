# EvoV — Design Spec: Perbaikan AI Menyetir `HotPursuit` & Bug Spawn Stasiun Patroli DPO

**Date:** 2026-12-07  
**Status:** Approved  
**Touches:**
- `src/EvoV/GameBridge/EvoVNatives.Vehicles.cs`
- `src/EvoV/GameBridge/EvoVNatives.PedTasks.cs`
- `src/EvoV/GameBridge/EvoVNatives.World.cs`
- `src/EvoV/AI/BoloPatrolPlanner.cs`
- `src/EvoV/AI/NpcBrainModule.cs`
- `src/EvoV/AI/NpcBrainModule.Pursuit.cs`
- `src/EvoV/AI/NpcBrainModule.Evasion.cs`
- `src/EvoV/AI/NpcBrainModule.Blips.cs`
- `src/EvoV/AI/NpcBrainModule.DpoPatrol.cs`
- `src/EvoV/AI/NpcBrainModule.DpoPatrol.Station.cs`
- `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs`

---

## 1. Intent & Why

Berdasarkan uji in-game setelah implementasi prediksi `LastSeen`, terdapat dua masalah utama yang merusak pengalaman kejar-kejaran dan patroli polisi:
1. **Polisi menyetir pasif/bodoh dan mobil kejar lambat saat `HotPursuit`:**
   - `PatrolCarDrivingStyle = 786471` mengaktifkan `StopForVehicles` (`1`) dan `StopForPeds` (`2`) tanpa `AllowGoingWrongWay` (`512`) atau `DontSteerAroundPlayerPed` (`64`), sehingga polisi berhenti mengantre di kemacetan dan takut memotong jalur.
   - `MaintainBoloPursuitUnits` dan `DispatchCarEvasionSearch` memakai `TaskVehicleDriveToCoordLongrange(..., PatrolCarParkRadius = 3.5f)` yang dipanggil ulang setiap `200 ms`, sehingga driver terus mereset pathfinding dan mengerem untuk "parkir", bukannya memakai task pengejaran asli GTA V (`TASK_VEHICLE_CHASE`).
   - Kecepatan `PatrolCarPursuitSpeed` (`30f`), `EvasionCarSearchSpeed` (`26f`), grace period `4.5s`, serta model mobil standar `police` membuat mobil polisi mudah ditinggal jauh.
2. **Bug polisi DPO stuck di kantor polisi (`TrySpawnDpoUnitsFromStation`):**
   - `EvoVNatives.TryGetClosestVehicleNode` memakai `nodeFlags = 1` (`IncludeSwitchedOffNodes`), sehingga memilih **node parkiran/halaman tertutup** di sekitar kantor polisi (Mission Row, Vespucci, Sandy Shores, dll.). Karena `PatrolCarDrivingStyle` tidak mengizinkan `UseSwitchedOffNodes`, driver tidak bisa keluar dari node parkiran tersebut.
   - Ketiga mobil DPO sering resolve ke node yang sama dan spawn **bertumpuk** (`slotOffset * 7 m` kerap kembali ke node tengah jalan yang sama), atau ketika stasiun jauh dan node belum ter-stream, `TrySpawnOneDpoUnitFromStation` mengabaikan return `false` dan memaksa spawn di koordinat gedung mentah `PoliceStations`.
   - Tidak ada `SetVehicleOnGroundProperly` / `RequestCollisionAtCoord`, dan `UpdateDpoPatrollingUnit` menunggu penuh `25 detik` (`DpoCarStallAdvanceMs`) sebelum mencoba ulang jika task berkendara awal terhambat.

---

## 2. Goals, Non-Goals & Anti-Goals

### Goals
1. **Pengejaran Kendaraan Agresif (`TASK_VEHICLE_CHASE` + `PursuitDrivingStyle`):**
   - Menambahkan wrapper native `TASK_VEHICLE_CHASE`, `SET_TASK_VEHICLE_CHASE_BEHAVIOR_FLAG`, `SET_TASK_VEHICLE_CHASE_IDEAL_PURSUIT_DISTANCE`, `SET_DRIVE_TASK_MAX_CRUISE_SPEED`, dan `SET_DRIVE_TASK_DRIVING_STYLE`.
   - Memisahkan `PursuitDrivingStyle` (`34341732`) untuk kejar-kejaran & evasion dari `PatrolCarDrivingStyle` (`786471`) untuk pendekatan & patroli biasa.
   - Mengaktifkan `TaskVehicleChase` sekali per transisi (bukan spam tiap `200 ms`) saat `livePursuit` fallback aktif maupun saat re-akuisisi LOS pada evasion, dengan `PatrolCarPursuitSpeed = 52f`, `EvasionCarSearchSpeed = 40f`, grace `1000 ms` + sample `1000 ms`, dan model cruiser `police3` (Interceptor) untuk respons akselerasi & kecepatan puncak lebih tinggi.
2. **Spawn Jalan Aktif & Anti-Tumpuk di Stasiun (`DpoPatrol.Station`):**
   - Menambahkan `TryGetNthClosestActiveVehicleNodeWithHeading` (`nodeFlags = 0`, menolak *switched-off* parking lot) serta mengubah default `TryGetClosestVehicleNode` ke `nodeFlags = 0`.
   - Meminta node jalan (`REQUEST_PATH_NODES_IN_AREA_THIS_FRAME`) sebelum resolusi node, memisahkan posisi 3 mobil DPO dengan `nthClosest` + jarak minimum `12 m` antar-mobil, dan memanggil `RequestCollisionAtCoord` + `SetVehicleOnGroundProperly`.
   - Melarang spawn di koordinat gedung mentah saat node stasiun gagal di-resolve; gunakan fallback node jalan aktif pada jarak ~`220 m` ke arah stasiun, atau tunda retry ke siklus scan `2 s` berikutnya.
3. **Deteksi Macet Aktif pada Patroli DPO (`BoloPatrolPlanner` + `DpoPatrol`):**
   - Menambahkan fungsi pure-C# `BoloPatrolPlanner.EvaluateDpoCarStep` untuk mendeteksi mobil DPO yang tidak bergerak `>= 2.5 m` selama `4.5 s` agar langsung mengirim ulang `TaskVehicleDriveToCoordLongrange` sebelum menunggu timeout waypoint `25 s`.
   - Menghilangkan spam `SetVehicleSirenOn` tiap `200 ms` pada `UpdateDpoPatrollingUnit`.

### Non-Goals
- Tidak mengubah mekanisme pelacakan vektor `LastSeen`, pembekuan saat `starsGreyed == true`, maupun algoritma `ComputePredictedEvasionAnchor` / `ComputeEvasionSearchWaypoint` yang sudah ada.
- Tidak menambah jumlah unit custom (`MaxSpawnedPatrolCops == 2`, `MaxDpoPatrolUnits == 3`).
- Tidak mengubah UI, `EvoVConfig`, atau koordinat katalog `PoliceStations`.

### Anti-Goals
- **Dilarang memakai posisi real-time player** pada `DispatchCarEvasionSearch` ketika `HasPatrolUnitClearSightToPlayer` bernilai `false`.
- **Dilarang spawn kendaraan polisi di koordinat bangunan/off-road mentah** ketika resolusi node jalan aktif gagal.
- **Dilarang memanggil ulang `TaskVehicleChase` atau `ClearPedTasks` setiap tick `200 ms`** saat driver sedang aktif mengejar target yang sama.

---

## 3. Technical Design

### 3.1 Native Wrappers Baru (`src/EvoV/GameBridge/`)

Semua hash terverifikasi di `context/gta5-nativedb-data/natives_gen9.json`:
- **`EvoVNatives.Vehicles.cs`:**
  - `TaskVehicleChase(int driverHandle, int targetPedHandle)` — `0x3C08A8E30363B353`
  - `SetTaskVehicleChaseBehaviorFlag(int pedHandle, int flag, bool enabled)` — `0xCC665AAC360D31E7`
  - `SetTaskVehicleChaseIdealPursuitDistance(int pedHandle, float distance)` — `0x639B642FACBE4EDD`
  - `SetDriveTaskMaxCruiseSpeed(int pedHandle, float speed, bool updateBaseTask = true)` — `0x404A5AA9B9F0B746`
  - `SetDriveTaskDrivingStyle(int pedHandle, int drivingStyle)` — `0xDACE1BE37D88AF67`
  - `SetVehicleOnGroundProperly(int vehicleHandle)` — `0x49733E92263139D1` (`Function.Call<bool>(..., vehicleHandle, 5.0f)`)
- **`EvoVNatives.PedTasks.cs`:**
  - Ubah `TryGetClosestVehicleNode(float x, float y, float z, out Vector3 position, int nodeFlags = 0)` agar default `nodeFlags` adalah `0` (`None` — hanya jalan aktif; tidak lagi mengambil node parkiran `IncludeSwitchedOffNodes = 1`).
  - Tambah `TryGetNthClosestActiveVehicleNodeWithHeading(float x, float y, float z, int nthClosest, out Vector3 position, out float heading)` memakai `GET_NTH_CLOSEST_VEHICLE_NODE_WITH_HEADING` (`0x80CA6A8B6C094CC4`) dengan `nodeFlags = 0`.
- **`EvoVNatives.World.cs`:**
  - Tambah `RequestPathNodesInAreaThisFrame(float x1, float y1, float x2, float y2)` — `0x07FB139B592FA687`

### 3.2 Perbaikan AI Menyetir & Kecepatan `HotPursuit`

1. **Konstanta di `NpcBrainModule.cs` & Model Mobil (`NpcBrainModule.Blips.cs`):**
   - `PursuitDrivingStyle = 4 | 32 | 64 | 256 | 512 | 262144 | 524288 | 33554432` (`34341732`) — menyalip agresif, memotong persimpangan, boleh masuk jalur berlawanan, dan tidak menghindar dari ped player (`DontSteerAroundPlayerPed`).
   - `PatrolCarDrivingStyle = 786471` tetap dipakai untuk `Approaching`, `Departing`, dan `DpoPatrol`.
   - `PatrolCarPursuitSpeed = 52.0f`, `EvasionCarSearchSpeed = 40.0f`, `DpoPatrolSpeed = 22.0f`.
   - `PatrolCarPursuitGraceMs = 1000`, `PatrolCarPursuitSampleMs = 1000`.
   - `PatrolCarChaseIdealDistanceMeters = 8.0f`.
   - Di `EnsureHashesInitialized()`: ubah `_copCarModelHash = EvoVNatives.GetHashKey("police3")` (Vapid Police Interceptor) agar akselerasi dan top speed mampu mengimbangi kendaraan pemain.
2. **State `TaskVehicleChase` tanpa spam 200 ms (`NpcBrainModule.cs`, `Pursuit.cs`, `Evasion.cs`):**
   - Tambah field `private bool _pursuitChaseTaskActive;` dan `private bool _evasionChaseTaskActive;` (direset di `ReleasePatrolCarUnit()`, `ResetRuntimeState()`, dan saat kondisi berubah).
   - Helper `StartAggressiveVehicleChase(int driverHandle, Ped targetPed)`: memanggil `TaskVehicleChase`, `SetTaskVehicleChaseIdealPursuitDistance(driverHandle, PatrolCarChaseIdealDistanceMeters)`, `SetTaskVehicleChaseBehaviorFlag(driverHandle, 8, false)` (`CantRam` off), `SetTaskVehicleChaseBehaviorFlag(driverHandle, 32, false)` (`CantMakeAggressiveMove` off), `SetDriveTaskMaxCruiseSpeed(driverHandle, PatrolCarPursuitSpeed, true)`, dan `SetDriveTaskDrivingStyle(driverHandle, PursuitDrivingStyle)`.
   - Di `MaintainBoloPursuitUnits` (`livePursuit == true` & `_pursuitFallbackActive`): panggil `StartAggressiveVehicleChase` hanya jika `!_pursuitChaseTaskActive` (lalu set `_pursuitChaseTaskActive = true`). Jika keluar dari `livePursuit` atau pemain turun dari kendaraan, set `_pursuitChaseTaskActive = false`.
   - Di `DispatchCarEvasionSearch` (`!livePursuit`):
     - Jika `HasPatrolUnitClearSightToPlayer`: panggil `StartAggressiveVehicleChase` hanya jika `!_evasionChaseTaskActive` (set `_evasionChaseTaskActive = true`), sambil memperbarui `_evasionOriginLastSeenX/Y` dan `_evasionCarTargetX/Y` ke `frozenLastSeen` agar `LastSeen` tersinkron tanpa memanggil ulang task setiap 200 ms.
     - Jika LOS terputus kembali (`!HasPatrolUnitClearSightToPlayer`): jika `_evasionChaseTaskActive` sebelumnya `true`, reset `_evasionChaseTaskActive = false`, reset waypoint evasion, dan jalankan `TaskVehicleDriveToCoordLongrange(..., EvasionCarSearchSpeed, PursuitDrivingStyle, PatrolCarParkRadius)` diikuti `SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, EvasionCarSearchSpeed, true)`.

### 3.3 Perbaikan Spawn Stasiun & Patroli DPO

1. **Resolusi Node Jalan Aktif Stasiun (`NpcBrainModule.DpoPatrol.Station.cs`):**
   - Perbarui `TryResolveStationSpawnPos(..., int nthNode = 1)`:
     - Panggil `EvoVNatives.RequestPathNodesInAreaThisFrame(station.X - 150f, station.Y - 150f, station.X + 150f, station.Y + 150f)`.
     - Panggil `EvoVNatives.TryGetNthClosestActiveVehicleNodeWithHeading(station.X, station.Y, station.Z, nthNode, out spawnPos, out heading)` (hanya active road nodes, `nodeFlags = 0`).
     - Jika gagal, **kembalikan `false`** tanpa menimpa dengan koordinat mentah stasiun.
   - Perbarui `TrySpawnOneDpoUnitFromStation(PoliceStation station, int slotOffset)`:
     - Iterasi `nth = 1 + (slotOffset * 2)` sampai max `+6` untuk mencari node yang berjarak minimal `12.0f` m (`MinStationCarSpacingMeters`) dari semua mobil di `_dpoPatrolUnits` dan `>= 35.0f` m dari `playerPos`.
     - Jika `TryResolveStationSpawnPos` gagal (stasiun terlalu jauh / node belum ter-load), hitung titik fallback di jalur antara `LastSeen` dan stasiun pada jarak `220.0f` m (`StationRemoteFallbackMeters`) dari `LastSeen`, panggil `RequestPathNodesInAreaThisFrame`, lalu cari `TryGetNthClosestActiveVehicleNodeWithHeading` di sana dengan aturan jarak `>= 12 m` antar-unit dan `>= 35 m` dari pemain.
     - Jika **kedua jalur gagal** menemukan node jalan aktif, **batalkan spawn (`return false`)** agar di-retry pada siklus DPO berikutnya (`2 s` lagi) — tidak pernah spawn di koordinat gedung mentah.
     - Panggil `EvoVNatives.RequestCollisionAtCoord(spawnPos.X, spawnPos.Y, spawnPos.Z)` sebelum `CreateVehicle` dan `EvoVNatives.SetVehicleOnGroundProperly(carHandle)` setelah `CreateVehicle`.
2. **Deteksi Macet Aktif DPO (`BoloPatrolPlanner.cs` & `NpcBrainModule.DpoPatrol.cs`):**
   - Di `BoloPatrolPlanner`:
     - Tambah enum `public enum DpoCarStepAction { KeepDriving = 0, ReissueTask = 1, AdvanceWaypoint = 2 }`.
     - Konstanta: `DpoCarStuckReissueMs = 4500`, `DpoCarProgressMinMeters = 2.5f`.
     - Method `EvaluateDpoCarStep(float carX, float carY, float targetX, float targetY, long lastDispatchedMs, ref float bestDistSq, ref long lastProgressMs, long nowMs)`:
       - Jika `ShouldAdvanceDpoCarWaypoint(...)` bernilai `true` (belum pernah dispatch, sudah sampai `<= 18 m`, atau stall total `>= 25 s`), reset `bestDistSq = -1f; lastProgressMs = nowMs;` dan kembalikan `DpoCarStepAction.AdvanceWaypoint`.
       - Hitung `distSq` ke `(targetX, targetY)`: jika `bestDistSq < 0f` atau `sqrt(bestDistSq) - sqrt(distSq) >= DpoCarProgressMinMeters`, perbarui `bestDistSq = distSq; lastProgressMs = nowMs;` dan kembalikan `KeepDriving`.
       - Jika `nowMs - lastProgressMs >= DpoCarStuckReissueMs`: perbarui `lastProgressMs = nowMs` dan kembalikan `DpoCarStepAction.ReissueTask`.
       - Selain itu kembalikan `KeepDriving`.
   - Di `DpoPatrolUnit` (`NpcBrainModule.DpoPatrol.cs`): tambah `BestDistSq = -1f`, `LastProgressMs`, `TargetZ`.
   - Di `UpdateDpoPatrollingUnit`:
     - Panggil `SetVehicleSirenOn` **hanya saat baru dibuat** (`TrySpawnOneDpoUnitFromStation`) atau saat unit recruited pertama kali dipindahkan ke `DpoPatrolUnit`, bukan setiap `200 ms`.
     - Panggil `BoloPatrolPlanner.EvaluateDpoCarStep(...)`:
       - `AdvanceWaypoint`: hitung waypoint sektor berikutnya, panggil `RequestPathNodesInAreaThisFrame` di sekitar titik target, snap via `TryGetClosestVehicleNode` (`nodeFlags = 0`), simpan `TargetX/Y/Z` + `LastDispatchedMs`, lalu jalankan `TaskVehicleDriveToCoordLongrange` + `SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, DpoPatrolSpeed, true)`.
       - `ReissueTask`: kirim ulang `TaskVehicleDriveToCoordLongrange` ke `unit.TargetX/Y/Z` saat ini agar mobil yang tersendat di awal spawn langsung jalan kembali tanpa menunggu `25 s`.

---

## 4. What's Left to the Builder

- Verifikasi seluruh unit test baru untuk `BoloPatrolPlanner.EvaluateDpoCarStep` di `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs` dan build `EvoV.csproj` (`net48`) + `EvoV.Tests.csproj` (`net10.0`).
- Verifikasi in-game bahwa:
  - Mobil pengejar (`police3`) menyalip lalu lintas, melakukan manuver kejar/ramming agresif, dan mampu mengejar kecepatan tinggi tanpa berhenti tiap `200 ms`.
  - 3 mobil DPO setelah pursuit berakhir spawn terpisah di ruas jalan raya terdekat stasiun (atau titik road node 220 m jika stasiun jauh) dan langsung melaju menyisir sektor 500 m tanpa tersangkut di halaman/gedung kantor polisi.
