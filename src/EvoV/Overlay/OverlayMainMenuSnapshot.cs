using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EvoV.Overlay
{
    public readonly struct OverlayMenuProfileDto
    {
        public readonly string Id;
        public readonly string Name;
        public readonly bool IsFemale;
        public readonly int Cash;
        public readonly int Bank;
        public readonly string MetaLine;
        public readonly bool IsActiveInSandbox;
        public readonly bool IsLastPlayed;

        public OverlayMenuProfileDto(
            string id,
            string name,
            bool isFemale,
            int cash,
            int bank,
            string metaLine,
            bool isActiveInSandbox,
            bool isLastPlayed)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            IsFemale = isFemale;
            Cash = cash;
            Bank = bank;
            MetaLine = metaLine ?? string.Empty;
            IsActiveInSandbox = isActiveInSandbox;
            IsLastPlayed = isLastPlayed;
        }
    }

    public sealed class OverlayMenuConfigDto
    {
        public string ToggleMenuKey { get; set; } = "F7";
        public string InventoryToggleKey { get; set; } = "I";
        public string RestrainKey { get; set; } = "T";
        public int AutoSaveIntervalSeconds { get; set; } = 30;
        public bool SmartHudEnabled { get; set; } = true;

        public float PedDensity { get; set; } = 1.0f;
        public float VehicleDensity { get; set; } = 1.0f;
        public bool EnableWanted { get; set; } = true;
        public bool EnableWeaponIntimidation { get; set; } = true;
        public float ThreatRadiusMeters { get; set; } = 3.0f;
        public float NpcMaxHealthMultiplier { get; set; } = 1.0f;
        public bool EnableAiNpcChat { get; set; }
        public string AiProvider { get; set; } = "ollama";
        public string AiModel { get; set; } = string.Empty;
        public bool AiEnableThinking { get; set; }
        public int AiTimeoutMs { get; set; } = 8000;
        public string MaskedAiApiKey { get; set; } = "Kosong";

        public bool EnableBodyCarry { get; set; } = true;
        public float CarryDistanceMeters { get; set; } = 1.8f;
        public int SurrenderLockSeconds { get; set; } = 30;
        public int RobberyCooldownMinutes { get; set; } = 5;
        public float WoundedHealthFraction { get; set; } = 0.2f;
        public int WoundedSurrenderLockSeconds { get; set; } = 20;

        public bool EnableDebugLog { get; set; }
        public bool ShowDebugOverlay { get; set; }
        public int MaxLogFileSizeKb { get; set; } = 1024;
        public bool DevModeEnabled { get; set; }
    }

    /// <summary>
    /// Compact JSON serializer and command value parser for the React F7 Main Menu overlay.
    /// </summary>
    public static class OverlayMainMenuSnapshot
    {
        public static string ClosedJson(bool isSandboxActive)
        {
            return isSandboxActive
                ? "{\"type\":\"menu_state\",\"visible\":false,\"sandbox\":true,\"profiles\":[],\"config\":{}}"
                : "{\"type\":\"menu_state\",\"visible\":false,\"sandbox\":false,\"profiles\":[],\"config\":{}}";
        }

        public static string BuildStateJson(
            bool isSandboxActive,
            IReadOnlyList<OverlayMenuProfileDto> profiles,
            OverlayMenuConfigDto cfg,
            string toast = null)
        {
            OverlayMenuConfigDto c = cfg ?? new OverlayMenuConfigDto();
            var sb = new StringBuilder(1536);
            sb.Append("{\"type\":\"menu_state\",\"visible\":true,\"sandbox\":");
            sb.Append(isSandboxActive ? "true" : "false");
            if (!string.IsNullOrEmpty(toast))
            {
                sb.Append(",\"toast\":");
                AppendJsonString(sb, toast);
            }

            sb.Append(",\"profiles\":[");
            if (profiles != null)
            {
                for (int i = 0; i < profiles.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    OverlayMenuProfileDto p = profiles[i];
                    sb.Append("{\"id\":");
                    AppendJsonString(sb, p.Id);
                    sb.Append(",\"name\":");
                    AppendJsonString(sb, p.Name);
                    sb.Append(",\"gender\":");
                    sb.Append(p.IsFemale ? "\"female\"" : "\"male\"");
                    sb.Append(",\"cash\":");
                    sb.Append(p.Cash.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"bank\":");
                    sb.Append(p.Bank.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"metaLine\":");
                    AppendJsonString(sb, p.MetaLine);
                    sb.Append(",\"isActiveInSandbox\":");
                    sb.Append(p.IsActiveInSandbox ? "true" : "false");
                    sb.Append(",\"isLastPlayed\":");
                    sb.Append(p.IsLastPlayed ? "true" : "false");
                    sb.Append('}');
                }
            }

            sb.Append("],\"config\":{");
            sb.Append("\"toggleMenuKey\":"); AppendJsonString(sb, c.ToggleMenuKey);
            sb.Append(",\"inventoryToggleKey\":"); AppendJsonString(sb, c.InventoryToggleKey);
            sb.Append(",\"restrainKey\":"); AppendJsonString(sb, c.RestrainKey);
            sb.Append(",\"autoSaveIntervalSeconds\":"); sb.Append(c.AutoSaveIntervalSeconds.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"smartHudEnabled\":"); sb.Append(c.SmartHudEnabled ? "true" : "false");

            sb.Append(",\"pedDensity\":"); sb.Append(c.PedDensity.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"vehicleDensity\":"); sb.Append(c.VehicleDensity.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"enableWanted\":"); sb.Append(c.EnableWanted ? "true" : "false");
            sb.Append(",\"enableWeaponIntimidation\":"); sb.Append(c.EnableWeaponIntimidation ? "true" : "false");
            sb.Append(",\"threatRadiusMeters\":"); sb.Append(c.ThreatRadiusMeters.ToString("0.0#", CultureInfo.InvariantCulture));
            sb.Append(",\"npcMaxHealthMultiplier\":"); sb.Append(c.NpcMaxHealthMultiplier.ToString("0.0#", CultureInfo.InvariantCulture));
            sb.Append(",\"enableAiNpcChat\":"); sb.Append(c.EnableAiNpcChat ? "true" : "false");
            sb.Append(",\"aiProvider\":"); AppendJsonString(sb, c.AiProvider);
            sb.Append(",\"aiModel\":"); AppendJsonString(sb, c.AiModel);
            sb.Append(",\"aiEnableThinking\":"); sb.Append(c.AiEnableThinking ? "true" : "false");
            sb.Append(",\"aiTimeoutMs\":"); sb.Append(c.AiTimeoutMs.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"maskedAiApiKey\":"); AppendJsonString(sb, c.MaskedAiApiKey);

            sb.Append(",\"enableBodyCarry\":"); sb.Append(c.EnableBodyCarry ? "true" : "false");
            sb.Append(",\"carryDistanceMeters\":"); sb.Append(c.CarryDistanceMeters.ToString("0.0#", CultureInfo.InvariantCulture));
            sb.Append(",\"surrenderLockSeconds\":"); sb.Append(c.SurrenderLockSeconds.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"robberyCooldownMinutes\":"); sb.Append(c.RobberyCooldownMinutes.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"woundedHealthFraction\":"); sb.Append(c.WoundedHealthFraction.ToString("0.0#", CultureInfo.InvariantCulture));
            sb.Append(",\"woundedSurrenderLockSeconds\":"); sb.Append(c.WoundedSurrenderLockSeconds.ToString(CultureInfo.InvariantCulture));

            sb.Append(",\"enableDebugLog\":"); sb.Append(c.EnableDebugLog ? "true" : "false");
            sb.Append(",\"showDebugOverlay\":"); sb.Append(c.ShowDebugOverlay ? "true" : "false");
            sb.Append(",\"maxLogFileSizeKb\":"); sb.Append(c.MaxLogFileSizeKb.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"devModeEnabled\":"); sb.Append(c.DevModeEnabled ? "true" : "false");
            sb.Append("}}");
            return sb.ToString();
        }

        public static bool TryReadJsonBool(string json, string key, out bool value)
        {
            value = false;
            if (!TryLocateValueStart(json, key, out int idx)) return false;
            if (idx + 4 <= json.Length && string.Compare(json, idx, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
            {
                value = true;
                return true;
            }
            if (idx + 5 <= json.Length && string.Compare(json, idx, "false", 0, 5, StringComparison.OrdinalIgnoreCase) == 0)
            {
                value = false;
                return true;
            }
            return false;
        }

        public static bool TryReadJsonFloat(string json, string key, out float value)
        {
            value = 0f;
            if (!TryLocateValueStart(json, key, out int idx)) return false;
            int end = idx;
            while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-' || json[end] == '.' || json[end] == '+'))
            {
                end++;
            }
            if (end <= idx) return false;
            return float.TryParse(json.Substring(idx, end - idx), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryLocateValueStart(string json, string key, out int valueIndex)
        {
            valueIndex = -1;
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return false;
            string token = "\"" + key + "\":";
            int pos = json.IndexOf(token, StringComparison.Ordinal);
            if (pos < 0) return false;
            int idx = pos + token.Length;
            while (idx < json.Length && char.IsWhiteSpace(json[idx])) idx++;
            if (idx >= json.Length) return false;
            valueIndex = idx;
            return true;
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '\\': sb.Append("\\\\"); break;
                        case '"': sb.Append("\\\""); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c >= 0x20) sb.Append(c);
                            break;
                    }
                }
            }
            sb.Append('"');
        }
    }
}
