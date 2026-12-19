using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.Survival
{
    /// <summary>
    /// Tracks nearby NPCs' carried cash and dropped pickup objects so freemode Sandbox characters
    /// reliably receive cash when picking up drops from defeated NPCs.
    /// </summary>
    public sealed class PedCashPickupModule : IEvoVModule
    {
        private const string ModuleName = "CashPickup";
        private const float PedScanRadius = 32f;
        private const float PropScanRadius = 35f;

        private readonly SurvivalStateService _survivalState;
        private readonly WalletIsolationService _walletService;
        private readonly EvoVLogger _logger;
        private readonly PedCashPickupTracker _tracker = new PedCashPickupTracker();

        public PedCashPickupModule(
            SurvivalStateService survivalState,
            WalletIsolationService walletService,
            EvoVLogger logger = null)
        {
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _walletService = walletService ?? throw new ArgumentNullException(nameof(walletService));
            _logger = logger;
        }

        public string Name => ModuleName;

        public int IntervalMs => 150;

        public void OnSandboxEnter()
        {
            _tracker.Reset();
            EvoVNatives.SetAmbientPedsDropMoney(false);
        }

        public void OnSandboxExit()
        {
            _tracker.Reset();
            EvoVNatives.SetAmbientPedsDropMoney(true);
        }

        public void RegisterExternalCashDrop(long nowMs, float x, float y, float z, int cashValue, int sourcePedHandle = 0)
        {
            _tracker.RegisterExternalCashDrop(nowMs, x, y, z, cashValue, sourcePedHandle);
        }

        public void Update(long nowMs)
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            Ped playerPed = Game.Player?.Character;
            if (profile == null || playerPed == null || !playerPed.Exists())
            {
                return;
            }

            Vector3 playerPos = playerPed.Position;
            bool isPlayerAlive = !playerPed.IsDead && !Game.Player.IsDead;

            var pedObs = new List<PedCashObservation>();
            Ped[] nearbyPeds = World.GetNearbyPeds(playerPed, PedScanRadius);
            if (nearbyPeds != null)
            {
                for (int i = 0; i < nearbyPeds.Length; i++)
                {
                    Ped p = nearbyPeds[i];
                    if (p == null || !p.Exists() || p.IsPlayer || !p.IsHuman)
                    {
                        continue;
                    }

                    Vector3 pos = p.Position;
                    bool isDeadOrInjured = p.IsDead || p.IsInjured;
                    if (!isDeadOrInjured)
                    {
                        // Prevent NPCs (including cops) from spawning native weapon pickups on death;
                        // dead-NPC looting will be handled through the dedicated EvoV loot UI.
                        EvoVNatives.SetPedDropsWeaponsWhenDead(p.Handle, false);
                    }

                    Weapon currentWeapon = p.Weapons?.Current;
                    bool hasWeapon = currentWeapon != null && currentWeapon.Hash != WeaponHash.Unarmed;
                    int money = EvoVNatives.GetPedMoney(p.Handle);

                    pedObs.Add(new PedCashObservation(
                        p.Handle,
                        money,
                        isDeadOrInjured,
                        hasWeapon,
                        pos.X,
                        pos.Y,
                        pos.Z));
                }
            }

            var propObs = new List<PickupPropObservation>();
            var propsByHandle = new Dictionary<int, Prop>();
            Prop[] nearbyProps = World.GetNearbyPickupObjects(playerPos, PropScanRadius);
            if (nearbyProps != null)
            {
                for (int i = 0; i < nearbyProps.Length; i++)
                {
                    Prop pr = nearbyProps[i];
                    if (pr == null || !pr.Exists())
                    {
                        continue;
                    }

                    Vector3 pos = pr.Position;
                    uint modelHash = unchecked((uint)pr.Model.Hash);
                    propObs.Add(new PickupPropObservation(pr.Handle, modelHash, pos.X, pos.Y, pos.Z));
                    propsByHandle[pr.Handle] = pr;
                }
            }

            CashPickupTickResult result = _tracker.Update(
                nowMs,
                playerPos.X,
                playerPos.Y,
                playerPos.Z,
                isPlayerAlive,
                pedObs,
                propObs);

            for (int i = 0; i < result.DebugEvents.Count; i++)
            {
                _logger?.Debug(ModuleName, result.DebugEvents[i]);
            }

            for (int i = 0; i < result.ForceDeletePropHandles.Count; i++)
            {
                int handle = result.ForceDeletePropHandles[i];
                if (propsByHandle.TryGetValue(handle, out Prop prop) && prop.Exists())
                {
                    prop.Delete();
                }
            }

            if (result.CollectedCash > 0)
            {
                _walletService.CreditPickupCash(profile, result.CollectedCash, "npc-pickup");
            }
        }
    }
}
