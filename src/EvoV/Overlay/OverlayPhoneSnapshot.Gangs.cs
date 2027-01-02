using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Gangs;
using EvoV.Interiors;
using EvoV.Phone;
using EvoV.Shops;

namespace EvoV.Overlay
{
    public static partial class OverlayPhoneSnapshot
    {
        private static void AppendGangsHubJson(
            StringBuilder sb,
            PhoneState state,
            GangService gangService,
            float? playerX,
            float? playerY,
            int backupSquadSize)
        {
            if (gangService == null)
            {
                sb.Append("{\"available\":false,\"hasGang\":false,\"gangName\":\"\",\"tabIndex\":0,\"selectedIndex\":0,\"rows\":[]}");
                return;
            }

            bool hasGang = gangService.HasGang;
            string gangName = hasGang
                ? (gangService.GetPlayerGang()?.Name ?? gangService.PlayerGangId ?? "Gang")
                : "Pilih atau Buat Gang";

            sb.Append("{\"available\":true,\"hasGang\":");
            sb.Append(hasGang ? "true" : "false");
            sb.Append(",\"gangName\":");
            AppendJsonString(sb, gangName);
            sb.Append(",\"tabIndex\":");
            sb.Append(state.GangsTabIndex == 1 ? "1" : "0");
            sb.Append(",\"selectedIndex\":");
            sb.Append(state.GangsSelectedIndex.ToString(CultureInfo.InvariantCulture));

            if (!hasGang)
            {
                IReadOnlyList<GangDefinition> factions = gangService.GetBuiltinFactions();
                int total = factions.Count + 1;
                int visible = PhoneState.GangsVisibleRows;
                int start = Math.Max(0, Math.Min(state.GangsScrollOffset, Math.Max(0, total - visible)));
                int end = Math.Min(total, start + visible);

                sb.Append(",\"rows\":[");
                for (int i = start; i < end; i++)
                {
                    if (i > start) sb.Append(',');
                    if (i == 0)
                    {
                        AppendGangRowJson(sb, 0, "+ Buat Gang Baru", "Bentuk 'EvoV Syndicate' (custom gang)", "BUAT", "success");
                    }
                    else
                    {
                        GangDefinition f = factions[i - 1];
                        int ownedCount = gangService.GetOwnedZones(f.Id).Count;
                        AppendGangRowJson(sb, i, f.Name, $"{ownedCount} zona awal  |  Fokus: {f.AiFocus}", "GABUNG", "accent");
                    }
                }
                sb.Append("]}");
                return;
            }

            if (state.GangsTabIndex == 1)
            {
                sb.Append(",\"map\":");
                AppendGangsMapJson(sb, state, gangService, playerX, playerY);
                sb.Append('}');
                return;
            }

            GangIncomeCycleResult econ = gangService.ComputeSingleCycleEconomics(
                gangService.PlayerGangId,
                gangService.GetIncomeHeatPenalty());
            string modeLabel = gangService.IncomeMode == GangIncomeMode.LaunderedBank ? "Bank 65%" : "Kotor 100%";

            sb.Append(",\"summary\":{\"zonesCount\":");
            sb.Append(econ.ZonesCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"netIncome\":");
            sb.Append(econ.NetIncome.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"heat\":");
            sb.Append(gangService.GangHeat.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"modeLabel\":");
            AppendJsonString(sb, modeLabel);
            sb.Append("},\"rows\":[");

            IReadOnlyList<TurfZoneDefinition> zones = gangService.GetAllZoneDefinitions();
            int totalRows = 3 + zones.Count + 1;
            int visRows = PhoneState.GangsVisibleRows;
            int rowStart = Math.Max(0, Math.Min(state.GangsScrollOffset, Math.Max(0, totalRows - visRows)));
            int rowEnd = Math.Min(totalRows, rowStart + visRows);

            for (int i = rowStart; i < rowEnd; i++)
            {
                if (i > rowStart) sb.Append(',');
                if (i == 0)
                {
                    string modeText = gangService.IncomeMode == GangIncomeMode.LaunderedBank
                        ? "Rekening Bank (65% bersih)"
                        : "Uang Kotor (100% ke tas)";
                    AppendGangRowJson(sb, i, "Mode Setoran Turf", modeText, "UBAH", "accent");
                }
                else if (i == 1)
                {
                    int pending = gangService.PendingDirtyCash;
                    AppendGangRowJson(
                        sb,
                        i,
                        "Ambil Uang Kotor",
                        pending > 0 ? $"Tersedia {FormatCash(pending)}" : "Belum ada setoran tertunda",
                        pending > 0 ? "AMBIL" : string.Empty,
                        pending > 0 ? "success" : "muted");
                }
                else if (i == 2)
                {
                    int backupCost = gangService.GetBackupCost(backupSquadSize);
                    AppendGangRowJson(
                        sb,
                        i,
                        "Panggil Backup",
                        $"{backupSquadSize} anggota gang  |  {FormatCash(backupCost)}",
                        "PANGGIL",
                        "cyan");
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
                    string tagTone;
                    if (isOwned)
                    {
                        int upgCost = gangService.GetUpgradeCost(def.ZoneId);
                        rightTag = upgCost > 0 ? $"UPG {FormatCash(upgCost)}" : "MAX";
                        tagTone = "success";
                    }
                    else
                    {
                        GangAttackEligibility elig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        if (elig.CanAttack)
                        {
                            rightTag = def.IsHoodHq ? "RAID HQ" : "SERANG";
                            tagTone = def.IsHoodHq ? "warning" : "cyan";
                        }
                        else if (elig.IsHqLocked)
                        {
                            rightTag = "TERKUNCI";
                            tagTone = "warning";
                        }
                        else
                        {
                            rightTag = "ISOLASI";
                            tagTone = "muted";
                        }
                    }

                    string displayTitle = def.IsHoodHq ? $"[HQ] {def.DisplayName}" : def.DisplayName;
                    int effIncome = def.IsHoodHq ? def.BaseIncomePerCycle * 2 : def.BaseIncomePerCycle;
                    AppendGangRowJson(sb, i, displayTitle, $"{ownerName}  |  Lv.{level}  |  {FormatCash(effIncome)}", rightTag, tagTone);
                }
                else
                {
                    AppendGangRowJson(sb, i, "Keluar dari Gang", "Lepas keanggotaan saat ini", "KELUAR", "danger");
                }
            }

            sb.Append("]}");
        }

        private static void AppendGangsMapJson(
            StringBuilder sb,
            PhoneState state,
            GangService gangService,
            float? playerX,
            float? playerY)
        {
            IReadOnlyList<TurfZoneDefinition> zones = gangService.GetAllZoneDefinitions();
            if (zones.Count == 0)
            {
                sb.Append("{\"selectedIdx\":0,\"totalCount\":0,\"selectedTitle\":\"\",\"isHq\":false,\"ownerName\":\"Netral\",\"level\":1,\"incomePerCycle\":0,\"statusLine\":\"\",\"statusTone\":\"muted\",\"actionLabel\":\"\",\"playerPos\":null,\"zones\":[]}");
                return;
            }

            int selectedIdx = Math.Max(0, Math.Min(state.GangsMapZoneIndex, zones.Count - 1));
            TurfZoneDefinition selected = zones[selectedIdx];
            TurfZoneState selectedState = gangService.GetZoneState(selected.ZoneId);

            bool isOwned = selectedState != null &&
                string.Equals(selectedState.OwnerGangId, gangService.PlayerGangId, StringComparison.OrdinalIgnoreCase);
            string ownerName = selectedState == null || string.IsNullOrWhiteSpace(selectedState.OwnerGangId)
                ? "Netral"
                : (gangService.GetFaction(selectedState.OwnerGangId)?.Name ?? selectedState.OwnerGangId);
            int level = selectedState != null ? selectedState.StrengthLevel : 1;
            int effBase = selected.IsHoodHq ? selected.BaseIncomePerCycle * 2 : selected.BaseIncomePerCycle;

            string statusLine;
            string statusTone;
            string actionLabel;
            if (isOwned)
            {
                int upgCost = gangService.GetUpgradeCost(selected.ZoneId);
                statusLine = selected.IsHoodHq ? "Markas HQ milikmu (Income 2x aktif)" : "Wilayah milikmu";
                statusTone = "success";
                actionLabel = upgCost > 0 ? $"Upgrade ({FormatCash(upgCost)})" : "Set GPS ke Zona";
            }
            else
            {
                GangAttackEligibility elig = gangService.EvaluateAttackEligibility(selected.ZoneId, gangService.PlayerGangId);
                statusLine = elig.Reason ?? string.Empty;
                if (elig.CanAttack)
                {
                    statusTone = selected.IsHoodHq ? "warning" : "cyan";
                    actionLabel = selected.IsHoodHq ? "Raid HQ / Set GPS" : "Rebut Wilayah / Set GPS";
                }
                else
                {
                    statusTone = "warning";
                    actionLabel = "Set GPS (Terkunci)";
                }
            }

            const float viewSpanX = 2400f;
            const float viewSpanY = 1750f;
            float camX = selected.CenterX;
            float camY = selected.CenterY;

            sb.Append("{\"selectedIdx\":");
            sb.Append(selectedIdx.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(zones.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"selectedTitle\":");
            AppendJsonString(sb, selected.IsHoodHq ? $"[HQ] {selected.DisplayName}" : selected.DisplayName);
            sb.Append(",\"isHq\":");
            sb.Append(selected.IsHoodHq ? "true" : "false");
            sb.Append(",\"ownerName\":");
            AppendJsonString(sb, ownerName);
            sb.Append(",\"level\":");
            sb.Append(level.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"incomePerCycle\":");
            sb.Append(effBase.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"statusLine\":");
            AppendJsonString(sb, statusLine);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"actionLabel\":");
            AppendJsonString(sb, actionLabel);

            sb.Append(",\"playerPos\":");
            if (playerX.HasValue && playerY.HasValue)
            {
                float px = ProjectPctX(playerX.Value, camX, viewSpanX);
                float py = ProjectPctY(playerY.Value, camY, viewSpanY);
                if (px >= 2f && px <= 98f && py >= 2f && py <= 98f)
                {
                    sb.Append("{\"x\":");
                    sb.Append(px.ToString("0.0", CultureInfo.InvariantCulture));
                    sb.Append(",\"y\":");
                    sb.Append(py.ToString("0.0", CultureInfo.InvariantCulture));
                    sb.Append('}');
                }
                else
                {
                    sb.Append("null");
                }
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"zones\":[");
            bool firstZone = true;
            for (int i = 0; i < zones.Count; i++)
            {
                TurfZoneDefinition def = zones[i];
                if (Math.Abs(def.CenterX - camX) > viewSpanX * 0.72f ||
                    Math.Abs(def.CenterY - camY) > viewSpanY * 0.72f)
                {
                    continue;
                }

                TurfAreaBounds area = def.Area;
                float left = ProjectPctX(area.West, camX, viewSpanX);
                float right = ProjectPctX(area.East, camX, viewSpanX);
                float top = ProjectPctY(area.North, camY, viewSpanY);
                float bottom = ProjectPctY(area.South, camY, viewSpanY);

                float x0 = Math.Max(0f, Math.Min(left, right));
                float x1 = Math.Min(100f, Math.Max(left, right));
                float y0 = Math.Max(0f, Math.Min(top, bottom));
                float y1 = Math.Min(100f, Math.Max(top, bottom));
                if (x1 <= x0 || y1 <= y0) continue;

                float cx = ProjectPctX(def.CenterX, camX, viewSpanX);
                float cy = ProjectPctY(def.CenterY, camY, viewSpanY);
                TurfZoneState zst = gangService.GetZoneState(def.ZoneId);
                string hex = GetFactionHexColor(zst?.OwnerGangId);
                string marker = string.Empty;
                if (cx >= 5f && cx <= 95f && cy >= 5f && cy <= 95f)
                {
                    if (def.IsHoodHq)
                    {
                        GangAttackEligibility hqElig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        marker = hqElig.IsHqLocked ? "LK" : "HQ";
                    }
                    else
                    {
                        GangAttackEligibility elig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        if (elig.CanAttack) marker = "ATK";
                    }
                }

                if (!firstZone) sb.Append(',');
                firstZone = false;
                sb.Append("{\"x\":");
                sb.Append(x0.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"y\":");
                sb.Append(y0.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"w\":");
                sb.Append((x1 - x0).ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"h\":");
                sb.Append((y1 - y0).ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"cx\":");
                sb.Append(cx.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"cy\":");
                sb.Append(cy.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"color\":");
                AppendJsonString(sb, hex);
                sb.Append(",\"selected\":");
                sb.Append(i == selectedIdx ? "true" : "false");
                sb.Append(",\"marker\":");
                AppendJsonString(sb, marker);
                sb.Append('}');
            }

            sb.Append("]}");
        }


        private static void AppendGangRowJson(
            StringBuilder sb,
            int index,
            string title,
            string subtitle,
            string badge,
            string tone)
        {
            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"title\":");
            AppendJsonString(sb, title ?? string.Empty);
            sb.Append(",\"subtitle\":");
            AppendJsonString(sb, subtitle ?? string.Empty);
            sb.Append(",\"badge\":");
            AppendJsonString(sb, badge ?? string.Empty);
            sb.Append(",\"tone\":");
            AppendJsonString(sb, tone);
            sb.Append('}');
        }

        private static float ProjectPctX(float worldX, float camX, float spanX)
        {
            return 50f + ((worldX - camX) / spanX) * 100f;
        }

        private static float ProjectPctY(float worldY, float camY, float spanY)
        {
            return 50f - ((worldY - camY) / spanY) * 100f;
        }

        private static string GetFactionHexColor(string factionId)
        {
            if (string.IsNullOrWhiteSpace(factionId)) return "#64748b";
            switch (factionId.Trim().ToLowerInvariant())
            {
                case "families": return "#22c55e";
                case "ballas": return "#a855f7";
                case "vagos": return "#eab308";
                case "marabunta": return "#38bdf8";
                case "lost_mc": return "#ef4444";
                case "triads": return "#6366f1";
                default: return "#f59e0b";
            }
        }

    }
}
