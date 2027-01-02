using System;
using System.Drawing;
using EvoV.AI;
using EvoV.GameBridge;
using EvoV.Overlay;
using EvoV.UI.Kit;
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
    /// Shared Persona-inspired borderless Dual-Shard world-space prompt built on
    /// <see cref="UiKit"/> (matching <see cref="ContextActionMenuUi"/>'s Sharp Shard NPC menu:
    /// detached keycap + 3px gap + high-contrast body strip, plus optional -4px staggered
    /// dark sub-shard for subtitle, with zero outer border and zero thick 1-sided accent bar).
    /// </summary>
    internal static class WorldPromptUi
    {
        private const float PrimaryHeight = 32f;
        private const float KeyWidth = 32f;
        private const float KeyBodyGap = 3f;
        private const float SubHeight = 22f;
        private const float SubRowGap = 3f;
        private const float SubStaggerX = -4f;

        private static readonly EvoVUiCanvas SharedCanvas = new EvoVUiCanvas();

        public static Color ResolveAccent(WorldPromptTone tone)
        {
            switch (tone)
            {
                case WorldPromptTone.Safehouse:
                    return UiColors.Matcha;
                case WorldPromptTone.Warning:
                    return UiColors.Warning;
                default:
                    return UiColors.Accent;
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

            if (WorldOverlayFeed.OverlayActive)
            {
                string toneName = tone == WorldPromptTone.Safehouse
                    ? "safehouse"
                    : (tone == WorldPromptTone.Warning ? "warning" : "primary");
                float x01 = screenW > 1f ? (anchorX / screenW) : 0.5f;
                float y01 = anchorY / 1080f;
                WorldOverlayFeed.SubmitPrompt(keyLabel, title, subtitle, toneName, x01, y01);
                return;
            }

            bool hasKey = !string.IsNullOrWhiteSpace(keyLabel);
            string key = hasKey ? keyLabel.Trim().ToUpperInvariant() : string.Empty;
            string fittedTitle = canvas.FitTextWithEllipsis(title.Trim(), 250f, UiType.BodyActive, Font.ChaletLondon);
            float titleW = canvas.MeasureTextWidth(fittedTitle, UiType.BodyActive, Font.ChaletLondon);
            float bodyW = Math.Max(96f, titleW + UiSpace.Lg * 2f);
            float primaryW = hasKey ? (KeyWidth + KeyBodyGap + bodyW) : bodyW;

            bool hasSub = !string.IsNullOrWhiteSpace(subtitle);
            string fittedSub = hasSub
                ? canvas.FitTextWithEllipsis(subtitle.Trim(), 260f, UiType.Caption, Font.ChaletLondon)
                : string.Empty;
            float subW = hasSub
                ? Math.Max(72f, canvas.MeasureTextWidth(fittedSub, UiType.Caption, Font.ChaletLondon) + UiSpace.Md * 2f)
                : 0f;

            float totalW = Math.Max(primaryW, subW);
            float totalH = hasSub ? (PrimaryHeight + SubRowGap + SubHeight) : PrimaryHeight;

            FloatingCardRect pos = NpcInteractionMenuBuilder.ComputeWorldSpaceCardPosition(
                anchorX,
                anchorY,
                totalW,
                totalH,
                screenW,
                1080f);

            Color accent = ResolveAccent(tone);
            float bodyX = pos.X;

            if (hasKey)
            {
                Color keyTextCol = tone == WorldPromptTone.Warning ? UiColors.ShardActiveText : UiColors.Text;
                UiKit.Keycap(
                    canvas,
                    pos.X,
                    pos.Y,
                    KeyWidth,
                    PrimaryHeight,
                    key,
                    new UiKeycapProps(
                        background: accent,
                        textColor: keyTextCol,
                        textScale: UiType.KeycapActive,
                        font: Font.ChaletComprimeCologne));
                bodyX = pos.X + KeyWidth + KeyBodyGap;
            }

            Color bodyBg = hasKey ? UiColors.ShardActiveBg : UiColors.ShardBodyBg;
            Color titleCol = hasKey
                ? UiColors.ShardActiveText
                : (tone == WorldPromptTone.Warning ? UiColors.Warning : UiColors.Text);

            canvas.DrawRect(bodyX, pos.Y, bodyW, PrimaryHeight, bodyBg);
            canvas.DrawTextCenteredY(
                fittedTitle,
                bodyX + UiSpace.Lg,
                pos.Y,
                PrimaryHeight,
                UiType.BodyActive,
                titleCol,
                Alignment.Left,
                Font.ChaletLondon);

            if (hasSub)
            {
                float subX = Math.Max(8f, pos.X + SubStaggerX);
                float subY = pos.Y + PrimaryHeight + SubRowGap;
                canvas.DrawRect(subX, subY, subW, SubHeight, UiColors.ShardKeyBg);
                canvas.DrawTextCenteredY(
                    fittedSub,
                    subX + UiSpace.Md,
                    subY,
                    SubHeight,
                    UiType.Caption,
                    UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }
        }
    }
}
