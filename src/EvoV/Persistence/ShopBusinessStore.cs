using System.Collections.Generic;
using EvoV.Diagnostics;
using EvoV.Shops;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile retail store business persistence: <c>characters/&lt;profileId&gt;.businesses.json</c>.
    /// Preserves owned/leased store state, stock levels, safe balances, and lifetime metrics.
    /// </summary>
    public sealed class ShopBusinessStore
    {
        private readonly ProfileSidecarStore<ProfileBusinessesData> _inner;

        public ShopBusinessStore(string profilesDir, EvoVLogger logger = null)
        {
            _inner = new ProfileSidecarStore<ProfileBusinessesData>(
                profilesDir,
                ".businesses.json",
                "ShopBusinessStore",
                logger,
                throwOnEmptyDir: true,
                rethrowSaveErrors: true);
        }

        public ProfileBusinessesData Load(string profileId)
        {
            return _inner.Load(profileId, data =>
            {
                if (data.Stores == null)
                {
                    data.Stores = new List<ShopBusinessRecord>();
                }
            });
        }

        public void Save(string profileId, ProfileBusinessesData data) => _inner.Save(profileId, data);

        public bool Delete(string profileId) => _inner.Delete(profileId);
    }
}
