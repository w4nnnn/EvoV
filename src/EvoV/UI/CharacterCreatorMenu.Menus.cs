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
        private void RebuildRootItems(bool includeNewCharacterItems)
        {
            RootMenu.Clear();

            if (includeNewCharacterItems)
            {
                RootMenu.Add(_nameItem);
                RootMenu.Add(_spawnItem);
            }

            RootMenu.Add(_genderItem);
            RootMenu.Add(_presetItem);
            RootMenu.Add(_heritageSubmenuItem);
            RootMenu.Add(_morphSubmenuItem);
            RootMenu.Add(_hairOverlaysSubmenuItem);
            RootMenu.Add(_clothingSubmenuItem);
            RootMenu.Add(_cameraZoomItem);
            RootMenu.Add(_rotateLeftItem);
            RootMenu.Add(_rotateRightItem);
            RootMenu.Add(_confirmItem);
        }

        private void BuildHeritageMenu()
        {
            _shapeFirstItem = CreateCyclicIntItem("Mother / Shape 1", "Primary head shape parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.ShapeFirstId = v;
                ApplyWorkingAppearanceToPed();
            });
            _shapeSecondItem = CreateCyclicIntItem("Father / Shape 2", "Secondary head shape parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.ShapeSecondId = v;
                ApplyWorkingAppearanceToPed();
            });
            _skinFirstItem = CreateCyclicIntItem("Skin Tone 1", "Primary skin tone parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.SkinFirstId = v;
                ApplyWorkingAppearanceToPed();
            });
            _skinSecondItem = CreateCyclicIntItem("Skin Tone 2", "Secondary skin tone parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.SkinSecondId = v;
                ApplyWorkingAppearanceToPed();
            });

            _shapeMixItem = new NativeDynamicItem<PercentStep>("Shape Mix", "Blend between Shape 1 (0.00) and Shape 2 (1.00).", new PercentStep(10, 20));
            _shapeMixItem.ItemChanged += (_, e) =>
            {
                PercentStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _workingAppearance.HeadBlend.ShapeMix = next.Value;
                ApplyWorkingAppearanceToPed();
            };

            _skinMixItem = new NativeDynamicItem<PercentStep>("Skin Mix", "Blend between Skin 1 (0.00) and Skin 2 (1.00).", new PercentStep(10, 20));
            _skinMixItem.ItemChanged += (_, e) =>
            {
                PercentStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _workingAppearance.HeadBlend.SkinMix = next.Value;
                ApplyWorkingAppearanceToPed();
            };

            _heritageMenu.Add(_shapeFirstItem);
            _heritageMenu.Add(_shapeSecondItem);
            _heritageMenu.Add(_skinFirstItem);
            _heritageMenu.Add(_skinSecondItem);
            _heritageMenu.Add(_shapeMixItem);
            _heritageMenu.Add(_skinMixItem);
        }

        private void BuildMorphMenu()
        {
            for (int i = 0; i < CharacterAppearance.MicroMorphCount; i++)
            {
                int morphIndex = i;
                string label = i < MicroMorphNames.Length ? MicroMorphNames[i] : $"Morph {i}";
                var item = new NativeDynamicItem<MorphStep>(label, $"Adjust {label} (-1.0 to +1.0).", new MorphStep(0));
                item.ItemChanged += (_, e) =>
                {
                    MorphStep next = e.Object.Step(e.Direction);
                    e.Object = next;
                    _workingAppearance.MicroMorphs[morphIndex] = next.Value;
                    ApplyWorkingAppearanceToPed();
                };

                _morphItems[i] = item;
                _morphMenu.Add(item);
            }
        }

        private void BuildHairOverlaysMenu()
        {
            _hairDrawableItem = CreateCyclicIntItem("Hair Style", "Select hair drawable index.", 0, () => _maxHairDrawables, v =>
            {
                _workingAppearance.HairDrawable = v;
                _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].DrawableId = v;

                Ped ped = Game.Player?.Character;
                int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
                _maxHairTextures = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, AppearanceDataValidator.HairComponentSlot, v));
                if (_workingAppearance.HairTexture >= _maxHairTextures)
                {
                    _workingAppearance.HairTexture = 0;
                    _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = 0;
                }

                _hairTextureItem.SelectedItem = _workingAppearance.HairTexture;
                ApplyWorkingAppearanceToPed();
            });

            _hairTextureItem = CreateCyclicIntItem("Hair Texture", "Select hair texture variation.", 0, () => _maxHairTextures, v =>
            {
                _workingAppearance.HairTexture = v;
                _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = v;
                ApplyWorkingAppearanceToPed();
            });

            _hairColorItem = CreateCyclicIntItem("Hair Color", "Primary hair tint index.", 0, () => _maxHairTints, v =>
            {
                _workingAppearance.HairColor = v;
                ApplyWorkingAppearanceToPed();
            });

            _hairHighlightItem = CreateCyclicIntItem("Hair Highlight", "Secondary hair highlight tint index.", 0, () => _maxHairTints, v =>
            {
                _workingAppearance.HairHighlightColor = v;
                ApplyWorkingAppearanceToPed();
            });

            _eyeColorItem = CreateCyclicIntItem("Eye Color", "Eye iris preset (0..31).", 0, () => AppearanceDataValidator.MaxEyeColorIndex + 1, v =>
            {
                _workingAppearance.EyeColor = v;
                ApplyWorkingAppearanceToPed();
            });

            _overlaySlotItem = new NativeListItem<OverlaySlotInfo>("Overlay Slot", "Choose which of the 13 head overlay layers to edit.", OverlaySlots);
            _overlaySlotItem.ItemChanged += (_, _) =>
            {
                if (!_suppressEvents)
                {
                    SyncActiveOverlayControls();
                }
            };

            _overlayStyleItem = new NativeDynamicItem<OverlayStyleOption>("Overlay Style", "Select overlay variation or Off.", OverlayStyleOption.Disabled);
            _overlayStyleItem.ItemChanged += (_, e) =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                int maxStyles = Math.Max(0, _maxActiveOverlayStyles);
                OverlayStyleOption next = e.Object.Step(e.Direction, maxStyles);
                e.Object = next;

                HeadOverlayEntry entry = _workingAppearance.Overlays[slot.SlotIndex];
                entry.Index = next.Index;
                entry.ColorType = next.Index == AppearanceDataValidator.DisabledOverlayIndex ? 0 : slot.DefaultColorType;
                if (next.Index != AppearanceDataValidator.DisabledOverlayIndex && entry.Opacity <= 0.01f)
                {
                    entry.Opacity = 0.85f;
                    _overlayOpacityItem.SelectedItem = PercentStep.FromFloat(entry.Opacity, 10);
                }

                ApplyWorkingAppearanceToPed();
            };

            _overlayOpacityItem = new NativeDynamicItem<PercentStep>("Overlay Opacity", "Opacity for the selected overlay (0.0 to 1.0).", new PercentStep(10, 10));
            _overlayOpacityItem.ItemChanged += (_, e) =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                PercentStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _workingAppearance.Overlays[slot.SlotIndex].Opacity = next.Value;
                ApplyWorkingAppearanceToPed();
            };

            _overlayColorItem = CreateCyclicIntItem("Overlay Primary Tint", "Primary tint for hair/makeup overlays.", 0, GetActiveOverlayMaxTints, v =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                HeadOverlayEntry entry = _workingAppearance.Overlays[slot.SlotIndex];
                entry.ColorType = slot.DefaultColorType;
                entry.ColorId = v;
                ApplyWorkingAppearanceToPed();
            });

            _overlaySecondColorItem = CreateCyclicIntItem("Overlay Secondary Tint", "Secondary tint for supported overlays.", 0, GetActiveOverlayMaxTints, v =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                HeadOverlayEntry entry = _workingAppearance.Overlays[slot.SlotIndex];
                entry.ColorType = slot.DefaultColorType;
                entry.SecondColorId = v;
                ApplyWorkingAppearanceToPed();
            });

            _hairOverlaysMenu.Add(_hairDrawableItem);
            _hairOverlaysMenu.Add(_hairTextureItem);
            _hairOverlaysMenu.Add(_hairColorItem);
            _hairOverlaysMenu.Add(_hairHighlightItem);
            _hairOverlaysMenu.Add(_eyeColorItem);
            _hairOverlaysMenu.Add(_overlaySlotItem);
            _hairOverlaysMenu.Add(_overlayStyleItem);
            _hairOverlaysMenu.Add(_overlayOpacityItem);
            _hairOverlaysMenu.Add(_overlayColorItem);
            _hairOverlaysMenu.Add(_overlaySecondColorItem);
        }

        private void BuildClothingMenu()
        {
            for (int i = 0; i < ClothingSlots.Length; i++)
            {
                ClothingSlotInfo slot = ClothingSlots[i];
                var texItem = CreateCyclicIntItem(
                    slot.Label + " Texture",
                    $"Texture variation for {slot.Label}.",
                    0,
                    () => _clothingControls.TryGetValue(slot.ComponentId, out var state) ? Math.Max(1, state.MaxTextures) : 1,
                    v =>
                    {
                        _workingAppearance.Components[slot.ComponentId].TextureId = v;
                        ApplyWorkingAppearanceToPed();
                    });

                var drawItem = CreateCyclicIntItem(
                    slot.Label + " Drawable",
                    $"Drawable variation for {slot.Label}.",
                    0,
                    () => _clothingControls.TryGetValue(slot.ComponentId, out var state) ? Math.Max(1, state.MaxDrawables) : 1,
                    v =>
                    {
                        ComponentVariationEntry entry = _workingAppearance.Components[slot.ComponentId];
                        entry.DrawableId = v;

                        Ped ped = Game.Player?.Character;
                        int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
                        int maxTex = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, slot.ComponentId, v));

                        if (entry.TextureId >= maxTex)
                        {
                            entry.TextureId = 0;
                        }

                        var current = _clothingControls[slot.ComponentId];
                        _clothingControls[slot.ComponentId] = (current.Drawable, current.Texture, current.MaxDrawables, maxTex);
                        texItem.SelectedItem = entry.TextureId;
                        ApplyWorkingAppearanceToPed();
                    });

                _clothingControls[slot.ComponentId] = (drawItem, texItem, 1, 1);
                _clothingMenu.Add(drawItem);
                _clothingMenu.Add(texItem);
            }

            for (int i = 0; i < PropSlots.Length; i++)
            {
                PropSlotInfo slot = PropSlots[i];
                var texItem = CreateCyclicIntItem(
                    slot.Label + " Texture",
                    $"Texture variation for {slot.Label}.",
                    0,
                    () => _propControls.TryGetValue(slot.PropId, out var state) ? Math.Max(1, state.MaxTextures) : 1,
                    v =>
                    {
                        _workingAppearance.Props[slot.PropId].TextureId = v;
                        ApplyWorkingAppearanceToPed();
                    });

                var drawItem = new NativeDynamicItem<PropDrawableOption>(
                    slot.Label + " Drawable",
                    $"Select {slot.Label} drawable or None.",
                    PropDrawableOption.None);

                drawItem.ItemChanged += (_, e) =>
                {
                    int maxDraw = _propControls.TryGetValue(slot.PropId, out var state) ? Math.Max(0, state.MaxDrawables) : 0;
                    PropDrawableOption next = e.Object.Step(e.Direction, maxDraw);
                    e.Object = next;

                    PropEntry prop = _workingAppearance.Props[slot.PropId];
                    prop.DrawableId = next.DrawableId;

                    int maxTex = 1;
                    if (next.DrawableId >= 0)
                    {
                        Ped ped = Game.Player?.Character;
                        int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
                        maxTex = Math.Max(1, EvoVNatives.GetNumPropTextureVariations(pedHandle, slot.PropId, next.DrawableId));
                    }

                    if (prop.DrawableId < 0 || prop.TextureId >= maxTex)
                    {
                        prop.TextureId = 0;
                    }

                    var current = _propControls[slot.PropId];
                    _propControls[slot.PropId] = (current.Drawable, current.Texture, current.MaxDrawables, maxTex);
                    texItem.SelectedItem = prop.TextureId;
                    ApplyWorkingAppearanceToPed();
                };

                _propControls[slot.PropId] = (drawItem, texItem, 0, 1);
                _clothingMenu.Add(drawItem);
                _clothingMenu.Add(texItem);
            }
        }

        private static NativeDynamicItem<int> CreateCyclicIntItem(
            string title,
            string description,
            int initialValue,
            Func<int> getCount,
            Action<int> onChanged)
        {
            var item = new NativeDynamicItem<int>(title, description, initialValue);
            item.ItemChanged += (_, e) =>
            {
                int count = Math.Max(1, getCount());
                int delta = e.Direction == Direction.Left ? -1 : 1;
                int next = ((e.Object % count) + count + delta) % count;
                e.Object = next;
                onChanged(next);
            };
            return item;
        }
    }
}
