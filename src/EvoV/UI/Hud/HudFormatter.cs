using System;
using System.Collections.Generic;
using System.Globalization;
using EvoV.AI;
using EvoV.Core;
using EvoV.Diagnostics;

namespace EvoV.UI
{
    /// <summary>
    /// Pure-C# formatting helpers for the isolated Sandbox HUD and diagnostics overlay.
    /// </summary>
    public static class HudFormatter
    {
        private const int MaxOverlayLogEntries = 3;
        private const int MaxOverlayLogMessageLength = 72;

        public static string FormatCash(long cash)
        {
            long safeCash = cash < 0 ? 0L : cash;
            return "$" + safeCash.ToString("N0", CultureInfo.InvariantCulture);
        }

        public static string FormatSandboxBadge(bool isSandboxActive)
        {
            return isSandboxActive ? "[EVOV SANDBOX]" : string.Empty;
        }

        public static string FormatPoliceBoloHudLine(WitnessStatusSnapshot status)
        {
            if (status == null)
            {
                return string.Empty;
            }

            if (status.Phase == BoloPhase.HotPursuit)
            {
                return "PURSUIT: Suspect Identified";
            }

            if (status.HasActiveWitness)
            {
                int sec = Math.Max(0, (int)Math.Ceiling(status.WitnessRemainingSeconds));
                return status.ActiveWitnessCount > 1
                    ? string.Format(CultureInfo.InvariantCulture, "WITNESSES: {0} Reporting ({1}s)", status.ActiveWitnessCount, sec)
                    : string.Format(CultureInfo.InvariantCulture, "WITNESS: Reporting ({0}s)", sec);
            }

            if (status.Phase == BoloPhase.Investigating)
            {
                int sec = Math.Max(0, (int)Math.Ceiling(status.InvestigationRemainingSeconds));
                string tag = status.CurrentAppearanceMatchesBolo ? "Suspect Match" : "Disguise Active";
                return string.Format(CultureInfo.InvariantCulture, "BOLO SEARCH: {0} ({1}s)", tag, sec);
            }

            return string.Empty;
        }

        public static IReadOnlyList<string> FormatDebugOverlayLines(
            bool isSandboxActive,
            CharacterProfile activeProfile,
            int pedHandle,
            int modelHash,
            IReadOnlyList<ModuleDiagnostics> diagnostics,
            IReadOnlyList<LogEntry> recentLogs)
        {
            string modeLabel = isSandboxActive ? "ACTIVE" : "STORY";
            string profileLabel = activeProfile != null && !string.IsNullOrWhiteSpace(activeProfile.Name)
                ? activeProfile.Name
                : "(none)";

            int totalModuleErrors = 0;
            long totalTickMs = 0;
            if (diagnostics != null)
            {
                for (int i = 0; i < diagnostics.Count; i++)
                {
                    ModuleDiagnostics item = diagnostics[i];
                    if (item == null)
                    {
                        continue;
                    }

                    if (item.ErrorCount > 0)
                    {
                        totalModuleErrors += item.ErrorCount;
                    }

                    if (item.LastDurationMs > 0)
                    {
                        totalTickMs += item.LastDurationMs;
                    }
                }
            }

            var lines = new List<string>(2 + MaxOverlayLogEntries)
            {
                $"SANDBOX: {modeLabel} | Profile: {profileLabel}",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Ped: {0} (0x{1:X8}) | Tick: {2}ms | ModErrors: {3}",
                    pedHandle,
                    unchecked((uint)modelHash),
                    totalTickMs,
                    totalModuleErrors)
            };

            if (recentLogs == null || recentLogs.Count == 0)
            {
                return lines.AsReadOnly();
            }

            var recentAlerts = new List<string>(MaxOverlayLogEntries);
            for (int i = recentLogs.Count - 1; i >= 0 && recentAlerts.Count < MaxOverlayLogEntries; i--)
            {
                LogEntry entry = recentLogs[i];
                if (entry == null || (entry.Level != LogLevel.Warn && entry.Level != LogLevel.Error))
                {
                    continue;
                }

                string levelTag = entry.Level == LogLevel.Error ? "ERR" : "WRN";
                string component = string.IsNullOrWhiteSpace(entry.Component) ? "Core" : entry.Component;
                string message = TruncateMessage(entry.Message, MaxOverlayLogMessageLength);
                recentAlerts.Add($"[{levelTag}] {component}: {message}");
            }

            for (int i = recentAlerts.Count - 1; i >= 0; i--)
            {
                lines.Add(recentAlerts[i]);
            }

            return lines.AsReadOnly();
        }

        private static string TruncateMessage(string message, int maxLength)
        {
            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }

            string singleLine = message.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (singleLine.Length <= maxLength)
            {
                return singleLine;
            }

            return singleLine.Substring(0, maxLength - 3) + "...";
        }
    }
}
