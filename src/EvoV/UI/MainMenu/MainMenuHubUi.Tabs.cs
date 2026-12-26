using System;
using EvoV.Core;
using System.Drawing;
using System.Globalization;
using EvoV.Inventory;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    internal sealed partial class MainMenuHubUi
    {
        private static readonly string[] SettingsCategoryTitles =
        {
            "Umum & Tombol",
            "Dunia & AI",
            "Mekanik & Carry",
            "Data & Diagnostik",
            "Dev Inventory"
        };

        private static readonly string[] SettingsCategorySubtitles =
        {
            "Atur pintasan keyboard utama dan interval penyimpanan otomatis.",
            "Kendalikan kepadatan populasi, sistem buronan, dan perilaku ancaman NPC.",
            "Sesuaikan jarak angkut tubuh, durasi menyerah, dan batas cooldown rampok.",
            "Kelola log diagnostik, snapshot sistem, dan pemulihan pengaturan default.",
            "Menu developer untuk menambah uang, makanan, medis, senjata, dan mengatur tas Sandbox."
        };

        private static readonly string[] DevCashLabels = { "+$1K", "+$10K", "+$100K", "Reset $0" };
        private static readonly string[] DevMoneyLabels = { "+$10K Kotor", "+$50K Bank", "+$250K Bank" };
        private static readonly string[] DevFoodLabels = { "Burger x5", "Air x5", "Kopi x5", "Energy x5", "Snack x5" };
        private static readonly string[] DevMedLabels = { "Perban x5", "Painkiller x5", "Medkit x3", "Armor x2" };
        private static readonly string[] DevLightWeaponLabels = { "Pistol", "Micro SMG", "SMG", "Stun Gun" };
        private static readonly string[] DevHeavyWeaponLabels = { "Shotgun", "Carbine", "Assault", "Sniper" };
        private static readonly string[] DevMeleeGearLabels = { "Pisau", "Bat", "Linggis", "Senter", "Lockpick x3" };
        private static readonly string[] DevUtilityLabels = { "HP", "Radio", "Repair x2", "Joran", "Umpan x10" };

        private static readonly string[] MenuKeyCandidates = { "F7", "F8", "F9", "F10", "F11" };
        private static readonly string[] InventoryKeyCandidates = { "I", "B", "K", "Tab", "O" };
        private static readonly string[] RestrainKeyCandidates = { "T", "R", "U", "X", "Z" };

        private static readonly int[] AutoSaveValues = { 0, 15, 30, 60, 120 };
        private static readonly string[] AutoSaveLabels = { "Mati", "15d", "30d", "60d", "120d" };

        private static readonly float[] ThreatRadiusValues = { 1.5f, 2.0f, 3.0f, 5.0f };
        private static readonly string[] ThreatRadiusLabels = { "1.5m", "2.0m", "3.0m", "5.0m" };

        private static readonly float[] NpcHealthValues = { 1.0f, 2.0f, 3.0f, 5.0f };
        private static readonly string[] NpcHealthLabels = { "1x", "2x", "3x", "5x" };

        private static readonly float[] CarryDistValues = { 1.2f, 1.8f, 2.5f, 3.5f };
        private static readonly string[] CarryDistLabels = { "1.2m", "1.8m", "2.5m", "3.5m" };

        private static readonly int[] SurrenderSecValues = { 15, 30, 60, 90 };
        private static readonly string[] SurrenderSecLabels = { "15d", "30d", "60d", "90d" };

        private static readonly int[] RobberyMinValues = { 1, 5, 10, 20 };
        private static readonly string[] RobberyMinLabels = { "1m", "5m", "10m", "20m" };

        private static readonly float[] WoundedFracValues = { 0.05f, 0.10f, 0.20f, 0.30f };
        private static readonly string[] WoundedFracLabels = { "5%", "10%", "20%", "30%" };

        private static readonly int[] WoundedLockValues = { 10, 20, 40, 60 };
        private static readonly string[] WoundedLockLabels = { "10d", "20d", "40d", "60d" };

        private static readonly int[] LogSizeValues = { 512, 1024, 2048, 4096 };
        private static readonly string[] LogSizeLabels = { "512KB", "1MB", "2MB", "4MB" };

        private static readonly string[] AiProviderValues = { "ollama", "gemini", "openai", "coarena", "bansos" };
        private static readonly string[] AiProviderLabels = { "Ollama", "Gemini", "OpenAI", "CoArena", "Bansos" };

        private static readonly string[] OllamaModelValues = { "qwen3:0.6b", "llama3.2:3b", "qwen2.5:3b", "gemma2:2b", "mistral" };
        private static readonly string[] OllamaModelLabels = { "Qwen3 0.6B", "Llama 3.2", "Qwen 2.5", "Gemma 2", "Mistral" };

        private static readonly string[] GeminiModelValues = { "gemma-4-26b-a4b-it", "gemma-4-31b-it", "gemini-3.5-flash-lite" };
        private static readonly string[] GeminiModelLabels = { "Gemma 4 26B", "Gemma 4 31B", "3.5 Flash Lite" };

        private static readonly string[] AiApiKeyActionLabels = { "Tempel Key", "Hapus Key", "Muat Config" };

        private static readonly string[] OpenAiModelValues = { "gpt-4o-mini", "gpt-4.1-mini", "gpt-4o" };
        private static readonly string[] OpenAiModelLabels = { "4o-mini", "4.1-mini", "4o" };

        private static readonly string[] CoArenaModelValues = { "deepseek-v4-1-flash-1017", "gpt-6-luna" };
        private static readonly string[] CoArenaModelLabels = { "DeepSeek v4.1 Flash", "GPT-6 Luna" };

        private static readonly string[] BansosModelValues = { "deepseek-v4.1-flash-1214", "deepseek-v4.1-flash-1017" };
        private static readonly string[] BansosModelLabels = { "DS v4.1 (1214)", "DS v4.1 (1017)" };

        private static readonly int[] AiTimeoutValues = { 4000, 8000, 12000, 18000 };
        private static readonly string[] AiTimeoutLabels = { "4d", "8d", "12d", "18d" };

        private void DrawSettingsView()
        {
            MainMenuLayout.SettingsBounds layout = MainMenuLayout.ComputeSettingsBounds(GameScreen.AspectRatio);

            UiKit.Backdrop(_ui, layout.ScreenW);
            UiKit.Card(
                _ui,
                layout.Card.X,
                layout.Card.Y,
                layout.Card.W,
                layout.Card.H,
                new UiCardProps(background: UiColors.Bg, borderColor: UiColors.OutlineVariant, borderThickness: 1f));

            if (DrawSettingsHeader(layout.Header))
            {
                return;
            }

            DrawSettingsSidebar(layout.Sidebar);
            DrawSettingsPanel(layout);
        }

        private bool DrawSettingsHeader(InventoryUiLayout.RectF header)
        {
            const float btnH = 34f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;

            // Left: "< Kembali" + Gear + "PENGATURAN MOD".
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
                _inSettingsView = false;
                _pendingResetConfirm = false;
                _settingsScrollOffset = 0;
                return true;
            }

            float titleX = header.X + backW + 16f;
            DrawGearGlyph(titleX, header.Y + (header.H - 12f) * 0.5f, UiColors.Accent);
            _ui.DrawTextCenteredY("PENGATURAN MOD", titleX + 18f, header.Y, header.H, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Right: Save CTA + optional saved status pill.
            const string saveLabel = "SIMPAN PENGATURAN";
            float saveW = _ui.MeasureTextWidth(saveLabel, 0.21f, Font.ChaletLondon) + 28f;
            float saveX = header.Right - saveW;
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

            if (!string.IsNullOrEmpty(_statusToast) && Game.GameTime <= _statusToastUntilMs)
            {
                float toastW = _ui.MeasureTextWidth(_statusToast, 0.19f, Font.ChaletLondon) + 20f;
                float toastX = saveX - 10f - toastW;
                UiKit.Badge(
                    _ui,
                    toastX,
                    btnY + 3f,
                    toastW,
                    btnH - 6f,
                    _statusToast,
                    new UiBadgeProps(
                        background: UiColors.Surface,
                        textColor: _statusToastColor,
                        borderColor: _statusToastColor,
                        outlineThickness: 1f,
                        textScale: 0.19f));
            }

            return false;
        }

        private void DrawSettingsSidebar(InventoryUiLayout.RectF sidebar)
        {
            UiKit.Card(
                _ui,
                sidebar.X,
                sidebar.Y,
                sidebar.W,
                sidebar.H,
                new UiCardProps(background: UiColors.Surface, borderColor: UiColors.OutlineVariant, borderThickness: 1f));

            // Top LemonUI Pink Banner ("KATEGORI" + "1 / 4").
            const float bannerH = 38f;
            _ui.DrawRect(sidebar.X, sidebar.Y, sidebar.W, bannerH, UiColors.Accent);
            _ui.DrawTextCenteredY("KATEGORI", sidebar.X + 14f, sidebar.Y, bannerH, 0.25f, UiColors.OnAccent, Alignment.Left, Font.ChaletComprimeCologne);
            string counter = $"{(int)_activeCategory + 1} / {SettingsCategoryTitles.Length}";
            _ui.DrawTextCenteredY(counter, sidebar.Right - 14f, sidebar.Y, bannerH, 0.20f, UiColors.OnAccent, Alignment.Right, Font.ChaletLondon);

            const float itemPad = 8f;
            const float itemH = 46f;
            const float itemGap = 6f;
            float itemW = sidebar.W - itemPad * 2f;
            float itemY = sidebar.Y + bannerH + 10f;

            for (int i = 0; i < SettingsCategoryTitles.Length; i++)
            {
                float ry = itemY + i * (itemH + itemGap);
                bool active = (int)_activeCategory == i;
                bool hover = _ui.Hit(sidebar.X + itemPad, ry, itemW, itemH);

                Color bg = active
                    ? UiColors.SlotActive
                    : (hover ? UiColors.SlotHover : UiColors.Surface);
                Color border = active
                    ? UiColors.Success
                    : (hover ? UiColors.Outline : UiColors.OutlineVariant);
                Color fg = active ? UiColors.Text : (hover ? UiColors.Text : UiColors.TextSecondary);

                UiKit.Card(_ui, sidebar.X + itemPad, ry, itemW, itemH, new UiCardProps(background: bg, borderColor: border, borderThickness: 1f));

                _ui.DrawTextCenteredY(SettingsCategoryTitles[i], sidebar.X + itemPad + 12f, ry, itemH, 0.23f, fg, Alignment.Left, Font.ChaletLondon);
                if (active)
                {
                    _ui.DrawTextCenteredY(">", sidebar.Right - itemPad - 12f, ry, itemH, 0.24f, UiColors.Success, Alignment.Right, Font.ChaletLondon);
                }

                if (hover && _ui.LeftJustPressed && !active)
                {
                    _activeCategory = (SettingsCategory)i;
                    _settingsScrollOffset = 0;
                    _pendingResetConfirm = false;
                    _pendingClearInvConfirm = false;
                }
            }
        }

        private void DrawSettingsPanel(MainMenuLayout.SettingsBounds layout)
        {
            InventoryUiLayout.RectF panel = layout.ContentPanel;
            UiKit.Card(
                _ui,
                panel.X,
                panel.Y,
                panel.W,
                panel.H,
                new UiCardProps(background: UiColors.Surface, borderColor: UiColors.OutlineVariant, borderThickness: 1f));

            const float pad = 18f;
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float headerY = panel.Y + pad;
            int catIdx = (int)_activeCategory;

            int totalOptions = GetCategoryOptionCount(_activeCategory);
            _ui.DrawText(SettingsCategoryTitles[catIdx].ToUpperInvariant(), innerX, headerY, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            _ui.DrawText($"{totalOptions} Opsi", innerX + innerW, headerY + 4f, 0.19f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            string sub = _ui.FitTextWithEllipsis(SettingsCategorySubtitles[catIdx], innerW, 0.20f, Font.ChaletLondon);
            _ui.DrawText(sub, innerX, headerY + 30f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            UiKit.Divider(_ui, innerX, headerY + 54f, innerW, 1f, UiColors.OutlineVariant);

            InventoryUiLayout.RectF vp = layout.RowsViewport;
            const float rowH = 72f;
            const float rowStep = 80f;
            int visibleRows = Math.Max(1, (int)Math.Floor((vp.H + 8f) / rowStep));
            int maxScroll = Math.Max(0, totalOptions - visibleRows);

            if (maxScroll > 0 && _ui.Hit(vp.X, vp.Y, layout.ScrollTrack.Right - vp.X, vp.H))
            {
                if (_ui.ScrollUp)
                {
                    _settingsScrollOffset = Math.Max(0, _settingsScrollOffset - 1);
                }
                else if (_ui.ScrollDown)
                {
                    _settingsScrollOffset = Math.Min(maxScroll, _settingsScrollOffset + 1);
                }
            }

            if (_settingsScrollOffset > maxScroll)
            {
                _settingsScrollOffset = maxScroll;
            }

            if (_settingsScrollOffset < 0)
            {
                _settingsScrollOffset = 0;
            }

            for (int v = 0; v < visibleRows; v++)
            {
                int optionIdx = _settingsScrollOffset + v;
                if (optionIdx >= totalOptions)
                {
                    break;
                }

                float ry = vp.Y + v * rowStep;
                DrawCategoryOptionRow(_activeCategory, optionIdx, vp.X, ry, vp.W, rowH);
            }

            DrawPinkScrollbar(layout.ScrollTrack, ref _settingsScrollOffset, totalOptions, visibleRows, ref _draggingSettingsScroll);
        }

        private static int GetCategoryOptionCount(SettingsCategory cat)
        {
            switch (cat)
            {
                case SettingsCategory.General: return 5;
                case SettingsCategory.WorldAi: return 12;
                case SettingsCategory.Mechanics: return 6;
                case SettingsCategory.DataDiagnostics: return 5;
                case SettingsCategory.DevInventory: return 14;
                default: return 0;
            }
        }

        private void DrawCategoryOptionRow(SettingsCategory cat, int idx, float x, float y, float w, float h)
        {
            switch (cat)
            {
                case SettingsCategory.General:
                    DrawGeneralOption(idx, x, y, w, h);
                    break;
                case SettingsCategory.WorldAi:
                    DrawWorldAiOption(idx, x, y, w, h);
                    break;
                case SettingsCategory.Mechanics:
                    DrawMechanicsOption(idx, x, y, w, h);
                    break;
                case SettingsCategory.DataDiagnostics:
                    DrawDataOption(idx, x, y, w, h);
                    break;
                case SettingsCategory.DevInventory:
                    DrawDevInventoryOption(idx, x, y, w, h);
                    break;
            }
        }

        private void DrawGeneralOption(int idx, float x, float y, float w, float h)
        {
            switch (idx)
            {
                case 0:
                    if (DrawKeybindRow(x, y, w, h, "Tombol Buka Menu Utama", "Pintasan untuk membuka Switch Karakter & Pengaturan Mod.", _host.ToggleMenuKey))
                    {
                        string next = MainMenuLayout.CycleKeyAvoidingCollisions(_host.ToggleMenuKey, MenuKeyCandidates, _host.InventoryToggleKey, _host.RestrainKey);
                        _host.SetToggleMenuKey(next);
                        ShowToast("DISIMPAN", UiColors.Success);
                    }
                    break;
                case 1:
                    if (DrawKeybindRow(x, y, w, h, "Tombol Inventory", "Membuka tas barang pemain saat berada di Sandbox.", _host.InventoryToggleKey))
                    {
                        string next = MainMenuLayout.CycleKeyAvoidingCollisions(_host.InventoryToggleKey, InventoryKeyCandidates, _host.ToggleMenuKey, _host.RestrainKey);
                        _host.SetInventoryToggleKey(next);
                        ShowToast("DISIMPAN", UiColors.Success);
                    }
                    break;
                case 2:
                    if (DrawKeybindRow(x, y, w, h, "Tombol Ikat NPC (Restrain)", "Mengikat atau melepas ikatan tangan NPC yang menyerah/terluka.", _host.RestrainKey))
                    {
                        string next = MainMenuLayout.CycleKeyAvoidingCollisions(_host.RestrainKey, RestrainKeyCandidates, _host.ToggleMenuKey, _host.InventoryToggleKey);
                        _host.SetRestrainKey(next);
                        ShowToast("DISIMPAN", UiColors.Success);
                    }
                    break;
                case 3:
                    int autoIdx = FindClosestIntIndex(_host.AutoSaveIntervalSeconds, AutoSaveValues);
                    int nextAuto = DrawSegmentedRow(x, y, w, h, "Interval Simpan Otomatis", "Jeda waktu auto-save kondisi Sandbox, tas, dan profil karakter.", AutoSaveLabels, autoIdx);
                    if (nextAuto >= 0)
                    {
                        _host.SetAutoSaveIntervalSeconds(AutoSaveValues[nextAuto]);
                    }
                    break;
                case 4:
                    if (DrawSettingToggleRow(x, y, w, h, "Smart HUD (Auto-Hide)", "Sembunyikan ring vital dan uang saat santai (minimap & strip jalan tetap tampil). Tekan Z untuk mengintip 5 detik.", _host.SmartHudEnabled))
                    {
                        _host.SetSmartHudEnabled(!_host.SmartHudEnabled);
                        ShowToast("DISIMPAN", UiColors.Success);
                    }
                    break;
            }
        }

        private void DrawWorldAiOption(int idx, float x, float y, float w, float h)
        {
            switch (idx)
            {
                case 0:
                    float ped = MainMenuHubMath.QuantizeDensity(_host.PedDensity);
                    if (DrawGreenPinkSliderRow("cfg_ped_density", "Kepadatan Pejalan Kaki", ped.ToString("0.0", CultureInfo.InvariantCulture), ped, x, y, w, h, out float nextPed))
                    {
                        _host.SetPedDensity(MainMenuHubMath.QuantizeDensity(nextPed));
                    }
                    break;
                case 1:
                    float veh = MainMenuHubMath.QuantizeDensity(_host.VehicleDensity);
                    if (DrawGreenPinkSliderRow("cfg_veh_density", "Kepadatan Kendaraan", veh.ToString("0.0", CultureInfo.InvariantCulture), veh, x, y, w, h, out float nextVeh))
                    {
                        _host.SetVehicleDensity(MainMenuHubMath.QuantizeDensity(nextVeh));
                    }
                    break;
                case 2:
                    if (DrawSettingToggleRow(x, y, w, h, "Sistem Polisi / Wanted Level", "Izinkan polisi merespons kejahatan saat mode Sandbox aktif.", _host.EnableWanted))
                    {
                        _host.SetEnableWanted(!_host.EnableWanted);
                    }
                    break;
                case 3:
                    if (DrawSettingToggleRow(x, y, w, h, "Intimidasi Senjata NPC", "NPC dapat ketakutan atau menyerah saat ditodong senjata api.", _host.EnableWeaponIntimidation))
                    {
                        _host.SetEnableWeaponIntimidation(!_host.EnableWeaponIntimidation);
                    }
                    break;
                case 4:
                    int threatIdx = FindClosestFloatIndex(_host.ThreatRadiusMeters, ThreatRadiusValues);
                    int nextThreat = DrawSegmentedRow(x, y, w, h, "Radius Ancaman Senjata", "Jarak maksimal todongan senjata untuk memicu reaksi NPC.", ThreatRadiusLabels, threatIdx);
                    if (nextThreat >= 0)
                    {
                        _host.SetThreatRadiusMeters(ThreatRadiusValues[nextThreat]);
                    }
                    break;
                case 5:
                    int hpIdx = FindClosestFloatIndex(_host.NpcMaxHealthMultiplier, NpcHealthValues);
                    int nextHp = DrawSegmentedRow(x, y, w, h, "Pengali Darah NPC", "Pengganda HP maksimal NPC agar pertarungan lebih taktis.", NpcHealthLabels, hpIdx);
                    if (nextHp >= 0)
                    {
                        _host.SetNpcMaxHealthMultiplier(NpcHealthValues[nextHp]);
                    }
                    break;
                case 6:
                    if (DrawSettingToggleRow(x, y, w, h, "AI Text Chat NPC", "Aktifkan balasan AI langsung untuk opsi Chat Bebas NPC [E].", _host.EnableAiNpcChat))
                    {
                        _host.SetEnableAiNpcChat(!_host.EnableAiNpcChat);
                    }
                    break;
                case 7:
                    string normProv = EvoV.AI.NpcAiChatEngine.NormalizeProvider(_host.AiProvider);
                    int provIdx = Array.IndexOf(AiProviderValues, normProv);
                    int nextProv = DrawSegmentedRow(x, y, w, h, "Provider AI NPC", "Pilih Ollama (lokal), Gemini API, OpenAI, CoArena, atau Bansos.", AiProviderLabels, provIdx);
                    if (nextProv >= 0)
                    {
                        _host.SetAiProvider(AiProviderValues[nextProv]);
                        ShowToast("PROVIDER DISIMPAN", UiColors.Success);
                    }
                    break;
                case 8:
                    DrawAiModelRow(x, y, w, h);
                    break;
                case 9:
                    if (DrawSettingToggleRow(x, y, w, h, "Mode Berpikir AI (Think)", "Izinkan penalaran internal model (Qwen3 / Gemini). Matikan agar respon lebih cepat.", _host.AiEnableThinking))
                    {
                        _host.SetAiEnableThinking(!_host.AiEnableThinking);
                    }
                    break;
                case 10:
                    int timeoutIdx = FindClosestIntIndex(_host.AiTimeoutMs, AiTimeoutValues);
                    int nextTimeout = DrawSegmentedRow(x, y, w, h, "Timeout Respons AI", "Batas tunggu balasan AI sebelum otomatis fallback ke offline.", AiTimeoutLabels, timeoutIdx);
                    if (nextTimeout >= 0)
                    {
                        _host.SetAiTimeoutMs(AiTimeoutValues[nextTimeout]);
                    }
                    break;
                case 11:
                    string keyDesc = $"API Key: {_host.MaskedAiApiKey} | Bisa tempel langsung dari clipboard atau edit AiApiKey di config.json.";
                    int keyAct = DrawSegmentedRow(x, y, w, h, "API Key AI (config.json)", keyDesc, AiApiKeyActionLabels, -1);
                    if (keyAct == 0)
                    {
                        if (_host.PasteAiApiKeyFromClipboard())
                        {
                            ShowToast("API KEY DISIMPAN", UiColors.Success);
                        }
                        else
                        {
                            ShowToast("CLIPBOARD KOSONG", UiColors.Warning);
                        }
                    }
                    else if (keyAct == 1)
                    {
                        _host.ClearAiApiKey();
                        ShowToast("API KEY DIHAPUS", UiColors.Success);
                    }
                    else if (keyAct == 2)
                    {
                        if (_host.ReloadConfigFromDisk())
                        {
                            ShowToast("CONFIG DIMUAT", UiColors.Success);
                        }
                        else
                        {
                            ShowToast("GAGAL MUAT", UiColors.Warning);
                        }
                    }
                    break;
            }
        }

        private void DrawAiModelRow(float x, float y, float w, float h)
        {
            string normProv = EvoV.AI.NpcAiChatEngine.NormalizeProvider(_host.AiProvider);
            string[] values;
            string[] labels;
            if (normProv == "gemini")
            {
                values = GeminiModelValues;
                labels = GeminiModelLabels;
            }
            else if (normProv == "openai")
            {
                values = OpenAiModelValues;
                labels = OpenAiModelLabels;
            }
            else if (normProv == "coarena")
            {
                values = CoArenaModelValues;
                labels = CoArenaModelLabels;
            }
            else if (normProv == "bansos")
            {
                values = BansosModelValues;
                labels = BansosModelLabels;
            }
            else
            {
                values = OllamaModelValues;
                labels = OllamaModelLabels;
            }

            int activeIdx = -1;
            string currentModel = _host.AiModel ?? string.Empty;
            for (int i = 0; i < values.Length; i++)
            {
                if (string.Equals(values[i], currentModel, StringComparison.OrdinalIgnoreCase))
                {
                    activeIdx = i;
                    break;
                }
            }

            string desc = $"Aktif: {(string.IsNullOrWhiteSpace(currentModel) ? values[0] : currentModel)} (atau custom di config.json).";
            int picked = DrawSegmentedRow(x, y, w, h, "Model AI NPC", desc, labels, activeIdx);
            if (picked >= 0)
            {
                _host.SetAiModel(values[picked]);
                ShowToast("MODEL DISIMPAN", UiColors.Success);
            }
        }

        private void DrawMechanicsOption(int idx, float x, float y, float w, float h)
        {
            switch (idx)
            {
                case 0:
                    if (DrawSettingToggleRow(x, y, w, h, "Aktifkan Angkut Tubuh (Carry)", "Izinkan pemain menggotong NPC yang terluka atau menyerah.", _host.EnableBodyCarry))
                    {
                        _host.SetEnableBodyCarry(!_host.EnableBodyCarry);
                    }
                    break;
                case 1:
                    int distIdx = FindClosestFloatIndex(_host.CarryDistanceMeters, CarryDistValues);
                    int nextDist = DrawSegmentedRow(x, y, w, h, "Jarak Jangkauan Carry", "Radius interaksi maksimal untuk mulai mengangkut tubuh NPC.", CarryDistLabels, distIdx);
                    if (nextDist >= 0)
                    {
                        _host.SetCarryDistanceMeters(CarryDistValues[nextDist]);
                    }
                    break;
                case 2:
                    int lockIdx = FindClosestIntIndex(_host.SurrenderLockSeconds, SurrenderSecValues);
                    int nextLock = DrawSegmentedRow(x, y, w, h, "Durasi Kunci Menyerah", "Lama waktu NPC tetap berlutut menyerah sebelum melarikan diri.", SurrenderSecLabels, lockIdx);
                    if (nextLock >= 0)
                    {
                        _host.SetSurrenderLockSeconds(SurrenderSecValues[nextLock]);
                    }
                    break;
                case 3:
                    int robIdx = FindClosestIntIndex(_host.RobberyCooldownMinutes, RobberyMinValues);
                    int nextRob = DrawSegmentedRow(x, y, w, h, "Cooldown Rampok NPC", "Waktu tunggu sebelum area/NPC yang sama bisa dirampok kembali.", RobberyMinLabels, robIdx);
                    if (nextRob >= 0)
                    {
                        _host.SetRobberyCooldownMinutes(RobberyMinValues[nextRob]);
                    }
                    break;
                case 4:
                    int woundIdx = FindClosestFloatIndex(_host.WoundedHealthFraction, WoundedFracValues);
                    int nextWound = DrawSegmentedRow(x, y, w, h, "Ambang Batas NPC Terluka", "Persentase sisa HP yang membuat NPC masuk kondisi kritis.", WoundedFracLabels, woundIdx);
                    if (nextWound >= 0)
                    {
                        _host.SetWoundedHealthFraction(WoundedFracValues[nextWound]);
                    }
                    break;
                case 5:
                    int wLockIdx = FindClosestIntIndex(_host.WoundedSurrenderLockSeconds, WoundedLockValues);
                    int nextWLock = DrawSegmentedRow(x, y, w, h, "Durasi Lumpuh NPC Terluka", "Lama NPC tetap tidak berdaya saat memasuki status terluka.", WoundedLockLabels, wLockIdx);
                    if (nextWLock >= 0)
                    {
                        _host.SetWoundedSurrenderLockSeconds(WoundedLockValues[nextWLock]);
                    }
                    break;
            }
        }

        private void DrawDataOption(int idx, float x, float y, float w, float h)
        {
            switch (idx)
            {
                case 0:
                    if (DrawSettingToggleRow(x, y, w, h, "Mode Log Diagnostik", "Mencatat detail pemuatan profil dan tick modul ke file evov.log.", _host.EnableDebugLog))
                    {
                        _host.SetEnableDebugLog(!_host.EnableDebugLog);
                    }
                    break;
                case 1:
                    if (DrawSettingToggleRow(x, y, w, h, "Overlay Telemetri HUD", "Tampilkan status sandbox, FPS/tick, dan error terbaru di layar.", _host.ShowDebugOverlay))
                    {
                        _host.SetShowDebugOverlay(!_host.ShowDebugOverlay);
                    }
                    break;
                case 2:
                    int logIdx = FindClosestIntIndex(_host.MaxLogFileSizeKb, LogSizeValues);
                    int nextLog = DrawSegmentedRow(x, y, w, h, "Batas Ukuran File Log", "Ukuran maksimum evov.log sebelum rotasi otomatis dijalankan.", LogSizeLabels, logIdx);
                    if (nextLog >= 0)
                    {
                        _host.SetMaxLogFileSizeKb(LogSizeValues[nextLog]);
                    }
                    break;
                case 3:
                    if (DrawActionOptionRow(x, y, w, h, "Snapshot Diagnostik Sistem", "Tulis kondisi scheduler, profil aktif, dan ped ke evov.log.", "DUMP LOG", false))
                    {
                        _host.DumpStateSnapshotToLog();
                        ShowToast("LOG TERSIMPAN", UiColors.Success);
                    }
                    break;
                case 4:
                    string resetLabel = _pendingResetConfirm ? "KONFIRMASI?" : "RESET DEFAULT";
                    if (DrawActionOptionRow(x, y, w, h, "Reset Pengaturan ke Default", "Kembalikan seluruh opsi mod ke awal tanpa menghapus profil karakter.", resetLabel, true))
                    {
                        if (!_pendingResetConfirm)
                        {
                            _pendingResetConfirm = true;
                        }
                        else
                        {
                            _pendingResetConfirm = false;
                            _host.ResetConfigToDefault();
                            ShowToast("DIRESET", UiColors.Success);
                        }
                    }
                    break;
            }
        }

        private void DrawDevInventoryOption(int idx, float x, float y, float w, float h)
        {
            switch (idx)
            {
                case 0:
                    if (DrawSettingToggleRow(x, y, w, h, "Mode Dev (Kebal + Tak Terbatas)", "Kebal (God Mode), tidak lapar/haus, semua item tas tak terbatas, dan tombol [L] kunci/buka pintu.", _host.DevModeEnabled))
                    {
                        bool next = !_host.DevModeEnabled;
                        _host.SetDevModeEnabled(next);
                        ShowToast(next ? "DEV MODE AKTIF" : "DEV MODE NONAKTIF", next ? UiColors.Success : UiColors.Warning);
                    }
                    break;
                case 1:
                    if (DrawActionOptionRow(x, y, w, h, "Kunci / Buka Pintu Terdekat [L]", "Kunci atau buka pintu terdekat/yang dibidik (shortcut tombol [L] saat Dev Mode aktif).", "TOGGLE PINTU", false))
                    {
                        string doorResult = _host.DevToggleNearestDoorLock();
                        if (!string.IsNullOrEmpty(doorResult))
                        {
                            ShowToast(doorResult, UiColors.Success);
                        }
                        else
                        {
                            ShowToast("TIDAK ADA PINTU (<5M)", UiColors.Warning);
                        }
                    }
                    break;
                case 2:
                    int cashBtn = DrawSegmentedRow(x, y, w, h, "Uang Tunai (Cash)", "Tambah uang tunai langsung ke tas atau reset cash ke $0.", DevCashLabels, -1);
                    if (cashBtn == 0) RunDevAction(() => _host.DevAddCash(1000), "+$1,000 CASH");
                    else if (cashBtn == 1) RunDevAction(() => _host.DevAddCash(10000), "+$10,000 CASH");
                    else if (cashBtn == 2) RunDevAction(() => _host.DevAddCash(100000), "+$100,000 CASH");
                    else if (cashBtn == 3) RunDevAction(() => _host.DevResetCash(), "CASH DIRESET $0");
                    break;
                case 3:
                    int moneyBtn = DrawSegmentedRow(x, y, w, h, "Uang Kotor & Saldo Bank", "Tambah uang kotor ke tas atau tambah saldo rekening Maze Bank.", DevMoneyLabels, -1);
                    if (moneyBtn == 0) RunDevAction(() => _host.DevGiveItem("dirty_money", 10000), "+$10,000 KOTOR", "TAS PENUH");
                    else if (moneyBtn == 1) RunDevAction(() => _host.DevAddBank(50000), "+$50,000 BANK");
                    else if (moneyBtn == 2) RunDevAction(() => _host.DevAddBank(250000), "+$250,000 BANK");
                    break;
                case 4:
                    int foodBtn = DrawSegmentedRow(x, y, w, h, "Makanan & Minuman", "Spawn paket konsumsi untuk mengisi lapar, haus, dan energi.", DevFoodLabels, -1);
                    if (foodBtn == 0) RunDevAction(() => _host.DevGiveItem("burger", 5), "+5 BURGER", "TAS PENUH");
                    else if (foodBtn == 1) RunDevAction(() => _host.DevGiveItem("water", 5), "+5 AIR MINERAL", "TAS PENUH");
                    else if (foodBtn == 2) RunDevAction(() => _host.DevGiveItem("coffee", 5), "+5 KOPI", "TAS PENUH");
                    else if (foodBtn == 3) RunDevAction(() => _host.DevGiveItem("energy_drink", 5), "+5 ENERGY DRINK", "TAS PENUH");
                    else if (foodBtn == 4) RunDevAction(() => _host.DevGiveItem("snack", 5), "+5 SNACK", "TAS PENUH");
                    break;
                case 5:
                    int medBtn = DrawSegmentedRow(x, y, w, h, "Medis & Body Armor", "Spawn perlengkapan penyembuhan dan pelindung tubuh.", DevMedLabels, -1);
                    if (medBtn == 0) RunDevAction(() => _host.DevGiveItem("bandage", 5), "+5 PERBAN", "TAS PENUH");
                    else if (medBtn == 1) RunDevAction(() => _host.DevGiveItem("painkillers", 5), "+5 PAINKILLER", "TAS PENUH");
                    else if (medBtn == 2) RunDevAction(() => _host.DevGiveItem("medkit", 3), "+3 MEDKIT", "TAS PENUH");
                    else if (medBtn == 3) RunDevAction(() => _host.DevGiveItem("armor", 2), "+2 BODY ARMOR", "TAS PENUH");
                    break;
                case 6:
                    int lightWep = DrawSegmentedRow(x, y, w, h, "Senjata Ringan (+Peluru)", "Spawn pistol / SMG beserta amunisi yang sesuai ke tas.", DevLightWeaponLabels, -1);
                    if (lightWep == 0) RunDevAction(() => _host.DevGiveWeapon("pistol", "ammo_pistol", 60), "+PISTOL & AMMO", "TAS PENUH");
                    else if (lightWep == 1) RunDevAction(() => _host.DevGiveWeapon("microsmg", "ammo_smg", 90), "+MICRO SMG & AMMO", "TAS PENUH");
                    else if (lightWep == 2) RunDevAction(() => _host.DevGiveWeapon("smg", "ammo_smg", 90), "+SMG & AMMO", "TAS PENUH");
                    else if (lightWep == 3) RunDevAction(() => _host.DevGiveWeapon("stungun", null, 0), "+STUN GUN", "TAS PENUH");
                    break;
                case 7:
                    int heavyWep = DrawSegmentedRow(x, y, w, h, "Senjata Berat (+Peluru)", "Spawn shotgun, rifle, atau sniper beserta amunisi ke tas.", DevHeavyWeaponLabels, -1);
                    if (heavyWep == 0) RunDevAction(() => _host.DevGiveWeapon("pumpshotgun", "ammo_shotgun", 32), "+SHOTGUN & AMMO", "TAS PENUH");
                    else if (heavyWep == 1) RunDevAction(() => _host.DevGiveWeapon("carbine", "ammo_rifle", 120), "+CARBINE & AMMO", "TAS PENUH");
                    else if (heavyWep == 2) RunDevAction(() => _host.DevGiveWeapon("assaultrifle", "ammo_rifle", 120), "+ASSAULT & AMMO", "TAS PENUH");
                    else if (heavyWep == 3) RunDevAction(() => _host.DevGiveWeapon("sniperrifle", "ammo_rifle", 40), "+SNIPER & AMMO", "TAS PENUH");
                    break;
                case 8:
                    int meleeBtn = DrawSegmentedRow(x, y, w, h, "Senjata Melee & Alat", "Spawn senjata jarak dekat dan alat pembobol.", DevMeleeGearLabels, -1);
                    if (meleeBtn == 0) RunDevAction(() => _host.DevGiveItem("knife", 1), "+PISAU", "TAS PENUH");
                    else if (meleeBtn == 1) RunDevAction(() => _host.DevGiveItem("bat", 1), "+BASEBALL BAT", "TAS PENUH");
                    else if (meleeBtn == 2) RunDevAction(() => _host.DevGiveItem("crowbar", 1), "+LINGGIS", "TAS PENUH");
                    else if (meleeBtn == 3) RunDevAction(() => _host.DevGiveItem("flashlight", 1), "+SENTER", "TAS PENUH");
                    else if (meleeBtn == 4) RunDevAction(() => _host.DevGiveItem("lockpick", 3), "+3 LOCKPICK", "TAS PENUH");
                    break;
                case 9:
                    int utilBtn = DrawSegmentedRow(x, y, w, h, "Perlengkapan & Mancing", "Spawn gadget, repair kit, joran, dan umpan pancing.", DevUtilityLabels, -1);
                    if (utilBtn == 0) RunDevAction(() => _host.DevGiveItem("phone", 1), "+PHONE", "TAS PENUH");
                    else if (utilBtn == 1) RunDevAction(() => _host.DevGiveItem("radio", 1), "+RADIO", "TAS PENUH");
                    else if (utilBtn == 2) RunDevAction(() => _host.DevGiveItem("repair_kit", 2), "+2 REPAIR KIT", "TAS PENUH");
                    else if (utilBtn == 3) RunDevAction(() => _host.DevGiveItem("fishing_rod", 1), "+JORAN PANCING", "TAS PENUH");
                    else if (utilBtn == 4) RunDevAction(() => _host.DevGiveItem("fishing_bait", 10), "+10 UMPAN", "TAS PENUH");
                    break;
                case 10:
                    if (DrawActionOptionRow(x, y, w, h, "Isi Penuh HP, Armor & Vitals", "Pulihkan darah, armor, lapar, haus, dan energi karakter ke 100%.", "ISI PENUH", false))
                    {
                        RunDevAction(() => _host.DevRefillVitals(), "VITALS PENUH");
                    }
                    break;
                case 11:
                    string clearLabel = _pendingClearInvConfirm ? "KONFIRMASI?" : "KOSONGKAN TAS";
                    if (DrawActionOptionRow(x, y, w, h, "Kosongkan Semua Isi Inventory", "Hapus seluruh barang dan uang tunai dari tas pemain (stash tetap aman).", clearLabel, true))
                    {
                        if (!_host.IsSandboxActive)
                        {
                            _pendingClearInvConfirm = false;
                            ShowToast("MASUK SANDBOX DULU", UiColors.Warning);
                        }
                        else if (!_pendingClearInvConfirm)
                        {
                            _pendingClearInvConfirm = true;
                        }
                        else
                        {
                            _pendingClearInvConfirm = false;
                            RunDevAction(() => _host.DevClearInventory(), "TAS DIKOSONGKAN");
                        }
                    }
                    break;
                case 12:
                    if (DrawActionOptionRow(x, y, w, h, "Catat Koordinat Pemain", "Tampilkan posisi X, Y, Z & Heading saat ini lalu simpan ke evov.log.", "CATAT KOORD", false))
                    {
                        string coords = _host.DevLogCoordinates();
                        if (!string.IsNullOrEmpty(coords))
                        {
                            ShowToast(coords, UiColors.Success);
                        }
                        else
                        {
                            ShowToast("GAGAL BACA POSISI", UiColors.Warning);
                        }
                    }
                    break;
                case 13:
                    if (DrawActionOptionRow(x, y, w, h, "Scan Pintu / Prop MLO", "Pindai model hash & koordinat pintu terdekat/dibidik lalu simpan JSON ke evov.log.", "SCAN PINTU", false))
                    {
                        string summary = _host.DevScanNearbyDoors();
                        if (!string.IsNullOrEmpty(summary))
                        {
                            ShowToast(summary, UiColors.Success);
                        }
                        else
                        {
                            ShowToast("TIDAK ADA PINTU (<5M)", UiColors.Warning);
                        }
                    }
                    break;
            }
        }

        private void RunDevAction(Func<bool> action, string successToast, string failToast = "GAGAL")
        {
            if (!_host.IsSandboxActive)
            {
                ShowToast("MASUK SANDBOX DULU", UiColors.Warning);
                return;
            }

            if (action != null && action())
            {
                ShowToast(successToast, UiColors.Success);
            }
            else
            {
                ShowToast(failToast, UiColors.Warning);
            }
        }

        private bool DrawKeybindRow(float x, float y, float w, float h, string title, string subtitle, string keyValue)
        {
            bool rowHover = _ui.Hit(x, y, w, h);
            UiKit.Card(
                _ui,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: rowHover ? UiColors.SlotHover : UiColors.BgSolid,
                    borderColor: rowHover ? UiColors.Outline : UiColors.OutlineVariant,
                    borderThickness: 1f));

            const float btnW = 92f;
            const float btnH = 34f;
            float btnX = x + w - 14f - btnW;
            float btnY = y + (h - btnH) * 0.5f;

            DrawRowText(x + 14f, y, btnX - x - 24f, h, title, subtitle, UiColors.Text);

            bool btnHover = _ui.Hit(btnX, btnY, btnW, btnH);
            string safeKey = string.IsNullOrWhiteSpace(keyValue) ? "-" : keyValue.Trim().ToUpperInvariant();
            UiKit.Badge(
                _ui,
                btnX,
                btnY,
                btnW,
                btnH,
                safeKey,
                new UiBadgeProps(
                    background: btnHover ? UiColors.SlotActive : UiColors.Slot,
                    textColor: UiColors.Success,
                    borderColor: btnHover ? UiColors.Accent : UiColors.Success,
                    outlineThickness: 1f,
                    textScale: 0.21f));

            return btnHover && _ui.LeftJustPressed;
        }

        private bool DrawSettingToggleRow(float x, float y, float w, float h, string title, string subtitle, bool value)
        {
            bool rowHover = _ui.Hit(x, y, w, h);
            UiKit.Card(
                _ui,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: rowHover ? UiColors.SlotHover : UiColors.BgSolid,
                    borderColor: rowHover ? UiColors.Outline : UiColors.OutlineVariant,
                    borderThickness: 1f));

            const float pillW = 84f;
            const float pillH = 32f;
            float pillX = x + w - 14f - pillW;
            float pillY = y + (h - pillH) * 0.5f;

            DrawRowText(x + 14f, y, pillX - x - 24f, h, title, subtitle, UiColors.Text);

            bool pillHover = _ui.Hit(pillX, pillY, pillW, pillH);
            Color bg = value
                ? (pillHover ? Color.FromArgb(255, 150, 244, 144) : UiColors.Success)
                : (pillHover ? UiColors.SlotActive : UiColors.Slot);
            Color fg = value ? Color.FromArgb(255, 1, 58, 0) : UiColors.TextSecondary;

            UiKit.Badge(
                _ui,
                pillX,
                pillY,
                pillW,
                pillH,
                value ? "AKTIF" : "MATI",
                new UiBadgeProps(
                    background: bg,
                    textColor: fg,
                    borderColor: pillHover ? UiColors.Accent : UiColors.OutlineVariant,
                    outlineThickness: value ? 0f : 1f,
                    textScale: 0.20f));
            return rowHover && _ui.LeftJustPressed;
        }

        private int DrawSegmentedRow(float x, float y, float w, float h, string title, string subtitle, string[] labels, int activeIdx)
        {
            bool rowHover = _ui.Hit(x, y, w, h);
            UiKit.Card(
                _ui,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: rowHover ? UiColors.SlotHover : UiColors.BgSolid,
                    borderColor: rowHover ? UiColors.Outline : UiColors.OutlineVariant,
                    borderThickness: 1f));

            const float segH = 30f;
            const float segGap = 4f;
            float segY = y + (h - segH) * 0.5f;

            float totalSegW = 0f;
            for (int i = 0; i < labels.Length; i++)
            {
                float sw = Math.Max(42f, _ui.MeasureTextWidth(labels[i], 0.18f, Font.ChaletLondon) + 16f);
                totalSegW += sw + (i > 0 ? segGap : 0f);
            }

            DrawRowText(x + 14f, y, w - 28f - totalSegW - 12f, h, title, subtitle, UiColors.Text);

            float sx = x + w - 14f - totalSegW;
            int clicked = -1;
            for (int i = 0; i < labels.Length; i++)
            {
                float sw = Math.Max(42f, _ui.MeasureTextWidth(labels[i], 0.18f, Font.ChaletLondon) + 16f);
                bool active = i == activeIdx;
                bool hover = _ui.Hit(sx, segY, sw, segH);

                Color bg = active
                    ? UiColors.Success
                    : (hover ? UiColors.SlotActive : UiColors.Slot);
                Color fg = active ? Color.FromArgb(255, 1, 58, 0) : UiColors.TextSecondary;

                UiKit.Badge(
                    _ui,
                    sx,
                    segY,
                    sw,
                    segH,
                    labels[i],
                    new UiBadgeProps(
                        background: bg,
                        textColor: fg,
                        borderColor: hover ? UiColors.Accent : UiColors.OutlineVariant,
                        outlineThickness: active ? 0f : 1f,
                        textScale: 0.18f));
                if (hover && _ui.LeftJustPressed && !active)
                {
                    clicked = i;
                }

                sx += sw + segGap;
            }

            return clicked;
        }

        private bool DrawGreenPinkSliderRow(string sliderId, string title, string valueText, float currentNorm, float x, float y, float w, float h, out float nextNorm)
        {
            nextNorm = currentNorm;
            bool rowHover = _ui.Hit(x, y, w, h);
            bool active = string.Equals(_ui.ActiveSliderId, sliderId, StringComparison.Ordinal);

            UiKit.Card(
                _ui,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: (rowHover || active) ? UiColors.SlotHover : UiColors.BgSolid,
                    borderColor: active ? UiColors.Accent : (rowHover ? UiColors.Outline : UiColors.OutlineVariant),
                    borderThickness: 1f));

            _ui.DrawText(title, x + 14f, y + 10f, 0.23f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(valueText, x + w - 14f, y + 10f, 0.23f, UiColors.Success, Alignment.Right, Font.ChaletLondon);

            float trackX = x + 14f;
            float trackW = w - 28f;
            float trackY = y + 46f;
            const float trackH = 8f;

            float norm = EvoVMath.ClampFloat(currentNorm, 0f, 1f);
            UiKit.ProgressBar(_ui, trackX, trackY, trackW, trackH, norm, fillColor: UiColors.Success, trackColor: UiColors.Slot);

            float thumbX = trackX + trackW * norm - 6f;
            _ui.DrawRect(thumbX, trackY - 3f, 12f, trackH + 6f, (active || rowHover) ? UiColors.Accent : UiColors.Text);

            if (_ui.LeftJustPressed && _ui.Hit(trackX - 6f, trackY - 10f, trackW + 12f, trackH + 20f))
            {
                _ui.ActiveSliderId = sliderId;
                active = true;
            }

            if (active && _ui.LeftPressed)
            {
                float candidate = EvoVMath.ClampFloat((_ui.Cursor.X - trackX) / trackW, 0f, 1f);
                if (Math.Abs(candidate - currentNorm) >= 0.01f)
                {
                    nextNorm = candidate;
                    return true;
                }
            }

            return false;
        }

        private bool DrawActionOptionRow(float x, float y, float w, float h, string title, string subtitle, string btnLabel, bool isDanger)
        {
            bool rowHover = _ui.Hit(x, y, w, h);
            Color rowBorder = isDanger
                ? Color.FromArgb(160, 255, 180, 171)
                : (rowHover ? UiColors.Outline : UiColors.OutlineVariant);
            UiKit.Card(
                _ui,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: rowHover ? UiColors.SlotHover : UiColors.BgSolid,
                    borderColor: rowBorder,
                    borderThickness: 1f));

            const float btnW = 148f;
            const float btnH = 34f;
            float btnX = x + w - 14f - btnW;
            float btnY = y + (h - btnH) * 0.5f;

            DrawRowText(x + 14f, y, btnX - x - 24f, h, title, subtitle, isDanger ? UiColors.Warning : UiColors.Text);

            Color normalBg = isDanger ? UiColors.Destructive : UiColors.Slot;
            Color hoverBg = isDanger ? UiColors.DestructiveHover : UiColors.SlotActive;
            Color fg = isDanger ? UiColors.OnDestructive : UiColors.Text;
            return DrawMenuButton(btnLabel, btnX, btnY, btnW, btnH, normalBg, hoverBg, fg, true);
        }

        private void DrawRowText(float x, float y, float maxW, float h, string title, string subtitle, Color titleColor)
        {
            string fittedTitle = _ui.FitTextWithEllipsis(title, maxW, 0.23f, Font.ChaletLondon);
            string fittedSub = _ui.FitTextWithEllipsis(subtitle, maxW, 0.18f, Font.ChaletLondon);
            _ui.DrawText(fittedTitle, x, y + 12f, 0.23f, titleColor, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(fittedSub, x, y + 39f, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
        }

        private static int FindClosestIntIndex(int value, int[] options)
        {
            int best = 0;
            int bestDiff = int.MaxValue;
            for (int i = 0; i < options.Length; i++)
            {
                int d = Math.Abs(options[i] - value);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = i;
                }
            }

            return best;
        }

        private static int FindClosestFloatIndex(float value, float[] options)
        {
            int best = 0;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < options.Length; i++)
            {
                float d = Math.Abs(options[i] - value);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = i;
                }
            }

            return best;
        }
    }
}
