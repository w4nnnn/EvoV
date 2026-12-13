namespace EvoV.AI
{
    /// <summary>
    /// Test-compile implementation of the raycaster's ped resolution: without the game
    /// assemblies the entity type cannot be checked, so the handle is passed through
    /// (identity). The production partial in the game build performs the real Ped check.
    /// </summary>
    public sealed partial class ThirdEyeRaycaster
    {
        private static partial int ResolvePedHandle(int entityHandle)
        {
            return entityHandle;
        }
    }
}
