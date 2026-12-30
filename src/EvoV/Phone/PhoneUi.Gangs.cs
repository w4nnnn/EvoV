using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Gangs;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA.UI;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Phone
{
    internal sealed partial class PhoneUi
    {
        private static readonly Color TurfDangerColor = Color.FromArgb(255, 239, 68, 68);

        private void DrawGangsHubScreen(
            float x,
            float y,
            float w,
            float h,
            PhoneState state,
            GangService gangService)
        {
            const float pad = 12f;
            float cardW = w - pad * 2f;

            _canvas.DrawText("TURFNET", x + pad, y + 6f, 0.28f, UiColors.Accent, Alignment.Left, Font.ChaletComprimeCologne);
            string subHeader = gangService != null && gangService.HasGang
                ? gangService.GetPlayerGang()?.Name ?? gangService.PlayerGangId
                : "Pilih atau Buat Gang";
            _canvas.DrawText(subHeader, x + pad, y + 26f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            if (gangService == null)
            {
                _canvas.DrawText("Modul Gang belum aktif.", x + pad, y + 66f, 0.22f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                return;
            }

            float listY = y + 50f;
            if (!gangService.HasGang)
            {
                DrawGangJoinList(x + pad, listY, cardW, h - 62f, state, gangService);
                return;
            }

            GangIncomeCycleResult econ = gangService.ComputeSingleCycleEconomics(
                gangService.PlayerGangId,
                gangService.GetIncomeHeatPenalty());
            string modeLabel = gangService.IncomeMode == GangIncomeMode.LaunderedBank ? "Bank 65%" : "Kotor 100%";
            string summaryText = $"{econ.ZonesCount} Zona | Net ${econ.NetIncome:N0} | Heat {gangService.GangHeat}% | {modeLabel}";
            UiKit.Card(_canvas, x + pad, listY, cardW, 28f, new UiCardProps(
                background: UiColors.Surface,
                borderColor: UiColors.OutlineVariant,
                borderThickness: 1f));
            string fittedSummary = _canvas.FitTextWithEllipsis(summaryText, cardW - 12f, 0.19f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedSummary, x + pad + 6f, listY, 28f, 0.19f, UiColors.Success, Alignment.Left, Font.ChaletLondon);

            DrawActiveGangRows(x + pad, listY + 34f, cardW, h - 96f, state, gangService);
        }

        private void DrawGangJoinList(float x, float y, float w, float h, PhoneState state, GangService gangService)
        {
            IReadOnlyList<GangDefinition> factions = gangService.GetBuiltinFactions();
            int total = factions.Count + 1;
            int visible = PhoneState.GangsVisibleRows;
            int start = Math.Max(0, Math.Min(state.GangsScrollOffset, Math.Max(0, total - visible)));
            int end = Math.Min(total, start + visible);

            const float rowH = 52f;
            const float gap = 6f;

            for (int i = start; i < end; i++)
            {
                float rowY = y + (i - start) * (rowH + gap);
                bool selected = i == state.GangsSelectedIndex;
                string title;
                string subtitle;
                Color accent;

                if (i == 0)
                {
                    title = "+ Buat Gang Baru";
                    subtitle = "Bentuk 'EvoV Syndicate' (custom gang)";
                    accent = UiColors.Success;
                }
                else
                {
                    GangDefinition f = factions[i - 1];
                    int ownedCount = gangService.GetOwnedZones(f.Id).Count;
                    title = f.Name;
                    subtitle = $"{ownedCount} zona awal  |  Fokus: {f.AiFocus}";
                    accent = UiColors.Accent;
                }

                DrawGangRowCard(x, rowY, w, rowH, title, subtitle, selected ? "ENTER" : null, accent, selected);
            }
        }

        private void DrawActiveGangRows(float x, float y, float w, float h, PhoneState state, GangService gangService)
        {
            IReadOnlyList<TurfZoneDefinition> zones = gangService.GetAllZoneDefinitions();
            int total = 3 + zones.Count + 1;
            int visible = PhoneState.GangsVisibleRows;
            int start = Math.Max(0, Math.Min(state.GangsScrollOffset, Math.Max(0, total - visible)));
            int end = Math.Min(total, start + visible);

            const float rowH = 48f;
            const float gap = 6f;

            for (int i = start; i < end; i++)
            {
                float rowY = y + (i - start) * (rowH + gap);
                bool selected = i == state.GangsSelectedIndex;

                if (i == 0)
                {
                    string modeText = gangService.IncomeMode == GangIncomeMode.LaunderedBank
                        ? "Rekening Bank (65% bersih)"
                        : "Uang Kotor (100% ke tas)";
                    DrawGangRowCard(x, rowY, w, rowH, "Mode Setoran Turf", modeText, "UBAH", UiColors.Accent, selected);
                }
                else if (i == 1)
                {
                    int pending = gangService.PendingDirtyCash;
                    DrawGangRowCard(
                        x,
                        rowY,
                        w,
                        rowH,
                        "Ambil Uang Kotor",
                        pending > 0 ? $"Tersedia ${pending:N0}" : "Belum ada setoran tertunda",
                        pending > 0 ? "AMBIL" : null,
                        pending > 0 ? UiColors.Success : UiColors.TextMuted,
                        selected);
                }
                else if (i == 2)
                {
                    int backupCost = gangService.GetBackupCost(GangModule.DefaultBackupSquadSize);
                    DrawGangRowCard(
                        x,
                        rowY,
                        w,
                        rowH,
                        "Panggil Backup",
                        $"{GangModule.DefaultBackupSquadSize} anggota gang  |  ${backupCost:N0}",
                        "PANGGIL",
                        UiColors.Accent,
                        selected);
                }
                else if (i < 3 + zones.Count)
                {
                    TurfZoneDefinition def = zones[i - 3];
                    TurfZoneState st = gangService.GetZoneState(def.ZoneId);
                    bool isOwned = st != null && string.Equals(st.OwnerGangId, gangService.PlayerGangId, StringComparison.OrdinalIgnoreCase);
                    string ownerName = st == null || string.IsNullOrWhiteSpace(st.OwnerGangId)
                        ? "Netral"
                        : (gangService.GetFaction(st.OwnerGangId)?.Name ?? st.OwnerGangId);
                    int level = st != null ? st.StrengthLevel : 1;

                    string rightTag;
                    Color tagColor;
                    if (isOwned)
                    {
                        int upgCost = gangService.GetUpgradeCost(def.ZoneId);
                        rightTag = upgCost > 0 ? $"UPG ${upgCost:N0}" : "MAX";
                        tagColor = UiColors.Success;
                    }
                    else
                    {
                        rightTag = "SERANG";
                        tagColor = UiColors.Warning;
                    }

                    string sub = $"{ownerName}  |  Lv.{level}  |  Base ${def.BaseIncomePerCycle:N0}";
                    DrawGangRowCard(x, rowY, w, rowH, def.DisplayName, sub, rightTag, tagColor, selected);
                }
                else
                {
                    DrawGangRowCard(x, rowY, w, rowH, "Keluar dari Gang", "Lepas keanggotaan saat ini", "KELUAR", TurfDangerColor, selected);
                }
            }
        }

        private void DrawGangRowCard(
            float x,
            float y,
            float w,
            float h,
            string title,
            string subtitle,
            string badgeText,
            Color accentColor,
            bool selected)
        {
            Color bg = selected ? UiColors.SurfaceElevated : UiColors.Surface;
            Color border = selected ? UiColors.Accent : UiColors.OutlineVariant;

            UiKit.Card(_canvas, x, y, w, h, new UiCardProps(
                background: bg,
                borderColor: border,
                borderThickness: selected ? 2f : 1f));

            float titleMaxW = string.IsNullOrEmpty(badgeText) ? w - 16f : w - 82f;
            string fittedTitle = _canvas.FitTextWithEllipsis(title, titleMaxW, 0.22f, Font.ChaletLondon);
            _canvas.DrawText(fittedTitle, x + 8f, y + 6f, 0.22f, selected ? UiColors.Accent : UiColors.Text, Alignment.Left, Font.ChaletLondon);

            string fittedSub = _canvas.FitTextWithEllipsis(subtitle, w - 16f, 0.185f, Font.ChaletLondon);
            _canvas.DrawText(fittedSub, x + 8f, y + 26f, 0.185f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            if (!string.IsNullOrEmpty(badgeText))
            {
                _canvas.DrawText(badgeText, x + w - 8f, y + 7f, 0.19f, accentColor, Alignment.Right, Font.ChaletLondon);
            }
        }
    }
}
