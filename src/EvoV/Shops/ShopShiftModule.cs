using System;
using System.Windows.Forms;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using GTA;
using GTA.Math;
using Control = GTA.Control;

namespace EvoV.Shops
{
    /// <summary>
    /// Runtime controller for Tahap 1 Cashier Shift gameplay inside ShopModule.
    /// Streams civilian customer NPCs to the counter, renders the Shift HUD &amp; Checkout UI,
    /// and transfers earned wages directly to Maze Bank on shift completion.
    /// </summary>
    internal sealed class ShopShiftController : IDisposable
    {
        private const string ModuleName = "ShopShift";
        private const int PlayerControlGroup = 0;
        private const int CivilianPedType = 4;
        private const long FirstCustomerDelayMs = 1500L;
        private const long NextCustomerMinDelayMs = 2500L;
        private const long NextCustomerMaxDelayMs = 4500L;
        private const long CustomerApproachTimeoutMs = 7500L;
        private const long CustomerLeaveDurationMs = 3000L;
        private const long FeedbackDurationMs = 2800L;
        private const float CustomerArrivalRadiusSq = 1.35f * 1.35f;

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
        private readonly EvoVLogger _logger;
        private readonly ShopShiftUi _ui = new ShopShiftUi();
        private readonly Random _rng = new Random();

        private ShopShiftSession _session;
        private bool _isCheckoutUiOpen;
        private int _customerPedHandle;
        private uint _requestedCustomerModel;
        private Vector3 _customerExitPoint;
        private long _phaseDeadlineMs;
        private long _nextCustomerSpawnMs;
        private ShiftCheckoutOutcome _lastOutcome;
        private long _feedbackExpiresMs;
        private bool _wasEndKeyDown;

        public ShopShiftController(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<int, string, bool> onDepositBankWage,
            EvoVLogger logger)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _onDepositBankWage = onDepositBankWage;
            _logger = logger;
        }

        public bool IsShiftActive => _session != null;

        public bool IsCheckoutUiOpen => _session != null && _isCheckoutUiOpen;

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

            _session = new ShopShiftSession(store, nowMs);
            _isCheckoutUiOpen = false;
            _nextCustomerSpawnMs = nowMs + FirstCustomerDelayMs;
            _feedbackExpiresMs = 0L;
            _wasEndKeyDown = Game.IsKeyPressed(Keys.X);

            EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            GTA.UI.Notification.PostTicker(
                $"~g~EvoV:~s~ Shift kasir dimulai di ~b~{store.Name}~s~. Tunggu pelanggan datang ke konter.",
                false);
            _logger?.Info(ModuleName, $"Cashier shift started at '{store.Id}'.");
            return true;
        }

        public void CloseCheckoutUi()
        {
            _isCheckoutUiOpen = false;
        }

        public void EndShift(string reason, bool payWages = true)
        {
            if (_session == null)
            {
                return;
            }

            ShopShiftSession finished = _session;
            _session = null;
            _isCheckoutUiOpen = false;
            _feedbackExpiresMs = 0L;
            CleanupCustomerPed();
            ReleaseRequestedModel();

            if (payWages && finished.TotalEarned > 0)
            {
                string txTitle = finished.BuildBankTransactionTitle();
                bool paid = ShopShiftSession.TryPayoutWages(
                    finished.TotalEarned,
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
                    out bool deposited,
                    out _);

                if (paid)
                {
                    string dest = deposited ? "Maze Bank" : "uang tunai";
                    GTA.UI.Notification.PostTicker(
                        $"~g~EvoV:~s~ Shift selesai! {finished.CustomersServed} pelanggan ({finished.AccurateCount} pas). Gaji ~g~${finished.TotalEarned:N0}~s~ masuk ke {dest}.",
                        false);
                }
                else
                {
                    GTA.UI.Notification.PostTicker(
                        $"~r~EvoV:~s~ Shift selesai, tetapi gaji ~y~${finished.TotalEarned:N0}~s~ gagal dicairkan (bank/tas penuh).",
                        false);
                }
            }
            else if (payWages)
            {
                GTA.UI.Notification.PostTicker("~y~EvoV:~s~ Shift kasir diakhiri.", false);
            }

            _logger?.Info(
                ModuleName,
                $"Cashier shift ended at '{finished.Store.Id}' (reason={reason}, served={finished.CustomersServed}, earned=${finished.TotalEarned}).");
        }

        public void Update(long nowMs, Ped playerPed, Vector3 playerPos, Vector3 counterAnchor, out bool hasActivePrompt)
        {
            hasActivePrompt = false;
            if (_session == null)
            {
                return;
            }

            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || playerPed.IsInVehicle())
            {
                EndShift("player-unavailable", payWages: true);
                return;
            }

            if (ShopShiftSession.HasAbandonedShiftArea(_session.Store, playerPos.X, playerPos.Y, playerPos.Z))
            {
                EndShift("left-counter", payWages: true);
                return;
            }

            int hour = EvoVNatives.GetClockHours();
            bool isNight = ShopShiftSession.IsNightShiftHour(hour);

            // Active checkout modal takes full focus
            if (_isCheckoutUiOpen)
            {
                _ui.UpdateAndDrawCheckoutModal(_session, nowMs, isNight, out int pickedOption, out bool cancelled);
                if (cancelled)
                {
                    _isCheckoutUiOpen = false;
                    return;
                }

                if (pickedOption >= 0)
                {
                    CompleteCustomerCheckout(pickedOption, nowMs, hour);
                }

                return;
            }

            // Allow ending shift cleanly with [X]
            bool endKeyDown = Game.IsKeyPressed(Keys.X);
            if (endKeyDown && !_wasEndKeyDown)
            {
                _wasEndKeyDown = true;
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                EndShift("manual-end", payWages: true);
                return;
            }
            _wasEndKeyDown = endKeyDown;

            string statusLine = UpdateCustomerLifecycle(nowMs, playerPed, counterAnchor, out hasActivePrompt);

            _ui.DrawFeedbackToast(_lastOutcome, nowMs, _feedbackExpiresMs);
            _ui.DrawShiftHud(_session, isNight, statusLine);
        }

        public void Dispose()
        {
            EndShift("dispose", payWages: true);
        }

        private string UpdateCustomerLifecycle(long nowMs, Ped playerPed, Vector3 counterAnchor, out bool hasActivePrompt)
        {
            hasActivePrompt = false;
            ShopLocation store = _session.Store;

            switch (_session.Phase)
            {
                case ShopShiftPhase.WaitingNextCustomer:
                    if (nowMs >= _nextCustomerSpawnMs)
                    {
                        if (TrySpawnNextCustomer(store, nowMs))
                        {
                            _session.Phase = ShopShiftPhase.CustomerApproaching;
                            _phaseDeadlineMs = nowMs + CustomerApproachTimeoutMs;
                            return "Pelanggan berjalan menuju kasir...";
                        }
                    }

                    return "Menunggu pelanggan masuk toko...";

                case ShopShiftPhase.CustomerApproaching:
                    Ped approaching = GetLiveCustomerPed();
                    if (approaching == null)
                    {
                        _session.Phase = ShopShiftPhase.WaitingNextCustomer;
                        _nextCustomerSpawnMs = nowMs + NextCustomerMinDelayMs;
                        return "Menunggu pelanggan berikutnya...";
                    }

                    Vector3 cPos = approaching.Position;
                    float dx = cPos.X - store.CounterX;
                    float dy = cPos.Y - store.CounterY;
                    if (dx * dx + dy * dy <= CustomerArrivalRadiusSq || nowMs >= _phaseDeadlineMs)
                    {
                        if (nowMs >= _phaseDeadlineMs && dx * dx + dy * dy > 3.5f * 3.5f)
                        {
                            approaching.Position = new Vector3(store.CounterX, store.CounterY, store.CounterZ);
                        }

                        EvoVNatives.TaskTurnPedToFaceEntity(_customerPedHandle, playerPed.Handle, 2500);
                        EvoVNatives.TaskStandStill(_customerPedHandle, -1);
                        _session.BeginNextCustomerOrder(_catalog, _rng, nowMs);
                        _session.Phase = ShopShiftPhase.CustomerAtCounter;
                        EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        return $"Pelanggan {_session.ActiveOrder.CustomerName} siap dilayani";
                    }

                    return "Pelanggan berjalan menuju kasir...";

                case ShopShiftPhase.CustomerAtCounter:
                    Ped waiting = GetLiveCustomerPed();
                    if (waiting == null || _session.ActiveOrder == null)
                    {
                        _session.ClearActiveOrder();
                        _session.Phase = ShopShiftPhase.WaitingNextCustomer;
                        _nextCustomerSpawnMs = nowMs + NextCustomerMinDelayMs;
                        return "Menunggu pelanggan berikutnya...";
                    }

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

                    return $"Tekan [E] untuk melayani {order.CustomerName}";

                case ShopShiftPhase.CustomerLeaving:
                    if (nowMs >= _phaseDeadlineMs)
                    {
                        CleanupCustomerPed();
                        _session.Phase = ShopShiftPhase.WaitingNextCustomer;
                        _nextCustomerSpawnMs = nowMs + _rng.Next((int)NextCustomerMinDelayMs, (int)NextCustomerMaxDelayMs + 1);
                    }

                    return "Pelanggan meninggalkan kasir...";

                default:
                    return "Shift kasir aktif";
            }
        }

        private void CompleteCustomerCheckout(int selectedOptionIndex, long nowMs, int hourOfDay)
        {
            _isCheckoutUiOpen = false;
            _lastOutcome = _session.EvaluateCheckout(selectedOptionIndex, nowMs, hourOfDay);
            _feedbackExpiresMs = nowMs + FeedbackDurationMs;

            if (_lastOutcome.IsCorrect)
            {
                EvoVNatives.PlaySoundFrontend(-1, "PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            else
            {
                EvoVNatives.PlaySoundFrontend(-1, "CHECKPOINT_MISSED", "HUD_MINI_GAME_SOUNDSET", true);
            }

            Ped customer = GetLiveCustomerPed();
            if (customer != null && _customerPedHandle != 0)
            {
                EvoVNatives.PlayPedAmbientSpeechNative(
                    _customerPedHandle,
                    _lastOutcome.IsCorrect ? "GENERIC_THANKS" : "GENERIC_SHOCKED_MED",
                    "SPEECH_PARAMS_FORCE_NORMAL");
                EvoVNatives.TaskFollowNavMeshToCoord(
                    _customerPedHandle,
                    _customerExitPoint.X,
                    _customerExitPoint.Y,
                    _customerExitPoint.Z,
                    1.15f,
                    5000);
            }

            _session.Phase = ShopShiftPhase.CustomerLeaving;
            _phaseDeadlineMs = nowMs + CustomerLeaveDurationMs;
        }

        private bool TrySpawnNextCustomer(ShopLocation store, long nowMs)
        {
            CleanupCustomerPed();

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

            double rad = store.ClerkHeading * (Math.PI / 180.0);
            float fwdX = -(float)Math.Sin(rad);
            float fwdY = (float)Math.Cos(rad);

            float spawnX = store.CounterX + fwdX * 3.0f;
            float spawnY = store.CounterY + fwdY * 3.0f;
            float spawnZ = store.CounterZ;
            _customerExitPoint = new Vector3(spawnX, spawnY, spawnZ);

            float faceCounterHeading = (store.ClerkHeading + 180f) % 360f;
            EvoVNatives.RequestCollisionAtCoord(spawnX, spawnY, spawnZ);
            int handle = EvoVNatives.CreatePed(
                CivilianPedType,
                _requestedCustomerModel,
                spawnX,
                spawnY,
                spawnZ,
                faceCounterHeading);

            ReleaseRequestedModel();

            if (handle == 0)
            {
                return false;
            }

            EvoVNatives.SetEntityAsMissionEntity(handle, true, true);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(handle, false);
            EvoVNatives.TaskFollowNavMeshToCoord(
                handle,
                store.CounterX,
                store.CounterY,
                store.CounterZ,
                1.20f,
                7000);

            _customerPedHandle = handle;
            return true;
        }

        private Ped GetLiveCustomerPed()
        {
            if (_customerPedHandle == 0)
            {
                return null;
            }

            Ped ped = Entity.FromHandle(_customerPedHandle) as Ped;
            if (ped == null || !ped.Exists() || ped.IsDead)
            {
                _customerPedHandle = 0;
                return null;
            }

            return ped;
        }

        private void CleanupCustomerPed()
        {
            if (_customerPedHandle == 0)
            {
                return;
            }

            try
            {
                Ped ped = Entity.FromHandle(_customerPedHandle) as Ped;
                if (ped != null && ped.Exists())
                {
                    ped.Delete();
                }
                else
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(_customerPedHandle);
                }
            }
            catch
            {
                // Ignore cleanup errors during abort/unload.
            }

            _customerPedHandle = 0;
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
