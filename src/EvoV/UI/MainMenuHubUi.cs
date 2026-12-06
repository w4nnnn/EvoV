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
    internal sealed partial class MainMenuHubUi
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
