# Bolo Duration & Blip Radius Increase — Design

## Intent
Bolo search terasa terlalu pendek dan area pencarian terlalu sempit. Naikkan
kedua fase bolo dan luaskan blip area 2x agar pengejaran/pencarian lebih
terasa dan lebih adil untuk pemain.

## Goals
- Investigating: 45 s → 90 s (2x).
- Searching: 25 s → 50 s (2x).
- Blu radius blip area bolo (Investigating + Searching): 60 m → 120 m (radius 2x, luas 4x).

## Non-goals
- Tidak mengubah mecah hot-pursuit, DPO patrol duration (300 s), atau radius blip DPO.
- Tidak mengubah fase/parameter lain.

## Changes
1. `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`
   - `InvestigationDurationMs` 45000 → 90000
   - `InvestigationDurationSeconds` 45.0f → 90.0f
   - `SearchingDurationMs` 25000 → 50000
   - `SearchingDurationSeconds` 25.0f → 50.0f
2. `src/EvoV/AI/NpcBrainModule.cs`
   - `InvestigationRadiusMeters` 60f → 120f (satu-satunya pemakai: blip area di `NpcBrainModule.Blips.cs`).
3. Tests yang mengunci nilai lama (harus disesuaikan dengan kontrak baru):
   - `WitnessAndBoloTests.Match.cs` — `InvestigationRemainingSeconds` 44.9–45.0 → 89.9–90.0; checkpoint "35 s left" → "80 s left"; timeout `63100` → `107200` (start 17100 + 90000 + slack).
   - `WitnessAndBoloTests.Dpo.cs` & `WitnessAndBoloTests.PursuitPrediction.cs` — checkpoint `31000`/`32000`/`30000`/`26000` digeser ke ≥ 50 s setelah Searching dimulai (mis. Searching mulai t=5000 → expire di 56000, aksi lanjutan di 57000).
   - `Searching_Timeout_ActivatesDpo_AndClearsUnits` — `5000 + 26000` → `5000 + 51000`.

## Approaches
- **Ubah konstanta saja** (dipilih): semua perilaku membaca konstanta, jadi tidak ada logika baru; hanya test checkpoint yang digeser.
- Alternatif: tambah konfigurasi runtime. Ditolak — tidak diminta, menambah permukaan.

## Testing
`dotnet build src/EvoV/EvoV.csproj --no-restore` (0 error/warning) dan
`dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore` (semua lulus).
