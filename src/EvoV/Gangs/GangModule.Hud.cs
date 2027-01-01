using System;
using System.Drawing;
using EvoV.UI;
using GTA.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Gangs
{
    public sealed partial class GangModule
    {
        private readonly EvoVUiCanvas _warHudCanvas = new EvoVUiCanvas();

        private static readonly Color WarHudBg = Color.FromArgb(208, 12, 16, 22);
        private static readonly Color WarHudAccentAttack = Color.FromArgb(245, 220, 48, 64);
        private static readonly Color WarHudAccentDefend = Color.FromArgb(245, 245, 158, 11);
        private static readonly Color WarHudBarTrack = Color.FromArgb(145, 38, 46, 58);
        private static readonly Color WarHudTitleText = Color.FromArgb(250, 248, 250, 252);
        private static readonly Color WarHudSubText = Color.FromArgb(225, 203, 213, 225);
        private static readonly Color WarHudWarnBg = Color.FromArgb(232, 185, 28, 28);

        /// <summary>
        /// Draws a lightweight top-center combat HUD while a Turf War is active.
        /// Called per-frame from EvoVScript.OnTick.
        /// </summary>
        public void DrawWarHud(long nowMs, bool suppressHud)
        {
            if (!_isSandboxActive || !_warEngine.IsWarActive || suppressHud || Screen.IsFadedOut)
            {
                return;
            }

            try
            {
                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                const float cardW = 360f;
                const float cardH = 74f;
                float x = (screenW - cardW) * 0.5f;
                const float y = 24f;

                Color accent = _warEngine.IsPlayerDefending ? WarHudAccentDefend : WarHudAccentAttack;
                _warHudCanvas.DrawRect(x, y, cardW, cardH, WarHudBg);
                _warHudCanvas.DrawRect(x, y, cardW, 3.5f, accent);

                TurfZoneDefinition def = GangCatalog.FindZoneById(_warEngine.ActiveZoneId);
                string zoneLabel = def != null ? def.DisplayName.ToUpperInvariant() : "ZONA TURF";
                string modeLabel = _warEngine.IsPlayerDefending
                    ? "PERTAHANKAN"
                    : (_warEngine.Mode == GangWarMode.Hit
                        ? "HIT WILAYAH"
                        : (def != null && def.IsHoodHq ? "RAID HQ" : "TAKEOVER"));
                string header = $"{modeLabel} · {zoneLabel}";
                _warHudCanvas.DrawText(header, x + 12f, y + 9f, 0.30f, WarHudTitleText, Alignment.Left, Font.ChaletComprimeCologne);

                string waveTag = $"WAVE {_warEngine.CurrentWave}/{_warEngine.TargetWaveCount}";
                _warHudCanvas.DrawText(waveTag, x + cardW - 12f, y + 9f, 0.30f, accent, Alignment.Right, Font.ChaletComprimeCologne);

                int waveTotal = Math.Max(1, _warEngine.Budget.GetWaveTickets(_warEngine.CurrentWave));
                int remainingInWave = Math.Max(0, _warEngine.WaveTicketsRemaining) + _enemyPeds.Count;
                float progress = 1f - Math.Max(0f, Math.Min(1f, remainingInWave / (float)waveTotal));

                const float barXOff = 12f;
                float barW = cardW - 24f;
                float barY = y + 36f;
                _warHudCanvas.DrawRect(x + barXOff, barY, barW, 6f, WarHudBarTrack);
                _warHudCanvas.DrawRect(x + barXOff, barY, barW * progress, 6f, accent);

                string statusLeft = _isWarInIntermission
                    ? "Wave berikutnya segera tiba..."
                    : $"Musuh: {_enemyPeds.Count} aktif · {remainingInWave} sisa wave";
                _warHudCanvas.DrawText(statusLeft, x + 12f, y + 48f, 0.25f, WarHudSubText, Alignment.Left, Font.ChaletLondon);

                string statusRight = $"Backup: {_backupPeds.Count}";
                _warHudCanvas.DrawText(statusRight, x + cardW - 12f, y + 48f, 0.25f, WarHudSubText, Alignment.Right, Font.ChaletLondon);

                if (!_isPlayerInsideWarZone)
                {
                    long remainSec = Math.Max(0, (_warEngine.GetOutOfZoneRemainingMs(nowMs) + 999) / 1000);
                    float warnY = y + cardH + 6f;
                    _warHudCanvas.DrawRect(x, warnY, cardW, 24f, WarHudWarnBg);
                    _warHudCanvas.DrawText(
                        $"KEMBALI KE ZONA PERANG! ({remainSec} detik)",
                        x + cardW * 0.5f,
                        warnY + 3f,
                        0.28f,
                        WarHudTitleText,
                        Alignment.Center,
                        Font.ChaletComprimeCologne);
                }
            }
            catch
            {
                // Ignore transient HUD rendering errors.
            }
        }
    }
}
