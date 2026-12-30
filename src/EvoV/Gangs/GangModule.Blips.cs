using System;
using System.Collections.Generic;
using EvoV.GameBridge;

namespace EvoV.Gangs
{
    public sealed partial class GangModule
    {
        private const int TurfBlipAlpha = 78;

        private readonly Dictionary<string, int> _zoneBlipHandles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _protectedBlipHandles = new HashSet<int>();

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
            }
        }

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
                    int handle = EvoVNatives.AddBlipForRadius(def.CenterX, def.CenterY, def.CenterZ, def.Radius);
                    if (handle == 0)
                    {
                        continue;
                    }

                    int color = _service.GetZoneBlipColor(def.ZoneId);
                    EvoVNatives.SetBlipColour(handle, color);
                    EvoVNatives.SetBlipAlpha(handle, TurfBlipAlpha);

                    _zoneBlipHandles[def.ZoneId] = handle;
                    _protectedBlipHandles.Add(handle);
                }
                catch (Exception ex)
                {
                    _logger?.Warn("GangModule", $"Failed creating turf blip for '{def.ZoneId}': {ex.Message}");
                }
            }
        }

        public void RemoveAllTurfBlips()
        {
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
    }
}
