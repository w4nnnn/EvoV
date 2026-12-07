using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed partial class WitnessAndBoloTests
    {
        [Fact]
        public void HotPursuit_TracksLastSeenVector_AndFreezesWhenStarsGreyedOut()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot carApp = MakeVehicleAppearance(vehicleHandle: 901);
            var cop = new WitnessCandidate(501, 10f, 0f, 0f, true, true, true, 10f, false);

            engine.ReportCrime(1000, CrimeEventKind.VehicleTheft, 0f, 0f, 0f, carApp, new[] { cop }, enableWanted: true);
            Assert.True(engine.LastSeenInVehicle);
            Assert.Equal(1000, engine.LastSeenUpdatedMs);

            // Moving east at 20 m/s over 500ms while seen -> dir=(1,0), speed=20
            engine.Update(1500, false, true, 1, 10f, 0f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 10f, policeSpottedY: 0f, policeSpottedZ: 0f, playerInVehicle: true);
            Assert.InRange(engine.LastSeenDirX, 0.99f, 1.01f);
            Assert.InRange(engine.LastSeenDirY, -0.01f, 0.01f);
            Assert.InRange(engine.LastSeenSpeedMps, 19.5f, 20.5f);
            Assert.Equal(1500, engine.LastSeenUpdatedMs);

            // Turning north-east over next 500ms -> EMA blends direction smoothly
            engine.Update(2000, false, true, 1, 10f, 10f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 10f, policeSpottedY: 10f, policeSpottedZ: 0f, playerInVehicle: true);
            Assert.True(engine.LastSeenDirX > 0.3f && engine.LastSeenDirX < 0.9f);
            Assert.True(engine.LastSeenDirY > 0.4f && engine.LastSeenDirY < 0.95f);

            float frozenDirX = engine.LastSeenDirX;
            float frozenDirY = engine.LastSeenDirY;
            float frozenSpeed = engine.LastSeenSpeedMps;
            long frozenMs = engine.LastSeenUpdatedMs;

            // Stars greyed out while player moves west -> LastSeen position & vector stay frozen
            engine.Update(3000, false, true, 1, -50f, -50f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false, policeSpottedX: 0f, policeSpottedY: 0f, policeSpottedZ: 0f, playerInVehicle: true);
            Assert.Equal(10f, engine.LastSeenX);
            Assert.Equal(10f, engine.LastSeenY);
            Assert.Equal(frozenDirX, engine.LastSeenDirX);
            Assert.Equal(frozenDirY, engine.LastSeenDirY);
            Assert.Equal(frozenSpeed, engine.LastSeenSpeedMps);
            Assert.Equal(frozenMs, engine.LastSeenUpdatedMs);

            // Stars expire -> Searching preserves LastSeen vector; Searching expiry -> Idle/ActiveDpo clears vector
            engine.Update(4000, false, true, 0, -80f, -80f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false, playerInVehicle: true);
            Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
            Assert.Equal(frozenDirX, engine.LastSeenDirX);
            Assert.Equal(frozenDirY, engine.LastSeenDirY);

            engine.Update(30000, false, true, 0, -80f, -80f, 0f, false, carApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false, playerInVehicle: true);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.NotNull(engine.ActiveDpo);
            Assert.Equal(0f, engine.LastSeenDirX);
            Assert.Equal(0f, engine.LastSeenDirY);
            Assert.Equal(0f, engine.LastSeenSpeedMps);
            Assert.False(engine.LastSeenInVehicle);
            Assert.Equal(0L, engine.LastSeenUpdatedMs);
        }

        [Fact]
        public void HotPursuit_HandlesOneTickFallback_TeleportSpike_AndBrakingAfterRun()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot footApp = MakeFootAppearance();
            var cop = new WitnessCandidate(502, 5f, 0f, 0f, true, true, true, 5f, false);

            engine.ReportCrime(1000, CrimeEventKind.Assault, 0f, 0f, 0f, footApp, new[] { cop }, enableWanted: true);

            // 1. 1-tick glimpse (dtMs = 50 < 100) uses fallbackDir
            engine.Update(1050, false, true, 1, 0f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 0f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false, fallbackDirX: 0f, fallbackDirY: 2f);
            Assert.InRange(engine.LastSeenDirX, -0.01f, 0.01f);
            Assert.InRange(engine.LastSeenDirY, 0.99f, 1.01f);
            Assert.InRange(engine.LastSeenSpeedMps, 3.4f, 3.6f);

            // 2. Teleport spike (> 60 m/s: 200m in 500ms) is ignored for direction/speed
            engine.Update(1550, false, true, 1, 200f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 200f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false, fallbackDirX: 1f, fallbackDirY: 0f);
            Assert.InRange(engine.LastSeenDirY, 0.99f, 1.01f);
            Assert.InRange(engine.LastSeenSpeedMps, 3.4f, 3.6f);

            // 3. Real run east at 5 m/s over 1000ms, then braking (< 1.2 m/s) preserves last direction
            engine.Update(2550, false, true, 1, 205f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 205f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false);
            Assert.True(engine.LastSeenDirX > 0.3f);

            float dirBeforeBrakeX = engine.LastSeenDirX;
            float dirBeforeBrakeY = engine.LastSeenDirY;
            engine.Update(3550, false, true, 1, 205.2f, 0f, 0f, false, footApp, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 205.2f, policeSpottedY: 0f, policeSpottedZ: 0f,
                playerInVehicle: false);
            Assert.Equal(dirBeforeBrakeX, engine.LastSeenDirX);
            Assert.Equal(dirBeforeBrakeY, engine.LastSeenDirY);
            Assert.True(engine.LastSeenSpeedMps < 1.2f);
        }
    }
}
