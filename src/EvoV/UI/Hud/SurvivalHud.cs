using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using EvoV.AI;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Overlay;
using EvoV.Persistence;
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
        private const float IconDiameterScale = 0.48f;

        private static readonly Color DividerLineColor = Color.FromArgb(95, 134, 156, 137);
        private static readonly Color IconColor = Color.FromArgb(245, 244, 247, 251);
        private static readonly Color IconMutedColor = Color.FromArgb(150, 148, 163, 184);

        private static readonly Color HealthNormalColor = Color.FromArgb(255, 124, 232, 117);
        private static readonly Color HealthWarningColor = Color.FromArgb(255, 245, 158, 11);
        private static readonly Color HealthCriticalColor = Color.FromArgb(255, 239, 68, 68);
        private static readonly Color ArmorFillColor = Color.FromArgb(255, 56, 189, 248);
        private static readonly Color HungerNormalColor = Color.FromArgb(255, 245, 158, 11);
        private static readonly Color ThirstNormalColor = Color.FromArgb(255, 45, 212, 191);
        private static readonly Color EnergyNormalColor = Color.FromArgb(255, 74, 222, 128);
        private static readonly Color NeedWarningColor = Color.FromArgb(255, 250, 204, 21);
        private static readonly Color NeedCriticalColor = Color.FromArgb(255, 239, 68, 68);
        private static readonly Color EngineNormalColor = Color.FromArgb(255, 191, 214, 190);
        private static readonly Color FuelNormalColor = UiColors.Accent;
        private static readonly Color BoloRedTagBg = Color.FromArgb(238, 220, 48, 64);
        private static readonly Color BoloAmberTagBg = Color.FromArgb(238, 217, 140, 20);

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private readonly SmartHudVisibilityController _smartHud = new SmartHudVisibilityController();
        private readonly ScaledText _contextPromptText;
        private readonly ScaledRectangle _overlayBackdrop;
        private readonly ScaledText[] _overlayLines;

        private readonly string _ringBgPath;
        private readonly string _ringArc180Path;
        private readonly string _ringArc90Path;
        private readonly string _ringArc30Path;
        private readonly string _icoHealthPath;
        private readonly string _icoArmorPath;
        private readonly string _icoHungerPath;
        private readonly string _icoThirstPath;
        private readonly string _icoEnergyPath;
        private readonly string _icoEnginePath;
        private readonly string _icoFuelPath;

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
            string storageRoot = StoragePathResolver.ResolveStorageRoot(
                AppDomain.CurrentDomain.BaseDirectory,
                typeof(SurvivalHud).Assembly.Location);
            string hudIconsDir = Path.Combine(storageRoot, "hud", "icons");
            _ringBgPath = Path.Combine(hudIconsDir, "ring_bg.png");
            _ringArc180Path = Path.Combine(hudIconsDir, "ring_arc_180.png");
            _ringArc90Path = Path.Combine(hudIconsDir, "ring_arc_90.png");
            _ringArc30Path = Path.Combine(hudIconsDir, "ring_arc_30.png");
            _icoHealthPath = Path.Combine(hudIconsDir, "ico_health.png");
            _icoArmorPath = Path.Combine(hudIconsDir, "ico_armor.png");
            _icoHungerPath = Path.Combine(hudIconsDir, "ico_hunger.png");
            _icoThirstPath = Path.Combine(hudIconsDir, "ico_thirst.png");
            _icoEnergyPath = Path.Combine(hudIconsDir, "ico_energy.png");
            _icoEnginePath = Path.Combine(hudIconsDir, "ico_engine.png");
            _icoFuelPath = Path.Combine(hudIconsDir, "ico_fuel.png");

            _contextPromptText = new ScaledText(PointF.Empty, string.Empty, 0.34f, Font.ChaletLondon)
            {
                Alignment = Alignment.Center,
                Color = EvoVUiTheme.TextPrimary,
                Outline = true,
                Shadow = true
            };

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

                    if (!overlayActive)
                    {
                        toastTopY = DrawSandboxTopRightHud(activeProfile, cash, crimeStatus, smartAlpha.MoneyAlpha);
                        if (!suppressStatusBars)
                        {
                            DrawRadialSurvivalAndVehicleHud(
                                vitalsSnap,
                                heading,
                                inVehicle,
                                vehSnap,
                                smartAlpha.VitalsAlpha,
                                smartAlpha.StreetAlpha);
                        }

                        DrawContextPrompt(contextPrompt);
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

        private void DrawRadialSurvivalAndVehicleHud(
            SurvivalHudSnapshot snap,
            float heading,
            bool inVehicle,
            VehicleHudSnapshot vehSnap,
            float vitalsAlpha,
            float streetAlpha)
        {
            PointF topLeft = SafeZone.TopLeft;
            PointF bottomLeft = SafeZone.BottomLeft;
            SurvivalRadialHudLayout layout = SurvivalRadialHudLayout.Compute(
                topLeft.X,
                topLeft.Y,
                bottomLeft.X,
                bottomLeft.Y,
                GameScreen.AspectRatio);

            if (vitalsAlpha > 0.01f)
            {
                Color healthColor = snap.HealthNorm <= 0.20f
                    ? HealthCriticalColor
                    : (snap.HealthNorm <= 0.35f ? HealthWarningColor : HealthNormalColor);
                Color hungerColor = snap.HungerNorm <= 0.20f ? NeedCriticalColor : HungerNormalColor;
                Color thirstColor = snap.ThirstNorm <= 0.20f ? NeedCriticalColor : ThirstNormalColor;
                Color energyColor = snap.EnergyNorm <= 0.15f
                    ? NeedCriticalColor
                    : (snap.EnergyNorm <= 0.25f ? NeedWarningColor : EnergyNormalColor);

                // Top-left: 5 circular radial gauges (Health, Armor | Hunger, Thirst, Energy)
                DrawRadialGauge(layout.Health, snap.HealthNorm, healthColor, IconKind.Health, IconColor, snap.HealthNorm <= 0.20f, vitalsAlpha);
                DrawRadialGauge(layout.Armor, snap.ArmorNorm, ArmorFillColor, IconKind.Armor, snap.ArmorNorm <= 0.001f ? IconMutedColor : IconColor, false, vitalsAlpha);
                _canvas.DrawRect(layout.DividerX, layout.DividerTopY, 1.5f, layout.DividerHeight, ScaleAlpha(DividerLineColor, vitalsAlpha));
                DrawRadialGauge(layout.Hunger, snap.HungerNorm, hungerColor, IconKind.Hunger, IconColor, snap.HungerNorm <= 0.20f, vitalsAlpha);
                DrawRadialGauge(layout.Thirst, snap.ThirstNorm, thirstColor, IconKind.Thirst, IconColor, snap.ThirstNorm <= 0.20f, vitalsAlpha);
                DrawRadialGauge(layout.Energy, snap.EnergyNorm, energyColor, IconKind.Energy, IconColor, snap.EnergyNorm <= 0.15f, vitalsAlpha);
            }

            if (streetAlpha > 0.01f)
            {
                // Bottom-left above minimap: Engine & Fuel gauges (only while driving) + Street/Speedometer strip
                if (inVehicle)
                {
                    Color engineColor = vehSnap.EngineNorm <= 0.30f
                        ? NeedCriticalColor
                        : (vehSnap.EngineNorm <= 0.55f ? HealthWarningColor : EngineNormalColor);
                    Color fuelColor = vehSnap.FuelNorm <= 0.18f
                        ? NeedCriticalColor
                        : (vehSnap.FuelNorm <= 0.35f ? HealthWarningColor : FuelNormalColor);

                    DrawVehicleRadialPill(
                        layout.EnginePill,
                        vehSnap.EngineNorm,
                        engineColor,
                        IconKind.Engine,
                        "MESIN",
                        vehSnap.EnginePercent.ToString(CultureInfo.InvariantCulture) + "%",
                        vehSnap.EngineNorm <= 0.30f,
                        streetAlpha);

                    DrawVehicleRadialPill(
                        layout.FuelPill,
                        vehSnap.FuelNorm,
                        fuelColor,
                        IconKind.Fuel,
                        "BENSIN",
                        vehSnap.FuelPercent.ToString(CultureInfo.InvariantCulture) + "%",
                        vehSnap.FuelNorm <= 0.18f,
                        streetAlpha);
                }

                DrawStreetCompassStrip(layout.StreetStrip, VehicleHudSnapshot.FormatCompassHeading(heading), inVehicle, vehSnap, streetAlpha);
            }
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

        private void DrawStreetCompassStrip(HudBarRect strip, string compass, bool inVehicle, VehicleHudSnapshot vehSnap, float alpha)
        {
            Color bgCol = ScaleAlpha(UiColors.ShardHeaderBg, alpha);
            Color accentCol = ScaleAlpha(UiColors.Accent, alpha);
            Color onAccentCol = ScaleAlpha(UiColors.OnAccent, alpha);
            Color textCol = ScaleAlpha(UiColors.Text, alpha);
            Color mutedCol = ScaleAlpha(UiColors.TextMuted, alpha);

            // Borderless Sharp Shard header strip + 2px Hot Pink bottom rule
            _canvas.DrawRect(strip.X, strip.Y, strip.W, strip.H, bgCol);
            _canvas.DrawRect(strip.X, strip.Y + strip.H - 2f, strip.W, 2f, accentCol);

            // Compass chip on left
            const float chipW = 24f;
            const float chipH = 16f;
            float chipX = strip.X + 6f;
            float chipY = strip.Y + (strip.H - 2f - chipH) * 0.5f;
            _canvas.DrawRect(chipX, chipY, chipW, chipH, accentCol);
            _canvas.DrawTextCenteredY(
                compass,
                chipX + chipW * 0.5f,
                chipY,
                chipH,
                0.20f,
                onAccentCol,
                Alignment.Center,
                Font.ChaletComprimeCologne);

            float rightReservedW;
            if (inVehicle)
            {
                // Speedometer + Gear replaces Zone name while driving
                const float gearW = 18f;
                const float gearH = 16f;
                float gearX = strip.X + strip.W - 6f - gearW;
                float gearY = strip.Y + (strip.H - 2f - gearH) * 0.5f;
                _canvas.DrawRect(gearX, gearY, gearW, gearH, accentCol);
                _canvas.DrawTextCenteredY(
                    vehSnap.GearLabel,
                    gearX + gearW * 0.5f,
                    gearY,
                    gearH,
                    0.21f,
                    onAccentCol,
                    Alignment.Center,
                    Font.ChaletComprimeCologne);

                string unitText = "KM/H";
                float unitW = _canvas.MeasureTextWidth(unitText, 0.18f, Font.ChaletLondon);
                float unitRightX = gearX - 4f;
                _canvas.DrawTextCenteredY(
                    unitText,
                    unitRightX,
                    strip.Y,
                    strip.H - 2f,
                    0.18f,
                    mutedCol,
                    Alignment.Right,
                    Font.ChaletLondon);

                string speedText = vehSnap.SpeedKmh.ToString(CultureInfo.InvariantCulture);
                float speedW = _canvas.MeasureTextWidth(speedText, 0.28f, Font.ChaletComprimeCologne);
                float speedRightX = unitRightX - unitW - 3f;
                _canvas.DrawTextCenteredY(
                    speedText,
                    speedRightX,
                    strip.Y,
                    strip.H - 2f,
                    0.28f,
                    textCol,
                    Alignment.Right,
                    Font.ChaletComprimeCologne);

                rightReservedW = gearW + unitW + speedW + 22f;
            }
            else
            {
                string fittedZone = _canvas.FitTextWithEllipsis(_cachedZoneName, 92f, 0.20f, Font.ChaletLondon);
                float zoneW = _canvas.MeasureTextWidth(fittedZone, 0.20f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(
                    fittedZone,
                    strip.X + strip.W - 7f,
                    strip.Y,
                    strip.H - 2f,
                    0.20f,
                    mutedCol,
                    Alignment.Right,
                    Font.ChaletLondon);

                rightReservedW = zoneW + 16f;
            }

            // Street name on left beside compass chip
            float streetX = chipX + chipW + 6f;
            float maxStreetW = Math.Max(40f, strip.W - (streetX - strip.X) - rightReservedW);
            string fittedStreet = _canvas.FitTextWithEllipsis(_cachedStreetName, maxStreetW, 0.24f, Font.ChaletComprimeCologne);
            _canvas.DrawTextCenteredY(
                fittedStreet,
                streetX,
                strip.Y,
                strip.H - 2f,
                0.24f,
                textCol,
                Alignment.Left,
                Font.ChaletComprimeCologne);
        }

        private void DrawVehicleRadialPill(
            HudBarRect pill,
            float normalized,
            Color fillColor,
            IconKind icon,
            string label,
            string pctText,
            bool isCritical,
            float alpha)
        {
            float ringD = pill.H;
            float ringCx = pill.X + ringD * 0.5f;
            float ringCy = pill.Y + ringD * 0.5f;

            // Subtle borderless dark shard behind the label to the right of the circular ring
            float bodyX = ringCx;
            float bodyW = pill.W - ringD * 0.5f;
            _canvas.DrawRect(bodyX, pill.Y + 2f, bodyW, ringD - 4f, ScaleAlpha(UiColors.ShardHeaderBg, alpha));

            // Circular radial gauge on left end of pill
            DrawRadialGauge(
                new HudCircleSlot(ringCx, ringCy, ringD),
                normalized,
                fillColor,
                icon,
                isCritical ? UiColors.Warning : IconColor,
                isCritical,
                alpha);

            // Compact stacked label ("MESIN" / "BENSIN") + percentage
            float textX = pill.X + ringD + 6f;
            _canvas.DrawText(label, textX, pill.Y + 3f, 0.17f, ScaleAlpha(UiColors.TextMuted, alpha), Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(pctText, textX, pill.Y + 14f, 0.24f, ScaleAlpha(isCritical ? UiColors.Warning : UiColors.Text, alpha), Alignment.Left, Font.ChaletComprimeCologne);
        }

        private enum IconKind
        {
            Health = 0,
            Armor = 1,
            Hunger = 2,
            Thirst = 3,
            Energy = 4,
            Engine = 5,
            Fuel = 6
        }

        private void DrawRadialGauge(
            HudCircleSlot slot,
            float normalized,
            Color fillColor,
            IconKind icon,
            Color iconTint,
            bool isCritical,
            float alpha)
        {
            float cx = slot.CenterX;
            float cy = slot.CenterY;
            float d = slot.Diameter;

            // Smooth anti-aliased dark disc + clean recessed track
            _canvas.DrawTextureRotated(_ringBgPath, cx, cy, d, d, 0f, ScaleAlpha(Color.White, alpha), bypassThrottle: true);

            // Smooth anti-aliased clockwise progress arc from 12 o'clock using 180/90/30-degree arc sprites
            // (2 draws for 100%, max 4 draws for any angle — stays far below ScriptHookV's 64/texture/frame cap)
            float clamped = EvoVMath.ClampFloat(normalized, 0f, 1f);
            float totalDeg = clamped * 360f;
            if (totalDeg > 0.5f)
            {
                DrawRadialArc(cx, cy, d, totalDeg, ScaleAlpha(fillColor, alpha));
            }

            // Crisp full-bleed anti-aliased icon centered inside the disc
            float iconSize = d * IconDiameterScale;
            Color effectiveIconTint = ScaleAlpha(isCritical ? HealthCriticalColor : iconTint, alpha);
            _canvas.DrawTextureRotated(ResolveIconPath(icon), cx, cy, iconSize, iconSize, 0f, effectiveIconTint, bypassThrottle: true);
        }

        private void DrawRadialArc(float cx, float cy, float d, float totalDeg, Color fillColor)
        {
            if (totalDeg < 30f)
            {
                _canvas.DrawTextureRotated(_ringArc30Path, cx, cy, d, d, 0f, fillColor, bypassThrottle: true);
                return;
            }

            float cursor = 0f;
            while (totalDeg - cursor >= 180f - 0.01f)
            {
                _canvas.DrawTextureRotated(_ringArc180Path, cx, cy, d, d, cursor, fillColor, bypassThrottle: true);
                cursor += 180f;
            }

            if (totalDeg - cursor >= 90f - 0.01f)
            {
                _canvas.DrawTextureRotated(_ringArc90Path, cx, cy, d, d, cursor, fillColor, bypassThrottle: true);
                cursor += 90f;
            }

            while (totalDeg - cursor >= 30f - 0.01f)
            {
                _canvas.DrawTextureRotated(_ringArc30Path, cx, cy, d, d, cursor, fillColor, bypassThrottle: true);
                cursor += 30f;
            }

            if (totalDeg - cursor > 0.5f)
            {
                _canvas.DrawTextureRotated(_ringArc30Path, cx, cy, d, d, totalDeg - 30f, fillColor, bypassThrottle: true);
            }
        }

        private string ResolveIconPath(IconKind kind)
        {
            switch (kind)
            {
                case IconKind.Health: return _icoHealthPath;
                case IconKind.Armor: return _icoArmorPath;
                case IconKind.Hunger: return _icoHungerPath;
                case IconKind.Thirst: return _icoThirstPath;
                case IconKind.Energy: return _icoEnergyPath;
                case IconKind.Engine: return _icoEnginePath;
                case IconKind.Fuel: return _icoFuelPath;
                default: return _icoHealthPath;
            }
        }

        private float DrawSandboxTopRightHud(CharacterProfile activeProfile, int displayCash, WitnessStatusSnapshot crimeStatus, float moneyAlpha)
        {
            PointF topRight = SafeZone.TopRight;
            float rightX = topRight.X - RightMarginPx;
            float y = topRight.Y + TopMarginPx;

            const float shardH = 30f;
            const float shardGap = 3f;

            if (moneyAlpha > 0.01f)
            {
                string cashText = HudFormatter.FormatCash(displayCash);
                string bankText = HudFormatter.FormatCash(activeProfile != null ? activeProfile.BankBalance : 0);

                // Right shard: TUNAI (Cash)
                float tunaiLblW = _canvas.MeasureTextWidth("TUNAI", 0.19f, Font.ChaletLondon);
                float cashValW = _canvas.MeasureTextWidth(cashText, 0.36f, Font.ChaletComprimeCologne);
                float cashShardW = Math.Max(92f, 10f + tunaiLblW + 6f + cashValW + 10f);
                float cashX = rightX - cashShardW;

                _canvas.DrawRect(cashX, y, cashShardW, shardH, ScaleAlpha(UiColors.ShardHeaderBg, moneyAlpha));
                _canvas.DrawRect(cashX, y + shardH - 2f, cashShardW, 2f, ScaleAlpha(UiColors.Matcha, moneyAlpha));
                _canvas.DrawTextCenteredY("TUNAI", cashX + 10f, y, shardH - 2f, 0.19f, ScaleAlpha(UiColors.TextMuted, moneyAlpha), Alignment.Left, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(cashText, cashX + cashShardW - 10f, y - 1f, shardH - 2f, 0.36f, ScaleAlpha(UiColors.Success, moneyAlpha), Alignment.Right, Font.ChaletComprimeCologne);

                // Left shard: BANK
                float bankLblW = _canvas.MeasureTextWidth("BANK", 0.19f, Font.ChaletLondon);
                float bankValW = _canvas.MeasureTextWidth(bankText, 0.30f, Font.ChaletComprimeCologne);
                float bankShardW = Math.Max(86f, 10f + bankLblW + 6f + bankValW + 10f);
                float bankX = cashX - shardGap - bankShardW;

                _canvas.DrawRect(bankX, y, bankShardW, shardH, ScaleAlpha(UiColors.ShardBodyBg, moneyAlpha));
                _canvas.DrawRect(bankX, y + shardH - 2f, bankShardW, 2f, ScaleAlpha(DividerLineColor, moneyAlpha));
                _canvas.DrawTextCenteredY("BANK", bankX + 10f, y, shardH - 2f, 0.19f, ScaleAlpha(UiColors.TextMuted, moneyAlpha), Alignment.Left, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(bankText, bankX + bankShardW - 10f, y, shardH - 2f, 0.30f, ScaleAlpha(UiColors.Text, moneyAlpha), Alignment.Right, Font.ChaletComprimeCologne);
            }

            // Smoothly glide BOLO & EvoVToast upward to top-right when BANK | TUNAI fades out
            float nextY = y + (shardH + 8f) * moneyAlpha;

            // Contextual Dual-Shard BOLO / Witness indicator directly below money row (no SANDBOX badge)
            string boloLine = ResolveCachedBoloHudLine(crimeStatus);
            if (!string.IsNullOrEmpty(boloLine))
            {
                const float boloH = 24f;
                float boloY = nextY;
                bool isPursuit = crimeStatus.Phase == BoloPhase.HotPursuit;
                bool isWitness = crimeStatus.HasActiveWitness;
                string tagText = isPursuit ? "PURSUIT" : (isWitness ? "SAKSI" : "BOLO");
                Color tagBg = isPursuit
                    ? BoloRedTagBg
                    : ((isWitness || crimeStatus.CurrentAppearanceMatchesBolo) ? BoloAmberTagBg : UiColors.Matcha);
                Color bodyTextCol = isPursuit
                    ? UiColors.Warning
                    : (isWitness ? NeedWarningColor : UiColors.Text);

                float bodyW = Math.Min(280f, _canvas.MeasureTextWidth(boloLine, 0.22f, Font.ChaletLondon) + 18f);
                float tagW = _canvas.MeasureTextWidth(tagText, 0.22f, Font.ChaletComprimeCologne) + 14f;
                float bodyX = rightX - bodyW;
                float tagX = bodyX - shardGap - tagW;

                _canvas.DrawRect(tagX, boloY, tagW, boloH, tagBg);
                _canvas.DrawTextCenteredY(tagText, tagX + tagW * 0.5f, boloY, boloH, 0.22f, UiColors.OnAccent, Alignment.Center, Font.ChaletComprimeCologne);

                _canvas.DrawRect(bodyX, boloY, bodyW, boloH, UiColors.ShardBodyBg);
                string fittedBolo = _canvas.FitTextWithEllipsis(boloLine, bodyW - 14f, 0.22f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(fittedBolo, bodyX + 8f, boloY, boloH, 0.22f, bodyTextCol, Alignment.Left, Font.ChaletLondon);

                nextY = boloY + boloH + 8f;
            }

            return nextY;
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

        private void DrawContextPrompt(string contextPrompt)
        {
            if (string.IsNullOrEmpty(contextPrompt))
            {
                return;
            }

            if (!string.Equals(_contextPromptText.Text, contextPrompt, StringComparison.Ordinal))
            {
                _contextPromptText.Text = contextPrompt;
            }

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            _contextPromptText.Position = new PointF(screenW * 0.5f, 920f);
            _contextPromptText.Draw();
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
