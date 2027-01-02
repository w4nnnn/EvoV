using System;
using System.Collections.Generic;
using System.Windows.Forms;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using GTA;
using GTA.Math;
using Control = GTA.Control;

namespace EvoV.Shops
{
    /// <summary>
    /// Runtime controller for Cashier Shift gameplay inside ShopModule.
    /// Streams civilian shoppers from the store entrance through interior shelf browsing,
    /// manages a 2-customer counter queue, walks served customers back out the door,
    /// renders the Shift HUD &amp; Checkout UI, and transfers earned wages to Maze Bank.
    /// </summary>
    internal sealed class ShopShiftController : IDisposable
    {
        private enum ShopperState
        {
            EnteringStore = 0,
            WalkingToShelf = 1,
            BrowsingShelf = 2,
            WalkingToQueue = 3,
            WaitingInQueue = 4,
            AtCounter = 5,
            LeavingToDoor = 6,
            LeavingOutside = 7
        }

        private sealed class ShopperAgent
        {
            public int PedHandle;
            public ShopperState State;
            public int QueueSlot; // 0 = front counter, 1 = queue #2, 2 = queue #3, -2 = browsing/not queued yet, -1 = leaving
            public ShiftCustomerOrder PendingOrder;
            public List<int> PlannedBrowseIndices;
            public int CurrentBrowseStep;
            public int BrowseSpotIndex;
            public ShopShiftPoint BrowseSpot;
            public ShopShiftPoint ActiveWalkTarget;
            public bool UsingHubDetour;
            public long StateEnteredAtMs;
            public long StateDeadlineMs;
            public long LastProgressCheckMs;
            public float LastProgressDist;
            public int StuckRecoveryCount;
        }

        private const string ModuleName = "ShopShift";
        private const int PlayerControlGroup = 0;
        private const int CivilianPedType = 4;
        private const int MaxActiveShoppers = 3;
        private const int QueueSlotShopping = -2;
        private const int QueueSlotLeaving = -1;
        private const long FirstCustomerDelayMs = 1200L;
        private const long NextCustomerMinDelayMs = 2200L;
        private const long NextCustomerMaxDelayMs = 4200L;
        private const long EnterDoorTimeoutMs = 6500L;
        private const long WalkToShelfTimeoutMs = 12500L;
        private const int BrowseMinMs = 2200;
        private const int BrowseMaxMs = 4000;
        private const int MultiStopBrowseMinMs = 1700;
        private const int MultiStopBrowseMaxMs = 2800;
        private const long WalkToQueueTimeoutMs = 10500L;
        private const long LeaveDoorTimeoutMs = 7000L;
        private const long LeaveOutsideTimeoutMs = 5000L;
        private const long StuckCheckIntervalMs = 1500L;
        private const float MinProgressMeters = 0.35f;
        private const float ArrivalRadiusSq = 1.15f * 1.15f;
        private const float DoorArrivalRadiusSq = 1.35f * 1.35f;
        private const float ExitArrivalRadiusSq = 1.85f * 1.85f;

        private static readonly string[] CustomerModelNames =
        {
            "a_m_y_hipster_01",
            "a_f_y_hipster_01",
            "a_m_m_business_01",
            "a_f_y_business_01",
            "a_m_y_skater_01",
            "a_f_y_tourist_01",
            "a_m_m_tourist_01",
            "a_f_m_downtown_01"
        };

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly Func<int, string, bool> _onDepositBankWage;
        private readonly Func<int, string, string, string> _registerNpcIdentity;
        private readonly Action<int> _unregisterNpcIdentity;
        private readonly EvoVLogger _logger;
        private readonly ShopShiftUi _ui = new ShopShiftUi();
        private readonly Random _rng = new Random();
        private readonly List<ShopperAgent> _shoppers = new List<ShopperAgent>(4);
        private readonly List<int> _detectedDoorHandles = new List<int>(2);

        private ShopShiftSession _session;
        private ShopShiftWaypoints _waypoints;
        private ShopShiftReport _activeReport;
        private bool _isCheckoutUiOpen;
        private uint _requestedCustomerModel;
        private long _nextCustomerSpawnMs;
        private int _lastBrowseSpotIndex = -1;
        private bool _wasEndKeyDown;
        private OverlayCashierShiftHud _currentHudSnapshot;

        public ShopShiftController(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<int, string, bool> onDepositBankWage,
            EvoVLogger logger,
            Func<int, string, string, string> registerNpcIdentity = null,
            Action<int> unregisterNpcIdentity = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _onDepositBankWage = onDepositBankWage;
            _logger = logger;
            _registerNpcIdentity = registerNpcIdentity;
            _unregisterNpcIdentity = unregisterNpcIdentity;
        }

        public bool IsShiftActive => _session != null;

        public OverlayCashierShiftHud CurrentShiftHud => _currentHudSnapshot;

        public bool IsCheckoutUiOpen => _session != null && _isCheckoutUiOpen;

        public bool IsSummaryUiOpen => _activeReport != null;

        public string ActiveStoreId => _session?.Store?.Id ?? string.Empty;

        public bool StartShift(ShopLocation store, Ped playerPed, long nowMs, bool positionBehindCounter)
        {
            if (_session != null || !ShopShiftSession.CanStoreHostCashierShift(store) || playerPed == null || !playerPed.Exists())
            {
                return false;
            }

            if (positionBehindCounter)
            {
                playerPed.Position = new Vector3(store.ClerkX, store.ClerkY, store.ClerkZ);
                EvoVNatives.SetEntityHeading(playerPed.Handle, store.ClerkHeading);
            }

            _activeReport = null;
            _session = new ShopShiftSession(store, nowMs);
            _waypoints = ResolveDoorRefinedWaypoints(store, ShopShiftWaypoints.BuildForStore(store));
            _isCheckoutUiOpen = false;
            _nextCustomerSpawnMs = nowMs + FirstCustomerDelayMs;
            _wasEndKeyDown = Game.IsKeyPressed(Keys.X);

            EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            EvoVToast.Post(
                $"~g~EvoV:~s~ Shift kasir dimulai di ~b~{store.Name}~s~. Tunggu pelanggan masuk dan menuju kasir.",
                false);
            _logger?.Info(ModuleName, $"Cashier shift started at '{store.Id}'.");
            return true;
        }

        public void CloseCheckoutUi()
        {
            _isCheckoutUiOpen = false;
            _activeReport = null;
            _ui.NotifyOverlayClosed(_inventory?.OverlayBridge);
            _ui.FlushSprites();
        }

        public void EndShift(string reason, bool payWages = true, long nowMs = 0L)
        {
            _currentHudSnapshot = default;
            if (_session == null)
            {
                if (reason == "dispose" || reason == "sandbox-enter" || reason == "sandbox-exit" || reason == "player-dead")
                {
                    _activeReport = null;
                    _ui.NotifyOverlayClosed(_inventory?.OverlayBridge);
                }

                return;
            }

            ShopShiftSession finished = _session;
            _session = null;
            _waypoints = null;
            _detectedDoorHandles.Clear();
            _isCheckoutUiOpen = false;
            _ui.FlushSprites();
            CleanupAllShoppers();
            ReleaseRequestedModel();

            bool showReport = payWages && (reason == "manual-end" || reason == "left-counter");
            string wageDestLabel = "-";
            string tipDestLabel = "-";
            bool anyPayoutFailed = false;

            if (payWages && finished.TotalEarned > 0)
            {
                int wages = finished.WagesEarned;
                int tips = finished.TipsEarned;

                bool wagePaid = false;
                bool wageToBank = false;
                if (wages > 0)
                {
                    string txTitle = finished.BuildBankTransactionTitle();
                    wagePaid = ShopShiftSession.TryPayoutWages(
                        wages,
                        depositBank: amount => _onDepositBankWage != null && _onDepositBankWage(amount, txTitle),
                        depositCash: amount =>
                        {
                            bool ok = _inventory.ApplyCashDelta(amount, "cashier-shift-wage");
                            if (ok)
                            {
                                _inventory.SaveNow("cashier-shift-wage");
                            }

                            return ok;
                        },
                        out wageToBank,
                        out _);
                    wageDestLabel = wagePaid ? (wageToBank ? "Maze Bank" : "Tunai") : "Gagal cair";
                }

                bool tipPaid = false;
                bool tipToCash = false;
                if (tips > 0)
                {
                    string tipTxTitle = finished.BuildTipBankTransactionTitle();
                    tipPaid = ShopShiftSession.TryPayoutTips(
                        tips,
                        depositCash: amount =>
                        {
                            bool ok = _inventory.ApplyCashDelta(amount, "cashier-shift-tips");
                            if (ok)
                            {
                                _inventory.SaveNow("cashier-shift-tips");
                            }

                            return ok;
                        },
                        depositBank: amount => _onDepositBankWage != null && _onDepositBankWage(amount, tipTxTitle),
                        out tipToCash,
                        out _);
                    tipDestLabel = tipPaid ? (tipToCash ? "Tunai" : "Maze Bank") : "Gagal cair";
                }

                anyPayoutFailed = (wages > 0 && !wagePaid) || (tips > 0 && !tipPaid);

                if (anyPayoutFailed)
                {
                    EvoVToast.Post(
                        $"~r~EvoV:~s~ Shift selesai, tetapi sebagian upah/tip (~y~${finished.TotalEarned:N0}~s~) gagal dicairkan (bank/tas penuh).",
                        false);
                }
                else if (!showReport)
                {
                    if (tips > 0 && wages > 0)
                    {
                        EvoVToast.Post(
                            $"~g~EvoV:~s~ Shift selesai! {finished.CustomersServed} pelanggan ({finished.AccurateCount} pas). Gaji ~g~${wages:N0}~s~ ({wageDestLabel}) + Tip Jar ~g~${tips:N0}~s~ ({tipDestLabel}).",
                            false);
                    }
                    else if (tips > 0)
                    {
                        EvoVToast.Post(
                            $"~g~EvoV:~s~ Shift selesai! {finished.CustomersServed} pelanggan ({finished.AccurateCount} pas). Tip Jar ~g~${tips:N0}~s~ masuk ke {tipDestLabel}.",
                            false);
                    }
                    else
                    {
                        EvoVToast.Post(
                            $"~g~EvoV:~s~ Shift selesai! {finished.CustomersServed} pelanggan ({finished.AccurateCount} pas). Gaji ~g~${wages:N0}~s~ masuk ke {wageDestLabel}.",
                            false);
                    }
                }
            }
            else if (payWages && !showReport)
            {
                EvoVToast.Post("~y~EvoV:~s~ Shift kasir diakhiri.", false);
            }

            if (showReport)
            {
                long endedAt = nowMs > 0L ? nowMs : finished.StartedAtMs;
                string reasonLabel = reason == "left-counter" ? "Meninggalkan area kasir" : "Shift selesai";
                _activeReport = finished.BuildReport(endedAt, reasonLabel, wageDestLabel, tipDestLabel);
                _ui.OpenReport(endedAt);
            }
            else
            {
                _ui.NotifyOverlayClosed(_inventory?.OverlayBridge);
            }

            _logger?.Info(
                ModuleName,
                $"Cashier shift ended at '{finished.Store.Id}' (reason={reason}, served={finished.CustomersServed}, earned=${finished.TotalEarned}, tips=${finished.TipsEarned}).");
        }

        public void Update(long nowMs, Ped playerPed, Vector3 playerPos, Vector3 counterAnchor, out bool hasActivePrompt)
        {
            hasActivePrompt = false;
            if (_activeReport != null)
            {
                if (playerPed == null || !playerPed.Exists() || playerPed.IsDead)
                {
                    _activeReport = null;
                    _ui.NotifyOverlayClosed(_inventory?.OverlayBridge);
                    _ui.FlushSprites();
                    return;
                }

                if (_ui.UpdateAndDrawShiftReportModal(_activeReport, _catalog, nowMs, _inventory))
                {
                    _activeReport = null;
                }

                return;
            }

            if (_session == null || _waypoints == null)
            {
                return;
            }

            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || playerPed.IsInVehicle())
            {
                EndShift("player-unavailable", payWages: true, nowMs: nowMs);
                return;
            }

            if (ShopShiftSession.HasAbandonedShiftArea(_session.Store, playerPos.X, playerPos.Y, playerPos.Z))
            {
                EndShift("left-counter", payWages: true, nowMs: nowMs);
                return;
            }

            int hour = EvoVNatives.GetClockHours();
            bool isNight = ShopShiftSession.IsNightShiftHour(hour);

            // Keep background shoppers (browsing, queueing, leaving) moving smoothly even while POS modal is open
            UpdateShoppers(nowMs, playerPed, allowBeginOrder: !_isCheckoutUiOpen);

            // Active checkout modal takes full focus
            if (_isCheckoutUiOpen)
            {
                _ui.UpdateAndDrawCheckoutModal(
                    _session,
                    _catalog,
                    _rng,
                    nowMs,
                    isNight,
                    out ShopShiftSubmission submission,
                    out bool cancelled,
                    _inventory);
                if (cancelled)
                {
                    _isCheckoutUiOpen = false;
                    return;
                }

                if (submission.Kind != ShopShiftSubmissionKind.None)
                {
                    CompleteCustomerCheckout(submission, nowMs, hour);
                }

                return;
            }

            // Allow ending shift cleanly with [X]
            bool endKeyDown = Game.IsKeyPressed(Keys.X);
            if (endKeyDown && !_wasEndKeyDown)
            {
                _wasEndKeyDown = true;
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                EndShift("manual-end", payWages: true, nowMs: nowMs);
                return;
            }
            _wasEndKeyDown = endKeyDown;

            string statusLine = EvaluateCounterPromptAndStatus(nowMs, counterAnchor, out hasActivePrompt);

            string storeTitle = !string.IsNullOrWhiteSpace(_session.Store?.Name)
                ? _session.Store.Name.ToUpperInvariant()
                : "24/7 SUPERMARKET";
            _currentHudSnapshot = new OverlayCashierShiftHud(
                active: true,
                storeName: storeTitle,
                isNightShift: isNight,
                nightBonus: ShopShiftSession.NightShiftBonus,
                statusLine: string.IsNullOrWhiteSpace(statusLine) ? "Menunggu pelanggan..." : statusLine,
                wagesEarned: _session.WagesEarned,
                tipsEarned: _session.TipsEarned,
                customersServed: _session.CustomersServed,
                currentStreak: _session.CurrentStreak);

            if (_inventory?.OverlayBridge == null || !_inventory.OverlayBridge.HasConnectedClients)
            {
                _ui.DrawShiftHud(_session, isNight, statusLine);
            }
        }

        public void Dispose()
        {
            EndShift("dispose", payWages: true);
        }

        private void UpdateShoppers(long nowMs, Ped playerPed, bool allowBeginOrder)
        {
            // 1. Prune dead/missing peds and advance active/leaving shoppers
            for (int i = _shoppers.Count - 1; i >= 0; i--)
            {
                ShopperAgent agent = _shoppers[i];
                Ped ped = ResolveLivePed(agent.PedHandle);
                if (ped == null)
                {
                    bool wasFront = agent.QueueSlot == 0;
                    _shoppers.RemoveAt(i);
                    if (wasFront)
                    {
                        _session.ClearActiveOrder();
                    }

                    PromoteQueueSlots(nowMs);
                    continue;
                }

                TickShopperAgent(agent, ped, nowMs, playerPed, allowBeginOrder, out bool shouldRemove);
                if (shouldRemove)
                {
                    DeletePedHandle(agent.PedHandle);
                    _shoppers.RemoveAt(i);
                }
            }

            // 2. Keep queue compact: promote Slot 1 -> Slot 0 and Slot 2 -> Slot 1 whenever a front slot opens
            PromoteQueueSlots(nowMs);

            // 3. Stream up to MaxActiveShoppers (3) through the door -> shelf -> queue pipeline
            int activeCount = CountActiveShoppers();
            if (activeCount < MaxActiveShoppers && nowMs >= _nextCustomerSpawnMs)
            {
                if (TrySpawnShopperAtEntrance(nowMs))
                {
                    _nextCustomerSpawnMs = nowMs + _rng.Next((int)NextCustomerMinDelayMs, (int)NextCustomerMaxDelayMs + 1);
                }
            }

            // 4. Keep session.Phase synchronized for diagnostics/HUD
            ShopperAgent front = FindShopperBySlot(0);
            if (front != null && front.State == ShopperState.AtCounter && _session.ActiveOrder != null)
            {
                _session.Phase = ShopShiftPhase.CustomerAtCounter;
            }
            else if (front != null || CountActiveShoppers() > 0)
            {
                _session.Phase = ShopShiftPhase.CustomerApproaching;
            }
            else if (_shoppers.Count > 0)
            {
                _session.Phase = ShopShiftPhase.CustomerLeaving;
            }
            else
            {
                _session.Phase = ShopShiftPhase.WaitingNextCustomer;
            }
        }

        private void TickShopperAgent(
            ShopperAgent agent,
            Ped ped,
            long nowMs,
            Ped playerPed,
            bool allowBeginOrder,
            out bool shouldRemove)
        {
            shouldRemove = false;
            Vector3 pos = ped.Position;

            switch (agent.State)
            {
                case ShopperState.EnteringStore:
                {
                    float distSq = DistanceSq2D(pos, _waypoints.DoorThreshold);
                    if (distSq <= DoorArrivalRadiusSq)
                    {
                        // Browse walk timer only starts after the shopper has actually entered the store
                        StartWalkToShelf(agent, pos, nowMs);
                    }
                    else if (nowMs >= agent.StateDeadlineMs)
                    {
                        // Door leaf wedged even after collision release -> step cleanly inside threshold
                        // so the shopper still walks to a shelf and browses instead of skipping to counter.
                        ReleaseDoorCollisionForPed(agent.PedHandle);
                        var insidePos = new Vector3(_waypoints.DoorThreshold.X, _waypoints.DoorThreshold.Y, _waypoints.DoorThreshold.Z);
                        ped.Position = insidePos;
                        EvoVNatives.SetEntityHeading(agent.PedHandle, _waypoints.DoorThreshold.Heading);
                        StartWalkToShelf(agent, insidePos, nowMs);
                    }
                    else
                    {
                        HandleStuckProgressCheck(agent, pos, _waypoints.DoorThreshold, allowHubDetour: false, nowMs);
                    }

                    break;
                }

                case ShopperState.WalkingToShelf:
                {
                    if (TryAdvanceHubDetour(agent, pos, agent.BrowseSpot, 1.08f, nowMs))
                    {
                        break;
                    }

                    float distSq = DistanceSq2D(pos, agent.BrowseSpot);
                    if (distSq <= ArrivalRadiusSq)
                    {
                        EvoVNatives.SetEntityHeading(agent.PedHandle, agent.BrowseSpot.Heading);
                        bool isMultiStop = agent.PlannedBrowseIndices != null && agent.PlannedBrowseIndices.Count > 1;
                        int browseMs = isMultiStop
                            ? _rng.Next(MultiStopBrowseMinMs, MultiStopBrowseMaxMs + 1)
                            : _rng.Next(BrowseMinMs, BrowseMaxMs + 1);
                        EvoVNatives.TaskStandStill(agent.PedHandle, browseMs);
                        agent.State = ShopperState.BrowsingShelf;
                        agent.UsingHubDetour = false;
                        agent.StateEnteredAtMs = nowMs;
                        agent.StateDeadlineMs = nowMs + browseMs;
                        agent.StuckRecoveryCount = 0;
                    }
                    else if (nowMs >= agent.StateDeadlineMs)
                    {
                        // Shelf path still blocked after recoveries -> try next planned shelf or proceed to queue
                        if (!TryAdvanceToNextShelf(agent, pos, nowMs))
                        {
                            SendShopperToAssignedQueueSlot(agent, pos, nowMs);
                        }
                    }
                    else
                    {
                        HandleStuckProgressCheck(agent, pos, agent.BrowseSpot, allowHubDetour: true, nowMs);
                    }

                    break;
                }

                case ShopperState.BrowsingShelf:
                {
                    if (nowMs >= agent.StateDeadlineMs)
                    {
                        if (!TryAdvanceToNextShelf(agent, pos, nowMs))
                        {
                            SendShopperToAssignedQueueSlot(agent, pos, nowMs);
                        }
                    }

                    break;
                }

                case ShopperState.WalkingToQueue:
                {
                    ShopShiftPoint target = GetQueueSlotTarget(agent.QueueSlot);
                    if (TryAdvanceHubDetour(agent, pos, target, 1.12f, nowMs))
                    {
                        break;
                    }

                    float distSq = DistanceSq2D(pos, target);

                    if (distSq <= ArrivalRadiusSq)
                    {
                        if (agent.QueueSlot == 0)
                        {
                            if (!allowBeginOrder)
                            {
                                EvoVNatives.TaskTurnPedToFaceEntity(agent.PedHandle, playerPed.Handle, 2000);
                                EvoVNatives.TaskStandStill(agent.PedHandle, -1);
                                return;
                            }

                            ArriveAtCounter(agent, playerPed, nowMs);
                        }
                        else
                        {
                            EvoVNatives.TaskTurnPedToFaceEntity(agent.PedHandle, playerPed.Handle, 2000);
                            EvoVNatives.TaskStandStill(agent.PedHandle, -1);
                            agent.State = ShopperState.WaitingInQueue;
                            agent.UsingHubDetour = false;
                            agent.StateEnteredAtMs = nowMs;
                            agent.StuckRecoveryCount = 0;
                        }
                    }
                    else if (nowMs >= agent.StateDeadlineMs)
                    {
                        if (agent.QueueSlot == 0)
                        {
                            if (distSq > 2.6f * 2.6f)
                            {
                                ped.Position = new Vector3(target.X, target.Y, target.Z);
                            }

                            if (allowBeginOrder)
                            {
                                ArriveAtCounter(agent, playerPed, nowMs);
                            }
                        }
                        else
                        {
                            EvoVNatives.TaskTurnPedToFaceEntity(agent.PedHandle, playerPed.Handle, 2000);
                            EvoVNatives.TaskStandStill(agent.PedHandle, -1);
                            agent.State = ShopperState.WaitingInQueue;
                            agent.UsingHubDetour = false;
                            agent.StateEnteredAtMs = nowMs;
                        }
                    }
                    else
                    {
                        HandleStuckProgressCheck(agent, pos, target, allowHubDetour: true, nowMs);
                    }

                    break;
                }

                case ShopperState.WaitingInQueue:
                case ShopperState.AtCounter:
                    break;

                case ShopperState.LeavingToDoor:
                {
                    if (TryAdvanceHubDetour(agent, pos, _waypoints.DoorThreshold, 1.18f, nowMs))
                    {
                        break;
                    }

                    float doorDistSq = DistanceSq2D(pos, _waypoints.DoorThreshold);
                    if (doorDistSq <= DoorArrivalRadiusSq || nowMs >= agent.StateDeadlineMs)
                    {
                        agent.State = ShopperState.LeavingOutside;
                        agent.UsingHubDetour = false;
                        agent.StateEnteredAtMs = nowMs;
                        agent.StateDeadlineMs = nowMs + LeaveOutsideTimeoutMs;
                        BeginNavWalk(agent, pos, _waypoints.EntranceSpawn, 1.18f, nowMs);
                    }
                    else
                    {
                        HandleStuckProgressCheck(agent, pos, _waypoints.DoorThreshold, allowHubDetour: true, nowMs);
                    }

                    break;
                }

                case ShopperState.LeavingOutside:
                {
                    float exitDistSq = DistanceSq2D(pos, _waypoints.EntranceSpawn);
                    if (exitDistSq <= ExitArrivalRadiusSq || nowMs >= agent.StateDeadlineMs)
                    {
                        shouldRemove = true;
                    }
                    else
                    {
                        HandleStuckProgressCheck(agent, pos, _waypoints.EntranceSpawn, allowHubDetour: false, nowMs);
                    }

                    break;
                }
            }
        }

        private bool TryAdvanceToNextShelf(ShopperAgent agent, Vector3 currentPos, long nowMs)
        {
            if (agent == null ||
                agent.PlannedBrowseIndices == null ||
                _waypoints == null ||
                _waypoints.BrowseSpots.Count == 0)
            {
                return false;
            }

            int nextStep = agent.CurrentBrowseStep + 1;
            if (nextStep >= agent.PlannedBrowseIndices.Count)
            {
                return false;
            }

            int nextIdx = agent.PlannedBrowseIndices[nextStep];
            if (nextIdx < 0 || nextIdx >= _waypoints.BrowseSpots.Count)
            {
                return false;
            }

            agent.CurrentBrowseStep = nextStep;
            agent.BrowseSpotIndex = nextIdx;
            agent.BrowseSpot = _waypoints.BrowseSpots[nextIdx];
            StartWalkToShelf(agent, currentPos, nowMs);
            return true;
        }

        private void StartWalkToShelf(ShopperAgent agent, Vector3 currentPos, long nowMs)
        {
            agent.State = ShopperState.WalkingToShelf;
            agent.UsingHubDetour = false;
            agent.StateEnteredAtMs = nowMs;
            agent.StateDeadlineMs = nowMs + WalkToShelfTimeoutMs;
            // Use navmesh for deeper aisles so shoppers walk cleanly around shelf islands,
            // backed by 1.5s progress-based stuck recovery through CorridorHub.
            float distSq = DistanceSq2D(currentPos, agent.BrowseSpot);
            if (distSq > 3.2f * 3.2f)
            {
                BeginNavWalk(agent, currentPos, agent.BrowseSpot, 1.08f, nowMs);
            }
            else
            {
                BeginStraightWalk(agent, currentPos, agent.BrowseSpot, 1.08f, nowMs);
            }
        }

        private void BeginNavWalk(ShopperAgent agent, Vector3 currentPos, ShopShiftPoint target, float speed, long nowMs)
        {
            agent.ActiveWalkTarget = target;
            agent.LastProgressCheckMs = nowMs;
            agent.LastProgressDist = (float)Math.Sqrt(DistanceSq2D(currentPos, target));
            agent.StuckRecoveryCount = 0;
            EvoVNatives.TaskFollowNavMeshToCoord(
                agent.PedHandle,
                target.X,
                target.Y,
                target.Z,
                speed,
                -1);
        }

        private void BeginStraightWalk(ShopperAgent agent, Vector3 currentPos, ShopShiftPoint target, float speed, long nowMs)
        {
            agent.ActiveWalkTarget = target;
            agent.LastProgressCheckMs = nowMs;
            agent.LastProgressDist = (float)Math.Sqrt(DistanceSq2D(currentPos, target));
            agent.StuckRecoveryCount = 0;
            EvoVNatives.TaskGoStraightToCoord(
                agent.PedHandle,
                target.X,
                target.Y,
                target.Z,
                speed,
                -1,
                target.Heading,
                0.45f);
        }

        private bool TryAdvanceHubDetour(ShopperAgent agent, Vector3 pos, ShopShiftPoint finalTarget, float speed, long nowMs)
        {
            if (!agent.UsingHubDetour)
            {
                return false;
            }

            float hubDistSq = DistanceSq2D(pos, _waypoints.CorridorHub);
            if (hubDistSq <= DoorArrivalRadiusSq)
            {
                agent.UsingHubDetour = false;
                agent.ActiveWalkTarget = finalTarget;
                agent.LastProgressCheckMs = nowMs;
                agent.LastProgressDist = (float)Math.Sqrt(DistanceSq2D(pos, finalTarget));
                EvoVNatives.TaskGoStraightToCoord(
                    agent.PedHandle,
                    finalTarget.X,
                    finalTarget.Y,
                    finalTarget.Z,
                    speed,
                    -1,
                    finalTarget.Heading,
                    0.45f);
                return true;
            }

            return false;
        }

        private void HandleStuckProgressCheck(
            ShopperAgent agent,
            Vector3 pos,
            ShopShiftPoint finalTarget,
            bool allowHubDetour,
            long nowMs)
        {
            if (nowMs - agent.LastProgressCheckMs < StuckCheckIntervalMs)
            {
                return;
            }

            ShopShiftPoint activeTarget = agent.UsingHubDetour ? _waypoints.CorridorHub : finalTarget;
            float currentDist = (float)Math.Sqrt(DistanceSq2D(pos, activeTarget));
            float progress = agent.LastProgressDist - currentDist;

            agent.LastProgressCheckMs = nowMs;
            agent.LastProgressDist = currentDist;

            if (progress >= MinProgressMeters)
            {
                return;
            }

            agent.StuckRecoveryCount++;
            EvoVNatives.ClearPedTasks(agent.PedHandle);

            if (agent.StuckRecoveryCount == 1 && allowHubDetour && !agent.UsingHubDetour)
            {
                float distToHubSq = DistanceSq2D(pos, _waypoints.CorridorHub);
                if (distToHubSq > DoorArrivalRadiusSq)
                {
                    agent.UsingHubDetour = true;
                    agent.ActiveWalkTarget = _waypoints.CorridorHub;
                    agent.LastProgressDist = (float)Math.Sqrt(distToHubSq);
                    EvoVNatives.TaskGoStraightToCoord(
                        agent.PedHandle,
                        _waypoints.CorridorHub.X,
                        _waypoints.CorridorHub.Y,
                        _waypoints.CorridorHub.Z,
                        1.22f,
                        -1,
                        _waypoints.CorridorHub.Heading,
                        0.45f);
                    return;
                }
            }

            if (agent.StuckRecoveryCount <= 2)
            {
                agent.UsingHubDetour = false;
                agent.ActiveWalkTarget = finalTarget;
                agent.LastProgressDist = (float)Math.Sqrt(DistanceSq2D(pos, finalTarget));
                if (!allowHubDetour)
                {
                    // Doorway navmesh got stuck on door leaf -> release door collision for this ped
                    // and push straight through the swinging doorway cleanly.
                    ReleaseDoorCollisionForPed(agent.PedHandle);
                    EvoVNatives.TaskGoStraightToCoord(
                        agent.PedHandle,
                        finalTarget.X,
                        finalTarget.Y,
                        finalTarget.Z,
                        1.20f,
                        -1,
                        finalTarget.Heading,
                        0.45f);
                }
                else
                {
                    EvoVNatives.TaskFollowNavMeshToCoord(
                        agent.PedHandle,
                        finalTarget.X,
                        finalTarget.Y,
                        finalTarget.Z,
                        1.15f,
                        -1);
                }
            }
            else
            {
                agent.UsingHubDetour = false;
                agent.ActiveWalkTarget = finalTarget;
                agent.LastProgressDist = (float)Math.Sqrt(DistanceSq2D(pos, finalTarget));
                EvoVNatives.TaskGoStraightToCoord(
                    agent.PedHandle,
                    finalTarget.X,
                    finalTarget.Y,
                    finalTarget.Z,
                    1.25f,
                    -1,
                    finalTarget.Heading,
                    0.5f);
            }
        }

        private void ArriveAtCounter(ShopperAgent agent, Ped playerPed, long nowMs)
        {
            EvoVNatives.TaskTurnPedToFaceEntity(agent.PedHandle, playerPed.Handle, 2500);
            EvoVNatives.TaskStandStill(agent.PedHandle, -1);
            agent.State = ShopperState.AtCounter;
            agent.UsingHubDetour = false;
            agent.StateEnteredAtMs = nowMs;
            agent.StuckRecoveryCount = 0;
            if (agent.PendingOrder != null)
            {
                _session.ActivatePreparedCustomerOrder(agent.PendingOrder, nowMs);
            }
            else
            {
                _session.BeginNextCustomerOrder(_catalog, _rng, nowMs);
            }

            _session.Phase = ShopShiftPhase.CustomerAtCounter;
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        private void SendShopperToAssignedQueueSlot(ShopperAgent agent, Vector3 currentPos, long nowMs)
        {
            if (agent.QueueSlot < 0)
            {
                agent.QueueSlot = AssignNextFreeQueueSlot();
            }

            ShopShiftPoint target = GetQueueSlotTarget(agent.QueueSlot);
            agent.State = ShopperState.WalkingToQueue;
            agent.UsingHubDetour = false;
            agent.StateEnteredAtMs = nowMs;
            agent.StateDeadlineMs = nowMs + WalkToQueueTimeoutMs;
            float distSq = DistanceSq2D(currentPos, target);
            if (distSq > 3.2f * 3.2f)
            {
                BeginNavWalk(agent, currentPos, target, 1.12f, nowMs);
            }
            else
            {
                BeginStraightWalk(agent, currentPos, target, 1.12f, nowMs);
            }
        }

        private ShopShiftPoint GetQueueSlotTarget(int queueSlot)
        {
            if (queueSlot <= 0)
            {
                return _waypoints.CounterSlot;
            }

            return queueSlot == 1 ? _waypoints.QueueSlot2 : _waypoints.QueueSlot3;
        }

        private int AssignNextFreeQueueSlot()
        {
            for (int slot = 0; slot < MaxActiveShoppers; slot++)
            {
                if (FindShopperBySlot(slot) == null)
                {
                    return slot;
                }
            }

            return MaxActiveShoppers - 1;
        }

        private void PromoteQueueSlots(long nowMs)
        {
            for (int targetSlot = 0; targetSlot < MaxActiveShoppers - 1; targetSlot++)
            {
                if (FindShopperBySlot(targetSlot) != null)
                {
                    continue;
                }

                ShopperAgent next = null;
                for (int candidateSlot = targetSlot + 1; candidateSlot < MaxActiveShoppers; candidateSlot++)
                {
                    next = FindShopperBySlot(candidateSlot);
                    if (next != null)
                    {
                        break;
                    }
                }

                if (next == null)
                {
                    break;
                }

                int previousSlot = next.QueueSlot;
                next.QueueSlot = targetSlot;
                if (next.State == ShopperState.WaitingInQueue || next.State == ShopperState.WalkingToQueue)
                {
                    Ped ped = ResolveLivePed(next.PedHandle);
                    ShopShiftPoint prevPoint = GetQueueSlotTarget(previousSlot);
                    Vector3 pos = ped != null ? ped.Position : new Vector3(prevPoint.X, prevPoint.Y, prevPoint.Z);
                    SendShopperToAssignedQueueSlot(next, pos, nowMs);
                }
            }
        }

        private string EvaluateCounterPromptAndStatus(long nowMs, Vector3 counterAnchor, out bool hasActivePrompt)
        {
            hasActivePrompt = false;
            ShopperAgent front = FindShopperBySlot(0);

            if (front != null && front.State == ShopperState.AtCounter && _session.ActiveOrder != null)
            {
                ShiftCustomerOrder order = _session.ActiveOrder;
                hasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(
                    counterAnchor,
                    "E",
                    "Layani " + order.CustomerName,
                    $"${order.TotalPrice:N0}",
                    WorldPromptTone.Safehouse);

                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                {
                    _session.MarkCheckoutOpened(nowMs);
                    _isCheckoutUiOpen = true;
                    _ui.ResetSelection(nowMs);
                    EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }

                int queuedBehind = CountQueuedBehindCounter();
                string queueSuffix = queuedBehind > 0
                    ? $" ({queuedBehind} antre)"
                    : string.Empty;
                return $"Tekan [E] untuk melayani {order.CustomerName}{queueSuffix}";
            }

            ShopperAgent focus = front ?? FindFirstActiveShopper();
            if (focus != null)
            {
                if (focus.State == ShopperState.EnteringStore)
                {
                    return "Pelanggan sedang masuk toko...";
                }

                if (focus.State == ShopperState.WalkingToQueue)
                {
                    return "Pelanggan berjalan menuju kasir...";
                }

                if (focus.PlannedBrowseIndices != null && focus.PlannedBrowseIndices.Count > 1)
                {
                    int step = Math.Min(focus.CurrentBrowseStep + 1, focus.PlannedBrowseIndices.Count);
                    return $"Pelanggan sedang memilih barang ({step}/{focus.PlannedBrowseIndices.Count})...";
                }

                return "Pelanggan sedang memilih barang...";
            }

            return "Menunggu pelanggan masuk toko...";
        }

        private void CompleteCustomerCheckout(ShopShiftSubmission submission, long nowMs, int hourOfDay)
        {
            _isCheckoutUiOpen = false;
            _ui.NotifyOverlayClosed(_inventory?.OverlayBridge);
            ShiftCheckoutOutcome outcome;
            switch (submission.Kind)
            {
                case ShopShiftSubmissionKind.Edc:
                    outcome = _session.CompleteEdcCheckout(submission.Amount, nowMs, hourOfDay);
                    break;
                case ShopShiftSubmissionKind.AllRejected:
                    outcome = _session.CompleteCancelledOrder(nowMs, hourOfDay);
                    break;
                default:
                    outcome = _session.CompleteCashCheckout(submission.Amount, nowMs, hourOfDay);
                    break;
            }

            if (!string.IsNullOrEmpty(outcome.Title))
            {
                EvoVToastTone tone = outcome.IsCorrect ? EvoVToastTone.Success : EvoVToastTone.Warning;
                string bodyText = !string.IsNullOrEmpty(outcome.Detail) ? outcome.Detail : outcome.Title;
                string badgeText = outcome.TotalEarned > 0 ? $"+${outcome.TotalEarned}" : (outcome.IsCorrect ? "OK" : "WARN");
                EvoVToast.PostStructured("SHIFT KASIR", bodyText, badgeText, tone, false);
            }

            if (outcome.IsCorrect)
            {
                EvoVNatives.PlaySoundFrontend(-1, "PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            else
            {
                EvoVNatives.PlaySoundFrontend(-1, "CHECKPOINT_MISSED", "HUD_MINI_GAME_SOUNDSET", true);
            }

            ShopperAgent served = FindShopperBySlot(0);
            if (served != null)
            {
                served.QueueSlot = QueueSlotLeaving;
                served.State = ShopperState.LeavingToDoor;
                served.UsingHubDetour = false;
                served.StateEnteredAtMs = nowMs;
                served.StateDeadlineMs = nowMs + LeaveDoorTimeoutMs;

                Ped customer = ResolveLivePed(served.PedHandle);
                if (customer != null)
                {
                    EvoVNatives.PlayPedAmbientSpeechNative(
                        served.PedHandle,
                        outcome.IsCorrect ? "GENERIC_THANKS" : "GENERIC_SHOCKED_MED",
                        "SPEECH_PARAMS_FORCE_NORMAL");
                    BeginStraightWalk(served, customer.Position, _waypoints.DoorThreshold, 1.18f, nowMs);
                }
            }

            // Immediately promote queued customers (Slot 1 -> Slot 0, Slot 2 -> Slot 1)
            PromoteQueueSlots(nowMs);

            // Schedule next shopper to enter from the door if queue has room
            long nextDelay = _rng.Next((int)NextCustomerMinDelayMs, (int)NextCustomerMaxDelayMs + 1);
            if (_nextCustomerSpawnMs < nowMs || _nextCustomerSpawnMs > nowMs + nextDelay)
            {
                _nextCustomerSpawnMs = nowMs + nextDelay;
            }
        }

        private bool TrySpawnShopperAtEntrance(long nowMs)
        {
            if (_waypoints == null)
            {
                return false;
            }

            if (_requestedCustomerModel == 0u)
            {
                string modelName = CustomerModelNames[_rng.Next(CustomerModelNames.Length)];
                _requestedCustomerModel = EvoVNatives.GetHashKey(modelName);
                if (_requestedCustomerModel == 0u)
                {
                    return false;
                }

                EvoVNatives.RequestModel(unchecked((int)_requestedCustomerModel));
                return false;
            }

            int modelInt = unchecked((int)_requestedCustomerModel);
            if (!EvoVNatives.HasModelLoaded(modelInt))
            {
                EvoVNatives.RequestModel(modelInt);
                return false;
            }

            ShopShiftPoint entrance = _waypoints.EntranceSpawn;
            float spawnX = entrance.X;
            float spawnY = entrance.Y;
            float spawnZ = entrance.Z;

            // Refine tightly to flat doorway ground (never snapping inside the store or down exterior stairs)
            if (EvoVNatives.TryGetSafeCoordForPed(spawnX, spawnY, spawnZ, out Vector3 safePos))
            {
                float dEntranceSq = DistanceSq2D(safePos, entrance);
                float dCounterSq = DistanceSq2D(safePos, _waypoints.CounterSlot);
                float dz = Math.Abs(safePos.Z - entrance.Z);
                if (dEntranceSq <= 1.6f * 1.6f && dz <= 0.65f && dCounterSq >= 4.5f * 4.5f)
                {
                    spawnX = safePos.X;
                    spawnY = safePos.Y;
                    spawnZ = safePos.Z;
                }
            }

            EvoVNatives.RequestCollisionAtCoord(spawnX, spawnY, spawnZ);
            int handle = EvoVNatives.CreatePed(
                CivilianPedType,
                _requestedCustomerModel,
                spawnX,
                spawnY,
                spawnZ,
                entrance.Heading);

            ReleaseRequestedModel();

            if (handle == 0)
            {
                return false;
            }

            EvoVNatives.SetEntityAsMissionEntity(handle, true, true);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(handle, false);
            DisableCollisionWithExistingShoppers(handle);

            // QueueSlot is assigned dynamically once the shopper finishes browsing all shelves,
            // so a faster shopper never waits behind a slower multi-stop shopper when the counter is free.
            string syncedCustomerName = _registerNpcIdentity?.Invoke(handle, null, null);
            ShiftCustomerOrder pendingOrder = _session.PrepareNextCustomerOrder(
                _catalog,
                _rng,
                nowMs,
                overrideCustomerName: syncedCustomerName);
            int distinctItems = pendingOrder != null && pendingOrder.Items.Count > 0
                ? pendingOrder.Items.Count
                : 1;
            List<int> plannedRoute = PlanBrowseRoute(distinctItems);
            int browseIdx = plannedRoute.Count > 0 ? plannedRoute[0] : 0;
            ShopShiftPoint browseSpot = _waypoints.BrowseSpots.Count > 0
                ? _waypoints.BrowseSpots[browseIdx]
                : _waypoints.CorridorHub;

            var agent = new ShopperAgent
            {
                PedHandle = handle,
                QueueSlot = QueueSlotShopping,
                PendingOrder = pendingOrder,
                PlannedBrowseIndices = plannedRoute,
                CurrentBrowseStep = 0,
                BrowseSpotIndex = browseIdx,
                BrowseSpot = browseSpot,
                State = ShopperState.EnteringStore,
                UsingHubDetour = false,
                StateEnteredAtMs = nowMs,
                StateDeadlineMs = nowMs + EnterDoorTimeoutMs
            };

            BeginNavWalk(agent, new Vector3(spawnX, spawnY, spawnZ), _waypoints.DoorThreshold, 1.10f, nowMs);

            _shoppers.Add(agent);
            return true;
        }

        private ShopShiftWaypoints ResolveDoorRefinedWaypoints(ShopLocation store, ShopShiftWaypoints fallback)
        {
            _detectedDoorHandles.Clear();
            if (store == null || fallback == null)
            {
                return fallback;
            }

            string[][] doublePairs;
            string[] singleModels;
            switch (store.Brand)
            {
                case ShopBrand.Store247:
                    doublePairs = new[] { new[] { "v_ilev_247door", "v_ilev_247door_r" } };
                    singleModels = new[] { "v_ilev_247door", "v_ilev_247door_r" };
                    break;
                case ShopBrand.LtdGasoline:
                    doublePairs = new[] { new[] { "v_ilev_gasdoor", "v_ilev_gasdoor_r" } };
                    singleModels = new[] { "v_ilev_gasdoor", "v_ilev_gasdoor_r" };
                    break;
                case ShopBrand.RobsLiquor:
                    doublePairs = new[]
                    {
                        new[] { "v_ilev_247door", "v_ilev_247door_r" },
                        new[] { "v_ilev_gasdoor", "v_ilev_gasdoor_r" }
                    };
                    singleModels = new[] { "v_ilev_ml_door1", "v_ilev_gc_door01", "v_ilev_fh_frontdoor" };
                    break;
                default:
                    doublePairs = new[]
                    {
                        new[] { "v_ilev_csr_door_l", "v_ilev_csr_door_r" },
                        new[] { "v_ilev_247door", "v_ilev_247door_r" }
                    };
                    singleModels = new[] { "v_ilev_ml_door1", "v_ilev_gc_door01", "v_ilev_fh_frontdoor" };
                    break;
            }

            for (int i = 0; i < doublePairs.Length; i++)
            {
                if (TryFindDoorProp(store, doublePairs[i][0], out int leftHandle, out uint leftHash, out Vector3 leftPos) &&
                    TryFindDoorProp(store, doublePairs[i][1], out int rightHandle, out uint rightHash, out Vector3 rightPos))
                {
                    _detectedDoorHandles.Add(leftHandle);
                    _detectedDoorHandles.Add(rightHandle);
                    EvoVNatives.SetStateOfClosestDoorOfType(unchecked((int)leftHash), leftPos.X, leftPos.Y, leftPos.Z, false, 0f, false);
                    EvoVNatives.SetStateOfClosestDoorOfType(unchecked((int)rightHash), rightPos.X, rightPos.Y, rightPos.Z, false, 0f, false);

                    ShopShiftWaypoints refined = fallback.WithDetectedDoubleDoor(leftPos.X, leftPos.Y, rightPos.X, rightPos.Y);
                    _logger?.Info(
                        ModuleName,
                        $"Resolved live double door '{doublePairs[i][0]}' for '{store.Id}' -> entrance=({refined.EntranceSpawn.X:F2},{refined.EntranceSpawn.Y:F2}).");
                    return refined;
                }
            }

            for (int i = 0; i < singleModels.Length; i++)
            {
                if (TryFindDoorProp(store, singleModels[i], out int doorHandle, out uint doorHash, out Vector3 doorPos))
                {
                    _detectedDoorHandles.Add(doorHandle);
                    EvoVNatives.SetStateOfClosestDoorOfType(unchecked((int)doorHash), doorPos.X, doorPos.Y, doorPos.Z, false, 0f, false);

                    ShopShiftWaypoints refined = fallback.WithDetectedSingleDoor(doorPos.X, doorPos.Y);
                    _logger?.Info(
                        ModuleName,
                        $"Resolved live single door '{singleModels[i]}' for '{store.Id}' -> entrance=({refined.EntranceSpawn.X:F2},{refined.EntranceSpawn.Y:F2}).");
                    return refined;
                }
            }

            return fallback;
        }

        private void ReleaseDoorCollisionForPed(int pedHandle)
        {
            if (pedHandle == 0 || _detectedDoorHandles.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _detectedDoorHandles.Count; i++)
            {
                int doorHandle = _detectedDoorHandles[i];
                if (doorHandle != 0)
                {
                    EvoVNatives.SetEntityNoCollisionEntity(pedHandle, doorHandle, false);
                }
            }
        }

        private static bool TryFindDoorProp(
            ShopLocation store,
            string modelName,
            out int handle,
            out uint modelHash,
            out Vector3 position)
        {
            handle = 0;
            modelHash = 0u;
            position = Vector3.Zero;
            uint hash = EvoVNatives.GetHashKey(modelName);
            if (hash == 0u)
            {
                return false;
            }

            int found = EvoVNatives.GetClosestObjectOfType(store.CounterX, store.CounterY, store.CounterZ, 16.0f, hash);
            if (found == 0)
            {
                return false;
            }

            Entity entity = Entity.FromHandle(found);
            if (entity == null || !entity.Exists())
            {
                return false;
            }

            handle = found;
            modelHash = hash;
            position = entity.Position;
            return true;
        }

        private void DisableCollisionWithExistingShoppers(int newPedHandle)
        {
            if (newPedHandle == 0)
            {
                return;
            }

            for (int i = 0; i < _shoppers.Count; i++)
            {
                int otherHandle = _shoppers[i].PedHandle;
                if (otherHandle != 0 && otherHandle != newPedHandle)
                {
                    EvoVNatives.SetEntityNoCollisionEntity(newPedHandle, otherHandle, false);
                    EvoVNatives.SetEntityNoCollisionEntity(otherHandle, newPedHandle, false);
                }
            }
        }

        private List<int> PlanBrowseRoute(int distinctItemCount)
        {
            int count = _waypoints != null ? _waypoints.BrowseSpots.Count : 0;
            if (count <= 0)
            {
                return new List<int>();
            }

            var occupied = new HashSet<int>();
            for (int i = 0; i < _shoppers.Count; i++)
            {
                ShopperAgent other = _shoppers[i];
                if (other.QueueSlot == QueueSlotLeaving)
                {
                    continue;
                }

                if (other.State == ShopperState.EnteringStore ||
                    other.State == ShopperState.WalkingToShelf ||
                    other.State == ShopperState.BrowsingShelf)
                {
                    occupied.Add(other.BrowseSpotIndex);
                    if (other.PlannedBrowseIndices != null)
                    {
                        for (int step = other.CurrentBrowseStep; step < other.PlannedBrowseIndices.Count; step++)
                        {
                            occupied.Add(other.PlannedBrowseIndices[step]);
                        }
                    }
                }
            }

            List<int> route = ShopShiftWaypoints.SelectBrowseRouteIndices(
                distinctItemCount,
                count,
                _lastBrowseSpotIndex,
                occupied,
                _rng);
            if (route.Count > 0)
            {
                _lastBrowseSpotIndex = route[0];
            }

            return route;
        }

        private ShopperAgent FindShopperBySlot(int slot)
        {
            for (int i = 0; i < _shoppers.Count; i++)
            {
                if (_shoppers[i].QueueSlot == slot)
                {
                    return _shoppers[i];
                }
            }

            return null;
        }

        private ShopperAgent FindFirstActiveShopper()
        {
            for (int i = 0; i < _shoppers.Count; i++)
            {
                if (_shoppers[i].QueueSlot != QueueSlotLeaving)
                {
                    return _shoppers[i];
                }
            }

            return null;
        }

        private int CountActiveShoppers()
        {
            int count = 0;
            for (int i = 0; i < _shoppers.Count; i++)
            {
                if (_shoppers[i].QueueSlot != QueueSlotLeaving)
                {
                    count++;
                }
            }

            return count;
        }

        private int CountQueuedBehindCounter()
        {
            int count = 0;
            for (int i = 0; i < _shoppers.Count; i++)
            {
                if (_shoppers[i].QueueSlot >= 1 &&
                    (_shoppers[i].State == ShopperState.WaitingInQueue || _shoppers[i].State == ShopperState.WalkingToQueue))
                {
                    count++;
                }
            }

            return count;
        }

        private static float DistanceSq2D(Vector3 a, ShopShiftPoint b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        private static Ped ResolveLivePed(int handle)
        {
            if (handle == 0)
            {
                return null;
            }

            Ped ped = Entity.FromHandle(handle) as Ped;
            if (ped == null || !ped.Exists() || ped.IsDead)
            {
                return null;
            }

            return ped;
        }

        private void DeletePedHandle(int handle)
        {
            if (handle == 0)
            {
                return;
            }

            _unregisterNpcIdentity?.Invoke(handle);

            try
            {
                Ped ped = Entity.FromHandle(handle) as Ped;
                if (ped != null && ped.Exists())
                {
                    ped.Delete();
                }
                else
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(handle);
                }
            }
            catch
            {
                // Ignore cleanup errors during abort/unload.
            }
        }

        private void CleanupAllShoppers()
        {
            for (int i = 0; i < _shoppers.Count; i++)
            {
                DeletePedHandle(_shoppers[i].PedHandle);
            }

            _shoppers.Clear();
        }

        private void ReleaseRequestedModel()
        {
            if (_requestedCustomerModel != 0u)
            {
                try
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_requestedCustomerModel));
                }
                catch
                {
                    // Ignore cleanup errors.
                }

                _requestedCustomerModel = 0u;
            }
        }
    }
}
