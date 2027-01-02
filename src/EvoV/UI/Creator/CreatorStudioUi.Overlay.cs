using System;
using System.Collections.Generic;
using EvoV.Character;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;

namespace EvoV.UI
{
    internal sealed partial class CreatorStudioUi
    {
        private static readonly string[] OutfitIndonesianLabels =
        {
            "Atasan / Jaket",
            "Masker",
            "Kaus Dalam",
            "Lengan / Badan",
            "Celana",
            "Sepatu",
            "Aksesoris",
            "Topi",
            "Kacamata"
        };

        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private string[] _hairPaletteHex = Array.Empty<string>();
        private string[] _makeupPaletteHex = Array.Empty<string>();

        private void RebuildPaletteHexCache()
        {
            _hairPaletteHex = new string[_hairPalette.Length];
            for (int i = 0; i < _hairPalette.Length; i++)
            {
                _hairPaletteHex[i] = OverlayStudioSnapshot.FormatHexColor(_hairPalette[i]);
            }

            _makeupPaletteHex = new string[_makeupPalette.Length];
            for (int i = 0; i < _makeupPalette.Length; i++)
            {
                _makeupPaletteHex[i] = OverlayStudioSnapshot.FormatHexColor(_makeupPalette[i]);
            }
        }

        private void NotifyOverlayClosed()
        {
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_host.OverlayBridge, OverlayStudioSnapshot.ClosedJson());
        }

        private bool TryUpdateReactOverlay()
        {
            OverlayBridgeServer bridge = _host.OverlayBridge;
            if (bridge == null || !bridge.HasConnectedClients)
            {
                NotifyOverlayClosed();
                return false;
            }

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (!_ui.LeftPressed)
            {
                _isGridDragging = false;
                _isOrbitDragging = false;
            }

            if (EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendLb))
            {
                _camera.RotateYaw(-2.0f);
            }
            else if (EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendRb))
            {
                _camera.RotateYaw(2.0f);
            }

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            ComputeCameraBarBounds(screenW, out float camBarX, out float camBarY, out float camBarW, out float camBarH);
            HandleBackgroundOrbitDrag(camBarX, camBarY, camBarW, camBarH);

            _overlaySession.ApplyGameState(true);
            long nowMs = Game.GameTime;
            if (DrainOverlayCommands(bridge))
            {
                return true;
            }

            int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
            int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
            bool lbtn = _ui.LeftPressed;
            bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
            int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

            _overlaySession.SyncState(bridge, nowMs, BuildOverlayStateJson);
            _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
            return true;
        }

        private string BuildOverlayStateJson()
        {
            if (_hairPaletteHex.Length != _hairPalette.Length || _makeupPaletteHex.Length != _makeupPalette.Length)
            {
                RebuildPaletteHexCache();
            }

            CharacterAppearance app = _host.WorkingAppearance;
            int slotPos = EvoVMath.ClampInt(_host.SelectedOverlaySlotIndex, 0, OverlayInfos.Length - 1);
            var slotInfo = OverlayInfos[slotPos];
            HeadOverlayEntry ov = app.Overlays[slotInfo.Slot];

            var outfit = new List<OverlayStudioOutfitDto>(OutfitSlots.Length);
            for (int i = 0; i < OutfitSlots.Length; i++)
            {
                var s = OutfitSlots[i];
                string label = i < OutfitIndonesianLabels.Length ? OutfitIndonesianLabels[i] : s.Label;
                if (s.IsProp)
                {
                    PropEntry prop = app.Props[s.Id];
                    outfit.Add(new OverlayStudioOutfitDto(
                        s.Id,
                        label,
                        true,
                        prop.DrawableId,
                        _host.GetPropMaxDrawables(s.Id),
                        prop.TextureId,
                        _host.GetPropMaxTextures(s.Id)));
                }
                else
                {
                    ComponentVariationEntry comp = app.Components[s.Id];
                    outfit.Add(new OverlayStudioOutfitDto(
                        s.Id,
                        label,
                        false,
                        comp.DrawableId,
                        _host.GetClothingMaxDrawables(s.Id),
                        comp.TextureId,
                        _host.GetClothingMaxTextures(s.Id)));
                }
            }

            var dto = new OverlayStudioStateDto
            {
                IsEditMode = _host.IsEditMode,
                IsUndressPreview = _host.IsUndressPreviewActive,
                ActiveTab = (int)_activeTab,
                IsFaceCamera = _camera.FocusMode == CreatorCameraFocus.Face,
                Name = _host.WorkingName ?? "Nomad",
                IsFemale = _host.WorkingGender == CharacterGender.Female,
                SpawnIndex = _host.SelectedSpawnIndex,
                SpawnCount = _host.SpawnCount,
                SpawnLabel = _host.GetSpawnLabel(_host.SelectedSpawnIndex),
                PresetIndex = _host.SelectedPresetIndex,
                PresetCount = _host.PresetCount,
                PresetLabel = _host.GetPresetLabel(_host.SelectedPresetIndex),

                ShapeFirst = app.HeadBlend.ShapeFirstId,
                ShapeSecond = app.HeadBlend.ShapeSecondId,
                SkinFirst = app.HeadBlend.SkinFirstId,
                SkinSecond = app.HeadBlend.SkinSecondId,
                ShapeMix = app.HeadBlend.ShapeMix,
                SkinMix = app.HeadBlend.SkinMix,
                MaxParentId = AppearanceDataValidator.MaxHeadBlendId,

                Morphs = app.MicroMorphs,

                HairDrawable = app.HairDrawable,
                MaxHairDrawables = _host.MaxHairDrawables,
                HairTexture = app.HairTexture,
                MaxHairTextures = _host.MaxHairTextures,
                HairColor = app.HairColor,
                HairHighlightColor = app.HairHighlightColor,
                EyeColor = app.EyeColor,
                MaxEyeColor = AppearanceDataValidator.MaxEyeColorIndex,
                HairPalette = _hairPaletteHex,
                MakeupPalette = _makeupPaletteHex,

                OverlaySlotIndex = slotPos,
                OverlayColorType = slotInfo.ColorType,
                OverlayStyleIndex = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? -1 : ov.Index,
                OverlayMaxStyles = _host.MaxActiveOverlayStyles,
                OverlayOpacity = ov.Opacity,
                OverlayColor = ov.ColorId,

                Outfit = outfit
            };

            return OverlayStudioSnapshot.BuildStateJson(dto);
        }

        private bool DrainOverlayCommands(OverlayBridgeServer bridge)
        {
            bool mutated = false;
            while (bridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd) || !InventoryService.TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                switch (action)
                {
                    case "studio_tab":
                        if (InventoryService.TryReadJsonInt(cmd, "tab", out int tab))
                        {
                            SwitchTab((StudioTab)EvoVMath.ClampInt(tab, 0, 4));
                            mutated = true;
                        }
                        break;

                    case "studio_gender":
                        if (OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "female", out bool female))
                        {
                            _host.SetGender(female ? CharacterGender.Female : CharacterGender.Male);
                            mutated = true;
                        }
                        break;

                    case "studio_randomize":
                        _host.RandomizeAppearance();
                        mutated = true;
                        break;

                    case "studio_toggle_undress":
                        _host.ToggleUndressPreview();
                        mutated = true;
                        break;

                    case "studio_prompt_name":
                        _host.PromptCharacterName();
                        mutated = true;
                        break;

                    case "studio_set_name":
                        if (InventoryService.TryReadJsonString(cmd, "name", out string newName))
                        {
                            _host.SetCharacterName(newName);
                            mutated = true;
                        }
                        break;

                    case "studio_spawn":
                        if (InventoryService.TryReadJsonInt(cmd, "delta", out int dSpawn) && _host.SpawnCount > 0)
                        {
                            _host.SelectedSpawnIndex = CreatorStudioMath.WrapIndex(_host.SelectedSpawnIndex + dSpawn, _host.SpawnCount);
                            mutated = true;
                        }
                        break;

                    case "studio_preset":
                        if (InventoryService.TryReadJsonInt(cmd, "delta", out int dPreset) && _host.PresetCount > 0)
                        {
                            _host.SelectPreset(CreatorStudioMath.WrapIndex(_host.SelectedPresetIndex + dPreset, _host.PresetCount));
                            mutated = true;
                        }
                        break;

                    case "studio_heritage_int":
                        if (InventoryService.TryReadJsonString(cmd, "field", out string hField)
                            && InventoryService.TryReadJsonInt(cmd, "value", out int hVal))
                        {
                            int clamped = EvoVMath.ClampInt(hVal, 0, AppearanceDataValidator.MaxHeadBlendId);
                            HeadBlendData blend = _host.WorkingAppearance.HeadBlend;
                            switch (hField)
                            {
                                case "shapeFirst": blend.ShapeFirstId = clamped; break;
                                case "shapeSecond": blend.ShapeSecondId = clamped; break;
                                case "skinFirst": blend.SkinFirstId = clamped; break;
                                case "skinSecond": blend.SkinSecondId = clamped; break;
                            }
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_heritage_mix":
                        if (InventoryService.TryReadJsonString(cmd, "field", out string mixField)
                            && OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float mixVal))
                        {
                            float clamped = mixVal < 0f ? 0f : (mixVal > 1f ? 1f : mixVal);
                            HeadBlendData blend = _host.WorkingAppearance.HeadBlend;
                            if (mixField == "shapeMix") blend.ShapeMix = clamped;
                            else if (mixField == "skinMix") blend.SkinMix = clamped;
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_morph":
                        if (InventoryService.TryReadJsonInt(cmd, "index", out int mIdx)
                            && OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float mVal)
                            && mIdx >= 0 && mIdx < CharacterAppearance.MicroMorphCount)
                        {
                            _host.WorkingAppearance.MicroMorphs[mIdx] = mVal < -1f ? -1f : (mVal > 1f ? 1f : mVal);
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_morph_pair":
                        if (InventoryService.TryReadJsonInt(cmd, "xIndex", out int xIdx)
                            && OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "xValue", out float xVal)
                            && InventoryService.TryReadJsonInt(cmd, "yIndex", out int yIdx)
                            && OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "yValue", out float yVal))
                        {
                            float[] morphs = _host.WorkingAppearance.MicroMorphs;
                            if (xIdx >= 0 && xIdx < morphs.Length) morphs[xIdx] = xVal < -1f ? -1f : (xVal > 1f ? 1f : xVal);
                            if (yIdx >= 0 && yIdx < morphs.Length) morphs[yIdx] = yVal < -1f ? -1f : (yVal > 1f ? 1f : yVal);
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_reset_face":
                    {
                        float[] morphs = _host.WorkingAppearance.MicroMorphs;
                        for (int i = 0; i < morphs.Length; i++) morphs[i] = 0f;
                        _host.ApplyWorkingAppearance();
                        mutated = true;
                        break;
                    }

                    case "studio_hair_drawable":
                        if (InventoryService.TryReadJsonInt(cmd, "value", out int hDraw))
                        {
                            _host.SetHairDrawable(CreatorStudioMath.WrapIndex(hDraw, Math.Max(1, _host.MaxHairDrawables)));
                            mutated = true;
                        }
                        break;

                    case "studio_hair_texture":
                        if (InventoryService.TryReadJsonInt(cmd, "value", out int hTex))
                        {
                            _host.SetHairTexture(CreatorStudioMath.WrapIndex(hTex, Math.Max(1, _host.MaxHairTextures)));
                            mutated = true;
                        }
                        break;

                    case "studio_hair_color":
                        if (InventoryService.TryReadJsonInt(cmd, "value", out int hCol))
                        {
                            _host.WorkingAppearance.HairColor = CreatorStudioMath.WrapIndex(hCol, Math.Max(1, _host.MaxHairTints));
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_hair_highlight":
                        if (InventoryService.TryReadJsonInt(cmd, "value", out int hHl))
                        {
                            _host.WorkingAppearance.HairHighlightColor = CreatorStudioMath.WrapIndex(hHl, Math.Max(1, _host.MaxHairTints));
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_eye_color":
                        if (InventoryService.TryReadJsonInt(cmd, "value", out int eCol))
                        {
                            _host.WorkingAppearance.EyeColor = CreatorStudioMath.WrapIndex(eCol, AppearanceDataValidator.MaxEyeColorIndex + 1);
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_overlay_slot":
                        if (InventoryService.TryReadJsonInt(cmd, "slot", out int oSlot))
                        {
                            _host.SelectedOverlaySlotIndex = CreatorStudioMath.WrapIndex(oSlot, OverlayInfos.Length);
                            mutated = true;
                        }
                        break;

                    case "studio_overlay_style":
                        if (InventoryService.TryReadJsonInt(cmd, "value", out int oStyle))
                        {
                            int slotPos = EvoVMath.ClampInt(_host.SelectedOverlaySlotIndex, 0, OverlayInfos.Length - 1);
                            var slotInfo = OverlayInfos[slotPos];
                            HeadOverlayEntry ov = _host.WorkingAppearance.Overlays[slotInfo.Slot];
                            ov.Index = oStyle < 0
                                ? AppearanceDataValidator.DisabledOverlayIndex
                                : EvoVMath.ClampInt(oStyle, 0, Math.Max(0, _host.MaxActiveOverlayStyles - 1));
                            ov.ColorType = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? 0 : slotInfo.ColorType;
                            if (ov.Index != AppearanceDataValidator.DisabledOverlayIndex && ov.Opacity <= 0.01f)
                            {
                                ov.Opacity = 0.85f;
                            }
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_overlay_opacity":
                        if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "value", out float oOp))
                        {
                            int slotPos = EvoVMath.ClampInt(_host.SelectedOverlaySlotIndex, 0, OverlayInfos.Length - 1);
                            HeadOverlayEntry ov = _host.WorkingAppearance.Overlays[OverlayInfos[slotPos].Slot];
                            ov.Opacity = oOp < 0f ? 0f : (oOp > 1f ? 1f : oOp);
                            _host.ApplyWorkingAppearance();
                            mutated = true;
                        }
                        break;

                    case "studio_overlay_color":
                        if (InventoryService.TryReadJsonInt(cmd, "value", out int oCol))
                        {
                            int slotPos = EvoVMath.ClampInt(_host.SelectedOverlaySlotIndex, 0, OverlayInfos.Length - 1);
                            var slotInfo = OverlayInfos[slotPos];
                            if (slotInfo.ColorType > 0)
                            {
                                int maxTints = slotInfo.ColorType == 2
                                    ? Math.Max(1, _makeupPalette.Length)
                                    : Math.Max(1, _hairPalette.Length);
                                HeadOverlayEntry ov = _host.WorkingAppearance.Overlays[slotInfo.Slot];
                                ov.ColorType = slotInfo.ColorType;
                                ov.ColorId = CreatorStudioMath.WrapIndex(oCol, maxTints);
                                _host.ApplyWorkingAppearance();
                                mutated = true;
                            }
                        }
                        break;

                    case "studio_outfit":
                        if (InventoryService.TryReadJsonInt(cmd, "id", out int slotId)
                            && OverlayMainMenuSnapshot.TryReadJsonBool(cmd, "isProp", out bool isProp)
                            && InventoryService.TryReadJsonString(cmd, "kind", out string kind)
                            && InventoryService.TryReadJsonInt(cmd, "value", out int oVal))
                        {
                            if (isProp)
                            {
                                if (kind == "drawable") _host.SetPropDrawable(slotId, oVal);
                                else if (kind == "texture") _host.SetPropTexture(slotId, oVal);
                            }
                            else
                            {
                                if (kind == "drawable") _host.SetClothingDrawable(slotId, oVal);
                                else if (kind == "texture") _host.SetClothingTexture(slotId, oVal);
                            }
                            mutated = true;
                        }
                        break;

                    case "studio_camera_focus":
                        if (InventoryService.TryReadJsonString(cmd, "focus", out string focus))
                        {
                            _camera.SetFocusMode(focus == "face" ? CreatorCameraFocus.Face : CreatorCameraFocus.FullBody);
                            mutated = true;
                        }
                        break;

                    case "studio_camera_rotate":
                        if (OverlayMainMenuSnapshot.TryReadJsonFloat(cmd, "delta", out float delta))
                        {
                            _camera.RotateYaw(delta);
                        }
                        break;

                    case "studio_confirm":
                        _host.ConfirmCreator();
                        return true;

                    case "studio_cancel":
                        _host.CancelCreator();
                        return true;
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return !_isOpen;
        }
    }
}
