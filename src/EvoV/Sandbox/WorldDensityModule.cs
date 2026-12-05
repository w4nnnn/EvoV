using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;

namespace EvoV.Sandbox
{
    /// <summary>
    /// Applies configurable per-frame pedestrian and vehicle density multipliers while Sandbox mode is active.
    /// </summary>
    public sealed partial class WorldDensityModule : IEvoVModule
    {
        private const string ModuleName = "WorldDensity";

        private readonly EvoVConfig _config;
        private readonly EvoVLogger _logger;

        public WorldDensityModule(EvoVConfig config, EvoVLogger logger = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public void OnSandboxEnter()
        {
            _logger?.Debug(ModuleName, $"Density controller active (Ped={ClampDensity(_config.PedDensity):F2}, Vehicle={ClampDensity(_config.VehicleDensity):F2}).");
        }

        public void OnSandboxExit()
        {
            _logger?.Debug(ModuleName, "Density controller released.");
        }

        public void Update(long nowMs)
        {
            float pedDensity = ClampDensity(_config.PedDensity);
            float vehicleDensity = ClampDensity(_config.VehicleDensity);

            EvoVNatives.SetPedDensityMultiplierThisFrame(pedDensity);
            EvoVNatives.SetScenarioPedDensityMultiplierThisFrame(pedDensity, pedDensity);
            EvoVNatives.SetVehicleDensityMultiplierThisFrame(vehicleDensity);
            EvoVNatives.SetRandomVehicleDensityMultiplierThisFrame(vehicleDensity);
            EvoVNatives.SetParkedVehicleDensityMultiplierThisFrame(vehicleDensity);
        }
    }
}
