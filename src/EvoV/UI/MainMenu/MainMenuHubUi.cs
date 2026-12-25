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
    /// Translucent Matcha Noir &amp; Hot Pink F7 menu hosting the Character Switch hub
    /// (docs/referensi-ui/switch_pengaturan_tombol_pojok.html) and the corner-triggered
    /// Mod Settings panel (docs/referensi-ui/pengaturan_mod.html).
    /// </summary>
    internal sealed partial class MainMenuHubUi
    {
        private enum GenderFilter
        {
            All = 0,
            Male = 1,
            Female = 2
        }

        private static readonly string[] FilterLabels = { "Semua", "Pria", "Wanita" };

        private readonly EvoVMainMenu _host;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly List<CachedProfileCard> _allProfiles = new List<CachedProfileCard>(16);
        private readonly List<CachedProfileCard> _filteredProfiles = new List<CachedProfileCard>(16);

        private bool _isOpen;
        private bool _waitAcceptRelease;
        private bool _inSettingsView;
        private SettingsCategory _activeCategory = SettingsCategory.General;
        private GenderFilter _genderFilter = GenderFilter.All;
        private string _selectedProfileId;
        private string _pendingDeleteProfileId;
        private bool _pendingResetConfirm;
        private bool _pendingClearInvConfirm;
        private int _switchScrollRow;
        private int _settingsScrollOffset;
        private bool _draggingSwitchScroll;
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

            _switchScrollRow = 0;
            _settingsScrollOffset = 0;
            _draggingSwitchScroll = false;
            _draggingSettingsScroll = false;
            _pendingDeleteProfileId = null;
            _pendingResetConfirm = false;
            _pendingClearInvConfirm = false;
            _statusToast = string.Empty;
            _statusToastUntilMs = 0;
            _waitAcceptRelease = true;
            _ui.ResetInputState();
            RefreshProfiles();
            _isOpen = true;
        }

        public void Close()
        {
            _isOpen = false;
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

            if (_inSettingsView)
            {
                _inSettingsView = false;
                _pendingResetConfirm = false;
                _pendingClearInvConfirm = false;
                _settingsScrollOffset = 0;
                return;
            }

            Close();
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
                _switchScrollRow = 0;
                return;
            }

            if (!string.IsNullOrEmpty(_selectedProfileId) && FindCardById(_filteredProfiles, _selectedProfileId) >= 0)
            {
                return;
            }

            // Prefer active sandbox character, then last-played, then first item.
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

            // Translucent dark-glass backdrop & card shell.
            UiKit.Backdrop(_ui, layout.ScreenW);
            UiKit.Card(
                _ui,
                layout.Card.X,
                layout.Card.Y,
                layout.Card.W,
                layout.Card.H,
                new UiCardProps(background: UiColors.Bg, borderColor: UiColors.OutlineVariant, borderThickness: 1f));

            if (DrawSwitchHeader(layout.Header))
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

        private bool DrawSwitchHeader(InventoryUiLayout.RectF header)
        {
            const float btnH = 34f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;

            // Left: "< Kembali" button.
            float kembaliW = _ui.MeasureTextWidth("Kembali", 0.27f, Font.ChaletComprimeCologne);
            float backW = 14f + 10f + kembaliW + 14f;
            bool backHover = _ui.Hit(header.X, btnY, backW, btnH);
            Color backFg = backHover ? UiColors.Accent : UiColors.Text;
            UiKit.Card(
                _ui,
                header.X,
                btnY,
                backW,
                btnH,
                new UiCardProps(
                    background: backHover ? UiColors.SlotHover : UiColors.Surface,
                    borderColor: backHover ? UiColors.Accent : UiColors.OutlineVariant,
                    borderThickness: 1f));
            UiKit.ChevronLeft(_ui, header.X + 8f, btnY + (btnH - 11f) * 0.5f, backFg);
            _ui.DrawTextCenteredY("Kembali", header.X + 22f, btnY, btnH, 0.27f, backFg, Alignment.Left, Font.ChaletComprimeCologne);
            if (backHover && _ui.LeftJustPressed)
            {
                Close();
                return true;
            }

            // Right: "+ Karakter Baru" + Corner "[ * Pengaturan Mod ]".
            const string settingsLabel = "PENGATURAN MOD";
            float settingsTextW = _ui.MeasureTextWidth(settingsLabel, 0.21f, Font.ChaletLondon);
            float settingsW = 24f + settingsTextW + 16f;
            float settingsX = header.Right - settingsW;
            bool settingsHover = _ui.Hit(settingsX, btnY, settingsW, btnH);
            UiKit.Card(
                _ui,
                settingsX,
                btnY,
                settingsW,
                btnH,
                new UiCardProps(
                    background: settingsHover ? UiColors.SlotHover : UiColors.Surface,
                    borderColor: settingsHover ? UiColors.Success : Color.FromArgb(145, 124, 232, 117),
                    borderThickness: 1f));
            DrawGearGlyph(settingsX + 10f, btnY + (btnH - 12f) * 0.5f, UiColors.Success);
            _ui.DrawTextCenteredY(settingsLabel, settingsX + 28f, btnY, btnH, 0.21f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            if (settingsHover && _ui.LeftJustPressed)
            {
                _inSettingsView = true;
                _settingsScrollOffset = 0;
                _pendingResetConfirm = false;
                _pendingDeleteProfileId = null;
                return true;
            }

            const string newLabel = "+ KARAKTER BARU";
            float newW = _ui.MeasureTextWidth(newLabel, 0.21f, Font.ChaletLondon) + 22f;
            float newX = settingsX - 10f - newW;
            if (UiKit.Button(_ui, newX, btnY, newW, btnH, newLabel, new UiButtonProps(variant: UiVariant.Accent, size: UiSize.Sm)))
            {
                Close();
                _host.StartNewCharacter();
                return true;
            }

            return false;
        }

        private void DrawSwitchLeftGrid(MainMenuLayout.SwitchBounds layout)
        {
            InventoryUiLayout.RectF panel = layout.LeftPanel;
            UiKit.Card(
                _ui,
                panel.X,
                panel.Y,
                panel.W,
                panel.H,
                new UiCardProps(background: UiColors.Surface, borderColor: UiColors.OutlineVariant, borderThickness: 1f));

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
                float pw = _ui.MeasureTextWidth(label, 0.19f, Font.ChaletLondon) + 18f;
                fx -= pw;
                bool active = (int)_genderFilter == i;
                bool hover = _ui.Hit(fx, topY + 2f, pw, 26f);

                Color bg = active
                    ? UiColors.SlotActive
                    : (hover ? UiColors.SlotHover : UiColors.BgSolid);
                Color border = active ? UiColors.Accent : (hover ? UiColors.Outline : UiColors.OutlineVariant);
                Color fg = active ? UiColors.Accent : UiColors.TextSecondary;

                UiKit.Card(_ui, fx, topY + 2f, pw, 26f, new UiCardProps(background: bg, borderColor: border, borderThickness: 1f));
                _ui.DrawTextCenteredY(label, fx + pw * 0.5f, topY + 2f, 26f, 0.19f, fg, Alignment.Center, Font.ChaletLondon);

                if (hover && _ui.LeftJustPressed && !active)
                {
                    _genderFilter = (GenderFilter)i;
                    _switchScrollRow = 0;
                    _pendingDeleteProfileId = null;
                    RebuildFilteredProfiles();
                }

                fx -= 6f;
            }

            UiKit.Divider(_ui, topX, topY + topH + 4f, topW, 1f, UiColors.OutlineVariant);

            InventoryUiLayout.RectF grid = layout.GridArea;
            if (_filteredProfiles.Count == 0)
            {
                UiKit.Card(_ui, grid.X, grid.Y, grid.W, 140f, new UiCardProps(background: UiColors.BgSolid, borderColor: UiColors.OutlineVariant, borderThickness: 1f));
                _ui.DrawText("BELUM ADA KARAKTER", grid.X + grid.W * 0.5f, grid.Y + 34f, 0.34f, UiColors.Text, Alignment.Center, Font.ChaletComprimeCologne);
                _ui.DrawText("Klik '+ KARAKTER BARU' di pojok atas untuk membuat karakter.", grid.X + grid.W * 0.5f, grid.Y + 76f, 0.22f, UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
                return;
            }

            int totalRows = (_filteredProfiles.Count + MainMenuLayout.SwitchGridCols - 1) / MainMenuLayout.SwitchGridCols;
            int maxScroll = Math.Max(0, totalRows - MainMenuLayout.SwitchVisibleRows);

            bool pointerOver = _ui.Hit(grid.X, grid.Y, layout.ScrollTrack.Right - grid.X, grid.H);
            if (maxScroll > 0 && pointerOver)
            {
                if (_ui.ScrollUp)
                {
                    _switchScrollRow = Math.Max(0, _switchScrollRow - 1);
                }
                else if (_ui.ScrollDown)
                {
                    _switchScrollRow = Math.Min(maxScroll, _switchScrollRow + 1);
                }
            }

            _switchScrollRow = InventoryUiLayout.ClampScrollRow(
                _switchScrollRow,
                _filteredProfiles.Count,
                MainMenuLayout.SwitchGridCols,
                MainMenuLayout.SwitchVisibleRows);

            int startIdx = _switchScrollRow * MainMenuLayout.SwitchGridCols;
            int visibleSlots = MainMenuLayout.SwitchGridCols * MainMenuLayout.SwitchVisibleRows;
            float tile = layout.TileSize;
            float gap = layout.TileGap;
            bool deletePendingUntouched = false;

            for (int cell = 0; cell < visibleSlots; cell++)
            {
                int idx = startIdx + cell;
                if (idx >= _filteredProfiles.Count)
                {
                    break;
                }

                int col = cell % MainMenuLayout.SwitchGridCols;
                int row = cell / MainMenuLayout.SwitchGridCols;
                float tx = grid.X + col * (tile + gap);
                float ty = grid.Y + row * (tile + gap);

                CachedProfileCard card = _filteredProfiles[idx];
                bool selected = string.Equals(card.Profile.Id, _selectedProfileId, StringComparison.OrdinalIgnoreCase);
                bool hover = _ui.Hit(tx, ty, tile, tile);

                Color fill = selected
                    ? UiColors.SlotActive
                    : (hover ? UiColors.SlotHover : UiColors.Slot);
                Color border = selected
                    ? UiColors.Accent
                    : (hover ? UiColors.Outline : UiColors.OutlineVariant);

                UiKit.Card(_ui, tx, ty, tile, tile, new UiCardProps(background: fill, borderColor: border, borderThickness: selected ? 2f : 1f));

                // Stylized bust emblem centered in upper portion of tile.
                float bustAreaH = tile - 44f;
                Color avatarTint = card.IsActiveInSandbox
                    ? UiColors.Success
                    : (card.Profile.Gender == CharacterGender.Female ? UiColors.Accent : UiColors.TextSecondary);
                string initial = string.IsNullOrEmpty(card.Name) ? "?" : card.Name.Substring(0, 1).ToUpperInvariant();
                DrawAvatarBust(tx + tile * 0.5f, ty + bustAreaH * 0.5f, Math.Min(48f, bustAreaH * 0.68f), avatarTint, initial);

                // Top-right badge: AKTIF or TERAKHIR.
                if (card.IsActiveInSandbox)
                {
                    const float bw = 46f;
                    const float bh = 16f;
                    UiKit.Badge(
                        _ui,
                        tx + tile - bw - 5f,
                        ty + 5f,
                        bw,
                        bh,
                        "AKTIF",
                        new UiBadgeProps(background: UiColors.Success, textColor: Color.FromArgb(255, 1, 58, 0), textScale: 0.16f));
                }
                else if (card.IsLastPlayed)
                {
                    const float bw = 56f;
                    const float bh = 16f;
                    UiKit.Badge(
                        _ui,
                        tx + tile - bw - 5f,
                        ty + 5f,
                        bw,
                        bh,
                        "TERAKHIR",
                        new UiBadgeProps(background: UiColors.BadgeBg, textColor: UiColors.TextSecondary, textScale: 0.15f));
                }

                // Bottom caption bar (name + cash).
                const float barH = 42f;
                float barY = ty + tile - barH;
                _ui.DrawRect(tx + 1f, barY, tile - 2f, barH - 1f, UiColors.BadgeBg);
                UiKit.Divider(_ui, tx + 1f, barY, tile - 2f, 1f, UiColors.OutlineVariant);

                string fittedName = _ui.FitTextWithEllipsis(card.Name, tile - 14f, 0.21f, Font.ChaletLondon);
                _ui.DrawText(fittedName, tx + 7f, barY + 4f, 0.21f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(card.CashText, tx + 7f, barY + 22f, 0.18f, UiColors.Success, Alignment.Left, Font.ChaletLondon);

                if (hover && _ui.LeftJustPressed)
                {
                    _selectedProfileId = card.Profile.Id;
                    _pendingDeleteProfileId = null;
                    deletePendingUntouched = true;
                }
            }

            if (_ui.LeftJustPressed && !deletePendingUntouched && _ui.Hit(grid.X, grid.Y, grid.W, grid.H))
            {
                _pendingDeleteProfileId = null;
            }

            DrawPinkScrollbar(layout.ScrollTrack, ref _switchScrollRow, totalRows, MainMenuLayout.SwitchVisibleRows, ref _draggingSwitchScroll);
        }

        private void DrawSwitchInspector(InventoryUiLayout.RectF insp)
        {
            UiKit.Card(
                _ui,
                insp.X,
                insp.Y,
                insp.W,
                insp.H,
                new UiCardProps(background: UiColors.Surface, borderColor: UiColors.OutlineVariant, borderThickness: 1f));

            const float pad = 18f;
            float innerX = insp.X + pad;
            float innerW = insp.W - pad * 2f;
            float curY = insp.Y + pad;

            int selIdx = FindCardById(_filteredProfiles, _selectedProfileId);
            if (selIdx < 0)
            {
                _ui.DrawText("PILIH KARAKTER", innerX, curY + 6f, 0.20f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Tidak Ada Karakter", innerX, curY + 26f, 0.40f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
                UiKit.Divider(_ui, innerX, curY + 66f, innerW, 1f, UiColors.OutlineVariant);
                _ui.DrawWrappedText("Buat karakter custom baru lewat tombol '+ KARAKTER BARU' di bagian atas untuk mulai bermain di Sandbox.", innerX, curY + 84f, innerW, 0.23f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
                return;
            }

            CachedProfileCard card = _filteredProfiles[selIdx];

            // Showcase box (4:3 visual ratio feel).
            const float showcaseH = 208f;
            UiKit.Card(
                _ui,
                innerX,
                curY,
                innerW,
                showcaseH,
                new UiCardProps(
                    background: UiColors.BgSolid,
                    borderColor: card.IsActiveInSandbox ? UiColors.Success : UiColors.OutlineVariant,
                    borderThickness: 1f));

            Color bustColor = card.IsActiveInSandbox
                ? UiColors.Success
                : (card.Profile.Gender == CharacterGender.Female ? UiColors.Accent : UiColors.TextSecondary);
            string initial = string.IsNullOrEmpty(card.Name) ? "?" : card.Name.Substring(0, 1).ToUpperInvariant();
            DrawAvatarBust(innerX + innerW * 0.5f, curY + showcaseH * 0.46f, 84f, bustColor, initial);

            string genderText = card.Profile.Gender == CharacterGender.Female ? "WANITA" : "PRIA";
            _ui.DrawText(genderText, innerX + innerW * 0.5f, curY + showcaseH - 28f, 0.19f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);

            // Character Name.
            float infoY = curY + showcaseH + 14f;
            string fittedName = _ui.FitTextWithEllipsis(card.Name, innerW, 0.44f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedName, innerX, infoY, 0.44f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // 2-Column metric cards (Status/HP left, Cash highlighted green right).
            float metricsY = infoY + 48f;
            const float metricH = 74f;
            float metricW = (innerW - 10f) * 0.5f;

            UiKit.Card(_ui, innerX, metricsY, metricW, metricH, new UiCardProps(background: UiColors.BgSolid, borderColor: UiColors.OutlineVariant, borderThickness: 1f));
            _ui.DrawText("KONDISI & RIWAYAT", innerX + 10f, metricsY + 10f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            string condLine = string.Format(
                CultureInfo.InvariantCulture,
                "HP {0} · AP {1}",
                card.Profile.Health,
                card.Profile.Armor);
            _ui.DrawText(condLine, innerX + 10f, metricsY + 30f, 0.22f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            int deaths = card.Profile.Stats != null ? card.Profile.Stats.Deaths : 0;
            _ui.DrawText($"{deaths} Kematian", innerX + 10f, metricsY + 50f, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float cashCardX = innerX + metricW + 10f;
            UiKit.Card(
                _ui,
                cashCardX,
                metricsY,
                metricW,
                metricH,
                new UiCardProps(background: Color.FromArgb(30, 124, 232, 117), borderColor: Color.FromArgb(165, 124, 232, 117), borderThickness: 1f));
            _ui.DrawText("UANG TUNAI", cashCardX + 10f, metricsY + 10f, 0.17f, UiColors.Success, Alignment.Left, Font.ChaletLondon);
            string fittedCash = _ui.FitTextWithEllipsis(card.CashText, metricW - 20f, 0.34f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedCash, cashCardX + 10f, metricsY + 32f, 0.34f, UiColors.Success, Alignment.Left, Font.ChaletComprimeCologne);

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
            if (DrawMenuButton("EDIT PENAMPILAN", innerX, secY, secW, secH, UiColors.Slot, UiColors.SlotHover, UiColors.Text, canEdit))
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
            else if (DrawMenuButton("HAPUS", innerX + secW + 8f, secY, secW, secH, UiColors.Slot, UiColors.DestructiveHover, UiColors.TextSecondary, true))
            {
                _pendingDeleteProfileId = card.Profile.Id;
            }
        }

        private bool DrawMenuButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? UiColors.DisabledBg : (hovered ? hover : normal);
            Color textCol = !enabled ? UiColors.DisabledFg : fg;
            bool drawBorder = !enabled || bg == UiColors.Slot || bg == UiColors.SlotHover;

            UiKit.Card(
                _ui,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: bg,
                    borderColor: hovered ? UiColors.Outline : UiColors.OutlineVariant,
                    borderThickness: drawBorder ? 1f : 0f));

            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.22f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.22f, textCol, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private void DrawPinkScrollbar(InventoryUiLayout.RectF track, ref int scrollRow, int totalRows, int visibleRows, ref bool dragging)
        {
            int maxScroll = Math.Max(0, totalRows - visibleRows);
            _ui.DrawRect(track.X, track.Y, track.W, track.H, UiColors.SlotHover);

            if (maxScroll <= 0)
            {
                _ui.DrawRect(track.X, track.Y, track.W, track.H, UiColors.SlotActive);
                dragging = false;
                return;
            }

            var (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumb(track.Y, track.H, scrollRow, totalRows, visibleRows);
            bool trackHit = _ui.Hit(track.X - 4f, track.Y, track.W + 8f, track.H);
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
                scrollRow = (int)Math.Round(norm * maxScroll);
                (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumb(track.Y, track.H, scrollRow, totalRows, visibleRows);
            }

            _ui.DrawRect(track.X, thumbY, track.W, thumbH, (dragging || trackHit) ? UiColors.AccentHover : UiColors.Accent);
        }

        private void DrawAvatarBust(float cx, float cy, float size, Color tint, string initial)
        {
            float headSize = size * 0.38f;
            float bodyW = size * 0.72f;
            float bodyH = size * 0.36f;

            _ui.DrawRect(cx - headSize * 0.5f, cy - size * 0.42f, headSize, headSize, Color.FromArgb(45, tint.R, tint.G, tint.B));
            _ui.DrawOutline(cx - headSize * 0.5f, cy - size * 0.42f, headSize, headSize, 1.5f, tint);

            float bodyY = cy - size * 0.42f + headSize + 4f;
            _ui.DrawRect(cx - bodyW * 0.5f, bodyY, bodyW, bodyH, Color.FromArgb(35, tint.R, tint.G, tint.B));
            _ui.DrawOutline(cx - bodyW * 0.5f, bodyY, bodyW, bodyH, 1.5f, tint);

            _ui.DrawTextCenteredY(initial, cx, bodyY, bodyH, size >= 64f ? 0.32f : 0.23f, tint, Alignment.Center, Font.ChaletComprimeCologne);
        }

        private void DrawGearGlyph(float x, float y, Color color)
        {
            _ui.DrawOutline(x + 2f, y + 2f, 8f, 8f, 1.5f, color);
            _ui.DrawRect(x + 5f, y + 0f, 2f, 2f, color);
            _ui.DrawRect(x + 5f, y + 10f, 2f, 2f, color);
            _ui.DrawRect(x + 0f, y + 5f, 2f, 2f, color);
            _ui.DrawRect(x + 10f, y + 5f, 2f, 2f, color);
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
                string metaText,
                bool isActiveInSandbox,
                bool isLastPlayed)
            {
                Profile = profile;
                Name = name;
                CashText = cashText;
                MetaText = metaText;
                IsActiveInSandbox = isActiveInSandbox;
                IsLastPlayed = isLastPlayed;
            }

            public CharacterProfile Profile { get; }
            public string Name { get; }
            public string CashText { get; }
            public string MetaText { get; }
            public bool IsActiveInSandbox { get; }
            public bool IsLastPlayed { get; }
        }
    }
}
