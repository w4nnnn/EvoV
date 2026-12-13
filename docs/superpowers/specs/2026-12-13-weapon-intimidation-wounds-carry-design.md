# Weapon Intimidation, Wounds & Carry — Design

**Date:** 2026-12-13
**Status:** Implemented — Phase 1–3 shipped; Phase 2 uses the binary wounded model (see Phase 2)
**Scope:** 3 fase berurutan (intimidasi senjata otomatis, luka tembak, mengangkat tubuh)
**Touches:** `src/EvoV/AI/NpcThreatEvaluator.cs`, `src/EvoV/AI/NpcBrainModule*.cs`, `src/EvoV/AI/NpcBehaviorModels.cs`, `src/EvoV/GameBridge/EvoVNatives.PedTasks.cs`, `src/EvoV/Core/EvoVConfig.cs`, `src/EvoV/Persistence/ConfigStore.cs`, `tests/EvoV.Tests/AI/NpcThreatEvaluatorTests.cs`

## Tujuan

Membuat NPC bereaksi otomatis saat pemain membidik mereka dengan senjata, lalu
menutup dua celah imersi setelahnya: NPC yang tertembak terlihat terluka
(Phase 2), dan pemain bisa mengangkat/evakuasi tubuh NPC (Phase 3).

Phase 1 menggantikan keypress `[E] Intimidate Witness`: selama pemain free-aim
ke NPC, NPC menilai ancaman senjata dan langsung menyerah, kabur, atau melawan.
Tidak ada prompt teks dan tidak ada tombol untuk intimidasi.

## Non-Goals

- Tidak mengubah penomoran `NpcBehaviorState` yang sudah ada.
- Tidak menyentuh alur DPO, BOLO, patroli, atau extortion uang tunai (cash-drop).
- Tidak menambah native yang tidak terverifikasi di `natives_gen9.json`.
- Phase 1 tidak menambah damage, ragdoll, atau animasi baru.

## Dampak Priority Ladder

Ladder tetap: `Idle=0 < PoliceInvestigating=1 < Fleeing=2 < Combat=3 <
ReportingCrime=4 < Surrendered=5`. `NpcRegistry.RequestStateTransition`
menolak transisi turun kecuali `forceOverride`.

- Phase 1 memakai `forceOverride: false`, jadi bidikan tidak pernah menurunkan
  status yang lebih tinggi (mis. NPC yang sedang `ReportingCrime` tidak
  dipaksa menyerah).
- `Surrendered` adalah level tertinggi; serah diri otomatis menang atas
  `Combat`/`Fleeing` yang sedang berjalan.
- Witness yang menyerah karena senjata langsung dianggap `IsSilencedWitness`
  dan `PendingPostSurrenderReport=false`, mempertahankan semantik
  `WitnessIntimidateGraceUntilMs` (grace 1200 ms).

## Perilaku Pemain (Phase 1)

1. Pemain menahan free-aim pada NPC dalam radius `ThreatRadiusMeters` (default 15 m).
2. NPC harus hidup, di luar kendaraan, dan punya LOS bersih ke pemain.
3. Setelah dwell `ThreatAimDwellMs` (default 400 ms), NPC bereaksi sesuai
   matriks. Evaluasi ulang dibatasi 1000 ms agar tidak berkedip.
4. Reaksi dipetakan ke state: `Surrender → Surrendered`, `Flee → Fleeing`,
   `Combat → Combat`.
5. Membidik warga sipil tanpa senjata (grup `Unarmed`) tidak memicu apa pun.

### Matriks Keputusan

| Ancaman | Low | Mid | High | HostileGang |
|---|---|---|---|---|
| Unarmed | Ignore | Ignore | Ignore | Ignore |
| Melee | Flee | Flee | Flee | Combat ≤ 4 m, else Flee |
| Pistol | Flee ≤ 5 m, Surrender > 5 m | sama | Combat ≤ 6 m, else Surrender | Combat ≤ 6 m, else Surrender |
| Submachine | Surrender | Surrender | Combat ≤ 8 m, else Surrender | Combat ≤ 8 m, else Surrender |
| LongGun | Surrender | Surrender | Surrender | Combat |

Aturan tambahan: NPC wounded tidak pernah `Combat`; hasil `Combat` berubah
menjadi `Surrender`. Cop hanya `Combat` untuk Submachine+ dalam 10 m, selain
itu `Ignore` (modul polisi tetap pemilik perilaku cop).

## Tabel Native

| Native | Hash | Dipakai |
|---|---|---|
| `IS_PLAYER_FREE_AIMING` | `0x2E397FD2ECD37C87` | cek free-aim tiap tick |
| `GET_ENTITY_PLAYER_IS_FREE_AIMING_AT` | `0x2975C866E6713290` | ambil entity yang dibidik |
| `HAS_ENTITY_CLEAR_LOS_TO_ENTITY` | `0xFCDFF7B72D23A1AC` | validasi LOS (baru Phase 1) |
| `TASK_HANDS_UP` | `0xF2EAB31979A7F910` | animasi menyerah (sudah ada) |
| `TASK_REACT_AND_FLEE_PED` | `0x72C896464915D1B1` | kabur (sudah ada) |
| `TASK_COMBAT_PED` | `0xF166E48407BAC484` | melawan (sudah ada) |

Semua hash di atas diverifikasi di `context/gta5-nativedb-data/natives_gen9.json`
sebelum dipakai.

## Phase 2 — Wounds (implemented: binary wounded model)

Tujuan: NPC yang terkena luka anggota badan atau turun ke health floor menampilkan
status wounded yang konsisten (limp, knockdown singkat, gerak lambat) tanpa
menulis damage tambahan ke ped.

Model yang dikirim (bukan empat level `WoundLevel`):

- Status biner `IsWounded` disimpan di `NpcTrackedState`, bukan slot prioritas
  `NpcBehaviorState` (angka enum tidak berubah).
- `NpcWoundEvaluator.ShouldBecomeWounded` menyalakan wounded bila health fraction
  `<= WoundedHealthFraction` (default 0.1) **atau** bone damage terakhir adalah
  bone lengan/kaki. Cop dikecualikan; police module tetap pemilik perilaku cop.
- **Health-floor semantics.** Penulisan health saat masuk wounded adalah
  `Math.Min(maxHealth, Math.Max(ped.Health, pinHealth))`, dengan
  `pinHealth = max(floor, 25)`: ped sehat tidak pernah diturunkan, ped sekarat
  tetap naik ke minimal 25 HP supaya sempat masuk status wounded.
  `ClampWoundedHealth` (per-pass) tidak pernah menurunkan health di atas floor
  dan tidak pernah mengembalikan `<= 0.5`. Setiap tick wounded, clamp yang sama
  mencegah bleeding menembus floor.
- **Critical-hit trade-off.** Selama wounded, `SET_PED_SUFFERS_CRITICAL_HITS(false)`
  dipakai; ped tidak bisa menerima headshot-critical sampai teardown
  mengembalikan flag. Ini disengaja agar ped bertahan di window wounded.
- **`SET_PED_DIES_WHEN_INJURED` belt-and-braces.** SHVDN docs menyebut native ini
  praktis no-op di build saat ini; survival dijamin oleh pin 25 HP di atas, dan
  flag tetap dipasang/mati-kan sebagai lapisan cadangan.
- Wounded karena limb tetap wounded selama bone limb terakhir masih tercatat;
  wounded karena health floor pulih saat health naik di atas floor. Keduanya
  di-teardown penuh ketika ped keluar registry, modul reset, atau sandbox exit.
- `NpcMaxHealthMultiplier` (default 2.0) diterapkan sekali per ped non-cop;
  base max disimpan sebelum penulisan pertama dan health saat ini diskalakan
  proporsional, bukan di-reset ke full.
- Wounded tidak pernah memilih `Combat`; mereka memakai `Fleeing` lambat
  (`SET_PED_MOVE_RATE_OVERRIDE` 0.9) dan `Surrendered` saat dibidik. Surrender
  mengunci status selama `WoundedSurrenderLockSeconds` (default 20 s) dan
  me-refresh lock selama pemain tetap membidik.
- `GetPedLastDamageBone` dibaca pada pass wounded ber-cadence `ScanIntervalMs`;
  `OutputArgument` di-cache, tidak dialokasikan per ped per frame.
- Teardown mengembalikan movement clipset, move-rate, blocking events,
  critical-hits flag, max health, dan flag wounded/lock.

Tidak ada `WoundLevel` empat tingkat dan tidak ada damage per-bone: Gen9 tidak
menyediakan native damage per-bone. Perbedaan dari draft awal ini dicatat di
ledger sebagai deviasi yang disengaja. `HasBeenExtorted` bukan lagi latch
permanen untuk mengabaikan senjata; dipakai `ThreatSilencedUntilMs` yang
time-windowed dan expired otomatis.

## Phase 3 — Carry (implemented)

Tujuan: pemain dapat mengangkat tubuh NPC yang pingsan/mati dan memindahkannya
pendek.

Pendekatan yang disetujui: simulasikan carry dengan `TASK_ENTER_VEHICLE` tidak
dipakai; gunakan kombinasi attach/ragdoll dan task jalan pemain. Tubuh
di-detach saat pemain melepas. Tidak ada kursi bagasi khusus.

### Phase 3 Implementation Notes

- **Pose selection.** Living, surrendered or wounded NPCs use the `Shoulder`
  pose; dead NPCs use `Drag`. Contradictory liveness flags fall back to
  `None` (no carry). Pure logic lives in `NpcCarryEvaluator`.
- **Attach offsets (shoulder).** The carried body is attached to the carrier
  root/pelvis bone (`boneIndex 0`) with position `(0.27, 0.15, 0.63)` and
  rotation `(0.5, 0.5, 180)`. These are the tuned shoulder-carry values.
- **Attach offsets (drag).** The body is attached to `SKEL_Pelvis`
  (bone tag `11816`) with the derived offset `(0.0, 0.45, -0.55)` and rotation
  `(0.0, 0.0, 0.0)`. There is no reference clip for this combination, so the
  drag offset is documented as untuned and should be adjusted in-game.
- **Animation dictionaries.** Shoulder: carrier `missfinale_c2mcs_1` /
  `fin_c2_mcs_1_camman`, carried `nm` / `firemans_carry`. Drag: carrier and
  carried both `combat@drag_ped@` (`injured_drag_plyr` / `injured_drag_ped`).
  Each dictionary is checked with `DOES_ANIM_DICT_EXIST`; if missing or not yet
  streamed, the module runs attach-only (no animation) and logs the missing
  dictionary once. No crash path depends on animation content.
- **Kinematic attach only.** Bodies are attached kinematically with collision
  disabled and ragdoll off; the carrier does not receive a physics impulse and
  the body does not collide with the world while carried.
- **Known caveats.** Camera clipping through the carried body is possible in
  tight spaces; there is no trunk/vehicle seat integration in this phase (no
  trunk seat exists, so it stays future work); per-tick reattach only reacts to
  detached entities, not to mid-clip animation cancellation.

## Risiko & Batasan Keras

1. **Tidak ada native damage per-bone.** Tidak ada API yang menulis damage ke
   tulang tertentu di Gen9. Phase 2 hanya membaca kondisi dan memvisualkan
   status, tidak mengubah hitbox.
2. **Tidak ada native carry.** Tidak ada native "pick up body". Phase 3 harus
   mensimulasikan dengan attach/ragdoll dan berisiko clipping; perlu fallback
   bila attach gagal.
3. **Tidak ada kursi bagasi/trunk.** Kendaraan tidak punya seat trunk yang bisa
   dipakai task masuk. Phase 3 tidak boleh mengandalkan kursi bagasi; bila
   pemain memasukkan tubuh ke kendaraan, gunakan kursi penumpang biasa atau
   tolak aksi.

Risiko lain: spam bidik dapat membuat NPC berkedip status. Mitigasi: dwell 400
ms + cooldown evaluasi 1000 ms + `forceOverride:false`.

## Kriteria Penerimaan

### Phase 1

- `NpcThreatEvaluator.Classify` memetakan seluruh `WeaponGroup` sesuai tabel.
- `Decide` cocok dengan matriks, termasuk batas jarak (`≤` vs `>`), aturan
  wounded, dan aturan cop.
- Prompt `[E] Intimidate Witness` dan keypress witness hilang; tidak ada
  regresi pada cash-drop setelah surrender.
- `EnableWeaponIntimidation=false` mematikan seluruh jalur.
- `dotnet build` 0 error/0 warning; seluruh test lama + test baru lulus.
- Verifikasi in-game: bidik warga sipil dengan pistol dari >5 m → menyerah;
  bidik gang hostile dari dekat → melawan; bidik cop dengan pistol → abaikan.

### Phase 2

- Model wounded biner dari `IsWounded` (health floor + limb bone), bukan
  `WoundLevel` empat tingkat; tidak ada damage per-bone.
- Entry wounded tidak pernah mengurangi health; hanya clamp ke floor bila di
  bawahnya, dan clamp per tick mencegah bleeding menembus floor.
- NPC wounded tidak pernah `Combat`; cop wounded tetap di police handling.
- Tidak ada inferensi health-ratio kedua di threat path; `IsWounded` adalah
  satu-satunya sumber kebenaran.
- Teardown penuh pada prune/reset/sandbox exit; scaling health proporsional dan
  idempoten.
- Test unit untuk matriks wounded, clamp, skala health, window suppression,
  cop exclusion, dan default config legacy.

### Phase 3

- Tubuh bisa diangkat, dibawa, dan dilepas tanpa crash; fallback bila attach
  gagal.
- Tidak ada penggunaan kursi bagasi atau native carry yang tidak ada.
- Test unit untuk aturan "boleh diangkat" (mati/pingsan, bukan cop aktif).

## Testing

Phase 1: `dotnet test tests/EvoV.Tests/EvoV.Tests.csproj` dan
`dotnet build src/EvoV/EvoV.csproj`. Perilaku modul/native diverifikasi manual
in-game karena test project hanya mengompilasi file C# murni.
