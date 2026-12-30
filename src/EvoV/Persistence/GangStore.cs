using System.Collections.Generic;
using EvoV.Diagnostics;
using EvoV.Gangs;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile gang and turf persistence: <c>characters/&lt;profileId&gt;.gangs.json</c>.
    /// Preserves faction membership, custom gang configuration, turf ownership, and diplomacy state.
    /// </summary>
    public sealed class GangStore
    {
        private readonly ProfileSidecarStore<GangSaveData> _inner;

        public GangStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<GangSaveData>(
                profilesDir,
                ".gangs.json",
                "GangStore",
                logger,
                throwOnEmptyDir: true,
                rethrowSaveErrors: true);
        }

        public GangSaveData Load(string profileId)
        {
            return _inner.Load(profileId, data =>
            {
                if (data.PlayerGangId == null)
                {
                    data.PlayerGangId = string.Empty;
                }

                if (data.Zones == null)
                {
                    data.Zones = new List<TurfZoneState>();
                }

                if (data.Diplomacy == null)
                {
                    data.Diplomacy = new List<GangDiplomacyRecord>();
                }
            });
        }

        public void Save(string profileId, GangSaveData data) => _inner.Save(profileId, data);

        public bool Delete(string profileId) => _inner.Delete(profileId);
    }
}
