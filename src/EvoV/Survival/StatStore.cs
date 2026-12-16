using System.Collections.Generic;

namespace EvoV.Survival
{
    /// <summary>
    /// Seam over the game's integer stat natives so wallet logic can be unit-tested
    /// without a running game.
    /// </summary>
    public interface IStatStore
    {
        bool TryGetInt(uint statHash, out int value);
        bool SetInt(uint statHash, int value, bool save);
        void SetBlockSaves(bool toggle);
        void SetPedMoneyCollectionEnabled(bool toggle);
    }

    /// <summary>In-memory fake for tests.</summary>
    public sealed class DictionaryStatStore : IStatStore
    {
        private readonly Dictionary<uint, int> _values = new Dictionary<uint, int>();

        /// <summary>Values written by SetInt, indexed by tracked slot order (0=SP0, 1=SP1, 2=SP2, 3=MP0).</summary>
        public readonly Dictionary<int, int> SetValues = new Dictionary<int, int>();

        public bool FailReads { get; set; }

        public int Reads { get; private set; }

        public int Writes { get; private set; }

        public bool SavesBlocked { get; private set; }

        public void Set(uint statHash, int value)
        {
            _values[statHash] = value;
        }

        public void SetBlockSaves(bool toggle)
        {
            SavesBlocked = toggle;
        }

        public void SetPedMoneyCollectionEnabled(bool toggle)
        {
        }

        public bool TryGetInt(uint statHash, out int value)
        {
            Reads++;
            if (FailReads)
            {
                value = 0;
                return false;
            }
            return _values.TryGetValue(statHash, out value);
        }

        public bool SetInt(uint statHash, int value, bool save)
        {
            Writes++;
            _values[statHash] = value;
            for (int i = 0; i < WalletIsolationMath.TrackedCashStats.Length; i++)
            {
                if (WalletIsolationMath.TrackedCashStats[i] == statHash)
                {
                    SetValues[i] = value;
                    break;
                }
            }
            return true;
        }
    }
}
