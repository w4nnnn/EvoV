using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Third-eye targeting support: camera raycast probes, cursor control and firing-block
    /// natives (Gen9 natives_gen9.json, cross-checked against SHVDN3 source).
    /// </summary>
    public static partial class EvoVNatives
    {
        private const ulong HashStartShapeTestLosProbe = 0x7EE9F5D83DD4F90EUL;
        private const ulong HashGetShapeTestResult = 0x3D87450E15D98694UL;
        private const ulong HashGetFinalRenderedCamCoord = 0xA200EB1EE790F448UL;
        private const ulong HashGetFinalRenderedCamRot = 0x5B4E4C817FCC2DFBUL;
        private const ulong HashDisablePlayerFiring = 0x5E6CC07646BBEAB8UL;
        private const ulong HashSetMouseCursorThisFrame = 0xAAE7CE1D63167423UL;
        private const ulong HashGetControlNormal = 0xEC3C9B8D5327B563UL;

        /// <summary>
        /// Starts an asynchronous line-of-sight world probe. Returns the shape-test handle,
        /// or 0 when the request was rejected (too many ongoing probes). Poll with
        /// <see cref="GetShapeTestResult"/> every frame until ready; the request is destroyed
        /// by the ready result and must not be reused.
        /// </summary>
        public static int StartShapeTestLosProbe(
            Vector3 start,
            Vector3 end,
            int intersectFlags,
            int ignoreEntityHandle,
            int shapeTestOptions)
        {
            return Function.Call<int>(
                (Hash)HashStartShapeTestLosProbe,
                start.X,
                start.Y,
                start.Z,
                end.X,
                end.Y,
                end.Z,
                intersectFlags,
                ignoreEntityHandle,
                shapeTestOptions);
        }

        /// <summary>
        /// Polls a shape-test. Returns true when the result is ready (the request is then
        /// consumed); <paramref name="hit"/> reports whether anything was struck and
        /// <paramref name="entityHit"/> the hit entity handle (0 for world-only hits).
        /// </summary>
        public static bool GetShapeTestResult(
            int shapeTestHandle,
            out bool hit,
            out Vector3 endCoords,
            out Vector3 surfaceNormal,
            out int entityHit)
        {
            hit = false;
            endCoords = Vector3.Zero;
            surfaceNormal = Vector3.Zero;
            entityHit = 0;

            if (shapeTestHandle == 0)
            {
                return false;
            }

            using (var hitArg = new OutputArgument())
            using (var endArg = new OutputArgument())
            using (var normalArg = new OutputArgument())
            using (var entityArg = new OutputArgument())
            {
                int status = Function.Call<int>(
                    (Hash)HashGetShapeTestResult,
                    shapeTestHandle,
                    hitArg,
                    endArg,
                    normalArg,
                    entityArg);

                // ShapeTestStatus.Ready == 2; the request is destroyed once ready.
                if (status != 2)
                {
                    return false;
                }

                hit = hitArg.GetResult<bool>();
                endCoords = endArg.GetResult<Vector3>();
                surfaceNormal = normalArg.GetResult<Vector3>();
                entityHit = entityArg.GetResult<int>();
                return true;
            }
        }

        /// <summary>Position of the camera used for the final rendered frame.</summary>
        public static Vector3 GetFinalRenderedCamCoord()
        {
            return Function.Call<Vector3>((Hash)HashGetFinalRenderedCamCoord);
        }

        /// <summary>
        /// Rotation of the camera used for the final rendered frame (degrees; rotation order 2).
        /// </summary>
        public static Vector3 GetFinalRenderedCamRot()
        {
            return Function.Call<Vector3>((Hash)HashGetFinalRenderedCamRot, 2);
        }

        /// <summary>Disables or restores the player's ability to fire.</summary>
        public static void DisablePlayerFiring(int playerId, bool toggle)
        {
            Function.Call((Hash)HashDisablePlayerFiring, playerId, toggle);
        }

        /// <summary>Shows the mouse cursor for this frame only.</summary>
        public static void SetMouseCursorThisFrame()
        {
            Function.Call((Hash)HashSetMouseCursorThisFrame);
        }

        /// <summary>
        /// Normalized (0..1) value of a control; controls 239/240 report cursor X/Y.
        /// </summary>
        public static float GetControlNormal(int padIndex, int control)
        {
            return Function.Call<float>((Hash)HashGetControlNormal, padIndex, control);
        }
    }
}
