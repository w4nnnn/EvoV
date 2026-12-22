using System.Collections.Generic;
using EvoV.Diagnostics;
using EvoV.Shops;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile store robbery state persistence: <c>characters/&lt;profileId&gt;.shops.json</c>.
    /// Preserves per-store anti-farm cooldowns and safe-cracked flags across sessions.
    /// </summary>
    public sealed class ShopRobberyStore
    {
        private readonly ProfileSidecarStore<ShopRobberyPersistenceData> _inner;

        public ShopRobberyStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<ShopRobberyPersistenceData>(
                profilesDir, ".shops.json", "ShopRobberyStore", logger, throwOnEmptyDir: true, rethrowSaveErrors: true);
        }

        public ShopRobberyPersistenceData Load(string profileId)
        {
            return _inner.Load(profileId, data =>
            {
                if (data.Stores == null)
                {
                    data.Stores = new List<ShopRobberyStoreState>();
                }
            });
        }

        public void Save(string profileId, ShopRobberyPersistenceData data) => _inner.Save(profileId, data);

        public bool Delete(string profileId) => _inner.Delete(profileId);
    }
}
