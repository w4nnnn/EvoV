using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public class EquippedWeaponTrackerTests
    {
        private const uint PistolHash = 0x1B06D571u;
        private const uint RifleHash = 0x83BF0278u;

        [Fact]
        public void ResolveToggle_EquipsThenHolstersSameSlot()
        {
            var tracker = new EquippedWeaponTracker();
            Assert.False(tracker.HasEquippedWeapon);
            Assert.Equal(-1, tracker.EquippedSlot);

            WeaponToggleResult first = tracker.ResolveToggle(2, PistolHash, out int prevSlot, out uint prevHash);
            Assert.Equal(WeaponToggleResult.Equipped, first);
            Assert.Equal(-1, prevSlot);
            Assert.Equal(0u, prevHash);
            Assert.True(tracker.HasEquippedWeapon);
            Assert.True(tracker.IsSlotEquipped(2));
            Assert.Equal(PistolHash, tracker.EquippedWeaponHash);

            WeaponToggleResult second = tracker.ResolveToggle(2, PistolHash, out prevSlot, out prevHash);
            Assert.Equal(WeaponToggleResult.Holstered, second);
            Assert.Equal(2, prevSlot);
            Assert.Equal(PistolHash, prevHash);
            Assert.False(tracker.HasEquippedWeapon);
            Assert.Equal(-1, tracker.EquippedSlot);
            Assert.Equal(0u, tracker.EquippedWeaponHash);
        }

        [Fact]
        public void ResolveToggle_SwitchesBetweenDifferentSlotsIncludingDuplicateWeaponType()
        {
            var tracker = new EquippedWeaponTracker();
            tracker.ResolveToggle(0, PistolHash, out _, out _);

            // Switch to another pistol in slot 4
            WeaponToggleResult switched = tracker.ResolveToggle(4, PistolHash, out int prevSlot, out uint prevHash);
            Assert.Equal(WeaponToggleResult.Switched, switched);
            Assert.Equal(0, prevSlot);
            Assert.Equal(PistolHash, prevHash);
            Assert.True(tracker.IsSlotEquipped(4));
            Assert.False(tracker.IsSlotEquipped(0));

            // Switch to rifle in slot 1
            WeaponToggleResult switchedToRifle = tracker.ResolveToggle(1, RifleHash, out prevSlot, out prevHash);
            Assert.Equal(WeaponToggleResult.Switched, switchedToRifle);
            Assert.Equal(4, prevSlot);
            Assert.Equal(PistolHash, prevHash);
            Assert.True(tracker.IsSlotEquipped(1));
            Assert.Equal(RifleHash, tracker.EquippedWeaponHash);
        }

        [Fact]
        public void OnSlotMoved_FollowsMoveAndSwap()
        {
            var tracker = new EquippedWeaponTracker();
            tracker.ResolveToggle(1, PistolHash, out _, out _);

            // Direct move 1 -> 5
            tracker.OnSlotMoved(1, 5);
            Assert.Equal(5, tracker.EquippedSlot);

            // Swap 2 <-> 5 (equipped slot is destination)
            tracker.OnSlotMoved(2, 5);
            Assert.Equal(2, tracker.EquippedSlot);

            // Unrelated move 3 -> 4
            tracker.OnSlotMoved(3, 4);
            Assert.Equal(2, tracker.EquippedSlot);
        }

        [Fact]
        public void OnSlotRemoved_ClearsOnlyWhenEquippedSlotIsRemoved()
        {
            var tracker = new EquippedWeaponTracker();
            tracker.ResolveToggle(3, RifleHash, out _, out _);

            Assert.False(tracker.OnSlotRemoved(0, out uint unaffected));
            Assert.Equal(0u, unaffected);
            Assert.True(tracker.IsSlotEquipped(3));

            Assert.True(tracker.OnSlotRemoved(3, out uint removed));
            Assert.Equal(RifleHash, removed);
            Assert.False(tracker.HasEquippedWeapon);
        }

        [Fact]
        public void ResolveToggle_RejectsInvalidSlotOrZeroHash()
        {
            var tracker = new EquippedWeaponTracker();
            Assert.Equal(WeaponToggleResult.None, tracker.ResolveToggle(-1, PistolHash, out _, out _));
            Assert.Equal(WeaponToggleResult.None, tracker.ResolveToggle(0, 0u, out _, out _));
            Assert.False(tracker.HasEquippedWeapon);
        }

        [Fact]
        public void ResolveToggle_TracksAndClearsWeaponSerial()
        {
            var tracker = new EquippedWeaponTracker();

            Assert.Equal(WeaponToggleResult.Equipped, tracker.ResolveToggle(0, PistolHash, out _, out _, "serial-a"));
            Assert.Equal("serial-a", tracker.EquippedWeaponSerial);

            // Switching to another gun with the same hash updates the tracked serial.
            Assert.Equal(WeaponToggleResult.Switched, tracker.ResolveToggle(1, PistolHash, out _, out _, "serial-b"));
            Assert.Equal("serial-b", tracker.EquippedWeaponSerial);

            Assert.Equal(WeaponToggleResult.Holstered, tracker.ResolveToggle(1, PistolHash, out _, out _, "serial-b"));
            Assert.Equal(string.Empty, tracker.EquippedWeaponSerial);
        }
    }
}
