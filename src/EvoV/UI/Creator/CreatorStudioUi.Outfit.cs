using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    internal sealed partial class CreatorStudioUi
    {
        private void DrawOutfitTab(float y)
        {
            int maxScroll = Math.Max(0, OutfitSlots.Length - OutfitVisibleRows);

            if (_ui.Hit(PanelX, PanelY + 180f, PanelW, PanelH - 270f))
            {
                if (_ui.ScrollUp)
                {
                    _outfitScroll = Math.Max(0, _outfitScroll - 1);
                }
                else if (_ui.ScrollDown)
                {
                    _outfitScroll = Math.Min(maxScroll, _outfitScroll + 1);
                }
            }

            _ui.DrawText($"CLOTHING & PROPS ({_outfitScroll + 1}-{Math.Min(OutfitSlots.Length, _outfitScroll + OutfitVisibleRows)} / {OutfitSlots.Length})",
                InnerX, y + 4f, 0.25f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            if (_ui.DrawCompactButton("Up", InnerX + InnerW - 78f, y, 36f, 26f, _outfitScroll > 0))
            {
                _outfitScroll = Math.Max(0, _outfitScroll - 1);
            }
            if (_ui.DrawCompactButton("Dn", InnerX + InnerW - 38f, y, 36f, 26f, _outfitScroll < maxScroll))
            {
                _outfitScroll = Math.Min(maxScroll, _outfitScroll + 1);
            }

            y += 36f;

            CharacterAppearance app = _host.WorkingAppearance;
            for (int row = 0; row < OutfitVisibleRows; row++)
            {
                int idx = _outfitScroll + row;
                if (idx >= OutfitSlots.Length)
                {
                    break;
                }

                var slot = OutfitSlots[idx];
                UiKit.Card(_ui, InnerX, y, InnerW - 10f, 124f, new UiCardProps(background: EvoVUiTheme.BgCard, borderThickness: 0f));
                _ui.DrawText(slot.Label.ToUpperInvariant(), InnerX + 12f, y + 8f, 0.27f, EvoVUiTheme.AccentTeal, Alignment.Left, Font.ChaletLondon);

                float halfW = (InnerW - 10f - 28f) * 0.5f;
                float subY = y + 38f;

                if (!slot.IsProp)
                {
                    ComponentVariationEntry comp = app.Components[slot.Id];
                    int maxDraw = Math.Max(1, _host.GetClothingMaxDrawables(slot.Id));
                    int maxTex = Math.Max(1, _host.GetClothingMaxTextures(slot.Id));

                    if (DrawMiniStepper("Model", $"{comp.DrawableId}/{maxDraw - 1}", InnerX + 10f, subY, halfW, out int dDraw))
                    {
                        _host.SetClothingDrawable(slot.Id, CreatorStudioMath.WrapIndex(comp.DrawableId + dDraw, maxDraw));
                    }

                    if (DrawMiniStepper("Color", $"{comp.TextureId}/{maxTex - 1}", InnerX + 18f + halfW, subY, halfW, out int dTex))
                    {
                        _host.SetClothingTexture(slot.Id, CreatorStudioMath.WrapIndex(comp.TextureId + dTex, maxTex));
                    }
                }
                else
                {
                    PropEntry prop = app.Props[slot.Id];
                    int maxDraw = Math.Max(0, _host.GetPropMaxDrawables(slot.Id));
                    int maxTex = Math.Max(1, _host.GetPropMaxTextures(slot.Id));
                    string drawLabel = prop.DrawableId < 0 ? "None" : $"{prop.DrawableId}/{Math.Max(0, maxDraw - 1)}";

                    if (DrawMiniStepper("Model", drawLabel, InnerX + 10f, subY, halfW, out int dDraw))
                    {
                        int cur = prop.DrawableId < 0 ? -1 : Math.Min(prop.DrawableId, Math.Max(0, maxDraw - 1));
                        int next = maxDraw > 0 ? CreatorStudioMath.WrapIndex(cur + 1 + dDraw, maxDraw + 1) - 1 : -1;
                        _host.SetPropDrawable(slot.Id, next);
                    }

                    if (DrawMiniStepper("Color", prop.DrawableId < 0 ? "-" : $"{prop.TextureId}/{maxTex - 1}", InnerX + 18f + halfW, subY, halfW, out int dTex))
                    {
                        if (prop.DrawableId >= 0)
                        {
                            _host.SetPropTexture(slot.Id, CreatorStudioMath.WrapIndex(prop.TextureId + dTex, maxTex));
                        }
                    }
                }

                y += 136f;
            }

            _ui.DrawScrollbar(InnerX + InnerW - 4f, PanelY + 230f, OutfitVisibleRows * 136f - 12f, _outfitScroll, maxScroll);
        }
    }
}
