namespace EvoV.Core
{
    /// <summary>
    /// Captures the Story Mode player state before entering sandbox so it can be restored on exit.
    /// </summary>
    public sealed class StorySnapshot
    {
        public int ModelHash { get; private set; }
        public float X { get; private set; }
        public float Y { get; private set; }
        public float Z { get; private set; }
        public float Heading { get; private set; }
        public int Health { get; private set; }
        public int Armor { get; private set; }
        public bool IsCaptured { get; private set; }

        /// <summary>
        /// Stores the Story Mode ped model, world coordinates, heading, health, and armor.
        /// </summary>
        public void Capture(int modelHash, float x, float y, float z, float heading, int health, int armor)
        {
            ModelHash = modelHash;
            X = x;
            Y = y;
            Z = z;
            Heading = heading;
            Health = health;
            Armor = armor;
            IsCaptured = true;
        }

        /// <summary>
        /// Clears all captured Story Mode player fields and marks the snapshot empty.
        /// </summary>
        public void Clear()
        {
            ModelHash = 0;
            X = 0f;
            Y = 0f;
            Z = 0f;
            Heading = 0f;
            Health = 0;
            Armor = 0;
            IsCaptured = false;
        }
    }
}
