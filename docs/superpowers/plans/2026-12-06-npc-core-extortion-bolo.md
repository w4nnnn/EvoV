# Centralized NPC Core, Dynamic Extortion & Witness/BOLO Search Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implement a single centralized `NpcRegistry` state machine driving dynamic socio-tiered NPC extortion (`Flee`/`Retaliate`/`Surrender`), witness crime reporting (`7.0 s` grace window), GTA 6-style police BOLO description/vehicle search (`45.0 s` LKP investigation + `<= 10.0 m` close-range fallback), and the Creator `Mask (Comp 1)` slot on branch `feat/npc-core-ai`.

**Architecture:** `NpcBrainModule` executes a single throttled `World.GetNearbyPeds(playerPed, 45f)` scan every `200 ms` (while reading `[E]` context input at tick rate), feeding three pure-C# modules linked into `EvoV.Tests` (`NpcRegistry`, `NpcExtortionEvaluator`, `CrimeWitnessAndBoloEngine`). Wanted-level suppression, blip preservation, and dropped-cash crediting coordinate through narrow interfaces/callbacks on `StoryIsolationModule` and `PedCashPickupModule` so vanilla police never hijack pre-report or BOLO stealth phases.

**Tech Stack:** C# `.NET Framework 4.8` (`net48/x64`), SHVDNE `v1.1.0.6`, LemonUI `v2.2`, GTA V Enhanced Gen9 verified natives (`natives_gen9.json`), xUnit on `.NET 10.0` (`tests/EvoV.Tests`).

**Spec:** `/home/w4nn/Projects/EvoV/docs/superpowers/specs/2026-12-06-npc-core-extortion-bolo-design.md`

## Global Constraints
- Runtime target is GTA V Enhanced (Gen9) Single-Player only (`net48/x64`, SHVDNE `v1.1.0.6`); never use unverified Legacy offsets/natives or GTA Online features.
- Target hardware (GTX 1650 4GB / i3-12100F): single `World.GetNearbyPeds` scan at `200 ms` (`45 m` radius, prune `> 65 m`), max `2` EvoV-spawned patrol cops during BOLO investigation, and zero per-frame allocations in `SurvivalHud`.
- All `ScaledText` HUD strings use ASCII-only characters compatible with `ChaletLondon`/`ChaletComprimeCologne` (never Unicode arrows or symbols that render as `[]`).
- `StoryIsolationModule` must gate `SetMaxWantedLevel` via the shared wanted policy callback and exempt EvoV witness/BOLO blip handles in `HideStoryBlips()`.
- Ped extortion must set `HasBeenExtorted = true` and `SET_PED_MONEY(ped, 0)` while registering the external cash drop in `PedCashPickupModule` so killing a previously extorted ped cannot double-farm cash.
- When `EvoVConfig.EnableWanted == false`, witnesses still complete the `7.0 s` panic/call sequence, but report completion creates neither BOLO state nor police wanted level.
- Git commits follow Conventional Commits and must include `Co-authored-by: Gemini <gemini@google.com>`.

## Review Focus
- **Double-extortion & post-extortion kill cash farm:** Extorting a surrendered ped drops tiered cash once, sets `Ped.Money = 0`, and killing that ped afterward yields `$0` extra drop.
- **Close-range recognition in swapped vehicle (`<= 10.0 m`):** Switching to a different vehicle after a vehicle crime evades BOLO beyond `10.0 m`, but within `<= 10.0 m` clear LOS with unchanged clothes (`< 2` changes and no mask change) triggers `Positive ID`.
- **Mask bypass priority in `BoloMatcher`:** Removing/swapping a recorded mask (`MaskDrawable > 0`) evades BOLO on foot (`Matches = false`), except when still inside the exact reported BOLO vehicle (plate/model exposes suspect).
- **Creator `Edit Appearance` pause & resume mid-BOLO:** Entering `CharacterCreatorMenu` pauses the `45.0 s` BOLO timer (zero timer drain inside Mugshot room) and resuming outside applies the newly saved clothing/mask against the active BOLO without breaking `Investigating`.
- **Creator `Mask (Comp 1)` persistence & `EnableWanted == false` witness completion:** `Mask` selection in `Outfit` tab survives `AppearanceDataValidator.Sanitize` and `Lepas Baju` restore; `EnableWanted == false` runs the `7.0 s` witness sequence cleanly and clears without spawning cops or wanted stars.

---

### Task 1: Expose `Mask (Comp 1)` in Creator UI & Add `PedCashPickupTracker` External Cash Drop Hook

**Files:**
- Modify: `src/EvoV/UI/CharacterCreatorMenu.cs:67-76`
- Modify: `src/EvoV/UI/CreatorStudioUi.cs:110-121`
- Modify: `src/EvoV/Survival/PedCashPickupTracker.cs`
- Modify: `src/EvoV/Survival/PedCashPickupModule.cs`
- Test: `tests/EvoV.Tests/Survival/SurvivalRulesTests.cs`
- Test: `tests/EvoV.Tests/UI/UiHelpersTests.cs`

**Interfaces:**
- Consumes: Existing `PedCashPickupTracker`, `PedCashPickupModule`, `AppearanceDataValidator.Sanitize`, `CharacterCreatorMenu`, `CreatorStudioUi`.
- Produces:
  - `public void PedCashPickupTracker.RegisterExternalCashDrop(long nowMs, float x, float y, float z, int cashValue)`
  - `public void PedCashPickupModule.RegisterExternalCashDrop(long nowMs, float x, float y, float z, int cashValue)`
  - `Mask` (`ComponentId = 1`) editable in `CharacterCreatorMenu.ClothingSlots` and `CreatorStudioUi.OutfitSlots`.

- [ ] **Step 1: Write failing tests for external cash drops and `Component 1` mask sanitization**

Add tests in `tests/EvoV.Tests/Survival/SurvivalRulesTests.cs`:
```csharp
[Fact]
public void PedCashPickupTracker_RegisterExternalCashDrop_CollectsExactTierAmountWithoutDoubleCountingPed()
{
    var tracker = new PedCashPickupTracker();
    tracker.RegisterExternalCashDrop(nowMs: 1000, x: 10f, y: 20f, z: 30f, cashValue: 215);

    uint cashModel = PedCashPickupTracker.JoaatHash("prop_cash_pile_01");
    var peds = new[] { new PedCashObservation(pedHandle: 77, currentMoney: 0, isDeadOrInjured: false, hasWeapon: false, x: 10f, y: 20f, z: 30f) };
    var props = new[] { new PickupPropObservation(propHandle: 901, modelHash: cashModel, x: 10.2f, y: 20.1f, z: 30f) };

    CashPickupTickResult matchTick = tracker.Update(1200, 15f, 20f, 30f, isPlayerAlive: true, peds, props);
    Assert.Equal(0, matchTick.CollectedCash);

    CashPickupTickResult collectTick = tracker.Update(1500, 10.3f, 20.1f, 30f, isPlayerAlive: true, peds, props);
    Assert.Equal(215, collectTick.CollectedCash);

    // Subsequent death of the already-extorted ped (currentMoney == 0) grants nothing extra.
    var deadPed = new[] { new PedCashObservation(pedHandle: 77, currentMoney: 0, isDeadOrInjured: true, hasWeapon: false, x: 10f, y: 20f, z: 30f) };
    CashPickupTickResult afterDeath = tracker.Update(1800, 10.3f, 20.1f, 30f, isPlayerAlive: true, deadPed, Array.Empty<PickupPropObservation>());
    Assert.Equal(0, afterDeath.CollectedCash);
}
```
And in `tests/EvoV.Tests/UI/UiHelpersTests.cs`, add a test verifying `AppearanceDataValidator.Sanitize` preserves `Components[1]` (`Mask`) drawable/texture values and `GetUndressUpperBodyOverrides` does not overwrite `Components[1]`.

- [ ] **Step 2: Run unit tests to verify RED**

Run: `dotnet test /home/w4nn/Projects/EvoV/tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: Compilation error `CS1061` (`RegisterExternalCashDrop` missing on `PedCashPickupTracker`).

- [ ] **Step 3: Implement `RegisterExternalCashDrop` & expose `Mask (Comp 1)` in Creator**

1. Read `PedCashPickupTracker.cs` lines 121–320 to see the exact `PendingPickup` structure/lists (`_pendingDrops` / `_pendingPickups`), then implement `RegisterExternalCashDrop(long nowMs, float x, float y, float z, int cashValue)` pushing an unmatched pending drop window (`DropSpawnWindowMs`, `cashValue > 0`) so `PedCashPickupTracker.Update` matches/collects it identically to corpse cash drops.
2. Add thread-safe/main-tick wrapper `PedCashPickupModule.RegisterExternalCashDrop(long nowMs, float x, float y, float z, int cashValue)` forwarding to `_tracker.RegisterExternalCashDrop(...)`.
3. In `CharacterCreatorMenu.cs:67-75`, insert `new ClothingSlotInfo(1, "Mask")` in `ClothingSlots` (after `"Top"`).
4. In `CreatorStudioUi.cs:110-120`, insert `(1, "Mask", false)` in `OutfitSlots` (after `(11, "Top / Jacket", false)`).

- [ ] **Step 4: Run `./tools/build.sh` to verify GREEN**

Run: `/home/w4nn/Projects/EvoV/tools/build.sh`
Expected: All `EvoV.Tests` pass and `EvoV.dll` Release build succeeds with `0 Warning(s), 0 Error(s)`.

- [ ] **Step 5: Commit Task 1**

```bash
git add src/EvoV/UI/CharacterCreatorMenu.cs src/EvoV/UI/CreatorStudioUi.cs src/EvoV/Survival/PedCashPickupTracker.cs src/EvoV/Survival/PedCashPickupModule.cs tests/EvoV.Tests/Survival/SurvivalRulesTests.cs tests/EvoV.Tests/UI/UiHelpersTests.cs
git -c user.name=w4nn -c user.email=w4nn@localhost commit -m "feat(creator,survival): expose Mask outfit slot and external cash drop hook" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 2: Centralized `NpcRegistry`, Socioeconomic Tier Classifier & Extortion Engine

**Files:**
- Create: `src/EvoV/AI/NpcBehaviorModels.cs`
- Create: `src/EvoV/AI/NpcExtortionEvaluator.cs`
- Modify: `tests/EvoV.Tests/EvoV.Tests.csproj` (add `<Compile Include="..\..\src\EvoV\AI\*.cs" Link="AI\%(Filename)%(Extension)" />`)
- Create: `tests/EvoV.Tests/AI/NpcCoreAndExtortionTests.cs`

**Interfaces:**
- Consumes: `EvoV.Core`.
- Produces:
  - `public enum NpcBehaviorState { Idle = 0, PoliceInvestigating = 1, Fleeing = 2, Combat = 3, ReportingCrime = 4, Surrendered = 5 }`
  - `public enum NpcSocioTier { Low = 0, Mid = 1, High = 2, HostileGang = 3 }`
  - `public enum ExtortionReaction { Surrender = 0, Flee = 1, Retaliate = 2 }`
  - `public sealed class NpcRegistry`:
    - `public void BeginScanFrame(long nowMs, IReadOnlyList<NpcObservation> observations, float playerX, float playerY, float playerZ)`
    - `public bool TryGetState(int pedHandle, out NpcTrackedState state)`
    - `public bool RequestStateTransition(int pedHandle, NpcBehaviorState desiredState, long nowMs, long durationMs)` (enforces priority: only transitions when `desiredState >= currentState` unless expired/forced clear)
    - `public bool NeedsTaskDispatch(int pedHandle, out NpcBehaviorState state)` / `MarkTaskDispatched(int pedHandle, long nowMs)` (edge-triggered dispatch guard)
    - `public void Reset()`
  - `public static class NpcProfileClassifier`:
    - `public static NpcSocioTier ClassifySocioTier(string zoneCode, int pedType, int pedMoney, bool isGangOrSecurity)`
  - `public static class NpcExtortionEvaluator`:
    - `public static ExtortionResolution EvaluateExtortion(NpcTrackedState target, NpcSocioTier tier, bool playerHasFirearm, bool hasNearbyAlliesOrCops, int seed)` (returns `ExtortionResolution { Reaction, DropAmount }`, deterministic from `seed`, rejecting `HasBeenExtorted` targets).

- [ ] **Step 1: Link `AI` sources in `tests/EvoV.Tests/EvoV.Tests.csproj` and write failing tests in `NpcCoreAndExtortionTests.cs`**

Cover:
1. **Priority enforcement & pruning:** A ped in `Surrendered` rejects a lower-priority transition to `Fleeing` until expired; ped missing from scan > `65 m` is pruned; `NeedsTaskDispatch` returns `true` only once per state entry until duration refresh.
2. **Socioeconomic classification & drop ranges:**
   - `ROCKF` / `VINE` with `$90` ped money classifies `High` and drops within `[$140, $360]`.
   - `SANDY` / `PALETO` with `$20` ped money classifies `Low` and drops within `[$18, $55]`.
   - Downtown generic `Mid` drops `[$55, $130]`; `HostileGang` drops `[$90, $220]`.
3. **Reaction weighting & double-extortion guard:** Unarmed player threatening `HostileGang` produces `Retaliate`/`Flee` more often than firearm threat; once `HasBeenExtorted == true`, `EvaluateExtortion` returns non-eligible (`DropAmount = 0`).

- [ ] **Step 2: Run unit tests to verify RED**

Run: `dotnet test /home/w4nn/Projects/EvoV/tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: Compilation errors (`NpcRegistry`, `NpcProfileClassifier`, `NpcExtortionEvaluator` missing).

- [ ] **Step 3: Implement `NpcBehaviorModels.cs` and `NpcExtortionEvaluator.cs`**

Keep zero SHVDNE/GTA dependencies (`net48` + `net10.0` pure C#). Clamp non-finite coords/distances safely; compute deterministic positive PRNG mix `(uint)pedHandle * 2654435761u ^ (uint)seed` so tests and runtime never depend on shared mutable `Random`.

- [ ] **Step 4: Run tests and verify GREEN**

Run: `dotnet test /home/w4nn/Projects/EvoV/tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: All `EvoV.Tests` pass.

- [ ] **Step 5: Commit Task 2**

```bash
git add tests/EvoV.Tests/EvoV.Tests.csproj src/EvoV/AI/NpcBehaviorModels.cs src/EvoV/AI/NpcExtortionEvaluator.cs tests/EvoV.Tests/AI/NpcCoreAndExtortionTests.cs
git -c user.name=w4nn -c user.email=w4nn@localhost commit -m "feat(ai): add centralized NpcRegistry, socio-tier classifier, and extortion evaluator" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 3: Witness Crime Engine & GTA 6-Style `BoloMatcher` Search Logic

**Files:**
- Create: `src/EvoV/AI/WitnessAndBoloModels.cs`
- Create: `src/EvoV/AI/CrimeWitnessAndBoloEngine.cs`
- Create: `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`

**Interfaces:**
- Consumes: `EvoV.AI.NpcBehaviorModels` (`NpcObservation`, `NpcSocioTier`).
- Produces:
  - `public enum CrimeEventKind { Extortion = 0, Gunfire = 1, VehicleTheft = 2, Assault = 3 }`
  - `public enum BoloPhase { Idle = 0, Investigating = 1, HotPursuit = 2 }`
  - `public sealed class SuspectAppearanceSnapshot` (`ModelHash`, `MaskDrawable`, `TopDrawable`, `TopTexture`, `PantsDrawable`, `PantsTexture`, `HatProp`, `GlassesProp`, `WasInVehicle`, `VehicleHandle`, `VehicleModelHash`, `VehiclePrimaryColor`, `VehiclePlate`)
  - `public sealed class CrimeWitnessAndBoloEngine`:
    - `public const float WitnessTimerSeconds = 7.0f;`
    - `public const float InvestigationDurationSeconds = 45.0f;`
    - `public const float CloseRangeDriverCheckMeters = 10.0f;`
    - `public const float GeneralBoloLosMeters = 28.0f;`
    - `public const float OpenWeaponImmediateIdMeters = 18.0f;`
    - `public BoloPhase CurrentBoloPhase { get; }`
    - `public int ActiveWitnessPedHandle { get; }`
    - `public float WitnessRemainingSeconds { get; }`
    - `public float InvestigationRemainingSeconds { get; }`
    - `public SuspectAppearanceSnapshot ActiveBolo { get; }`
    - `public bool ShouldAllowVanillaWanted(bool enableWanted)`
    - `public void ReportCrime(long nowMs, CrimeEventKind kind, float crimeX, float crimeY, float crimeZ, SuspectAppearanceSnapshot suspect, IReadOnlyList<WitnessCandidate> candidates, bool enableWanted)`
    - `public BoloTickResult Update(long nowMs, bool isCreatorOpen, bool enableWanted, int vanillaWantedLevel, float playerX, float playerY, float playerZ, bool playerHoldingFirearm, SuspectAppearanceSnapshot currentAppearance, WitnessCandidate currentWitnessState, IReadOnlyList<CopLosObservation> nearbyCops)`
    - `public static bool EvaluateAppearanceMatch(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current, float distanceToCopMeters, bool playerHoldingFirearm)`
    - `public void Reset()`

- [ ] **Step 1: Write failing tests in `tests/EvoV.Tests/AI/WitnessAndBoloTests.cs`**

Include explicit tests for all Review Focus & Spec rules:
1. **No witness present -> no police / no BOLO:** `ReportCrime` with empty candidates leaves `CurrentBoloPhase == Idle` and `ShouldAllowVanillaWanted(true) == false`.
2. **Witness grace window (`7.0 s`) & interruption:** Witness runs `7.0 s` countdown; killing witness, intimidating `<= 10 m`, or escaping `> 55 m` cancels report; completing at `0 s` with `enableWanted == true` transitions to `Investigating` (`45.0 s`) and captures `SuspectAppearanceSnapshot`.
3. **`EnableWanted == false` witness completion:** Witness runs `7.0 s` sequence (`ActiveWitnessPedHandle != 0`), and at `0 s` stops cleanly with `CurrentBoloPhase == Idle` and `ShouldAllowVanillaWanted(false) == false`.
4. **Cop direct witness:** Non-idle cop candidate triggers immediate `HotPursuit` (`ShouldAllowVanillaWanted(true) == true`).
5. **`EvaluateAppearanceMatch` truth table (GTA 6 BOLO + close-range rule):**
   - Foot crime + mask removed (`MaskDrawable > 0` -> `0`, unarmed): `Matches == false` even at `<= 28 m`.
   - Foot crime + `>= 2` clothing/prop swaps (`Top` + `Hat`), unarmed: `Matches == false`.
   - Vehicle crime + same reported vehicle (`Mask` removed!): `Matches == true`.
   - Vehicle crime + DIFFERENT vehicle + unchanged clothes at `15.0 m` (`> 10.0 m`): `Matches == false`.
   - Vehicle crime + DIFFERENT vehicle + unchanged clothes at `8.5 m` (`<= 10.0 m`): `Matches == true`.
   - Vehicle crime + DIFFERENT vehicle + changed clothes (`>= 2` items) at `8.5 m` (`<= 10.0 m`): `Matches == false`.
   - Open weapon within `<= 18.0 m` regardless of disguise: `Matches == true`.
6. **`Investigating` pause in `Creator` & new witness refresh:** While `isCreatorOpen == true`, `InvestigationRemainingSeconds` does not count down. Completing a second witness report during `Investigating` updates `ActiveBolo`, `Lkp`, and resets `InvestigationRemainingSeconds` to `45.0 s`.

- [ ] **Step 2: Run unit tests to verify RED**

Run: `dotnet test /home/w4nn/Projects/EvoV/tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: Compilation error (`CrimeWitnessAndBoloEngine` missing).

- [ ] **Step 3: Implement `WitnessAndBoloModels.cs` and `CrimeWitnessAndBoloEngine.cs`**

Follow exact truth table and transitions in Spec Sections 5.3–5.4. Keep pure C# (`net48` + `net10.0` compatible).

- [ ] **Step 4: Run tests to verify GREEN**

Run: `dotnet test /home/w4nn/Projects/EvoV/tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: All `EvoV.Tests` pass.

- [ ] **Step 5: Commit Task 3**

```bash
git add src/EvoV/AI/WitnessAndBoloModels.cs src/EvoV/AI/CrimeWitnessAndBoloEngine.cs tests/EvoV.Tests/AI/WitnessAndBoloTests.cs
git -c user.name=w4nn -c user.email=w4nn@localhost commit -m "feat(ai): add witness crime tracker and GTA 6-style BOLO appearance matcher" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 4: Gen9 Native Wrappers, `StoryIsolationModule` Gate & `SurvivalHud` Status Integration

**Files:**
- Modify: `src/EvoV/GameBridge/EvoVNatives.cs`
- Modify: `src/EvoV/Sandbox/StoryIsolationModule.cs:42-60,180-255`
- Modify: `src/EvoV/UI/HudFormatter.cs`
- Modify: `src/EvoV/UI/SurvivalHud.cs`
- Test: `tests/EvoV.Tests/UI/UiHelpersTests.cs`

**Interfaces:**
- Consumes: `WitnessAndBoloModels` (`BoloPhase`, `WitnessStatusSnapshot`).
- Produces:
  - Verified Gen9 wrappers in `EvoVNatives` (from `natives_gen9.json`: `TryGetEntityPlayerIsFreeAimingAt`, `IsPlayerFreeAiming`, `IsPlayerTargetingAnything`, `GetPedType`, `GetNameOfZone`, `SetPedMoney`, `CreateMoneyPickups`, `IsPedShooting`, `IsPedJacking`, `HasEntityClearLosToEntityInFront`, `TaskHandsUp`, `TaskReactAndFleePed`, `TaskUseMobilePhoneTimed`, `TaskGoToCoordAnyMeans`, `TaskCombatPed`, `GetVehicleColours`, `GetVehicleNumberPlateText`, `CreatePed`, `GetClosestVehicleNode`, `GetSafeCoordForPed`, `SetPlayerWantedLevel`, `SetPlayerWantedLevelNow`, `GetPlayerWantedLevel`, `SetPedAsNoLongerNeeded`, `AddBlipForEntity`, `AddBlipForRadius`, `SetBlipSprite`, `SetBlipColour`, `SetBlipAlpha`, `RemoveBlip`, `GetHashKey`).
  - `StoryIsolationModule(EvoVConfig config, EvoVLogger logger = null, Func<bool> allowNaturalWanted = null, Func<int, bool> isProtectedBlipHandle = null)` (backwards-compatible optional parameters).
  - `HudFormatter.FormatPoliceBoloHudLine(WitnessStatusSnapshot status)` & `SurvivalHud.Draw(..., WitnessStatusSnapshot crimeStatus = null, string contextPrompt = null)` (zero-GC preallocated `ScaledText` instances).

- [ ] **Step 1: Write failing unit tests for `HudFormatter.FormatPoliceBoloHudLine`**

In `tests/EvoV.Tests/UI/UiHelpersTests.cs`, add assertions verifying ASCII-only labels for `WitnessReporting` (`"WITNESS: Reporting (5s)"`), `Investigating` match vs disguise (`"BOLO SEARCH: Suspect Match (34s)"` vs `"BOLO SEARCH: Disguise Active (34s)"`), `HotPursuit` (`"PURSUIT: Suspect Identified"`), and empty/null returns `string.Empty`.

- [ ] **Step 2: Run unit tests to verify RED**

Run: `dotnet test /home/w4nn/Projects/EvoV/tests/EvoV.Tests/EvoV.Tests.csproj --no-restore`
Expected: `CS0117` (`FormatPoliceBoloHudLine` missing).

- [ ] **Step 3: Implement `HudFormatter`, `SurvivalHud`, `EvoVNatives` Gen9 wrappers, and `StoryIsolationModule` gates**

1. Add verified Gen9 hashes from `natives_gen9.json` in `EvoVNatives.cs` (`OutputArgument` cleanly used for `GET_ENTITY_PLAYER_IS_FREE_AIMING_AT`, `GET_VEHICLE_COLOURS`, `GET_CLOSEST_VEHICLE_NODE`, `GET_SAFE_COORD_FOR_PED`).
2. Update `StoryIsolationModule` constructor with optional `allowNaturalWanted` & `isProtectedBlipHandle`: `ApplyWantedPolicy()` allows `MaxWantedLevel(5)` only when `_config.EnableWanted && (_allowNaturalWanted == null || _allowNaturalWanted())`; `HideStoryBlips()` skips any blip handle where `_isProtectedBlipHandle(handle)` is `true`.
3. Add `FormatPoliceBoloHudLine` in `HudFormatter.cs` and preallocated `_boloStatusText` / `_contextPromptText` fields in `SurvivalHud.cs` (reusing `.Text` checks so zero per-frame strings allocate).

- [ ] **Step 4: Run `./tools/build.sh` to verify GREEN**

Run: `/home/w4nn/Projects/EvoV/tools/build.sh`
Expected: Tests + `net48` Release `EvoV.dll` build pass with `0 Warning(s), 0 Error(s)`.

- [ ] **Step 5: Commit Task 4**

```bash
git add src/EvoV/GameBridge/EvoVNatives.cs src/EvoV/Sandbox/StoryIsolationModule.cs src/EvoV/UI/HudFormatter.cs src/EvoV/UI/SurvivalHud.cs tests/EvoV.Tests/UI/UiHelpersTests.cs
git -c user.name=w4nn -c user.email=w4nn@localhost commit -m "feat(bridge,hud): add Gen9 AI/BOLO natives, wanted/blip gates, and HUD status" -m "Co-authored-by: Gemini <gemini@google.com>"
```

---

### Task 5: Implement `NpcBrainModule`, Wire `EvoVScript`, and Final Build/Verify

**Files:**
- Create: `src/EvoV/AI/NpcBrainModule.cs`
- Modify: `src/EvoV/EvoVScript.cs`

**Interfaces:**
- Consumes: `NpcRegistry`, `NpcExtortionEvaluator`, `CrimeWitnessAndBoloEngine`, `PedCashPickupModule`, `EvoVNatives`, `EvoVConfig`, `SurvivalStateService`, `EvoVLogger`.
- Produces:
  - `public sealed class NpcBrainModule : IEvoVModule`:
    - `IntervalMs => 0` (captures `[E]`/`Control.Context` edge presses & wanted gate per tick, while running `World.GetNearbyPeds(playerPed, 45f)` heavy scan strictly every `200 ms`)
    - `public bool ShouldAllowNaturalWanted()`
    - `public bool IsProtectedBlipHandle(int blipHandle)`
    - `public WitnessStatusSnapshot CurrentStatusSnapshot { get; }`
    - `public string CurrentContextPrompt { get; }`
    - `public void SetCreatorOpen(bool isOpen)` (or `Func<bool> _isCreatorOpen`)

- [ ] **Step 1: Implement `src/EvoV/AI/NpcBrainModule.cs`**

Key runtime behaviors:
1. Single `World.GetNearbyPeds(playerPed, 45f)` scan every `200 ms`, classifying NPCs via `NpcProfileClassifier`, tracking `NpcRegistry`, and edge-triggering native `TASK_*` calls (`TASK_HANDS_UP`, `TASK_REACT_AND_FLEE_PED`, `TASK_USE_MOBILE_PHONE_TIMED`, `TASK_COMBAT_PED`).
2. Extortion trigger: firearm aim (`TryGetEntityPlayerIsFreeAimingAt` / `TargetedEntity`) within `14 m` with clear LOS, OR melee/unarmed lock-on / `[E]` (`Control.Context`) prompt `[E] Intimidate Target` within `3.5 m`. On `Surrender`: `TASK_HANDS_UP`, face player, once player approaches `<= 3.5 m` or presses `[E]` or `1.0 s` elapses drop cash via `CreateMoneyPickups(x, y, z, amount, 1, 0)`, call `SetPedMoney(ped.Handle, 0)`, mark `HasBeenExtorted = true`, and register via `_cashPickupModule.RegisterExternalCashDrop(nowMs, x, y, z, amount)`.
3. Crime events (`Extortion`, `IS_PED_SHOOTING`, `IS_PED_JACKING`, recent player melee assault) dispatch `CrimeWitnessAndBoloEngine.ReportCrime(...)`.
4. Witness blip (`AddBlipForEntity` orange/yellow, cleaned on cancel/completion/exit) and BOLO search blips (`AddBlipForRadius` around LKP + patrol cop blips, all tracked in `_protectedBlipHandles`).
5. Patrol dispatch during `BoloPhase.Investigating` (paused while `CreatorMenu.IsOpen`): direct nearby cops toward LKP or spawn up to `2` patrol cops (`s_m_y_cop_01` at safe road node `70–95 m` away) via `TaskGoToCoordAnyMeans`; check cop LOS (`HasEntityClearLosToEntityInFront`, `<= 28 m`) -> when `Positive ID`, transition to `HotPursuit` and trigger `SetMaxWantedLevel(5)` + `SetPlayerWantedLevel(player, 1 or 2, false)` + `SetPlayerWantedLevelNow`.
6. Clean up all EvoV-spawned patrol cops (`SetPedAsNoLongerNeeded`), blips (`RemoveBlip`), and AI state on `OnSandboxExit()`, `Player.IsDead`, or BOLO expiration/resolution.

- [ ] **Step 2: Wire `NpcBrainModule` into `src/EvoV/EvoVScript.cs`**

Update `EvoVScript` constructor & `OnTick` / `OnAborted`:
- Instantiate `_npcBrainModule` passing `_config`, `_survivalState`, `cashPickupModule`, `isCreatorOpen: () => _creatorMenu.IsOpen`, `isMenuOpen: () => _mainMenu.IsOpen`, and `_logger`.
- Register `_npcBrainModule` in `_scheduler` and wire `_storyIsolation = new StoryIsolationModule(_config, _logger, _npcBrainModule.ShouldAllowNaturalWanted, _npcBrainModule.IsProtectedBlipHandle)`.
- Pass `_npcBrainModule.CurrentStatusSnapshot` and `_npcBrainModule.CurrentContextPrompt` into `_survivalHud.Draw(...)`.
- Ensure `OnAborted()` cleans up active blips/cops (`_npcBrainModule.OnSandboxExit()`).

- [ ] **Step 3: Build & Run All Unit Tests**

Run: `/home/w4nn/Projects/EvoV/tools/build.sh`
Expected: Full test suite passes (`0 Failed`, including all new AI/Extortion/Witness/BOLO/Mask/HUD tests) and `src/EvoV/bin/Release/EvoV.dll` builds cleanly (`0 Warning(s), 0 Error(s)`).

- [ ] **Step 4: Commit Task 5**

```bash
git add src/EvoV/AI/NpcBrainModule.cs src/EvoV/EvoVScript.cs
git -c user.name=w4nn -c user.email=w4nn@localhost commit -m "feat(ai): wire NpcBrainModule extortion, witness reporting, and BOLO police search" -m "Co-authored-by: Gemini <gemini@google.com>"
```
