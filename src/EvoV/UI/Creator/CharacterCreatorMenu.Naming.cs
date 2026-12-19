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
        private string SuggestDefaultName()
        {
            var existingIds = CollectExistingProfileIds();
            if (!existingIds.Contains("nomad"))
            {
                return "Nomad";
            }

            for (int n = 2; n < 1000; n++)
            {
                string candidate = "Nomad " + n.ToString(CultureInfo.InvariantCulture);
                if (!existingIds.Contains(ProfileStore.SanitizeProfileId(candidate)))
                {
                    return candidate;
                }
            }

            return "Nomad";
        }

        private string GenerateUniqueProfileId(string rawName)
        {
            string baseId = ProfileStore.SanitizeProfileId(rawName);
            var existingIds = CollectExistingProfileIds();
            if (!existingIds.Contains(baseId))
            {
                return baseId;
            }

            for (int suffix = 2; suffix < 10000; suffix++)
            {
                string candidate = ProfileStore.SanitizeProfileId(baseId + "-" + suffix.ToString(CultureInfo.InvariantCulture));
                if (!existingIds.Contains(candidate))
                {
                    return candidate;
                }
            }

            return ProfileStore.SanitizeProfileId(baseId + "-" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
        }

        private HashSet<string> CollectExistingProfileIds()
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<CharacterProfile> profiles = _profileStore.ListProfiles();
            for (int i = 0; i < profiles.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(profiles[i].Id))
                {
                    ids.Add(profiles[i].Id);
                }
            }

            return ids;
        }
    }
}
