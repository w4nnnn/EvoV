using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace EvoV.Overlay
{
    public readonly struct OverlayStudioOutfitDto
    {
        public readonly int Id;
        public readonly string Label;
        public readonly bool IsProp;
        public readonly int Drawable;
        public readonly int MaxDrawables;
        public readonly int Texture;
        public readonly int MaxTextures;

        public OverlayStudioOutfitDto(
            int id,
            string label,
            bool isProp,
            int drawable,
            int maxDrawables,
            int texture,
            int maxTextures)
        {
            Id = id;
            Label = label ?? string.Empty;
            IsProp = isProp;
            Drawable = drawable;
            MaxDrawables = maxDrawables;
            Texture = texture;
            MaxTextures = maxTextures;
        }
    }

    public sealed class OverlayStudioStateDto
    {
        public bool IsEditMode { get; set; }
        public bool IsUndressPreview { get; set; }
        public int ActiveTab { get; set; }
        public bool IsFaceCamera { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsFemale { get; set; }
        public int SpawnIndex { get; set; }
        public int SpawnCount { get; set; }
        public string SpawnLabel { get; set; } = string.Empty;
        public int PresetIndex { get; set; }
        public int PresetCount { get; set; }
        public string PresetLabel { get; set; } = string.Empty;

        public int ShapeFirst { get; set; }
        public int ShapeSecond { get; set; }
        public int SkinFirst { get; set; }
        public int SkinSecond { get; set; }
        public float ShapeMix { get; set; }
        public float SkinMix { get; set; }
        public int MaxParentId { get; set; }

        public float[] Morphs { get; set; } = Array.Empty<float>();

        public int HairDrawable { get; set; }
        public int MaxHairDrawables { get; set; }
        public int HairTexture { get; set; }
        public int MaxHairTextures { get; set; }
        public int HairColor { get; set; }
        public int HairHighlightColor { get; set; }
        public int EyeColor { get; set; }
        public int MaxEyeColor { get; set; }
        public IReadOnlyList<string> HairPalette { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> MakeupPalette { get; set; } = Array.Empty<string>();

        public int OverlaySlotIndex { get; set; }
        public int OverlayColorType { get; set; }
        public int OverlayStyleIndex { get; set; } // -1 = Mati
        public int OverlayMaxStyles { get; set; }
        public float OverlayOpacity { get; set; }
        public int OverlayColor { get; set; }

        public IReadOnlyList<OverlayStudioOutfitDto> Outfit { get; set; } = Array.Empty<OverlayStudioOutfitDto>();
    }

    public static class OverlayStudioSnapshot
    {
        public static string ClosedJson()
        {
            return "{\"type\":\"studio_state\",\"visible\":false}";
        }

        public static string FormatHexColor(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:x2}{1:x2}{2:x2}", color.R, color.G, color.B);
        }

        public static string BuildStateJson(OverlayStudioStateDto state)
        {
            OverlayStudioStateDto s = state ?? new OverlayStudioStateDto();
            var sb = new StringBuilder(4096);
            sb.Append("{\"type\":\"studio_state\",\"visible\":true");
            sb.Append(",\"isEditMode\":").Append(s.IsEditMode ? "true" : "false");
            sb.Append(",\"isUndressPreview\":").Append(s.IsUndressPreview ? "true" : "false");
            sb.Append(",\"activeTab\":").Append(s.ActiveTab.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"cameraFocus\":\"").Append(s.IsFaceCamera ? "face" : "full").Append('"');
            sb.Append(",\"name\":");
            AppendJsonString(sb, s.Name);
            sb.Append(",\"isFemale\":").Append(s.IsFemale ? "true" : "false");
            sb.Append(",\"spawnIndex\":").Append(s.SpawnIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"spawnCount\":").Append(s.SpawnCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"spawnLabel\":");
            AppendJsonString(sb, s.SpawnLabel);
            sb.Append(",\"presetIndex\":").Append(s.PresetIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"presetCount\":").Append(s.PresetCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"presetLabel\":");
            AppendJsonString(sb, s.PresetLabel);

            sb.Append(",\"heritage\":{");
            sb.Append("\"shapeFirst\":").Append(s.ShapeFirst.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"shapeSecond\":").Append(s.ShapeSecond.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"skinFirst\":").Append(s.SkinFirst.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"skinSecond\":").Append(s.SkinSecond.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"shapeMix\":").Append(s.ShapeMix.ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(",\"skinMix\":").Append(s.SkinMix.ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(",\"maxParentId\":").Append(s.MaxParentId.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');

            sb.Append(",\"morphs\":[");
            float[] morphs = s.Morphs ?? Array.Empty<float>();
            for (int i = 0; i < morphs.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(morphs[i].ToString("0.###", CultureInfo.InvariantCulture));
            }
            sb.Append(']');

            sb.Append(",\"hair\":{");
            sb.Append("\"drawable\":").Append(s.HairDrawable.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"maxDrawables\":").Append(s.MaxHairDrawables.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"texture\":").Append(s.HairTexture.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"maxTextures\":").Append(s.MaxHairTextures.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"color\":").Append(s.HairColor.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"highlightColor\":").Append(s.HairHighlightColor.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"eyeColor\":").Append(s.EyeColor.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"maxEyeColor\":").Append(s.MaxEyeColor.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"hairPalette\":");
            AppendStringArray(sb, s.HairPalette);
            sb.Append(",\"makeupPalette\":");
            AppendStringArray(sb, s.MakeupPalette);
            sb.Append('}');

            sb.Append(",\"overlay\":{");
            sb.Append("\"slotIndex\":").Append(s.OverlaySlotIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"colorType\":").Append(s.OverlayColorType.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"styleIndex\":").Append(s.OverlayStyleIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"maxStyles\":").Append(s.OverlayMaxStyles.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"opacity\":").Append(s.OverlayOpacity.ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(",\"color\":").Append(s.OverlayColor.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');

            sb.Append(",\"outfit\":[");
            IReadOnlyList<OverlayStudioOutfitDto> outfit = s.Outfit ?? Array.Empty<OverlayStudioOutfitDto>();
            for (int i = 0; i < outfit.Count; i++)
            {
                if (i > 0) sb.Append(',');
                OverlayStudioOutfitDto o = outfit[i];
                sb.Append("{\"id\":").Append(o.Id.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"label\":");
                AppendJsonString(sb, o.Label);
                sb.Append(",\"isProp\":").Append(o.IsProp ? "true" : "false");
                sb.Append(",\"drawable\":").Append(o.Drawable.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"maxDrawables\":").Append(o.MaxDrawables.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"texture\":").Append(o.Texture.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"maxTextures\":").Append(o.MaxTextures.ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendStringArray(StringBuilder sb, IReadOnlyList<string> items)
        {
            sb.Append('[');
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    AppendJsonString(sb, items[i]);
                }
            }
            sb.Append(']');
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    if (c == '"' || c == '\\')
                    {
                        sb.Append('\\').Append(c);
                    }
                    else if (c == '\n')
                    {
                        sb.Append("\\n");
                    }
                    else if (c == '\r')
                    {
                        sb.Append("\\r");
                    }
                    else if (c >= 32)
                    {
                        sb.Append(c);
                    }
                }
            }
            sb.Append('"');
        }
    }
}
