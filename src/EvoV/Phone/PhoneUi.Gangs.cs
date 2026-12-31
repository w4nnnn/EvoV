using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Core;
using EvoV.Gangs;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using GTA.Math;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Phone
{
    internal sealed partial class PhoneUi
    {
        private static readonly Color TurfDangerColor = Color.FromArgb(255, 239, 68, 68);
        private static readonly Color TurfMapBg = Color.FromArgb(245, 10, 15, 24);
        private static readonly Color TurfMapGrid = Color.FromArgb(40, 100, 116, 139);
        private static readonly Color TurfBorderReadyColor = Color.FromArgb(255, 56, 189, 248);
        private static readonly Color TurfHqGoldColor = Color.FromArgb(255, 250, 204, 21);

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

            float listY = y + 48f;
            if (!gangService.HasGang)
            {
                DrawGangJoinList(x + pad, listY, cardW, h - 60f, state, gangService);
                return;
            }

            // Tab switcher bar (Left/Right): KELOLA | PETA POLYGON
            DrawGangsTabBar(x + pad, listY, cardW, state.GangsTabIndex);
            float contentY = listY + 30f;

            if (state.GangsTabIndex == 1)
            {
                DrawGangsPolygonMapTab(x + pad, contentY, cardW, h - (contentY - y) - 8f, state, gangService);
                return;
            }

            GangIncomeCycleResult econ = gangService.ComputeSingleCycleEconomics(
                gangService.PlayerGangId,
                gangService.GetIncomeHeatPenalty());
            string modeLabel = gangService.IncomeMode == GangIncomeMode.LaunderedBank ? "Bank 65%" : "Kotor 100%";
            string summaryText = $"{econ.ZonesCount} Zona | Net ${econ.NetIncome:N0} | Heat {gangService.GangHeat}% | {modeLabel}";
            UiKit.Card(_canvas, x + pad, contentY, cardW, 26f, new UiCardProps(
                background: UiColors.Surface,
                borderColor: UiColors.OutlineVariant,
                borderThickness: 1f));
            string fittedSummary = _canvas.FitTextWithEllipsis(summaryText, cardW - 12f, 0.185f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedSummary, x + pad + 6f, contentY, 26f, 0.185f, UiColors.Success, Alignment.Left, Font.ChaletLondon);

            DrawActiveGangRows(x + pad, contentY + 32f, cardW, h - (contentY - y) - 40f, state, gangService);
        }

        private void DrawGangsTabBar(float x, float y, float w, int activeTab)
        {
            const float h = 24f;
            float halfW = (w - 4f) * 0.5f;

            DrawGangsTabPill(x, y, halfW, h, "KELOLA", activeTab == 0);
            DrawGangsTabPill(x + halfW + 4f, y, halfW, h, "PETA POLYGON", activeTab == 1);
        }

        private void DrawGangsTabPill(float x, float y, float w, float h, string label, bool active)
        {
            Color bg = active ? UiColors.Accent : UiColors.Surface;
            Color text = active ? Color.FromArgb(255, 10, 15, 22) : UiColors.TextMuted;
            UiKit.Card(_canvas, x, y, w, h, new UiCardProps(
                background: bg,
                borderColor: active ? UiColors.Accent : UiColors.OutlineVariant,
                borderThickness: 1f));
            _canvas.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.19f, text, Alignment.Center, Font.ChaletComprimeCologne);
        }

        private void DrawGangsPolygonMapTab(
            float x,
            float y,
            float w,
            float h,
            PhoneState state,
            GangService gangService)
        {
            IReadOnlyList<TurfZoneDefinition> zones = gangService.GetAllZoneDefinitions();
            if (zones.Count == 0)
            {
                return;
            }

            int selectedIdx = EvoVMath.ClampInt(state.GangsMapZoneIndex, 0, zones.Count - 1);
            TurfZoneDefinition selected = zones[selectedIdx];
            TurfZoneState selectedState = gangService.GetZoneState(selected.ZoneId);

            float mapH = Math.Max(160f, h - 122f);
            UiKit.Card(_canvas, x, y, w, mapH, new UiCardProps(
                background: TurfMapBg,
                borderColor: UiColors.OutlineVariant,
                borderThickness: 1.5f));

            // Subtle street grid inside map viewport
            for (float gx = x + 28f; gx < x + w - 4f; gx += 28f)
            {
                _canvas.DrawRect(gx, y + 2f, 1f, mapH - 4f, TurfMapGrid);
            }

            for (float gy = y + 28f; gy < y + mapH - 4f; gy += 28f)
            {
                _canvas.DrawRect(x + 2f, gy, w - 4f, 1f, TurfMapGrid);
            }

            // Camera viewport centered smoothly around the selected polygon (1800m span)
            float viewSpanX = 2400f;
            float viewSpanY = viewSpanX * (mapH / Math.Max(1f, w));
            float camCenterX = selected.CenterX;
            float camCenterY = selected.CenterY;

            // Draw all visible zone polygons
            for (int i = 0; i < zones.Count; i++)
            {
                TurfZoneDefinition def = zones[i];
                if (Math.Abs(def.CenterX - camCenterX) > viewSpanX * 0.72f ||
                    Math.Abs(def.CenterY - camCenterY) > viewSpanY * 0.72f)
                {
                    continue;
                }

                bool isSelected = i == selectedIdx;
                TurfZoneState zst = gangService.GetZoneState(def.ZoneId);
                Color baseColor = GetFactionMapColor(zst?.OwnerGangId);
                int alpha = isSelected ? 195 : 120;
                Color fillColor = Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);

                DrawProjectedPolygon(def, x + 3f, y + 3f, w - 6f, mapH - 6f, camCenterX, camCenterY, viewSpanX, viewSpanY, fillColor, isSelected);

                float cx = ProjectWorldX(def.CenterX, x + 3f, w - 6f, camCenterX, viewSpanX);
                float cy = ProjectWorldY(def.CenterY, y + 3f, mapH - 6f, camCenterY, viewSpanY);

                if (cx >= x + 10f && cx <= x + w - 10f && cy >= y + 10f && cy <= y + mapH - 10f)
                {
                    if (def.IsHoodHq)
                    {
                        GangAttackEligibility hqElig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        Color hqColor = hqElig.IsHqLocked ? UiColors.TextMuted : TurfHqGoldColor;
                        _canvas.DrawRect(cx - 10f, cy - 7f, 20f, 14f, Color.FromArgb(225, 12, 16, 24));
                        _canvas.DrawText(hqElig.IsHqLocked ? "LK" : "HQ", cx, cy - 7f, 0.17f, hqColor, Alignment.Center, Font.ChaletComprimeCologne);
                    }
                    else
                    {
                        GangAttackEligibility elig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        if (elig.CanAttack)
                        {
                            _canvas.DrawRect(cx - 3f, cy - 3f, 6f, 6f, TurfBorderReadyColor);
                        }
                    }
                }
            }

            // Draw live player position dot if inside viewport
            Ped player = Game.Player?.Character;
            if (player != null && player.Exists())
            {
                Vector3 pPos = player.Position;
                float px = ProjectWorldX(pPos.X, x + 3f, w - 6f, camCenterX, viewSpanX);
                float py = ProjectWorldY(pPos.Y, y + 3f, mapH - 6f, camCenterY, viewSpanY);
                if (px >= x + 6f && px <= x + w - 6f && py >= y + 6f && py <= y + mapH - 6f)
                {
                    _canvas.DrawRect(px - 4f, py - 4f, 8f, 8f, Color.White);
                    _canvas.DrawRect(px - 2.5f, py - 2.5f, 5f, 5f, TurfBorderReadyColor);
                }
            }

            // Top-left map hint
            _canvas.DrawText("ATAS/BAWAH: PILIH  |  KIRI/KANAN: TAB", x + 6f, y + 4f, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            // Selected Zone Detail Card below map
            float cardY = y + mapH + 6f;
            float cardH = Math.Max(108f, h - mapH - 6f);
            UiKit.Card(_canvas, x, cardY, w, cardH, new UiCardProps(
                background: UiColors.SurfaceElevated,
                borderColor: UiColors.Accent,
                borderThickness: 1.5f));

            bool isOwned = selectedState != null &&
                string.Equals(selectedState.OwnerGangId, gangService.PlayerGangId, StringComparison.OrdinalIgnoreCase);
            string ownerName = selectedState == null || string.IsNullOrWhiteSpace(selectedState.OwnerGangId)
                ? "Netral"
                : (gangService.GetFaction(selectedState.OwnerGangId)?.Name ?? selectedState.OwnerGangId);
            int level = selectedState != null ? selectedState.StrengthLevel : 1;
            int effBase = selected.IsHoodHq ? selected.BaseIncomePerCycle * 2 : selected.BaseIncomePerCycle;

            string title = selected.IsHoodHq ? $"[HQ] {selected.DisplayName}" : selected.DisplayName;
            string fittedTitle = _canvas.FitTextWithEllipsis(title, w - 76f, 0.22f, Font.ChaletLondon);
            _canvas.DrawText(fittedTitle, x + 8f, cardY + 6f, 0.22f, selected.IsHoodHq ? TurfHqGoldColor : UiColors.Text, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText($"{selectedIdx + 1}/{zones.Count}", x + w - 8f, cardY + 7f, 0.18f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);

            string meta = $"{ownerName}  |  Lv.{level}  |  ${effBase:N0}/siklus";
            _canvas.DrawText(_canvas.FitTextWithEllipsis(meta, w - 16f, 0.185f, Font.ChaletLondon), x + 8f, cardY + 26f, 0.185f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            string statusLine;
            Color statusColor;
            string enterHint;
            if (isOwned)
            {
                int upgCost = gangService.GetUpgradeCost(selected.ZoneId);
                statusLine = selected.IsHoodHq ? "Markas HQ milikmu (Income 2x aktif)" : "Wilayah milikmu";
                statusColor = UiColors.Success;
                enterHint = upgCost > 0 ? $"[ENTER] Upgrade (${upgCost:N0})" : "[ENTER] Set GPS ke Zona";
            }
            else
            {
                GangAttackEligibility elig = gangService.EvaluateAttackEligibility(selected.ZoneId, gangService.PlayerGangId);
                statusLine = elig.Reason;
                if (elig.CanAttack)
                {
                    statusColor = selected.IsHoodHq ? TurfHqGoldColor : TurfBorderReadyColor;
                    enterHint = selected.IsHoodHq ? "[ENTER] Raid HQ / Set GPS" : "[ENTER] Rebut Pinggiran / Set GPS";
                }
                else
                {
                    statusColor = UiColors.Warning;
                    enterHint = "[ENTER] Set GPS (Terkunci)";
                }
            }

            _canvas.DrawText(_canvas.FitTextWithEllipsis(statusLine, w - 16f, 0.175f, Font.ChaletLondon), x + 8f, cardY + 48f, 0.175f, statusColor, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(_canvas.FitTextWithEllipsis(enterHint, w - 16f, 0.185f, Font.ChaletLondon), x + 8f, cardY + 74f, 0.185f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
        }

        private void DrawProjectedPolygon(
            TurfZoneDefinition def,
            float mapX,
            float mapY,
            float mapW,
            float mapH,
            float camX,
            float camY,
            float spanX,
            float spanY,
            Color fillColor,
            bool highlightOutline)
        {
            IReadOnlyList<TurfPoint> poly = def.Polygon;
            if (poly == null || poly.Count < 3)
            {
                return;
            }

            int n = poly.Count;
            float[] sx = new float[n];
            float[] sy = new float[n];
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < n; i++)
            {
                sx[i] = ProjectWorldX(poly[i].X, mapX, mapW, camX, spanX);
                sy[i] = ProjectWorldY(poly[i].Y, mapY, mapH, camY, spanY);
                if (sy[i] < minY) minY = sy[i];
                if (sy[i] > maxY) maxY = sy[i];
            }

            float clampedMinY = Math.Max(mapY, minY);
            float clampedMaxY = Math.Min(mapY + mapH, maxY);
            if (clampedMaxY <= clampedMinY)
            {
                return;
            }

            const float step = 3f;
            float[] nodes = new float[n];

            for (float py = clampedMinY; py <= clampedMaxY; py += step)
            {
                int nodeCount = 0;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    if ((sy[i] < py && sy[j] >= py) || (sy[j] < py && sy[i] >= py))
                    {
                        float denom = sy[j] - sy[i];
                        if (Math.Abs(denom) > 0.0001f)
                        {
                            nodes[nodeCount++] = sx[i] + ((py - sy[i]) / denom) * (sx[j] - sx[i]);
                        }
                    }
                }

                if (nodeCount < 2)
                {
                    continue;
                }

                Array.Sort(nodes, 0, nodeCount);
                for (int k = 0; k + 1 < nodeCount; k += 2)
                {
                    float x0 = Math.Max(mapX, nodes[k]);
                    float x1 = Math.Min(mapX + mapW, nodes[k + 1]);
                    if (x1 > x0)
                    {
                        _canvas.DrawRect(x0, py, x1 - x0, step, fillColor);
                        if (highlightOutline)
                        {
                            _canvas.DrawRect(x0, py, 2f, step, Color.White);
                            _canvas.DrawRect(x1 - 2f, py, 2f, step, Color.White);
                        }
                    }
                }
            }
        }

        private static float ProjectWorldX(float worldX, float mapX, float mapW, float camX, float spanX)
        {
            return mapX + mapW * 0.5f + ((worldX - camX) / spanX) * mapW;
        }

        private static float ProjectWorldY(float worldY, float mapY, float mapH, float camY, float spanY)
        {
            // GTA world +Y is North, screen +Y is Down
            return mapY + mapH * 0.5f - ((worldY - camY) / spanY) * mapH;
        }

        private static Color GetFactionMapColor(string factionId)
        {
            if (string.IsNullOrWhiteSpace(factionId))
            {
                return Color.FromArgb(255, 100, 116, 139);
            }

            switch (factionId.Trim().ToLowerInvariant())
            {
                case "families":
                    return Color.FromArgb(255, 34, 197, 94);
                case "ballas":
                    return Color.FromArgb(255, 168, 85, 247);
                case "vagos":
                    return Color.FromArgb(255, 234, 179, 8);
                case "marabunta":
                    return Color.FromArgb(255, 56, 189, 248);
                case "lost_mc":
                    return Color.FromArgb(255, 239, 68, 68);
                case "triads":
                    return Color.FromArgb(255, 99, 102, 241);
                default:
                    return Color.FromArgb(255, 245, 158, 11);
            }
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

            const float rowH = 44f;
            const float gap = 5f;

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
                        GangAttackEligibility elig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        if (elig.CanAttack)
                        {
                            rightTag = def.IsHoodHq ? "RAID HQ" : "SERANG";
                            tagColor = def.IsHoodHq ? TurfHqGoldColor : TurfBorderReadyColor;
                        }
                        else if (elig.IsHqLocked)
                        {
                            rightTag = "TERKUNCI";
                            tagColor = UiColors.Warning;
                        }
                        else
                        {
                            rightTag = "ISOLASI";
                            tagColor = UiColors.TextMuted;
                        }
                    }

                    string displayTitle = def.IsHoodHq ? $"[HQ] {def.DisplayName}" : def.DisplayName;
                    int effIncome = def.IsHoodHq ? def.BaseIncomePerCycle * 2 : def.BaseIncomePerCycle;
                    string sub = $"{ownerName}  |  Lv.{level}  |  ${effIncome:N0}";
                    DrawGangRowCard(x, rowY, w, rowH, displayTitle, sub, rightTag, tagColor, selected);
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
            string fittedTitle = _canvas.FitTextWithEllipsis(title, titleMaxW, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(fittedTitle, x + 8f, y + 5f, 0.21f, selected ? UiColors.Accent : UiColors.Text, Alignment.Left, Font.ChaletLondon);

            string fittedSub = _canvas.FitTextWithEllipsis(subtitle, w - 16f, 0.18f, Font.ChaletLondon);
            _canvas.DrawText(fittedSub, x + 8f, y + 23f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            if (!string.IsNullOrEmpty(badgeText))
            {
                _canvas.DrawText(badgeText, x + w - 8f, y + 6f, 0.185f, accentColor, Alignment.Right, Font.ChaletLondon);
            }
        }
    }
}
