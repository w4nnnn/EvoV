using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using EvoV.Gangs;
using EvoV.Interiors;
using EvoV.Shops;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Phone
{
    /// <summary>
    /// Zero-GC 2D smartphone overlay rendered in the bottom-right corner using a crisp
    /// procedural minimalist palette. Compatible with both Enhanced and Legacy editions.
    /// </summary>
    internal sealed partial class PhoneUi
    {
        private const float PhoneWidth = 314f;
        private const float PhoneHeight = 564f;
        private const float MarginRight = 36f;
        private const float MarginBottom = 30f;
        private const float Bezel = 8f;
        private const float StatusBarHeight = 30f;

        private const float BannerWidth = 326f;
        private const float BannerHeight = 76f;

        private static readonly Color BezelColor = Color.FromArgb(248, 10, 13, 12);
        private static readonly Color BezelOutline = Color.FromArgb(235, 76, 98, 82);
        private static readonly Color IslandColor = Color.FromArgb(250, 5, 7, 6);
        private static readonly Color CameraDotColor = Color.FromArgb(220, 42, 68, 56);
        private static readonly Color StatusBarBg = Color.FromArgb(225, 9, 12, 10);
        private static readonly Color HomeBarColor = Color.FromArgb(145, 196, 212, 200);

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private readonly List<PhoneMessage> _threadBuffer = new List<PhoneMessage>(8);

        private readonly string _messagesIconPath;
        private readonly string _bankIconPath;
        private readonly string _settingsIconPath;
        private readonly string _propertyIconPath;
        private readonly string _contactsIconPath;
        private readonly string _retailPortalIconPath;
        private bool _wasPhoneVisible;

        public PhoneUi(string storageRoot = null)
        {
            string root = string.IsNullOrWhiteSpace(storageRoot) ? "scripts/EvoV" : storageRoot;
            _messagesIconPath = ResolveExistingIconPath(root, "messages.png");
            _bankIconPath = ResolveExistingIconPath(root, "maze_bank.png");
            _settingsIconPath = ResolveExistingIconPath(root, "settings.png");
            _propertyIconPath = ResolveExistingIconPath(root, "dynasty8.png");
            _contactsIconPath = ResolveExistingIconPath(root, "contacts.png");
            _retailPortalIconPath = ResolveExistingIconPath(root, "evobiz.png");
        }

        private static string ResolveExistingIconPath(string storageRoot, string fileName)
        {
            string fullPath = Path.Combine(storageRoot, "phone", "icons", fileName);
            return File.Exists(fullPath) ? fullPath : null;
        }

        public void Draw(
            PhoneState state,
            long nowMs,
            string clockText,
            string dayText,
            int bankBalance,
            int cashBalance,
            PropertyService propertyService = null,
            ShopBusinessService businessService = null,
            GangService gangService = null)
        {
            if (state == null)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            bool phoneVisible = state.IsVisuallyVisible(nowMs);

            PhoneIncomingBanner banner = state.GetActiveBanner(nowMs);
            if (banner != null && !phoneVisible)
            {
                DrawIncomingBanner(screenW, banner);
            }

            if (!phoneVisible)
            {
                if (_wasPhoneVisible)
                {
                    _wasPhoneVisible = false;
                    _canvas.FlushAllTrackedSprites();
                }

                return;
            }

            _wasPhoneVisible = true;

            // Smooth ease-out cubic slide-up / slide-down animation
            float easedSlide = UiMotion.EaseOutCubic(state.GetSlideProgress(nowMs));

            float x = screenW - PhoneWidth - MarginRight;
            float targetY = 1080f - PhoneHeight - MarginBottom;
            float y = targetY + (1f - easedSlide) * (PhoneHeight + MarginBottom + 36f);

            DrawPhoneShell(x, y, state, clockText);

            float contentX = x + Bezel;
            float contentY = y + Bezel + StatusBarHeight;
            float contentW = PhoneWidth - Bezel * 2f;
            float contentH = PhoneHeight - Bezel * 2f - StatusBarHeight - 10f;

            switch (state.CurrentScreen)
            {
                case PhoneScreen.Home:
                    DrawHomeScreen(contentX, contentY, contentW, contentH, state, clockText, dayText, bankBalance, cashBalance, propertyService, businessService, gangService);
                    break;

                case PhoneScreen.MessagesInbox:
                    DrawMessagesInbox(contentX, contentY, contentW, contentH, state);
                    break;

                case PhoneScreen.MessageDetail:
                    PhoneMessage openMsg = state.GetOpenMessage();
                    DrawMessageDetail(contentX, contentY, contentW, contentH, state, openMsg, nowMs);
                    break;

                case PhoneScreen.Bank:
                    DrawBankScreen(contentX, contentY, contentW, contentH, state, bankBalance, cashBalance);
                    break;

                case PhoneScreen.Settings:
                    DrawSettingsScreen(contentX, contentY, contentW, contentH, state);
                    break;

                case PhoneScreen.PropertyList:
                    DrawPropertyListScreen(contentX, contentY, contentW, contentH, state, propertyService, businessService);
                    break;

                case PhoneScreen.PropertyDetail:
                    DrawPropertyDetailScreen(contentX, contentY, contentW, contentH, state, propertyService);
                    break;

                case PhoneScreen.ContactsList:
                    DrawContactsScreen(contentX, contentY, contentW, contentH, state);
                    break;

                case PhoneScreen.ActiveCall:
                    DrawActiveCallScreen(contentX, contentY, contentW, contentH, state, nowMs);
                    break;

                case PhoneScreen.SmsCompose:
                    DrawSmsComposeScreen(contentX, contentY, contentW, contentH, state, nowMs);
                    break;

                case PhoneScreen.RetailPortal:
                    DrawRetailPortalScreen(contentX, contentY, contentW, contentH, state, businessService);
                    break;

                case PhoneScreen.GangsHub:
                    DrawGangsHubScreen(contentX, contentY, contentW, contentH, state, gangService);
                    break;
            }

            // Bottom home gesture indicator pill
            _canvas.DrawRect(x + (PhoneWidth - 96f) * 0.5f, y + PhoneHeight - Bezel - 6f, 96f, 3f, HomeBarColor);
            _canvas.FlushStaleSprites();
        }

        private void DrawPhoneShell(float x, float y, PhoneState state, string clockText)
        {
            // Soft outer drop shadow + sleek double-rimmed obsidian bezel
            _canvas.DrawRect(x + 6f, y + 8f, PhoneWidth, PhoneHeight, Color.FromArgb(125, 0, 0, 0));
            UiKit.Card(
                _canvas,
                x,
                y,
                PhoneWidth,
                PhoneHeight,
                new UiCardProps(background: BezelColor, borderColor: BezelOutline, borderThickness: 2f));

            float innerX = x + Bezel;
            float innerY = y + Bezel;
            float innerW = PhoneWidth - Bezel * 2f;
            float innerH = PhoneHeight - Bezel * 2f;

            // Procedural wallpaper background with subtle architectural grid & top theme accent
            DrawProceduralWallpaper(innerX, innerY, innerW, innerH, state.Settings.Wallpaper);
            _canvas.DrawOutline(innerX, innerY, innerW, innerH, 1f, UiColors.Divider);

            // Status bar + Dynamic Island pill
            _canvas.DrawRect(innerX, innerY, innerW, StatusBarHeight, StatusBarBg);

            const float islandW = 76f;
            const float islandH = 14f;
            float islandX = innerX + (innerW - islandW) * 0.5f;
            float islandY = innerY + (StatusBarHeight - islandH) * 0.5f;
            UiKit.Card(
                _canvas,
                islandX,
                islandY,
                islandW,
                islandH,
                new UiCardProps(background: IslandColor, borderColor: Color.FromArgb(180, 44, 58, 48), borderThickness: 1f));
            _canvas.DrawRect(islandX + islandW - 14f, islandY + 4f, 6f, 6f, CameraDotColor);

            _canvas.DrawTextCenteredY(
                clockText ?? "--:--",
                innerX + 10f,
                innerY,
                StatusBarHeight,
                0.23f,
                UiColors.Text,
                Alignment.Left,
                Font.ChaletLondon);

            string statusFlags = state.Settings.AirplaneMode
                ? "AIR"
                : (state.Settings.SilentMode ? "MUTE" : "5G");
            Color statusColor = state.Settings.AirplaneMode
                ? UiColors.Accent
                : (state.Settings.SilentMode ? UiColors.Warning : UiColors.Success);

            _canvas.DrawTextCenteredY(
                statusFlags + " 100%",
                innerX + innerW - 10f,
                innerY,
                StatusBarHeight,
                0.21f,
                statusColor,
                Alignment.Right,
                Font.ChaletLondon);

            UiKit.Divider(_canvas, innerX, innerY + StatusBarHeight - 1f, innerW, 1f, UiColors.Divider);
        }

        private void DrawProceduralWallpaper(float x, float y, float w, float h, PhoneWallpaperId wallpaper)
        {
            Color baseBg = GetWallpaperColor(wallpaper);
            Color accentTint = GetWallpaperAccent(wallpaper);
            Color gridLine = Color.FromArgb(22, accentTint.R, accentTint.G, accentTint.B);

            _canvas.DrawRect(x, y, w, h, baseBg);
            // Subtle top ambient gradient band
            _canvas.DrawRect(x, y + StatusBarHeight, w, 96f, Color.FromArgb(24, accentTint.R, accentTint.G, accentTint.B));
            _canvas.DrawRect(x, y + StatusBarHeight, w, 2f, Color.FromArgb(110, accentTint.R, accentTint.G, accentTint.B));

            // Fine procedural grid lines for sleek minimalist depth
            const float step = 36f;
            for (float gx = x + step; gx < x + w; gx += step)
            {
                _canvas.DrawRect(gx, y + StatusBarHeight, 1f, h - StatusBarHeight, gridLine);
            }
            for (float gy = y + StatusBarHeight + step; gy < y + h; gy += step)
            {
                _canvas.DrawRect(x, gy, w, 1f, gridLine);
            }
        }

        private void DrawHomeScreen(
            float x,
            float y,
            float w,
            float h,
            PhoneState state,
            string clockText,
            string dayText,
            int bankBalance,
            int cashBalance,
            PropertyService propertyService,
            ShopBusinessService businessService,
            GangService gangService)
        {
            // Big minimalist clock & day hero
            _canvas.DrawText(
                clockText ?? "--:--",
                x + w * 0.5f,
                y + 14f,
                0.74f,
                UiColors.Text,
                Alignment.Center,
                Font.ChaletLondon);
            _canvas.DrawText(
                (dayText ?? "Los Santos") + "  |  EvoV OS",
                x + w * 0.5f,
                y + 64f,
                0.23f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);

            // Compact quick-glance wallet pill
            float pillW = w - 32f;
            float pillX = x + 16f;
            float pillY = y + 88f;
            string walletSummary = $"BANK {HudFormatter.FormatCash(bankBalance)}   |   CASH {HudFormatter.FormatCash(cashBalance)}";
            string fittedWallet = _canvas.FitTextWithEllipsis(walletSummary, pillW - 14f, 0.20f, Font.ChaletLondon);
            UiKit.Badge(
                _canvas,
                pillX,
                pillY,
                pillW,
                26f,
                fittedWallet,
                new UiBadgeProps(
                    background: Color.FromArgb(200, 14, 19, 16),
                    textColor: UiColors.Success,
                    borderColor: UiColors.Divider,
                    outlineThickness: 1f,
                    textScale: 0.20f));

            // 3-column smartphone app grid
            const int cols = PhoneState.HomeGridColumns;
            const float padX = 16f;
            const float colGap = 12f;
            const float rowGap = 14f;
            const float labelH = 22f;
            float tileSize = (w - padX * 2f - colGap * (cols - 1)) / cols;
            float gridY = y + 128f;

            int unread = state.UnreadCount;
            int activeProps = propertyService != null
                ? propertyService.GetOwnedCount() + propertyService.GetRentedCount()
                : 0;
            int managedShops = state.GetManagedBusinesses(businessService).Count;

            DrawHomeGridTile(
                0, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Messages", "SMS", _messagesIconPath, UiColors.Accent,
                unread > 0 ? unread.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Messages);

            DrawHomeGridTile(
                1, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Maze Bank", "$", _bankIconPath, UiColors.Success,
                null,
                state.HomeSelectedIndex == (int)PhoneAppId.Bank);

            DrawHomeGridTile(
                2, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Settings", "CFG", _settingsIconPath, Color.FromArgb(255, 148, 163, 184),
                null,
                state.HomeSelectedIndex == (int)PhoneAppId.Settings);

            DrawHomeGridTile(
                3, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Dynasty 8", "D8", _propertyIconPath, UiColors.Warning,
                activeProps > 0 ? activeProps.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Property);

            DrawHomeGridTile(
                4, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Kontak", "NPC", _contactsIconPath, UiColors.Matcha,
                state.Contacts.Count > 0 ? state.Contacts.Count.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Contacts);

            DrawHomeGridTile(
                5, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "EvoBiz", "BIZ", _retailPortalIconPath, UiColors.CatConsumable,
                managedShops > 0 ? managedShops.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.RetailPortal);

            int ownedTurf = gangService != null && gangService.HasGang
                ? gangService.GetOwnedZones(gangService.PlayerGangId).Count
                : 0;
            DrawHomeGridTile(
                6, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "TurfNet", "GNG", null, Color.FromArgb(255, 239, 68, 68),
                ownedTurf > 0 ? ownedTurf.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Gangs);

            // Compact selected-app status card at bottom of home screen
            float cardX = x + 14f;
            float cardW = w - 28f;
            float infoY = y + h - 76f;
            string selectedTitle;
            string selectedSummary;
            Color cardAccent;
            switch ((PhoneAppId)state.HomeSelectedIndex)
            {
                case PhoneAppId.Messages:
                    selectedTitle = "MESSAGES";
                    selectedSummary = unread > 0 ? $"{unread} pesan belum dibaca" : $"{state.Messages.Count} pesan tersimpan";
                    cardAccent = UiColors.Accent;
                    break;
                case PhoneAppId.Bank:
                    selectedTitle = "MAZE BANK";
                    selectedSummary = $"{state.Transactions.Count} riwayat transaksi tercatat";
                    cardAccent = UiColors.Success;
                    break;
                case PhoneAppId.Property:
                    selectedTitle = "DYNASTY 8";
                    selectedSummary = propertyService != null && activeProps > 0
                        ? $"{propertyService.GetOwnedCount()} milik  |  {propertyService.GetRentedCount()} sewa aktif"
                        : "Survei, sewa & beli properti Los Santos";
                    cardAccent = UiColors.Warning;
                    break;
                case PhoneAppId.Contacts:
                    selectedTitle = "KONTAK NPC";
                    selectedSummary = state.Contacts.Count > 0
                        ? $"{state.Contacts.Count} kenalan tersimpan (Enter: panggil)"
                        : "Ajak akrab NPC lalu simpan kontaknya";
                    cardAccent = UiColors.Matcha;
                    break;
                case PhoneAppId.RetailPortal:
                    selectedTitle = "EVOBIZ.LS";
                    selectedSummary = managedShops > 0
                        ? $"{managedShops} toko aktif  |  Kelola restok & sewa"
                        : "Portal web manajemen toko ritel";
                    cardAccent = UiColors.CatConsumable;
                    break;
                case PhoneAppId.Gangs:
                    selectedTitle = "TURFNET";
                    selectedSummary = gangService != null && gangService.HasGang
                        ? $"{gangService.GetPlayerGang()?.Name ?? "Gang"}  |  {ownedTurf} zona dikuasai"
                        : "Gabung faksi atau bentuk gang baru";
                    cardAccent = Color.FromArgb(255, 239, 68, 68);
                    break;
                default:
                    selectedTitle = "SETTINGS";
                    selectedSummary = BuildSettingsSummary(state.Settings);
                    cardAccent = Color.FromArgb(255, 148, 163, 184);
                    break;
            }

            UiKit.Card(
                _canvas,
                cardX,
                infoY,
                cardW,
                48f,
                new UiCardProps(
                    background: Color.FromArgb(228, 15, 20, 17),
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1f,
                    leftAccentColor: cardAccent,
                    leftAccentWidth: 3f));
            _canvas.DrawText(
                selectedTitle,
                cardX + 12f,
                infoY + 6f,
                0.20f,
                cardAccent,
                Alignment.Left,
                Font.ChaletLondon);
            string fittedInfo = _canvas.FitTextWithEllipsis(selectedSummary, cardW - 22f, 0.22f, Font.ChaletLondon);
            _canvas.DrawText(
                fittedInfo,
                cardX + 12f,
                infoY + 24f,
                0.22f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            // Uniform bottom keybind hint
            _canvas.DrawText(
                "[ARROWS] Pilih  |  [ENTER] Buka  |  [P] Tutup",
                x + w * 0.5f,
                y + h - 20f,
                0.18f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawHomeGridTile(
            int index,
            int cols,
            float gridX,
            float gridY,
            float tileSize,
            float colGap,
            float rowGap,
            float labelH,
            string label,
            string iconText,
            string iconPath,
            Color iconAccent,
            string badgeText,
            bool selected)
        {
            int col = index % cols;
            int row = index / cols;
            float tx = gridX + col * (tileSize + colGap);
            float ty = gridY + row * (tileSize + labelH + rowGap);

            Color bg = selected ? Color.FromArgb(240, 26, 36, 30) : Color.FromArgb(215, 16, 22, 18);
            Color border = selected ? iconAccent : UiColors.OutlineVariant;

            UiKit.Card(
                _canvas,
                tx,
                ty,
                tileSize,
                tileSize,
                new UiCardProps(background: bg, borderColor: border, borderThickness: selected ? 2f : 1f));

            // Top color accent strip inside app tile
            _canvas.DrawRect(tx + 2f, ty + 2f, tileSize - 4f, selected ? 4f : 2f, iconAccent);

            if (!string.IsNullOrEmpty(iconPath))
            {
                // Render crisp PNG app sprite centered inside the tile
                float spritePad = selected ? 10f : 12f;
                float spriteSize = tileSize - spritePad * 2f;
                Color tint = selected ? Color.White : Color.FromArgb(230, 232, 236, 234);
                _canvas.DrawTexture(iconPath, tx + spritePad, ty + spritePad + 2f, spriteSize, spriteSize, tint, bypassThrottle: true);
            }
            else
            {
                // Procedural tinted glyph fallback when PNG asset is absent
                float innerPad = 12f;
                float innerSize = tileSize - innerPad * 2f;
                _canvas.DrawRect(tx + innerPad, ty + innerPad + 2f, innerSize, innerSize - 2f, Color.FromArgb(40, iconAccent.R, iconAccent.G, iconAccent.B));

                _canvas.DrawTextCenteredY(
                    iconText,
                    tx + tileSize * 0.5f,
                    ty + 2f,
                    tileSize,
                    0.33f,
                    selected ? UiColors.Text : iconAccent,
                    Alignment.Center,
                    Font.ChaletLondon);
            }

            if (!string.IsNullOrEmpty(badgeText))
            {
                const float badgeW = 24f;
                const float badgeH = 19f;
                float bx = tx + tileSize - badgeW + 4f;
                float by = ty - 5f;
                UiKit.Badge(
                    _canvas,
                    bx,
                    by,
                    badgeW,
                    badgeH,
                    badgeText,
                    new UiBadgeProps(background: UiColors.Accent, textColor: UiColors.OnAccent, textScale: 0.20f));
            }

            string fittedLabel = _canvas.FitTextWithEllipsis(label, tileSize + 8f, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(
                fittedLabel,
                tx + tileSize * 0.5f,
                ty + tileSize + 5f,
                0.21f,
                selected ? UiColors.Text : UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawAppHeader(float x, float y, float w, string title, string rightTag)
        {
            const float headerH = 40f;
            _canvas.DrawRect(x, y, w, headerH, Color.FromArgb(232, 14, 19, 16));
            UiKit.Divider(_canvas, x, y + headerH - 1f, w, 1f, UiColors.Divider);

            string fittedTitle = _canvas.FitTextWithEllipsis(title ?? string.Empty, w - 96f, 0.27f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedTitle, x + 12f, y, headerH, 0.27f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            if (!string.IsNullOrEmpty(rightTag))
            {
                _canvas.DrawTextCenteredY(rightTag, x + w - 12f, y, headerH, 0.20f, UiColors.Accent, Alignment.Right, Font.ChaletLondon);
            }
        }

        private void DrawIncomingBanner(float screenW, PhoneIncomingBanner banner)
        {
            float bx = screenW - BannerWidth - MarginRight;
            float by = 1080f - BannerHeight - MarginBottom;

            _canvas.DrawRect(bx + 4f, by + 5f, BannerWidth, BannerHeight, Color.FromArgb(100, 0, 0, 0));
            UiKit.Card(
                _canvas,
                bx,
                by,
                BannerWidth,
                BannerHeight,
                new UiCardProps(
                    background: Color.FromArgb(238, 14, 19, 16),
                    borderColor: UiColors.Accent,
                    borderThickness: 1.5f,
                    leftAccentColor: UiColors.Accent,
                    leftAccentWidth: 4f));

            _canvas.DrawText("SMS BARU", bx + 14f, by + 7f, 0.19f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
            string sender = _canvas.FitTextWithEllipsis(banner.Sender, BannerWidth - 110f, 0.24f, Font.ChaletLondon);
            _canvas.DrawText(sender, bx + 84f, by + 6f, 0.24f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            string preview = _canvas.FitTextWithEllipsis(banner.Preview, BannerWidth - 26f, 0.23f, Font.ChaletLondon);
            _canvas.DrawText(preview, bx + 14f, by + 32f, 0.23f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            _canvas.DrawText("Tekan [P] untuk membuka HP", bx + 14f, by + 54f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
        }

        private static string BuildSettingsSummary(PhoneSettings settings)
        {
            if (settings == null)
            {
                return "Normal";
            }

            if (settings.AirplaneMode)
            {
                return "Airplane ON  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
            }

            if (settings.SilentMode)
            {
                return "Silent ON  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
            }

            return "Normal  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
        }

        private static Color GetWallpaperColor(PhoneWallpaperId wallpaper)
        {
            switch (wallpaper)
            {
                case PhoneWallpaperId.MidnightPink:
                    return Color.FromArgb(240, 24, 14, 22);
                case PhoneWallpaperId.CarbonSlate:
                    return Color.FromArgb(240, 15, 19, 25);
                case PhoneWallpaperId.DeepMoss:
                    return Color.FromArgb(240, 13, 22, 17);
                default:
                    return Color.FromArgb(240, 14, 18, 16);
            }
        }

        private static Color GetWallpaperAccent(PhoneWallpaperId wallpaper)
        {
            switch (wallpaper)
            {
                case PhoneWallpaperId.MidnightPink:
                    return Color.FromArgb(255, 236, 72, 153);
                case PhoneWallpaperId.CarbonSlate:
                    return Color.FromArgb(255, 148, 163, 184);
                case PhoneWallpaperId.DeepMoss:
                    return Color.FromArgb(255, 74, 222, 128);
                default:
                    return Color.FromArgb(255, 134, 186, 146);
            }
        }
    }
}
