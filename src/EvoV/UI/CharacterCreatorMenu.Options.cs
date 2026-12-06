using System;
using System.Collections.Generic;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using GTA;
using GTA.UI;
using LemonUI;
using LemonUI.Menus;
using Direction = LemonUI.Menus.Direction;

namespace EvoV.UI
{
    public sealed partial class CharacterCreatorMenu
    {
        private sealed class SpawnPresetOption
        {
            public SpawnPresetOption(SpawnPointPreset preset)
            {
                Preset = preset;
            }

            public SpawnPointPreset Preset { get; }

            public override string ToString() => Preset.Name;
        }

        private sealed class PresetOption
        {
            public PresetOption(CreatorPreset preset)
            {
                Preset = preset;
            }

            public CreatorPreset Preset { get; }

            public override string ToString() => Preset.Name;
        }

        private readonly struct CameraFocusOption
        {
            public CameraFocusOption(CreatorCameraFocus focus)
            {
                Focus = focus;
            }

            public CreatorCameraFocus Focus { get; }

            public override string ToString() => Focus == CreatorCameraFocus.Face ? "Face" : "Full Body";
        }

        private readonly struct OverlaySlotInfo
        {
            public OverlaySlotInfo(int slotIndex, string name, int defaultColorType)
            {
                SlotIndex = slotIndex;
                Name = name;
                DefaultColorType = defaultColorType;
            }

            public int SlotIndex { get; }

            public string Name { get; }

            public int DefaultColorType { get; }

            public override string ToString() => $"{SlotIndex}: {Name}";
        }

        private readonly struct ClothingSlotInfo
        {
            public ClothingSlotInfo(int componentId, string label)
            {
                ComponentId = componentId;
                Label = label;
            }

            public int ComponentId { get; }

            public string Label { get; }
        }

        private readonly struct PropSlotInfo
        {
            public PropSlotInfo(int propId, string label)
            {
                PropId = propId;
                Label = label;
            }

            public int PropId { get; }

            public string Label { get; }
        }

        private readonly struct PercentStep
        {
            public PercentStep(int stepIndex, int maxSteps)
            {
                MaxSteps = Math.Max(1, maxSteps);
                StepIndex = stepIndex < 0 ? 0 : (stepIndex > MaxSteps ? MaxSteps : stepIndex);
            }

            public int StepIndex { get; }

            public int MaxSteps { get; }

            public float Value => StepIndex / (float)MaxSteps;

            public PercentStep Step(Direction direction)
            {
                int delta = direction == Direction.Left ? -1 : 1;
                return new PercentStep(StepIndex + delta, MaxSteps);
            }

            public static PercentStep FromFloat(float value, int maxSteps)
            {
                float clamped = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, Math.Min(1f, value));
                int index = (int)Math.Round(clamped * maxSteps, MidpointRounding.AwayFromZero);
                return new PercentStep(index, maxSteps);
            }

            public override string ToString()
            {
                return MaxSteps >= 20
                    ? Value.ToString("0.00", CultureInfo.InvariantCulture)
                    : Value.ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        private readonly struct MorphStep
        {
            private const int MaxAbsSteps = 10;

            public MorphStep(int stepIndex)
            {
                StepIndex = stepIndex < -MaxAbsSteps ? -MaxAbsSteps : (stepIndex > MaxAbsSteps ? MaxAbsSteps : stepIndex);
            }

            public int StepIndex { get; }

            public float Value => StepIndex / 10.0f;

            public MorphStep Step(Direction direction)
            {
                int delta = direction == Direction.Left ? -1 : 1;
                return new MorphStep(StepIndex + delta);
            }

            public static MorphStep FromFloat(float value)
            {
                float clamped = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(-1f, Math.Min(1f, value));
                int index = (int)Math.Round(clamped * MaxAbsSteps, MidpointRounding.AwayFromZero);
                return new MorphStep(index);
            }

            public override string ToString()
            {
                return StepIndex > 0
                    ? "+" + Value.ToString("0.0", CultureInfo.InvariantCulture)
                    : Value.ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        private readonly struct OverlayStyleOption
        {
            public static readonly OverlayStyleOption Disabled = new OverlayStyleOption(AppearanceDataValidator.DisabledOverlayIndex);

            public OverlayStyleOption(int index)
            {
                Index = index;
            }

            public int Index { get; }

            public OverlayStyleOption Step(Direction direction, int maxStyles)
            {
                if (maxStyles <= 0)
                {
                    return Disabled;
                }

                // Ring order: Disabled (255) <-> 0 .. maxStyles - 1
                int currentSlot = Index == AppearanceDataValidator.DisabledOverlayIndex ? -1 : Math.Min(Index, maxStyles - 1);
                int totalSlots = maxStyles + 1;
                int normalized = currentSlot + 1;
                int delta = direction == Direction.Left ? -1 : 1;
                int nextNormalized = ((normalized + delta) % totalSlots + totalSlots) % totalSlots;
                int nextIndex = nextNormalized == 0 ? AppearanceDataValidator.DisabledOverlayIndex : nextNormalized - 1;
                return new OverlayStyleOption(nextIndex);
            }

            public override string ToString()
            {
                return Index == AppearanceDataValidator.DisabledOverlayIndex
                    ? "Off"
                    : Index.ToString(CultureInfo.InvariantCulture);
            }
        }

        private readonly struct PropDrawableOption
        {
            public static readonly PropDrawableOption None = new PropDrawableOption(-1);

            public PropDrawableOption(int drawableId)
            {
                DrawableId = drawableId;
            }

            public int DrawableId { get; }

            public PropDrawableOption Step(Direction direction, int maxDrawables)
            {
                if (maxDrawables <= 0)
                {
                    return None;
                }

                int current = DrawableId < 0 ? -1 : Math.Min(DrawableId, maxDrawables - 1);
                int total = maxDrawables + 1;
                int normalized = current + 1;
                int delta = direction == Direction.Left ? -1 : 1;
                int nextNormalized = ((normalized + delta) % total + total) % total;
                return new PropDrawableOption(nextNormalized - 1);
            }

            public override string ToString()
            {
                return DrawableId < 0 ? "None" : DrawableId.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
