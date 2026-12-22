using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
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

    internal interface IMainMenuHubHost
    {
        bool IsSandboxActive { get; }
        CharacterProfile ActiveProfile { get; }
        string LastActiveProfileId { get; }

        float PedDensity { get; }
        float VehicleDensity { get; }
        bool EnableWanted { get; }
        bool EnableDebugLog { get; }
        bool ShowDebugOverlay { get; }

        string ToggleMenuKey { get; }
        string InventoryToggleKey { get; }
        string CarryBodyKey { get; }
        string RestrainKey { get; }
        int AutoSaveIntervalSeconds { get; }
        bool EnableWeaponIntimidation { get; }
        float ThreatRadiusMeters { get; }
        float NpcMaxHealthMultiplier { get; }
        bool EnableBodyCarry { get; }
        float CarryDistanceMeters { get; }
        int SurrenderLockSeconds { get; }
        int RobberyCooldownMinutes { get; }
        float WoundedHealthFraction { get; }
        int WoundedSurrenderLockSeconds { get; }
        int MaxLogFileSizeKb { get; }
        bool EnableAiNpcChat { get; }
        string AiProvider { get; }
        string AiModel { get; }
        string AiEndpointUrl { get; }
        bool HasAiApiKey { get; }
        string MaskedAiApiKey { get; }
        int AiTimeoutMs { get; }
        bool AiEnableThinking { get; }

        IReadOnlyList<CharacterProfile> ListProfiles();
        void EnterSandbox();
        void ExitSandbox();
        void OpenEditAppearance();
        void StartNewCharacter();
        void ActivateProfile(CharacterProfile profile);
        bool DeleteProfile(CharacterProfile profile);
        void SetPedDensity(float value);
        void SetVehicleDensity(float value);
        void SetEnableWanted(bool enabled);
        void SetEnableDebugLog(bool enabled);
        void SetShowDebugOverlay(bool enabled);
        void DumpStateSnapshotToLog();

        void SetToggleMenuKey(string key);
        void SetInventoryToggleKey(string key);
        void SetCarryBodyKey(string key);
        void SetRestrainKey(string key);
        void SetAutoSaveIntervalSeconds(int seconds);
        void SetEnableWeaponIntimidation(bool enabled);
        void SetThreatRadiusMeters(float meters);
        void SetNpcMaxHealthMultiplier(float mult);
        void SetEnableBodyCarry(bool enabled);
        void SetCarryDistanceMeters(float meters);
        void SetSurrenderLockSeconds(int seconds);
        void SetRobberyCooldownMinutes(int minutes);
        void SetWoundedHealthFraction(float fraction);
        void SetWoundedSurrenderLockSeconds(int seconds);
        void SetMaxLogFileSizeKb(int kb);
        void SetEnableAiNpcChat(bool enabled);
        void SetAiProvider(string provider);
        void SetAiModel(string model);
        void SetAiTimeoutMs(int timeoutMs);
        void SetAiEnableThinking(bool enabled);
        bool PasteAiApiKeyFromClipboard();
        void ClearAiApiKey();
        bool ReloadConfigFromDisk();
        bool SaveConfigNow();
        void ResetConfigToDefault();

        bool DevAddCash(int delta);
        bool DevResetCash();
        bool DevAddBank(int delta);
        bool DevGiveItem(string itemName, int amount);
        bool DevGiveWeapon(string weaponName, string ammoName, int ammoAmount);
        bool DevRefillVitals();
        bool DevClearInventory();
        string DevLogCoordinates();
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

        private readonly IMainMenuHubHost _host;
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
        private Color _statusToastColor = InventoryPalette.Success;

        public MainMenuHubUi(IMainMenuHubHost host)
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
            _ui.DrawRect(0f, 0f, layout.ScreenW, 1080f, InventoryPalette.Backdrop);
            _ui.DrawRect(layout.Card.X, layout.Card.Y, layout.Card.W, layout.Card.H, InventoryPalette.Bg);
            _ui.DrawOutline(layout.Card.X, layout.Card.Y, layout.Card.W, layout.Card.H, 1f, InventoryPalette.OutlineVariant);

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
            Color backFg = backHover ? InventoryPalette.Accent : InventoryPalette.Text;
            _ui.DrawRect(header.X, btnY, backW, btnH, backHover ? InventoryPalette.SlotHover : InventoryPalette.Surface);
            _ui.DrawOutline(header.X, btnY, backW, btnH, 1f, backHover ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            InventoryPalette.DrawChevronLeft(_ui, header.X + 8f, btnY + (btnH - 11f) * 0.5f, backFg);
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
            _ui.DrawRect(settingsX, btnY, settingsW, btnH, settingsHover ? InventoryPalette.SlotHover : InventoryPalette.Surface);
            _ui.DrawOutline(settingsX, btnY, settingsW, btnH, 1f, settingsHover ? InventoryPalette.Success : Color.FromArgb(145, 124, 232, 117));
            DrawGearGlyph(settingsX + 10f, btnY + (btnH - 12f) * 0.5f, InventoryPalette.Success);
            _ui.DrawTextCenteredY(settingsLabel, settingsX + 28f, btnY, btnH, 0.21f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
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
            bool newHover = _ui.Hit(newX, btnY, newW, btnH);
            _ui.DrawRect(newX, btnY, newW, btnH, newHover ? InventoryPalette.AccentHover : InventoryPalette.Accent);
            _ui.DrawTextCenteredY(newLabel, newX + newW * 0.5f, btnY, btnH, 0.21f, InventoryPalette.OnAccent, Alignment.Center, Font.ChaletLondon);
            if (newHover && _ui.LeftJustPressed)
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
            _ui.DrawRect(panel.X, panel.Y, panel.W, panel.H, InventoryPalette.Surface);
            _ui.DrawOutline(panel.X, panel.Y, panel.W, panel.H, 1f, InventoryPalette.OutlineVariant);

            float topX = layout.GridArea.X;
            float topW = layout.ScrollTrack.Right - topX;
            float topY = panel.Y + 14f;
            const float topH = 30f;

            string countLabel = _filteredProfiles.Count == 1
                ? "1 KARAKTER CUSTOM"
                : $"{_filteredProfiles.Count} KARAKTER CUSTOM";
            _ui.DrawTextCenteredY(countLabel, topX, topY, topH, 0.20f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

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
                    ? InventoryPalette.SlotActive
                    : (hover ? InventoryPalette.SlotHover : InventoryPalette.BgSolid);
                Color border = active ? InventoryPalette.Accent : (hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
                Color fg = active ? InventoryPalette.Accent : InventoryPalette.TextSecondary;

                _ui.DrawRect(fx, topY + 2f, pw, 26f, bg);
                _ui.DrawOutline(fx, topY + 2f, pw, 26f, 1f, border);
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

            _ui.DrawRect(topX, topY + topH + 4f, topW, 1f, InventoryPalette.OutlineVariant);

            InventoryUiLayout.RectF grid = layout.GridArea;
            if (_filteredProfiles.Count == 0)
            {
                _ui.DrawRect(grid.X, grid.Y, grid.W, 140f, InventoryPalette.BgSolid);
                _ui.DrawOutline(grid.X, grid.Y, grid.W, 140f, 1f, InventoryPalette.OutlineVariant);
                _ui.DrawText("BELUM ADA KARAKTER", grid.X + grid.W * 0.5f, grid.Y + 34f, 0.34f, InventoryPalette.Text, Alignment.Center, Font.ChaletComprimeCologne);
                _ui.DrawText("Klik '+ KARAKTER BARU' di pojok atas untuk membuat karakter.", grid.X + grid.W * 0.5f, grid.Y + 76f, 0.22f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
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
                    ? InventoryPalette.SlotActive
                    : (hover ? InventoryPalette.SlotHover : InventoryPalette.Slot);
                Color border = selected
                    ? InventoryPalette.Accent
                    : (hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);

                _ui.DrawRect(tx, ty, tile, tile, fill);
                _ui.DrawOutline(tx, ty, tile, tile, selected ? 2f : 1f, border);

                // Stylized bust emblem centered in upper portion of tile.
                float bustAreaH = tile - 44f;
                Color avatarTint = card.IsActiveInSandbox
                    ? InventoryPalette.Success
                    : (card.Profile.Gender == CharacterGender.Female ? InventoryPalette.Accent : InventoryPalette.TextSecondary);
                string initial = string.IsNullOrEmpty(card.Name) ? "?" : card.Name.Substring(0, 1).ToUpperInvariant();
                DrawAvatarBust(tx + tile * 0.5f, ty + bustAreaH * 0.5f, Math.Min(48f, bustAreaH * 0.68f), avatarTint, initial);

                // Top-right badge: AKTIF or TERAKHIR.
                if (card.IsActiveInSandbox)
                {
                    const float bw = 46f;
                    const float bh = 16f;
                    _ui.DrawRect(tx + tile - bw - 5f, ty + 5f, bw, bh, InventoryPalette.Success);
                    _ui.DrawTextCenteredY("AKTIF", tx + tile - bw * 0.5f - 5f, ty + 5f, bh, 0.16f, Color.FromArgb(255, 1, 58, 0), Alignment.Center, Font.ChaletLondon);
                }
                else if (card.IsLastPlayed)
                {
                    const float bw = 56f;
                    const float bh = 16f;
                    _ui.DrawRect(tx + tile - bw - 5f, ty + 5f, bw, bh, InventoryPalette.BadgeBg);
                    _ui.DrawTextCenteredY("TERAKHIR", tx + tile - bw * 0.5f - 5f, ty + 5f, bh, 0.15f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                }

                // Bottom caption bar (name + cash).
                const float barH = 42f;
                float barY = ty + tile - barH;
                _ui.DrawRect(tx + 1f, barY, tile - 2f, barH - 1f, InventoryPalette.BadgeBg);
                _ui.DrawRect(tx + 1f, barY, tile - 2f, 1f, InventoryPalette.OutlineVariant);

                string fittedName = _ui.FitTextWithEllipsis(card.Name, tile - 14f, 0.21f, Font.ChaletLondon);
                _ui.DrawText(fittedName, tx + 7f, barY + 4f, 0.21f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(card.CashText, tx + 7f, barY + 22f, 0.18f, InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);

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
            _ui.DrawRect(insp.X, insp.Y, insp.W, insp.H, InventoryPalette.Surface);
            _ui.DrawOutline(insp.X, insp.Y, insp.W, insp.H, 1f, InventoryPalette.OutlineVariant);

            const float pad = 18f;
            float innerX = insp.X + pad;
            float innerW = insp.W - pad * 2f;
            float curY = insp.Y + pad;

            int selIdx = FindCardById(_filteredProfiles, _selectedProfileId);
            if (selIdx < 0)
            {
                _ui.DrawText("PILIH KARAKTER", innerX, curY + 6f, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Tidak Ada Karakter", innerX, curY + 26f, 0.40f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
                _ui.DrawRect(innerX, curY + 66f, innerW, 1f, InventoryPalette.OutlineVariant);
                _ui.DrawWrappedText("Buat karakter custom baru lewat tombol '+ KARAKTER BARU' di bagian atas untuk mulai bermain di Sandbox.", innerX, curY + 84f, innerW, 0.23f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                return;
            }

            CachedProfileCard card = _filteredProfiles[selIdx];

            // Showcase box (4:3 visual ratio feel).
            const float showcaseH = 208f;
            _ui.DrawRect(innerX, curY, innerW, showcaseH, InventoryPalette.BgSolid);
            _ui.DrawOutline(innerX, curY, innerW, showcaseH, 1f, card.IsActiveInSandbox ? InventoryPalette.Success : InventoryPalette.OutlineVariant);

            Color bustColor = card.IsActiveInSandbox
                ? InventoryPalette.Success
                : (card.Profile.Gender == CharacterGender.Female ? InventoryPalette.Accent : InventoryPalette.TextSecondary);
            string initial = string.IsNullOrEmpty(card.Name) ? "?" : card.Name.Substring(0, 1).ToUpperInvariant();
            DrawAvatarBust(innerX + innerW * 0.5f, curY + showcaseH * 0.46f, 84f, bustColor, initial);

            string genderText = card.Profile.Gender == CharacterGender.Female ? "WANITA" : "PRIA";
            _ui.DrawText(genderText, innerX + innerW * 0.5f, curY + showcaseH - 28f, 0.19f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);

            // Character Name.
            float infoY = curY + showcaseH + 14f;
            string fittedName = _ui.FitTextWithEllipsis(card.Name, innerW, 0.44f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedName, innerX, infoY, 0.44f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // 2-Column metric cards (Status/HP left, Cash highlighted green right).
            float metricsY = infoY + 48f;
            const float metricH = 74f;
            float metricW = (innerW - 10f) * 0.5f;

            _ui.DrawRect(innerX, metricsY, metricW, metricH, InventoryPalette.BgSolid);
            _ui.DrawOutline(innerX, metricsY, metricW, metricH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText("KONDISI & RIWAYAT", innerX + 10f, metricsY + 10f, 0.17f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            string condLine = string.Format(
                CultureInfo.InvariantCulture,
                "HP {0} · AP {1}",
                card.Profile.Health,
                card.Profile.Armor);
            _ui.DrawText(condLine, innerX + 10f, metricsY + 30f, 0.22f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            int deaths = card.Profile.Stats != null ? card.Profile.Stats.Deaths : 0;
            _ui.DrawText($"{deaths} Kematian", innerX + 10f, metricsY + 50f, 0.18f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float cashCardX = innerX + metricW + 10f;
            _ui.DrawRect(cashCardX, metricsY, metricW, metricH, Color.FromArgb(30, 124, 232, 117));
            _ui.DrawOutline(cashCardX, metricsY, metricW, metricH, 1f, Color.FromArgb(165, 124, 232, 117));
            _ui.DrawText("UANG TUNAI", cashCardX + 10f, metricsY + 10f, 0.17f, InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);
            string fittedCash = _ui.FitTextWithEllipsis(card.CashText, metricW - 20f, 0.34f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedCash, cashCardX + 10f, metricsY + 32f, 0.34f, InventoryPalette.Success, Alignment.Left, Font.ChaletComprimeCologne);

            // Bottom action buttons anchored cleanly at inspector bottom.
            const float secH = 36f;
            float secY = insp.Bottom - pad - secH;
            const float primH = 42f;
            float primY = secY - 10f - primH;

            if (card.IsActiveInSandbox)
            {
                if (DrawMenuButton("KELUAR SANDBOX", innerX, primY, innerW, primH, InventoryPalette.Destructive, InventoryPalette.DestructiveHover, InventoryPalette.OnDestructive, true))
                {
                    Close();
                    _host.ExitSandbox();
                    return;
                }
            }
            else
            {
                string ctaLabel = _sandboxActive ? "SWITCH SEKARANG" : "MASUK SANDBOX";
                if (DrawMenuButton(ctaLabel, innerX, primY, innerW, primH, InventoryPalette.Success, Color.FromArgb(255, 150, 244, 144), Color.FromArgb(255, 1, 58, 0), true))
                {
                    _pendingDeleteProfileId = null;
                    Close();
                    _host.ActivateProfile(card.Profile);
                    return;
                }
            }

            float secW = (innerW - 8f) * 0.5f;
            bool canEdit = card.IsActiveInSandbox;
            if (DrawMenuButton("EDIT PENAMPILAN", innerX, secY, secW, secH, InventoryPalette.Slot, InventoryPalette.SlotHover, InventoryPalette.Text, canEdit))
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
                DrawMenuButton("SEDANG AKTIF", innerX + secW + 8f, secY, secW, secH, InventoryPalette.ActionDisabledBg, InventoryPalette.ActionDisabledBg, InventoryPalette.ActionDisabledFg, false);
            }
            else if (isPendingDel)
            {
                if (DrawMenuButton("KONFIRMASI?", innerX + secW + 8f, secY, secW, secH, InventoryPalette.Destructive, InventoryPalette.DestructiveHover, InventoryPalette.OnDestructive, true))
                {
                    _pendingDeleteProfileId = null;
                    if (_host.DeleteProfile(card.Profile))
                    {
                        RefreshProfiles();
                    }
                }
            }
            else if (DrawMenuButton("HAPUS", innerX + secW + 8f, secY, secW, secH, InventoryPalette.Slot, InventoryPalette.DestructiveHover, InventoryPalette.TextSecondary, true))
            {
                _pendingDeleteProfileId = card.Profile.Id;
            }
        }

        private bool DrawMenuButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? InventoryPalette.ActionDisabledBg : (hovered ? hover : normal);
            Color textCol = !enabled ? InventoryPalette.ActionDisabledFg : fg;

            _ui.DrawRect(x, y, w, h, bg);
            if (!enabled || bg == InventoryPalette.Slot || bg == InventoryPalette.SlotHover)
            {
                _ui.DrawOutline(x, y, w, h, 1f, hovered ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
            }

            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.22f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.22f, textCol, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private void DrawPinkScrollbar(InventoryUiLayout.RectF track, ref int scrollRow, int totalRows, int visibleRows, ref bool dragging)
        {
            int maxScroll = Math.Max(0, totalRows - visibleRows);
            _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotHover);

            if (maxScroll <= 0)
            {
                _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotActive);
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
                float norm = EvoVUiCanvas.ClampFloat((_ui.Cursor.Y - track.Y - thumbH * 0.5f) / usableH, 0f, 1f);
                scrollRow = (int)Math.Round(norm * maxScroll);
                (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumb(track.Y, track.H, scrollRow, totalRows, visibleRows);
            }

            _ui.DrawRect(track.X, thumbY, track.W, thumbH, (dragging || trackHit) ? InventoryPalette.AccentHover : InventoryPalette.Accent);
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
