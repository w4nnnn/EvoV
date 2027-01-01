using System;
using System.Collections.Generic;
using EvoV.GameBridge;

namespace EvoV.Gangs
{
    public sealed partial class GangModule
    {
        private const int HqBlipSprite = 437; // Gang HQ / Turf Attack icon
        private const int ActiveWarBlipSprite = 84; // Rampage / Active conflict icon
        private const int NeutralAreaBlipAlpha = 65;
        private const int BaseOwnedAreaBlipAlpha = 75;
        private const int AreaBlipAlphaPerLevel = 15;
        private const int AreaBlipDisplayPauseMapOnly = 3; // Pause Map only (GTA V rotating minimap glitches AddBlipForArea)

        private readonly Dictionary<string, int> _zoneBlipHandles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _zoneAreaBlipHandles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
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

            if (_zoneAreaBlipHandles.TryGetValue(zoneId, out int areaHandle) && areaHandle != 0)
            {
                try
                {
                    EvoVNatives.SetBlipFlashes(areaHandle, flashes);
                }
                catch
                {
                    // Ignore native errors during script shutdown.
                }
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
        /// Renders all 10 gang turf zones as flush AddBlipForArea rectangles on the Pause Map
        /// (with level-scaled alpha) paired with center meeting-point / HQ blips.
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
                try
                {
                    TurfZoneState zst = _service.GetZoneState(def.ZoneId);
                    bool hasOwner = zst != null && !string.IsNullOrWhiteSpace(zst.OwnerGangId);
                    int level = zst != null ? Math.Max(GangService.MinStrengthLevel, Math.Min(GangService.MaxStrengthLevel, zst.StrengthLevel)) : 1;
                    int color = _service.GetZoneBlipColor(def.ZoneId);

                    int handle = EvoVNatives.AddBlipForCoord(def.CenterX, def.CenterY, def.CenterZ);
                    if (handle != 0)
                    {
                        EvoVNatives.SetBlipSprite(handle, HqBlipSprite);
                        EvoVNatives.SetBlipColour(handle, color);
                        EvoVNatives.SetBlipScale(handle, def.IsHoodHq ? 0.92f : 0.78f);
                        EvoVNatives.SetBlipAsShortRange(handle, true);

                        string blipLabel;
                        if (hasOwner)
                        {
                            string ownerName = _service.GetFaction(zst.OwnerGangId)?.Name ?? zst.OwnerGangId;
                            string hqTag = def.IsHoodHq ? " HQ" : string.Empty;
                            blipLabel = $"{def.DisplayName}{hqTag} ({ownerName} · Lv.{level})";
                        }
                        else
                        {
                            blipLabel = $"{def.DisplayName} (Netral)";
                        }

                        EvoVNatives.SetBlipName(handle, blipLabel);
                        _zoneBlipHandles[def.ZoneId] = handle;
                        _protectedBlipHandles.Add(handle);
                    }

                    TurfAreaBounds area = def.Area;
                    int areaHandle = EvoVNatives.AddBlipForArea(area.AreaCenterX, area.AreaCenterY, 0f, area.Width, area.Height);
                    if (areaHandle != 0)
                    {
                        int alpha = hasOwner
                            ? BaseOwnedAreaBlipAlpha + ((level - 1) * AreaBlipAlphaPerLevel)
                            : NeutralAreaBlipAlpha;
                        EvoVNatives.SetBlipRotation(areaHandle, area.Rotation);
                        EvoVNatives.SetBlipColour(areaHandle, color);
                        EvoVNatives.SetBlipAlpha(areaHandle, alpha);
                        EvoVNatives.SetBlipAsShortRange(areaHandle, true);
                        EvoVNatives.SetBlipDisplay(areaHandle, AreaBlipDisplayPauseMapOnly);
                        _zoneAreaBlipHandles[def.ZoneId] = areaHandle;
                        _protectedBlipHandles.Add(areaHandle);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Warn("GangModule", $"Failed creating turf blip for '{def.ZoneId}': {ex.Message}");
                }
            }
        }

        public void RemoveAllTurfBlips()
        {
            RemoveActiveWarTempBlip();

            foreach (KeyValuePair<string, int> pair in _zoneAreaBlipHandles)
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

            _zoneAreaBlipHandles.Clear();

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
