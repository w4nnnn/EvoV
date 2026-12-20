using System;
using System.Collections.Generic;
using System.Linq;
using EvoV.AI;
using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.AI
{
    [Collection("InventoryWeightResolver")]
    public class NpcLootTests : IDisposable
    {
        private readonly List<ItemDef> _defs = new List<ItemDef>
        {
            new ItemDef { Name = "water", Label = "Bottled Water", WeightGrams = 500f, Type = ItemDef.TypeConsumable, MaxStack = 0 },
            new ItemDef { Name = "sandwich", Label = "Sandwich", WeightGrams = 250f, Type = ItemDef.TypeConsumable, MaxStack = 10 },
            new ItemDef { Name = "lockpick", Label = "Lockpick", WeightGrams = 30f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "radio", Label = "Handheld Radio", WeightGrams = 350f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "pistol", Label = "Pistol", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true },
            new ItemDef { Name = "ammo_pistol", Label = "Pistol Ammo", WeightGrams = 8f, Type = ItemDef.TypeAmmo }
        };

        public NpcLootTests()
        {
            InventoryData.SetWeightResolver(name =>
            {
                if (string.Equals(name, "heavy", StringComparison.OrdinalIgnoreCase))
                {
                    // Leaves 100g of budget: lockpick (30g) fits, water (500g) does not.
                    return InventoryData.MaxWeightGrams - 100f;
                }

                for (int i = 0; i < _defs.Count; i++)
                {
                    if (string.Equals(_defs[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return _defs[i].WeightGrams;
                    }
                }

                return 0f;
            });
        }

        public void Dispose()
        {
            InventoryData.SetWeightResolver(null);
        }

        private ItemDef Resolve(string name) => _defs.First(d => d.Name == name);

        private static NpcTrackedState Surrendered(long lockedUntil = 0) => new NpcTrackedState
        {
            PedHandle = 123,
            CurrentState = NpcBehaviorState.Surrendered,
            SurrenderLockedUntilMs = lockedUntil
        };

        [Fact]
        public void IsLootCandidate_RequiresSurrenderedInRange()
        {
            var state = Surrendered();
            Assert.True(NpcLootEvaluator.IsLootCandidate(state, NpcLootEvaluator.LootInteractRangeMeters, 1000));
            Assert.False(NpcLootEvaluator.IsLootCandidate(state, NpcLootEvaluator.LootInteractRangeMeters + 0.01f, 1000));
        }

        [Fact]
        public void IsLootCandidate_RejectsLiveCopCarriedAndIdle_AcceptsDeadCivilianAndDeadCop()
        {
            long now = 1000;
            var liveCop = Surrendered();
            liveCop.IsCop = true;
            Assert.False(NpcLootEvaluator.IsLootCandidate(liveCop, 1f, now));

            var deadCivilian = new NpcTrackedState
            {
                PedHandle = 200,
                CurrentState = NpcBehaviorState.Idle,
                IsDeadOrInjured = true
            };
            Assert.True(NpcLootEvaluator.IsLootCandidate(deadCivilian, NpcLootEvaluator.DeadBodyInteractRangeMeters, now));
            Assert.False(NpcLootEvaluator.IsLootCandidate(deadCivilian, NpcLootEvaluator.DeadBodyInteractRangeMeters + 0.01f, now));

            var deadCop = new NpcTrackedState
            {
                PedHandle = 201,
                CurrentState = NpcBehaviorState.Idle,
                IsCop = true,
                IsDeadOrInjured = true
            };
            Assert.True(NpcLootEvaluator.IsLootCandidate(deadCop, 1.5f, now));

            var carriedDead = new NpcTrackedState
            {
                PedHandle = 202,
                IsDeadOrInjured = true,
                IsBeingCarried = true
            };
            Assert.False(NpcLootEvaluator.IsLootCandidate(carriedDead, 1f, now));

            var carried = Surrendered();
            carried.IsBeingCarried = true;
            Assert.False(NpcLootEvaluator.IsLootCandidate(carried, 1f, now));

            var idle = new NpcTrackedState { CurrentState = NpcBehaviorState.Idle };
            Assert.False(NpcLootEvaluator.IsLootCandidate(idle, 1f, now));
        }

        [Fact]
        public void IsLootCandidate_IgnoresSurrenderLock()
        {
            long now = 1000;
            var locked = Surrendered(lockedUntil: now + 5000);
            Assert.True(NpcLootEvaluator.IsLootCandidate(locked, 1f, now));
        }

        [Fact]
        public void GenerateLoot_OnlyConsumableAndItemTypes()
        {
            var rng = new Random(1234);
            for (int run = 0; run < 50; run++)
            {
                List<InventoryItem> loot = NpcLootEvaluator.GenerateLoot(_defs, rng);
                Assert.InRange(loot.Count, 1, 3);
                foreach (InventoryItem entry in loot)
                {
                    ItemDef def = Resolve(entry.DefName);
                    Assert.True(def.Type == ItemDef.TypeConsumable || def.Type == ItemDef.TypeItem,
                        $"Unexpected type '{def.Type}' looted");
                    Assert.InRange(entry.Amount, 1, 2);
                }
            }
        }

        [Fact]
        public void GenerateLoot_PicksDistinctItems()
        {
            var rng = new Random(7);
            List<InventoryItem> loot = NpcLootEvaluator.GenerateLoot(_defs, rng);
            Assert.Equal(loot.Count, loot.Select(x => x.DefName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        [Fact]
        public void GenerateLoot_DeterministicForSameSeed()
        {
            var a = NpcLootEvaluator.GenerateLoot(_defs, new Random(99));
            var b = NpcLootEvaluator.GenerateLoot(_defs, new Random(99));
            Assert.Equal(a.Select(x => (x.DefName, x.Amount)), b.Select(x => (x.DefName, x.Amount)));
        }

        [Fact]
        public void GenerateLoot_EmptyWhenNoLootableDefs()
        {
            var onlyWeapons = new List<ItemDef>
            {
                new ItemDef { Name = "pistol", Type = ItemDef.TypeWeapon, Unique = true },
                new ItemDef { Name = "ammo", Type = ItemDef.TypeAmmo },
                new ItemDef { Name = ItemDef.NameCash, Type = ItemDef.TypeItem }
            };
            Assert.Empty(NpcLootEvaluator.GenerateLoot(onlyWeapons, new Random(1)));
        }

        [Fact]
        public void GenerateLoot_NeverRollsCashFromRandomPool()
        {
            var defsWithCash = new List<ItemDef>(_defs)
            {
                new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0 }
            };

            var rng = new Random(42);
            for (int run = 0; run < 100; run++)
            {
                List<InventoryItem> loot = NpcLootEvaluator.GenerateLoot(defsWithCash, rng);
                Assert.DoesNotContain(loot, x => ItemDef.IsCashName(x.DefName));
            }
        }

        [Fact]
        public void TryTransfer_MovesStackIntoInventory()
        {
            var inventory = new InventoryData();
            var loot = new List<InventoryItem> { new InventoryItem { DefName = "water", Amount = 2 } };

            Assert.True(NpcLootEvaluator.TryTransfer(inventory, loot, 0, Resolve("water")));
            Assert.Empty(loot);
            Assert.Equal(2, inventory.GetSlot(0)?.Amount);
        }

        [Fact]
        public void TryTransfer_RejectedWhenInventoryFull()
        {
            var inventory = new InventoryData();
            ItemDef heavy = new ItemDef { Name = "heavy", WeightGrams = InventoryData.MaxWeightGrams };
            inventory.AddItem(heavy, 1);

            var loot = new List<InventoryItem> { new InventoryItem { DefName = "water", Amount = 1 } };
            Assert.False(NpcLootEvaluator.TryTransfer(inventory, loot, 0, Resolve("water")));
            Assert.Single(loot); // untouched
        }

        [Fact]
        public void TryTransfer_RejectedForBadIndex()
        {
            var inventory = new InventoryData();
            var loot = new List<InventoryItem>();
            Assert.False(NpcLootEvaluator.TryTransfer(inventory, loot, 0, Resolve("water")));
        }

        [Fact]
        public void TransferAll_MovesWhatFitsAndReportsCount()
        {
            var inventory = new InventoryData();
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "water", Amount = 1 },
                new InventoryItem { DefName = "sandwich", Amount = 2 },
                new InventoryItem { DefName = "lockpick", Amount = 1 }
            };

            int moved = NpcLootEvaluator.TransferAll(inventory, loot, Resolve);

            Assert.Equal(3, moved);
            Assert.Empty(loot);
        }

        [Fact]
        public void TransferAll_PartialWhenWeightExceeded()
        {
            var inventory = new InventoryData();
            // Fill up most of the weight budget.
            ItemDef heavy = new ItemDef { Name = "heavy", WeightGrams = InventoryData.MaxWeightGrams - 100f };
            inventory.AddItem(heavy, 1);

            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "water", Amount = 1 },   // 500g -> won't fit
                new InventoryItem { DefName = "lockpick", Amount = 1 } // 30g -> fits
            };

            Func<string, ItemDef> resolve = name =>
                name == "heavy" ? heavy : _defs.First(d => d.Name == name);

            int moved = NpcLootEvaluator.TransferAll(inventory, loot, resolve);

            Assert.Equal(1, moved);
            Assert.Single(loot);
            Assert.Equal("water", loot[0].DefName);
        }

        [Fact]
        public void TwoWayTransfer_MovesPlayerToNpcAndNpcToSpecificPlayerSlot()
        {
            var inventory = new InventoryData();
            inventory.TryAddToSlot(Resolve("pistol"), 4, 1, "ser-1", 12);
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "water", Slot = 2, Amount = 1 }
            };

            // Player slot 4 -> NPC slot 10.
            Assert.True(NpcLootEvaluator.TryTransferPlayerSlotToNpc(inventory, loot, 4, 10, Resolve, out bool swappedOut));
            Assert.False(swappedOut);
            Assert.Null(inventory.GetSlot(4));
            InventoryItem movedToNpc = NpcLootEvaluator.GetLootAtSlot(loot, 10);
            Assert.NotNull(movedToNpc);
            Assert.Equal("pistol", movedToNpc.DefName);
            Assert.Equal(12, movedToNpc.Ammo);

            // NPC slot 2 -> Player slot 19.
            Assert.True(NpcLootEvaluator.TryTransferNpcSlotToPlayer(inventory, loot, 2, 19, Resolve, out bool swappedIn));
            Assert.False(swappedIn);
            Assert.Null(NpcLootEvaluator.GetLootAtSlot(loot, 2));
            Assert.Equal("water", inventory.GetSlot(19)?.DefName);
        }

        [Fact]
        public void TwoWayTransfer_SwapsOccupiedSlotsAndRespectsNpcWeightLimit()
        {
            var inventory = new InventoryData();
            inventory.TryAddToSlot(Resolve("lockpick"), 0, 1);
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "radio", Slot = 1, Amount = 1 }
            };

            // Drag NPC slot 1 (radio) onto Player slot 0 (lockpick) -> swaps slots.
            Assert.True(NpcLootEvaluator.TryTransferNpcSlotToPlayer(inventory, loot, 1, 0, Resolve, out bool swapped));
            Assert.True(swapped);
            Assert.Equal("radio", inventory.GetSlot(0)?.DefName);
            Assert.Equal("lockpick", NpcLootEvaluator.GetLootAtSlot(loot, 1)?.DefName);

            // Reject Player -> NPC when exceeding NPC weight cap (15 kg).
            ItemDef superHeavy = new ItemDef { Name = "crate", WeightGrams = 16000f, Type = ItemDef.TypeItem };
            inventory.TryAddToSlot(superHeavy, 5, 1);
            Assert.False(NpcLootEvaluator.TryTransferPlayerSlotToNpc(
                inventory,
                loot,
                5,
                12,
                n => n == "crate" ? superHeavy : Resolve(n),
                out _));
            Assert.NotNull(inventory.GetSlot(5));
        }

        [Fact]
        public void MoveNpcSlot_RearrangesAndStacksInsideNpcGrid()
        {
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "sandwich", Slot = 0, Amount = 2 },
                new InventoryItem { DefName = "sandwich", Slot = 5, Amount = 3 }
            };

            Assert.True(NpcLootEvaluator.MoveNpcSlot(loot, 0, 5, Resolve));
            Assert.Single(loot);
            Assert.Equal(5, NpcLootEvaluator.GetLootAtSlot(loot, 5)?.Amount);

            Assert.True(NpcLootEvaluator.MoveNpcSlot(loot, 5, 28, Resolve));
            Assert.Equal(5, NpcLootEvaluator.GetLootAtSlot(loot, 28)?.Amount);
        }

        private static List<ItemDef> CreateBodyCatalog() => new List<ItemDef>
        {
            new ItemDef { Name = "pistol", Label = "Pistol", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true, MaxStack = 1, WeaponHash = 0x1B06D571U },
            new ItemDef { Name = "microsmg", Label = "Micro SMG", WeightGrams = 2800f, Type = ItemDef.TypeWeapon, Unique = true, MaxStack = 1, WeaponHash = 0x13532244U },
            new ItemDef { Name = "carbine", Label = "Carbine Rifle", WeightGrams = 3400f, Type = ItemDef.TypeWeapon, Unique = true, MaxStack = 1, WeaponHash = 0x83BF0278U },
            new ItemDef { Name = "pumpshotgun", Label = "Pump Shotgun", WeightGrams = 3200f, Type = ItemDef.TypeWeapon, Unique = true, MaxStack = 1, WeaponHash = 0x1D073A89U },
            new ItemDef { Name = "bat", Label = "Baseball Bat", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true, MaxStack = 1, WeaponHash = 0x958A4A8FU },
            new ItemDef { Name = "ammo_pistol", Label = "Pistol Ammo", WeightGrams = 8f, Type = ItemDef.TypeAmmo },
            new ItemDef { Name = "ammo_smg", Label = "SMG Ammo", WeightGrams = 9f, Type = ItemDef.TypeAmmo },
            new ItemDef { Name = "ammo_rifle", Label = "Rifle Ammo", WeightGrams = 12f, Type = ItemDef.TypeAmmo },
            new ItemDef { Name = "ammo_shotgun", Label = "Shotgun Ammo", WeightGrams = 20f, Type = ItemDef.TypeAmmo },
            new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem },
            new ItemDef { Name = ItemDef.NameDirtyMoney, Label = "Dirty Money", WeightGrams = 0f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "handcuffs", Label = "Handcuffs", WeightGrams = 400f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "radio", Label = "Handheld Radio", WeightGrams = 350f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "bandage", Label = "Bandage", WeightGrams = 60f, Type = ItemDef.TypeConsumable },
            new ItemDef { Name = "armor", Label = "Body Armor", WeightGrams = 4200f, Type = ItemDef.TypeConsumable },
            new ItemDef { Name = "lockpick", Label = "Lockpick", WeightGrams = 30f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "painkillers", Label = "Painkillers", WeightGrams = 80f, Type = ItemDef.TypeConsumable },
            new ItemDef { Name = "phone", Label = "Phone", WeightGrams = 200f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "id_card", Label = "ID Card", WeightGrams = 10f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "water", Label = "Bottled Water", WeightGrams = 500f, Type = ItemDef.TypeConsumable },
            new ItemDef { Name = "snack", Label = "Snack", WeightGrams = 100f, Type = ItemDef.TypeConsumable },
            new ItemDef { Name = "coffee", Label = "Coffee", WeightGrams = 250f, Type = ItemDef.TypeConsumable }
        };

        [Fact]
        public void IsDeadBodyLootCandidate_ChecksAllGuards()
        {
            Assert.True(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: true, isDeadOrInjured: true, isBeingCarried: false, isInVehicle: false, isExhausted: false, distanceMeters: 1.8f));

            Assert.False(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: false, isDeadOrInjured: true, isBeingCarried: false, isInVehicle: false, isExhausted: false, distanceMeters: 1.0f));
            Assert.False(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: true, isDeadOrInjured: false, isBeingCarried: false, isInVehicle: false, isExhausted: false, distanceMeters: 1.0f));
            Assert.False(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: true, isDeadOrInjured: true, isBeingCarried: true, isInVehicle: false, isExhausted: false, distanceMeters: 1.0f));
            Assert.False(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: true, isDeadOrInjured: true, isBeingCarried: false, isInVehicle: true, isExhausted: false, distanceMeters: 1.0f));
            Assert.False(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: true, isDeadOrInjured: true, isBeingCarried: false, isInVehicle: false, isExhausted: true, distanceMeters: 1.0f));
            Assert.False(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: true, isDeadOrInjured: true, isBeingCarried: false, isInVehicle: false, isExhausted: false, distanceMeters: 1.81f));
            Assert.False(NpcLootEvaluator.IsDeadBodyLootCandidate(
                pedExists: true, isDeadOrInjured: true, isBeingCarried: false, isInVehicle: false, isExhausted: false, distanceMeters: float.NaN));
        }

        [Fact]
        public void MatchesLootTarget_DetectsRecycledHandle()
        {
            Assert.True(NpcLootEvaluator.MatchesLootTarget(exists: true, expectedModelHash: 0x5E3DA4A4, currentModelHash: 0x5E3DA4A4));
            Assert.False(NpcLootEvaluator.MatchesLootTarget(exists: true, expectedModelHash: 0x5E3DA4A4, currentModelHash: 0x11223344));
            Assert.False(NpcLootEvaluator.MatchesLootTarget(exists: false, expectedModelHash: 0x5E3DA4A4, currentModelHash: 0x5E3DA4A4));
        }

        [Fact]
        public void ClassifyRole_MapsPoliceGangCivilian()
        {
            Assert.Equal(NpcLootRole.Police, NpcLootEvaluator.ClassifyRole(isCop: true, isGangOrSecurity: false));
            Assert.Equal(NpcLootRole.Police, NpcLootEvaluator.ClassifyRole(isCop: true, isGangOrSecurity: true));
            Assert.Equal(NpcLootRole.GangCriminal, NpcLootEvaluator.ClassifyRole(isCop: false, isGangOrSecurity: true));
            Assert.Equal(NpcLootRole.Civilian, NpcLootEvaluator.ClassifyRole(isCop: false, isGangOrSecurity: false));
        }

        [Fact]
        public void ResolveWeaponItemDef_MatchesExactAndFallbackHashes()
        {
            List<ItemDef> catalog = CreateBodyCatalog();

            Assert.Equal("pistol", NpcLootEvaluator.ResolveWeaponItemDef(0x1B06D571U, catalog)?.Name);
            Assert.Equal("carbine", NpcLootEvaluator.ResolveWeaponItemDef(0x83BF0278U, catalog)?.Name);
            // LSPD Combat Pistol fallback -> pistol
            Assert.Equal("pistol", NpcLootEvaluator.ResolveWeaponItemDef(0x5EF9FEC4U, catalog)?.Name);
            // Nightstick fallback -> bat
            Assert.Equal("bat", NpcLootEvaluator.ResolveWeaponItemDef(0x678B81B1U, catalog)?.Name);
            // Unarmed -> null
            Assert.Null(NpcLootEvaluator.ResolveWeaponItemDef(WeaponAmmoSync.UnarmedWeaponHash, catalog));
            Assert.Null(NpcLootEvaluator.ResolveWeaponItemDef(0U, catalog));
        }

        [Fact]
        public void GenerateBodyLoot_Police_MapsRealWeaponWithMagAndReserveAmmo_AndRoleItems()
        {
            List<ItemDef> catalog = CreateBodyCatalog();
            bool sawHandcuffs = false;
            bool sawRadio = false;
            bool sawBandage = false;
            bool sawArmor = false;

            for (int seed = 1; seed <= 80; seed++)
            {
                List<InventoryItem> loot = NpcLootEvaluator.GenerateBodyLoot(
                    catalog,
                    NpcLootRole.Police,
                    NpcSocioTier.Mid,
                    carriedWeaponHashes: new[] { 0x5EF9FEC4U }, // Combat Pistol -> pistol
                    existingPedMoney: 0,
                    cashAlreadyExtracted: false,
                    new Random(seed),
                    maxClipResolver: _ => 12);

                InventoryItem pistol = loot.FirstOrDefault(x => x.DefName == "pistol");
                Assert.NotNull(pistol);
                Assert.InRange(pistol.Ammo, 6, 12);

                InventoryItem ammo = loot.FirstOrDefault(x => x.DefName == "ammo_pistol");
                Assert.NotNull(ammo);
                Assert.InRange(ammo.Amount, 12, 24);

                InventoryItem cash = loot.FirstOrDefault(x => x.DefName == ItemDef.NameCash);
                Assert.NotNull(cash);
                Assert.InRange(cash.Amount, 20, 65);

                sawHandcuffs |= loot.Any(x => x.DefName == "handcuffs");
                sawRadio |= loot.Any(x => x.DefName == "radio");
                sawBandage |= loot.Any(x => x.DefName == "bandage");
                sawArmor |= loot.Any(x => x.DefName == "armor");
            }

            Assert.True(sawHandcuffs);
            Assert.True(sawRadio);
            Assert.True(sawBandage);
            Assert.True(sawArmor);

            // Fallback service pistol when GTA stripped weapons on death
            List<InventoryItem> unarmedCopLoot = NpcLootEvaluator.GenerateBodyLoot(
                catalog,
                NpcLootRole.Police,
                NpcSocioTier.Mid,
                carriedWeaponHashes: Array.Empty<uint>(),
                existingPedMoney: 0,
                cashAlreadyExtracted: false,
                new Random(42));
            Assert.Contains(unarmedCopLoot, x => x.DefName == "pistol" && x.Ammo > 0);
            Assert.Contains(unarmedCopLoot, x => x.DefName == "ammo_pistol" && x.Amount > 0);
        }

        [Fact]
        public void GenerateBodyLoot_GangCriminal_IncludesWeaponAmmoDirtyMoneyAndCrimeGear()
        {
            List<ItemDef> catalog = CreateBodyCatalog();
            bool sawDirtyMoney = false;
            bool sawLockpick = false;
            bool sawPainkillers = false;

            for (int seed = 1; seed <= 50; seed++)
            {
                List<InventoryItem> loot = NpcLootEvaluator.GenerateBodyLoot(
                    catalog,
                    NpcLootRole.GangCriminal,
                    NpcSocioTier.HostileGang,
                    carriedWeaponHashes: new[] { 0x13532244U }, // MicroSMG
                    existingPedMoney: 0,
                    cashAlreadyExtracted: false,
                    new Random(seed));

                InventoryItem smg = loot.FirstOrDefault(x => x.DefName == "microsmg");
                Assert.NotNull(smg);
                Assert.InRange(smg.Ammo, 10, 16);

                InventoryItem ammo = loot.FirstOrDefault(x => x.DefName == "ammo_smg");
                Assert.NotNull(ammo);
                Assert.InRange(ammo.Amount, 20, 45);

                sawDirtyMoney |= loot.Any(x => x.DefName == ItemDef.NameDirtyMoney && x.Amount >= 50);
                sawLockpick |= loot.Any(x => x.DefName == "lockpick");
                sawPainkillers |= loot.Any(x => x.DefName == "painkillers");
            }

            Assert.True(sawDirtyMoney);
            Assert.True(sawLockpick);
            Assert.True(sawPainkillers);
        }

        [Fact]
        public void GenerateBodyLoot_Civilian_IncludesCashPhoneIdCardAndConsumables_RespectsCashExtracted()
        {
            List<ItemDef> catalog = CreateBodyCatalog();
            bool sawPhone = false;
            bool sawIdCard = false;
            bool sawConsumable = false;

            for (int seed = 1; seed <= 40; seed++)
            {
                List<InventoryItem> loot = NpcLootEvaluator.GenerateBodyLoot(
                    catalog,
                    NpcLootRole.Civilian,
                    NpcSocioTier.High,
                    carriedWeaponHashes: Array.Empty<uint>(),
                    existingPedMoney: 0,
                    cashAlreadyExtracted: false,
                    new Random(seed));

                InventoryItem cash = loot.FirstOrDefault(x => x.DefName == ItemDef.NameCash);
                Assert.NotNull(cash);
                Assert.InRange(cash.Amount, 70, 180);

                sawPhone |= loot.Any(x => x.DefName == "phone");
                sawIdCard |= loot.Any(x => x.DefName == "id_card");
                sawConsumable |= loot.Any(x => x.DefName == "water" || x.DefName == "snack" || x.DefName == "coffee");
            }

            Assert.True(sawPhone);
            Assert.True(sawIdCard);
            Assert.True(sawConsumable);

            // Already extorted while alive -> no cash generated again on death
            List<InventoryItem> extortedLoot = NpcLootEvaluator.GenerateBodyLoot(
                catalog,
                NpcLootRole.Civilian,
                NpcSocioTier.High,
                carriedWeaponHashes: Array.Empty<uint>(),
                existingPedMoney: 100,
                cashAlreadyExtracted: true,
                new Random(10));
            Assert.DoesNotContain(extortedLoot, x => ItemDef.IsCashName(x.DefName));
        }

        [Fact]
        public void GenerateBodyLoot_WeaponAndReserveAmmo_SyncsCleanlyWithLiveSyncAmmo()
        {
            List<ItemDef> catalog = CreateBodyCatalog();
            ItemDef ResolveBody(string name) => catalog.First(d => d.Name == name);

            List<InventoryItem> loot = NpcLootEvaluator.GenerateBodyLoot(
                catalog,
                NpcLootRole.Police,
                NpcSocioTier.Mid,
                carriedWeaponHashes: new[] { 0x83BF0278U }, // Carbine
                existingPedMoney: 0,
                cashAlreadyExtracted: false,
                new Random(7),
                maxClipResolver: _ => 30);

            var playerInv = new InventoryData();
            int moved = NpcLootEvaluator.TransferAll(playerInv, loot, ResolveBody);
            Assert.True(moved >= 2);

            InventoryItem carbineItem = Enumerable.Range(0, InventoryData.MaxSlots)
                .Select(playerInv.GetSlot)
                .First(x => x != null && x.DefName == "carbine");
            int expectedMag = carbineItem.Ammo;
            int expectedReserve = playerInv.GetTotalAmount("ammo_rifle");
            Assert.True(expectedMag > 0);
            Assert.True(expectedReserve > 0);

            WeaponAmmoSync.PrepareEquip(
                carbineItem,
                maxClip: 30,
                maxTotal: 9999,
                playerInv,
                ResolveBody("ammo_rifle"),
                out int clip,
                out int pedTotal,
                out int pedReserve);

            Assert.Equal(expectedMag, clip);
            Assert.Equal(expectedReserve, pedReserve);
            Assert.Equal(expectedMag + expectedReserve, pedTotal);
        }

        [Fact]
        public void ResolveOrReuseLootRecord_SurrenderedSearchedThenDies_PreventsDoubleLoot()
        {
            List<ItemDef> catalog = CreateBodyCatalog();
            const int pedHandle = 777;
            const int pedModel = 0x12345678;

            // Step 1: Surrendered NPC gets loot rolled while alive.
            NpcLootRecord aliveRecord = NpcLootEvaluator.ResolveOrReuseLootRecord(
                existing: null,
                handle: pedHandle,
                currentModelHash: pedModel,
                isDeadTarget: false,
                role: NpcLootRole.Civilian,
                socioTier: NpcSocioTier.Mid,
                defs: catalog,
                carriedWeaponHashes: Array.Empty<uint>(),
                existingPedMoney: 45,
                cashAlreadyExtracted: false,
                new Random(11));

            Assert.NotEmpty(aliveRecord.Items);
            Assert.False(aliveRecord.IsExhausted);

            // Step 2: Player searches and empties the bag.
            aliveRecord.HasBeenSearched = true;
            aliveRecord.Items.Clear();
            Assert.True(aliveRecord.IsExhausted);

            // Step 3: Same NPC dies -> reuses exact same record, no double-loot!
            NpcLootRecord deadRecord = NpcLootEvaluator.ResolveOrReuseLootRecord(
                existing: aliveRecord,
                handle: pedHandle,
                currentModelHash: pedModel,
                isDeadTarget: true,
                role: NpcLootRole.Civilian,
                socioTier: NpcSocioTier.Mid,
                defs: catalog,
                carriedWeaponHashes: new[] { 0x1B06D571U },
                existingPedMoney: 45,
                cashAlreadyExtracted: true,
                new Random(22));

            Assert.Same(aliveRecord, deadRecord);
            Assert.Empty(deadRecord.Items);
            Assert.True(deadRecord.IsExhausted);
        }

        [Fact]
        public void ResolveOrReuseLootRecord_RecycledHandleWithDifferentModelHash_GeneratesFreshLoot()
        {
            List<ItemDef> catalog = CreateBodyCatalog();
            var staleRecord = new NpcLootRecord
            {
                Handle = 888,
                ModelHash = 0x11111111,
                HasBeenSearched = true,
                Items = new List<InventoryItem>()
            };
            Assert.True(staleRecord.IsExhausted);

            NpcLootRecord fresh = NpcLootEvaluator.ResolveOrReuseLootRecord(
                existing: staleRecord,
                handle: 888,
                currentModelHash: 0x22222222,
                isDeadTarget: true,
                role: NpcLootRole.Police,
                socioTier: NpcSocioTier.Mid,
                defs: catalog,
                carriedWeaponHashes: new[] { 0x1B06D571U },
                existingPedMoney: 0,
                cashAlreadyExtracted: false,
                new Random(33));

            Assert.NotSame(staleRecord, fresh);
            Assert.Equal(0x22222222, fresh.ModelHash);
            Assert.False(fresh.IsExhausted);
            Assert.NotEmpty(fresh.Items);
        }

        [Fact]
        public void BodySearchProgress_CompletesAfterDuration()
        {
            Assert.InRange(BodySearchProgress.DefaultDurationMs, 2500L, 3000L);

            var progress = new BodySearchProgress();
            progress.Begin(targetHandle: 50, targetModelHash: 999, startX: 10f, startY: 20f, startZ: 30f, startPlayerHealth: 200, nowMs: 1000);

            Assert.True(progress.IsActive);
            Assert.True(progress.IsDeadBody);
            Assert.Equal(BodySearchProgress.DefaultDurationMs, progress.DurationMs);
            Assert.Equal(0f, progress.Progress);

            long halfTime = 1000 + BodySearchProgress.DefaultDurationMs / 2;
            BodySearchTickResult mid = progress.Tick(
                nowMs: halfTime, targetValid: true, playerX: 10.1f, playerY: 20.1f, playerZ: 30f,
                playerHealth: 200, playerMovingInput: false, playerAttacking: false,
                playerInVehicle: false, playerDeadOrRagdoll: false, isBlocked: false);
            Assert.Equal(BodySearchTickResult.InProgress, mid);
            Assert.InRange(progress.Progress, 0.49f, 0.51f);

            BodySearchTickResult done = progress.Tick(
                nowMs: 1000 + BodySearchProgress.DefaultDurationMs, targetValid: true, playerX: 10.1f, playerY: 20.1f, playerZ: 30f,
                playerHealth: 200, playerMovingInput: false, playerAttacking: false,
                playerInVehicle: false, playerDeadOrRagdoll: false, isBlocked: false);
            Assert.Equal(BodySearchTickResult.Completed, done);
            Assert.Equal(1f, progress.Progress);

            // Surrendered NPC search also tracks IsDeadBody = false and completes cleanly.
            var surrenderSearch = new BodySearchProgress();
            surrenderSearch.Begin(targetHandle: 51, targetModelHash: 1001, startX: 0f, startY: 0f, startZ: 0f, startPlayerHealth: 200, nowMs: 5000, isDeadBody: false);
            Assert.True(surrenderSearch.IsActive);
            Assert.False(surrenderSearch.IsDeadBody);
            Assert.Equal(BodySearchTickResult.Completed, surrenderSearch.Tick(
                nowMs: 5000 + BodySearchProgress.DefaultDurationMs, targetValid: true, playerX: 0f, playerY: 0f, playerZ: 0f,
                playerHealth: 200, playerMovingInput: false, playerAttacking: false,
                playerInVehicle: false, playerDeadOrRagdoll: false, isBlocked: false));
        }

        [Fact]
        public void ShouldPruneLootRecord_KeepsLootedBodiesUntilDespawnOrModelChange()
        {
            const int modelHash = 0x5E3DA4A4;
            var lootedDeadBody = new NpcLootRecord
            {
                Handle = 500,
                ModelHash = modelHash,
                WasDeadAtGeneration = true,
                HasBeenSearched = true,
                Items = new List<InventoryItem>()
            };

            // Player walked far away (no longer tracked in NpcRegistry), but corpse still exists with same model -> MUST NOT prune!
            Assert.False(NpcLootEvaluator.ShouldPruneLootRecord(
                lootedDeadBody,
                pedExists: true,
                currentModelHash: modelHash,
                isDeadOrInjured: true,
                isTrackedSurrendered: false,
                isActiveTarget: false));

            // Engine despawned corpse (!pedExists) -> MUST prune.
            Assert.True(NpcLootEvaluator.ShouldPruneLootRecord(
                lootedDeadBody,
                pedExists: false,
                currentModelHash: 0,
                isDeadOrInjured: false,
                isTrackedSurrendered: false,
                isActiveTarget: false));

            // Handle recycled to a different ped model -> MUST prune.
            Assert.True(NpcLootEvaluator.ShouldPruneLootRecord(
                lootedDeadBody,
                pedExists: true,
                currentModelHash: 0x11223344,
                isDeadOrInjured: true,
                isTrackedSurrendered: false,
                isActiveTarget: false));

            // Surrendered NPC that was searched and later stopped surrendering / left registry -> MUST NOT prune while ped exists.
            var searchedLiveNpc = new NpcLootRecord
            {
                Handle = 501,
                ModelHash = modelHash,
                WasDeadAtGeneration = false,
                HasBeenSearched = true,
                Items = new List<InventoryItem>()
            };
            Assert.False(NpcLootEvaluator.ShouldPruneLootRecord(
                searchedLiveNpc,
                pedExists: true,
                currentModelHash: modelHash,
                isDeadOrInjured: false,
                isTrackedSurrendered: false,
                isActiveTarget: false));

            // Unsearched pre-generated surrendered NPC who fled / left registry -> safe to prune.
            var unsearchedLiveNpc = new NpcLootRecord
            {
                Handle = 502,
                ModelHash = modelHash,
                WasDeadAtGeneration = false,
                HasBeenSearched = false,
                Items = new List<InventoryItem> { new InventoryItem { DefName = "water", Amount = 1 } }
            };
            Assert.True(NpcLootEvaluator.ShouldPruneLootRecord(
                unsearchedLiveNpc,
                pedExists: true,
                currentModelHash: modelHash,
                isDeadOrInjured: false,
                isTrackedSurrendered: false,
                isActiveTarget: false));

            // Active open or searching target -> NEVER prune.
            Assert.False(NpcLootEvaluator.ShouldPruneLootRecord(
                unsearchedLiveNpc,
                pedExists: false,
                currentModelHash: 0,
                isDeadOrInjured: false,
                isTrackedSurrendered: false,
                isActiveTarget: true));
        }

        [Fact]
        public void BodySearchProgress_CancelsOnMovementAttackDamageOrInvalidTarget()
        {
            // Movement input
            var p1 = new BodySearchProgress();
            p1.Begin(50, 999, 0f, 0f, 0f, 200, 1000);
            Assert.Equal(BodySearchTickResult.Cancelled, p1.Tick(1200, true, 0f, 0f, 0f, 200, playerMovingInput: true, false, false, false, false));
            Assert.False(p1.IsActive);

            // Position delta exceeded
            var p2 = new BodySearchProgress();
            p2.Begin(50, 999, 0f, 0f, 0f, 200, 1000);
            Assert.Equal(BodySearchTickResult.Cancelled, p2.Tick(1200, true, 0.6f, 0f, 0f, 200, false, false, false, false, false));

            // Attacking
            var p3 = new BodySearchProgress();
            p3.Begin(50, 999, 0f, 0f, 0f, 200, 1000);
            Assert.Equal(BodySearchTickResult.Cancelled, p3.Tick(1200, true, 0f, 0f, 0f, 200, false, playerAttacking: true, false, false, false));

            // Taking damage
            var p4 = new BodySearchProgress();
            p4.Begin(50, 999, 0f, 0f, 0f, 200, 1000);
            Assert.Equal(BodySearchTickResult.Cancelled, p4.Tick(1200, true, 0f, 0f, 0f, 185, false, false, false, false, false));

            // Target invalid / carried / Esc
            var p5 = new BodySearchProgress();
            p5.Begin(50, 999, 0f, 0f, 0f, 200, 1000);
            Assert.Equal(BodySearchTickResult.Cancelled, p5.Tick(1200, targetValid: false, 0f, 0f, 0f, 200, false, false, false, false, false));

            var p6 = new BodySearchProgress();
            p6.Begin(50, 999, 0f, 0f, 0f, 200, 1000);
            Assert.Equal(BodySearchTickResult.Cancelled, p6.Tick(1200, true, 0f, 0f, 0f, 200, false, false, false, false, false, cancelRequested: true));
        }

        [Fact]
        public void BodyLootWitness_TriggersOnceAndIntegratesWithCrimeWitnessEngine()
        {
            Assert.True(NpcLootEvaluator.ShouldTriggerBodyLootWitness(isDeadBody: true, alreadyReportedForBody: false, isStartingSearch: true));
            Assert.False(NpcLootEvaluator.ShouldTriggerBodyLootWitness(isDeadBody: true, alreadyReportedForBody: true, isStartingSearch: true));
            Assert.False(NpcLootEvaluator.ShouldTriggerBodyLootWitness(isDeadBody: false, alreadyReportedForBody: false, isStartingSearch: true));
            Assert.False(NpcLootEvaluator.ShouldTriggerBodyLootWitness(isDeadBody: true, alreadyReportedForBody: false, isStartingSearch: false));

            var snapshot = new SuspectAppearanceSnapshot(
                modelHash: 0x705E61F2U,
                maskDrawable: 0,
                topDrawable: 1,
                topTexture: 0,
                pantsDrawable: 2,
                pantsTexture: 0,
                hatProp: -1,
                glassesProp: -1,
                wasInVehicle: false,
                vehicleHandle: 0,
                vehicleModelHash: 0,
                vehiclePrimaryColor: 0,
                vehiclePlate: string.Empty);

            // Civilian witness with clear LOS -> registers active witness
            var civEngine = new CrimeWitnessAndBoloEngine();
            var civWitness = new WitnessCandidate(
                pedHandle: 301,
                x: 5f, y: 0f, z: 0f,
                isAlive: true,
                isCop: false,
                hasClearLos: true,
                distanceToCrimeMeters: 12f,
                isIntimidatedOrBroken: false);

            civEngine.ReportCrime(1000, CrimeEventKind.BodyLooting, 0f, 0f, 0f, snapshot, new[] { civWitness }, enableWanted: true);
            Assert.Equal(1, civEngine.ActiveWitnessCount);
            Assert.Equal(301, civEngine.ActiveWitnessPedHandle);

            // Police officer with clear LOS -> immediate HotPursuit (1 star)
            var copEngine = new CrimeWitnessAndBoloEngine();
            var copWitness = new WitnessCandidate(
                pedHandle: 401,
                x: 8f, y: 0f, z: 0f,
                isAlive: true,
                isCop: true,
                hasClearLos: true,
                distanceToCrimeMeters: 15f,
                isIntimidatedOrBroken: false);

            copEngine.ReportCrime(1000, CrimeEventKind.BodyLooting, 0f, 0f, 0f, snapshot, new[] { copWitness }, enableWanted: true);
            Assert.Equal(BoloPhase.HotPursuit, copEngine.CurrentBoloPhase);
        }

        [Fact]
        public void GenerateSurrenderedLoot_ScalesByRoleAndSocioTier_AndExcludesPoliceGearOnCivilians()
        {
            List<ItemDef> catalog = CreateBodyCatalog();
            catalog.Add(new ItemDef { Name = "car_key", Label = "Car Key", WeightGrams = 40f, Type = ItemDef.TypeItem });
            catalog.Add(new ItemDef { Name = "briefcase", Label = "Briefcase", WeightGrams = 2500f, Type = ItemDef.TypeItem });
            catalog.Add(new ItemDef { Name = "business_keycard", Label = "Business Keycard", WeightGrams = 15f, Type = ItemDef.TypeItem });
            catalog.Add(new ItemDef { Name = "apartment_key", Label = "Apartment Key", WeightGrams = 30f, Type = ItemDef.TypeItem });
            catalog.Add(new ItemDef { Name = "repair_kit", Label = "Repair Kit", WeightGrams = 2200f, Type = ItemDef.TypeItem });
            catalog.Add(new ItemDef { Name = "burger", Label = "Burger", WeightGrams = 300f, Type = ItemDef.TypeConsumable, Useable = true, HealAmount = 20 });
            catalog.Add(new ItemDef { Name = "energy_drink", Label = "Energy Drink", WeightGrams = 350f, Type = ItemDef.TypeConsumable, Useable = true, HealAmount = 10 });

            bool sawHighBriefcase = false;
            bool sawHighCarKey = false;

            for (int seed = 1; seed <= 40; seed++)
            {
                List<InventoryItem> low = NpcLootEvaluator.GenerateSurrenderedLoot(
                    catalog, NpcLootRole.Civilian, NpcSocioTier.Low, Array.Empty<uint>(), 0, false, new Random(seed));
                InventoryItem lowCash = low.FirstOrDefault(x => x.DefName == ItemDef.NameCash);
                Assert.NotNull(lowCash);
                Assert.InRange(lowCash.Amount, 18, 50);
                Assert.DoesNotContain(low, x => x.DefName == "handcuffs" || x.DefName == "armor" || x.DefName == ItemDef.NameDirtyMoney);

                List<InventoryItem> high = NpcLootEvaluator.GenerateSurrenderedLoot(
                    catalog, NpcLootRole.Civilian, NpcSocioTier.High, Array.Empty<uint>(), 0, false, new Random(seed));
                InventoryItem highCash = high.FirstOrDefault(x => x.DefName == ItemDef.NameCash);
                Assert.NotNull(highCash);
                Assert.InRange(highCash.Amount, 110, 240);
                Assert.DoesNotContain(high, x => x.DefName == "handcuffs" || x.DefName == "armor" || x.DefName == ItemDef.NameDirtyMoney);

                sawHighBriefcase |= high.Any(x => x.DefName == "briefcase");
                sawHighCarKey |= high.Any(x => x.DefName == "car_key");
            }

            Assert.True(sawHighBriefcase);
            Assert.True(sawHighCarKey);

            // Armed GangCriminal surrendered extracts carried weapon once; dying later does not duplicate weapon.
            NpcLootRecord aliveGang = NpcLootEvaluator.ResolveOrReuseLootRecord(
                existing: null,
                handle: 901,
                currentModelHash: 0x55551111,
                isDeadTarget: false,
                role: NpcLootRole.GangCriminal,
                socioTier: NpcSocioTier.HostileGang,
                defs: catalog,
                carriedWeaponHashes: new[] { 0x1B06D571U },
                existingPedMoney: 0,
                cashAlreadyExtracted: false,
                new Random(7));

            Assert.True(aliveGang.WeaponExtracted);
            Assert.Equal(1, aliveGang.Items.Count(x => x.DefName == "pistol"));

            NpcLootRecord deadGang = NpcLootEvaluator.ResolveOrReuseLootRecord(
                existing: aliveGang,
                handle: 901,
                currentModelHash: 0x55551111,
                isDeadTarget: true,
                role: NpcLootRole.GangCriminal,
                socioTier: NpcSocioTier.HostileGang,
                defs: catalog,
                carriedWeaponHashes: new[] { 0x1B06D571U },
                existingPedMoney: 0,
                cashAlreadyExtracted: true,
                new Random(8));

            Assert.Same(aliveGang, deadGang);
            Assert.Equal(1, deadGang.Items.Count(x => x.DefName == "pistol"));
        }

        [Fact]
        public void BodySearchProgress_ResolveDurationMs_IsFasterForSurrenderedThanDeadBody()
        {
            Assert.Equal(BodySearchProgress.SurrenderedDurationMs, BodySearchProgress.ResolveDurationMs(isDeadBody: false));
            Assert.Equal(BodySearchProgress.DefaultDurationMs, BodySearchProgress.ResolveDurationMs(isDeadBody: true));
            Assert.True(BodySearchProgress.SurrenderedDurationMs < BodySearchProgress.DefaultDurationMs);
        }
    }
}
