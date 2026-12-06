using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Core;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    internal sealed partial class MainMenuHubUi
    {
        private void DrawCharactersTab(float x, float y, float w, float h)
        {
            const float topBarH = 36f;
            float newBtnW = 186f;
            if (_ui.DrawActionButton("+ New Character", x, y, newBtnW, topBarH, EvoVUiTheme.AccentTealDim, EvoVUiTheme.AccentTeal, EvoVUiTheme.TextPrimary))
            {
                Close();
                _host.StartNewCharacter();
                return;
            }

            _ui.DrawText(_profileCountLabel, x + newBtnW + 16f, y + 7f, 0.28f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            int totalRows = MainMenuHubMath.ComputeTotalRows(_cachedProfiles.Count, GridColumns);
            int maxScrollRow = Math.Max(0, totalRows - GridVisibleRows);
            _scrollRow = MainMenuHubMath.ClampScrollRow(_scrollRow, totalRows, GridVisibleRows);

            if (maxScrollRow > 0 && _ui.Hit(x, y + topBarH, w, h - topBarH))
            {
                if (_ui.ScrollUp && _scrollRow > 0)
                {
                    _scrollRow--;
                    _pendingDeleteProfileId = null;
                }
                else if (_ui.ScrollDown && _scrollRow < maxScrollRow)
                {
                    _scrollRow++;
                    _pendingDeleteProfileId = null;
                }
            }

            float scrollBtnW = 48f;
            float scrollBtnH = 32f;
            float dnX = x + w - scrollBtnW;
            float upX = dnX - 8f - scrollBtnW;
            if (_ui.DrawCompactButton("Up", upX, y + 2f, scrollBtnW, scrollBtnH, _scrollRow > 0))
            {
                _scrollRow = MainMenuHubMath.ClampScrollRow(_scrollRow - 1, totalRows, GridVisibleRows);
                _pendingDeleteProfileId = null;
            }

            if (_ui.DrawCompactButton("Dn", dnX, y + 2f, scrollBtnW, scrollBtnH, _scrollRow < maxScrollRow))
            {
                _scrollRow = MainMenuHubMath.ClampScrollRow(_scrollRow + 1, totalRows, GridVisibleRows);
                _pendingDeleteProfileId = null;
            }

            float gridY = y + topBarH + 12f;
            if (_cachedProfiles.Count == 0)
            {
                _ui.DrawRect(x, gridY, w, 132f, EvoVUiTheme.BgCard);
                _ui.DrawText("No Saved Characters Yet", x + w * 0.5f, gridY + 34f, 0.34f, EvoVUiTheme.TextPrimary, Alignment.Center, Font.ChaletLondon);
                _ui.DrawText("Click '+ New Character' above to create a Hardcore Sandbox character.", x + w * 0.5f, gridY + 70f, 0.27f, EvoVUiTheme.TextMuted, Alignment.Center, Font.ChaletLondon);
                return;
            }

            float scrollRailPad = maxScrollRow > 0 ? 12f : 0f;
            float cardW = (w - ProfileCardGap - scrollRailPad) / GridColumns;
            int startIndex = _scrollRow * GridColumns;
            int maxCardsToDraw = GridVisibleRows * GridColumns;
            bool deleteActionTouchedThisFrame = false;

            for (int slot = 0; slot < maxCardsToDraw; slot++)
            {
                int idx = startIndex + slot;
                if (idx >= _cachedProfiles.Count)
                {
                    break;
                }

                int row = slot / GridColumns;
                int col = slot % GridColumns;
                float cx = x + col * (cardW + ProfileCardGap);
                float cy = gridY + row * (ProfileCardH + ProfileCardGap);

                CachedProfileCard card = _cachedProfiles[idx];
                bool cardHovered = _ui.Hit(cx, cy, cardW, ProfileCardH);

                _ui.DrawRect(cx, cy, cardW, ProfileCardH, cardHovered ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
                if (card.IsActiveInSandbox)
                {
                    _ui.DrawRect(cx, cy, cardW, 2f, EvoVUiTheme.AccentTeal);
                }

                _ui.DrawText(card.Name, cx + 14f, cy + 12f, 0.33f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(card.CashText, cx + 14f, cy + 42f, 0.28f, EvoVUiTheme.AccentTeal, Alignment.Left, Font.ChaletLondon);

                if (card.IsActiveInSandbox)
                {
                    _ui.DrawText("SANDBOX ACTIVE", cx + cardW - 14f, cy + 43f, 0.24f, EvoVUiTheme.AccentTeal, Alignment.Right, Font.ChaletLondon);
                }
                else if (card.IsLastPlayed)
                {
                    _ui.DrawText("LAST PLAYED", cx + cardW - 14f, cy + 43f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Right, Font.ChaletLondon);
                }

                _ui.DrawText(card.MetaText, cx + 14f, cy + 68f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

                float btnY = cy + 96f;
                float btnH = 32f;
                float playW = (cardW - 36f) * 0.5f;
                float delX = cx + 14f + playW + 8f;
                float delW = cardW - 28f - playW - 8f;

                string playLabel = card.IsActiveInSandbox
                    ? "ACTIVE"
                    : (_bannerSandboxActive ? "Switch" : "Play");

                bool playClicked = card.IsActiveInSandbox
                    ? _ui.DrawCompactButton(playLabel, cx + 14f, btnY, playW, btnH, false)
                    : _ui.DrawActionButton(playLabel, cx + 14f, btnY, playW, btnH, EvoVUiTheme.AccentTealDim, EvoVUiTheme.AccentTeal, EvoVUiTheme.TextPrimary);

                if (playClicked && !card.IsActiveInSandbox)
                {
                    _pendingDeleteProfileId = null;
                    Close();
                    _host.ActivateProfile(card.Profile);
                    return;
                }

                bool isPendingDelete = !card.IsActiveInSandbox &&
                    !string.IsNullOrEmpty(_pendingDeleteProfileId) &&
                    string.Equals(_pendingDeleteProfileId, card.Profile.Id, StringComparison.OrdinalIgnoreCase);

                bool deleteClicked;
                if (card.IsActiveInSandbox)
                {
                    deleteClicked = _ui.DrawCompactButton("In Use", delX, btnY, delW, btnH, false);
                }
                else if (isPendingDelete)
                {
                    deleteClicked = _ui.DrawActionButton("Confirm?", delX, btnY, delW, btnH, EvoVUiTheme.AccentCancel, EvoVUiTheme.AccentCancelHover, EvoVUiTheme.TextPrimary);
                }
                else
                {
                    deleteClicked = _ui.DrawCompactButton("Delete", delX, btnY, delW, btnH, true);
                }

                if (deleteClicked && !card.IsActiveInSandbox)
                {
                    deleteActionTouchedThisFrame = true;
                    if (!isPendingDelete)
                    {
                        _pendingDeleteProfileId = card.Profile.Id;
                    }
                    else
                    {
                        _pendingDeleteProfileId = null;
                        if (_host.DeleteProfile(card.Profile))
                        {
                            RefreshProfiles();
                        }
                        break;
                    }
                }
            }

            if (_ui.LeftJustPressed && !deleteActionTouchedThisFrame)
            {
                _pendingDeleteProfileId = null;
            }

            float gridTotalH = GridVisibleRows * ProfileCardH + (GridVisibleRows - 1) * ProfileCardGap;
            _ui.DrawScrollbar(x + w - 4f, gridY, gridTotalH, _scrollRow, maxScrollRow);
        }

        private void DrawWorldSettingsTab(float x, float y, float w)
        {
            float pedVal = MainMenuHubMath.QuantizeDensity(_host.PedDensity);
            string pedText = DensityLabels[(int)Math.Round(pedVal * 10f, MidpointRounding.AwayFromZero)];
            if (_ui.DrawSliderRow("hub_ped_density", "Pedestrian Density", pedVal, 0f, 1f, false, 10, pedText, x, y, w, out float nextPed))
            {
                _host.SetPedDensity(MainMenuHubMath.QuantizeDensity(nextPed));
            }

            float vehVal = MainMenuHubMath.QuantizeDensity(_host.VehicleDensity);
            string vehText = DensityLabels[(int)Math.Round(vehVal * 10f, MidpointRounding.AwayFromZero)];
            if (_ui.DrawSliderRow("hub_veh_density", "Vehicle Density", vehVal, 0f, 1f, false, 10, vehText, x, y + 76f, w, out float nextVeh))
            {
                _host.SetVehicleDensity(MainMenuHubMath.QuantizeDensity(nextVeh));
            }

            if (DrawToggleRow(
                x,
                y + 152f,
                w,
                "Police / Wanted Level",
                "Allow police dispatch and wanted levels while in Sandbox mode.",
                _host.EnableWanted))
            {
                _host.SetEnableWanted(!_host.EnableWanted);
            }
        }

        private void DrawDebugTab(float x, float y, float w)
        {
            if (DrawToggleRow(
                x,
                y,
                w,
                "Verbose Debug Log",
                "Write verbose debug diagnostics to evov.log.",
                _host.EnableDebugLog))
            {
                _host.SetEnableDebugLog(!_host.EnableDebugLog);
            }

            if (DrawToggleRow(
                x,
                y + 84f,
                w,
                "Telemetry Overlay",
                "Show compact HUD telemetry and recent Warn/Error entries on screen.",
                _host.ShowDebugOverlay))
            {
                _host.SetShowDebugOverlay(!_host.ShowDebugOverlay);
            }

            float rowY = y + 168f;
            const float rowH = 68f;
            bool hover = _ui.Hit(x, rowY, w, rowH);
            _ui.DrawRect(x, rowY, w, rowH, hover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
            _ui.DrawText("State Diagnostics Snapshot", x + 16f, rowY + 11f, 0.30f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("Write scheduler, StorySnapshot, config, and ped state to evov.log.", x + 16f, rowY + 37f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            const float btnW = 190f;
            const float btnH = 38f;
            if (_ui.DrawActionButton("Dump Snapshot", x + w - 16f - btnW, rowY + (rowH - btnH) * 0.5f, btnW, btnH, EvoVUiTheme.AccentTealDim, EvoVUiTheme.AccentTeal, EvoVUiTheme.TextPrimary))
            {
                _host.DumpStateSnapshotToLog();
            }
        }

        private bool DrawToggleRow(float x, float y, float w, string title, string subtitle, bool value)
        {
            const float rowH = 68f;
            bool hover = _ui.Hit(x, y, w, rowH);
            _ui.DrawRect(x, y, w, rowH, hover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
            _ui.DrawText(title, x + 16f, y + 11f, 0.30f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(subtitle, x + 16f, y + 37f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            const float pillW = 104f;
            const float pillH = 34f;
            return _ui.DrawPillButton(value ? "ON" : "OFF", x + w - 16f - pillW, y + (rowH - pillH) * 0.5f, pillW, pillH, value);
        }
    }
}
