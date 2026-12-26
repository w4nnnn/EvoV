using EvoV.UI;
using Xunit;

namespace EvoV.Tests.UI
{
    public class SmartHudVisibilityTests
    {
        private static SurvivalHudSnapshot HealthyFull => SurvivalHudSnapshot.FromValues(200, 200, 50, 90f, 90f, 90f);

        private static SmartHudSignalInput MakeInput(
            int nowMs,
            bool smartEnabled = true,
            bool peek = false,
            SurvivalHudSnapshot? vitals = null,
            bool combat = false,
            bool sprint = false,
            int cash = 500,
            int bank = 10000,
            bool inVehicle = false,
            string street = "ALTA ST",
            string zone = "STRAWBERRY")
        {
            return new SmartHudSignalInput(
                nowMs,
                smartEnabled,
                peek,
                vitals ?? HealthyFull,
                combat,
                sprint,
                cash,
                bank,
                inVehicle,
                street,
                zone);
        }

        [Fact]
        public void DisabledSmartHud_AlwaysReturnsFullVisibility()
        {
            var ctrl = new SmartHudVisibilityController();
            SmartHudAlphaSnapshot snap = ctrl.Update(MakeInput(0, smartEnabled: false));
            Assert.Equal(1f, snap.VitalsAlpha);
            Assert.Equal(1f, snap.MoneyAlpha);
            Assert.Equal(1f, snap.StreetAlpha);

            snap = ctrl.Update(MakeInput(20000, smartEnabled: false));
            Assert.Equal(1f, snap.VitalsAlpha);
            Assert.Equal(1f, snap.MoneyAlpha);
            Assert.Equal(1f, snap.StreetAlpha);
        }

        [Fact]
        public void IdleHealthyOnFoot_FadesAllGroupsOutAfterHoldWindow()
        {
            var ctrl = new SmartHudVisibilityController();
            SmartHudAlphaSnapshot initial = ctrl.Update(MakeInput(1000));
            Assert.Equal(1f, initial.VitalsAlpha);
            Assert.Equal(1f, initial.MoneyAlpha);
            Assert.Equal(1f, initial.StreetAlpha);

            // Advance smoothly past 6s hold + fade out
            SmartHudAlphaSnapshot snap = initial;
            for (int t = 1100; t <= 8500; t += 100)
            {
                snap = ctrl.Update(MakeInput(t));
            }

            Assert.Equal(0f, snap.VitalsAlpha);
            Assert.Equal(0f, snap.MoneyAlpha);
            Assert.Equal(1f, snap.StreetAlpha);
        }

        [Fact]
        public void PeekKey_RevealsAllHiddenGroupsForFiveSeconds()
        {
            var ctrl = new SmartHudVisibilityController();
            ctrl.Update(MakeInput(1000));
            for (int t = 1100; t <= 8500; t += 100)
            {
                ctrl.Update(MakeInput(t));
            }

            // Tap Z at t=8600 and let fade-in complete
            ctrl.Update(MakeInput(8600, peek: true));
            SmartHudAlphaSnapshot snap = ctrl.Update(MakeInput(8850));
            Assert.Equal(1f, snap.VitalsAlpha);
            Assert.Equal(1f, snap.MoneyAlpha);
            Assert.Equal(1f, snap.StreetAlpha);
        }

        [Fact]
        public void MoneyChange_RevealsOnlyMoneyWithoutWakingVitals()
        {
            var ctrl = new SmartHudVisibilityController();
            ctrl.Update(MakeInput(1000, cash: 500));
            for (int t = 1100; t <= 8500; t += 100)
            {
                ctrl.Update(MakeInput(t, cash: 500));
            }

            // Cash increases at 8600
            ctrl.Update(MakeInput(8600, cash: 750));
            SmartHudAlphaSnapshot snap = ctrl.Update(MakeInput(8850, cash: 750));

            Assert.Equal(0f, snap.VitalsAlpha);
            Assert.Equal(1f, snap.MoneyAlpha);
            Assert.Equal(1f, snap.StreetAlpha);
        }

        [Fact]
        public void LowVitalOrCombat_KeepsVitalsVisibleContinuously()
        {
            var ctrl = new SmartHudVisibilityController();
            SurvivalHudSnapshot lowHealth = SurvivalHudSnapshot.FromValues(150, 200, 0, 90f, 90f, 90f);
            ctrl.Update(MakeInput(1000, vitals: lowHealth));

            SmartHudAlphaSnapshot snap = default;
            for (int t = 1100; t <= 9000; t += 100)
            {
                snap = ctrl.Update(MakeInput(t, vitals: lowHealth));
            }

            Assert.Equal(1f, snap.VitalsAlpha);
            Assert.Equal(0f, snap.MoneyAlpha);
            Assert.Equal(1f, snap.StreetAlpha);
        }

        [Fact]
        public void Driving_KeepsStreetStripVisibleContinuously()
        {
            var ctrl = new SmartHudVisibilityController();
            ctrl.Update(MakeInput(1000, inVehicle: true));

            SmartHudAlphaSnapshot snap = default;
            for (int t = 1100; t <= 9000; t += 100)
            {
                snap = ctrl.Update(MakeInput(t, inVehicle: true));
            }

            Assert.Equal(0f, snap.VitalsAlpha);
            Assert.Equal(0f, snap.MoneyAlpha);
            Assert.Equal(1f, snap.StreetAlpha);
        }
    }
}
