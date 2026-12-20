using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.Shops
{
    /// <summary>
    /// Enables 24/7 Supermarket, LTD Gasoline, and Rob's Liquor locations in EvoV Sandbox
    /// with protected map blips, proximity-streamed cashier NPCs behind each counter,
    /// counter interaction prompts (<c>[E]</c>), and a custom purchasing UI wired into
    /// <see cref="InventoryService"/> cash and item storage.
    /// </summary>
    public sealed class ShopModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "Shops";
        private const int PlayerControlGroup = 0;
        private const int CivilianPedType = 4;
        private const long CombatSuppressAfterCloseMs = 400;
        private const long ClerkSyncIntervalMs = 500;
        private const float MaxOpenDistanceSq = 6.0f * 6.0f;

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly Func<bool> _isBlocked;
        private readonly EvoVLogger _logger;
        private readonly IReadOnlyList<ShopLocation> _locations;
        private readonly HashSet<int> _blipHandles = new HashSet<int>();
        private readonly Dictionary<string, int> _clerkHandles = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly ShopUi _ui;

        private bool _isOpen;
        private bool _blipsCreated;
        private ShopLocation _activeStore;
        private uint _clerkModelHash;
        private bool _clerkModelRequested;
        private long _nextClerkSyncMs;
        private long _combatSuppressUntilMs;
        private long _lastNowMs;

        public ShopModule(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<bool> isBlocked = null,
            EvoVLogger logger = null,
            IReadOnlyList<ShopLocation> locations = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _isBlocked = isBlocked;
            _logger = logger;
            _locations = locations ?? ShopCatalog.DefaultLocations;

            _ui = new ShopUi(
                _inventory,
                _catalog,
                isBlocked: () => _isBlocked != null && _isBlocked(),
                onPurchase: HandlePurchase,
                onClose: Close,
                logger: _logger);
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public bool IsOpen => _isOpen;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0 && _blipHandles.Contains(blipHandle);
        }

        public void OnSandboxEnter()
        {
            Close();
            CurrentContextPrompt = string.Empty;
            _nextClerkSyncMs = 0;
            CreateBlips();
        }

        public void OnSandboxExit()
        {
            Close();
            CurrentContextPrompt = string.Empty;
            RemoveAllClerks();
            RemoveAllBlips();
        }

        public void Dispose()
        {
            Close();
            CurrentContextPrompt = string.Empty;
            RemoveAllClerks();
            RemoveAllBlips();
        }

        public void CloseFromKeybind()
        {
            Close();
        }

        public void Update(long nowMs)
        {
            _lastNowMs = nowMs;

            if (!_blipsCreated)
            {
                CreateBlips();
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead)
            {
                CurrentContextPrompt = string.Empty;
                if (_isOpen)
                {
                    Close();
                }

                return;
            }

            Vector3 playerPos = playerPed.Position;
            if (nowMs >= _nextClerkSyncMs)
            {
                _nextClerkSyncMs = nowMs + ClerkSyncIntervalMs;
                SyncNearbyClerks(playerPos);
            }

            if (_isOpen)
            {
                CurrentContextPrompt = string.Empty;
                if ((_isBlocked != null && _isBlocked())
                    || playerPed.IsInVehicle()
                    || (_activeStore != null && _activeStore.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > MaxOpenDistanceSq))
                {
                    Close();
                    return;
                }

                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                _ui.UpdateAndDraw(nowMs);
                return;
            }

            if (EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs))
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            ShopLocation nearby = ShopCatalog.FindStoreInRange(playerPos.X, playerPos.Y, playerPos.Z, _locations);
            if (nearby == null)
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            if (playerPed.IsInVehicle())
            {
                CurrentContextPrompt = "Turun dari kendaraan untuk belanja di " + nearby.Name;
                return;
            }

            CurrentContextPrompt = "Tekan E untuk belanja di " + nearby.Name;
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
            {
                Open(nearby);
            }
        }

        private void Open(ShopLocation store)
        {
            _activeStore = store;
            _isOpen = true;
            CurrentContextPrompt = string.Empty;
            _ui.OpenForStore(store);
            _logger?.Debug(ModuleName, $"Opened shop UI at '{store.Id}'.");
        }

        private void Close()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            _activeStore = null;
            _ui.ResetInputState();
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
            _inventory.SaveNow("shop-close");
        }

        private ShopPurchaseResult HandlePurchase(ShopOffer offer, int quantity)
        {
            if (offer == null)
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.InvalidOffer, "Item tidak valid.");
            }

            _catalog.TryGet(offer.ItemName, out ItemDef def);
            ShopPurchaseResult result = ShopPurchaseEvaluator.Execute(
                _inventory.Inventory,
                def,
                offer,
                quantity,
                getAvailableCash: () => _inventory.GetCashTotal(),
                applyCashDelta: (delta, reason) => _inventory.ApplyCashDelta(delta, reason),
                addItem: (itemName, amount) => _inventory.AddItem(itemName, amount));

            if (result.Success)
            {
                _inventory.SaveNow("shop-buy");
                _inventory.NotifyItemToast(
                    result.ItemDef,
                    ItemToastKind.Received,
                    "+BELI",
                    $"{result.Quantity}x (-${result.TotalCost:N0})");
                _logger?.Info(
                    ModuleName,
                    $"Purchased {result.Quantity}x '{result.ItemDef.Name}' for ${result.TotalCost} at '{_activeStore?.Id ?? "shop"}'.");
            }

            return result;
        }

        private void SyncNearbyClerks(Vector3 playerPos)
        {
            bool anyNeedsSpawn = false;
            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (loc == null || !loc.IsValid())
                {
                    continue;
                }

                bool hasHandle = _clerkHandles.TryGetValue(loc.Id, out int handle);
                Ped existing = hasHandle ? Entity.FromHandle(handle) as Ped : null;
                bool existsAlive = existing != null && existing.Exists() && existing.IsAlive;
                if (hasHandle && !existsAlive)
                {
                    CleanupClerkPed(handle, existing);
                    _clerkHandles.Remove(loc.Id);
                    hasHandle = false;
                }

                float distSq = loc.ClerkDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z);
                bool shouldExist = ShopClerkPolicy.ShouldClerkBeSpawned(hasHandle, distSq);
                if (shouldExist && !hasHandle)
                {
                    anyNeedsSpawn = true;
                    TrySpawnClerk(loc);
                }
                else if (!shouldExist && hasHandle)
                {
                    CleanupClerkPed(handle, existing);
                    _clerkHandles.Remove(loc.Id);
                }
            }

            if (!anyNeedsSpawn && _clerkModelRequested && _clerkModelHash != 0u)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_clerkModelHash));
                _clerkModelRequested = false;
            }
        }

        private void TrySpawnClerk(ShopLocation loc)
        {
            if (_clerkModelHash == 0u)
            {
                _clerkModelHash = EvoVNatives.GetHashKey(ShopClerkPolicy.DefaultClerkModelName);
            }

            if (_clerkModelHash == 0u)
            {
                return;
            }

            int modelInt = unchecked((int)_clerkModelHash);
            if (!EvoVNatives.HasModelLoaded(modelInt))
            {
                if (!_clerkModelRequested)
                {
                    EvoVNatives.RequestModel(modelInt);
                    _clerkModelRequested = true;
                }

                return;
            }

            EvoVNatives.RequestCollisionAtCoord(loc.ClerkX, loc.ClerkY, loc.ClerkZ);
            int pedHandle = EvoVNatives.CreatePed(
                CivilianPedType,
                _clerkModelHash,
                loc.ClerkX,
                loc.ClerkY,
                loc.ClerkZ,
                loc.ClerkHeading);
            if (pedHandle == 0)
            {
                return;
            }

            EvoVNatives.SetEntityAsMissionEntity(pedHandle, true, true);
            EvoVNatives.SetEntityHeading(pedHandle, loc.ClerkHeading);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(pedHandle, true);
            EvoVNatives.FreezeEntityPosition(pedHandle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(pedHandle, false);
            EvoVNatives.TaskStandStill(pedHandle, -1);

            if (Entity.FromHandle(pedHandle) is Ped ped && ped.Exists())
            {
                ped.IsInvincible = true;
                ped.CanRagdoll = false;
            }

            _clerkHandles[loc.Id] = pedHandle;
            _logger?.Debug(ModuleName, $"Spawned shop clerk for '{loc.Id}' (handle={pedHandle}).");
        }

        private void RemoveAllClerks()
        {
            if (_clerkHandles.Count > 0)
            {
                foreach (KeyValuePair<string, int> kv in _clerkHandles)
                {
                    Ped ped = Entity.FromHandle(kv.Value) as Ped;
                    CleanupClerkPed(kv.Value, ped);
                }

                _clerkHandles.Clear();
            }

            if (_clerkModelRequested && _clerkModelHash != 0u)
            {
                try
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_clerkModelHash));
                }
                catch
                {
                    // Ignore cleanup errors during abort.
                }

                _clerkModelRequested = false;
            }
        }

        private static void CleanupClerkPed(int handle, Ped ped)
        {
            try
            {
                if (handle != 0)
                {
                    EvoVNatives.FreezeEntityPosition(handle, false);
                }

                if (ped != null && ped.Exists())
                {
                    ped.IsInvincible = false;
                    ped.Delete();
                }
                else if (handle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(handle);
                }
            }
            catch
            {
                // Ignore entity cleanup errors during script abort or unload.
            }
        }

        private void CreateBlips()
        {
            RemoveAllBlips();

            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (loc == null || !loc.IsValid())
                {
                    continue;
                }

                int blip = EvoVNatives.AddBlipForCoord(loc.CounterX, loc.CounterY, loc.CounterZ);
                if (blip == 0)
                {
                    continue;
                }

                EvoVNatives.SetBlipSprite(blip, loc.BlipSprite);
                EvoVNatives.SetBlipColour(blip, loc.BlipColor);
                EvoVNatives.SetBlipScale(blip, 0.80f);
                EvoVNatives.SetBlipAsShortRange(blip, loc.BlipShortRange);
                EvoVNatives.SetBlipName(blip, ShopCatalog.BrandBlipName(loc.Brand));
                _blipHandles.Add(blip);
            }

            _blipsCreated = true;
            _logger?.Debug(ModuleName, $"Created {_blipHandles.Count} protected convenience store blips.");
        }

        private void RemoveAllBlips()
        {
            if (_blipHandles.Count > 0)
            {
                foreach (int blip in _blipHandles)
                {
                    try
                    {
                        if (EvoVNatives.DoesBlipExist(blip))
                        {
                            EvoVNatives.RemoveBlip(blip);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup errors during abort.
                    }
                }

                _blipHandles.Clear();
            }

            _blipsCreated = false;
        }
    }
}
