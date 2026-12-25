using System;
using System.Drawing;
using EvoV.AI;
using EvoV.GameBridge;
using EvoV.Inventory;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    public enum WorldPromptTone
    {
        Primary = 0,
        Safehouse = 1,
        Warning = 2
    }

    /// <summary>
    /// Shared GTA 6-style world-space floating prompt pill adhering to DESIGN.md
    /// (Matcha Noir &amp; Hot Pink InventoryPalette, ASCII/Latin glyphs only, zero off-screen fallback).
    /// </summary>
    internal static class WorldPromptUi
    {
        private static readonly EvoVUiCanvas SharedCanvas = new EvoVUiCanvas();

        public static Color ResolveAccent(WorldPromptTone tone)
        {
            switch (tone)
            {
                case WorldPromptTone.Safehouse:
                    return InventoryPalette.Matcha;
                case WorldPromptTone.Warning:
                    return InventoryPalette.Warning;
                default:
                    return InventoryPalette.Accent;
            }
        }

        public static bool TryDrawAtWorldPos(
            Vector3 worldPos,
            string keyLabel,
            string title,
            string subtitle = "",
            WorldPromptTone tone = WorldPromptTone.Primary)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return false;
            }

            if (!EvoVNatives.TryWorld3DToScreen2D(worldPos.X, worldPos.Y, worldPos.Z, out float sx, out float sy))
            {
                return false;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float anchorX = sx * screenW;
            float anchorY = sy * 1080f;
            DrawAtScreenAnchor(SharedCanvas, screenW, anchorX, anchorY, keyLabel, title, subtitle, tone);
            return true;
        }

        public static void DrawAtScreenAnchor(
            EvoVUiCanvas canvas,
            float screenW,
            float anchorX,
            float anchorY,
            string keyLabel,
            string title,
            string subtitle = "",
            WorldPromptTone tone = WorldPromptTone.Primary)
        {
            if (canvas == null || string.IsNullOrWhiteSpace(title))
            {
                return;
            }

            bool hasKey = !string.IsNullOrWhiteSpace(keyLabel);
            string key = hasKey ? keyLabel.Trim().ToUpperInvariant() : string.Empty;
            string text = string.IsNullOrWhiteSpace(subtitle)
                ? title.Trim()
                : title.Trim() + "  •  " + subtitle.Trim();
            string fitted = canvas.FitTextWithEllipsis(text, 280f, 0.27f, Font.ChaletLondon);
            float textW = canvas.MeasureTextWidth(fitted, 0.27f, Font.ChaletLondon);
            const float pillH = 34f;
            const float keySize = 22f;
            float pillW = hasKey
                ? (10f + keySize + 10f + textW + 14f)
                : (14f + textW + 14f);

            FloatingCardRect pos = NpcInteractionMenuBuilder.ComputeWorldSpaceCardPosition(
                anchorX,
                anchorY,
                pillW,
                pillH,
                screenW,
                1080f);

            Color accent = ResolveAccent(tone);
            canvas.DrawRect(pos.X, pos.Y, pillW, pillH, InventoryPalette.Bg);
            canvas.DrawOutline(pos.X, pos.Y, pillW, pillH, 1.25f, accent);
            canvas.DrawRect(pos.X, pos.Y, 3f, pillH, accent);

            float textX;
            if (hasKey)
            {
                float keyX = pos.X + 9f;
                float keyY = pos.Y + (pillH - keySize) * 0.5f;
                canvas.DrawRect(keyX, keyY, keySize, keySize, accent);
                canvas.DrawTextCenteredY(
                    key,
                    keyX + keySize * 0.5f,
                    keyY,
                    keySize,
                    0.24f,
                    InventoryPalette.OnAccent,
                    Alignment.Center,
                    Font.ChaletLondon);
                textX = keyX + keySize + 9f;
            }
            else
            {
                textX = pos.X + 12f;
            }

            canvas.DrawTextCenteredY(
                fitted,
                textX,
                pos.Y,
                pillH,
                0.27f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);
        }
    }
}
