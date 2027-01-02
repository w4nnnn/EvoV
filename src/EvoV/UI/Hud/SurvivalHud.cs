using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.AI;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Overlay;
using EvoV.UI.Kit;
using GTA;
using GTA.Math;
using GTA.UI;
using LemonUI.Elements;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    /// <summary>
    /// Lightweight zero-GC LemonUI HUD rendering:
    /// - Top-left: 5 circular radial survival rings (Health, Armor | Hunger, Thirst, Energy)
    /// - Top-right: Borderless Sharp Shard Bank + Cash counters and contextual BOLO status (no SANDBOX badge)
    /// - Bottom-left above minimap: Compass + Street strip (with Speedometer + Gear replacing Zone while driving),
    ///   and circular Engine + Fuel gauges directly above the street strip while driving.
    /// </summary>
    public sealed class SurvivalHud
    {
        private const int MaxOverlayLines = 5;
        private const float RightMarginPx = 24f;
        private const float TopMarginPx = 20f;
        private const float LeftMarginPx = 24f;
        private const float OverlayTopOffsetPx = 76f;
        private const float OverlayLineSpacingPx = 22f;
        private const float OverlayBackdropWidthPx = 620f;
        private const float OverlayPaddingPx = 10f;

        private const int MinimapStyleDefault = 0;
        private const int MinimapStyleHideBars = 3;
        private const int MinimapReapplyIntervalFrames = 30;
        private const int LocationRefreshIntervalFrames = 15;

        private static readonly Color HealthCriticalColor = Color.FromArgb(255, 239, 68, 68);
        private static readonly Color ArmorFillColor = Color.FromArgb(255, 56, 189, 248);
        private static readonly Color NeedWarningColor = Color.FromArgb(255, 250, 204, 21);

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private readonly SmartHudVisibilityController _smartHud = new SmartHudVisibilityController();
        private readonly ScaledRectangle _overlayBackdrop;
        private readonly ScaledText[] _overlayLines;

        private int _minimapScaleformHandle;
        private bool _nativeBarsHidden;
        private int _lastMinimapApplyFrame = -MinimapReapplyIntervalFrames;
        private int _pendingRestorePasses;
        private int _lastMinimapRestoreFrame = -MinimapReapplyIntervalFrames;

        private int _lastLocationFrame = -LocationRefreshIntervalFrames;
        private string _cachedStreetName = "LOS SANTOS";
        private string _cachedZoneName = "SAN ANDREAS";

        private int _lastVehicleHandle;
        private float _observedMaxFuel = 65f;

        private BoloPhase _cachedBoloPhase = (BoloPhase)(-1);
        private bool _cachedHasWitness;
        private int _cachedBoloSeconds = -1;
        private bool _cachedBoloMatch;
        private string _cachedBoloLine = string.Empty;

        private const int OverlayBroadcastIntervalMs = 55;
        private const int OverlayHeartbeatIntervalMs = 200;
        private int _lastOverlayBroadcastMs = -OverlayBroadcastIntervalMs;
        private int _lastOverlayHeartbeatTick;
        private bool _lastOverlayVisible;
        private string _lastOverlayJson = string.Empty;

        public SurvivalHud()
        {
            _overlayBackdrop = new ScaledRectangle(PointF.Empty, SizeF.Empty)
            {
                Color = Color.FromArgb(140, 10, 14, 20)
            };

            _overlayLines = new ScaledText[MaxOverlayLines];
            for (int i = 0; i < MaxOverlayLines; i++)
            {
                _overlayLines[i] = new ScaledText(PointF.Empty, string.Empty, 0.32f, Font.ChaletLondon)
                {
                    Alignment = Alignment.Left,
                    Color = Color.FromArgb(245, 235, 240, 245),
                    Outline = true,
                    Shadow = true
                };
            }
        }

        public void Draw(
            bool isSandboxActive,
            CharacterProfile activeProfile,
            EvoVConfig config,
            IReadOnlyList<ModuleDiagnostics> diagnostics,
            IReadOnlyList<LogEntry> recentLogs,
            WitnessStatusSnapshot crimeStatus = null,
            string contextPrompt = null,
            bool suppressStatusBars = false,
            OverlayBridgeServer overlayBridge = null,
            IReadOnlyList<OverlayItemToast> overlayItemToasts = null,
            int itemToastLift = 0,
            OverlayActionProgress actionProgress = default,
            float hotbarPeekAlpha = 0f,
            IReadOnlyList<OverlayHotbarPeekSlot> hotbarPeekSlots = null,
            int? displayCashOverride = null,
            OverlayCashierShiftHud cashierShiftHud = default)
        {
            bool overlayActive = overlayBridge != null && overlayBridge.HasConnectedClients;
            SyncNativeMinimapBars(hideNativeBars: isSandboxActive);
            float toastTopY = SafeZone.TopRight.Y + TopMarginPx;
            if (!isSandboxActive)
            {
                _smartHud.Reset();
                if (overlayBridge != null && overlayBridge.IsRunning)
                {
                    BroadcastOverlaySnapshot(overlayBridge, OverlayHudSnapshot.Hidden(isSandboxActive: false), force: _lastOverlayVisible);
                }
            }
            else
            {
                // Suppress Story Mode cash and area/street HUD components every frame while Sandbox is active.
                Hud.HideComponentThisFrame(HudComponent.Cash);
                Hud.HideComponentThisFrame(HudComponent.MpCash);
                Hud.HideComponentThisFrame(HudComponent.CashChange);
                Hud.HideComponentThisFrame(HudComponent.AreaName);
                Hud.HideComponentThisFrame(HudComponent.StreetName);

                if (Hud.IsVisible && !Screen.IsFadedOut)
                {
                    bool smartEnabled = config == null || config.SmartHudEnabled;
                    bool peekPressed = !suppressStatusBars && !Game.IsPaused && EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.MultiplayerInfo);

                    ReadLiveHudSignals(
                        activeProfile,
                        out SurvivalHudSnapshot vitalsSnap,
                        out float heading,
                        out bool inVehicle,
                        out VehicleHudSnapshot vehSnap,
                        out bool isCombat,
                        out bool isSprinting);

                    int cash = displayCashOverride ?? (activeProfile != null ? activeProfile.Cash : 0);
                    int bank = activeProfile != null ? activeProfile.BankBalance : 0;

                    SmartHudAlphaSnapshot smartAlpha = _smartHud.Update(new SmartHudSignalInput(
                        Game.GameTime,
                        smartEnabled,
                        peekPressed,
                        vitalsSnap,
                        isCombat,
                        isSprinting,
                        cash,
                        bank,
                        inVehicle,
                        _cachedStreetName,
                        _cachedZoneName));

                    string boloLine = ResolveCachedBoloHudLine(crimeStatus);
                    int wantedLevel = Game.Player != null ? Game.Player.WantedLevel : 0;

                    if (overlayBridge != null && overlayBridge.IsRunning)
                    {
                        string boloTag = string.Empty;
                        string boloSeverity = "none";
                        if (!string.IsNullOrEmpty(boloLine) && crimeStatus != null)
                        {
                            bool isPursuit = crimeStatus.Phase == BoloPhase.HotPursuit;
                            bool isWitness = crimeStatus.HasActiveWitness;
                            boloTag = isPursuit ? "PURSUIT" : (isWitness ? "SAKSI" : "BOLO");
                            boloSeverity = isPursuit
                                ? "pursuit"
                                : ((isWitness || crimeStatus.CurrentAppearanceMatchesBolo) ? "warning" : "info");
                        }

                        IReadOnlyList<OverlayToastItem> overlayToasts = BuildOverlayToasts(Game.GameTime);

                        var snapshot = new OverlayHudSnapshot(
                            visible: !suppressStatusBars,
                            isSandboxActive: true,
                            health: vitalsSnap.HealthNorm,
                            armor: vitalsSnap.ArmorNorm,
                            hunger: vitalsSnap.HungerNorm,
                            thirst: vitalsSnap.ThirstNorm,
                            energy: vitalsSnap.EnergyNorm,
                            cash: cash,
                            bank: bank,
                            street: _cachedStreetName,
                            zone: _cachedZoneName,
                            compass: VehicleHudSnapshot.FormatCompassHeading(heading),
                            inVehicle: inVehicle,
                            speedKmh: vehSnap.SpeedKmh,
                            gear: vehSnap.GearLabel,
                            engine: vehSnap.EngineNorm,
                            fuel: vehSnap.FuelNorm,
                            enginePercent: vehSnap.EnginePercent,
                            fuelPercent: vehSnap.FuelPercent,
                            boloTag: boloTag,
                            boloText: boloLine,
                            boloSeverity: boloSeverity,
                            vitalsAlpha: suppressStatusBars ? 0f : smartAlpha.VitalsAlpha,
                            moneyAlpha: smartAlpha.MoneyAlpha,
                            streetAlpha: suppressStatusBars ? 0f : smartAlpha.StreetAlpha,
                            wantedLevel: wantedLevel,
                            toasts: overlayToasts,
                            itemToasts: overlayItemToasts,
                            itemToastLift: itemToastLift,
                            actionProgress: actionProgress,
                            hotbarPeekAlpha: hotbarPeekAlpha,
                            hotbarPeekSlots: hotbarPeekSlots,
                            contextPrompt: contextPrompt,
                            cashierShiftHud: cashierShiftHud);

                        bool stateChanged = _lastOverlayVisible != snapshot.Visible;
                        BroadcastOverlaySnapshot(overlayBridge, snapshot, force: stateChanged);
                    }
                }
                else if (overlayBridge != null && overlayBridge.IsRunning)
                {
                    BroadcastOverlaySnapshot(overlayBridge, OverlayHudSnapshot.Hidden(isSandboxActive: true), force: _lastOverlayVisible);
                }
            }

            if (Hud.IsVisible && !Screen.IsFadedOut && !(overlayActive && isSandboxActive))
            {
                DrawToastStack(toastTopY);
            }

            if (config != null && config.ShowDebugOverlay && !Screen.IsFadedOut)
            {
                DrawDebugOverlay(isSandboxActive, activeProfile, diagnostics, recentLogs);
            }
        }

        public void HideOverlayIfVisible(OverlayBridgeServer bridge, bool isSandboxActive)
        {
            if (bridge != null && bridge.IsRunning && _lastOverlayVisible)
            {
                BroadcastOverlaySnapshot(bridge, OverlayHudSnapshot.Hidden(isSandboxActive: isSandboxActive), force: true);
            }
        }

        private static IReadOnlyList<OverlayToastItem> BuildOverlayToasts(int nowMs)
        {
            EvoVToast.Feed.PruneExpired(nowMs);
            IReadOnlyList<EvoVToastEntry> entries = EvoVToast.Feed.Entries;
            if (entries.Count == 0)
            {
                return null;
            }

            var list = new List<OverlayToastItem>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                EvoVToastEntry entry = entries[i];
                float alpha = entry.ComputeAlphaFactor(nowMs);
                if (alpha <= 0.01f)
                {
                    continue;
                }

                string tone = MapToastTone(entry.Tone);
                string id = string.Concat(entry.CreatedAtMs.ToString(System.Globalization.CultureInfo.InvariantCulture), "_", entry.Title, "_", entry.Badge);

                list.Add(new OverlayToastItem(
                    id: id,
                    title: entry.Title,
                    message: entry.Message,
                    badge: entry.Badge,
                    tone: tone,
                    remaining: entry.ComputeRemainingFraction(nowMs),
                    alpha: alpha,
                    important: entry.IsImportant));
            }

            return list.Count > 0 ? list : null;
        }

        private static string MapToastTone(EvoVToastTone tone)
        {
            switch (tone)
            {
                case EvoVToastTone.Success: return "success";
                case EvoVToastTone.Warning: return "warning";
                case EvoVToastTone.Danger: return "danger";
                case EvoVToastTone.Accent: return "accent";
                default: return "info";
            }
        }

        private void BroadcastOverlaySnapshot(OverlayBridgeServer bridge, OverlayHudSnapshot snapshot, bool force)
        {
            int nowMs = Game.GameTime;
            int nowTick = Environment.TickCount;
            if (!force && (nowMs - _lastOverlayBroadcastMs) < OverlayBroadcastIntervalMs)
            {
                return;
            }

            string json = snapshot.ToJson();
            bool heartbeatDue = unchecked(nowTick - _lastOverlayHeartbeatTick) >= OverlayHeartbeatIntervalMs;
            if (!force && !heartbeatDue && string.Equals(json, _lastOverlayJson, StringComparison.Ordinal))
            {
                return;
            }

            _lastOverlayBroadcastMs = nowMs;
            _lastOverlayHeartbeatTick = nowTick;
            _lastOverlayVisible = snapshot.Visible;
            _lastOverlayJson = json;
            bridge.BroadcastJson(json);
        }

        /// <summary>
        /// Restores the stock GTA V minimap health/armor/special bars (called on Sandbox exit and script abort).
        /// </summary>
        public void RestoreNativeMinimapBars()
        {
            if (!_nativeBarsHidden && _pendingRestorePasses <= 0)
            {
                return;
            }

            if (_minimapScaleformHandle <= 0)
            {
                _minimapScaleformHandle = EvoVNatives.RequestScaleformMovie("minimap");
            }

            EvoVNatives.SetMinimapHealthArmorStyle(_minimapScaleformHandle, MinimapStyleDefault);
            EvoVNatives.SetBigmapActive(true, false);
            EvoVNatives.SetBigmapActive(false, false);
            if (EvoVNatives.SetMinimapHealthArmorStyle(_minimapScaleformHandle, MinimapStyleDefault))
            {
                _nativeBarsHidden = false;
                _pendingRestorePasses = 0;
            }
        }

        private void SyncNativeMinimapBars(bool hideNativeBars)
        {
            int frame = Game.FrameCount;
            if (!hideNativeBars)
            {
                if (_nativeBarsHidden)
                {
                    _nativeBarsHidden = false;
                    _pendingRestorePasses = 3;
                    _lastMinimapRestoreFrame = frame - 12;
                }

                if (_pendingRestorePasses > 0 && !Screen.IsFadedOut && (frame - _lastMinimapRestoreFrame) >= 12)
                {
                    if (_minimapScaleformHandle <= 0)
                    {
                        _minimapScaleformHandle = EvoVNatives.RequestScaleformMovie("minimap");
                    }

                    bool firstPass = _pendingRestorePasses == 3;
                    if (firstPass)
                    {
                        // Pulse bigmap once so RAGE redraws the stock Story Mode health/armor/special bars immediately.
                        EvoVNatives.SetBigmapActive(true, false);
                        EvoVNatives.SetBigmapActive(false, false);
                    }

                    if (EvoVNatives.SetMinimapHealthArmorStyle(_minimapScaleformHandle, MinimapStyleDefault))
                    {
                        _pendingRestorePasses--;
                        _lastMinimapRestoreFrame = frame;
                    }
                }

                return;
            }

            _pendingRestorePasses = 0;

            // Wait until screen fade-in begins before hiding native bars so the minimap
            // scaleform does not initialize its radar tiles in a blank/dark state.
            if (!_nativeBarsHidden && Screen.IsFadedOut)
            {
                return;
            }

            if (_nativeBarsHidden && (frame - _lastMinimapApplyFrame) < MinimapReapplyIntervalFrames)
            {
                return;
            }

            if (_minimapScaleformHandle <= 0)
            {
                _minimapScaleformHandle = EvoVNatives.RequestScaleformMovie("minimap");
            }

            bool wasHidden = _nativeBarsHidden;
            if (!wasHidden)
            {
                // Refresh radar tiles BEFORE calling SETUP_HEALTH_ARMOUR(3), because
                // SetBigmapActive(false, false) resets the minimap scaleform back to default bars.
                EvoVNatives.DisplayRadar(true);
                EvoVNatives.SetBigmapActive(true, false);
                EvoVNatives.SetBigmapActive(false, false);
            }

            if (EvoVNatives.SetMinimapHealthArmorStyle(_minimapScaleformHandle, MinimapStyleHideBars))
            {
                _nativeBarsHidden = true;
                _lastMinimapApplyFrame = !wasHidden
                    ? frame - (MinimapReapplyIntervalFrames - 5)
                    : frame;
            }
        }

        private void ReadLiveHudSignals(
            CharacterProfile activeProfile,
            out SurvivalHudSnapshot vitalsSnap,
            out float heading,
            out bool inVehicle,
            out VehicleHudSnapshot vehSnap,
            out bool isCombat,
            out bool isSprinting)
        {
            Ped ped = Game.Player?.Character;
            int health = 200;
            int maxHealth = 200;
            int armor = 0;
            heading = 0f;
            inVehicle = false;
            vehSnap = default;
            isCombat = false;
            isSprinting = false;

            if (ped != null && ped.Exists())
            {
                health = ped.Health;
                maxHealth = ped.MaxHealth;
                armor = ped.Armor;
                heading = ped.Heading;
                isCombat = ped.IsInCombat || ped.IsShooting || ped.IsAiming || ped.IsInMeleeCombat;
                isSprinting = ped.IsSprinting || ped.IsSwimming || ped.IsSwimmingUnderWater;
                RefreshCachedLocation(ped.Position);

                if (ped.IsInVehicle())
                {
                    Vehicle veh = ped.CurrentVehicle;
                    if (veh != null && veh.Exists())
                    {
                        inVehicle = true;
                        heading = veh.Heading;
                        if (veh.Handle != _lastVehicleHandle)
                        {
                            _lastVehicleHandle = veh.Handle;
                            _observedMaxFuel = Math.Max(65f, veh.FuelLevel);
                        }
                        else if (veh.FuelLevel > _observedMaxFuel)
                        {
                            _observedMaxFuel = veh.FuelLevel;
                        }

                        vehSnap = new VehicleHudSnapshot(
                            VehicleHudSnapshot.NormalizeEngineHealth(veh.EngineHealth),
                            VehicleHudSnapshot.NormalizeFuel(veh.FuelLevel, _observedMaxFuel),
                            VehicleHudSnapshot.ComputeSpeedKmh(veh.Speed),
                            VehicleHudSnapshot.FormatGearLabel(veh.CurrentGear, veh.Speed));
                    }
                }
            }
            else if (activeProfile != null)
            {
                health = activeProfile.Health;
                armor = activeProfile.Armor;
            }

            float hunger = activeProfile != null ? activeProfile.Hunger : 100f;
            float thirst = activeProfile != null ? activeProfile.Thirst : 100f;
            float energy = activeProfile != null ? activeProfile.Energy : 100f;

            vitalsSnap = SurvivalHudSnapshot.FromValues(
                health,
                maxHealth,
                armor,
                hunger,
                thirst,
                energy);
        }

        private void RefreshCachedLocation(Vector3 pos)
        {
            int frame = Game.FrameCount;
            if ((frame - _lastLocationFrame) < LocationRefreshIntervalFrames)
            {
                return;
            }

            _lastLocationFrame = frame;

            try
            {
                string street = World.GetStreetName(pos);
                _cachedStreetName = string.IsNullOrWhiteSpace(street)
                    ? "LOS SANTOS"
                    : street.Trim().ToUpperInvariant();
            }
            catch
            {
                _cachedStreetName = "LOS SANTOS";
            }

            try
            {
                string zoneCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);
                string formattedZone = NpcInteractionLabels.FormatZoneName(zoneCode);
                _cachedZoneName = string.IsNullOrWhiteSpace(formattedZone)
                    ? "SAN ANDREAS"
                    : formattedZone.Trim().ToUpperInvariant();
            }
            catch
            {
                _cachedZoneName = "SAN ANDREAS";
            }
        }

        private struct ToastRowLayout
        {
            public EvoVToastEntry Entry;
            public float Alpha;
            public string Line1;
            public string Line2;
            public bool TwoLines;
            public float TagW;
            public float RowH;
        }

        private void DrawToastStack(float topY)
        {
            int nowMs = Game.GameTime;
            EvoVToast.Feed.PruneExpired(nowMs);
            IReadOnlyList<EvoVToastEntry> entries = EvoVToast.Feed.Entries;
            if (entries.Count == 0)
            {
                return;
            }

            float rightX = SafeZone.TopRight.X - RightMarginPx;
            const float headerH = 26f;
            const float titleScale = 0.21f;
            const float countScale = 0.19f;
            const float bodyScale = 0.22f;
            const float tagScale = 0.19f;
            const float padX = 11f;
            const float dotSize = 6f;
            const float dotGap = 8f;
            const float tagGap = 8f;
            const float tagH = 16f;
            const float progressH = 2f;
            const float singleRowH = 30f;
            const float twoLineRowH = 44f;
            const float minPanelW = 248f;
            const float maxPanelW = 344f;

            var rows = new ToastRowLayout[entries.Count];
            int visibleCount = 0;
            float panelAlpha = 0f;
            float maxRowContentW = 0f;
            float totalBodyH = 0f;

            // Count active entries first so a single toast can promote its source title to the header cleanly
            int activeCount = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].ComputeAlphaFactor(nowMs) > 0.01f)
                {
                    activeCount++;
                }
            }

            bool singleToastMode = activeCount == 1;

            for (int i = 0; i < entries.Count; i++)
            {
                EvoVToastEntry entry = entries[i];
                float alpha = entry.ComputeAlphaFactor(nowMs);
                if (alpha <= 0.01f)
                {
                    continue;
                }

                string displayMessage = singleToastMode ? entry.Message : FormatToastRowMessage(entry);
                float tagTextW = _canvas.MeasureTextWidth(entry.Badge, tagScale, Font.ChaletLondon);
                float tagW = Math.Max(32f, tagTextW + 12f);
                float maxMsgW = Math.Max(100f, maxPanelW - padX - dotSize - dotGap - tagGap - tagW - padX);

                SplitToastLines(displayMessage, maxMsgW, bodyScale, out string line1, out string line2);
                bool twoLines = !string.IsNullOrEmpty(line2);

                float msgW = _canvas.MeasureTextWidth(line1, bodyScale, Font.ChaletLondon);
                if (twoLines)
                {
                    msgW = Math.Max(msgW, _canvas.MeasureTextWidth(line2, bodyScale, Font.ChaletLondon));
                }

                float rowW = padX + dotSize + dotGap + msgW + tagGap + tagW + padX;
                if (rowW > maxRowContentW)
                {
                    maxRowContentW = rowW;
                }

                float rowH = twoLines ? twoLineRowH : singleRowH;
                totalBodyH += rowH;
                if (alpha > panelAlpha)
                {
                    panelAlpha = alpha;
                }

                rows[visibleCount++] = new ToastRowLayout
                {
                    Entry = entry,
                    Alpha = alpha,
                    Line1 = line1,
                    Line2 = line2,
                    TwoLines = twoLines,
                    TagW = tagW,
                    RowH = rowH,
                };
            }

            if (visibleCount == 0 || panelAlpha <= 0.01f)
            {
                return;
            }

            string headerTitle = "NOTIFIKASI";
            if (visibleCount == 1 && !string.IsNullOrWhiteSpace(rows[0].Entry.Title))
            {
                headerTitle = rows[0].Entry.Title.Trim().ToUpperInvariant();
            }

            bool showCountBox = visibleCount > 1;
            string countText = visibleCount.ToString();
            float countBoxW = showCountBox
                ? Math.Max(20f, _canvas.MeasureTextWidth(countText, countScale, Font.ChaletLondon) + 10f)
                : 0f;
            float headerMinW = padX + _canvas.MeasureTextWidth(headerTitle, titleScale, Font.ChaletLondon) + (showCountBox ? 16f + countBoxW : 0f) + padX;

            float panelW = EvoVMath.ClampFloat(Math.Max(maxRowContentW, headerMinW), minPanelW, maxPanelW);
            float panelX = rightX - panelW;
            float totalH = headerH + totalBodyH;

            Color headerBg = ScaleAlpha(Color.FromArgb(240, 11, 13, 17), panelAlpha);
            Color bodyBg = ScaleAlpha(Color.FromArgb(218, 16, 19, 24), panelAlpha);
            Color outerBorderCol = ScaleAlpha(Color.FromArgb(30, 255, 255, 255), panelAlpha);
            Color countBg = ScaleAlpha(Color.FromArgb(20, 255, 255, 255), panelAlpha);
            Color countTextCol = ScaleAlpha(Color.FromArgb(165, 242, 244, 248), panelAlpha);
            Color headerTitleCol = ScaleAlpha(UiColors.Text, panelAlpha);

            // Unified Header
            _canvas.DrawRect(panelX, topY, panelW, headerH, headerBg);
            _canvas.DrawTextCenteredY(
                headerTitle,
                panelX + padX,
                topY,
                headerH,
                titleScale,
                headerTitleCol,
                Alignment.Left,
                Font.ChaletLondon);

            if (showCountBox)
            {
                float countBoxX = panelX + panelW - padX - countBoxW;
                float countBoxY = topY + (headerH - tagH) * 0.5f;
                _canvas.DrawRect(countBoxX, countBoxY, countBoxW, tagH, countBg);
                _canvas.DrawTextCenteredY(
                    countText,
                    countBoxX + countBoxW * 0.5f,
                    countBoxY,
                    tagH,
                    countScale,
                    countTextCol,
                    Alignment.Center,
                    Font.ChaletLondon);
            }

            // Unified Body
            float bodyTopY = topY + headerH;
            _canvas.DrawRect(panelX, bodyTopY, panelW, totalBodyH, bodyBg);
            _canvas.DrawRect(panelX, bodyTopY - 1f, panelW, 1f, outerBorderCol);

            // Stacked Items Inside Body
            float rowY = bodyTopY;
            for (int i = 0; i < visibleCount; i++)
            {
                ToastRowLayout row = rows[i];
                EvoVToastEntry entry = row.Entry;
                float alpha = row.Alpha;
                float contentH = row.RowH - progressH;

                Color accentBase = ResolveToastToneColor(entry.Tone);
                Color accentCol = ScaleAlpha(accentBase, alpha);
                Color textCol = ScaleAlpha(UiColors.Text, alpha);
                Color tagBg = ScaleAlpha(Color.FromArgb(18, 255, 255, 255), alpha);
                Color trackCol = ScaleAlpha(Color.FromArgb(14, 255, 255, 255), alpha);
                Color progressCol = ScaleAlpha(accentBase, alpha * 0.85f);

                // Left status dot
                float dotX = panelX + padX;
                float dotY = rowY + (contentH - dotSize) * 0.5f;
                _canvas.DrawRect(dotX, dotY, dotSize, dotSize, accentCol);

                // Right status tag pill
                float tagBoxX = panelX + panelW - padX - row.TagW;
                float tagBoxY = rowY + (contentH - tagH) * 0.5f;
                _canvas.DrawRect(tagBoxX, tagBoxY, row.TagW, tagH, tagBg);
                _canvas.DrawTextCenteredY(
                    entry.Badge,
                    tagBoxX + row.TagW * 0.5f,
                    tagBoxY,
                    tagH,
                    tagScale,
                    accentCol,
                    Alignment.Center,
                    Font.ChaletLondon);

                // Message text
                float msgX = dotX + dotSize + dotGap;
                if (row.TwoLines)
                {
                    _canvas.DrawText(row.Line1, msgX, rowY + 5f, bodyScale, textCol, Alignment.Left, Font.ChaletLondon);
                    _canvas.DrawText(row.Line2, msgX, rowY + 20f, bodyScale, textCol, Alignment.Left, Font.ChaletLondon);
                }
                else
                {
                    _canvas.DrawTextCenteredY(row.Line1, msgX, rowY, contentH, bodyScale, textCol, Alignment.Left, Font.ChaletLondon);
                }

                // Subtle 2px per-item lifetime progress hairline
                float progressY = rowY + row.RowH - progressH;
                float innerW = panelW - 2f;
                _canvas.DrawRect(panelX + 1f, progressY, innerW, progressH, trackCol);
                float remainingFrac = entry.ComputeRemainingFraction(nowMs);
                float timerW = Math.Max(0f, innerW * remainingFrac);
                if (timerW > 0.5f)
                {
                    _canvas.DrawRect(panelX + 1f, progressY, timerW, progressH, progressCol);
                }

                // Subtle 1px divider between stacked items
                if (i < visibleCount - 1)
                {
                    Color dividerCol = ScaleAlpha(Color.FromArgb(20, 255, 255, 255), alpha);
                    _canvas.DrawRect(panelX + 1f, rowY + row.RowH - 1f, innerW, 1f, dividerCol);
                }

                rowY += row.RowH;
            }

            // Subtle 1px uniform outer border around the unified panel
            _canvas.DrawRect(panelX, topY, panelW, 1f, outerBorderCol);
            _canvas.DrawRect(panelX, topY + totalH - 1f, panelW, 1f, outerBorderCol);
            _canvas.DrawRect(panelX, topY, 1f, totalH, outerBorderCol);
            _canvas.DrawRect(panelX + panelW - 1f, topY, 1f, totalH, outerBorderCol);
        }

        private static string FormatToastRowMessage(EvoVToastEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.Title))
            {
                return entry.Message;
            }

            string title = entry.Title.Trim();
            if (string.Equals(title, "EVOV", StringComparison.OrdinalIgnoreCase)
                || string.Equals(title, "BERHASIL", StringComparison.OrdinalIgnoreCase)
                || string.Equals(title, "PERINGATAN", StringComparison.OrdinalIgnoreCase)
                || string.Equals(title, "BAHAYA", StringComparison.OrdinalIgnoreCase)
                || string.Equals(title, "INFO", StringComparison.OrdinalIgnoreCase)
                || string.Equals(title, "NOTIFIKASI", StringComparison.OrdinalIgnoreCase)
                || string.Equals(title, "UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                return entry.Message;
            }

            return $"{title}: {entry.Message}";
        }

        private void SplitToastLines(string message, float maxWidth, float scale, out string line1, out string line2)
        {
            line2 = string.Empty;
            if (string.IsNullOrEmpty(message))
            {
                line1 = string.Empty;
                return;
            }

            if (_canvas.MeasureTextWidth(message, scale, Font.ChaletLondon) <= maxWidth)
            {
                line1 = message;
                return;
            }

            int bestSplit = -1;
            int idx = 0;
            while ((idx = message.IndexOf(' ', idx)) > 0)
            {
                string candidate = message.Substring(0, idx);
                if (_canvas.MeasureTextWidth(candidate, scale, Font.ChaletLondon) <= maxWidth)
                {
                    bestSplit = idx;
                    idx++;
                }
                else
                {
                    break;
                }
            }

            if (bestSplit > 0)
            {
                line1 = message.Substring(0, bestSplit).TrimEnd();
                string rest = message.Substring(bestSplit + 1).TrimStart();
                line2 = _canvas.FitTextWithEllipsis(rest, maxWidth, scale, Font.ChaletLondon);
            }
            else
            {
                line1 = _canvas.FitTextWithEllipsis(message, maxWidth, scale, Font.ChaletLondon);
            }
        }

        private static Color ResolveToastToneColor(EvoVToastTone tone)
        {
            switch (tone)
            {
                case EvoVToastTone.Success: return UiColors.Success;
                case EvoVToastTone.Warning: return NeedWarningColor;
                case EvoVToastTone.Danger: return HealthCriticalColor;
                case EvoVToastTone.Accent: return UiColors.Accent;
                default: return ArmorFillColor;
            }
        }

        private static Color ScaleAlpha(Color color, float factor)
        {
            int a = (int)Math.Round(color.A * EvoVMath.ClampFloat(factor, 0f, 1f));
            return Color.FromArgb(a, color.R, color.G, color.B);
        }

        private string ResolveCachedBoloHudLine(WitnessStatusSnapshot crimeStatus)
        {
            if (crimeStatus == null)
            {
                return string.Empty;
            }

            int sec = crimeStatus.HasActiveWitness
                ? Math.Max(0, (int)Math.Ceiling(crimeStatus.WitnessRemainingSeconds))
                : (crimeStatus.Phase == BoloPhase.Investigating
                    ? Math.Max(0, (int)Math.Ceiling(crimeStatus.InvestigationRemainingSeconds))
                    : 0);

            if (crimeStatus.Phase != _cachedBoloPhase ||
                crimeStatus.HasActiveWitness != _cachedHasWitness ||
                sec != _cachedBoloSeconds ||
                crimeStatus.CurrentAppearanceMatchesBolo != _cachedBoloMatch)
            {
                _cachedBoloPhase = crimeStatus.Phase;
                _cachedHasWitness = crimeStatus.HasActiveWitness;
                _cachedBoloSeconds = sec;
                _cachedBoloMatch = crimeStatus.CurrentAppearanceMatchesBolo;
                _cachedBoloLine = HudFormatter.FormatPoliceBoloHudLine(crimeStatus);
            }

            return _cachedBoloLine;
        }

        private void DrawDebugOverlay(
            bool isSandboxActive,
            CharacterProfile activeProfile,
            IReadOnlyList<ModuleDiagnostics> diagnostics,
            IReadOnlyList<LogEntry> recentLogs)
        {
            Ped ped = Game.Player?.Character;
            int pedHandle = 0;
            int modelHash = 0;
            if (ped != null && ped.Exists())
            {
                pedHandle = ped.Handle;
                modelHash = ped.Model.Hash;
            }

            IReadOnlyList<string> lines = HudFormatter.FormatDebugOverlayLines(
                isSandboxActive,
                activeProfile,
                pedHandle,
                modelHash,
                diagnostics,
                recentLogs);

            int drawCount = Math.Min(lines.Count, MaxOverlayLines);
            if (drawCount <= 0)
            {
                return;
            }

            PointF topLeft = SafeZone.TopLeft;
            float x = topLeft.X + LeftMarginPx;
            float y = topLeft.Y + OverlayTopOffsetPx;

            _overlayBackdrop.Position = new PointF(x - OverlayPaddingPx, y - 6f);
            _overlayBackdrop.Size = new SizeF(OverlayBackdropWidthPx, drawCount * OverlayLineSpacingPx + 12f);
            _overlayBackdrop.Draw();

            for (int i = 0; i < drawCount; i++)
            {
                ScaledText lineText = _overlayLines[i];
                string content = lines[i] ?? string.Empty;
                if (!string.Equals(lineText.Text, content, StringComparison.Ordinal))
                {
                    lineText.Text = content;
                }

                lineText.Color = content.StartsWith("[ERR]", StringComparison.Ordinal)
                    ? Color.FromArgb(255, 255, 115, 115)
                    : content.StartsWith("[WRN]", StringComparison.Ordinal)
                        ? Color.FromArgb(255, 255, 220, 120)
                        : Color.FromArgb(245, 235, 240, 245);

                lineText.Position = new PointF(x, y + i * OverlayLineSpacingPx);
                lineText.Draw();
            }
        }
    }
}
