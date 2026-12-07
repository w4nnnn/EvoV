# HotPursuit LastSeen Escape Prediction Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Meningkatkan kesulitan fase kabur `HotPursuit` (`starsGreyed == true`) dan `Searching` dengan mencatat vektor pelarian `LastSeen` dan menyisir koridor prediksi arah kabur secara adil tanpa posisi real-time player.

**Architecture:** `CrimeWitnessAndBoloEngine` menghitung dan membekukan arah 2D, kecepatan, status berkendara, dan stempel waktu dari sampel `LastSeen` saat polisi memiliki kontak visual. `BoloPatrolPlanner` menyediakan fungsi pure-C# untuk memproyeksikan *predicted search anchor* dan waypoint kipas/spiral, yang dikonsumsi oleh `NpcBrainModule` (`Pursuit.cs` dan `Evasion.cs`) untuk penyisiran mobil/jalan kaki lebih cepat serta re-akuisisi jujur lewat `HasPedClearSightToPlayer`.

**Tech Stack:** C# (`.NET Framework 4.8` / `net48` untuk `EvoV`, `.NET 10` / `xUnit` untuk `EvoV.Tests`), SHVDNE `v1.1.0.6`.

**Spec:** [2026-12-07-hotpursuit-lastseen-prediction-design.md](file:///home/w4nn/Projects/EvoV/docs/superpowers/specs/2026-12-07-hotpursuit-lastseen-prediction-design.md)

## Global Constraints

- Target runtime `src/EvoV/EvoV.csproj` adalah `.NET Framework 4.8` (`net48/x64`), Single-Player saja; target test `tests/EvoV.Tests/EvoV.Tests.csproj` adalah `net10.0`.
- Dilarang membaca posisi real-time `playerPos` untuk mengarahkan unit polisi ketika `livePursuit == false` (`starsGreyed == true`), kecuali salah satu ped polisi benar-benar lolos `HasPedClearSightToPlayer`.
- Dilarang memanggil `World.GetNearbyPeds` di luar `ScanNearbyPeds`.
- `LkpX/Y/Z` tetap diinisialisasi ke `LastSeenX/Y/Z` saat masuk `BoloPhase.Searching`; pergeseran penyisiran dilakukan lewat waypoint planner.
- Tetap 1 unit mobil patroli custom (`MaxSpawnedPatrolCops == 2`); tidak ada perubahan UI, `EvoVConfig`, atau spawn DPO/stasiun.
- Setiap commit wajib menggunakan format Conventional Commits dan menyertakan trailer `Co-authored-by: Gemini <gemini@google.com>`.

## Review Focus

- **Teleport / lonjakan koordinat saat terlihat (`instSpeed > 60 m/s`):** Tidak boleh merusak `LastSeenDirX/Y` atau `LastSeenSpeedMps`. Dites di Task 1.
- **Kontak singkat 1 tick (`dtMs < 100 ms`):** `fallbackDirX/Y` harus mengisi arah awal `LastSeenDirX/Y` dan kecepatan default agar polisi tetap menyisir searah hadap/gerak pemain. Dites di Task 1.
- **Berhenti mendadak setelah berlari (`instSpeed < 1.2 m/s`):** Jika pemain sebelumnya bergerak lalu mengerem di balik cover, `LastSeenDirX/Y` tidak boleh terhapus menjadi `(0, 0)`, sedangkan pemain yang diam sejak awal tetap `(0, 0)`. Dites di Task 1.
- **Input ekstrem di `BoloPatrolPlanner` (`elapsedSeconds < 0`, `> 14s`, atau `dirX/Y` belum ternormalisasi):** Wajib di-clamp ke `[0, 14s]` dan `Max*LeadMeters` tanpa menghasilkan `NaN`. Dites di Task 2.
- **Kebocoran state vektor antarkejadian:** Ketika `Searching` habis menjadi `ActiveDpo`, wanted dimatikan, atau `Reset()` dipanggil, seluruh field vektor `LastSeen*` harus direset ke nol. Dites di Task 1.

---

### Task 1: Pelacakan & Pembekuan Vektor Pelarian `LastSeen` di `CrimeWitnessAndBoloEngine`

**Files:**
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs:58-63,105-120,224-240,266-278,320-347,357-399,421-436`
- Modify: `src/EvoV/AI/CrimeWitnessAndBoloEngine.Witness.cs:8-32`
- Create: `tests/EvoV.Tests/AI/WitnessAndBoloTests.PursuitPrediction.cs`

**Interfaces:**
- Produces on `CrimeWitnessAndBoloEngine`:
  - `public float LastSeenDirX { get; private set; }`
  - `public float LastSeenDirY { get; private set; }`
  - `public float LastSeenSpeedMps { get; private set; }`
  - `public bool LastSeenInVehicle { get; private set; }`
  - `public long LastSeenUpdatedMs { get; private set; }`
  - `public BoloTickResult Update(..., bool policeCurrentlySeePlayer = true, float? policeSpottedX = null, float? policeSpottedY = null, float? policeSpottedZ = null, bool playerInVehicle = false, float fallbackDirX = 0f, float fallbackDirY = 0f)`

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/AI/WitnessAndBoloTests.PursuitPrediction.cs`**

```csharp
using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed partial class WitnessAndBoloTests
    {
        [Fact]
        public void HotPursuit_TracksLastSeenVector_AndFreezesWhenStarsGreyedOut()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot carApp = MakeVehicleAppearance(vehicleHandle: 901);
            var cop = new WitnessCandidate(501, 10f, 0f, 0f, true, true, true, 10f, false);

            engine.ReportCrime(1000, CrimeEventKind.VehicleTheft, 0f, 0f, 0f, carApp, new[] { cop }, enableWanted: true);
            Assert.True(engine.LastSeenInVehicle);
            Assert.Equal(1000, engine.LastSeenUpdatedMs);

            // Moving east at 20 m/s over 500ms while seen -> dir=(1,0), speed=20
            engine.Update(1500, false, true, 1, 10f, 0f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 10f, policeSpottedY: 0f, policeSpottedZ: 0f, playerInVehicle: true);
            Assert.InRange(engine.LastSeenDirX, 0.99f, 1.01f);
            Assert.InRange(engine.LastSeenDirY, -0.01f, 0.01f);
            Assert.InRange(engine.LastSeenSpeedMps, 19.5f, 20.5f);
            Assert.Equal(1500, engine.LastSeenUpdatedMs);

            // Turning north-east over next 500ms -> EMA blends direction smoothly
            engine.Update(2000, false, true, 1, 10f, 10f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 10f, policeSpottedY: 10f, policeSpottedZ: 0f, playerInVehicle: true);
            Assert.True(engine.LastSeenDirX > 0.3f && engine.LastSeenDirX < 0.9f);
            Assert.True(engine.LastSeenDirY > 0.4f && engine.LastSeenDirY < 0.95f);

            float frozenDirX = engine.LastSeenDirX;
            float frozenDirY = engine.LastSeenDirY;
            float frozenSpeed = engine.LastSeenSpeedMps;
            long frozenMs = engine.LastSeenUpdatedMs;

            // Stars greyed out while player moves west -> LastSeen position & vector stay frozen
            engine.Update(3000, false, true, 1, -50f, -50f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false, policeSpottedX: 0f, policeSpottedY: 0f, policeSpottedZ: 0f, playerInVehicle: true);
            Assert.Equal(10f, engine.LastSeenX);
            Assert.Equal(10f, engine.LastSeenY);
            Assert.Equal(frozenDirX, engine.LastSeenDirX);
            Assert.Equal(frozenDirY, engine.LastSeenDirY);
            Assert.Equal(frozenSpeed, engine.LastSeenSpeedMps);
            Assert.Equal(frozenMs, engine.LastSeenUpdatedMs);

            // Stars expire -> Searching preserves LastSeen vector; Searching expiry -> Idle/ActiveDpo clears vector
            engine.Update(4000, false, true, 0, -80f, -80f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false, playerInVehicle: true);
            Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
            Assert.Equal(frozenDirX, engine.LastSeenDirX);
            Assert.Equal(frozenDirY, engine.LastSeenDirY);

            engine.Update(30000, false, true, 0, -80f, -80f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false, playerInVehicle: true);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.NotNull(engine.ActiveDpo);
            Assert.Equal(0f, engine.LastSeenDirX);
            Assert.Equal(0f, engine.LastSeenDirY);
            Assert.Equal(0f, engine.LastSeenSpeedMps);
            Assert.False(engine.LastSeenInVehicle);
            Assert.Equal(0L, engine.LastSeenUpdatedMs);
        }

        [Fact]
        public void HotPursuit_HandlesOneTickFallback_TeleportSpike_AndBrakingAfterRun()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot footApp = MakeFootAppearance();
            var cop = new WitnessCandidate(502, 5f, 0f, 0f, true, true, true, 5f, false);

            engine.ReportCrime(1000, CrimeEventKind.Assault, 0f, 0f, 0f, footApp, new[] { cop }, enableWanted: true);

            // 1. 1-tick glimpse (dtMs = 50 < 100) uses fallbackDir
            engine.Update(1050, false, true, 1, 0f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 0f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false, fallbackDirX: 0f, fallbackDirY: 2f);
            Assert.InRange(engine.LastSeenDirX, -0.01f, 0.01f);
            Assert.InRange(engine.LastSeenDirY, 0.99f, 1.01f);
            Assert.InRange(engine.LastSeenSpeedMps, 3.4f, 3.6f);

            // 2. Teleport spike (> 60 m/s: 200m in 500ms) is ignored for direction/speed
            engine.Update(1550, false, true, 1, 200f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 200f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false, fallbackDirX: 1f, fallbackDirY: 0f);
            Assert.InRange(engine.LastSeenDirY, 0.99f, 1.01f);

            // 3. Real run east at 5 m/s over 1000ms, then braking (< 1.2 m/s) preserves last direction
            engine.Update(2550, false, true, 1, 205f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 205f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false);
            Assert.True(engine.LastSeenDirX > 0.3f);

            float dirBeforeBrakeX = engine.LastSeenDirX;
            float dirBeforeBrakeY = engine.LastSeenDirY;
            engine.Update(3550, false, true, 1, 205.2f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 205.2f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false);
            Assert.Equal(dirBeforeBrakeX, engine.LastSeenDirX);
            Assert.Equal(dirBeforeBrakeY, engine.LastSeenDirY);
            Assert.True(engine.LastSeenSpeedMps < 1.2f);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --filter FullyQualifiedName~HotPursuit_`
Expected: FAIL with compile errors (`LastSeenInVehicle`, `LastSeenDirX`, `playerInVehicle` not defined on `CrimeWitnessAndBoloEngine`).

- [ ] **Step 3: Implement `LastSeen` vector tracking & cleanup in `CrimeWitnessAndBoloEngine`**

In `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs` and `src/EvoV/AI/CrimeWitnessAndBoloEngine.Witness.cs`:
1. Add constants: `MinTrackedEscapeSpeedMps = 1.2f`, `MaxTrackedEscapeSpeedMps = 45.0f`, `TeleportSpikeSpeedMps = 60.0f`, `VectorEmaAlpha = 0.6f`, `MinVelocitySampleMs = 100`, `MaxVelocitySampleMs = 3000`, `FallbackFootSpeedMps = 3.5f`, `FallbackVehicleSpeedMps = 14.0f`.
2. Add properties `LastSeenDirX`, `LastSeenDirY`, `LastSeenSpeedMps`, `LastSeenInVehicle`, `LastSeenUpdatedMs`.
3. Add helper `private void InitLastSeenMotion(long nowMs, bool inVehicle)` (resets `LastSeenDirX/Y = 0f`, `LastSeenSpeedMps = 0f`, sets `LastSeenInVehicle = inVehicle`, `LastSeenUpdatedMs = nowMs`) and `private void ClearLastSeenMotion()` (resets all five to `0` / `false`), calling `InitLastSeenMotion` at all three `HotPursuit` entry points (`ReportCrime`, `Investigating -> HotPursuit`, `Searching -> HotPursuit`, `ActiveDpo -> HotPursuit`) and `ClearLastSeenMotion()` in `Reset()`, `!enableWanted`, `Searching -> ActiveDpo`, and Stage-1 `HotPursuit` bail-out.
4. Add helper `private void UpdateLastSeenFromSighting(long nowMs, float newX, float newY, float newZ, bool playerInVehicle, float fallbackDirX, float fallbackDirY)` implementing the spec's Section 4.1 rules (capture `prevX/Y/UpdatedMs` before updating `LastSeenX/Y/Z`, compute `dtMs` / `instSpeed`, guard `instSpeed > 60f`, EMA blend when `instSpeed >= 1.2f`, preserve direction when braking `< 1.2f`, fallback 1-tick glimpse when `dtMs < 100` or `prevUpdatedMs <= 0` and `(LastSeenDirX == 0 && LastSeenDirY == 0)`).
5. Extend `Update(...)` with `bool playerInVehicle = false, float fallbackDirX = 0f, float fallbackDirY = 0f` and invoke `UpdateLastSeenFromSighting(...)` in the `HotPursuit` spotted branch.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --filter FullyQualifiedName~WitnessAndBoloTests`
Expected: PASS (35/35 tests green).

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/CrimeWitnessAndBoloEngine.cs src/EvoV/AI/CrimeWitnessAndBoloEngine.Witness.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.PursuitPrediction.cs
git commit -m "feat(ai): track and freeze LastSeen escape vector in CrimeWitnessAndBoloEngine

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 2: Koridor Prediksi & Expanding Sweep di `BoloPatrolPlanner`

**Files:**
- Modify: `src/EvoV/AI/BoloPatrolPlanner.cs:23-71`
- Modify: `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs:200-219`

**Interfaces:**
- Produces on `BoloPatrolPlanner`:
  - `public const float MaxPredictionWindowSeconds = 14.0f;`
  - `public const float CarLeadSpeedFactor = 0.75f;`
  - `public const float MinCarLeadSpeedMps = 12.0f;`
  - `public const float MaxCarLeadSpeedMps = 28.0f;`
  - `public const float MaxCarLeadMeters = 160.0f;`
  - `public const float FootLeadSpeedFactor = 0.85f;`
  - `public const float MinFootLeadSpeedMps = 2.4f;`
  - `public const float MaxFootLeadSpeedMps = 6.0f;`
  - `public const float MaxFootLeadMeters = 45.0f;`
  - `public static PatrolWaypoint ComputePredictedEvasionAnchor(float lastSeenX, float lastSeenY, float lastSeenZ, float dirX, float dirY, float speedMps, bool inVehicle, float elapsedSeconds)`
  - `public static PatrolWaypoint ComputeEvasionSearchWaypoint(float lastSeenX, float lastSeenY, float lastSeenZ, float dirX, float dirY, float speedMps, bool inVehicle, float elapsedSeconds, int waypointIndex)`

- [ ] **Step 1: Write the failing tests in `tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs`**

Add two `[Fact]` methods to `WitnessAndBoloTests`:

```csharp
        [Fact]
        public void BoloPatrolPlanner_ComputePredictedEvasionAnchor_ProjectsAndClampsCorrectly()
        {
            // Car heading east (unnormalized dir 3,0) at 20 m/s for 4s: effective=15 m/s -> 60m east
            PatrolWaypoint carAnchor = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                100f, 200f, 30f, dirX: 3f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f);
            Assert.InRange(carAnchor.X, 159.5f, 160.5f);
            Assert.InRange(carAnchor.Y, 199.9f, 200.1f);
            Assert.Equal(30f, carAnchor.Z);

            // Clamps elapsedSeconds < 0 to 0, and > 14s / max lead to MaxCarLeadMeters (160m)
            PatrolWaypoint negAnchor = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                100f, 200f, 30f, dirX: 1f, dirY: 0f, speedMps: 30f, inVehicle: true, elapsedSeconds: -5f);
            Assert.InRange(negAnchor.X, 99.9f, 100.1f);

            PatrolWaypoint maxCar = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                100f, 200f, 30f, dirX: 1f, dirY: 0f, speedMps: 40f, inVehicle: true, elapsedSeconds: 30f);
            Assert.InRange(maxCar.X, 259.5f, 260.5f);

            // Foot clamps max lead to MaxFootLeadMeters (45m)
            PatrolWaypoint maxFoot = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                0f, 0f, 10f, dirX: 0f, dirY: 1f, speedMps: 8f, inVehicle: false, elapsedSeconds: 20f);
            Assert.InRange(maxFoot.Y, 44.5f, 45.5f);

            // Stationary (0,0) returns lastSeen without NaN
            PatrolWaypoint still = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                10f, 20f, 30f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: false, elapsedSeconds: 5f);
            Assert.Equal(10f, still.X);
            Assert.Equal(20f, still.Y);
        }

        [Fact]
        public void BoloPatrolPlanner_ComputeEvasionSearchWaypoint_FansForwardOrSpiralsWhenStationary()
        {
            // Directed: wp0 equals anchor; wp1..wp4 spread forward and symmetrically left/right
            PatrolWaypoint anchor = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f);
            PatrolWaypoint wp0 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 0);
            Assert.Equal(anchor.X, wp0.X);
            Assert.Equal(anchor.Y, wp0.Y);

            PatrolWaypoint wp2 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 2); // +35 deg
            PatrolWaypoint wp3 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 3); // -35 deg
            Assert.True(wp2.X > anchor.X);
            Assert.InRange(wp2.Y + wp3.Y, -0.1f, 0.1f);

            // Cycle 1 (wp 9) has wider spread than cycle 0 (wp 1)
            PatrolWaypoint wp1 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 1);
            PatrolWaypoint wp9 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 9);
            Assert.True(Distance2D(anchor.X, anchor.Y, wp9.X, wp9.Y) > Distance2D(anchor.X, anchor.Y, wp1.X, wp1.Y));

            // Stationary: spiral starts at inner ring (~18m car / ~10m foot) and expands on ring 1 (~35m / ~22m)
            PatrolWaypoint carRing0 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: true, elapsedSeconds: 5f, waypointIndex: 0);
            PatrolWaypoint carRing1 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: true, elapsedSeconds: 5f, waypointIndex: 6);
            Assert.InRange(Distance2D(0f, 0f, carRing0.X, carRing0.Y), 17.5f, 18.5f);
            Assert.InRange(Distance2D(0f, 0f, carRing1.X, carRing1.Y), 34.5f, 35.5f);

            PatrolWaypoint footRing0 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: false, elapsedSeconds: 5f, waypointIndex: 0);
            Assert.InRange(Distance2D(0f, 0f, footRing0.X, footRing0.Y), 9.5f, 10.5f);
        }
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --filter FullyQualifiedName~ComputePredictedEvasionAnchor`
Expected: FAIL with compile error (`ComputePredictedEvasionAnchor` not defined).

- [ ] **Step 3: Implement `ComputePredictedEvasionAnchor` and `ComputeEvasionSearchWaypoint` in `src/EvoV/AI/BoloPatrolPlanner.cs`**

1. Add the spec constants (`MaxPredictionWindowSeconds`, `CarLead*`, `FootLead*`), fan angle offsets (`{ 0f, 35f, -35f, 70f, -70f, 115f, -115f, 180f }` in degrees), and stationary radii (`{ 18f, 35f, 55f }` for car, `{ 10f, 22f, 36f }` for foot).
2. Add a private `TryNormalizeDirection(float dx, float dy, out float nx, out float ny)` helper (requires length `> 0.5f` per spec).
3. Implement `ComputePredictedEvasionAnchor(...)` clamping `elapsedSeconds` to `[0, MaxPredictionWindowSeconds]` and `effectiveSpeed` to `[Min*, Max*]`, capping lead at `MaxCarLeadMeters` / `MaxFootLeadMeters`.
4. Implement `ComputeEvasionSearchWaypoint(...)`:
   - Normalize `waypointIndex = Math.Max(0, waypointIndex)`.
   - Directed branch: `wp 0` returns `anchor`; `wp >= 1` uses `cycle = (wp - 1) / 8`, `fanIndex = (wp - 1) % 8`, base spread `32f + cycle * 20f` (capped at `90f`) for car or `16f + cycle * 10f` (capped at `45f`) for foot, rotating `(nx, ny)` by the fan angle offset around `anchor`.
   - Stationary branch: 6 points per ring (`ring = Math.Min(2, wp / 6)`, `slot = wp % 6`), angle `(slot * 60° + ring * 30°)` in radians at `StationaryCarSweepRadii[ring]` / `StationaryFootSweepRadii[ring]`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore --filter FullyQualifiedName~WitnessAndBoloTests`
Expected: PASS (all `WitnessAndBoloTests` pass).

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/BoloPatrolPlanner.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.Planner.cs
git commit -m "feat(ai): add predicted evasion corridor and spiral sweep planner

Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 3: Integrasi Koridor Prediksi, Re-Akuisisi `LastSeen`, dan `Searching` Sweep di `NpcBrainModule`

**Files:**
- Modify: `src/EvoV/AI/NpcBrainModule.cs:50-65,146-152,299-332,480-486`
- Modify: `src/EvoV/AI/NpcBrainModule.Pursuit.cs:41-55,239-315`
- Modify: `src/EvoV/AI/NpcBrainModule.Evasion.cs:34-155`

**Interfaces:**
- Consumes from Task 1: `CrimeWitnessAndBoloEngine.LastSeenDirX/Y`, `LastSeenSpeedMps`, `LastSeenInVehicle`, `LastSeenUpdatedMs`, `Update(..., playerInVehicle, fallbackDirX, fallbackDirY)`.
- Consumes from Task 2: `BoloPatrolPlanner.ComputeEvasionSearchWaypoint(...)`.

- [ ] **Step 1: Update `src/EvoV/AI/NpcBrainModule.cs` for `fallbackDir`, `starsGreyed` LOS re-acquisition, and evasion constants/state**

1. Add constants: `EvasionCarSearchSpeed = 26f`, `EvasionFootSearchSpeed = 2.6f`, `SearchingFootSweepSpeed = 2.2f`, `EvasionLastSeenResetMeters = 5.0f`.
2. Add fields: `private float _evasionOriginLastSeenX;`, `private float _evasionOriginLastSeenY;` and clear them in `ResetRuntimeState()`.
3. In `RunNpcTick`:
   - Compute `bool playerInVehicle = playerPed.IsInVehicle();`
   - Read `Vector3 fallbackFwd = playerInVehicle && playerPed.CurrentVehicle != null && playerPed.CurrentVehicle.Exists() ? playerPed.CurrentVehicle.ForwardVector : playerPed.ForwardVector;`
   - When `_crimeEngine.CurrentBoloPhase == BoloPhase.HotPursuit && vanillaWanted > 0 && starsGreyed && _patrolCarUnit != null`: check `HasPatrolUnitClearSightToPlayer(_patrolCarUnit, playerPed, playerPos)` (checks `DriverHandle` and `PassengerHandle` within `CopSeeingRangeMeters = 60f` via `HasPedClearSightToPlayer`). If true, set `policeSeePlayer = true` and `wantedCentre = playerPos`.
   - Pass `playerInVehicle: playerInVehicle, fallbackDirX: fallbackFwd.X, fallbackDirY: fallbackFwd.Y` to `_crimeEngine.Update(...)`.

- [ ] **Step 2: Refactor shared foot waypoint dispatch & `Searching` sweep in `src/EvoV/AI/NpcBrainModule.Pursuit.cs`**

1. Clear `_evasionOriginLastSeenX = 0f` and `_evasionOriginLastSeenY = 0f` in the `else` (`livePursuit`) branch at lines 48-55 so stale origin coordinates don't linger across chases.
2. Extract `private static void DispatchResolvedFootWaypoint(long nowMs, int handle, Ped copPed, PatrolUnitTracker tracker, PatrolWaypoint nextWp, float moveSpeed)` containing the shared `TryGetSafeCoordForPed` / `TryGetClosestVehicleNode` + `tracker` update + `EvoVNatives.TaskFollowNavMeshToCoord` logic, and have `AdvanceAndDispatchFootWaypoint` call it (eliminating duplication for evasion & searching sweeps).
3. Add `private void AdvanceAndDispatchEvasionFootWaypoint(long nowMs, int handle, Ped copPed, PatrolUnitTracker tracker, float anchorX, float anchorY, float anchorZ, float moveSpeed)` that checks `BoloPatrolPlanner.ShouldAdvanceWaypoint`, increments `tracker.WaypointIndex`, computes `BoloPatrolPlanner.ComputeEvasionSearchWaypoint(anchorX, anchorY, anchorZ, _crimeEngine.LastSeenDirX, _crimeEngine.LastSeenDirY, _crimeEngine.LastSeenSpeedMps, _crimeEngine.LastSeenInVehicle, Math.Max(0f, (nowMs - _crimeEngine.LastSeenUpdatedMs) / 1000f), tracker.WaypointIndex * 2 + tracker.UnitIndex)`, and delegates to `DispatchResolvedFootWaypoint`.
4. In `UpdatePatrolFootSweep(long nowMs)`: when `_crimeEngine.CurrentBoloPhase == BoloPhase.Searching`, call `AdvanceAndDispatchEvasionFootWaypoint(..., _crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ, SearchingFootSweepSpeed)`; otherwise (`Investigating`), keep calling `AdvanceAndDispatchFootWaypoint(..., 1.65f)`.

- [ ] **Step 3: Update `DispatchCarEvasionSearch` and `DispatchFootEvasionSearch` in `src/EvoV/AI/NpcBrainModule.Evasion.cs`**

1. Add helper `private bool HasLastSeenShifted(Vector3 frozenLastSeen)` checking distance squared between `frozenLastSeen` and `(_evasionOriginLastSeenX, _evasionOriginLastSeenY)` exceeds `EvasionLastSeenResetMeters * EvasionLastSeenResetMeters`.
2. In `DispatchCarEvasionSearch(long nowMs, PatrolCarUnit unit, Vehicle car, Ped playerPed, Vector3 frozenLastSeen)` (perbarui juga call site di `NpcBrainModule.Pursuit.cs:111` untuk meneruskan `playerPed`):
   - If `!_pursuitEvasionSearchActive || HasLastSeenShifted(frozenLastSeen)`: reset `_pursuitEvasionSearchActive = true`, `_evasionCarWaypointIndex = 0`, `_evasionCarLastDispatchedMs = 0`, record `_evasionOriginLastSeenX/Y = frozenLastSeen.X/Y`, and `ClearPedTasks(unit.DriverHandle)`.
   - If `HasPatrolUnitClearSightToPlayer(unit, playerPed, playerPed.Position)`: drive directly toward `frozenLastSeen` via `EvoVNatives.TaskVehicleDriveToCoordLongrange(..., PatrolCarPursuitSpeed, PatrolCarDrivingStyle, PatrolCarParkRadius)`, update `_evasionCarTargetX/Y` and `_evasionCarLastDispatchedMs = nowMs`, and `return`.
   - Otherwise, when `ShouldAdvanceWaypoint` triggers: compute `PatrolWaypoint next = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(frozenLastSeen.X, frozenLastSeen.Y, frozenLastSeen.Z, _crimeEngine.LastSeenDirX, _crimeEngine.LastSeenDirY, _crimeEngine.LastSeenSpeedMps, _crimeEngine.LastSeenInVehicle, Math.Max(0f, (nowMs - _crimeEngine.LastSeenUpdatedMs) / 1000f), _evasionCarWaypointIndex)`, increment `_evasionCarWaypointIndex++` (tanpa `% 8` agar radius sapuan melebar antar-siklus), snap via `TryGetClosestVehicleNode`, and call `TaskVehicleDriveToCoordLongrange(..., EvasionCarSearchSpeed, ...)`.
3. In `DispatchFootEvasionSearch`:
   - If `!_pursuitEvasionSearchActive || HasLastSeenShifted(frozenLastSeen)`: reset `_pursuitEvasionSearchActive = true`, `_evasionOriginLastSeenX/Y = frozenLastSeen.X/Y`, re-seed `_patrolUnitTrackers`, and clear tasks for cops without LOS.
   - Replace `AdvanceAndDispatchFootWaypoint(..., 1.85f)` with `AdvanceAndDispatchEvasionFootWaypoint(..., frozenLastSeen.X, frozenLastSeen.Y, frozenLastSeen.Z, EvasionFootSearchSpeed)`.

- [ ] **Step 4: Build `EvoV.csproj` and run full `EvoV.Tests`**

Run:
1. `dotnet build src/EvoV/EvoV.csproj --no-restore` -> Expected: `0 errors, 0 warnings`.
2. `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore` -> Expected: all tests pass, `0 failed`.

- [ ] **Step 5: Commit**

```bash
git add src/EvoV/AI/NpcBrainModule.cs src/EvoV/AI/NpcBrainModule.Pursuit.cs src/EvoV/AI/NpcBrainModule.Evasion.cs
git commit -m "feat(ai): wire LastSeen escape prediction and re-acquisition into NpcBrainModule

Co-authored-by: Gemini <gemini@google.com>"
```

---

## Verification Checklist (Post-Implementation)

1. `dotnet build src/EvoV/EvoV.csproj --no-restore` — 0 errors, 0 warnings.
2. `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore` — seluruh unit test lulus tanpa regresi.
3. Uji in-game manual (GTA V Enhanced):
   - Picu `HotPursuit` dalam kendaraan, melaju lurus lalu putus pandangan di tikungan (`starsGreyed == true`): mobil polisi menyisir maju searah jalan pelarian terakhir dengan cepat (`26f`), bukan berputar di titik lama.
   - Muncul sebentar di depan mobil/polisi saat bintang masih abu-abu: polisi langsung menyegarkan `LastSeen` dan mengejar ke titik baru.
   - Diam di balik tembok sebelum putus pandangan: polisi menyisir spiral rapat dari dekat (`18 m` mobil / `10 m` jalan kaki) sebelum melebar.
