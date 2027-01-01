using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        public const int RelCompanion = 0;
        public const int RelRespect = 1;
        public const int RelNeutral = 3;
        public const int RelHate = 5;

        public static uint AddRelationshipGroup(string groupName)
        {
            if (string.IsNullOrWhiteSpace(groupName))
            {
                return 0u;
            }

            using (var outHash = new OutputArgument())
            {
                Function.Call(Hash.ADD_RELATIONSHIP_GROUP, groupName, outHash);
                return unchecked((uint)outHash.GetResult<int>());
            }
        }

        public static void SetRelationshipBetweenGroups(int relationship, uint group1, uint group2)
        {
            if (group1 == 0u || group2 == 0u)
            {
                return;
            }

            Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, relationship, unchecked((int)group1), unchecked((int)group2));
        }

        public static void SetBlipFlashes(int blipHandle, bool flashes)
        {
            if (blipHandle != 0)
            {
                Function.Call(Hash.SET_BLIP_FLASHES, blipHandle, flashes);
            }
        }

        public static int AddBlipForArea(float x, float y, float z, float width, float height)
        {
            return Function.Call<int>(Hash.ADD_BLIP_FOR_AREA, x, y, z, width, height);
        }

        public static void SetBlipRotation(int blipHandle, int rotation)
        {
            if (blipHandle != 0)
            {
                Function.Call(Hash.SET_BLIP_ROTATION, blipHandle, rotation);
            }
        }

        public static void SetPedArmour(int pedHandle, int amount)
        {
            if (pedHandle != 0)
            {
                int clamped = amount < 0 ? 0 : (amount > 100 ? 100 : amount);
                Function.Call(Hash.SET_PED_ARMOUR, pedHandle, clamped);
            }
        }

        public static void TaskCombatHatedTargetsAroundPed(int pedHandle, float radius)
        {
            if (pedHandle != 0)
            {
                Function.Call(Hash.TASK_COMBAT_HATED_TARGETS_AROUND_PED, pedHandle, radius, 0);
            }
        }

        public static void TaskGoToCoordAnyMeans(int pedHandle, float x, float y, float z, float speed)
        {
            if (pedHandle != 0)
            {
                Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, pedHandle, x, y, z, speed, 0, false, 786603, 0f);
            }
        }

        public static int GetPlayerGroup(int playerId)
        {
            return Function.Call<int>(Hash.GET_PLAYER_GROUP, playerId);
        }

        public static void SetPedAsGroupMember(int pedHandle, int groupId)
        {
            if (pedHandle != 0 && groupId != 0)
            {
                Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, pedHandle, groupId);
            }
        }

        public static void RemovePedFromGroup(int pedHandle)
        {
            if (pedHandle != 0)
            {
                Function.Call(Hash.REMOVE_PED_FROM_GROUP, pedHandle);
            }
        }

        public static void SetGroupSeparationRange(int groupId, float range)
        {
            if (groupId != 0)
            {
                Function.Call(Hash.SET_GROUP_SEPARATION_RANGE, groupId, range);
            }
        }

        public static void PlaySoundFrontend(string soundName, string soundSet)
        {
            if (!string.IsNullOrWhiteSpace(soundName) && !string.IsNullOrWhiteSpace(soundSet))
            {
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, soundName, soundSet, true);
            }
        }

        public static void RequestWeaponAsset(uint weaponHash)
        {
            if (weaponHash != 0u)
            {
                Function.Call(Hash.REQUEST_WEAPON_ASSET, unchecked((int)weaponHash), 31, 0);
            }
        }

        public static int GetWeaponTypeModel(uint weaponHash)
        {
            return weaponHash == 0u ? 0 : Function.Call<int>(Hash.GET_WEAPONTYPE_MODEL, unchecked((int)weaponHash));
        }

        public static void SetPedCurrentWeaponVisible(int pedHandle, bool visible)
        {
            if (pedHandle != 0)
            {
                Function.Call(Hash.SET_PED_CURRENT_WEAPON_VISIBLE, pedHandle, visible, true, true, true);
            }
        }

        public static void TaskWanderStandard(int pedHandle)
        {
            if (pedHandle != 0)
            {
                Function.Call(Hash.TASK_WANDER_STANDARD, pedHandle, 10.0f, 10);
            }
        }

        public static void SetPedModelIsSuppressed(uint modelHash, bool suppressed)
        {
            if (modelHash != 0u)
            {
                Function.Call(Hash.SET_PED_MODEL_IS_SUPPRESSED, unchecked((int)modelHash), suppressed);
            }
        }

        public static void TaskStartScenarioInPlace(int pedHandle, string scenarioName, int unkDelay = 0, bool playEnterAnim = false)
        {
            if (pedHandle != 0 && !string.IsNullOrWhiteSpace(scenarioName))
            {
                Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, pedHandle, scenarioName, unkDelay, playEnterAnim);
            }
        }

        public static void SetWantedLevelMultiplier(float multiplier)
        {
            float clamped = multiplier < 0.1f ? 0.1f : (multiplier > 1.0f ? 1.0f : multiplier);
            Function.Call(Hash.SET_WANTED_LEVEL_MULTIPLIER, clamped);
        }
    }
}
