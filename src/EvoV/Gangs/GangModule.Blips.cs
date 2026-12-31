using System;
using System.Collections.Generic;
using EvoV.GameBridge;

namespace EvoV.Gangs
{
    public sealed partial class GangModule
    {
        private const int HqBlipSprite = 437; // Gang HQ / Turf Attack icon
        private const int ActiveWarBlipSprite = 84; // Rampage / Active conflict icon

        private readonly Dictionary<string, int> _zoneBlipHandles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _protectedBlipHandles = new HashSet<int>();
        private int _activeWarTempBlipHandle;

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0 && _protectedBlipHandles.Contains(blipHandle);
        }

        public void SetZoneBlipFlashing(string zoneId, bool flashes)
        {
            if (string.IsNullOrWhiteSpace(zoneId))
            {
                return;
            }

            if (_zoneBlipHandles.TryGetValue(zoneId, out int handle) && handle != 0)
            {
                try
                {
                    EvoVNatives.SetBlipFlashes(handle, flashes);
                }
                catch
                {
                    // Ignore native errors during script shutdown.
                }

                return;
            }

            // Non-HQ border zone: show a temporary flashing war blip during active combat only.
            if (flashes)
            {
                RemoveActiveWarTempBlip();
                TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
                if (def != null)
                {
                    try
                    {
                        int tempBlip = EvoVNatives.AddBlipForCoord(def.CenterX, def.CenterY, def.CenterZ);
                        if (tempBlip != 0)
                        {
                            EvoVNatives.SetBlipSprite(tempBlip, ActiveWarBlipSprite);
                            EvoVNatives.SetBlipColour(tempBlip, 1);
                            EvoVNatives.SetBlipScale(tempBlip, 0.9f);
                            EvoVNatives.SetBlipAsShortRange(tempBlip, false);
                            EvoVNatives.SetBlipName(tempBlip, $"Perang: {def.DisplayName}");
                            EvoVNatives.SetBlipFlashes(tempBlip, true);
                            _activeWarTempBlipHandle = tempBlip;
                            _protectedBlipHandles.Add(tempBlip);
                        }
                    }
                    catch
                    {
                        // Ignore transient blip creation errors.
                    }
                }
            }
            else
            {
                RemoveActiveWarTempBlip();
            }
        }

        /// <summary>
        /// Opsi A Clean Pause Map: renders only the 6 HQ Hood center blips on the native GTA V map
        /// (no cluttered radius circles). Full polygon borders live inside TurfNet on EvoV Mobile.
        /// </summary>
        public void RefreshAllTurfBlips()
        {
            RemoveAllTurfBlips();

            if (!_isSandboxActive)
            {
                return;
            }

            IReadOnlyList<TurfZoneDefinition> defs = _service.GetAllZoneDefinitions();
            for (int i = 0; i < defs.Count; i++)
            {
                TurfZoneDefinition def = defs[i];
                if (!def.IsHoodHq)
                {
                    continue;
                }

                try
                {
                    int handle = EvoVNatives.AddBlipForCoord(def.CenterX, def.CenterY, def.CenterZ);
                    if (handle == 0)
                    {
                        continue;
                    }

                    int color = _service.GetZoneBlipColor(def.ZoneId);
                    EvoVNatives.SetBlipSprite(handle, HqBlipSprite);
                    EvoVNatives.SetBlipColour(handle, color);
                    EvoVNatives.SetBlipScale(handle, 0.92f);
                    EvoVNatives.SetBlipAsShortRange(handle, false);

                    TurfZoneState zst = _service.GetZoneState(def.ZoneId);
                    string ownerName = zst != null && !string.IsNullOrWhiteSpace(zst.OwnerGangId)
                        ? (_service.GetFaction(zst.OwnerGangId)?.Name ?? zst.OwnerGangId)
                        : "Netral";
                    EvoVNatives.SetBlipName(handle, $"{def.DisplayName} HQ ({ownerName})");

                    _zoneBlipHandles[def.ZoneId] = handle;
                    _protectedBlipHandles.Add(handle);
                }
                catch (Exception ex)
                {
                    _logger?.Warn("GangModule", $"Failed creating HQ blip for '{def.ZoneId}': {ex.Message}");
                }
            }
        }

        public void RemoveAllTurfBlips()
        {
            RemoveActiveWarTempBlip();

            foreach (KeyValuePair<string, int> pair in _zoneBlipHandles)
            {
                try
                {
                    if (pair.Value != 0)
                    {
                        _protectedBlipHandles.Remove(pair.Value);
                        EvoVNatives.RemoveBlip(pair.Value);
                    }
                }
                catch
                {
                    // Ignore cleanup errors during script abort or unload.
                }
            }

            _zoneBlipHandles.Clear();
        }

        private void RemoveActiveWarTempBlip()
        {
            if (_activeWarTempBlipHandle == 0)
            {
                return;
            }

            try
            {
                _protectedBlipHandles.Remove(_activeWarTempBlipHandle);
                EvoVNatives.RemoveBlip(_activeWarTempBlipHandle);
            }
            catch
            {
                // Ignore cleanup errors.
            }

            _activeWarTempBlipHandle = 0;
        }
    }
}
