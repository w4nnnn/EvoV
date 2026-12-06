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
    }
}
