using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        // Body-carry support (Gen9 natives_gen9.json; full hashes cross-checked against
        // context/ScriptHookVDotNetEnhanced/source/scripting_v2/GTA.Native/NativeHashes.cs).
        private const ulong HashAttachEntityToEntity = 0x6B9BBD38AB0796DFUL;
        private const ulong HashDetachEntity = 0x961AC54BF0613F5DUL;
        private const ulong HashSetEntityCollision = 0x1A9205C1B9EE827FUL;
        private const ulong HashIsEntityAttached = 0xB346476EF1A64897UL;
        private const ulong HashIsEntityAttachedToEntity = 0xEFBE71898A993728UL;
        private const ulong HashGetPedBoneIndex = 0x3F428D08BE5AAE31UL;
        private const ulong HashSetPedCanRagdoll = 0xB128377056A54E2AUL;
        private const ulong HashDoesAnimDictExist = 0x2DA49C3B79856961UL;
        private const ulong HashRequestAnimDict = 0xD3BD40951412FEF6UL;
        private const ulong HashHasAnimDictLoaded = 0xD031A9162D01088CUL;
        private const ulong HashIsEntityPlayingAnim = 0x1F0B79228E461EC9UL;
        private const ulong HashClearPedSecondaryTask = 0x176CECF6F920D707UL;
        private const ulong HashCreateObject = 0x509D5878EB39E842UL;
        private const ulong HashDoesEntityExist = 0x7239B21A38F536BAUL;

        /// <summary>
        /// Attaches <paramref name="targetHandle"/> to a bone on <paramref name="carrierHandle"/>
        /// using scripted attach flags (basic ped attach so all 3 Euler axes apply, YXZ order,
        /// relative offset, no soft pinning).
        /// </summary>
        public static void AttachEntityToEntity(
            int targetHandle,
            int carrierHandle,
            int boneIndex,
            Vector3 position,
            Vector3 rotation,
            bool useBasicAttachIfPed = true,
            bool attachOffsetIsRelative = true)
        {
            if (targetHandle == 0 || carrierHandle == 0)
            {
                return;
            }

            Function.Call(
                (Hash)HashAttachEntityToEntity,
                targetHandle,
                carrierHandle,
                boneIndex,
                position.X,
                position.Y,
                position.Z,
                rotation.X,
                rotation.Y,
                rotation.Z,
                0,
                0,
                0,
                useBasicAttachIfPed ? 1 : 0,
                2,
                attachOffsetIsRelative ? 1 : 0,
                0);
        }

        /// <summary>
        /// Detaches an entity, optionally keeping velocity and leaving collision enabled.
        /// </summary>
        public static void DetachEntity(int entityHandle, bool keepVelocity, bool enableCollision)
        {
            if (entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashDetachEntity, entityHandle, keepVelocity, enableCollision);
        }

        /// <summary>
        /// Toggles collision for an entity.
        /// </summary>
        public static void SetEntityCollision(int entityHandle, bool toggle, bool keepPhysics = true)
        {
            if (entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetEntityCollision, entityHandle, toggle, keepPhysics);
        }

        /// <summary>
        /// Returns true when the entity is attached to any other entity.
        /// </summary>
        public static bool IsEntityAttached(int entityHandle)
        {
            return entityHandle != 0 && Function.Call<bool>((Hash)HashIsEntityAttached, entityHandle);
        }

        /// <summary>
        /// Returns true when <paramref name="fromHandle"/> is attached to <paramref name="toHandle"/>.
        /// </summary>
        public static bool IsEntityAttachedToEntity(int fromHandle, int toHandle)
        {
            return fromHandle != 0 && toHandle != 0 &&
                   Function.Call<bool>((Hash)HashIsEntityAttachedToEntity, fromHandle, toHandle);
        }

        /// <summary>
        /// Enables or disables ragdoll for a ped.
        /// </summary>
        public static void SetPedCanRagdoll(int pedHandle, bool toggle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCanRagdoll, pedHandle, toggle);
            }
        }

        /// <summary>
        /// Returns true when the animation dictionary ships with the game build.
        /// </summary>
        public static bool DoesAnimDictExist(string animDict)
        {
            return !string.IsNullOrEmpty(animDict) &&
                   Function.Call<bool>((Hash)HashDoesAnimDictExist, animDict);
        }

        /// <summary>
        /// Requests an animation dictionary be streamed in.
        /// </summary>
        public static void RequestAnimDict(string animDict)
        {
            if (!string.IsNullOrEmpty(animDict))
            {
                Function.Call((Hash)HashRequestAnimDict, animDict);
            }
        }

        /// <summary>
        /// Returns true when an animation dictionary has finished streaming.
        /// </summary>
        public static bool HasAnimDictLoaded(string animDict)
        {
            return !string.IsNullOrEmpty(animDict) &&
                   Function.Call<bool>((Hash)HashHasAnimDictLoaded, animDict);
        }

        /// <summary>
        /// Returns true when the ped is currently playing the named animation.
        /// </summary>
        public static bool IsEntityPlayingAnim(int pedHandle, string animDict, string animName, int taskFlag)
        {
            return pedHandle != 0 && !string.IsNullOrEmpty(animDict) && !string.IsNullOrEmpty(animName) &&
                   Function.Call<bool>((Hash)HashIsEntityPlayingAnim, pedHandle, animDict, animName, taskFlag);
        }

        /// <summary>
        /// Resolves a ped bone ID (e.g. 60309 = PH_L_Hand, 28422 = PH_R_Hand) to its skeleton bone index.
        /// </summary>
        public static int GetPedBoneIndex(int pedHandle, int boneId)
        {
            return pedHandle != 0 ? Function.Call<int>((Hash)HashGetPedBoneIndex, pedHandle, boneId) : 0;
        }

        /// <summary>
        /// Creates a local non-networked prop object at <paramref name="position"/> using native CREATE_OBJECT.
        /// </summary>
        public static int CreateObject(int modelHash, Vector3 position, bool isNetwork = false, bool netMissionEntity = false, bool doorFlag = false)
        {
            if (modelHash == 0)
            {
                return 0;
            }

            return Function.Call<int>(
                (Hash)HashCreateObject,
                modelHash,
                position.X,
                position.Y,
                position.Z,
                isNetwork,
                netMissionEntity,
                doorFlag);
        }

        public static bool DoesEntityExist(int entityHandle)
        {
            return entityHandle != 0 && Function.Call<bool>((Hash)HashDoesEntityExist, entityHandle);
        }

        public static void DeleteEntity(int entityHandle)
        {
            if (entityHandle == 0 || !DoesEntityExist(entityHandle))
            {
                return;
            }

            Function.Call((Hash)HashSetEntityAsMissionEntity, entityHandle, true, true);
            GTA.Entity entity = GTA.Entity.FromHandle(entityHandle);
            if (entity != null && entity.Exists())
            {
                entity.Delete();
            }
        }

        /// <summary>
        /// Clears only a ped's secondary task, leaving primary movement tasks intact.
        /// </summary>
        public static void ClearPedSecondaryTask(int pedHandle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashClearPedSecondaryTask, pedHandle);
            }
        }
    }
}
