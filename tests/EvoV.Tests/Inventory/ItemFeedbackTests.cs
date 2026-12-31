using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public class ItemFeedbackTests
    {
        [Fact]
        public void ResolveConsumable_ClassifiesMedicalArmorEatAndDrinkWithValidAnimations()
        {
            ItemActionSpec medkit = ItemActionSpec.ResolveConsumable(new ItemDef { Name = "medkit", Label = "Medkit", HealAmount = 100 });
            Assert.Equal(ItemActionCategory.Medical, medkit.Category);
            Assert.Equal(4000, medkit.DurationMs);
            Assert.True(medkit.HasScriptedAnimation);

            ItemActionSpec bandage = ItemActionSpec.ResolveConsumable(new ItemDef { Name = "bandage", Label = "Bandage", HealAmount = 25 });
            Assert.Equal(ItemActionCategory.Medical, bandage.Category);
            Assert.Equal(2600, bandage.DurationMs);
            Assert.True(bandage.HasScriptedAnimation);

            ItemActionSpec armor = ItemActionSpec.ResolveConsumable(new ItemDef { Name = "armor", Label = "Body Armor", ArmorAmount = 50 });
            Assert.Equal(ItemActionCategory.Armor, armor.Category);
            Assert.Equal(3200, armor.DurationMs);
            Assert.Equal("clothingshirt", armor.AnimDict);

            ItemActionSpec burger = ItemActionSpec.ResolveConsumable(new ItemDef { Name = "burger", Label = "Burger", HealAmount = 20 });
            Assert.Equal(ItemActionCategory.Eat, burger.Category);
            Assert.Equal(2400, burger.DurationMs);
            Assert.Equal("mp_player_inteat@burger", burger.AnimDict);

            ItemActionSpec water = ItemActionSpec.ResolveConsumable(new ItemDef { Name = "water", Label = "Bottled Water", HealAmount = 10 });
            Assert.Equal(ItemActionCategory.Drink, water.Category);
            Assert.Equal(2000, water.DurationMs);
            Assert.Equal("mp_player_intdrink", water.AnimDict);

            Assert.Equal("+25 HP", ItemActionSpec.FormatConsumableEffect(new ItemDef { HealAmount = 25 }));
            Assert.Equal("+50 AP", ItemActionSpec.FormatConsumableEffect(new ItemDef { ArmorAmount = 50 }));
            Assert.Equal("+20 HP / +50 AP", ItemActionSpec.FormatConsumableEffect(new ItemDef { HealAmount = 20, ArmorAmount = 50 }));
        }

        [Fact]
        public void ResolveReloadDurationMs_ScalesByWeaponClass()
        {
            Assert.Equal(1400, ItemActionSpec.ResolveReloadDurationMs(new ItemDef { Name = "pistol" }));
            Assert.Equal(2100, ItemActionSpec.ResolveReloadDurationMs(new ItemDef { Name = "carbine" }));
            Assert.Equal(2400, ItemActionSpec.ResolveReloadDurationMs(new ItemDef { Name = "pumpshotgun" }));
            Assert.Equal(1600, ItemActionSpec.ResolveReloadDurationMs(null));
        }

        [Fact]
        public void ItemToastQueue_StacksDuplicatesCapsMaxVisibleAndFadesOut()
        {
            var queue = new ItemToastQueue();

            queue.Push(1000, "bandage", "Bandage", "bandage", ItemDef.TypeConsumable, ItemToastKind.Used, "DIGUNAKAN", "+25 HP");
            Assert.Single(queue.Entries);
            Assert.Equal(1, queue.Entries[0].Count);

            // Same item + kind refreshes & increments count instead of duplicating.
            queue.Push(1500, "bandage", "Bandage", "bandage", ItemDef.TypeConsumable, ItemToastKind.Used, "DIGUNAKAN", "+25 HP");
            Assert.Single(queue.Entries);
            Assert.Equal(2, queue.Entries[0].Count);
            Assert.Equal(1500 + ItemToastQueue.DefaultDurationMs, queue.Entries[0].ExpiresAtMs);

            // Adding more distinct items caps at MaxVisible (3), evicting oldest.
            queue.Push(1600, "water", "Bottled Water", "water", ItemDef.TypeConsumable, ItemToastKind.Used, "DIGUNAKAN", "+10 HP");
            queue.Push(1700, "pistol", "Pistol", "weapon_pistol", ItemDef.TypeWeapon, ItemToastKind.Equipped, "DILENGKAPI", "12 peluru");
            queue.Push(1800, "armor", "Body Armor", "armor", ItemDef.TypeConsumable, ItemToastKind.Used, "DIGUNAKAN", "+50 AP");
            Assert.Equal(ItemToastQueue.MaxVisible, queue.Entries.Count);
            Assert.DoesNotContain(queue.Entries, e => e.DefName == "bandage");

            // Fade-out alpha math.
            ItemToastEntry latest = queue.Entries[queue.Entries.Count - 1];
            Assert.Equal(1f, ItemToastQueue.ComputeAlpha(latest, latest.ExpiresAtMs - ItemToastQueue.FadeOutMs));
            Assert.InRange(ItemToastQueue.ComputeAlpha(latest, latest.ExpiresAtMs - ItemToastQueue.FadeOutMs / 2), 0.45f, 0.55f);
            Assert.Equal(0f, ItemToastQueue.ComputeAlpha(latest, latest.ExpiresAtMs));

            queue.Prune(latest.ExpiresAtMs + 1);
            Assert.Empty(queue.Entries);
        }

        [Fact]
        public void ItemToastQueue_EquipAndHolsterReplaceEachOtherWithoutStackingCount()
        {
            var queue = new ItemToastQueue();

            queue.Push(1000, "assaultrifle", "Assault Rifle", "weapon_assaultrifle", ItemDef.TypeWeapon, ItemToastKind.Equipped, "DILENGKAPI", "30 peluru");
            queue.Push(1200, "assaultrifle", "Assault Rifle", "weapon_assaultrifle", ItemDef.TypeWeapon, ItemToastKind.Holstered, "DISIMPAN", "");
            Assert.Single(queue.Entries);
            Assert.Equal(ItemToastKind.Holstered, queue.Entries[0].Kind);
            Assert.Equal(1, queue.Entries[0].Count);
            Assert.Equal(string.Empty, queue.Entries[0].DetailText);

            queue.Push(1400, "assaultrifle", "Assault Rifle", "weapon_assaultrifle", ItemDef.TypeWeapon, ItemToastKind.Equipped, "DILENGKAPI", "30 peluru");
            Assert.Single(queue.Entries);
            Assert.Equal(ItemToastKind.Equipped, queue.Entries[0].Kind);
            Assert.Equal(1, queue.Entries[0].Count);
        }

        [Fact]
        public void ItemActionProgress_CompletesOrCancelsCleanly()
        {
            var def = new ItemDef { Name = "bandage", Label = "Bandage", IconName = "bandage", Type = ItemDef.TypeConsumable, HealAmount = 25 };
            ItemActionSpec spec = ItemActionSpec.ResolveConsumable(def);
            var progress = new ItemActionProgress();

            progress.Begin(slot: 2, def, spec, nowMs: 1000);
            Assert.True(progress.IsActive);
            Assert.Equal(2, progress.Slot);
            Assert.Equal(0f, progress.Progress);

            Assert.Equal(
                ItemActionTickResult.InProgress,
                progress.Tick(1000 + spec.DurationMs / 2, slotStillHasItem: true, playerDeadOrRagdoll: false, playerAttackingOrAiming: false, playerSprintingOrJumping: false, isBlocked: false));
            Assert.InRange(progress.Progress, 0.49f, 0.51f);

            Assert.Equal(
                ItemActionTickResult.Completed,
                progress.Tick(1000 + spec.DurationMs, slotStillHasItem: true, playerDeadOrRagdoll: false, playerAttackingOrAiming: false, playerSprintingOrJumping: false, isBlocked: false));
            Assert.Equal(1f, progress.Progress);

            // Cancels on attack/sprint/missing item/Esc
            progress.Begin(slot: 2, def, spec, nowMs: 5000);
            Assert.Equal(
                ItemActionTickResult.Cancelled,
                progress.Tick(5200, slotStillHasItem: true, playerDeadOrRagdoll: false, playerAttackingOrAiming: true, playerSprintingOrJumping: false, isBlocked: false));
            Assert.False(progress.IsActive);

            progress.Begin(slot: 2, def, spec, nowMs: 6000);
            Assert.Equal(
                ItemActionTickResult.Cancelled,
                progress.Tick(6200, slotStillHasItem: false, playerDeadOrRagdoll: false, playerAttackingOrAiming: false, playerSprintingOrJumping: false, isBlocked: false));
            Assert.False(progress.IsActive);
        }

        [Fact]
        public void ItemActionProgress_WaitsForInitialClickReleaseBeforeAttackCancels()
        {
            var armorDef = new ItemDef { Name = "armor", Label = "Body Armor", IconName = "armor", Type = ItemDef.TypeConsumable, ArmorAmount = 50 };
            ItemActionSpec spec = ItemActionSpec.ResolveConsumable(armorDef);
            var progress = new ItemActionProgress();

            // Started from Inventory UI mouse click: Attack/CursorAccept is still held on the next frame.
            progress.Begin(slot: 5, armorDef, spec, nowMs: 1000, requireAttackRelease: true);
            Assert.Equal(
                ItemActionTickResult.InProgress,
                progress.Tick(1016, slotStillHasItem: true, playerDeadOrRagdoll: false, playerAttackingOrAiming: true, playerSprintingOrJumping: false, isBlocked: false));
            Assert.True(progress.IsActive);

            // User releases the click -> action keeps progressing.
            Assert.Equal(
                ItemActionTickResult.InProgress,
                progress.Tick(1060, slotStillHasItem: true, playerDeadOrRagdoll: false, playerAttackingOrAiming: false, playerSprintingOrJumping: false, isBlocked: false));
            Assert.True(progress.IsActive);

            // Subsequent deliberate attack press after release cancels the action.
            Assert.Equal(
                ItemActionTickResult.Cancelled,
                progress.Tick(1200, slotStillHasItem: true, playerDeadOrRagdoll: false, playerAttackingOrAiming: true, playerSprintingOrJumping: false, isBlocked: false));
            Assert.False(progress.IsActive);
        }

        [Fact]
        public void HotbarPeekState_ShowsFadesAndHides()
        {
            var peek = new HotbarPeekState();
            Assert.False(peek.IsVisible(1000));
            Assert.Equal(0f, peek.ComputeAlpha(1000));

            peek.Trigger(1000);
            Assert.True(peek.IsVisible(1000));
            Assert.Equal(1f, peek.ComputeAlpha(2000));
            Assert.InRange(peek.ComputeAlpha(1000 + HotbarPeekState.DefaultVisibleDurationMs - HotbarPeekState.FadeOutMs / 2), 0.45f, 0.55f);
            Assert.False(peek.IsVisible(1000 + HotbarPeekState.DefaultVisibleDurationMs));

            peek.Trigger(5000);
            Assert.True(peek.IsVisible(5100));
            peek.Hide();
            Assert.False(peek.IsVisible(5100));
        }
    }
}
