using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Control = GTA.Control;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    /// <summary>
    /// Runtime GTA V controller for Tahap 2 Retail Business activities:
    /// 1) Player-driven self-restock cargo delivery runs (using the player's own vehicle)
    ///    from regional wholesale depots to player-managed stores at 50% wholesale discount.
    /// 2) Dynamic operational store events (Emergency Supply surges & armed Thief Disturbances)
    ///    with protected blips, GPS routing, hostile thief spawning/resolution, and borderless
    ///    Dark Glass HUD status strips.
    /// </summary>
    internal sealed partial class ShopBusinessMissionController : IDisposable
    {
        private const string ModuleName = "ShopBusinessMission";
        private const int PlayerControlGroup = 0;
        private const int GangPedType = 26;

        private const float DepotInteractRadiusMeters = 14.0f;
        private const float DepotVehicleRangeMeters = 16.0f;
        private const float StoreDropoffRadiusMeters = 20.0f;
        private const float ThiefSpawnTriggerRadiusMeters = 52.0f;
        private const float ThiefCombatEngageRadiusMeters = 32.0f;
        private const float ThiefFleeClearedRadiusMeters = 68.0f;

        private const int BlipSpriteCargo = 478;    // Crate / Cargo box
        private const int BlipSpriteDropoff = 52;   // Shop
        private const int BlipSpriteAlert = 161;    // Alert / Emergency
        private const int BlipColorCargo = 5;       // Yellow
        private const int BlipColorDropoff = 2;     // Green
        private const int BlipColorAlert = 1;       // Red

        private static readonly string[] ThiefModelNames =
        {
            "g_m_y_mexgoon_01",
            "g_m_y_salvagoon_01"
        };

        private static readonly Color AmberText = Color.FromArgb(255, 240, 196, 92);

        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _hudCanvas = new EvoVUiCanvas();
        private readonly List<int> _thiefPedHandles = new List<int>(2);
        private readonly List<int> _thiefBlipHandles = new List<int>(2);
        private readonly HashSet<int> _protectedBlips = new HashSet<int>();

        private ActiveRestockMission _mission;
        private int _missionBlipHandle;
        private int _eventBlipHandle;
        private string _eventBlipStoreId = string.Empty;
        private ShopOperationalEventKind _eventBlipKind = ShopOperationalEventKind.None;

        private string _thiefSpawnedForStoreId = string.Empty;
        private bool _thievesEngaged;
        private uint[] _thiefModelHashes;
        private bool _thiefModelsRequested;

        public ShopBusinessMissionController(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public ActiveRestockMission ActiveMission => _mission;

        public bool HasActiveMission => _mission != null;

        public bool IsMissionForStore(string storeId)
        {
            return _mission != null
                && !string.IsNullOrWhiteSpace(storeId)
                && string.Equals(_mission.StoreId, storeId, StringComparison.OrdinalIgnoreCase);
        }

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0 && _protectedBlips.Contains(blipHandle);
        }

        public bool TryStartSelfRestock(ShopLocation store, ShopBusinessService service, out string message)
        {
            if (store == null || service == null)
            {
                message = "Toko tidak valid.";
                return false;
            }

            if (_mission != null)
            {
                message = $"Masih ada misi antar stok aktif untuk {_mission.StoreName}.";
                return false;
            }

            if (!service.CanStartSelfRestock(store.Id, out int wholesaleCost, out bool isEmergency, out string reason))
            {
                message = reason;
                return false;
            }

            ShopDepotLocation depot = ShopDepotCatalog.SelectDepotForStore(store);
            if (depot == null)
            {
                message = "Gudang grosir tidak tersedia.";
                return false;
            }

            _mission = new ActiveRestockMission(store.Id, store.Name, depot, wholesaleCost, isEmergency);
            SetMissionTargetBlip(depot.X, depot.Y, depot.Z, BlipSpriteCargo, BlipColorCargo, "Gudang Grosir: " + depot.Name);
            EvoVNatives.SetNewWaypoint(depot.X, depot.Y);

            message = $"Misi antar stok dimulai! Ambil kargo di {depot.Name} (biaya grosir ${wholesaleCost:N0}).";
            EvoVToast.Post($"~g~EvoV: Misi Antar Stok aktif! Menuju {depot.Name} dengan kendaraanmu.", false);
            _logger?.Info(ModuleName, $"Started self-restock mission for '{store.Id}' via depot '{depot.Id}' (wholesale=${wholesaleCost}).");
            return true;
        }

        public bool TryStartSelfRestockCart(
            ShopLocation store,
            ShopBusinessService service,
            IReadOnlyList<ShopItemStockEntry> orderedItems,
            out string message,
            Func<string, EvoV.Inventory.ItemDef> resolveDef = null)
        {
            if (store == null || service == null)
            {
                message = "Toko tidak valid.";
                return false;
            }

            if (_mission != null)
            {
                message = $"Masih ada misi antar stok aktif untuk {_mission.StoreName}.";
                return false;
            }

            if (orderedItems == null || orderedItems.Count == 0)
            {
                return TryStartSelfRestock(store, service, out message);
            }

            if (resolveDef != null
                && !service.CanWarehouseFitCart(
                    store.Id,
                    orderedItems,
                    resolveDef,
                    out float cartWeightKg,
                    out float remainingWeightKg,
                    out int neededNewSlots,
                    out int freeSlots))
            {
                message = neededNewSlots > freeSlots
                    ? $"Slot gudang tidak cukup (butuh {neededNewSlots} slot, sisa {freeSlots})."
                    : $"Kapasitas berat gudang tidak cukup (butuh +{cartWeightKg:0.0} kg, sisa {remainingWeightKg:0.0} kg).";
                return false;
            }

            int wholesaleCost = service.ComputeCartRestockCost(store.Id, orderedItems, selfDelivery: true, out int totalUnits);
            if (totalUnits <= 0)
            {
                message = "Keranjang restok masih kosong.";
                return false;
            }

            ShopDepotLocation depot = ShopDepotCatalog.SelectDepotForStore(store);
            if (depot == null)
            {
                message = "Gudang grosir tidak tersedia.";
                return false;
            }

            var snapshot = new List<ShopItemStockEntry>(orderedItems.Count);
            for (int i = 0; i < orderedItems.Count; i++)
            {
                if (orderedItems[i] != null && orderedItems[i].Quantity > 0)
                {
                    snapshot.Add(new ShopItemStockEntry(orderedItems[i].ItemName, orderedItems[i].Quantity));
                }
            }

            bool isEmergency = service.HasEmergencySupplyFor(store.Id);
            _mission = new ActiveRestockMission(store.Id, store.Name, depot, wholesaleCost, isEmergency, snapshot);
            SetMissionTargetBlip(depot.X, depot.Y, depot.Z, BlipSpriteCargo, BlipColorCargo, "Gudang Grosir: " + depot.Name);
            EvoVNatives.SetNewWaypoint(depot.X, depot.Y);

            message = $"Misi antar {totalUnits} unit dimulai! Ambil di {depot.Name} (${wholesaleCost:N0}).";
            EvoVToast.Post($"~g~EvoV: Misi Antar {totalUnits} unit aktif! Menuju {depot.Name} dengan kendaraanmu.", false);
            _logger?.Info(ModuleName, $"Started custom self-restock cart for '{store.Id}' ({totalUnits} units, wholesale=${wholesaleCost}).");
            return true;
        }

        public void CancelRestockMission(string reason, bool showToast = true)
        {
            if (_mission == null)
            {
                return;
            }

            string storeName = _mission.StoreName;
            _mission = null;
            RemoveMissionBlip();

            if (showToast && !string.IsNullOrWhiteSpace(reason))
            {
                EvoVToast.Post($"~y~EvoV: Misi antar stok {storeName} dibatalkan ({reason}).", false);
            }

            _logger?.Info(ModuleName, $"Cancelled self-restock mission for '{storeName}' ({reason}).");
        }

        public void Reset(Func<int, string, bool> refundBank = null)
        {
            if (refundBank != null)
            {
                if (_mission != null
                    && _mission.Stage == ShopRestockMissionStage.DeliverToStore
                    && _mission.WholesaleCost > 0)
                {
                    if (refundBank(_mission.WholesaleCost, $"Refund Kargo {_mission.StoreName}"))
                    {
                        _logger?.Info(ModuleName, $"Refunded ${_mission.WholesaleCost} wholesale cargo for '{_mission.StoreId}' on reset.");
                    }
                }

                if (_courierDelivery != null
                    && _courierDelivery.Stage != ShopCourierDeliveryStage.Departing
                    && _courierDelivery.PaidCost > 0)
                {
                    if (refundBank(_courierDelivery.PaidCost, $"Refund Kurir {_courierDelivery.StoreName}"))
                    {
                        _logger?.Info(ModuleName, $"Refunded ${_courierDelivery.PaidCost} pending courier delivery for '{_courierDelivery.StoreId}' on reset.");
                    }
                }
            }

            _mission = null;
            RemoveMissionBlip();
            RemoveEventBlip();
            CleanupThieves();
            CleanupCourierDelivery();
        }

        public void Dispose()
        {
            Reset();
        }

        public void Update(
            long nowMs,
            Ped playerPed,
            Vector3 playerPos,
            ShopBusinessService service,
            Func<string, ShopLocation> findLocation,
            Func<int> getBankBalance,
            Func<int, string, bool> applyBankDelta,
            Action saveBusinessState,
            bool suppressHud,
            out bool hasWorldPrompt)
        {
            hasWorldPrompt = false;
            if (playerPed == null || !playerPed.Exists() || service == null)
            {
                return;
            }

            // 1) Update self-restock cargo mission
            if (_mission != null)
            {
                UpdateRestockMission(
                    playerPed,
                    playerPos,
                    service,
                    findLocation,
                    getBankBalance,
                    applyBankDelta,
                    saveBusinessState,
                    ref hasWorldPrompt);
            }

            // 1b) Update physical NPC courier delivery
            if (_courierDelivery != null)
            {
                UpdateCourierDelivery(
                    nowMs,
                    playerPed,
                    playerPos,
                    service,
                    findLocation,
                    saveBusinessState,
                    ref hasWorldPrompt);
            }

            // 2) Update operational event runtime (blip + thief encounter)
            ActiveShopOperationalEvent activeEvent = service.ActiveOperationalEvent;
            UpdateOperationalEventRuntime(
                activeEvent,
                playerPed,
                playerPos,
                service,
                findLocation,
                applyBankDelta,
                saveBusinessState);

            // 3) Draw minimalist Dark Glass HUD strip when mission, courier, or event is active
            if (!suppressHud && (_mission != null || HasActiveCourierDelivery || service.ActiveOperationalEvent != null))
            {
                DrawMissionAndEventHud(playerPos, service.ActiveOperationalEvent, findLocation);
            }
        }

        private void UpdateRestockMission(
            Ped playerPed,
            Vector3 playerPos,
            ShopBusinessService service,
            Func<string, ShopLocation> findLocation,
            Func<int> getBankBalance,
            Func<int, string, bool> applyBankDelta,
            Action saveBusinessState,
            ref bool hasWorldPrompt)
        {
            // Abort cleanly if store is no longer managed (e.g. lease expired mid-run)
            if (!service.IsPlayerManaged(_mission.StoreId))
            {
                CancelRestockMission("kontrak toko berakhir", showToast: true);
                return;
            }

            ShopLocation targetStore = findLocation?.Invoke(_mission.StoreId);
            if (targetStore == null)
            {
                CancelRestockMission("lokasi toko tidak ditemukan", showToast: false);
                return;
            }

            if (_mission.Stage == ShopRestockMissionStage.PickupAtDepot)
            {
                ShopDepotLocation depot = _mission.Depot;
                Vector3 depotPos = new Vector3(depot.X, depot.Y, depot.Z);
                float dist = Vector3.Distance(playerPos, depotPos);

                if (dist <= DepotInteractRadiusMeters)
                {
                    Vehicle candidateVeh = ResolvePlayerCargoVehicle(playerPed, depotPos, DepotVehicleRangeMeters);
                    hasWorldPrompt = true;

                    if (candidateVeh == null)
                    {
                        WorldPromptUi.TryDrawAtWorldPos(
                            depotPos + new Vector3(0f, 0f, 1.1f),
                            string.Empty,
                            "Bawa Kendaraan",
                            "Parkir mobil dekat area muat",
                            WorldPromptTone.Warning);
                        return;
                    }

                    string costSub = _mission.WholesaleCost > 0
                        ? $"Modal grosir ${(_mission.WholesaleCost):N0}"
                        : "Gratis";
                    WorldPromptUi.TryDrawAtWorldPos(
                        depotPos + new Vector3(0f, 0f, 1.1f),
                        "E",
                        "Muat Kargo Stok",
                        costSub,
                        WorldPromptTone.Primary);

                    EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                    if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                    {
                        int bank = getBankBalance != null ? getBankBalance() : 0;
                        bool charged = service.TryChargeWholesaleCargo(
                            _mission.StoreId,
                            _mission.WholesaleCost,
                            bank,
                            (cost, txTitle) => applyBankDelta != null && applyBankDelta(-cost, $"Grosir {_mission.StoreName}"),
                            out string msg);

                        if (!charged)
                        {
                            EvoVNatives.PlaySoundFrontend(-1, "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                            EvoVToast.Post("~r~EvoV: " + msg, false);
                            return;
                        }

                        _mission.CargoVehicleHandle = candidateVeh.Handle;
                        _mission.Stage = ShopRestockMissionStage.DeliverToStore;
                        saveBusinessState?.Invoke();

                        SetMissionTargetBlip(
                            targetStore.CounterX,
                            targetStore.CounterY,
                            targetStore.CounterZ,
                            BlipSpriteDropoff,
                            BlipColorDropoff,
                            "Antar Kargo: " + targetStore.Name);
                        EvoVNatives.SetNewWaypoint(targetStore.CounterX, targetStore.CounterY);

                        EvoVNatives.PlaySoundFrontend(-1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
                        EvoVToast.Post("~g~EvoV: " + msg, false);
                        _logger?.Info(ModuleName, $"Loaded wholesale cargo for '{_mission.StoreId}' into vehicle {candidateVeh.Handle}.");
                    }
                }
            }
            else if (_mission.Stage == ShopRestockMissionStage.DeliverToStore)
            {
                Vehicle cargoVeh = _mission.CargoVehicleHandle != 0
                    ? Entity.FromHandle(_mission.CargoVehicleHandle) as Vehicle
                    : null;

                if (cargoVeh == null || !cargoVeh.Exists() || cargoVeh.IsDead)
                {
                    CancelRestockMission("kendaraan pembawa kargo hancur", showToast: true);
                    return;
                }

                Vector3 storePos = new Vector3(targetStore.CounterX, targetStore.CounterY, targetStore.CounterZ);
                float playerDist = Vector3.Distance(playerPos, storePos);
                float vehDist = Vector3.Distance(cargoVeh.Position, storePos);

                if (playerDist <= StoreDropoffRadiusMeters && vehDist <= StoreDropoffRadiusMeters + 8.0f)
                {
                    hasWorldPrompt = true;
                    Vector3 promptPos = cargoVeh.Position + new Vector3(0f, 0f, 1.35f);
                    WorldPromptUi.TryDrawAtWorldPos(
                        promptPos,
                        "E",
                        "Bongkar Kargo Stok",
                        targetStore.Name,
                        WorldPromptTone.Primary);

                    EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                    if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                    {
                        if (service.CompleteSelfRestockDelivery(_mission.StoreId, out int bonus, out string msg, _mission.OrderedItems))
                        {
                            saveBusinessState?.Invoke();
                            EvoVNatives.PlaySoundFrontend(-1, "MISSION_PASS_NOTIFY", "HUD_AWARDS", true);
                            EvoVToast.Post("~g~EvoV: " + msg, false);
                            _logger?.Info(ModuleName, $"Completed self-restock delivery at '{_mission.StoreId}' (bonus=${bonus}).");
                        }

                        _mission = null;
                        RemoveMissionBlip();
                    }
                }
            }
        }

        private void UpdateOperationalEventRuntime(
            ActiveShopOperationalEvent activeEvent,
            Ped playerPed,
            Vector3 playerPos,
            ShopBusinessService service,
            Func<string, ShopLocation> findLocation,
            Func<int, string, bool> applyBankDelta,
            Action saveBusinessState)
        {
            if (activeEvent == null)
            {
                RemoveEventBlip();
                if (_thiefPedHandles.Count > 0 || !string.IsNullOrEmpty(_thiefSpawnedForStoreId))
                {
                    CleanupThieves();
                }

                return;
            }

            ShopLocation store = findLocation?.Invoke(activeEvent.StoreId);
            if (store == null)
            {
                return;
            }

            // Keep event blip synced
            if (!string.Equals(_eventBlipStoreId, activeEvent.StoreId, StringComparison.OrdinalIgnoreCase)
                || _eventBlipKind != activeEvent.Kind
                || _eventBlipHandle == 0
                || !EvoVNatives.DoesBlipExist(_eventBlipHandle))
            {
                RemoveEventBlip();
                int blip = EvoVNatives.AddBlipForCoord(store.CounterX, store.CounterY, store.CounterZ);
                if (blip != 0)
                {
                    EvoVNatives.SetBlipSprite(blip, BlipSpriteAlert);
                    EvoVNatives.SetBlipColour(blip, activeEvent.Kind == ShopOperationalEventKind.ThiefDisturbance ? BlipColorAlert : BlipColorCargo);
                    EvoVNatives.SetBlipScale(blip, 0.95f);
                    EvoVNatives.SetBlipAsShortRange(blip, false);
                    EvoVNatives.SetBlipName(blip, activeEvent.ShortLabel + ": " + store.Name);
                    _eventBlipHandle = blip;
                    _protectedBlips.Add(blip);
                }

                _eventBlipStoreId = activeEvent.StoreId;
                _eventBlipKind = activeEvent.Kind;
            }

            // Thief Disturbance runtime: spawn 2 armed thieves when player arrives near the store
            if (activeEvent.Kind != ShopOperationalEventKind.ThiefDisturbance)
            {
                if (_thiefPedHandles.Count > 0 || !string.IsNullOrEmpty(_thiefSpawnedForStoreId))
                {
                    CleanupThieves();
                }

                return;
            }

            Vector3 storePos = new Vector3(store.CounterX, store.CounterY, store.CounterZ);
            float distToStore = Vector3.Distance(playerPos, storePos);

            if (!string.Equals(_thiefSpawnedForStoreId, activeEvent.StoreId, StringComparison.OrdinalIgnoreCase))
            {
                if (distToStore <= ThiefSpawnTriggerRadiusMeters)
                {
                    TrySpawnThieves(store, activeEvent.StoreId);
                }

                return;
            }

            // Monitor spawned thieves
            int remainingThreats = 0;
            bool playerShooting = EvoVNatives.IsPedShooting(playerPed.Handle);

            for (int i = 0; i < _thiefPedHandles.Count; i++)
            {
                int handle = _thiefPedHandles[i];
                int blip = i < _thiefBlipHandles.Count ? _thiefBlipHandles[i] : 0;
                Ped ped = handle != 0 ? Entity.FromHandle(handle) as Ped : null;

                bool alive = ped != null && ped.Exists() && !ped.IsDead && !ped.IsInjured;
                bool inArea = alive && Vector3.Distance(ped.Position, storePos) <= ThiefFleeClearedRadiusMeters;

                if (alive && inArea)
                {
                    remainingThreats++;
                    if (!_thievesEngaged && (distToStore <= ThiefCombatEngageRadiusMeters || playerShooting))
                    {
                        _thievesEngaged = true;
                        EngageAllThieves(playerPed.Handle);
                    }
                }
                else if (blip != 0 && EvoVNatives.DoesBlipExist(blip))
                {
                    EvoVNatives.RemoveBlip(blip);
                    _protectedBlips.Remove(blip);
                    _thiefBlipHandles[i] = 0;
                }
            }

            if (remainingThreats == 0)
            {
                if (service.TryResolveThiefDisturbance(
                    activeEvent.StoreId,
                    (reward, txTitle) => applyBankDelta != null && applyBankDelta(reward, $"Keamanan {store.Name}"),
                    out int bonus,
                    out string msg))
                {
                    saveBusinessState?.Invoke();
                    EvoVNatives.PlaySoundFrontend(-1, "MISSION_PASS_NOTIFY", "HUD_AWARDS", true);
                    EvoVToast.Post("~g~EvoV: " + msg, false);
                    _logger?.Info(ModuleName, $"Resolved thief disturbance at '{store.Id}' (+${bonus}).");
                }

                RemoveEventBlip();
                CleanupThieves();
            }
        }

        private void TrySpawnThieves(ShopLocation store, string storeId)
        {
            if (_thiefModelHashes == null)
            {
                _thiefModelHashes = new uint[ThiefModelNames.Length];
                for (int i = 0; i < ThiefModelNames.Length; i++)
                {
                    _thiefModelHashes[i] = EvoVNatives.GetHashKey(ThiefModelNames[i]);
                }
            }

            bool allLoaded = true;
            for (int i = 0; i < _thiefModelHashes.Length; i++)
            {
                int m = unchecked((int)_thiefModelHashes[i]);
                if (!EvoVNatives.HasModelLoaded(m))
                {
                    if (!_thiefModelsRequested)
                    {
                        EvoVNatives.RequestModel(m);
                    }

                    allLoaded = false;
                }
            }

            _thiefModelsRequested = true;
            if (!allLoaded)
            {
                return;
            }

            CleanupThieves();

            uint pistolHash = EvoVNatives.GetHashKey("WEAPON_PISTOL");
            uint batHash = EvoVNatives.GetHashKey("WEAPON_BAT");

            for (int i = 0; i < 2; i++)
            {
                float offX = i == 0 ? 1.8f : -2.1f;
                float offY = i == 0 ? 2.0f : -1.5f;
                Vector3 spawnPos = new Vector3(store.CounterX + offX, store.CounterY + offY, store.CounterZ);
                if (EvoVNatives.TryGetSafeCoordForPed(spawnPos.X, spawnPos.Y, spawnPos.Z, out Vector3 safePos)
                    && Vector3.Distance(safePos, new Vector3(store.CounterX, store.CounterY, store.CounterZ)) <= 12f)
                {
                    spawnPos = safePos;
                }

                uint modelHash = _thiefModelHashes[i % _thiefModelHashes.Length];
                int handle = EvoVNatives.CreatePed(GangPedType, modelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
                if (handle == 0)
                {
                    continue;
                }

                EvoVNatives.SetEntityAsMissionEntity(handle, true, true);
                EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, true);
                EvoVNatives.SetPedAsEnemy(handle, true);
                EvoVNatives.SetPedCombatAbility(handle, 1);
                EvoVNatives.SetPedFleeAttributes(handle, 0, false);
                EvoVNatives.SetPedDropsWeaponsWhenDead(handle, false);
                EvoVNatives.GiveWeaponToPed(handle, i == 0 ? pistolHash : batHash, 60, isHidden: false, forceInHand: true);

                int blip = EvoVNatives.AddBlipForEntity(handle);
                if (blip != 0)
                {
                    EvoVNatives.SetBlipColour(blip, BlipColorAlert);
                    EvoVNatives.SetBlipScale(blip, 0.75f);
                    EvoVNatives.SetBlipName(blip, "Pencuri Toko");
                    _protectedBlips.Add(blip);
                }

                _thiefPedHandles.Add(handle);
                _thiefBlipHandles.Add(blip);
            }

            _thiefSpawnedForStoreId = storeId;
            _thievesEngaged = false;
            ReleaseThiefModels();
            EvoVToast.Post($"~r~EvoV: Pencuri terlihat di {store.Name}! Lumpuhkan atau usir mereka.", false);
            _logger?.Info(ModuleName, $"Spawned {_thiefPedHandles.Count} store thieves at '{store.Id}'.");
        }

        private void EngageAllThieves(int playerPedHandle)
        {
            for (int i = 0; i < _thiefPedHandles.Count; i++)
            {
                int handle = _thiefPedHandles[i];
                if (handle != 0)
                {
                    EvoVNatives.TaskCombatPed(handle, playerPedHandle);
                }
            }
        }

        private void CleanupThieves()
        {
            for (int i = 0; i < _thiefBlipHandles.Count; i++)
            {
                int blip = _thiefBlipHandles[i];
                if (blip != 0)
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

                    _protectedBlips.Remove(blip);
                }
            }

            _thiefBlipHandles.Clear();

            for (int i = 0; i < _thiefPedHandles.Count; i++)
            {
                int handle = _thiefPedHandles[i];
                if (handle == 0)
                {
                    continue;
                }

                try
                {
                    Ped ped = Entity.FromHandle(handle) as Ped;
                    if (ped != null && ped.Exists())
                    {
                        ped.MarkAsNoLongerNeeded();
                    }
                    else
                    {
                        EvoVNatives.SetPedAsNoLongerNeeded(handle);
                    }
                }
                catch
                {
                    // Ignore cleanup errors during abort.
                }
            }

            _thiefPedHandles.Clear();
            _thiefSpawnedForStoreId = string.Empty;
            _thievesEngaged = false;
            ReleaseThiefModels();
        }

        private void ReleaseThiefModels()
        {
            if (!_thiefModelsRequested || _thiefModelHashes == null)
            {
                return;
            }

            for (int i = 0; i < _thiefModelHashes.Length; i++)
            {
                try
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_thiefModelHashes[i]));
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }

            _thiefModelsRequested = false;
        }

        private void DrawMissionAndEventHud(
            Vector3 playerPos,
            ActiveShopOperationalEvent activeEvent,
            Func<string, ShopLocation> findLocation)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float boxW = 470f;
            const float boxH = 58f;
            float x = (screenW - boxW) * 0.5f;
            float y = 24f;

            // Prioritize showing active self-restock mission on top; stack operational event below if both active
            if (_mission != null)
            {
                InventoryPalette.DrawGlassPanel(_hudCanvas, x, y, boxW, boxH);

                string headerLeft = $"ANTAR STOK  |  {_mission.StoreName}";
                string stepBadge = _mission.Stage == ShopRestockMissionStage.PickupAtDepot ? "1/2 MUAT" : "2/2 ANTAR";
                Color badgeCol = _mission.Stage == ShopRestockMissionStage.PickupAtDepot ? AmberText : UiColors.Success;

                _hudCanvas.DrawText(
                    _hudCanvas.FitTextWithEllipsis(headerLeft, boxW - 120f, 0.27f, Font.ChaletComprimeCologne),
                    x + 16f,
                    y + 8f,
                    0.27f,
                    UiColors.Text,
                    Alignment.Left,
                    Font.ChaletComprimeCologne);
                _hudCanvas.DrawText(stepBadge, x + boxW - 16f, y + 10f, 0.21f, badgeCol, Alignment.Right, Font.ChaletLondon);

                string objective;
                if (_mission.Stage == ShopRestockMissionStage.PickupAtDepot)
                {
                    int distM = (int)Math.Round(_mission.Depot.DistanceTo(playerPos.X, playerPos.Y, playerPos.Z));
                    objective = $"Ambil kargo di {_mission.Depot.Name} ({distM} m)";
                }
                else
                {
                    ShopLocation store = findLocation?.Invoke(_mission.StoreId);
                    int distM = store != null
                        ? (int)Math.Round(Vector3.Distance(playerPos, new Vector3(store.CounterX, store.CounterY, store.CounterZ)))
                        : 0;
                    objective = $"Antar kargo ke {_mission.StoreName} ({distM} m)";
                }

                _hudCanvas.DrawText(
                    _hudCanvas.FitTextWithEllipsis(objective, boxW - 32f, 0.21f, Font.ChaletLondon),
                    x + 16f,
                    y + 33f,
                    0.21f,
                    UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);

                y += boxH + 10f;
            }

            if (HasActiveCourierDelivery)
            {
                DrawCourierHudCard(x, ref y, boxW, boxH, playerPos);
            }

            if (activeEvent != null)
            {
                ShopLocation store = findLocation?.Invoke(activeEvent.StoreId);
                string storeName = store?.Name ?? activeEvent.StoreId;
                bool isThief = activeEvent.Kind == ShopOperationalEventKind.ThiefDisturbance;

                InventoryPalette.DrawGlassPanel(_hudCanvas, x, y, boxW, boxH);

                string title = $"{activeEvent.ShortLabel}  |  {storeName}";
                string timer = ShopBusinessEventRules.FormatCountdown(activeEvent.RemainingMs);
                Color accentCol = isThief ? UiColors.Accent : AmberText;

                _hudCanvas.DrawText(
                    _hudCanvas.FitTextWithEllipsis(title, boxW - 100f, 0.27f, Font.ChaletComprimeCologne),
                    x + 16f,
                    y + 8f,
                    0.27f,
                    accentCol,
                    Alignment.Left,
                    Font.ChaletComprimeCologne);
                _hudCanvas.DrawText(timer, x + boxW - 16f, y + 9f, 0.26f, UiColors.Text, Alignment.Right, Font.ChaletComprimeCologne);

                string sub;
                if (isThief)
                {
                    int distM = store != null
                        ? (int)Math.Round(Vector3.Distance(playerPos, new Vector3(store.CounterX, store.CounterY, store.CounterZ)))
                        : 0;
                    sub = string.Equals(_thiefSpawnedForStoreId, activeEvent.StoreId, StringComparison.OrdinalIgnoreCase)
                        ? "Lumpuhkan atau usir semua pencuri di area toko"
                        : $"Segera datangi toko untuk amankan brankas ({distM} m)";
                }
                else
                {
                    sub = $"Antar stok sendiri/kurir untuk bonus +{InventoryPalette.Cash(activeEvent.BonusReward)}";
                }

                _hudCanvas.DrawText(
                    _hudCanvas.FitTextWithEllipsis(sub, boxW - 32f, 0.21f, Font.ChaletLondon),
                    x + 16f,
                    y + 33f,
                    0.21f,
                    UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }
        }

        private static Vehicle ResolvePlayerCargoVehicle(Ped playerPed, Vector3 depotPos, float maxRadius)
        {
            Vehicle current = playerPed.CurrentVehicle;
            if (current != null && current.Exists() && !current.IsDead)
            {
                return current;
            }

            Vehicle last = playerPed.LastVehicle;
            if (last != null && last.Exists() && !last.IsDead && Vector3.Distance(last.Position, depotPos) <= maxRadius)
            {
                return last;
            }

            return null;
        }

        private void SetMissionTargetBlip(float x, float y, float z, int sprite, int color, string label)
        {
            RemoveMissionBlip();
            int blip = EvoVNatives.AddBlipForCoord(x, y, z);
            if (blip == 0)
            {
                return;
            }

            EvoVNatives.SetBlipSprite(blip, sprite);
            EvoVNatives.SetBlipColour(blip, color);
            EvoVNatives.SetBlipScale(blip, 0.95f);
            EvoVNatives.SetBlipAsShortRange(blip, false);
            EvoVNatives.SetBlipName(blip, label);
            _missionBlipHandle = blip;
            _protectedBlips.Add(blip);
        }

        private void RemoveMissionBlip()
        {
            if (_missionBlipHandle != 0)
            {
                try
                {
                    if (EvoVNatives.DoesBlipExist(_missionBlipHandle))
                    {
                        EvoVNatives.RemoveBlip(_missionBlipHandle);
                    }
                }
                catch
                {
                    // Ignore cleanup errors.
                }

                _protectedBlips.Remove(_missionBlipHandle);
                _missionBlipHandle = 0;
            }
        }

        private void RemoveEventBlip()
        {
            if (_eventBlipHandle != 0)
            {
                try
                {
                    if (EvoVNatives.DoesBlipExist(_eventBlipHandle))
                    {
                        EvoVNatives.RemoveBlip(_eventBlipHandle);
                    }
                }
                catch
                {
                    // Ignore cleanup errors.
                }

                _protectedBlips.Remove(_eventBlipHandle);
                _eventBlipHandle = 0;
            }

            _eventBlipStoreId = string.Empty;
            _eventBlipKind = ShopOperationalEventKind.None;
        }
    }
}
