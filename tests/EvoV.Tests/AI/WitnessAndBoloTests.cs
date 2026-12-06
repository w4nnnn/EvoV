using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed partial class WitnessAndBoloTests
    {
        private static SuspectAppearanceSnapshot MakeFootAppearance(
            int mask = 0,
            int top = 15,
            int pants = 21,
            int hat = -1,
            int glasses = -1,
            uint modelHash = 0x705E61F2u)
        {
            return new SuspectAppearanceSnapshot(
                modelHash: modelHash,
                maskDrawable: mask,
                topDrawable: top,
                topTexture: 0,
                pantsDrawable: pants,
                pantsTexture: 0,
                hatProp: hat,
                glassesProp: glasses,
                wasInVehicle: false,
                vehicleHandle: 0,
                vehicleModelHash: 0,
                vehiclePrimaryColor: 0,
                vehiclePlate: string.Empty);
        }

        private static SuspectAppearanceSnapshot MakeVehicleAppearance(
            int vehicleHandle,
            uint vehicleModel = 0x11223344u,
            int color = 5,
            string plate = "EVOV01",
            int mask = 0,
            int top = 15,
            int hat = -1)
        {
            return new SuspectAppearanceSnapshot(
                modelHash: 0x705E61F2u,
                maskDrawable: mask,
                topDrawable: top,
                topTexture: 0,
                pantsDrawable: 21,
                pantsTexture: 0,
                hatProp: hat,
                glassesProp: -1,
                wasInVehicle: true,
                vehicleHandle: vehicleHandle,
                vehicleModelHash: vehicleModel,
                vehiclePrimaryColor: color,
                vehiclePlate: plate);
        }


































        private static float Distance2D(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx;
            float dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
