using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    /// <summary>
    /// Game-runtime probe for <see cref="ThirdEyeRaycaster"/>: camera position/rotation
    /// natives plus the LOS probe wrapper. Kept in a separate partial so the test compile
    /// (which lacks the game assemblies) can link the raycaster state machine.
    /// </summary>
    public sealed partial class ThirdEyeRaycaster
    {
        public ThirdEyeRaycaster(EvoVLogger logger = null)
            : this(logger, new GameProbe())
        {
        }

        private sealed class GameProbe : INativeProbe
        {
            public int StartProbe(int intersectFlags, int ignoreEntityHandle)
            {
                Vector3 origin = EvoVNatives.GetFinalRenderedCamCoord();
                Vector3 rot = EvoVNatives.GetFinalRenderedCamRot();
                ThirdEyeSpec.DirectionFromCameraRotation(rot.X, rot.Z, out float dx, out float dy, out float dz);
                var end = new Vector3(
                    origin.X + dx * ThirdEyeSpec.RaycastRangeMeters,
                    origin.Y + dy * ThirdEyeSpec.RaycastRangeMeters,
                    origin.Z + dz * ThirdEyeSpec.RaycastRangeMeters);

                return EvoVNatives.StartShapeTestLosProbe(
                    origin,
                    end,
                    intersectFlags,
                    ignoreEntityHandle,
                    ThirdEyeSpec.ShapeTestOptionsDefault);
            }

            public bool TryGetResult(int probeHandle, out bool hit, out int entityHit)
            {
                return EvoVNatives.GetShapeTestResult(
                    probeHandle,
                    out hit,
                    out _,
                    out _,
                    out entityHit);
            }
        }

        /// <summary>
        /// Returns the handle when the hit entity is a ped, otherwise 0 (game-runtime type
        /// check via Entity.FromHandle).
        /// </summary>
        private static partial int ResolvePedHandle(int entityHandle)
        {
            if (entityHandle == 0)
            {
                return 0;
            }

            Ped ped = Entity.FromHandle(entityHandle) as Ped;
            return ped != null && ped.Exists() ? entityHandle : 0;
        }
    }
}
