using System;
using System.Drawing;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI.Kit
{
    public readonly struct UiCardProps
    {
        public readonly Color? Background;
        public readonly Color? BorderColor;
        public readonly float BorderThickness;
        public readonly Color? TopAccentColor;
        public readonly float TopAccentHeight;
        public readonly Color? LeftAccentColor;
        public readonly float LeftAccentWidth;

        public UiCardProps(
            Color? background = null,
            Color? borderColor = null,
            float borderThickness = 1.5f,
            Color? topAccentColor = null,
            float topAccentHeight = 2.5f,
            Color? leftAccentColor = null,
            float leftAccentWidth = 0f)
        {
            Background = background;
            BorderColor = borderColor;
            BorderThickness = borderThickness;
            TopAccentColor = topAccentColor;
            TopAccentHeight = topAccentHeight;
            LeftAccentColor = leftAccentColor;
            LeftAccentWidth = leftAccentWidth;
        }
    }

    public readonly struct UiBadgeProps
    {
        public readonly UiVariant Variant;
        public readonly Color? Background;
        public readonly Color? TextColor;
        public readonly Color? BorderColor;
        public readonly Color? LeftBarColor;
        public readonly float LeftBarWidth;
        public readonly float OutlineThickness;
        public readonly float TextScale;

        public UiBadgeProps(
            UiVariant variant = UiVariant.Default,
            Color? background = null,
            Color? textColor = null,
            Color? borderColor = null,
            Color? leftBarColor = null,
            float leftBarWidth = 0f,
            float outlineThickness = 0f,
            float textScale = UiType.Caption)
        {
            Variant = variant;
            Background = background;
            TextColor = textColor;
            BorderColor = borderColor;
            LeftBarColor = leftBarColor;
            LeftBarWidth = leftBarWidth;
            OutlineThickness = outlineThickness;
            TextScale = textScale;
        }
    }

    public readonly struct UiKeycapProps
    {
        public readonly UiVariant Variant;
        public readonly Color? Background;
        public readonly Color? TextColor;
        public readonly float TextScale;
        public readonly Font Font;

        public UiKeycapProps(
            UiVariant variant = UiVariant.Accent,
            Color? background = null,
            Color? textColor = null,
            float textScale = UiType.Small,
            Font font = Font.ChaletLondon)
        {
            Variant = variant;
            Background = background;
            TextColor = textColor;
            TextScale = textScale;
            Font = font;
        }
    }

    public readonly struct UiHeaderProps
    {
        public readonly float Height;
        public readonly Color? Background;
        public readonly Color? TextColor;
        public readonly float TextScale;
        public readonly Font Font;
        public readonly float PadLeft;
        public readonly Color? BottomRuleColor;
        public readonly float BottomRuleHeight;
        public readonly string BadgeText;
        public readonly float BadgeWidth;
        public readonly float BadgeHeight;
        public readonly UiBadgeProps BadgeProps;

        public UiHeaderProps(
            float height = 36f,
            Color? background = null,
            Color? textColor = null,
            float textScale = UiType.Title,
            Font font = Font.ChaletComprimeCologne,
            float padLeft = 10f,
            Color? bottomRuleColor = null,
            float bottomRuleHeight = 2.5f,
            string badgeText = null,
            float badgeWidth = 0f,
            float badgeHeight = 21f,
            UiBadgeProps badgeProps = default)
        {
            Height = height;
            Background = background;
            TextColor = textColor;
            TextScale = textScale;
            Font = font;
            PadLeft = padLeft;
            BottomRuleColor = bottomRuleColor;
            BottomRuleHeight = bottomRuleHeight;
            BadgeText = badgeText;
            BadgeWidth = badgeWidth;
            BadgeHeight = badgeHeight;
            BadgeProps = badgeProps;
        }
    }

    public readonly struct UiButtonProps
    {
        public readonly UiVariant Variant;
        public readonly UiSize Size;
        public readonly bool Active;
        public readonly bool Disabled;
        public readonly bool DrawOutline;
        public readonly Font Font;

        public UiButtonProps(
            UiVariant variant = UiVariant.Default,
            UiSize size = UiSize.Md,
            bool active = false,
            bool disabled = false,
            bool drawOutline = false,
            Font font = Font.ChaletLondon)
        {
            Variant = variant;
            Size = size;
            Active = active;
            Disabled = disabled;
            DrawOutline = drawOutline;
            Font = font;
        }
    }

    public readonly struct UiListRowProps
    {
        public readonly bool Selected;
        public readonly bool IsWarning;
        public readonly bool IsMuted;
        public readonly Color AccentColor;
        public readonly string RightTag;
        public readonly float KeySize;

        public UiListRowProps(
            bool selected,
            Color accentColor,
            bool isWarning = false,
            bool isMuted = false,
            string rightTag = null,
            float keySize = 22f)
        {
            Selected = selected;
            AccentColor = accentColor;
            IsWarning = isWarning;
            IsMuted = isMuted;
            RightTag = rightTag;
            KeySize = keySize;
        }
    }

    public readonly struct UiShardRowProps
    {
        public readonly bool Selected;
        public readonly bool IsWarning;
        public readonly bool IsMuted;
        public readonly Color AccentColor;
        public readonly string RightTag;
        public readonly float KeyWidth;
        public readonly float KeyBodyGap;

        public UiShardRowProps(
            bool selected,
            Color accentColor,
            bool isWarning = false,
            bool isMuted = false,
            string rightTag = null,
            float keyWidth = 28f,
            float keyBodyGap = 3f)
        {
            Selected = selected;
            AccentColor = accentColor;
            IsWarning = isWarning;
            IsMuted = isMuted;
            RightTag = rightTag;
            KeyWidth = keyWidth;
            KeyBodyGap = keyBodyGap;
        }
    }

    /// <summary>
    /// Centralized shadcn/ui-inspired zero-GC component wrapper over <see cref="EvoVUiCanvas"/>.
    /// Keeps Matcha Noir &amp; Hot Pink styling consistent across EvoV HUDs, menus, and prompts.
    /// </summary>
    internal static class UiKit
    {
        public static void Card(EvoVUiCanvas canvas, float x, float y, float w, float h, UiCardProps props = default)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return;
            }

            Color bg = props.Background ?? UiColors.Bg;
            canvas.DrawRect(x, y, w, h, bg);

            if (props.BorderThickness > 0f)
            {
                Color border = props.BorderColor ?? UiColors.OutlineVariant;
                canvas.DrawOutline(x, y, w, h, props.BorderThickness, border);
            }

            if (props.TopAccentColor.HasValue && props.TopAccentHeight > 0f)
            {
                canvas.DrawRect(x, y, w, props.TopAccentHeight, props.TopAccentColor.Value);
            }

            if (props.LeftAccentColor.HasValue && props.LeftAccentWidth > 0f)
            {
                canvas.DrawRect(x, y, props.LeftAccentWidth, h, props.LeftAccentColor.Value);
            }
        }

        public static void Divider(EvoVUiCanvas canvas, float x, float y, float w, float thickness = 1f, Color? color = null)
        {
            if (canvas == null || w <= 0f || thickness <= 0f)
            {
                return;
            }

            canvas.DrawRect(x, y, w, thickness, color ?? UiColors.Divider);
        }

        public static void Badge(EvoVUiCanvas canvas, float x, float y, float w, float h, string text, UiBadgeProps props = default)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return;
            }

            UiResolvedColors resolved = UiStyleResolver.Resolve(props.Variant);
            Color bg = props.Background ?? resolved.Background;
            Color fg = props.TextColor ?? resolved.Foreground;

            canvas.DrawRect(x, y, w, h, bg);

            if (props.OutlineThickness > 0f)
            {
                canvas.DrawOutline(x, y, w, h, props.OutlineThickness, props.BorderColor ?? resolved.Border);
            }

            if (props.LeftBarWidth > 0f)
            {
                canvas.DrawRect(x, y, props.LeftBarWidth, h, props.LeftBarColor ?? resolved.Border);
            }

            if (!string.IsNullOrEmpty(text))
            {
                float scale = props.TextScale > 0f ? props.TextScale : UiType.Caption;
                float centerOffset = props.LeftBarWidth > 0f ? props.LeftBarWidth * 0.4f : 0f;
                canvas.DrawTextCenteredY(
                    text,
                    x + w * 0.5f + centerOffset,
                    y,
                    h,
                    scale,
                    fg,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }

        public static void Keycap(EvoVUiCanvas canvas, float x, float y, float w, float h, string keyText, UiKeycapProps props = default)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return;
            }

            UiResolvedColors resolved = UiStyleResolver.Resolve(props.Variant);
            Color bg = props.Background ?? resolved.Background;
            Color fg = props.TextColor ?? resolved.Foreground;
            float scale = props.TextScale > 0f ? props.TextScale : UiType.Small;

            canvas.DrawRect(x, y, w, h, bg);
            if (!string.IsNullOrEmpty(keyText))
            {
                canvas.DrawTextCenteredY(
                    keyText,
                    x + w * 0.5f,
                    y,
                    h,
                    scale,
                    fg,
                    Alignment.Center,
                    props.Font);
            }
        }

        public static void HeaderStrip(EvoVUiCanvas canvas, float x, float y, float w, string title, UiHeaderProps props)
        {
            if (canvas == null || w <= 0f || props.Height <= 0f)
            {
                return;
            }

            if (props.Background.HasValue && props.Background.Value.A > 0)
            {
                canvas.DrawRect(x, y, w, props.Height, props.Background.Value);
            }

            float ruleH = props.BottomRuleColor.HasValue ? Math.Max(0f, props.BottomRuleHeight) : 0f;
            if (props.BottomRuleColor.HasValue && ruleH > 0f)
            {
                canvas.DrawRect(x, y + props.Height - ruleH, w, ruleH, props.BottomRuleColor.Value);
            }

            bool hasBadge = !string.IsNullOrWhiteSpace(props.BadgeText) && props.BadgeWidth > 0f;
            float padLeft = props.PadLeft > 0f ? props.PadLeft : 10f;
            float titleMaxW = hasBadge
                ? Math.Max(48f, w - props.BadgeWidth - padLeft - 14f)
                : Math.Max(48f, w - padLeft - 8f);
            float textScale = props.TextScale > 0f ? props.TextScale : UiType.Title;
            string fitted = canvas.FitTextWithEllipsis(title ?? string.Empty, titleMaxW, textScale, props.Font);

            canvas.DrawTextCenteredY(
                fitted,
                x + padLeft,
                y,
                props.Height - ruleH,
                textScale,
                props.TextColor ?? UiColors.Text,
                Alignment.Left,
                props.Font);

            if (hasBadge)
            {
                float badgeH = props.BadgeHeight > 0f ? props.BadgeHeight : 21f;
                float bx = x + w - props.BadgeWidth - UiSpace.Sm;
                float by = y + (props.Height - ruleH - badgeH) * 0.5f;
                Badge(canvas, bx, by, props.BadgeWidth, badgeH, props.BadgeText, props.BadgeProps);
            }
        }

        public static bool Button(EvoVUiCanvas canvas, float x, float y, float w, float h, string label, UiButtonProps props = default)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return false;
            }

            bool hovered = !props.Disabled && canvas.Hit(x, y, w, h);
            UiResolvedColors colors = UiStyleResolver.Resolve(props.Variant, hovered, props.Active, props.Disabled);
            UiSizeMetrics metrics = UiStyleResolver.ResolveSize(props.Size);

            if (colors.Background.A > 0)
            {
                canvas.DrawRect(x, y, w, h, colors.Background);
            }

            if (props.DrawOutline && colors.Border.A > 0)
            {
                canvas.DrawOutline(x, y, w, h, 1.25f, colors.Border);
            }

            if (!string.IsNullOrEmpty(label))
            {
                string fitted = canvas.FitTextWithEllipsis(label, Math.Max(20f, w - metrics.PadX * 2f), metrics.TextScale, props.Font);
                canvas.DrawTextCenteredY(
                    fitted,
                    x + w * 0.5f,
                    y,
                    h,
                    metrics.TextScale,
                    colors.Foreground,
                    Alignment.Center,
                    props.Font);
            }

            return hovered && canvas.LeftJustPressed;
        }

        public static void ListRow(
            EvoVUiCanvas canvas,
            float x,
            float y,
            float w,
            float h,
            string keyText,
            string label,
            UiListRowProps props)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return;
            }

            Color rowBg = props.Selected ? UiColors.SlotActive : UiColors.Surface;
            Color borderCol = props.Selected ? props.AccentColor : UiColors.OutlineVariant;
            Color labelCol = props.Selected
                ? UiColors.Text
                : (props.IsMuted
                    ? UiColors.TextMuted
                    : (props.IsWarning ? UiColors.Warning : UiColors.TextSecondary));

            canvas.DrawRect(x, y, w, h, rowBg);
            canvas.DrawOutline(x, y, w, h, props.Selected ? 1.5f : 1f, borderCol);

            if (props.Selected)
            {
                canvas.DrawRect(x, y, 3.5f, h, props.AccentColor);
            }

            float keySize = props.KeySize > 0f ? props.KeySize : 22f;
            float keyX = x + UiSpace.Md;
            float keyY = y + (h - keySize) * 0.5f;
            Keycap(
                canvas,
                keyX,
                keyY,
                keySize,
                keySize,
                keyText,
                new UiKeycapProps(
                    background: props.Selected ? props.AccentColor : UiColors.BgSolid,
                    textColor: props.Selected ? UiColors.OnAccent : UiColors.TextMuted,
                    textScale: UiType.Small,
                    font: Font.ChaletLondon));

            bool hasRightTag = !string.IsNullOrWhiteSpace(props.RightTag);
            float rightReserve = hasRightTag
                ? (canvas.MeasureTextWidth(props.RightTag, UiType.Caption, Font.ChaletLondon) + 18f)
                : 10f;
            float labelX = keyX + keySize + 10f;
            float maxLabelW = Math.Max(30f, (x + w) - labelX - rightReserve);
            string fittedLabel = canvas.FitTextWithEllipsis(label ?? string.Empty, maxLabelW, 0.27f, Font.ChaletLondon);
            canvas.DrawTextCenteredY(
                fittedLabel,
                labelX,
                y,
                h,
                0.27f,
                labelCol,
                Alignment.Left,
                Font.ChaletLondon);

            if (hasRightTag)
            {
                canvas.DrawTextCenteredY(
                    props.RightTag,
                    x + w - 10f,
                    y,
                    h,
                    UiType.Caption,
                    props.Selected ? props.AccentColor : UiColors.TextMuted,
                    Alignment.Right,
                    Font.ChaletLondon);
            }
        }

        public static void ShardRow(
            EvoVUiCanvas canvas,
            float x,
            float y,
            float totalW,
            float h,
            string keyText,
            string label,
            UiShardRowProps props)
        {
            if (canvas == null || totalW <= 0f || h <= 0f)
            {
                return;
            }

            float keyW = props.KeyWidth > 0f ? props.KeyWidth : 28f;
            float gap = props.KeyBodyGap >= 0f ? props.KeyBodyGap : 3f;
            float bodyW = Math.Max(140f, totalW - keyW - gap);

            // Detached oversized keycap
            Keycap(
                canvas,
                x,
                y,
                keyW,
                h,
                keyText,
                new UiKeycapProps(
                    background: props.Selected ? props.AccentColor : UiColors.ShardKeyBg,
                    textColor: props.Selected ? UiColors.Text : UiColors.TextMuted,
                    textScale: props.Selected ? UiType.KeycapActive : UiType.Keycap,
                    font: Font.ChaletComprimeCologne));

            // Detached body strip
            float bx = x + keyW + gap;
            canvas.DrawRect(bx, y, bodyW, h, props.Selected ? UiColors.ShardActiveBg : UiColors.ShardBodyBg);

            if (!props.Selected && props.IsWarning)
            {
                canvas.DrawRect(bx, y, 2.5f, h, UiColors.Warning);
            }

            Color labelCol = props.Selected
                ? UiColors.ShardActiveText
                : (props.IsMuted
                    ? UiColors.TextMuted
                    : (props.IsWarning ? UiColors.Warning : UiColors.TextSecondary));

            bool hasRightTag = !string.IsNullOrWhiteSpace(props.RightTag);
            float rightReserve = hasRightTag
                ? (canvas.MeasureTextWidth(props.RightTag, 0.23f, Font.ChaletLondon) + 14f)
                : UiSpace.Md;
            float labelX = bx + UiSpace.Md;
            float maxLabelW = Math.Max(40f, (bx + bodyW) - labelX - rightReserve);
            float labelScale = props.Selected ? UiType.BodyActive : UiType.Body;
            string fittedLabel = canvas.FitTextWithEllipsis(label ?? string.Empty, maxLabelW, labelScale, Font.ChaletLondon);
            canvas.DrawTextCenteredY(
                fittedLabel,
                labelX,
                y,
                h,
                labelScale,
                labelCol,
                Alignment.Left,
                Font.ChaletLondon);

            if (hasRightTag)
            {
                canvas.DrawTextCenteredY(
                    props.RightTag,
                    bx + bodyW - 8f,
                    y,
                    h,
                    0.23f,
                    props.Selected ? props.AccentColor : UiColors.TextMuted,
                    Alignment.Right,
                    Font.ChaletLondon);
            }
        }

        public static void ProgressBar(
            EvoVUiCanvas canvas,
            float x,
            float y,
            float w,
            float h,
            float normalizedValue,
            UiVariant variant = UiVariant.Accent,
            Color? fillColor = null,
            Color? trackColor = null)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return;
            }

            float clamped = UiMotion.Clamp01(normalizedValue);
            Color fill = fillColor ?? UiStyleResolver.Resolve(variant).Background;
            canvas.DrawRect(x, y, w, h, trackColor ?? UiColors.BgSolid);
            if (clamped > 0.001f)
            {
                canvas.DrawRect(x, y, w * clamped, h, fill);
            }
        }

        public static void StatBox(
            EvoVUiCanvas canvas,
            float x,
            float y,
            float w,
            float h,
            string label,
            string value,
            Color? labelColor = null,
            Color? valueColor = null,
            Color? borderColor = null)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return;
            }

            canvas.DrawRect(x, y, w, h, UiColors.Surface);
            canvas.DrawOutline(x, y, w, h, 1f, borderColor ?? UiColors.OutlineVariant);
            canvas.DrawText(label ?? string.Empty, x + 10f, y + 7f, 0.17f, labelColor ?? UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            canvas.DrawText(value ?? string.Empty, x + 10f, y + 23f, UiType.Subhead, valueColor ?? UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
        }

        public static void Backdrop(EvoVUiCanvas canvas, float screenW)
        {
            if (canvas == null || screenW <= 0f)
            {
                return;
            }

            canvas.DrawRect(0f, 0f, screenW, 1080f, UiColors.Backdrop);
        }

        public static void ChevronLeft(EvoVUiCanvas canvas, float x, float y, Color color)
        {
            if (canvas == null)
            {
                return;
            }

            canvas.DrawRect(x + 5f, y + 0f, 2f, 2f, color);
            canvas.DrawRect(x + 3f, y + 2f, 2f, 2f, color);
            canvas.DrawRect(x + 1f, y + 4f, 2f, 3f, color);
            canvas.DrawRect(x + 3f, y + 7f, 2f, 2f, color);
            canvas.DrawRect(x + 5f, y + 9f, 2f, 2f, color);
        }

        public static bool BackButton(
            EvoVUiCanvas canvas,
            float x,
            float y,
            float h,
            out float totalWidth,
            bool allowClick = true,
            string label = "Kembali")
        {
            totalWidth = 0f;
            if (canvas == null || h <= 0f)
            {
                return false;
            }

            string safeLabel = string.IsNullOrWhiteSpace(label) ? "Kembali" : label;
            const float keyW = 34f;
            const float keyH = 20f;
            const float gap = 8f;
            float labelW = canvas.MeasureTextWidth(safeLabel, UiType.Small, Font.ChaletLondon);
            totalWidth = 4f + keyW + gap + labelW + 10f;
            bool hovered = canvas.Hit(x, y, totalWidth, h);

            float keyX = x + 4f;
            float keyY = y + (h - keyH) * 0.5f;
            Color keyBg = hovered ? UiColors.AccentSoft : UiColors.BadgeBg;
            Color keyBorder = hovered ? UiColors.Accent : UiColors.OutlineVariant;
            Color keyFg = hovered ? UiColors.Accent : UiColors.TextMuted;
            Color labelFg = hovered ? UiColors.Text : UiColors.TextSecondary;

            canvas.DrawRect(keyX, keyY, keyW, keyH, keyBg);
            canvas.DrawOutline(keyX, keyY, keyW, keyH, 1f, keyBorder);
            canvas.DrawTextCenteredY("ESC", keyX + keyW * 0.5f, keyY, keyH, 0.16f, keyFg, Alignment.Center, Font.ChaletLondon);
            canvas.DrawTextCenteredY(safeLabel, keyX + keyW + gap, y, h, UiType.Small, labelFg, Alignment.Left, Font.ChaletLondon);
            return allowClick && hovered && canvas.LeftJustPressed;
        }

        public static bool TabButton(
            EvoVUiCanvas canvas,
            float x,
            float y,
            float w,
            float h,
            string label,
            bool active,
            float textScale = UiType.Subhead)
        {
            if (canvas == null || w <= 0f || h <= 0f)
            {
                return false;
            }

            bool hovered = canvas.Hit(x, y, w, h);
            Color bg = active
                ? UiColors.Accent
                : (hovered ? UiColors.SlotHover : UiColors.Surface);
            Color fg = active ? UiColors.OnAccent : UiColors.Text;
            Color border = active
                ? UiColors.Accent
                : (hovered ? UiColors.Outline : UiColors.OutlineVariant);

            canvas.DrawRect(x, y, w, h, bg);
            canvas.DrawOutline(x, y, w, h, 1f, border);
            canvas.DrawTextCenteredY(
                label ?? string.Empty,
                x + w * 0.5f,
                y,
                h,
                textScale,
                fg,
                Alignment.Center,
                Font.ChaletLondon);
            return hovered && canvas.LeftJustPressed;
        }

        public static void Toast(
            EvoVUiCanvas canvas,
            float centerX,
            float y,
            float maxWidth,
            string text,
            Color textColor,
            Color? borderColor = null,
            float textScale = UiType.BodyActive)
        {
            if (canvas == null || string.IsNullOrEmpty(text) || maxWidth <= 0f)
            {
                return;
            }

            const float toastH = 34f;
            string fitted = canvas.FitTextWithEllipsis(text, Math.Max(40f, maxWidth - 36f), textScale, Font.ChaletLondon);
            float textW = canvas.MeasureTextWidth(fitted, textScale, Font.ChaletLondon);
            float pillW = Math.Min(maxWidth, Math.Max(220f, textW + 36f));
            float pillX = centerX - pillW * 0.5f;

            canvas.DrawRect(pillX, y, pillW, toastH, UiColors.BgSolid);
            canvas.DrawOutline(pillX, y, pillW, toastH, 1f, borderColor ?? UiColors.OutlineVariant);
            canvas.DrawTextCenteredY(
                fitted,
                pillX + pillW * 0.5f,
                y,
                toastH,
                textScale,
                textColor,
                Alignment.Center,
                Font.ChaletLondon);
        }

        public static void Scrollbar(
            EvoVUiCanvas canvas,
            float x,
            float y,
            float h,
            int scrollRow,
            int maxScroll,
            int visibleRows,
            int totalRows)
        {
            if (canvas == null || maxScroll <= 0 || h <= 0f || totalRows <= 0)
            {
                return;
            }

            canvas.DrawRect(x, y, 4f, h, UiColors.BgSolid);
            float thumbH = Math.Max(36f, h * (visibleRows / (float)totalRows));
            float thumbY = y + (h - thumbH) * (scrollRow / (float)maxScroll);
            canvas.DrawRect(x, thumbY, 4f, thumbH, UiColors.Accent);
        }
    }
}
