using System;
using System.Collections.Generic;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using GTA;
using GTA.UI;
using LemonUI;
using LemonUI.Menus;
using Direction = LemonUI.Menus.Direction;

namespace EvoV.UI
{
    public sealed partial class CharacterCreatorMenu
    {
        private static SpawnPresetOption[] BuildSpawnOptions()
        {
            IReadOnlyList<SpawnPointPreset> presets = SpawnPresets.All;
            var result = new SpawnPresetOption[presets.Count];
            for (int i = 0; i < presets.Count; i++)
            {
                result[i] = new SpawnPresetOption(presets[i]);
            }

            return result;
        }

        private static PresetOption[] BuildPresetOptions(CharacterGender gender)
        {
            IReadOnlyList<CreatorPreset> presets = CreatorPresets.GetPresets(gender);
            var result = new PresetOption[presets.Count];
            for (int i = 0; i < presets.Count; i++)
            {
                result[i] = new PresetOption(presets[i]);
            }

            return result;
        }
    }
}
