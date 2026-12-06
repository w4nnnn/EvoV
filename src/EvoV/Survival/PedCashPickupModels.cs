using System.Collections.Generic;

namespace EvoV.Survival
{
    public readonly struct PedCashObservation
    {
        public PedCashObservation(
            int pedHandle,
            int currentMoney,
            bool isDeadOrInjured,
            bool hasWeapon,
            float x,
            float y,
            float z)
        {
            PedHandle = pedHandle;
            CurrentMoney = currentMoney;
            IsDeadOrInjured = isDeadOrInjured;
            HasWeapon = hasWeapon;
            X = x;
            Y = y;
            Z = z;
        }

        public int PedHandle { get; }

        public int CurrentMoney { get; }

        public bool IsDeadOrInjured { get; }

        public bool HasWeapon { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }
    }

    public readonly struct PickupPropObservation
    {
        public PickupPropObservation(int propHandle, uint modelHash, float x, float y, float z)
        {
            PropHandle = propHandle;
            ModelHash = modelHash;
            X = x;
            Y = y;
            Z = z;
        }

        public int PropHandle { get; }

        public uint ModelHash { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }
    }

    public sealed class CashPickupTickResult
    {
        public CashPickupTickResult(int collectedCash, IReadOnlyList<int> forceDeletePropHandles, IReadOnlyList<string> debugEvents)
        {
            CollectedCash = collectedCash;
            ForceDeletePropHandles = forceDeletePropHandles;
            DebugEvents = debugEvents;
        }

        public int CollectedCash { get; }

        public IReadOnlyList<int> ForceDeletePropHandles { get; }

        public IReadOnlyList<string> DebugEvents { get; }
    }
}
