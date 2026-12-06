using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Core;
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
    }

    /// <summary>
    /// Centered 2D RP Dashboard Hub rendered over a dimmed backdrop via shared <see cref="EvoVUiCanvas"/> primitives.
    /// </summary>
    internal sealed class MainMenuHubUi
    {
        private const float Pad = 24f;
        private const float HeaderH = 68f;
        private const float BannerTopMargin = 8f;
        private const float BannerH = 70f;
        private const float BannerBottomMargin = 8f;
        private const float TabBarH = 44f;
        private const float FooterH = 48f;

        private const int GridColumns = 2;
        private const int GridVisibleRows = 2;
        private const float ProfileCardH = 140f;
        private const float ProfileCardGap = 14f;

        private static readonly string[] TabLabels = { "Characters", "World Settings", "Debug & Diagnostics" };
        private static readonly string[] DensityLabels = { "0.0", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1.0" };
        private static readonly Color ConfirmButtonText = Color.FromArgb(255, 10, 20, 18);

        private readonly IMainMenuHubHost _host;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly List<CachedProfileCard> _cachedProfiles = new List<CachedProfileCard>(8);

        private bool _isOpen;
        private bool _waitAcceptRelease;
        private HubTab _activeTab = HubTab.Characters;
        private int _scrollRow;
        private string _pendingDeleteProfileId;
        private string _profileCountLabel = "0 Profiles";
        private string _bannerTitle = "NO SAVED CHARACTER PROFILE";
        private string _bannerSubtitle = "Create a new character in Characters tab to enter Sandbox.";
        private bool _bannerSandboxActive;
        private bool _bannerHasActiveProfile;

        public MainMenuHubUi(IMainMenuHubHost host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
        }

        public bool IsOpen => _isOpen;

        public void Open(HubTab initialTab = HubTab.Characters)
        {
            _activeTab = initialTab;
            _scrollRow = 0;
            _pendingDeleteProfileId = null;
            _waitAcceptRelease = true;
            _ui.ResetInputState();
            RefreshProfiles();
            _isOpen = true;
        }

        public void Close()
        {
            _isOpen = false;
            _pendingDeleteProfileId = null;
            _ui.ResetInputState();
        }

        public void RefreshProfiles()
        {
            _cachedProfiles.Clear();

            IReadOnlyList<CharacterProfile> profiles = _host.ListProfiles();
            CharacterProfile active = _host.ActiveProfile;
            bool sandboxActive = _host.IsSandboxActive;
            string lastId = _host.LastActiveProfileId;

            CharacterProfile bannerProfile = sandboxActive && active != null ? active : null;
            CharacterProfile fallbackFirst = null;

            if (profiles != null)
            {
                for (int i = 0; i < profiles.Count; i++)
                {
                    CharacterProfile raw = profiles[i];
                    if (raw == null)
                    {
                        continue;
                    }

                    bool isActiveInSandbox = sandboxActive &&
                        active != null &&
                        string.Equals(active.Id, raw.Id, StringComparison.OrdinalIgnoreCase);

                    CharacterProfile display = isActiveInSandbox ? active : raw;
                    bool isLastPlayed = !isActiveInSandbox &&
                        !sandboxActive &&
                        !string.IsNullOrEmpty(lastId) &&
                        string.Equals(lastId, display.Id, StringComparison.OrdinalIgnoreCase);

                    if (fallbackFirst == null)
                    {
                        fallbackFirst = display;
                    }

                    if (bannerProfile == null && !string.IsNullOrEmpty(lastId) &&
                        string.Equals(lastId, display.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        bannerProfile = display;
                    }

                    string displayName = string.IsNullOrWhiteSpace(display.Name)
                        ? "Unnamed"
                        : MainMenuHubMath.TruncateLabel(display.Name, 20);

                    _cachedProfiles.Add(new CachedProfileCard(
                        display,
                        displayName,
                        HudFormatter.FormatCash(display.Cash),
                        MainMenuHubMath.FormatProfileMetaLine(display),
                        isActiveInSandbox,
                        isLastPlayed));
                }
            }

            if (bannerProfile == null)
            {
                bannerProfile = fallbackFirst;
            }

            _bannerSandboxActive = sandboxActive;
            _bannerHasActiveProfile = sandboxActive && active != null;

            if (sandboxActive && bannerProfile != null)
            {
                string bannerName = string.IsNullOrWhiteSpace(bannerProfile.Name)
                    ? "Unnamed"
                    : MainMenuHubMath.TruncateLabel(bannerProfile.Name, 18);
                _bannerTitle = $"ACTIVE SANDBOX: {bannerName} ({bannerProfile.Gender})";
                _bannerSubtitle = $"{HudFormatter.FormatCash(bannerProfile.Cash)}  |  {MainMenuHubMath.FormatProfileMetaLine(bannerProfile)}";
            }
            else if (bannerProfile != null)
            {
                string bannerName = string.IsNullOrWhiteSpace(bannerProfile.Name)
                    ? "Unnamed"
                    : MainMenuHubMath.TruncateLabel(bannerProfile.Name, 18);
                _bannerTitle = $"LAST PROFILE: {bannerName} ({bannerProfile.Gender})";
                _bannerSubtitle = $"{HudFormatter.FormatCash(bannerProfile.Cash)}  |  {MainMenuHubMath.FormatProfileMetaLine(bannerProfile)}";
            }
            else
            {
                _bannerTitle = "NO SAVED CHARACTER PROFILE";
                _bannerSubtitle = "Create a new character in Characters tab to enter Sandbox.";
            }

            _profileCountLabel = _cachedProfiles.Count == 1 ? "1 Profile" : $"{_cachedProfiles.Count} Profiles";

            int totalRows = MainMenuHubMath.ComputeTotalRows(_cachedProfiles.Count, GridColumns);
            _scrollRow = MainMenuHubMath.ClampScrollRow(_scrollRow, totalRows, GridVisibleRows);

            if (!string.IsNullOrEmpty(_pendingDeleteProfileId))
            {
                bool stillExists = false;
                for (int i = 0; i < _cachedProfiles.Count; i++)
                {
                    if (string.Equals(_cachedProfiles[i].Profile.Id, _pendingDeleteProfileId, StringComparison.OrdinalIgnoreCase))
                    {
                        stillExists = true;
                        break;
                    }
                }

                if (!stillExists)
                {
                    _pendingDeleteProfileId = null;
                }
            }
        }

        public void UpdateAndDraw()
        {
            if (!_isOpen)
            {
                return;
            }

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease);

            (float screenW, float cardX, float cardY, float cardW, float cardH) = MainMenuHubMath.ComputeCenteredBounds(GameScreen.AspectRatio);
            float innerX = cardX + Pad;
            float innerW = cardW - Pad * 2f;

            // Full-screen dimmed backdrop; right-click (CursorCancel) intentionally ignored per spec.
            _ui.DrawRect(0f, 0f, screenW, 1080f, EvoVUiTheme.BackdropDim);

            // Centered Obsidian Glass card shell
            _ui.DrawRect(cardX, cardY, cardW, cardH, EvoVUiTheme.BgPanel);
            _ui.DrawRect(cardX, cardY, cardW, 4f, EvoVUiTheme.AccentTeal);

            DrawHeader(cardX, cardY, cardW, innerX);
            if (!_isOpen)
            {
                return;
            }

            float bannerSectionY = cardY + HeaderH;
            _ui.DrawRect(cardX, bannerSectionY, cardW, 1f, EvoVUiTheme.BorderSubtle);

            DrawQuickActionBanner(innerX, bannerSectionY + BannerTopMargin, innerW);
            if (!_isOpen)
            {
                return;
            }

            float tabBarY = bannerSectionY + BannerTopMargin + BannerH + BannerBottomMargin;
            DrawTabs(cardX, tabBarY, cardW, innerX, innerW);

            float contentY = tabBarY + TabBarH + 12f;
            float footerY = cardY + cardH - FooterH;
            float contentH = footerY - contentY - 10f;

            switch (_activeTab)
            {
                case HubTab.Characters:
                    DrawCharactersTab(innerX, contentY, innerW, contentH);
                    break;
                case HubTab.World:
                    DrawWorldSettingsTab(innerX, contentY, innerW);
                    break;
                case HubTab.Debug:
                    DrawDebugTab(innerX, contentY, innerW);
                    break;
            }

            if (!_isOpen)
            {
                return;
            }

            DrawFooter(cardX, footerY, cardW, innerX, innerW);
        }

        private void DrawHeader(float cardX, float cardY, float cardW, float innerX)
        {
            float y = cardY + 4f;
            float closeW = 88f;
            float closeH = 32f;
            float closeX = cardX + cardW - Pad - closeW;
            float badgeW = 156f;
            float badgeH = 30f;
            float badgeX = closeX - 12f - badgeW;

            _ui.DrawRect(cardX, y, cardW, HeaderH - 4f, EvoVUiTheme.BgHeader);
            _ui.DrawText("EVOV // SANDBOX HUB", innerX, y + 14f, 0.56f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletComprimeCologne);

            Color badgeBg = _bannerSandboxActive ? EvoVUiTheme.AccentTealDim : EvoVUiTheme.BgControl;
            Color badgeFg = _bannerSandboxActive ? EvoVUiTheme.AccentTeal : EvoVUiTheme.TextMuted;
            string badgeLabel = _bannerSandboxActive ? "SANDBOX ACTIVE" : "STORY MODE";

            _ui.DrawRect(badgeX, y + 15f, badgeW, badgeH, badgeBg);
            _ui.DrawText(badgeLabel, badgeX + badgeW * 0.5f, y + 18f, 0.25f, badgeFg, Alignment.Center, Font.ChaletLondon);

            if (_ui.DrawCompactButton("Close", closeX, y + 14f, closeW, closeH, true))
            {
                Close();
            }
        }

        private void DrawQuickActionBanner(float x, float y, float w)
        {
            _ui.DrawRect(x, y, w, BannerH, EvoVUiTheme.BgCard);
            _ui.DrawRect(x, y, 3f, BannerH, _bannerSandboxActive ? EvoVUiTheme.AccentTeal : EvoVUiTheme.BorderSubtle);

            _ui.DrawText(_bannerTitle, x + 16f, y + 11f, 0.31f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(_bannerSubtitle, x + 16f, y + 38f, 0.25f, _bannerSandboxActive ? EvoVUiTheme.AccentTeal : EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float btnH = 38f;
            float btnY = y + (BannerH - btnH) * 0.5f;
            float editW = 156f;
            float primaryW = 156f;
            float editX = x + w - 14f - editW;
            float primaryX = editX - 10f - primaryW;

            if (_bannerSandboxActive)
            {
                if (_ui.DrawActionButton("Exit Sandbox", primaryX, btnY, primaryW, btnH, EvoVUiTheme.AccentCancel, EvoVUiTheme.AccentCancelHover, EvoVUiTheme.TextPrimary))
                {
                    Close();
                    _host.ExitSandbox();
                    return;
                }
            }
            else
            {
                if (_ui.DrawActionButton("Enter Sandbox", primaryX, btnY, primaryW, btnH, EvoVUiTheme.AccentConfirm, EvoVUiTheme.AccentConfirmHover, ConfirmButtonText))
                {
                    Close();
                    _host.EnterSandbox();
                    return;
                }
            }

            if (_ui.DrawCompactButton("Edit Appearance", editX, btnY, editW, btnH, _bannerHasActiveProfile))
            {
                Close();
                _host.OpenEditAppearance();
            }
        }

        private void DrawTabs(float cardX, float y, float cardW, float innerX, float innerW)
        {
            _ui.DrawRect(cardX, y, cardW, TabBarH, EvoVUiTheme.BgHeader);
            float tabW = innerW / TabLabels.Length;

            for (int i = 0; i < TabLabels.Length; i++)
            {
                float tx = innerX + i * tabW;
                bool active = (int)_activeTab == i;
                bool hover = _ui.Hit(tx, y, tabW, TabBarH);

                if (active)
                {
                    _ui.DrawRect(tx, y + TabBarH - 3f, tabW, 3f, EvoVUiTheme.AccentTeal);
                }
                else if (hover)
                {
                    _ui.DrawRect(tx, y + TabBarH - 2f, tabW, 2f, EvoVUiTheme.BorderSubtle);
                }

                Color fg = active ? EvoVUiTheme.AccentTeal : (hover ? EvoVUiTheme.TextPrimary : EvoVUiTheme.TextMuted);
                _ui.DrawText(TabLabels[i], tx + tabW * 0.5f, y + 10f, 0.29f, fg, Alignment.Center, Font.ChaletLondon);

                if (hover && _ui.LeftJustPressed && !active)
                {
                    _activeTab = (HubTab)i;
                    _pendingDeleteProfileId = null;
                }
            }

            _ui.DrawRect(cardX, y + TabBarH, cardW, 1f, EvoVUiTheme.BorderSubtle);
        }

        private void DrawCharactersTab(float x, float y, float w, float h)
        {
            const float topBarH = 36f;
            float newBtnW = 186f;
            if (_ui.DrawActionButton("+ New Character", x, y, newBtnW, topBarH, EvoVUiTheme.AccentTealDim, EvoVUiTheme.AccentTeal, EvoVUiTheme.TextPrimary))
            {
                Close();
                _host.StartNewCharacter();
                return;
            }

            _ui.DrawText(_profileCountLabel, x + newBtnW + 16f, y + 7f, 0.28f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            int totalRows = MainMenuHubMath.ComputeTotalRows(_cachedProfiles.Count, GridColumns);
            int maxScrollRow = Math.Max(0, totalRows - GridVisibleRows);
            _scrollRow = MainMenuHubMath.ClampScrollRow(_scrollRow, totalRows, GridVisibleRows);

            if (maxScrollRow > 0 && _ui.Hit(x, y + topBarH, w, h - topBarH))
            {
                if (_ui.ScrollUp && _scrollRow > 0)
                {
                    _scrollRow--;
                    _pendingDeleteProfileId = null;
                }
                else if (_ui.ScrollDown && _scrollRow < maxScrollRow)
                {
                    _scrollRow++;
                    _pendingDeleteProfileId = null;
                }
            }

            float scrollBtnW = 48f;
            float scrollBtnH = 32f;
            float dnX = x + w - scrollBtnW;
            float upX = dnX - 8f - scrollBtnW;
            if (_ui.DrawCompactButton("Up", upX, y + 2f, scrollBtnW, scrollBtnH, _scrollRow > 0))
            {
                _scrollRow = MainMenuHubMath.ClampScrollRow(_scrollRow - 1, totalRows, GridVisibleRows);
                _pendingDeleteProfileId = null;
            }

            if (_ui.DrawCompactButton("Dn", dnX, y + 2f, scrollBtnW, scrollBtnH, _scrollRow < maxScrollRow))
            {
                _scrollRow = MainMenuHubMath.ClampScrollRow(_scrollRow + 1, totalRows, GridVisibleRows);
                _pendingDeleteProfileId = null;
            }

            float gridY = y + topBarH + 12f;
            if (_cachedProfiles.Count == 0)
            {
                _ui.DrawRect(x, gridY, w, 132f, EvoVUiTheme.BgCard);
                _ui.DrawText("No Saved Characters Yet", x + w * 0.5f, gridY + 34f, 0.34f, EvoVUiTheme.TextPrimary, Alignment.Center, Font.ChaletLondon);
                _ui.DrawText("Click '+ New Character' above to create a Hardcore Sandbox character.", x + w * 0.5f, gridY + 70f, 0.27f, EvoVUiTheme.TextMuted, Alignment.Center, Font.ChaletLondon);
                return;
            }

            float scrollRailPad = maxScrollRow > 0 ? 12f : 0f;
            float cardW = (w - ProfileCardGap - scrollRailPad) / GridColumns;
            int startIndex = _scrollRow * GridColumns;
            int maxCardsToDraw = GridVisibleRows * GridColumns;
            bool deleteActionTouchedThisFrame = false;

            for (int slot = 0; slot < maxCardsToDraw; slot++)
            {
                int idx = startIndex + slot;
                if (idx >= _cachedProfiles.Count)
                {
                    break;
                }

                int row = slot / GridColumns;
                int col = slot % GridColumns;
                float cx = x + col * (cardW + ProfileCardGap);
                float cy = gridY + row * (ProfileCardH + ProfileCardGap);

                CachedProfileCard card = _cachedProfiles[idx];
                bool cardHovered = _ui.Hit(cx, cy, cardW, ProfileCardH);

                _ui.DrawRect(cx, cy, cardW, ProfileCardH, cardHovered ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
                if (card.IsActiveInSandbox)
                {
                    _ui.DrawRect(cx, cy, cardW, 2f, EvoVUiTheme.AccentTeal);
                }

                _ui.DrawText(card.Name, cx + 14f, cy + 12f, 0.33f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(card.CashText, cx + 14f, cy + 42f, 0.28f, EvoVUiTheme.AccentTeal, Alignment.Left, Font.ChaletLondon);

                if (card.IsActiveInSandbox)
                {
                    _ui.DrawText("SANDBOX ACTIVE", cx + cardW - 14f, cy + 43f, 0.24f, EvoVUiTheme.AccentTeal, Alignment.Right, Font.ChaletLondon);
                }
                else if (card.IsLastPlayed)
                {
                    _ui.DrawText("LAST PLAYED", cx + cardW - 14f, cy + 43f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Right, Font.ChaletLondon);
                }

                _ui.DrawText(card.MetaText, cx + 14f, cy + 68f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

                float btnY = cy + 96f;
                float btnH = 32f;
                float playW = (cardW - 36f) * 0.5f;
                float delX = cx + 14f + playW + 8f;
                float delW = cardW - 28f - playW - 8f;

                string playLabel = card.IsActiveInSandbox
                    ? "ACTIVE"
                    : (_bannerSandboxActive ? "Switch" : "Play");

                bool playClicked = card.IsActiveInSandbox
                    ? _ui.DrawCompactButton(playLabel, cx + 14f, btnY, playW, btnH, false)
                    : _ui.DrawActionButton(playLabel, cx + 14f, btnY, playW, btnH, EvoVUiTheme.AccentTealDim, EvoVUiTheme.AccentTeal, EvoVUiTheme.TextPrimary);

                if (playClicked && !card.IsActiveInSandbox)
                {
                    _pendingDeleteProfileId = null;
                    Close();
                    _host.ActivateProfile(card.Profile);
                    return;
                }

                bool isPendingDelete = !card.IsActiveInSandbox &&
                    !string.IsNullOrEmpty(_pendingDeleteProfileId) &&
                    string.Equals(_pendingDeleteProfileId, card.Profile.Id, StringComparison.OrdinalIgnoreCase);

                bool deleteClicked;
                if (card.IsActiveInSandbox)
                {
                    deleteClicked = _ui.DrawCompactButton("In Use", delX, btnY, delW, btnH, false);
                }
                else if (isPendingDelete)
                {
                    deleteClicked = _ui.DrawActionButton("Confirm?", delX, btnY, delW, btnH, EvoVUiTheme.AccentCancel, EvoVUiTheme.AccentCancelHover, EvoVUiTheme.TextPrimary);
                }
                else
                {
                    deleteClicked = _ui.DrawCompactButton("Delete", delX, btnY, delW, btnH, true);
                }

                if (deleteClicked && !card.IsActiveInSandbox)
                {
                    deleteActionTouchedThisFrame = true;
                    if (!isPendingDelete)
                    {
                        _pendingDeleteProfileId = card.Profile.Id;
                    }
                    else
                    {
                        _pendingDeleteProfileId = null;
                        if (_host.DeleteProfile(card.Profile))
                        {
                            RefreshProfiles();
                        }
                        break;
                    }
                }
            }

            if (_ui.LeftJustPressed && !deleteActionTouchedThisFrame)
            {
                _pendingDeleteProfileId = null;
            }

            float gridTotalH = GridVisibleRows * ProfileCardH + (GridVisibleRows - 1) * ProfileCardGap;
            _ui.DrawScrollbar(x + w - 4f, gridY, gridTotalH, _scrollRow, maxScrollRow);
        }

        private void DrawWorldSettingsTab(float x, float y, float w)
        {
            float pedVal = MainMenuHubMath.QuantizeDensity(_host.PedDensity);
            string pedText = DensityLabels[(int)Math.Round(pedVal * 10f, MidpointRounding.AwayFromZero)];
            if (_ui.DrawSliderRow("hub_ped_density", "Pedestrian Density", pedVal, 0f, 1f, false, 10, pedText, x, y, w, out float nextPed))
            {
                _host.SetPedDensity(MainMenuHubMath.QuantizeDensity(nextPed));
            }

            float vehVal = MainMenuHubMath.QuantizeDensity(_host.VehicleDensity);
            string vehText = DensityLabels[(int)Math.Round(vehVal * 10f, MidpointRounding.AwayFromZero)];
            if (_ui.DrawSliderRow("hub_veh_density", "Vehicle Density", vehVal, 0f, 1f, false, 10, vehText, x, y + 76f, w, out float nextVeh))
            {
                _host.SetVehicleDensity(MainMenuHubMath.QuantizeDensity(nextVeh));
            }

            if (DrawToggleRow(
                x,
                y + 152f,
                w,
                "Police / Wanted Level",
                "Allow police dispatch and wanted levels while in Sandbox mode.",
                _host.EnableWanted))
            {
                _host.SetEnableWanted(!_host.EnableWanted);
            }
        }

        private void DrawDebugTab(float x, float y, float w)
        {
            if (DrawToggleRow(
                x,
                y,
                w,
                "Verbose Debug Log",
                "Write verbose debug diagnostics to evov.log.",
                _host.EnableDebugLog))
            {
                _host.SetEnableDebugLog(!_host.EnableDebugLog);
            }

            if (DrawToggleRow(
                x,
                y + 84f,
                w,
                "Telemetry Overlay",
                "Show compact HUD telemetry and recent Warn/Error entries on screen.",
                _host.ShowDebugOverlay))
            {
                _host.SetShowDebugOverlay(!_host.ShowDebugOverlay);
            }

            float rowY = y + 168f;
            const float rowH = 68f;
            bool hover = _ui.Hit(x, rowY, w, rowH);
            _ui.DrawRect(x, rowY, w, rowH, hover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
            _ui.DrawText("State Diagnostics Snapshot", x + 16f, rowY + 11f, 0.30f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("Write scheduler, StorySnapshot, config, and ped state to evov.log.", x + 16f, rowY + 37f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            const float btnW = 190f;
            const float btnH = 38f;
            if (_ui.DrawActionButton("Dump Snapshot", x + w - 16f - btnW, rowY + (rowH - btnH) * 0.5f, btnW, btnH, EvoVUiTheme.AccentTealDim, EvoVUiTheme.AccentTeal, EvoVUiTheme.TextPrimary))
            {
                _host.DumpStateSnapshotToLog();
            }
        }

        private bool DrawToggleRow(float x, float y, float w, string title, string subtitle, bool value)
        {
            const float rowH = 68f;
            bool hover = _ui.Hit(x, y, w, rowH);
            _ui.DrawRect(x, y, w, rowH, hover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
            _ui.DrawText(title, x + 16f, y + 11f, 0.30f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(subtitle, x + 16f, y + 37f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            const float pillW = 104f;
            const float pillH = 34f;
            return _ui.DrawPillButton(value ? "ON" : "OFF", x + w - 16f - pillW, y + (rowH - pillH) * 0.5f, pillW, pillH, value);
        }

        private void DrawFooter(float cardX, float footerY, float cardW, float innerX, float innerW)
        {
            _ui.DrawRect(cardX, footerY, cardW, 1f, EvoVUiTheme.BorderSubtle);
            _ui.DrawText("Press F7 or click Close to resume  |  Settings auto-save", innerX, footerY + 13f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(
                _bannerSandboxActive ? "Hardcore Survival Active" : "Story Mode Protected",
                innerX + innerW,
                footerY + 13f,
                0.24f,
                _bannerSandboxActive ? EvoVUiTheme.AccentTeal : EvoVUiTheme.TextMuted,
                Alignment.Right,
                Font.ChaletLondon);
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
