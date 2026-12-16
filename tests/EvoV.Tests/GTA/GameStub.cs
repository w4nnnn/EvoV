namespace GTA
{
    /// <summary>
    /// Minimal stand-in for SHVDN's <c>GTA.Game</c> so code touching Game.Player null-guards
    /// compiles in the test project. Player is always null here.
    /// </summary>
    public static class Game
    {
        public sealed class PlayerStub
        {
            public int Handle => 0;
        }

        public static PlayerStub Player { get; } = null;
    }
}
