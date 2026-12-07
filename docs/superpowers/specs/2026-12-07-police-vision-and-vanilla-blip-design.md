# Police Vision x3 & Vanilla Cop Blip — Design

## Intent
Polisi terasa buta dari jauh dan ikon polisi di map salah (ikon gedung, bukan
polisi). Perluas jangkauan deteksi polisi 3x dan pakai sprite polisi vanilla.

## Goals
- Deteksi polisi (`GeneralBoloLosMeters`) 50 m → 150 m (3x).
- Radius scan ped (`NpcScanRadiusMeters`) 70 m → 210 m agar polisi di >70 m ikut terdeteksi.
- Fast-escalation (`FastEscalationDistanceMeters`) 65 m → 195 m (tetap lebih lebar).
- Cop blip di map pakai sprite `3` (`PoliceOfficer`) seperti vanilla, bukan `60` (`PoliceStation`).

## Non-goals
- Tidak mengubah jarak saksi (`MaxWitnessSightMeters` = 32 m) atau gunfire audible (18 m).
- Tidak mengubah formula `EvaluateAppearanceMatch` atau waktu konfirmasi LOS.
- Tidak menyentuh blip radius area bolo atau blip DPO.

## Changes
1. `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`: `GeneralBoloLosMeters` 50f → 150f.
2. `src/EvoV/AI/CrimeWitnessAndBoloEngine.Matching.cs`: `FastEscalationDistanceMeters` 65f → 195f.
3. `src/EvoV/AI/NpcBrainModule.cs`: `NpcScanRadiusMeters` 70f → 210f.
4. `src/EvoV/AI/NpcBrainModule.Blips.cs`: `SetBlipSprite(copBlip, 60)` → `... , 3)`.

## Test updates (kontrak lama digeser)
- `WitnessAndBoloTests.Match.cs` `EvaluateAppearanceMatch_FastEscalation_WidensDistanceAndThreshold`:
  48 m → 140 m (normal accept), 55 m → 170 m (normal reject, fast accept).
- `WitnessAndBoloTests.Dpo.cs` `NpcReport_MatchingDpo_SetsFastEscalation_AndWidensCopRecognition`:
  cop 55 m → 170 m (+ komentar).

## Approaches
- Ubah konstanta + satu sprite (dipilih). Tidak ada logika baru.
- Alternatif: radius terpisah per fase — tidak diminta.

## Testing
`dotnet build src/EvoV/EvoV.csproj --no-restore` dan
`dotnet test tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`.
