using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.UI;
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

        public PhoneUi(string storageRoot = null)
        {
            string root = string.IsNullOrWhiteSpace(storageRoot) ? "scripts/EvoV" : storageRoot;
            _messagesIconPath = ResolveExistingIconPath(root, "messages.png");
            _bankIconPath = ResolveExistingIconPath(root, "maze_bank.png");
            _settingsIconPath = ResolveExistingIconPath(root, "settings.png");
            _propertyIconPath = ResolveExistingIconPath(root, "dynasty8.png");
            _contactsIconPath = ResolveExistingIconPath(root, "contacts.png");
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
            PropertyService propertyService = null)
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
                return;
            }

            // Smooth ease-out cubic slide-up / slide-down animation
            float rawSlide = state.GetSlideProgress(nowMs);
            float inv = 1f - rawSlide;
            float easedSlide = 1f - inv * inv * inv;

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
                    DrawHomeScreen(contentX, contentY, contentW, contentH, state, clockText, dayText, bankBalance, cashBalance, propertyService);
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
                    DrawPropertyListScreen(contentX, contentY, contentW, contentH, state, propertyService);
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
            }

            // Bottom home gesture indicator pill
            _canvas.DrawRect(x + (PhoneWidth - 96f) * 0.5f, y + PhoneHeight - Bezel - 6f, 96f, 3f, HomeBarColor);
        }

        private void DrawPhoneShell(float x, float y, PhoneState state, string clockText)
        {
            // Soft outer drop shadow + sleek double-rimmed obsidian bezel
            _canvas.DrawRect(x + 6f, y + 8f, PhoneWidth, PhoneHeight, Color.FromArgb(125, 0, 0, 0));
            _canvas.DrawRect(x, y, PhoneWidth, PhoneHeight, BezelColor);
            _canvas.DrawOutline(x, y, PhoneWidth, PhoneHeight, 2f, BezelOutline);

            float innerX = x + Bezel;
            float innerY = y + Bezel;
            float innerW = PhoneWidth - Bezel * 2f;
            float innerH = PhoneHeight - Bezel * 2f;

            // Procedural wallpaper background with subtle architectural grid & top theme accent
            DrawProceduralWallpaper(innerX, innerY, innerW, innerH, state.Settings.Wallpaper);
            _canvas.DrawOutline(innerX, innerY, innerW, innerH, 1f, InventoryPalette.Divider);

            // Status bar + Dynamic Island pill
            _canvas.DrawRect(innerX, innerY, innerW, StatusBarHeight, StatusBarBg);

            const float islandW = 76f;
            const float islandH = 14f;
            float islandX = innerX + (innerW - islandW) * 0.5f;
            float islandY = innerY + (StatusBarHeight - islandH) * 0.5f;
            _canvas.DrawRect(islandX, islandY, islandW, islandH, IslandColor);
            _canvas.DrawOutline(islandX, islandY, islandW, islandH, 1f, Color.FromArgb(180, 44, 58, 48));
            _canvas.DrawRect(islandX + islandW - 14f, islandY + 4f, 6f, 6f, CameraDotColor);

            _canvas.DrawTextCenteredY(
                clockText ?? "--:--",
                innerX + 10f,
                innerY,
                StatusBarHeight,
                0.23f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);

            string statusFlags = state.Settings.AirplaneMode
                ? "AIR"
                : (state.Settings.SilentMode ? "MUTE" : "5G");
            Color statusColor = state.Settings.AirplaneMode
                ? InventoryPalette.Accent
                : (state.Settings.SilentMode ? InventoryPalette.Warning : InventoryPalette.Success);

            _canvas.DrawTextCenteredY(
                statusFlags + " 100%",
                innerX + innerW - 10f,
                innerY,
                StatusBarHeight,
                0.21f,
                statusColor,
                Alignment.Right,
                Font.ChaletLondon);

            _canvas.DrawRect(innerX, innerY + StatusBarHeight - 1f, innerW, 1f, InventoryPalette.Divider);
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
            PropertyService propertyService)
        {
            // Big minimalist clock & day hero
            _canvas.DrawText(
                clockText ?? "--:--",
                x + w * 0.5f,
                y + 14f,
                0.74f,
                InventoryPalette.Text,
                Alignment.Center,
                Font.ChaletLondon);
            _canvas.DrawText(
                (dayText ?? "Los Santos") + "  |  EvoV OS",
                x + w * 0.5f,
                y + 64f,
                0.23f,
                InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);

            // Compact quick-glance wallet pill
            float pillW = w - 32f;
            float pillX = x + 16f;
            float pillY = y + 88f;
            _canvas.DrawRect(pillX, pillY, pillW, 26f, Color.FromArgb(200, 14, 19, 16));
            _canvas.DrawOutline(pillX, pillY, pillW, 26f, 1f, InventoryPalette.Divider);
            string walletSummary = $"BANK {HudFormatter.FormatCash(bankBalance)}   |   CASH {HudFormatter.FormatCash(cashBalance)}";
            string fittedWallet = _canvas.FitTextWithEllipsis(walletSummary, pillW - 14f, 0.20f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(
                fittedWallet,
                pillX + pillW * 0.5f,
                pillY,
                26f,
                0.20f,
                InventoryPalette.Success,
                Alignment.Center,
                Font.ChaletLondon);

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

            DrawHomeGridTile(
                0, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Messages", "SMS", _messagesIconPath, InventoryPalette.Accent,
                unread > 0 ? unread.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Messages);

            DrawHomeGridTile(
                1, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Maze Bank", "$", _bankIconPath, InventoryPalette.Success,
                null,
                state.HomeSelectedIndex == (int)PhoneAppId.Bank);

            DrawHomeGridTile(
                2, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Settings", "CFG", _settingsIconPath, Color.FromArgb(255, 148, 163, 184),
                null,
                state.HomeSelectedIndex == (int)PhoneAppId.Settings);

            DrawHomeGridTile(
                3, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Dynasty 8", "D8", _propertyIconPath, InventoryPalette.Warning,
                activeProps > 0 ? activeProps.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Property);

            DrawHomeGridTile(
                4, cols, x + padX, gridY, tileSize, colGap, rowGap, labelH,
                "Kontak", "NPC", _contactsIconPath, InventoryPalette.Matcha,
                state.Contacts.Count > 0 ? state.Contacts.Count.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Contacts);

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
                    cardAccent = InventoryPalette.Accent;
                    break;
                case PhoneAppId.Bank:
                    selectedTitle = "MAZE BANK";
                    selectedSummary = $"{state.Transactions.Count} riwayat transaksi tercatat";
                    cardAccent = InventoryPalette.Success;
                    break;
                case PhoneAppId.Property:
                    selectedTitle = "DYNASTY 8";
                    selectedSummary = propertyService != null && activeProps > 0
                        ? $"{propertyService.GetOwnedCount()} milik  |  {propertyService.GetRentedCount()} sewa aktif"
                        : "Survei, sewa & beli properti Los Santos";
                    cardAccent = InventoryPalette.Warning;
                    break;
                case PhoneAppId.Contacts:
                    selectedTitle = "KONTAK NPC";
                    selectedSummary = state.Contacts.Count > 0
                        ? $"{state.Contacts.Count} kenalan tersimpan (Enter: panggil)"
                        : "Ajak akrab NPC lalu simpan kontaknya";
                    cardAccent = InventoryPalette.Matcha;
                    break;
                default:
                    selectedTitle = "SETTINGS";
                    selectedSummary = BuildSettingsSummary(state.Settings);
                    cardAccent = Color.FromArgb(255, 148, 163, 184);
                    break;
            }

            _canvas.DrawRect(cardX, infoY, cardW, 48f, Color.FromArgb(228, 15, 20, 17));
            _canvas.DrawOutline(cardX, infoY, cardW, 48f, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(cardX, infoY, 3f, 48f, cardAccent);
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
                InventoryPalette.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            // Uniform bottom keybind hint
            _canvas.DrawText(
                "[ARROWS] Pilih  |  [ENTER] Buka  |  [P] Tutup",
                x + w * 0.5f,
                y + h - 20f,
                0.18f,
                InventoryPalette.TextMuted,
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
            Color border = selected ? iconAccent : InventoryPalette.OutlineVariant;

            _canvas.DrawRect(tx, ty, tileSize, tileSize, bg);
            _canvas.DrawOutline(tx, ty, tileSize, tileSize, selected ? 2f : 1f, border);

            // Top color accent strip inside app tile
            _canvas.DrawRect(tx + 2f, ty + 2f, tileSize - 4f, selected ? 4f : 2f, iconAccent);

            if (!string.IsNullOrEmpty(iconPath))
            {
                // Render crisp PNG app sprite centered inside the tile
                float spritePad = selected ? 10f : 12f;
                float spriteSize = tileSize - spritePad * 2f;
                Color tint = selected ? InventoryPalette.White : Color.FromArgb(230, 232, 236, 234);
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
                    selected ? InventoryPalette.Text : iconAccent,
                    Alignment.Center,
                    Font.ChaletLondon);
            }

            if (!string.IsNullOrEmpty(badgeText))
            {
                float badgeW = 24f;
                float badgeH = 19f;
                float bx = tx + tileSize - badgeW + 4f;
                float by = ty - 5f;
                _canvas.DrawRect(bx, by, badgeW, badgeH, InventoryPalette.Accent);
                _canvas.DrawTextCenteredY(
                    badgeText,
                    bx + badgeW * 0.5f,
                    by,
                    badgeH,
                    0.20f,
                    InventoryPalette.OnAccent,
                    Alignment.Center,
                    Font.ChaletLondon);
            }

            string fittedLabel = _canvas.FitTextWithEllipsis(label, tileSize + 8f, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(
                fittedLabel,
                tx + tileSize * 0.5f,
                ty + tileSize + 5f,
                0.21f,
                selected ? InventoryPalette.Text : InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawAppHeader(float x, float y, float w, string title, string rightTag)
        {
            const float headerH = 40f;
            _canvas.DrawRect(x, y, w, headerH, Color.FromArgb(232, 14, 19, 16));
            _canvas.DrawRect(x, y + headerH - 1f, w, 1f, InventoryPalette.Divider);

            string fittedTitle = _canvas.FitTextWithEllipsis(title ?? string.Empty, w - 96f, 0.27f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedTitle, x + 12f, y, headerH, 0.27f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            if (!string.IsNullOrEmpty(rightTag))
            {
                _canvas.DrawTextCenteredY(rightTag, x + w - 12f, y, headerH, 0.20f, InventoryPalette.Accent, Alignment.Right, Font.ChaletLondon);
            }
        }

        private void DrawIncomingBanner(float screenW, PhoneIncomingBanner banner)
        {
            float bx = screenW - BannerWidth - MarginRight;
            float by = 1080f - BannerHeight - MarginBottom;

            _canvas.DrawRect(bx + 4f, by + 5f, BannerWidth, BannerHeight, Color.FromArgb(100, 0, 0, 0));
            _canvas.DrawRect(bx, by, BannerWidth, BannerHeight, Color.FromArgb(238, 14, 19, 16));
            _canvas.DrawOutline(bx, by, BannerWidth, BannerHeight, 1.5f, InventoryPalette.Accent);
            _canvas.DrawRect(bx, by, 4f, BannerHeight, InventoryPalette.Accent);

            _canvas.DrawText("SMS BARU", bx + 14f, by + 7f, 0.19f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
            string sender = _canvas.FitTextWithEllipsis(banner.Sender, BannerWidth - 110f, 0.24f, Font.ChaletLondon);
            _canvas.DrawText(sender, bx + 84f, by + 6f, 0.24f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            string preview = _canvas.FitTextWithEllipsis(banner.Preview, BannerWidth - 26f, 0.23f, Font.ChaletLondon);
            _canvas.DrawText(preview, bx + 14f, by + 32f, 0.23f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            _canvas.DrawText("Tekan [P] untuk membuka HP", bx + 14f, by + 54f, 0.18f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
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
