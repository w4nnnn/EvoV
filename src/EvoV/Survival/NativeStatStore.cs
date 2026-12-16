using EvoV.GameBridge;
using GTA;

namespace EvoV.Survival
{
    /// <summary>Production stat-store implementation backed by EvoVNatives.</summary>
    public sealed class NativeStatStore : IStatStore
    {
        public static readonly NativeStatStore Instance = new NativeStatStore();

        public bool TryGetInt(uint statHash, out int value)
        {
            return EvoVNatives.TryStatGetInt(statHash, out value);
        }

        public bool SetInt(uint statHash, int value, bool save)
        {
            return EvoVNatives.StatSetInt(statHash, value, save);
        }

        public void SetBlockSaves(bool toggle)
        {
            EvoVNatives.StatSetBlockSaves(toggle);
        }

        public void SetPedMoneyCollectionEnabled(bool toggle)
        {
            EvoVNatives.SetPlayerCanCollectDroppedMoney(Game.Player.Handle, toggle);
            EvoVNatives.SetAmbientPedsDropMoney(toggle);
        }
    }
}
