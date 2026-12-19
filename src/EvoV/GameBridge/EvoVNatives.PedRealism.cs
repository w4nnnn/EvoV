using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        private const ulong HashSetPedRelationshipGroupHash = 0xC80A74AC829DDD92UL;
        private const ulong HashSetEntityAsMissionEntity = 0xAD738C3085FE7E11UL;
        private const ulong HashSetDriverAggressiveness = 0xA731F608CA104E3CUL;
        private const ulong HashSetDriverAbility = 0xB195FFA8042FC5C3UL;
        private const ulong HashSetPedCombatAttributes = 0x9F7794730795E019UL;
        private const ulong HashSetPedCombatMovement = 0x4D9CA1009AFBD057UL;
        private const ulong HashSetPedCombatRange = 0x3C606747B23E497BUL;
        private const ulong HashSetPedAccuracy = 0x7AEFB85C1D49DEB6UL;
        private const ulong HashSetPedFiringPattern = 0x9AC577F5A12AD8A9UL;
        private const ulong HashSetPedSeeingRange = 0xF29CF591C4BF6CEEUL;
        private const ulong HashSetPedHearingRange = 0x33A8F7F7D5F7F33CUL;
        private const ulong HashSetPedVisualFieldMinAngle = 0x2DB492222FB21E26UL;
        private const ulong HashSetPedVisualFieldMaxAngle = 0x70793BDCA1E854D4UL;

        // Wounded-state support (Gen9 natives_gen9.json).
        private const ulong HashSetPedMaxHealth = 0xF5F6378C4F3419D3UL;
        private const ulong HashGetPedLastDamageBone = 0xD75960F6BD9EA49CUL;
        private const ulong HashSetPedSuffersCriticalHits = 0xEBD76F2359F190ACUL;
        private const ulong HashSetPedDiesWhenInjured = 0x5BA7919BED300023UL;
        private const ulong HashGetPedSourceOfDeath = 0x93C8B64DEB84728CUL;
        private const ulong HashSetPedMovementClipset = 0xAF8A94EDE7712BEFUL;
        private const ulong HashResetPedMovementClipset = 0xAA74EC0CB0AAEA2CUL;
        private const ulong HashSetPedMoveRateOverride = 0x085BF80FA50A39D1UL;
        private const ulong HashSetPedToRagdoll = 0xAE99FB955581844AUL;
        private const ulong HashSetBlockingOfNonTemporaryEvents = 0x9F8AA94D6D97DBF4UL;
        private const ulong HashRequestAnimSet = 0x6EA47DAE7FAD0EEDUL;
        private const ulong HashHasAnimSetLoaded = 0xC4EA073D86FB29B0UL;

        // Restrain/handcuff & weapon drop suppression (verified in natives.json & natives_gen9.json).
        private const ulong HashSetEnableHandcuffs = 0xDF1AF8B5D56542FAUL;
        private const ulong HashRemoveAllPedWeapons = 0xF25DF915FA38C5F3UL;
        private const ulong HashSetCurrentPedWeapon = 0xADF692B254977C0CUL;
        private const ulong HashSetPedDropsWeaponsWhenDead = 0x476AE72C1D19D1A8UL;

        public static void SetPedRelationshipGroupHash(int pedHandle, uint groupHash)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedRelationshipGroupHash, pedHandle, unchecked((int)groupHash));
        }

        public static void SetEntityAsMissionEntity(int entityHandle, bool scriptHostObject, bool grabFromOtherScript)
        {
            if (entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetEntityAsMissionEntity, entityHandle, scriptHostObject, grabFromOtherScript);
        }

        public static void SetDriverAggressiveness(int driverHandle, float aggressiveness)
        {
            if (driverHandle != 0)
            {
                Function.Call((Hash)HashSetDriverAggressiveness, driverHandle, aggressiveness);
            }
        }

        public static void SetDriverAbility(int driverHandle, float ability)
        {
            if (driverHandle != 0)
            {
                Function.Call((Hash)HashSetDriverAbility, driverHandle, ability);
            }
        }

        public static void SetPedCombatAttributes(int pedHandle, int attributeId, bool enabled)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCombatAttributes, pedHandle, attributeId, enabled);
            }
        }

        public static void SetPedCombatMovement(int pedHandle, int combatMovement)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCombatMovement, pedHandle, combatMovement);
            }
        }

        public static void SetPedCombatRange(int pedHandle, int combatRange)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCombatRange, pedHandle, combatRange);
            }
        }

        public static void SetPedAccuracy(int pedHandle, int accuracy)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedAccuracy, pedHandle, accuracy);
            }
        }

        public static void SetPedFiringPattern(int pedHandle, uint patternHash)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedFiringPattern, pedHandle, unchecked((int)patternHash));
            }
        }

        public static void SetPedSeeingRange(int pedHandle, float range)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedSeeingRange, pedHandle, range);
            }
        }

        public static void SetPedHearingRange(int pedHandle, float range)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedHearingRange, pedHandle, range);
            }
        }

        public static void SetPedVisualFieldAngles(int pedHandle, float minAngle, float maxAngle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedVisualFieldMinAngle, pedHandle, minAngle);
                Function.Call((Hash)HashSetPedVisualFieldMaxAngle, pedHandle, maxAngle);
            }
        }

        public static void SetPedMaxHealth(int pedHandle, int maxHealth)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedMaxHealth, pedHandle, maxHealth < 1 ? 1 : maxHealth);
        }

        private static readonly OutputArgument LastDamageBoneArg = new OutputArgument();

        public static int GetPedLastDamageBone(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return 0;
            }

            Function.Call((Hash)HashGetPedLastDamageBone, pedHandle, LastDamageBoneArg);
            return LastDamageBoneArg.GetResult<int>();
        }

        public static void SetPedSuffersCriticalHits(int pedHandle, bool toggle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedSuffersCriticalHits, pedHandle, toggle);
            }
        }

        public static void SetPedDiesWhenInjured(int pedHandle, bool toggle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedDiesWhenInjured, pedHandle, toggle);
            }
        }

        public static int GetPedSourceOfDeath(int pedHandle)
        {
            return pedHandle == 0
                ? 0
                : Function.Call<int>((Hash)HashGetPedSourceOfDeath, pedHandle);
        }

        public static void SetPedMovementClipset(int pedHandle, string clipset, float transitionSpeed = 0.2f)
        {
            if (pedHandle == 0 || string.IsNullOrEmpty(clipset))
            {
                return;
            }

            Function.Call((Hash)HashSetPedMovementClipset, pedHandle, clipset, transitionSpeed);
        }

        public static void ResetPedMovementClipset(int pedHandle, float transitionSpeed = 0f)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashResetPedMovementClipset, pedHandle, transitionSpeed);
            }
        }

        public static void SetPedMoveRateOverride(int pedHandle, float value)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedMoveRateOverride, pedHandle, value);
            }
        }

        public static void SetPedToRagdoll(int pedHandle, int time1, int time2, int ragdollType, bool p4 = false, bool p5 = false, bool p6 = false)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedToRagdoll, pedHandle, time1, time2, ragdollType, p4, p5, p6);
            }
        }

        public static void SetBlockingOfNonTemporaryEvents(int pedHandle, bool toggle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetBlockingOfNonTemporaryEvents, pedHandle, toggle);
            }
        }

        public static void RequestAnimSet(string animSet)
        {
            if (!string.IsNullOrEmpty(animSet))
            {
                Function.Call((Hash)HashRequestAnimSet, animSet);
            }
        }

        public static bool HasAnimSetLoaded(string animSet)
        {
            return !string.IsNullOrEmpty(animSet) &&
                   Function.Call<bool>((Hash)HashHasAnimSetLoaded, animSet);
        }

        public static void SetEnableHandcuffs(int pedHandle, bool toggle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetEnableHandcuffs, pedHandle, toggle);
            }
        }

        public static void RemoveAllPedWeapons(int pedHandle, bool p1 = true)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashRemoveAllPedWeapons, pedHandle, p1);
            }
        }

        public static void SetCurrentPedWeapon(int pedHandle, uint weaponHash, bool forceInHand = true)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetCurrentPedWeapon, pedHandle, unchecked((int)weaponHash), forceInHand);
            }
        }

        public static void SetPedDropsWeaponsWhenDead(int pedHandle, bool toggle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedDropsWeaponsWhenDead, pedHandle, toggle);
            }
        }
    }
}
