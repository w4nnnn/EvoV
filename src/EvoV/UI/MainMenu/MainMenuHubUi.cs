using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    internal enum HubTab
    {
        Characters = 0,
        World = 1,
        Debug = 2
    }

    internal enum SettingsCategory
    {
        General = 0,
        WorldAi = 1,
        Mechanics = 2,
        DataDiagnostics = 3,
        DevInventory = 4
    }

    /// <summary>
    /// Dark Glass · Floating Dock F7 Sandbox Hub hosting the 2-Column Glass Character Grid
    /// (Opsi B) with Inspector and the Floating Glass Split Mod Settings view.
    /// </summary>
    internal sealed partial class MainMenuHubUi
    {
        private enum GenderFilter
        {
            All = 0,
            Male = 1,
            Female = 2
        }

        private const float ScrollDampingRate = 16f;
        private static readonly string[] FilterLabels = { "Semua", "Pria", "Wanita" };

        private static readonly Color ActiveMatchaWash = Color.FromArgb(42, 103, 156, 63);
        private static readonly Color ActiveDotHalo = Color.FromArgb(65, 124, 232, 117);
        private static readonly Color MonogramActiveBg = Color.FromArgb(40, 124, 232, 117);
        private static readonly Color MonogramActiveBorder = Color.FromArgb(135, 124, 232, 117);
        private static readonly Color MonogramIdleBg = Color.FromArgb(195, 22, 28, 24);
        private static readonly Color SessionPillBg = Color.FromArgb(36, 103, 156, 63);
        private static readonly Color SessionPillStoryBg = Color.FromArgb(165, 22, 28, 24);

        private readonly EvoVMainMenu _host;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly List<CachedProfileCard> _allProfiles = new List<CachedProfileCard>(16);
        private readonly List<CachedProfileCard> _filteredProfiles = new List<CachedProfileCard>(16);

        private bool _isOpen;
        private bool _radarHiddenByHub;
        private bool _waitAcceptRelease;
        private bool _inSettingsView;
        private SettingsCategory _activeCategory = SettingsCategory.General;
        private GenderFilter _genderFilter = GenderFilter.All;
        private string _selectedProfileId;
        private string _pendingDeleteProfileId;
        private bool _pendingResetConfirm;
        private bool _pendingClearInvConfirm;

        private float _targetSwitchScroll;
        private float _currentSwitchScroll;
        private int _lastSwitchScrollMs;
        private bool _draggingSwitchScroll;

        private float _targetSettingsScroll;
        private float _currentSettingsScroll;
        private int _lastSettingsScrollMs;
        private bool _draggingSettingsScroll;

        private bool _sandboxActive;
        private string _statusToast = string.Empty;
        private int _statusToastUntilMs;
        private Color _statusToastColor = UiColors.Success;

        public MainMenuHubUi(EvoVMainMenu host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
        }

        public bool IsOpen => _isOpen;

        public void Open(HubTab initialTab = HubTab.Characters)
        {
            _inSettingsView = initialTab != HubTab.Characters;
            if (initialTab == HubTab.World)
            {
                _activeCategory = SettingsCategory.WorldAi;
            }
            else if (initialTab == HubTab.Debug)
            {
                _activeCategory = SettingsCategory.DataDiagnostics;
            }
            else
            {
                _activeCategory = SettingsCategory.General;
            }

            ResetSwitchScroll();
            ResetSettingsScroll();
            _draggingSwitchScroll = false;
            _draggingSettingsScroll = false;
            _pendingDeleteProfileId = null;
            _pendingResetConfirm = false;
            _pendingClearInvConfirm = false;
            _statusToast = string.Empty;
            _statusToastUntilMs = 0;
            _waitAcceptRelease = true;
            _ui.ResetInputState();
            _overlaySession.ResetCache();
            RefreshProfiles();
            _isOpen = true;
            EvoVNatives.DisplayRadar(false);
            _radarHiddenByHub = true;
        }

        public void Close()
        {
            _isOpen = false;
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_host.OverlayBridge, EvoV.Overlay.OverlayMainMenuSnapshot.ClosedJson(_host.IsSandboxActive));
            if (_radarHiddenByHub)
            {
                EvoVNatives.DisplayRadar(true);
                _radarHiddenByHub = false;
            }
            _pendingDeleteProfileId = null;
            _pendingResetConfirm = false;
            _pendingClearInvConfirm = false;
            _draggingSwitchScroll = false;
            _draggingSettingsScroll = false;
            _ui.ResetInputState();
        }

        public void HandleEscape()
        {
            if (!_isOpen)
            {
                return;
            }

            if (_host.OverlayBridge != null && _host.OverlayBridge.HasConnectedClients)
            {
                Close();
                return;
            }

            if (_inSettingsView)
            {
                _inSettingsView = false;
                _pendingResetConfirm = false;
                _pendingClearInvConfirm = false;
                ResetSettingsScroll();
                return;
            }

            Close();
        }

        private void ResetSwitchScroll()
        {
            _targetSwitchScroll = 0f;
            _currentSwitchScroll = 0f;
            _lastSwitchScrollMs = 0;
        }

        private void ResetSettingsScroll()
        {
            _targetSettingsScroll = 0f;
            _currentSettingsScroll = 0f;
            _lastSettingsScrollMs = 0;
        }

        public void RefreshProfiles()
        {
            _allProfiles.Clear();

            IReadOnlyList<CharacterProfile> profiles = _host.ListProfiles();
            CharacterProfile active = _host.ActiveProfile;
            _sandboxActive = _host.IsSandboxActive;
            string lastId = _host.LastActiveProfileId;

            if (profiles != null)
            {
                for (int i = 0; i < profiles.Count; i++)
                {
                    CharacterProfile raw = profiles[i];
                    if (raw == null)
                    {
                        continue;
                    }

                    bool isActiveInSandbox = _sandboxActive &&
                        active != null &&
                        string.Equals(active.Id, raw.Id, StringComparison.OrdinalIgnoreCase);

                    CharacterProfile display = isActiveInSandbox ? active : raw;
                    bool isLastPlayed = !isActiveInSandbox &&
                        !_sandboxActive &&
                        !string.IsNullOrEmpty(lastId) &&
                        string.Equals(lastId, display.Id, StringComparison.OrdinalIgnoreCase);

                    string displayName = string.IsNullOrWhiteSpace(display.Name)
                        ? "Unnamed"
                        : display.Name.Trim();

                    _allProfiles.Add(new CachedProfileCard(
                        display,
                        displayName,
                        InventoryPalette.Cash(display.Cash),
                        InventoryPalette.Cash(display.BankBalance),
                        MainMenuHubMath.FormatProfileMetaLine(display),
                        isActiveInSandbox,
                        isLastPlayed));
                }
            }

            RebuildFilteredProfiles();

            if (!string.IsNullOrEmpty(_pendingDeleteProfileId) && FindCardById(_allProfiles, _pendingDeleteProfileId) < 0)
            {
                _pendingDeleteProfileId = null;
            }
        }

        public void UpdateAndDraw()
        {
            if (!_isOpen)
            {
                return;
            }

            if (TryUpdateReactOverlay())
            {
                return;
            }

            EvoVNatives.DisplayRadar(false);
            _radarHiddenByHub = true;
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                HandleEscape();
                return;
            }

            if (_inSettingsView)
            {
                DrawSettingsView();
            }
            else
            {
                DrawSwitchView();
            }
        }

        private void RebuildFilteredProfiles()
        {
            _filteredProfiles.Clear();
            for (int i = 0; i < _allProfiles.Count; i++)
            {
                CachedProfileCard card = _allProfiles[i];
                if (_genderFilter == GenderFilter.Male && card.Profile.Gender != CharacterGender.Male)
                {
                    continue;
                }

                if (_genderFilter == GenderFilter.Female && card.Profile.Gender != CharacterGender.Female)
                {
                    continue;
                }

                _filteredProfiles.Add(card);
            }

            if (_filteredProfiles.Count == 0)
            {
                _selectedProfileId = null;
                ResetSwitchScroll();
                return;
            }

            if (!string.IsNullOrEmpty(_selectedProfileId) && FindCardById(_filteredProfiles, _selectedProfileId) >= 0)
            {
                return;
            }

            int preferred = -1;
            for (int i = 0; i < _filteredProfiles.Count; i++)
            {
                if (_filteredProfiles[i].IsActiveInSandbox)
                {
                    preferred = i;
                    break;
                }

                if (preferred < 0 && _filteredProfiles[i].IsLastPlayed)
                {
                    preferred = i;
                }
            }

            _selectedProfileId = _filteredProfiles[preferred >= 0 ? preferred : 0].Profile.Id;
        }

        private static int FindCardById(List<CachedProfileCard> list, string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return -1;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Profile.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private void DrawSwitchView()
        {
            MainMenuLayout.SwitchBounds layout = MainMenuLayout.ComputeSwitchBounds(GameScreen.AspectRatio);

            UiKit.Backdrop(_ui, layout.ScreenW);

            if (DrawHubHeader(layout.Header, inSettings: false))
            {
                return;
            }

            DrawSwitchLeftGrid(layout);
            if (!_isOpen || _inSettingsView)
            {
                return;
            }

            DrawSwitchInspector(layout.Inspector);
        }

        private bool DrawHubHeader(InventoryUiLayout.RectF header, bool inSettings)
        {
            InventoryPalette.DrawGlassPanel(_ui, header.X, header.Y, header.W, header.H);

            const float backBtnH = 32f;
            float backBtnY = header.Y + (header.H - backBtnH) * 0.5f;
            if (UiKit.BackButton(_ui, header.X + 12f, backBtnY, backBtnH, out float backW, allowClick: !_waitAcceptRelease))
            {
                if (inSettings)
                {
                    _inSettingsView = false;
                    _pendingResetConfirm = false;
                    _pendingClearInvConfirm = false;
                    ResetSettingsScroll();
                }
                else
                {
                    Close();
                }

                return true;
            }

            float divX = header.X + 12f + backW + 8f;
            _ui.DrawRect(divX, header.Y + (header.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            const string brand = "EVOV SANDBOX";
            float brandX = divX + 14f;
            float brandW = _ui.MeasureTextWidth(brand, 0.34f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(brand, brandX, header.Y, header.H, 0.34f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Inline navigation tabs: KARAKTER | PENGATURAN.
            const float tabH = 30f;
            float tabY = header.Y + (header.H - tabH) * 0.5f;
            float tabX = brandX + brandW + 22f;

            if (DrawHeaderTab("KARAKTER", tabX, tabY, tabH, active: !inSettings, out float charTabW))
            {
                _inSettingsView = false;
                _pendingResetConfirm = false;
                _pendingClearInvConfirm = false;
                ResetSettingsScroll();
                return true;
            }

            tabX += charTabW + 8f;
            if (DrawHeaderTab("PENGATURAN", tabX, tabY, tabH, active: inSettings, out _))
            {
                _inSettingsView = true;
                _pendingDeleteProfileId = null;
                _pendingResetConfirm = false;
                _pendingClearInvConfirm = false;
                ResetSettingsScroll();
                return true;
            }

            // Right actions.
            const float btnH = 32f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;
            float rightCursor = header.Right - 14f;

            if (!inSettings)
            {
                const string newLabel = "+ KARAKTER";
                float newW = Math.Max(112f, _ui.MeasureTextWidth(newLabel, 0.21f, Font.ChaletLondon) + 26f);
                float newX = rightCursor - newW;
                bool newHover = _ui.Hit(newX, btnY, newW, btnH);
                _ui.DrawRect(newX, btnY, newW, btnH, newHover ? UiColors.AccentHover : UiColors.Accent);
                _ui.DrawTextCenteredY(newLabel, newX + newW * 0.5f, btnY, btnH, 0.21f, UiColors.OnAccent, Alignment.Center, Font.ChaletLondon);
                if (newHover && _ui.LeftJustPressed)
                {
                    Close();
                    _host.StartNewCharacter();
                    return true;
                }

                rightCursor = newX - 12f;
            }
            else
            {
                const string saveLabel = "SIMPAN";
                float saveW = Math.Max(88f, _ui.MeasureTextWidth(saveLabel, 0.21f, Font.ChaletLondon) + 24f);
                float saveX = rightCursor - saveW;
                if (DrawMenuButton(saveLabel, saveX, btnY, saveW, btnH, UiColors.Success, Color.FromArgb(255, 150, 244, 144), Color.FromArgb(255, 1, 58, 0), true))
                {
                    if (_host.SaveConfigNow())
                    {
                        ShowToast("TERSIMPAN", UiColors.Success);
                    }
                    else
                    {
                        ShowToast("GAGAL SIMPAN", UiColors.Warning);
                    }
                }

                rightCursor = saveX - 10f;

                if (!string.IsNullOrEmpty(_statusToast) && Game.GameTime <= _statusToastUntilMs)
                {
                    float toastW = _ui.MeasureTextWidth(_statusToast, 0.18f, Font.ChaletLondon) + 20f;
                    float toastX = rightCursor - toastW;
                    _ui.DrawRect(toastX, btnY + 3f, toastW, btnH - 6f, UiColors.GlassSlotBg);
                    _ui.DrawOutline(toastX, btnY + 3f, toastW, btnH - 6f, 1f, _statusToastColor);
                    _ui.DrawTextCenteredY(_statusToast, toastX + toastW * 0.5f, btnY + 3f, btnH - 6f, 0.18f, _statusToastColor, Alignment.Center, Font.ChaletLondon);
                    rightCursor = toastX - 10f;
                }
            }

            // Session status pill (SANDBOX AKTIF / MODE CERITA).
            string sessionText = _sandboxActive ? "SANDBOX AKTIF" : "MODE CERITA";
            float sessionTextW = _ui.MeasureTextWidth(sessionText, 0.18f, Font.ChaletLondon);
            float pillW = 24f + sessionTextW + 12f;
            float pillH = 26f;
            float pillX = rightCursor - pillW;
            float pillY = header.Y + (header.H - pillH) * 0.5f;

            _ui.DrawRect(pillX, pillY, pillW, pillH, _sandboxActive ? SessionPillBg : SessionPillStoryBg);
            _ui.DrawOutline(pillX, pillY, pillW, pillH, 1f, _sandboxActive ? MonogramActiveBorder : UiColors.GlassBorder);
            DrawStatusDot(pillX + 12f, pillY + pillH * 0.5f, active: _sandboxActive);
            _ui.DrawTextCenteredY(
                sessionText,
                pillX + 22f,
                pillY,
                pillH,
                0.18f,
                _sandboxActive ? UiColors.TextSecondary : UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            return false;
        }

        private bool DrawHeaderTab(string label, float x, float y, float h, bool active, out float width)
        {
            width = Math.Max(82f, _ui.MeasureTextWidth(label, 0.20f, Font.ChaletLondon) + 24f);
            bool hovered = _ui.Hit(x, y, width, h);

            if (active)
            {
                _ui.DrawRect(x, y, width, h, UiColors.AccentSoft);
                _ui.DrawRect(x, y + h - 2f, width, 2f, UiColors.Accent);
            }
            else if (hovered)
            {
                _ui.DrawRect(x, y, width, h, UiColors.SlotHover);
            }

            Color fg = active ? UiColors.Text : (hovered ? UiColors.Text : UiColors.TextMuted);
            _ui.DrawTextCenteredY(label, x + width * 0.5f, y, h, 0.20f, fg, Alignment.Center, Font.ChaletLondon);
            return !active && hovered && _ui.LeftJustPressed;
        }

        private void DrawSwitchLeftGrid(MainMenuLayout.SwitchBounds layout)
        {
            InventoryUiLayout.RectF panel = layout.LeftPanel;
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

            float topX = layout.GridArea.X;
            float topW = layout.ScrollTrack.Right - topX;
            float topY = panel.Y + 14f;
            const float topH = 30f;

            string countLabel = _filteredProfiles.Count == 1
                ? "1 KARAKTER CUSTOM"
                : $"{_filteredProfiles.Count} KARAKTER CUSTOM";
            _ui.DrawTextCenteredY(countLabel, topX, topY, topH, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Right side of panel header: Gender filter pills (Semua | Pria | Wanita).
            float fx = topX + topW;
            for (int i = FilterLabels.Length - 1; i >= 0; i--)
            {
                string label = FilterLabels[i];
                float pw = Math.Max(52f, _ui.MeasureTextWidth(label, 0.19f, Font.ChaletLondon) + 20f);
                fx -= pw;
                bool active = (int)_genderFilter == i;
                bool hover = _ui.Hit(fx, topY + 2f, pw, 26f);

                Color bg = active
                    ? UiColors.Accent
                    : (hover ? UiColors.SlotHover : UiColors.GlassSlotBg);
                Color fg = active
                    ? UiColors.OnAccent
                    : (hover ? UiColors.Text : UiColors.TextSecondary);

                _ui.DrawRect(fx, topY + 2f, pw, 26f, bg);
                if (!active)
                {
                    _ui.DrawOutline(fx, topY + 2f, pw, 26f, 1f, hover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
                }

                _ui.DrawTextCenteredY(label, fx + pw * 0.5f, topY + 2f, 26f, 0.19f, fg, Alignment.Center, Font.ChaletLondon);

                if (hover && _ui.LeftJustPressed && !active)
                {
                    _genderFilter = (GenderFilter)i;
                    ResetSwitchScroll();
                    _pendingDeleteProfileId = null;
                    RebuildFilteredProfiles();
                }

                fx -= 6f;
            }

            UiKit.Divider(_ui, topX, topY + topH + 4f, topW, 1f, UiColors.Divider);

            InventoryUiLayout.RectF grid = layout.GridArea;
            if (_filteredProfiles.Count == 0)
            {
                _ui.DrawText("BELUM ADA KARAKTER", grid.X + grid.W * 0.5f, grid.Y + 46f, 0.34f, UiColors.Text, Alignment.Center, Font.ChaletComprimeCologne);
                _ui.DrawText("Klik '+ KARAKTER' di pojok kanan atas untuk membuat karakter baru.", grid.X + grid.W * 0.5f, grid.Y + 86f, 0.21f, UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
                return;
            }

            int totalRows = (_filteredProfiles.Count + MainMenuLayout.SwitchGridCols - 1) / MainMenuLayout.SwitchGridCols;
            int maxScroll = Math.Max(0, totalRows - MainMenuLayout.SwitchVisibleRows);

            bool pointerOver = _ui.Hit(grid.X, grid.Y, layout.ScrollTrack.Right - grid.X, grid.H);
            if (maxScroll > 0 && pointerOver)
            {
                if (_ui.ScrollUp)
                {
                    _targetSwitchScroll = Math.Max(0f, _targetSwitchScroll - 0.85f);
                }
                else if (_ui.ScrollDown)
                {
                    _targetSwitchScroll = Math.Min(maxScroll, _targetSwitchScroll + 0.85f);
                }
            }

            _targetSwitchScroll = EvoVMath.ClampFloat(_targetSwitchScroll, 0f, maxScroll);
            int nowMs = Game.GameTime;
            float dt = _lastSwitchScrollMs > 0 ? (nowMs - _lastSwitchScrollMs) / 1000f : 0.016f;
            _lastSwitchScrollMs = nowMs;
            _currentSwitchScroll = _draggingSwitchScroll
                ? _targetSwitchScroll
                : InventoryUiLayout.StepSmoothScroll(_currentSwitchScroll, _targetSwitchScroll, dt, ScrollDampingRate);

            float tileW = layout.TileW;
            float tileH = layout.TileH;
            float gap = layout.TileGap;
            float rowPitch = tileH + gap;
            int firstRow = Math.Max(0, (int)Math.Floor(_currentSwitchScroll));
            int lastRow = Math.Min(totalRows - 1, (int)Math.Ceiling(_currentSwitchScroll + MainMenuLayout.SwitchVisibleRows));
            bool cardClicked = false;

            for (int row = firstRow; row <= lastRow; row++)
            {
                float naturalY = grid.Y + (row - _currentSwitchScroll) * rowPitch;
                InventoryUiLayout.ComputeClippedRowVisuals(
                    naturalY,
                    tileH,
                    grid.Y,
                    grid.Bottom,
                    out float clippedY,
                    out float clippedH,
                    out float alpha,
                    out bool drawContent);

                if (clippedH <= 2f || alpha <= 0.02f)
                {
                    continue;
                }

                for (int col = 0; col < MainMenuLayout.SwitchGridCols; col++)
                {
                    int idx = row * MainMenuLayout.SwitchGridCols + col;
                    if (idx >= _filteredProfiles.Count)
                    {
                        break;
                    }

                    float tx = grid.X + col * (tileW + gap);
                    CachedProfileCard card = _filteredProfiles[idx];
                    bool selected = string.Equals(card.Profile.Id, _selectedProfileId, StringComparison.OrdinalIgnoreCase);
                    bool hover = drawContent && _ui.Hit(tx, clippedY, tileW, clippedH);

                    // Base glass tile fill.
                    Color baseFill = selected
                        ? UiColors.SlotActive
                        : (hover ? UiColors.SlotHover : UiColors.GlassSlotBg);
                    _ui.DrawRect(tx, clippedY, tileW, clippedH, WithAlpha(baseFill, alpha));

                    // Style C: soft matcha tint wash for active sandbox character.
                    if (card.IsActiveInSandbox)
                    {
                        _ui.DrawRect(tx, clippedY, tileW, clippedH, WithAlpha(ActiveMatchaWash, alpha));
                    }

                    Color border = selected
                        ? UiColors.Accent
                        : (hover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
                    _ui.DrawOutline(tx, clippedY, tileW, clippedH, selected ? 1.5f : 1f, WithAlpha(border, alpha));

                    if (drawContent)
                    {
                        const float cPad = 12f;
                        const float monoSize = 36f;
                        string initial = string.IsNullOrEmpty(card.Name) ? "?" : card.Name.Substring(0, 1).ToUpperInvariant();
                        DrawMonogramBadge(tx + cPad, naturalY + cPad, monoSize, initial, card.IsActiveInSandbox, alpha);

                        // Top-right indicator: Style C green halo dot for active, subtle tag for last played.
                        if (card.IsActiveInSandbox)
                        {
                            DrawStatusDot(tx + tileW - cPad - 6f, naturalY + cPad + 8f, active: true, alpha: alpha);
                        }
                        else if (card.IsLastPlayed)
                        {
                            _ui.DrawText(
                                "TERAKHIR",
                                tx + tileW - cPad,
                                naturalY + cPad + 2f,
                                0.16f,
                                WithAlpha(UiColors.TextMuted, alpha),
                                Alignment.Right,
                                Font.ChaletLondon);
                        }

                        // Name + gender/HP metadata.
                        float nameY = naturalY + cPad + monoSize + 10f;
                        string fittedName = _ui.FitTextWithEllipsis(card.Name, tileW - cPad * 2f, 0.24f, Font.ChaletLondon);
                        _ui.DrawText(fittedName, tx + cPad, nameY, 0.24f, WithAlpha(UiColors.Text, alpha), Alignment.Left, Font.ChaletLondon);

                        string genderShort = card.Profile.Gender == CharacterGender.Female ? "WANITA" : "PRIA";
                        string subLine = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} - HP {1}",
                            genderShort,
                            card.Profile.Health);
                        _ui.DrawText(subLine, tx + cPad, nameY + 21f, 0.17f, WithAlpha(UiColors.TextMuted, alpha), Alignment.Left, Font.ChaletLondon);

                        // Bottom hairline + Cash (left) & Bank (right).
                        float footerY = naturalY + tileH - 30f;
                        UiKit.Divider(_ui, tx + cPad, footerY - 4f, tileW - cPad * 2f, 1f, WithAlpha(UiColors.Divider, alpha));
                        _ui.DrawText(card.CashText, tx + cPad, footerY + 2f, 0.21f, WithAlpha(UiColors.Success, alpha), Alignment.Left, Font.ChaletLondon);
                        _ui.DrawText(card.BankText, tx + tileW - cPad, footerY + 4f, 0.17f, WithAlpha(UiColors.TextMuted, alpha), Alignment.Right, Font.ChaletLondon);

                        if (hover && _ui.LeftJustPressed)
                        {
                            _selectedProfileId = card.Profile.Id;
                            _pendingDeleteProfileId = null;
                            cardClicked = true;
                        }
                    }
                }
            }

            if (_ui.LeftJustPressed && !cardClicked && _ui.Hit(grid.X, grid.Y, grid.W, grid.H))
            {
                _pendingDeleteProfileId = null;
            }

            DrawSmoothScrollbar(
                layout.ScrollTrack,
                ref _targetSwitchScroll,
                ref _currentSwitchScroll,
                totalRows,
                MainMenuLayout.SwitchVisibleRows,
                ref _draggingSwitchScroll);
        }

        private void DrawSwitchInspector(InventoryUiLayout.RectF insp)
        {
            InventoryPalette.DrawGlassPanel(_ui, insp.X, insp.Y, insp.W, insp.H);

            const float pad = 20f;
            float innerX = insp.X + pad;
            float innerW = insp.W - pad * 2f;
            float curY = insp.Y + pad;

            int selIdx = FindCardById(_filteredProfiles, _selectedProfileId);
            if (selIdx < 0)
            {
                _ui.DrawText("PILIH KARAKTER", innerX, curY + 6f, 0.20f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Tidak Ada Karakter", innerX, curY + 28f, 0.40f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
                UiKit.Divider(_ui, innerX, curY + 72f, innerW, 1f, UiColors.Divider);
                _ui.DrawWrappedText("Buat karakter custom baru lewat tombol '+ KARAKTER' di pojok kanan atas untuk mulai bermain di Sandbox.", innerX, curY + 90f, innerW, 0.22f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
                return;
            }

            CachedProfileCard card = _filteredProfiles[selIdx];

            // Clean typographic hero header (no giant empty outline box).
            const float heroMonoSize = 56f;
            string initial = string.IsNullOrEmpty(card.Name) ? "?" : card.Name.Substring(0, 1).ToUpperInvariant();
            DrawMonogramBadge(innerX, curY, heroMonoSize, initial, card.IsActiveInSandbox, 1f);

            float textX = innerX + heroMonoSize + 14f;
            float textMaxW = Math.Max(80f, innerW - heroMonoSize - 14f);
            string fittedName = _ui.FitTextWithEllipsis(card.Name, textMaxW, 0.44f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedName, textX, curY + 2f, 0.44f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            string genderText = card.Profile.Gender == CharacterGender.Female ? "WANITA" : "PRIA";
            string statusSub = card.IsActiveInSandbox
                ? "SEDANG AKTIF"
                : (card.IsLastPlayed ? "TERAKHIR DIMAINKAN" : "SIAP DIPAKAI");
            float subY = curY + 36f;
            _ui.DrawText(genderText, textX, subY, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            float genderW = _ui.MeasureTextWidth(genderText, 0.18f, Font.ChaletLondon);
            DrawStatusDot(textX + genderW + 12f, subY + 8f, active: card.IsActiveInSandbox);
            _ui.DrawText(
                statusSub,
                textX + genderW + 22f,
                subY,
                0.18f,
                card.IsActiveInSandbox ? UiColors.Success : UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            // Borderless 3-column stat strip (TUNAI | BANK | KONDISI).
            float stripTopY = curY + heroMonoSize + 18f;
            UiKit.Divider(_ui, innerX, stripTopY, innerW, 1f, UiColors.Divider);

            float statY = stripTopY + 14f;
            float colW = innerW / 3f;
            string condVal = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", card.Profile.Health, card.Profile.Armor);

            DrawInspectorStatCol(innerX, statY, colW - 6f, "TUNAI", card.CashText, UiColors.Success);
            _ui.DrawRect(innerX + colW - 2f, statY + 4f, 1f, 38f, UiColors.Divider);

            DrawInspectorStatCol(innerX + colW + 6f, statY, colW - 8f, "BANK", card.BankText, UiColors.Text);
            _ui.DrawRect(innerX + colW * 2f - 2f, statY + 4f, 1f, 38f, UiColors.Divider);

            DrawInspectorStatCol(innerX + colW * 2f + 6f, statY, colW - 6f, "HP / AP", condVal, UiColors.Text);

            float metaTopY = statY + 56f;
            UiKit.Divider(_ui, innerX, metaTopY, innerW, 1f, UiColors.Divider);

            // Borderless metadata rows.
            int deaths = card.Profile.Stats != null ? card.Profile.Stats.Deaths : 0;
            DrawInspectorMetaRow(innerX, metaTopY + 10f, innerW, "Riwayat Kematian", $"{deaths} Kematian");
            UiKit.Divider(_ui, innerX, metaTopY + 44f, innerW, 1f, UiColors.Divider);

            DrawInspectorMetaRow(innerX, metaTopY + 54f, innerW, "Status Sesi", _sandboxActive ? "Mode Sandbox" : "Mode Cerita");
            UiKit.Divider(_ui, innerX, metaTopY + 88f, innerW, 1f, UiColors.Divider);

            // Bottom action buttons anchored cleanly at inspector bottom.
            const float secH = 36f;
            float secY = insp.Bottom - pad - secH;
            const float primH = 42f;
            float primY = secY - 10f - primH;

            if (card.IsActiveInSandbox)
            {
                if (DrawMenuButton("KELUAR SANDBOX", innerX, primY, innerW, primH, UiColors.Destructive, UiColors.DestructiveHover, UiColors.OnDestructive, true))
                {
                    Close();
                    _host.ExitSandbox();
                    return;
                }
            }
            else
            {
                string ctaLabel = _sandboxActive ? "SWITCH SEKARANG" : "MASUK SANDBOX";
                if (DrawMenuButton(ctaLabel, innerX, primY, innerW, primH, UiColors.Success, Color.FromArgb(255, 150, 244, 144), Color.FromArgb(255, 1, 58, 0), true))
                {
                    _pendingDeleteProfileId = null;
                    Close();
                    _host.ActivateProfile(card.Profile);
                    return;
                }
            }

            float secW = (innerW - 8f) * 0.5f;
            bool canEdit = card.IsActiveInSandbox;
            if (DrawMenuButton("EDIT PENAMPILAN", innerX, secY, secW, secH, UiColors.GlassSlotBg, UiColors.SlotHover, UiColors.Text, canEdit))
            {
                Close();
                _host.OpenEditAppearance();
                return;
            }

            bool isPendingDel = !card.IsActiveInSandbox &&
                !string.IsNullOrEmpty(_pendingDeleteProfileId) &&
                string.Equals(_pendingDeleteProfileId, card.Profile.Id, StringComparison.OrdinalIgnoreCase);

            if (card.IsActiveInSandbox)
            {
                DrawMenuButton("SEDANG AKTIF", innerX + secW + 8f, secY, secW, secH, UiColors.DisabledBg, UiColors.DisabledBg, UiColors.DisabledFg, false);
            }
            else if (isPendingDel)
            {
                if (DrawMenuButton("KONFIRMASI?", innerX + secW + 8f, secY, secW, secH, UiColors.Destructive, UiColors.DestructiveHover, UiColors.OnDestructive, true))
                {
                    _pendingDeleteProfileId = null;
                    if (_host.DeleteProfile(card.Profile))
                    {
                        RefreshProfiles();
                    }
                }
            }
            else if (DrawMenuButton("HAPUS", innerX + secW + 8f, secY, secW, secH, UiColors.GlassSlotBg, UiColors.DestructiveHover, UiColors.TextSecondary, true))
            {
                _pendingDeleteProfileId = card.Profile.Id;
            }
        }

        private void DrawInspectorStatCol(float x, float y, float maxW, string label, string value, Color valueColor)
        {
            _ui.DrawText(label, x, y, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            string fitted = _ui.FitTextWithEllipsis(value, maxW, 0.25f, Font.ChaletLondon);
            _ui.DrawText(fitted, x, y + 19f, 0.25f, valueColor, Alignment.Left, Font.ChaletLondon);
        }

        private void DrawInspectorMetaRow(float x, float y, float w, string label, string value)
        {
            _ui.DrawText(label, x, y + 4f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(value, x + w, y + 4f, 0.20f, UiColors.Text, Alignment.Right, Font.ChaletLondon);
        }

        private void DrawMonogramBadge(float x, float y, float size, string initial, bool isActive, float alpha)
        {
            Color bg = isActive ? MonogramActiveBg : MonogramIdleBg;
            Color border = isActive ? MonogramActiveBorder : UiColors.GlassBorder;
            Color fg = isActive ? UiColors.Success : UiColors.Text;

            _ui.DrawRect(x, y, size, size, WithAlpha(bg, alpha));
            _ui.DrawOutline(x, y, size, size, 1f, WithAlpha(border, alpha));

            float fontScale = size >= 50f ? 0.50f : 0.36f;
            _ui.DrawTextCenteredY(initial, x + size * 0.5f, y, size, fontScale, WithAlpha(fg, alpha), Alignment.Center, Font.ChaletComprimeCologne);
        }

        private void DrawStatusDot(float cx, float cy, bool active, float alpha = 1f)
        {
            if (active)
            {
                _ui.DrawRect(cx - 6f, cy - 6f, 12f, 12f, WithAlpha(ActiveDotHalo, alpha));
                _ui.DrawRect(cx - 3f, cy - 3f, 6f, 6f, WithAlpha(UiColors.Success, alpha));
            }
            else
            {
                _ui.DrawRect(cx - 3f, cy - 3f, 6f, 6f, WithAlpha(UiColors.TextMuted, alpha));
            }
        }

        private bool DrawMenuButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? UiColors.DisabledBg : (hovered ? hover : normal);
            Color textCol = !enabled ? UiColors.DisabledFg : fg;
            bool drawBorder = !enabled || bg == UiColors.GlassSlotBg || bg == UiColors.Slot || bg == UiColors.SlotHover;

            _ui.DrawRect(x, y, w, h, bg);
            if (drawBorder)
            {
                _ui.DrawOutline(x, y, w, h, 1f, hovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            }

            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.21f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.21f, textCol, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private void DrawSmoothScrollbar(
            InventoryUiLayout.RectF track,
            ref float targetScroll,
            ref float currentScroll,
            int totalRows,
            int visibleRows,
            ref bool dragging)
        {
            int maxScroll = Math.Max(0, totalRows - visibleRows);
            _ui.DrawRect(track.X, track.Y, track.W, track.H, UiColors.EmptySlot);

            if (maxScroll <= 0)
            {
                dragging = false;
                return;
            }

            var (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumbSmooth(track.Y, track.H, currentScroll, totalRows, visibleRows);
            bool trackHit = _ui.Hit(track.X - 5f, track.Y, track.W + 10f, track.H);
            if (trackHit && _ui.LeftJustPressed)
            {
                dragging = true;
            }

            if (!_ui.LeftPressed)
            {
                dragging = false;
            }

            if (dragging)
            {
                float usableH = Math.Max(1f, track.H - thumbH);
                float norm = EvoVMath.ClampFloat((_ui.Cursor.Y - track.Y - thumbH * 0.5f) / usableH, 0f, 1f);
                targetScroll = norm * maxScroll;
                currentScroll = targetScroll;
                (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumbSmooth(track.Y, track.H, currentScroll, totalRows, visibleRows);
            }

            _ui.DrawRect(track.X, thumbY, track.W, thumbH, (dragging || trackHit) ? UiColors.AccentHover : UiColors.Accent);
        }

        private static Color WithAlpha(Color color, float factor)
        {
            if (factor >= 0.999f)
            {
                return color;
            }

            int a = (int)Math.Round(color.A * EvoVMath.ClampFloat(factor, 0f, 1f));
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), color.R, color.G, color.B);
        }

        private void ShowToast(string message, Color color)
        {
            _statusToast = message ?? string.Empty;
            _statusToastColor = color;
            _statusToastUntilMs = Game.GameTime + 2400;
        }

        private readonly struct CachedProfileCard
        {
            public CachedProfileCard(
                CharacterProfile profile,
                string name,
                string cashText,
                string bankText,
                string metaText,
                bool isActiveInSandbox,
                bool isLastPlayed)
            {
                Profile = profile;
                Name = name;
                CashText = cashText;
                BankText = bankText;
                MetaText = metaText;
                IsActiveInSandbox = isActiveInSandbox;
                IsLastPlayed = isLastPlayed;
            }

            public CharacterProfile Profile { get; }
            public string Name { get; }
            public string CashText { get; }
            public string BankText { get; }
            public string MetaText { get; }
            public bool IsActiveInSandbox { get; }
            public bool IsLastPlayed { get; }
        }
    }
}
