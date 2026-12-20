using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Inventory;

namespace EvoV.AI
{
    /// <summary>
    /// Archetype driving role-specific body loot generation.
    /// </summary>
    public enum NpcLootRole
    {
        Civilian = 0,
        Police = 1,
        GangCriminal = 2
    }

    /// <summary>
    /// Outcome of one tick of the body-search progress timer.
    /// </summary>
    public enum BodySearchTickResult
    {
        Idle = 0,
        InProgress = 1,
        Completed = 2,
        Cancelled = 3
    }

    /// <summary>
    /// Ephemeral per-ped loot container keyed by handle and guarded by model hash so a
    /// recycled GTA handle never inherits an older ped's bag, and a surrendered NPC who is
    /// searched and later dies reuses the same bag without double-looting.
    /// </summary>
    public sealed class NpcLootRecord
    {
        public int Handle { get; set; }
        public int ModelHash { get; set; }
        public NpcLootRole Role { get; set; }
        public List<InventoryItem> Items { get; set; } = new List<InventoryItem>();
        public bool WasDeadAtGeneration { get; set; }
        public bool HasBeenSearched { get; set; }
        public bool WeaponExtracted { get; set; }
        public bool WitnessReported { get; set; }

        /// <summary>True once the player has searched this bag and emptied all items.</summary>
        public bool IsExhausted => HasBeenSearched && (Items == null || Items.Count == 0);
    }

    /// <summary>
    /// Pure, runtime-independent progress and cancellation state machine for kneeling to
    /// search a dead NPC body or surrendered NPC (~2.8 seconds). Cancels immediately if the
    /// player moves, attacks, takes damage, enters a vehicle, dies/ragdolls, or if the target
    /// invalidates.
    /// </summary>
    public sealed class BodySearchProgress
    {
        public const long DefaultDurationMs = 2800;
        public const long SurrenderedDurationMs = 2000;
        public const float MaxMoveDeltaMeters = 0.45f;

        /// <summary>
        /// Cooperative surrendered NPCs are searched slightly faster than dead bodies.
        /// </summary>
        public static long ResolveDurationMs(bool isDeadBody) =>
            isDeadBody ? DefaultDurationMs : SurrenderedDurationMs;

        private float _startX;
        private float _startY;
        private float _startZ;
        private int _minObservedHealth;

        public bool IsActive { get; private set; }
        public int TargetHandle { get; private set; }
        public int TargetModelHash { get; private set; }
        public bool IsDeadBody { get; private set; }
        public long StartedAtMs { get; private set; }
        public long DurationMs { get; private set; }
        public float Progress { get; private set; }

        public void Begin(
            int targetHandle,
            int targetModelHash,
            float startX,
            float startY,
            float startZ,
            int startPlayerHealth,
            long nowMs,
            long durationMs = DefaultDurationMs,
            bool isDeadBody = true)
        {
            if (targetHandle == 0)
            {
                Cancel();
                return;
            }

            IsActive = true;
            TargetHandle = targetHandle;
            TargetModelHash = targetModelHash;
            IsDeadBody = isDeadBody;
            _startX = startX;
            _startY = startY;
            _startZ = startZ;
            _minObservedHealth = startPlayerHealth;
            StartedAtMs = nowMs;
            DurationMs = durationMs > 0 ? durationMs : DefaultDurationMs;
            Progress = 0f;
        }

        public void Cancel()
        {
            IsActive = false;
            TargetHandle = 0;
            TargetModelHash = 0;
            IsDeadBody = false;
            StartedAtMs = 0;
            DurationMs = DefaultDurationMs;
            Progress = 0f;
        }

        public BodySearchTickResult Tick(
            long nowMs,
            bool targetValid,
            float playerX,
            float playerY,
            float playerZ,
            int playerHealth,
            bool playerMovingInput,
            bool playerAttacking,
            bool playerInVehicle,
            bool playerDeadOrRagdoll,
            bool isBlocked,
            bool cancelRequested = false)
        {
            if (!IsActive)
            {
                return BodySearchTickResult.Idle;
            }

            bool tookDamage = playerHealth < _minObservedHealth;
            if (playerHealth > _minObservedHealth)
            {
                // Track increases (e.g., regen) only? Keep baseline so healing does not trigger false damage,
                // while any subsequent drop below current health is caught.
                _minObservedHealth = playerHealth;
            }

            float movedDist = EvoVMath.Distance(_startX, _startY, _startZ, playerX, playerY, playerZ);
            bool movedTooFar = float.IsNaN(movedDist) || float.IsInfinity(movedDist) || movedDist > MaxMoveDeltaMeters;

            if (!targetValid ||
                cancelRequested ||
                isBlocked ||
                playerDeadOrRagdoll ||
                playerInVehicle ||
                playerAttacking ||
                playerMovingInput ||
                movedTooFar ||
                tookDamage)
            {
                Cancel();
                return BodySearchTickResult.Cancelled;
            }

            long elapsed = nowMs >= StartedAtMs ? nowMs - StartedAtMs : 0L;
            Progress = Math.Max(0f, Math.Min(1f, (float)elapsed / DurationMs));
            if (elapsed >= DurationMs)
            {
                Progress = 1f;
                return BodySearchTickResult.Completed;
            }

            return BodySearchTickResult.InProgress;
        }
    }

    /// <summary>
    /// Pure, runtime-independent logic for NPC looting (surrendered civilians and dead/incapacitated
    /// bodies, including dead cops): target eligibility, handle+modelHash recycling guard, role-based
    /// and real-weapon loot generation with magazine + reserve ammo sync, anti-double-loot record
    /// reuse, and two-way player-inventory transfer math. Kept free of GTA runtime calls so the full
    /// decision surface is unit-testable; <see cref="NpcLootModule"/> owns the native plumbing.
    /// </summary>
    public static class NpcLootEvaluator
    {
        /// <summary>Player must be this close to a surrendered NPC to search it.</summary>
        public const float LootInteractRangeMeters = 1.5f;

        /// <summary>Player must be this close to a dead/incapacitated body to search it.</summary>
        public const float DeadBodyInteractRangeMeters = 1.8f;

        /// <summary>A surrendered NPC is pre-rolled for loot once inside this radius.</summary>
        public const float LootGenerateRadiusMeters = 15f;

        /// <summary>Latch applied to <c>RecentRobberyUntilMs</c> after a search window opens, in ms.</summary>
        public const long LootRobberyLatchMs = 3000;

        /// <summary>Default NPC loot capacity in grams (15.0 kg).</summary>
        public const float DefaultNpcMaxWeightGrams = 15000f;

        private const int MaxLootItemsDefault = 3;
        private const int MinLootAmount = 1;
        private const int MaxLootAmount = 2;
        private const int MaxExtractedWeaponsPerBody = 2;

        // Common GTA V NPC weapon hashes mapped to the closest items.json catalog weapon name.
        private static readonly Dictionary<uint, string> FallbackWeaponHashToItemName = new Dictionary<uint, string>
        {
            // Pistols
            { 0x5EF9FEC4U, "pistol" },       // WEAPON_COMBATPISTOL (LSPD standard)
            { 0x99AEEB3BU, "pistol" },       // WEAPON_PISTOL50
            { 0xD205520EU, "pistol" },       // WEAPON_HEAVYPISTOL
            { 0xBFD21232U, "pistol" },       // WEAPON_SNSPISTOL
            { 0x083839C4U, "pistol" },       // WEAPON_VINTAGEPISTOL
            { 0xBFE256D4U, "pistol" },       // WEAPON_PISTOL_MK2
            { 0x22D8FE39U, "pistol" },       // WEAPON_APPISTOL
            { 0x2B5EF5ECU, "pistol" },       // WEAPON_CERAMICPISTOL
            { 0xC1B3C3D1U, "pistol" },       // WEAPON_REVOLVER

            // Micro SMGs
            { 0xBD248B55U, "microsmg" },     // WEAPON_MINISMG
            { 0xDB1AA450U, "microsmg" },     // WEAPON_MACHINEPISTOL

            // SMGs
            { 0x0A3D4D34U, "smg" },          // WEAPON_COMBATPDW
            { 0xEFE7E2DFU, "smg" },          // WEAPON_ASSAULTSMG
            { 0x78A97CD0U, "smg" },          // WEAPON_SMG_MK2

            // Carbines / Assault rifles
            { 0xC0A3098DU, "carbine" },      // WEAPON_SPECIALCARBINE
            { 0xAF113F99U, "carbine" },      // WEAPON_ADVANCEDRIFLE
            { 0x7F229F94U, "carbine" },      // WEAPON_BULLPUPRIFLE
            { 0xFAD1F1C9U, "carbine" },      // WEAPON_CARBINERIFLE_MK2
            { 0x624FE830U, "assaultrifle" }, // WEAPON_COMPACTRIFLE
            { 0x394F415CU, "assaultrifle" }, // WEAPON_ASSAULTRIFLE_MK2

            // Shotguns
            { 0x7846A318U, "pumpshotgun" },  // WEAPON_SAWNOFFSHOTGUN
            { 0xE284C527U, "pumpshotgun" },  // WEAPON_ASSAULTSHOTGUN
            { 0x9D61E50FU, "pumpshotgun" },  // WEAPON_BULLPUPSHOTGUN
            { 0x3AABBBAAU, "pumpshotgun" },  // WEAPON_HEAVYSHOTGUN
            { 0x555AF99AU, "pumpshotgun" },  // WEAPON_PUMPSHOTGUN_MK2

            // Snipers
            { 0x0C472FE2U, "sniperrifle" },  // WEAPON_HEAVYSNIPER
            { 0xC734385AU, "sniperrifle" },  // WEAPON_MARKSMANRIFLE

            // Melee
            { 0x678B81B1U, "bat" },          // WEAPON_NIGHTSTICK (LSPD baton fallback)
            { 0x4E875F73U, "bat" },          // WEAPON_HAMMER
            { 0x19044EE0U, "crowbar" },      // WEAPON_WRENCH
            { 0xDFE37640U, "knife" },        // WEAPON_SWITCHBLADE
            { 0xDD5DF8D9U, "knife" }         // WEAPON_MACHETE
        };

        /// <summary>
        /// True when <paramref name="state"/> is either:
        /// - a dead/injured NPC (including a dead cop) not currently being carried within
        ///   <see cref="DeadBodyInteractRangeMeters"/>, OR
        /// - an alive, non-cop, not-carried surrendered civilian within
        ///   <see cref="LootInteractRangeMeters"/>.
        /// </summary>
        public static bool IsLootCandidate(NpcTrackedState state, float distanceMeters, long nowMs)
        {
            if (state == null || state.IsBeingCarried)
            {
                return false;
            }

            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || distanceMeters < 0f)
            {
                return false;
            }

            if (state.IsDeadOrInjured)
            {
                return distanceMeters <= DeadBodyInteractRangeMeters;
            }

            if (state.IsCop || state.CurrentState != NpcBehaviorState.Surrendered)
            {
                return false;
            }

            return distanceMeters <= LootInteractRangeMeters;
        }

        /// <summary>
        /// Standalone eligibility predicate for dead/incapacitated bodies discovered by world
        /// ped scans (including bodies not tracked in <see cref="NpcRegistry"/> and dead cops).
        /// </summary>
        public static bool IsDeadBodyLootCandidate(
            bool pedExists,
            bool isDeadOrInjured,
            bool isBeingCarried,
            bool isInVehicle,
            bool isExhausted,
            float distanceMeters)
        {
            if (!pedExists || !isDeadOrInjured || isBeingCarried || isInVehicle || isExhausted)
            {
                return false;
            }

            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || distanceMeters < 0f)
            {
                return false;
            }

            return distanceMeters <= DeadBodyInteractRangeMeters;
        }

        /// <summary>
        /// Guards against recycled GTA ped handles: the stored model hash must still match
        /// the current entity model before reusing loot records or keeping the loot UI open.
        /// Mirrors <see cref="NpcCarryEvaluator.MatchesCarriedBody"/>.
        /// </summary>
        public static bool MatchesLootTarget(bool exists, int expectedModelHash, int currentModelHash)
        {
            if (!exists)
            {
                return false;
            }

            return expectedModelHash == currentModelHash;
        }

        /// <summary>
        /// Returns true when a cached <see cref="NpcLootRecord"/> can safely be pruned from
        /// the loot cache. Dead/incapacitated bodies and any ped that has already been searched
        /// are never pruned solely because the player walked away or left <see cref="NpcRegistry"/>;
        /// they are only pruned when the entity no longer exists in the engine or its model hash
        /// changed (recycled handle).
        /// </summary>
        public static bool ShouldPruneLootRecord(
            NpcLootRecord record,
            bool pedExists,
            int currentModelHash,
            bool isDeadOrInjured,
            bool isTrackedSurrendered,
            bool isActiveTarget)
        {
            if (isActiveTarget)
            {
                return false;
            }

            if (record == null || !MatchesLootTarget(pedExists, record.ModelHash, currentModelHash))
            {
                return true;
            }

            if (isDeadOrInjured || record.HasBeenSearched || record.WasDeadAtGeneration)
            {
                return false;
            }

            return !isTrackedSurrendered;
        }

        /// <summary>
        /// Maps ped flags into a loot role archetype.
        /// </summary>
        public static NpcLootRole ClassifyRole(bool isCop, bool isGangOrSecurity)
        {
            if (isCop)
            {
                return NpcLootRole.Police;
            }

            return isGangOrSecurity ? NpcLootRole.GangCriminal : NpcLootRole.Civilian;
        }

        /// <summary>
        /// True when body-looting witness detection should fire for this search action.
        /// </summary>
        public static bool ShouldTriggerBodyLootWitness(
            bool isDeadBody,
            bool alreadyReportedForBody,
            bool isStartingSearch)
        {
            return isDeadBody && isStartingSearch && !alreadyReportedForBody;
        }

        /// <summary>
        /// True when an NPC's loot table should be pre-generated: alive surrendered civilian
        /// within the generate radius.
        /// </summary>
        public static bool ShouldPreGenerateLoot(NpcTrackedState state, float distanceMeters, long nowMs)
        {
            if (state == null || state.IsDeadOrInjured || state.IsCop || state.IsBeingCarried)
            {
                return false;
            }

            if (state.CurrentState != NpcBehaviorState.Surrendered)
            {
                return false;
            }

            return distanceMeters <= LootGenerateRadiusMeters;
        }

        /// <summary>
        /// Maps a GTA weapon hash to an <see cref="ItemDef"/> in <paramref name="defs"/>:
        /// prefers an exact <see cref="ItemDef.WeaponHash"/> match, then falls back to common
        /// GTA V NPC weapon variants (e.g., Combat Pistol -> <c>pistol</c>).
        /// </summary>
        public static ItemDef ResolveWeaponItemDef(uint weaponHash, IReadOnlyList<ItemDef> defs)
        {
            if (weaponHash == 0 || weaponHash == WeaponAmmoSync.UnarmedWeaponHash || defs == null)
            {
                return null;
            }

            for (int i = 0; i < defs.Count; i++)
            {
                ItemDef def = defs[i];
                if (def != null && def.IsWeaponType && def.WeaponHash == weaponHash)
                {
                    return def;
                }
            }

            if (FallbackWeaponHashToItemName.TryGetValue(weaponHash, out string fallbackName))
            {
                return FindDefByName(defs, fallbackName);
            }

            return null;
        }

        /// <summary>
        /// Rolls a realistic loaded-magazine round count for a firearm <paramref name="weaponDef"/>,
        /// clamped to <paramref name="reportedMaxClip"/> when provided. Returns 0 for melee/non-ammo weapons.
        /// </summary>
        public static int RollRealisticMagazineAmmo(ItemDef weaponDef, int reportedMaxClip, Random rng)
        {
            if (weaponDef == null || rng == null)
            {
                return 0;
            }

            string ammoDef = WeaponAmmoSync.ResolveAmmoDefName(weaponDef);
            if (string.IsNullOrEmpty(ammoDef))
            {
                return 0;
            }

            int minMag;
            int maxMag;
            string name = (weaponDef.Name ?? string.Empty).Trim().ToLowerInvariant();
            switch (name)
            {
                case "pistol":
                    minMag = 6;
                    maxMag = 12;
                    break;
                case "microsmg":
                    minMag = 10;
                    maxMag = 16;
                    break;
                case "smg":
                    minMag = 15;
                    maxMag = 30;
                    break;
                case "carbine":
                case "assaultrifle":
                    minMag = 15;
                    maxMag = 30;
                    break;
                case "pumpshotgun":
                    minMag = 4;
                    maxMag = 8;
                    break;
                case "sniperrifle":
                    minMag = 4;
                    maxMag = 10;
                    break;
                default:
                    minMag = 6;
                    maxMag = 15;
                    break;
            }

            if (reportedMaxClip > 0)
            {
                maxMag = Math.Min(maxMag, reportedMaxClip);
                minMag = Math.Min(minMag, maxMag);
            }

            if (maxMag < 1)
            {
                return 0;
            }

            return rng.Next(Math.Max(1, minMag), maxMag + 1);
        }

        /// <summary>
        /// Rolls a realistic reserve <c>ammo_*</c> stack amount for the given ammo definition.
        /// </summary>
        public static int RollReserveAmmoAmount(string ammoDefName, Random rng)
        {
            if (string.IsNullOrWhiteSpace(ammoDefName) || rng == null)
            {
                return 0;
            }

            switch (ammoDefName.Trim().ToLowerInvariant())
            {
                case "ammo_pistol":
                    return rng.Next(12, 25);
                case "ammo_smg":
                    return rng.Next(20, 46);
                case "ammo_rifle":
                    return rng.Next(20, 46);
                case "ammo_shotgun":
                    return rng.Next(6, 15);
                default:
                    return rng.Next(10, 21);
            }
        }

        /// <summary>
        /// Rolls a 1..maxItems loot table of distinct consumable/item stacks (no weapons or
        /// ammo) for alive surrendered civilians. Deterministic for a given <paramref name="rng"/>.
        /// </summary>
        public static List<InventoryItem> GenerateLoot(
            IReadOnlyList<ItemDef> defs,
            Random rng,
            int maxItems = MaxLootItemsDefault)
        {
            var loot = new List<InventoryItem>();
            if (defs == null || rng == null || maxItems < 1)
            {
                return loot;
            }

            var pool = new List<ItemDef>();
            for (int i = 0; i < defs.Count; i++)
            {
                ItemDef def = defs[i];
                if (def == null || def.Unique)
                {
                    continue;
                }

                if (!IsLootableType(def.Type) || ItemDef.IsCashName(def.Name))
                {
                    continue;
                }

                pool.Add(def);
            }

            if (pool.Count == 0)
            {
                return loot;
            }

            int cap = Math.Min(maxItems, pool.Count);
            int count = rng.Next(1, cap + 1);

            // Partial Fisher-Yates over the pool so picks are distinct without mutating the caller.
            for (int picked = 0; picked < count; picked++)
            {
                int swapIndex = picked + rng.Next(pool.Count - picked);
                ItemDef tmp = pool[picked];
                pool[picked] = pool[swapIndex];
                pool[swapIndex] = tmp;

                loot.Add(new InventoryItem
                {
                    DefName = pool[picked].Name,
                    Slot = picked,
                    Amount = rng.Next(MinLootAmount, MaxLootAmount + 1)
                });
            }

            return loot;
        }

        /// <summary>
        /// Generates a role- and zone-based loot table for a dead/incapacitated NPC body, mapping their
        /// actual carried weapons into catalog items with realistic magazine ammo and matching
        /// <c>ammo_*</c> reserve stacks (ready for Live Sync Ammo), plus role-appropriate cash
        /// and gear. Deterministic for a given <paramref name="rng"/> sequence.
        /// </summary>
        public static List<InventoryItem> GenerateBodyLoot(
            IReadOnlyList<ItemDef> defs,
            NpcLootRole role,
            NpcSocioTier socioTier,
            IReadOnlyList<uint> carriedWeaponHashes,
            int existingPedMoney,
            bool cashAlreadyExtracted,
            Random rng,
            Func<uint, int> maxClipResolver = null)
        {
            return GenerateRoleLootCore(
                defs,
                role,
                socioTier,
                isDeadTarget: true,
                carriedWeaponHashes,
                existingPedMoney,
                cashAlreadyExtracted,
                rng,
                maxClipResolver);
        }

        /// <summary>
        /// Generates a role- and zone-based loot table for an alive surrendered NPC.
        /// Non-lethal holdups yield intact valuables and higher cash ranges than lethal body
        /// looting, and allow disarming armed surrendered NPCs without duplicating weapons on death.
        /// </summary>
        public static List<InventoryItem> GenerateSurrenderedLoot(
            IReadOnlyList<ItemDef> defs,
            NpcLootRole role,
            NpcSocioTier socioTier,
            IReadOnlyList<uint> carriedWeaponHashes,
            int existingPedMoney,
            bool cashAlreadyExtracted,
            Random rng,
            Func<uint, int> maxClipResolver = null)
        {
            return GenerateRoleLootCore(
                defs,
                role,
                socioTier,
                isDeadTarget: false,
                carriedWeaponHashes,
                existingPedMoney,
                cashAlreadyExtracted,
                rng,
                maxClipResolver);
        }

        private static List<InventoryItem> GenerateRoleLootCore(
            IReadOnlyList<ItemDef> defs,
            NpcLootRole role,
            NpcSocioTier socioTier,
            bool isDeadTarget,
            IReadOnlyList<uint> carriedWeaponHashes,
            int existingPedMoney,
            bool cashAlreadyExtracted,
            Random rng,
            Func<uint, int> maxClipResolver)
        {
            var loot = new List<InventoryItem>();
            if (defs == null || rng == null)
            {
                return loot;
            }

            // 1. Real weapons + magazine ammo + reserve ammo_* stacks.
            int weaponsAdded = AppendWeaponsAndReserveAmmo(loot, defs, carriedWeaponHashes, rng, maxClipResolver);

            // Police officers always carry a service sidearm even if GTA stripped their weapon on death.
            if (isDeadTarget && role == NpcLootRole.Police && weaponsAdded == 0)
            {
                ItemDef servicePistol = FindDefByName(defs, "pistol");
                if (servicePistol != null)
                {
                    AppendWeaponsAndReserveAmmo(loot, defs, new[] { servicePistol.WeaponHash }, rng, maxClipResolver);
                }
            }

            // 2. Cash item replacing native money drop (skipped if already extorted while alive).
            if (!cashAlreadyExtracted && FindDefByName(defs, ItemDef.NameCash) != null)
            {
                int cashAmount = existingPedMoney > 0
                    ? existingPedMoney
                    : RollRoleCashAmount(role, socioTier, isDeadTarget, rng);
                if (cashAmount > 0)
                {
                    AddOrStackLootItem(loot, ItemDef.NameCash, cashAmount, defs);
                }
            }

            // 3. Role- and socio-tier-specific gear and consumables.
            switch (role)
            {
                case NpcLootRole.Police:
                    TryRollItem(loot, defs, "handcuffs", chance: 0.85, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "radio", chance: 0.80, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "bandage", chance: 0.60, minAmt: 1, maxAmt: 2, rng);
                    TryRollItem(loot, defs, "armor", chance: 0.15, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "coffee", chance: 0.25, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "medkit", chance: 0.10, minAmt: 1, maxAmt: 1, rng);
                    break;

                case NpcLootRole.GangCriminal:
                    if (FindDefByName(defs, ItemDef.NameDirtyMoney) != null && rng.NextDouble() < 0.80)
                    {
                        AddOrStackLootItem(loot, ItemDef.NameDirtyMoney, rng.Next(50, 251), defs);
                    }

                    TryRollItem(loot, defs, "lockpick", chance: 0.45, minAmt: 1, maxAmt: 2, rng);
                    TryRollItem(loot, defs, "painkillers", chance: 0.50, minAmt: 1, maxAmt: 2, rng);
                    TryRollItem(loot, defs, "bandage", chance: 0.30, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "energy_drink", chance: 0.25, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "phone", chance: 0.40, minAmt: 1, maxAmt: 1, rng);
                    break;

                default:
                    RollCivilianRoleItems(loot, defs, socioTier, isDeadTarget, rng);
                    break;
            }

            EnsureDistinctSlots(loot);
            return loot;
        }

        /// <summary>
        /// Resolves an existing loot record or generates a fresh one while enforcing:
        /// - Handle + modelHash matching (recycled handles discard stale bags).
        /// - Anti-double-loot: a surrendered NPC who was already searched (or had loot rolled)
        ///   and later dies reuses the exact same record without re-rolling cash or items.
        ///   If they had not yet been searched and had a carried weapon not yet extracted,
        ///   only the weapon+ammo is extracted once on death.
        /// </summary>
        public static NpcLootRecord ResolveOrReuseLootRecord(
            NpcLootRecord existing,
            int handle,
            int currentModelHash,
            bool isDeadTarget,
            NpcLootRole role,
            NpcSocioTier socioTier,
            IReadOnlyList<ItemDef> defs,
            IReadOnlyList<uint> carriedWeaponHashes,
            int existingPedMoney,
            bool cashAlreadyExtracted,
            Random rng,
            Func<uint, int> maxClipResolver = null)
        {
            if (existing != null && MatchesLootTarget(true, existing.ModelHash, currentModelHash))
            {
                if (isDeadTarget && !existing.WasDeadAtGeneration)
                {
                    existing.WasDeadAtGeneration = true;
                    // Only extract carried weapon if the player hasn't already searched this NPC
                    // and weapons were not already extracted when rolled alive.
                    if (!existing.HasBeenSearched && !existing.WeaponExtracted && defs != null && rng != null)
                    {
                        AppendWeaponsAndReserveAmmo(existing.Items, defs, carriedWeaponHashes, rng, maxClipResolver);
                        EnsureDistinctSlots(existing.Items);
                        existing.WeaponExtracted = true;
                    }
                }

                return existing;
            }

            List<InventoryItem> items = isDeadTarget
                ? GenerateBodyLoot(
                    defs,
                    role,
                    socioTier,
                    carriedWeaponHashes,
                    existingPedMoney,
                    cashAlreadyExtracted,
                    rng,
                    maxClipResolver)
                : GenerateSurrenderedLoot(
                    defs,
                    role,
                    socioTier,
                    carriedWeaponHashes,
                    existingPedMoney,
                    cashAlreadyExtracted,
                    rng,
                    maxClipResolver);

            bool weaponExtracted = isDeadTarget || (carriedWeaponHashes != null && carriedWeaponHashes.Count > 0);

            return new NpcLootRecord
            {
                Handle = handle,
                ModelHash = currentModelHash,
                Role = role,
                Items = items,
                WasDeadAtGeneration = isDeadTarget,
                HasBeenSearched = false,
                WeaponExtracted = weaponExtracted,
                WitnessReported = false
            };
        }

        /// <summary>
        /// Ensures every item in <paramref name="loot"/> holds a unique valid grid slot
        /// within <c>0 .. InventoryData.MaxSlots - 1</c>.
        /// </summary>
        public static void EnsureDistinctSlots(List<InventoryItem> loot)
        {
            if (loot == null || loot.Count == 0)
            {
                return;
            }

            bool[] used = new bool[InventoryData.MaxSlots];
            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null)
                {
                    continue;
                }

                if (item.Slot >= 0 && item.Slot < InventoryData.MaxSlots && !used[item.Slot])
                {
                    used[item.Slot] = true;
                }
                else
                {
                    item.Slot = -1;
                }
            }

            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null || item.Slot >= 0)
                {
                    continue;
                }

                for (int s = 0; s < InventoryData.MaxSlots; s++)
                {
                    if (!used[s])
                    {
                        item.Slot = s;
                        used[s] = true;
                        break;
                    }
                }
            }
        }

        public static int IndexOfSlot(IReadOnlyList<InventoryItem> loot, int slot)
        {
            if (loot == null || slot < 0 || slot >= InventoryData.MaxSlots)
            {
                return -1;
            }

            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item != null && item.Slot == slot && !string.IsNullOrEmpty(item.DefName))
                {
                    return i;
                }
            }

            return -1;
        }

        public static InventoryItem GetLootAtSlot(IReadOnlyList<InventoryItem> loot, int slot)
        {
            int idx = IndexOfSlot(loot, slot);
            return idx >= 0 ? loot[idx] : null;
        }

        public static int FirstFreeLootSlot(IReadOnlyList<InventoryItem> loot)
        {
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                if (IndexOfSlot(loot, slot) < 0)
                {
                    return slot;
                }
            }

            return -1;
        }

        public static int GetTotalAmount(IReadOnlyList<InventoryItem> loot, string defName)
        {
            if (loot == null || string.IsNullOrWhiteSpace(defName))
            {
                return 0;
            }

            long total = 0;
            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null || item.Amount <= 0 ||
                    !string.Equals(item.DefName, defName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                total += item.Amount;
                if (total >= int.MaxValue)
                {
                    return int.MaxValue;
                }
            }

            return (int)total;
        }

        public static float TotalWeightGrams(IReadOnlyList<InventoryItem> loot, Func<string, ItemDef> resolveDef)
        {
            if (loot == null || resolveDef == null)
            {
                return 0f;
            }

            float total = 0f;
            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null || string.IsNullOrEmpty(item.DefName))
                {
                    continue;
                }

                ItemDef def = resolveDef(item.DefName);
                if (def != null)
                {
                    total += def.WeightGrams * Math.Max(1, item.Amount);
                }
            }

            return total;
        }

        /// <summary>Moves or swaps items within the NPC's 30-slot grid.</summary>
        public static bool MoveNpcSlot(List<InventoryItem> loot, int fromSlot, int toSlot, Func<string, ItemDef> resolveDef = null)
        {
            if (loot == null || fromSlot < 0 || fromSlot >= InventoryData.MaxSlots ||
                toSlot < 0 || toSlot >= InventoryData.MaxSlots || fromSlot == toSlot)
            {
                return false;
            }

            EnsureDistinctSlots(loot);
            int fromIdx = IndexOfSlot(loot, fromSlot);
            if (fromIdx < 0)
            {
                return false;
            }

            InventoryItem source = loot[fromIdx];
            int toIdx = IndexOfSlot(loot, toSlot);
            if (toIdx < 0)
            {
                source.Slot = toSlot;
                return true;
            }

            InventoryItem target = loot[toIdx];
            ItemDef def = resolveDef?.Invoke(source.DefName);
            if (def != null && !def.Unique && (def.MaxStack == 0 || def.MaxStack > 1) &&
                string.Equals(source.DefName, target.DefName, StringComparison.OrdinalIgnoreCase))
            {
                int cap = def.MaxStack > 0 ? def.MaxStack : int.MaxValue;
                int space = cap - target.Amount;
                if (space > 0)
                {
                    int move = Math.Min(space, source.Amount);
                    target.Amount += move;
                    source.Amount -= move;
                    if (source.Amount <= 0)
                    {
                        loot.RemoveAt(fromIdx);
                    }

                    return true;
                }
            }

            source.Slot = toSlot;
            target.Slot = fromSlot;
            return true;
        }

        /// <summary>
        /// Moves the whole stack at <paramref name="index"/> from the NPC loot table into the
        /// player's inventory. Returns false (and leaves both sides untouched) when the player
        /// inventory cannot fit it (slots or weight).
        /// </summary>
        public static bool TryTransfer(InventoryData inventory, List<InventoryItem> loot, int index, ItemDef def)
        {
            if (inventory == null || loot == null || def == null)
            {
                return false;
            }

            if (index < 0 || index >= loot.Count)
            {
                return false;
            }

            InventoryItem entry = loot[index];
            if (entry == null || entry.Amount <= 0 || string.IsNullOrEmpty(entry.DefName))
            {
                return false;
            }

            if (!inventory.CanAdd(def, entry.Amount))
            {
                return false;
            }

            if (!inventory.AddItem(def, entry.Amount, entry.Serial, entry.Ammo))
            {
                return false;
            }

            loot.RemoveAt(index);
            return true;
        }

        /// <summary>
        /// Transfers an item from NPC slot <paramref name="npcSlot"/> into player inventory
        /// (at <paramref name="targetPlayerSlot"/> when &gt;= 0, swapping if occupied by a
        /// different item, or auto-slotting when &lt; 0).
        /// </summary>
        public static bool TryTransferNpcSlotToPlayer(
            InventoryData playerInv,
            List<InventoryItem> loot,
            int npcSlot,
            int targetPlayerSlot,
            Func<string, ItemDef> resolveDef,
            out bool swapped,
            float npcMaxWeightGrams = DefaultNpcMaxWeightGrams)
        {
            swapped = false;
            if (playerInv == null || loot == null || resolveDef == null)
            {
                return false;
            }

            EnsureDistinctSlots(loot);
            int npcIdx = IndexOfSlot(loot, npcSlot);
            if (npcIdx < 0)
            {
                return false;
            }

            InventoryItem entry = loot[npcIdx];
            ItemDef entryDef = resolveDef(entry.DefName);
            if (entryDef == null)
            {
                return false;
            }

            if (targetPlayerSlot < 0)
            {
                return TryTransfer(playerInv, loot, npcIdx, entryDef);
            }

            if (targetPlayerSlot >= InventoryData.MaxSlots)
            {
                return false;
            }

            InventoryItem existingPlayer = playerInv.GetSlot(targetPlayerSlot);
            if (existingPlayer == null ||
                (!entryDef.Unique && string.Equals(existingPlayer.DefName, entry.DefName, StringComparison.OrdinalIgnoreCase)))
            {
                if (!playerInv.TryAddToSlot(entryDef, targetPlayerSlot, entry.Amount, entry.Serial, entry.Ammo))
                {
                    return false;
                }

                loot.RemoveAt(npcIdx);
                return true;
            }

            // Different item occupies targetPlayerSlot -> swap if both weight budgets allow.
            ItemDef playerDef = resolveDef(existingPlayer.DefName);
            if (playerDef == null)
            {
                return false;
            }

            float entryWeight = entryDef.WeightGrams * Math.Max(1, entry.Amount);
            float playerWeight = playerDef.WeightGrams * Math.Max(1, existingPlayer.Amount);

            float playerAfter = playerInv.TotalWeightGrams() - playerWeight + entryWeight;
            if (playerAfter > InventoryData.MaxWeightGrams + 0.0001f)
            {
                return false;
            }

            float npcAfter = TotalWeightGrams(loot, resolveDef) - entryWeight + playerWeight;
            if (npcAfter > npcMaxWeightGrams + 0.0001f)
            {
                return false;
            }

            InventoryItem removedPlayer = new InventoryItem
            {
                DefName = existingPlayer.DefName,
                Slot = npcSlot,
                Amount = existingPlayer.Amount,
                Serial = existingPlayer.Serial,
                Ammo = existingPlayer.Ammo
            };

            playerInv.RemoveFromSlot(targetPlayerSlot, existingPlayer.Amount);
            if (!playerInv.TryAddToSlot(entryDef, targetPlayerSlot, entry.Amount, entry.Serial, entry.Ammo))
            {
                // Rollback if unexpected.
                playerInv.TryAddToSlot(playerDef, targetPlayerSlot, removedPlayer.Amount, removedPlayer.Serial, removedPlayer.Ammo);
                return false;
            }

            loot[npcIdx] = removedPlayer;
            swapped = true;
            return true;
        }

        /// <summary>
        /// Transfers an item from player slot <paramref name="playerSlot"/> into NPC loot
        /// (at <paramref name="targetNpcSlot"/> when &gt;= 0, or first compatible/free slot when &lt; 0).
        /// </summary>
        public static bool TryTransferPlayerSlotToNpc(
            InventoryData playerInv,
            List<InventoryItem> loot,
            int playerSlot,
            int targetNpcSlot,
            Func<string, ItemDef> resolveDef,
            out bool swapped,
            float npcMaxWeightGrams = DefaultNpcMaxWeightGrams)
        {
            swapped = false;
            if (playerInv == null || loot == null || resolveDef == null)
            {
                return false;
            }

            InventoryItem playerItem = playerInv.GetSlot(playerSlot);
            if (playerItem == null || playerItem.Amount <= 0)
            {
                return false;
            }

            ItemDef playerDef = resolveDef(playerItem.DefName);
            if (playerDef == null)
            {
                return false;
            }

            EnsureDistinctSlots(loot);
            int dstSlot = targetNpcSlot;
            if (dstSlot < 0)
            {
                // Prefer stacking onto an existing NPC stack if stackable, otherwise first free slot.
                if (!playerDef.Unique)
                {
                    for (int i = 0; i < loot.Count; i++)
                    {
                        InventoryItem cand = loot[i];
                        if (cand != null &&
                            string.Equals(cand.DefName, playerItem.DefName, StringComparison.OrdinalIgnoreCase) &&
                            (playerDef.MaxStack == 0 || cand.Amount + playerItem.Amount <= playerDef.MaxStack))
                        {
                            dstSlot = cand.Slot;
                            break;
                        }
                    }
                }

                if (dstSlot < 0)
                {
                    dstSlot = FirstFreeLootSlot(loot);
                }
            }

            if (dstSlot < 0 || dstSlot >= InventoryData.MaxSlots)
            {
                return false;
            }

            int npcIdx = IndexOfSlot(loot, dstSlot);
            if (npcIdx < 0)
            {
                float npcAfter = TotalWeightGrams(loot, resolveDef) + playerDef.WeightGrams * playerItem.Amount;
                if (npcAfter > npcMaxWeightGrams + 0.0001f)
                {
                    return false;
                }

                InventoryItem moved = new InventoryItem
                {
                    DefName = playerItem.DefName,
                    Slot = dstSlot,
                    Amount = playerItem.Amount,
                    Serial = playerItem.Serial,
                    Ammo = playerItem.Ammo
                };
                playerInv.RemoveFromSlot(playerSlot, playerItem.Amount);
                loot.Add(moved);
                return true;
            }

            InventoryItem npcExisting = loot[npcIdx];
            if (!playerDef.Unique &&
                string.Equals(npcExisting.DefName, playerItem.DefName, StringComparison.OrdinalIgnoreCase) &&
                (playerDef.MaxStack == 0 || npcExisting.Amount + playerItem.Amount <= playerDef.MaxStack))
            {
                float npcAfter = TotalWeightGrams(loot, resolveDef) + playerDef.WeightGrams * playerItem.Amount;
                if (npcAfter > npcMaxWeightGrams + 0.0001f)
                {
                    return false;
                }

                npcExisting.Amount += playerItem.Amount;
                playerInv.RemoveFromSlot(playerSlot, playerItem.Amount);
                return true;
            }

            // Occupied by a different item -> swap via NPC->Player path.
            return TryTransferNpcSlotToPlayer(playerInv, loot, dstSlot, playerSlot, resolveDef, out swapped, npcMaxWeightGrams);
        }

        /// <summary>
        /// Transfers as many loot stacks as fit, highest index first so removals stay valid.
        /// Returns the number of stacks moved.
        /// </summary>
        public static int TransferAll(
            InventoryData inventory,
            List<InventoryItem> loot,
            Func<string, ItemDef> resolveDef)
        {
            if (inventory == null || loot == null || resolveDef == null)
            {
                return 0;
            }

            int moved = 0;
            for (int i = loot.Count - 1; i >= 0; i--)
            {
                InventoryItem entry = loot[i];
                if (entry == null)
                {
                    continue;
                }

                ItemDef def = resolveDef(entry.DefName);
                if (TryTransfer(inventory, loot, i, def))
                {
                    moved++;
                }
            }

            return moved;
        }

        private static int AppendWeaponsAndReserveAmmo(
            List<InventoryItem> loot,
            IReadOnlyList<ItemDef> defs,
            IReadOnlyList<uint> carriedWeaponHashes,
            Random rng,
            Func<uint, int> maxClipResolver)
        {
            if (carriedWeaponHashes == null || carriedWeaponHashes.Count == 0)
            {
                return 0;
            }

            var seenWeaponNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int added = 0;
            for (int i = 0; i < carriedWeaponHashes.Count && added < MaxExtractedWeaponsPerBody; i++)
            {
                uint hash = carriedWeaponHashes[i];
                ItemDef weaponDef = ResolveWeaponItemDef(hash, defs);
                if (weaponDef == null || !seenWeaponNames.Add(weaponDef.Name))
                {
                    continue;
                }

                int maxClip = maxClipResolver != null ? maxClipResolver(hash) : 0;
                int magAmmo = RollRealisticMagazineAmmo(weaponDef, maxClip, rng);

                loot.Add(new InventoryItem
                {
                    DefName = weaponDef.Name,
                    Slot = -1,
                    Amount = 1,
                    Ammo = magAmmo
                });
                added++;

                string ammoDefName = WeaponAmmoSync.ResolveAmmoDefName(weaponDef);
                if (!string.IsNullOrEmpty(ammoDefName) && FindDefByName(defs, ammoDefName) != null)
                {
                    int reserve = RollReserveAmmoAmount(ammoDefName, rng);
                    if (reserve > 0)
                    {
                        AddOrStackLootItem(loot, ammoDefName, reserve, defs);
                    }
                }
            }

            return added;
        }

        private static int RollRoleCashAmount(NpcLootRole role, NpcSocioTier tier, bool isDeadTarget, Random rng)
        {
            switch (role)
            {
                case NpcLootRole.Police:
                    return rng.Next(20, 66);
                case NpcLootRole.GangCriminal:
                    return isDeadTarget ? rng.Next(30, 121) : rng.Next(50, 161);
                default:
                    switch (tier)
                    {
                        case NpcSocioTier.High:
                            return isDeadTarget ? rng.Next(70, 181) : rng.Next(110, 241);
                        case NpcSocioTier.Low:
                            return isDeadTarget ? rng.Next(10, 36) : rng.Next(18, 51);
                        default:
                            return isDeadTarget ? rng.Next(25, 81) : rng.Next(40, 111);
                    }
            }
        }

        private static void RollCivilianRoleItems(
            List<InventoryItem> loot,
            IReadOnlyList<ItemDef> defs,
            NpcSocioTier tier,
            bool isDeadTarget,
            Random rng)
        {
            switch (tier)
            {
                case NpcSocioTier.Low:
                    TryRollItem(loot, defs, "phone", chance: 0.45, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "id_card", chance: 0.45, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "repair_kit", chance: 0.10, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "bandage", chance: 0.15, minAmt: 1, maxAmt: 1, rng);
                    RollConsumablesFromPool(loot, defs, new[] { "water", "snack", "burger" }, rng);
                    break;

                case NpcSocioTier.High:
                    TryRollItem(loot, defs, "phone", chance: 0.90, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "id_card", chance: 0.65, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "car_key", chance: isDeadTarget ? 0.25 : 0.45, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "briefcase", chance: isDeadTarget ? 0.20 : 0.40, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "business_keycard", chance: isDeadTarget ? 0.15 : 0.25, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "apartment_key", chance: 0.15, minAmt: 1, maxAmt: 1, rng);
                    RollConsumablesFromPool(loot, defs, new[] { "coffee", "energy_drink", "water" }, rng);
                    break;

                default: // Mid (or fallback)
                    TryRollItem(loot, defs, "phone", chance: 0.70, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "id_card", chance: 0.60, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "car_key", chance: isDeadTarget ? 0.20 : 0.35, minAmt: 1, maxAmt: 1, rng);
                    TryRollItem(loot, defs, "painkillers", chance: 0.15, minAmt: 1, maxAmt: 1, rng);
                    RollConsumablesFromPool(loot, defs, new[] { "water", "coffee", "burger", "snack", "energy_drink" }, rng);
                    break;
            }
        }

        private static void RollConsumablesFromPool(
            List<InventoryItem> loot,
            IReadOnlyList<ItemDef> defs,
            string[] candidates,
            Random rng)
        {
            var available = new List<string>(candidates.Length);
            for (int i = 0; i < candidates.Length; i++)
            {
                if (FindDefByName(defs, candidates[i]) != null)
                {
                    available.Add(candidates[i]);
                }
            }

            if (available.Count == 0)
            {
                return;
            }

            int picks = rng.Next(1, Math.Min(2, available.Count) + 1);
            for (int p = 0; p < picks; p++)
            {
                int swap = p + rng.Next(available.Count - p);
                string tmp = available[p];
                available[p] = available[swap];
                available[swap] = tmp;

                AddOrStackLootItem(loot, available[p], rng.Next(1, 3), defs);
            }
        }

        private static void TryRollItem(
            List<InventoryItem> loot,
            IReadOnlyList<ItemDef> defs,
            string defName,
            double chance,
            int minAmt,
            int maxAmt,
            Random rng)
        {
            if (FindDefByName(defs, defName) == null)
            {
                return;
            }

            if (rng.NextDouble() < chance)
            {
                int amount = minAmt >= maxAmt ? minAmt : rng.Next(minAmt, maxAmt + 1);
                if (amount > 0)
                {
                    AddOrStackLootItem(loot, defName, amount, defs);
                }
            }
        }

        private static void AddOrStackLootItem(
            List<InventoryItem> loot,
            string defName,
            int amount,
            IReadOnlyList<ItemDef> defs)
        {
            if (amount <= 0 || string.IsNullOrWhiteSpace(defName))
            {
                return;
            }

            ItemDef def = FindDefByName(defs, defName);
            if (def != null && !def.Unique)
            {
                for (int i = 0; i < loot.Count; i++)
                {
                    InventoryItem existing = loot[i];
                    if (existing != null &&
                        string.Equals(existing.DefName, defName, StringComparison.OrdinalIgnoreCase))
                    {
                        existing.Amount += amount;
                        return;
                    }
                }
            }

            loot.Add(new InventoryItem
            {
                DefName = defName,
                Slot = -1,
                Amount = amount
            });
        }

        private static ItemDef FindDefByName(IReadOnlyList<ItemDef> defs, string name)
        {
            if (defs == null || string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            for (int i = 0; i < defs.Count; i++)
            {
                ItemDef def = defs[i];
                if (def != null && string.Equals(def.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return def;
                }
            }

            return null;
        }

        private static bool IsLootableType(string type)
        {
            if (string.IsNullOrEmpty(type))
            {
                return false;
            }

            return string.Equals(type, ItemDef.TypeItem, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, ItemDef.TypeConsumable, StringComparison.OrdinalIgnoreCase);
        }
    }
}
