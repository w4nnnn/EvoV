using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    [Collection("InventoryWeightResolver")]
    public class WeaponAmmoSyncTests
    {
        private static readonly ItemDef PistolDef = new ItemDef
        {
            Name = "pistol",
            Label = "Pistol",
            Type = ItemDef.TypeWeapon,
            Unique = true,
            Useable = true,
            MaxStack = 1,
            WeightGrams = 1100f
        };

        private static readonly ItemDef AmmoPistolDef = new ItemDef
        {
            Name = "ammo_pistol",
            Label = "Pistol Ammo",
            Type = ItemDef.TypeAmmo,
            Unique = false,
            Useable = false,
            MaxStack = 0,
            WeightGrams = 8f
        };

        [Theory]
        [InlineData("pistol", "ammo_pistol")]
        [InlineData("microsmg", "ammo_smg")]
        [InlineData("smg", "ammo_smg")]
        [InlineData("carbine", "ammo_rifle")]
        [InlineData("assaultrifle", "ammo_rifle")]
        [InlineData("sniperrifle", "ammo_rifle")]
        [InlineData("pumpshotgun", "ammo_shotgun")]
        [InlineData("knife", null)]
        [InlineData("stungun", null)]
        [InlineData("flashlight", null)]
        public void ResolveAmmoDefName_MapsFirearmsAndSkipsMelee(string weaponName, string expectedAmmo)
        {
            var def = new ItemDef { Name = weaponName, Type = ItemDef.TypeWeapon };
            Assert.Equal(expectedAmmo, WeaponAmmoSync.ResolveAmmoDefName(def));
        }

        [Fact]
        public void PrepareEquip_MigratesLegacyOverflowIntoReserveAmmoItem()
        {
            var inv = new InventoryData();
            inv.AddItem(PistolDef, 1, ammo: 60);
            inv.AddItem(AmmoPistolDef, 120);
            InventoryItem pistol = inv.GetSlot(0);

            WeaponAmmoSync.PrepareEquip(pistol, maxClip: 12, maxTotal: 9999, inv, AmmoPistolDef,
                out int clip, out int pedTotal, out int pedReserve);

            Assert.Equal(12, clip);
            Assert.Equal(12, pistol.Ammo);
            Assert.Equal(168, inv.GetTotalAmount("ammo_pistol"));
            Assert.Equal(168, pedReserve);
            Assert.Equal(180, pedTotal);
        }

        [Fact]
        public void PrepareEquip_FullBag_KeepsUnmigratedOverflowOnWeaponItem()
        {
            var inv = new InventoryData();
            Assert.True(inv.AddItem(PistolDef, 1, ammo: 50));
            for (int i = 1; i < InventoryData.MaxSlots; i++)
            {
                Assert.True(inv.AddItem(PistolDef, 1));
            }

            InventoryItem pistol = inv.GetSlot(0);
            WeaponAmmoSync.PrepareEquip(pistol, maxClip: 12, maxTotal: 9999, inv, AmmoPistolDef,
                out int clip, out int pedTotal, out int pedReserve);

            Assert.Equal(12, clip);
            Assert.Equal(50, pistol.Ammo);
            Assert.Equal(0, inv.GetTotalAmount("ammo_pistol"));
            Assert.Equal(0, pedReserve);
            Assert.Equal(12, pedTotal);
        }

        [Fact]
        public void PrepareEquip_PartialWeightRoom_MigratesFittingRoundsAndKeepsRemainder()
        {
            var heavy = new ItemDef { Name = "heavy", WeightGrams = InventoryData.MaxWeightGrams - PistolDef.WeightGrams - 85f, MaxStack = 0 };
            InventoryData.SetWeightResolver(name =>
                name == AmmoPistolDef.Name ? AmmoPistolDef.WeightGrams :
                (name == PistolDef.Name ? PistolDef.WeightGrams :
                (name == heavy.Name ? heavy.WeightGrams : 0f)));
            try
            {
                var inv = new InventoryData();
                Assert.True(inv.AddItem(heavy, 1));
                Assert.True(inv.AddItem(PistolDef, 1, ammo: 50));

                InventoryItem pistol = inv.GetSlot(1);
                WeaponAmmoSync.PrepareEquip(pistol, maxClip: 12, maxTotal: 9999, inv, AmmoPistolDef,
                    out int clip, out int pedTotal, out int pedReserve);

                Assert.Equal(12, clip);
                Assert.Equal(10, inv.GetTotalAmount("ammo_pistol")); // floor(85g / 8g) = 10
                Assert.Equal(40, pistol.Ammo); // 12 clip + 28 unmigrated
                Assert.Equal(10, pedReserve);
                Assert.Equal(22, pedTotal);
            }
            finally
            {
                InventoryData.SetWeightResolver(null);
            }
        }

        [Fact]
        public void ReconcileTick_FiringUpdatesMagazineOnly_ReloadDeductsFromInventory()
        {
            var inv = new InventoryData();
            inv.AddItem(AmmoPistolDef, 120);

            // 1. Fire 3 rounds from 12-round mag: liveTotal 132 -> 129, liveClip 12 -> 9, liveReserve still 120.
            WeaponAmmoSync.ReconcileTick(129, 9, 9999, lastPedReserve: 120, inv, AmmoPistolDef,
                out int clipAfterFire, out int reserveAfterFire, out bool applyFire, out _, out _, out bool mutatedFire);

            Assert.Equal(9, clipAfterFire);
            Assert.Equal(120, reserveAfterFire);
            Assert.False(applyFire);
            Assert.False(mutatedFire);
            Assert.Equal(120, inv.GetTotalAmount("ammo_pistol"));

            // 2. Reload 3 rounds: liveTotal stays 129, liveClip 9 -> 12, liveReserve 120 -> 117.
            WeaponAmmoSync.ReconcileTick(129, 12, 9999, lastPedReserve: 120, inv, AmmoPistolDef,
                out int clipAfterReload, out int reserveAfterReload, out bool applyReload, out _, out _, out bool mutatedReload);

            Assert.Equal(12, clipAfterReload);
            Assert.Equal(117, reserveAfterReload);
            Assert.False(applyReload);
            Assert.True(mutatedReload);
            Assert.Equal(117, inv.GetTotalAmount("ammo_pistol"));
        }

        [Fact]
        public void ReconcileTick_PushesInventoryDropAndLootChangesToPed()
        {
            var inv = new InventoryData();
            inv.AddItem(AmmoPistolDef, 120);

            // Drop all ammo_pistol from inventory while ped still holds 12 in mag + 120 reserve.
            inv.RemoveAllByName("ammo_pistol");

            WeaponAmmoSync.ReconcileTick(132, 12, 9999, lastPedReserve: 120, inv, AmmoPistolDef,
                out int newClip, out int newReserve, out bool shouldApply, out int applyTotal, out int applyClip, out bool mutated);

            Assert.True(shouldApply);
            Assert.False(mutated);
            Assert.Equal(12, newClip);
            Assert.Equal(0, newReserve);
            Assert.Equal(12, applyClip);
            Assert.Equal(12, applyTotal);

            // Loot 50 ammo_pistol while mag is empty (0) and reserve is 0.
            inv.AddItem(AmmoPistolDef, 50);

            WeaponAmmoSync.ReconcileTick(0, 0, 9999, lastPedReserve: 0, inv, AmmoPistolDef,
                out newClip, out newReserve, out shouldApply, out applyTotal, out applyClip, out mutated);

            Assert.True(shouldApply);
            Assert.Equal(0, applyClip);
            Assert.Equal(50, applyTotal);
            Assert.Equal(50, newReserve);
        }

        [Fact]
        public void ReconcileTick_NeverDuplicatesAmmoWhenPedReserveSpikesAboveInventory()
        {
            var inv = new InventoryData();
            inv.AddItem(AmmoPistolDef, 159);

            // Simulate transient GTA equip state or native pickup where liveReserve exceeds inventory
            // (e.g., liveTotal=171, liveClip=0 -> liveReserve=171 vs lastPedReserve=159).
            WeaponAmmoSync.ReconcileTick(171, 0, 9999, lastPedReserve: 159, inv, AmmoPistolDef,
                out int newClip, out int newReserve, out bool shouldApply, out int applyTotal, out int applyClip, out bool mutated);

            Assert.False(mutated);
            Assert.True(shouldApply);
            Assert.Equal(0, newClip);
            Assert.Equal(159, newReserve);
            Assert.Equal(159, applyTotal);
            Assert.Equal(0, applyClip);
            Assert.Equal(159, inv.GetTotalAmount("ammo_pistol"));
        }

        [Fact]
        public void FindUnauthorizedWeapons_AllowsOnlyUnarmedAndEquippedWeapon()
        {
            const uint pistol = 0x1B06D571U;
            const uint shotgun = 0x1D073A89U;
            const uint carbine = 0x83BF0278U;
            var pedWeapons = new[] { WeaponAmmoSync.UnarmedWeaponHash, pistol, shotgun, carbine };

            var whileUnarmed = WeaponAmmoSync.FindUnauthorizedWeapons(pedWeapons, hasEquippedWeapon: false, equippedWeaponHash: 0);
            Assert.Equal(new[] { pistol, shotgun, carbine }, whileUnarmed);

            var whilePistolEquipped = WeaponAmmoSync.FindUnauthorizedWeapons(pedWeapons, hasEquippedWeapon: true, equippedWeaponHash: pistol);
            Assert.Equal(new[] { shotgun, carbine }, whilePistolEquipped);
        }
    }
}
