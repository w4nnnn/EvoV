using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.Phone;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        public bool TryHandleVehicleTriggerKey(Keys key)
        {
            if (key != Keys.G || IsOpen || _pendingAi != null || _hasHigherPriorityPrompt())
            {
                return false;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead || !player.IsInVehicle())
            {
                return false;
            }

            if (_candidatePed == null || !_candidatePed.Exists() || _candidatePed.IsDead)
            {
                ScanClosestInteractablePed(player);
            }

            if (_candidatePed == null || !_candidatePed.Exists() || _candidatePed.IsDead)
            {
                return false;
            }

            OpenMenuForPed(_candidatePed, player);
            CurrentContextPrompt = null;
            return true;
        }

        public bool HandleKeyDown(Keys key, bool shift = false)
        {
            if (IsTypingChat)
            {
                return HandleChatTypingKeyDown(key, shift);
            }

            if (IsPickingGive)
            {
                return HandleGivePickerKeyDown(key);
            }

            if (IsPickingTrade)
            {
                return HandleTradePickerKeyDown(key);
            }

            if (IsHagglingTrade)
            {
                return HandleTradeHaggleKeyDown(key);
            }

            if (IsConfirmingAiTrade)
            {
                return HandleAiTradeConfirmKeyDown(key);
            }

            if (!IsOpen || _activeMenuEntries.Count == 0)
            {
                return false;
            }

            switch (key)
            {
                case Keys.Up:
                    _selectedIndex = (_selectedIndex - 1 + _activeMenuEntries.Count) % _activeMenuEntries.Count;
                    return true;

                case Keys.Down:
                    _selectedIndex = (_selectedIndex + 1) % _activeMenuEntries.Count;
                    return true;

                case Keys.Right:
                    if (_selectedIndex >= 0 && _selectedIndex < _activeMenuEntries.Count && _activeMenuEntries[_selectedIndex].IsSubmenu)
                    {
                        SelectMenuEntry(_selectedIndex);
                        return true;
                    }

                    return false;

                case Keys.Left:
                    if (_activeMenuCategory != NpcMenuCategory.Root)
                    {
                        _activeMenuCategory = NpcMenuCategory.Root;
                        RefreshVisibleMenuEntries();
                        return true;
                    }

                    return false;

                case Keys.Enter:
                    SelectMenuEntry(_selectedIndex);
                    return true;

                case Keys.G:
                    if (Game.Player?.Character != null && Game.Player.Character.IsInVehicle())
                    {
                        CloseMenu(suppressCombat: false);
                        return true;
                    }

                    return false;

                case Keys.D1:
                case Keys.NumPad1:
                    return TryExecuteQuickSlot(0);

                case Keys.D2:
                case Keys.NumPad2:
                    return TryExecuteQuickSlot(1);

                case Keys.D3:
                case Keys.NumPad3:
                    return TryExecuteQuickSlot(2);

                case Keys.D4:
                case Keys.NumPad4:
                    return TryExecuteQuickSlot(3);

                case Keys.D5:
                case Keys.NumPad5:
                    return TryExecuteQuickSlot(4);

                case Keys.D6:
                case Keys.NumPad6:
                    return TryExecuteQuickSlot(5);

                case Keys.D7:
                case Keys.NumPad7:
                    return TryExecuteQuickSlot(6);

                case Keys.D8:
                case Keys.NumPad8:
                    return TryExecuteQuickSlot(7);

                case Keys.D9:
                case Keys.NumPad9:
                    return TryExecuteQuickSlot(8);

                case Keys.Escape:
                case Keys.Back:
                    if (_activeMenuCategory != NpcMenuCategory.Root)
                    {
                        _activeMenuCategory = NpcMenuCategory.Root;
                        RefreshVisibleMenuEntries();
                        return true;
                    }

                    CloseMenu(suppressCombat: true);
                    return true;

                default:
                    return false;
            }
        }

        private const int DealGridColumns = 4;
        private const int GiveCashGridColumns = 2;

        private static int NavigateDualWingGrid(
            int currentIndex,
            int leftCount,
            int totalCount,
            int leftCols,
            int rightCols,
            Keys key)
        {
            if (totalCount <= 0)
            {
                return 0;
            }

            if (currentIndex < 0 || currentIndex >= totalCount)
            {
                return 0;
            }

            int rightCount = Math.Max(0, totalCount - leftCount);
            bool inLeft = leftCount > 0 && currentIndex < leftCount;

            if (key == Keys.Q)
            {
                return leftCount > 0 ? (inLeft ? currentIndex : 0) : currentIndex;
            }

            if (key == Keys.E)
            {
                return rightCount > 0 ? (!inLeft ? currentIndex : leftCount) : currentIndex;
            }

            if (key == Keys.Tab)
            {
                if (inLeft && rightCount > 0) return leftCount;
                if (!inLeft && leftCount > 0) return 0;
                return currentIndex;
            }

            int local = inLeft ? currentIndex : currentIndex - leftCount;
            int wCount = inLeft ? leftCount : rightCount;
            int cols = Math.Max(1, inLeft ? leftCols : rightCols);
            int row = local / cols;
            int col = local % cols;
            int wingOffset = inLeft ? 0 : leftCount;

            switch (key)
            {
                case Keys.Left:
                    if (col > 0)
                    {
                        return wingOffset + local - 1;
                    }

                    if (!inLeft && leftCount > 0)
                    {
                        int targetRow = Math.Min(row, (leftCount - 1) / Math.Max(1, leftCols));
                        int targetLocal = Math.Min(leftCount - 1, targetRow * leftCols + (leftCols - 1));
                        return targetLocal;
                    }

                    return wingOffset + ((local - 1 + wCount) % wCount);

                case Keys.Right:
                    if (col < cols - 1 && local + 1 < wCount)
                    {
                        return wingOffset + local + 1;
                    }

                    if (inLeft && rightCount > 0)
                    {
                        int targetRow = Math.Min(row, (rightCount - 1) / Math.Max(1, rightCols));
                        int targetLocal = Math.Min(rightCount - 1, targetRow * rightCols);
                        return leftCount + targetLocal;
                    }

                    return wingOffset + ((local + 1) % wCount);

                case Keys.Up:
                    if (local - cols >= 0)
                    {
                        return wingOffset + local - cols;
                    }

                    int lastRow = (wCount - 1) / cols;
                    int wrapUp = Math.Min(wCount - 1, lastRow * cols + col);
                    return wingOffset + wrapUp;

                case Keys.Down:
                    if (local + cols < wCount)
                    {
                        return wingOffset + local + cols;
                    }

                    int wrapDown = Math.Min(wCount - 1, col);
                    return wingOffset + wrapDown;

                default:
                    return currentIndex;
            }
        }

        private int CountGiveCashChoices()
        {
            int count = 0;
            for (int i = 0; i < _giveChoices.Count; i++)
            {
                if (_giveChoices[i].IsCash) count++;
            }

            return count;
        }

        private bool HandleGivePickerKeyDown(Keys key)
        {
            switch (key)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Left:
                case Keys.Right:
                case Keys.Q:
                case Keys.E:
                case Keys.Tab:
                    _giveSelectedIndex = NavigateDualWingGrid(
                        _giveSelectedIndex,
                        CountGiveCashChoices(),
                        _giveChoices.Count,
                        GiveCashGridColumns,
                        DealGridColumns,
                        key);
                    return true;

                case Keys.Enter:
                    ExecuteGiveChoice(_giveSelectedIndex);
                    return true;

                case Keys.D1:
                case Keys.NumPad1:
                    return TryExecuteGiveSlot(0);

                case Keys.D2:
                case Keys.NumPad2:
                    return TryExecuteGiveSlot(1);

                case Keys.D3:
                case Keys.NumPad3:
                    return TryExecuteGiveSlot(2);

                case Keys.D4:
                case Keys.NumPad4:
                    return TryExecuteGiveSlot(3);

                case Keys.D5:
                case Keys.NumPad5:
                    return TryExecuteGiveSlot(4);

                case Keys.D6:
                case Keys.NumPad6:
                    return TryExecuteGiveSlot(5);

                case Keys.D7:
                case Keys.NumPad7:
                    return TryExecuteGiveSlot(6);

                case Keys.D8:
                case Keys.NumPad8:
                    return TryExecuteGiveSlot(7);

                case Keys.D9:
                case Keys.NumPad9:
                    return TryExecuteGiveSlot(8);

                case Keys.Escape:
                case Keys.Back:
                    _isPickingGive = false;
                    _giveChoices = Array.Empty<NpcGiveChoice>();
                    _giveSelectedIndex = 0;
                    return true;

                default:
                    return false;
            }
        }

        private bool TryExecuteGiveSlot(int index)
        {
            if (index < 0 || index >= _giveChoices.Count)
            {
                return false;
            }

            ExecuteGiveChoice(index);
            return true;
        }

        private bool HandleChatTypingKeyDown(Keys key, bool shift)
        {
            if (key == Keys.Escape)
            {
                CloseMenu(suppressCombat: true);
                return true;
            }

            if (key == Keys.Enter)
            {
                string message = (_chatBuffer ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(message))
                {
                    SubmitFreeChat(message);
                }
                else
                {
                    CloseMenu(suppressCombat: true);
                }

                return true;
            }

            if (key == Keys.Back)
            {
                if (_chatBuffer.Length > 0)
                {
                    _chatBuffer = _chatBuffer.Substring(0, _chatBuffer.Length - 1);
                }

                return true;
            }

            char ch = KeyboardInputMapper.MapKeyToAscii(key, shift);
            if (ch != '\0' && _chatBuffer.Length < MaxChatInputLength)
            {
                _chatBuffer += ch;
            }

            // Swallow all keys while typing so gameplay hotkeys never trigger mid-sentence.
            return true;
        }


        private void DrawOverlay(long nowMs)
        {
            string badge = NpcAiChatEngine.FormatProviderBadge(
                _config != null && _config.EnableAiNpcChat,
                _config?.AiProvider,
                _config?.AiApiKey);

            IReadOnlyList<NpcChatTurn> history = null;
            if (IsTypingChat && _activePed != null && _chatHistoryByPed.TryGetValue(_activePed.Handle, out List<NpcChatTurn> list))
            {
                history = list;
            }

            NpcContextSnapshot displaySnapshot = _activeSnapshot ?? _pendingAiTradeSnapshot ?? _pendingAi?.Snapshot;
            float questDist = -1f;
            if (_activeQuest != null && _activeQuest.Type == NpcQuestType.EscortToZone)
            {
                Ped p = Game.Player?.Character;
                if (p != null && p.Exists())
                {
                    questDist = Vector3.Distance(p.Position, new Vector3(_activeQuest.DestX, _activeQuest.DestY, _activeQuest.DestZ));
                }
            }

            bool menuVisible = IsOpen && !IsTypingChat && !IsPickingGive && !IsPickingTrade && !IsHagglingTrade && !IsConfirmingAiTrade;
            bool anyMenuModal = menuVisible || IsPickingGive || IsPickingTrade || IsHagglingTrade || IsConfirmingAiTrade;
            Ped anchorPed = IsConfirmingAiTrade ? (_pendingAiTradePed ?? _activePed) : _activePed;
            bool hasMenuAnchor = false;
            float menuAnchorX = 0f;
            float menuAnchorY = 0f;
            if (anyMenuModal && anchorPed != null && anchorPed.Exists())
            {
                hasMenuAnchor = TryProjectPedAnchor(anchorPed, out menuAnchorX, out menuAnchorY);
            }

            bool showWorldPrompt = false;
            float promptAnchorX = 0f;
            float promptAnchorY = 0f;
            string promptKey = "E";
            string promptTitle = string.Empty;
            string promptSubtitle = string.Empty;
            WorldPromptTone promptTone = WorldPromptTone.Primary;
            Ped curPlayer = Game.Player?.Character;
            bool curInVeh = curPlayer != null && curPlayer.Exists() && curPlayer.IsInVehicle();

            if (!IsOpen && _pendingAi == null && !_isBlocked() && !_hasHigherPriorityPrompt() &&
                _candidatePed != null && _candidatePed.Exists() && (!curInVeh || !_candidatePed.IsDead) &&
                TryProjectPedAnchor(_candidatePed, out promptAnchorX, out promptAnchorY))
            {
                showWorldPrompt = true;
                promptKey = curInVeh ? "G" : "E";
                promptTitle = !string.IsNullOrWhiteSpace(_candidateShortName)
                    ? _candidateShortName
                    : NpcInteractionLabels.ArchetypeName(_candidateArchetype);

                bool promptIsCompanion = _companions.ContainsKey(_candidatePed.Handle);
                bool candDead = _candidatePed.IsDead;
                bool candSurrendered = false;
                bool candRestrained = false;
                bool candWounded = false;
                if (_npcRegistry != null && _npcRegistry.States.TryGetValue(_candidatePed.Handle, out NpcTrackedState candTracked))
                {
                    candSurrendered = candTracked.CurrentState == NpcBehaviorState.Surrendered;
                    candRestrained = candTracked.CurrentState == NpcBehaviorState.Restrained;
                    candWounded = !candDead && candTracked.IsDeadOrInjured;
                }

                NpcRelationshipStage relStage = GetPedRelationshipStage(_candidatePed.Handle);
                NpcMood candMood = _moodByPedHandle.TryGetValue(_candidatePed.Handle, out NpcMood storedCandMood)
                    ? storedCandMood
                    : NpcMood.Neutral;

                if (candDead)
                {
                    promptSubtitle = "Tewas";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candRestrained)
                {
                    promptSubtitle = "Terikat";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candSurrendered)
                {
                    promptSubtitle = "Menyerah";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candWounded)
                {
                    promptSubtitle = "Terluka";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (relStage == NpcRelationshipStage.Partner)
                {
                    promptSubtitle = _candidateIsInSameVehicle ? "Pacar | Penumpang" : "Pacar";
                    promptTone = WorldPromptTone.Safehouse;
                }
                else if (relStage == NpcRelationshipStage.Crush)
                {
                    promptSubtitle = _candidateIsInSameVehicle ? "Gebetan | Penumpang" : "Gebetan";
                    promptTone = WorldPromptTone.Primary;
                }
                else if (_candidateIsInSameVehicle)
                {
                    promptSubtitle = "Penumpang";
                    promptTone = promptIsCompanion ? WorldPromptTone.Safehouse : WorldPromptTone.Primary;
                }
                else if (promptIsCompanion)
                {
                    promptSubtitle = "Pendamping";
                    promptTone = WorldPromptTone.Safehouse;
                }
                else
                {
                    promptSubtitle = string.Empty;
                    promptTone = candMood == NpcMood.Hostile ? WorldPromptTone.Warning : WorldPromptTone.Primary;
                }
            }

            bool useReactStage1 = _overlayBridge != null && _overlayBridge.HasConnectedClients;
            if (useReactStage1)
            {
                DrainDealOverlayCommands();
                BroadcastNpcOverlayStage1(
                    nowMs,
                    menuVisible,
                    displaySnapshot,
                    hasMenuAnchor,
                    menuAnchorX,
                    menuAnchorY,
                    showWorldPrompt,
                    promptKey,
                    promptTitle,
                    promptSubtitle,
                    promptTone,
                    promptAnchorX,
                    promptAnchorY,
                    _pendingAi != null,
                    badge,
                    questDist,
                    history);
                SyncDealInteractiveCursor(nowMs);
            }
            else if (_lastNpcOverlayJson != null || _lastPromptAnchorXNorm >= 0 || _dealOverlaySession.WasOverlayOpen)
            {
                _dealOverlaySession.ApplyGameState(false);
                _dealOverlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(true));
                _dealWaitAcceptRelease = false;
                _lastNpcOverlayJson = null;
                _lastPromptAnchorXNorm = -1;
                _lastPromptAnchorYNorm = -1;
            }

            _ui.Draw(
                nowMs,
                isMenuOpen: menuVisible,
                isTypingChat: IsTypingChat,
                isPickingGive: IsPickingGive,
                isWaitingAi: _pendingAi != null,
                chatBuffer: _chatBuffer,
                providerBadge: badge,
                recentHistory: history,
                snapshot: displaySnapshot,
                menuEntries: _activeMenuEntries,
                activeCategory: _activeMenuCategory,
                selectedIndex: _selectedIndex,
                hasWorldAnchor: hasMenuAnchor,
                worldAnchorX: menuAnchorX,
                worldAnchorY: menuAnchorY,
                showWorldPrompt: showWorldPrompt,
                worldPromptKey: promptKey,
                worldPromptTitle: promptTitle,
                worldPromptSubtitle: promptSubtitle,
                worldPromptTone: promptTone,
                promptAnchorX: promptAnchorX,
                promptAnchorY: promptAnchorY,
                giveChoices: _giveChoices,
                giveSelectedIndex: _giveSelectedIndex,
                activeQuest: _activeQuest,
                questDistanceMeters: questDist,
                isPickingTrade: IsPickingTrade,
                tradeChoices: _tradeChoices,
                tradeSelectedIndex: _tradeSelectedIndex,
                isHagglingTrade: IsHagglingTrade,
                activeTradeChoice: _activeTradeChoice,
                activeTradePrice: _activeTradeCurrentPrice,
                activeTradePatience: _activeTradePatience,
                haggleSelectedIndex: _haggleSelectedIndex,
                isConfirmingAiTrade: IsConfirmingAiTrade,
                pendingAiTrade: _pendingAiTrade,
                aiTradeSnapshot: _pendingAiTradeSnapshot,
                aiTradeConfirmSelectedIndex: _aiTradeConfirmSelectedIndex,
                skipStage1Draw: useReactStage1);
        }

        private void BroadcastNpcOverlayStage1(
            long nowMs,
            bool menuVisible,
            NpcContextSnapshot snapshot,
            bool hasMenuAnchor,
            float menuAnchorX,
            float menuAnchorY,
            bool showWorldPrompt,
            string promptKey,
            string promptTitle,
            string promptSubtitle,
            WorldPromptTone promptTone,
            float promptAnchorX,
            float promptAnchorY,
            bool isWaitingAi,
            string providerBadge,
            float questDistanceMeters,
            IReadOnlyList<NpcChatTurn> recentHistory)
        {
            float screenW = 1080f * Math.Max(1f, LemonUI.Tools.GameScreen.AspectRatio);
            bool stage2Or3ModalOpen = IsTypingChat || IsPickingGive || IsPickingTrade || IsHagglingTrade || IsConfirmingAiTrade;

            OverlayNpcPrompt promptState = default;
            bool promptActive = !stage2Or3ModalOpen && showWorldPrompt && !string.IsNullOrWhiteSpace(promptTitle);
            if (promptActive)
            {
                string tone = promptTone == WorldPromptTone.Warning
                    ? "warning"
                    : (promptTone == WorldPromptTone.Safehouse ? "safehouse" : "primary");
                // Keep x/y constant in npc_state so camera movement never triggers full React re-renders;
                // live 60+ FPS position streams over the lightweight npc_anchor channel below.
                promptState = new OverlayNpcPrompt(
                    visible: true,
                    key: promptKey,
                    title: promptTitle,
                    subtitle: promptSubtitle,
                    tone: tone,
                    x: 0.5f,
                    y: 0.5f);
            }

            OverlayNpcMenu menuState = default;
            OverlayNpcTrade tradeState = default;
            int playerBank = _getPlayerBankBalance != null ? Math.Max(0, _getPlayerBankBalance()) : 0;

            if (IsPickingGive && snapshot != null && _giveChoices != null && _giveChoices.Count > 0)
            {
                string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                    ? snapshot.NpcName.ToUpperInvariant()
                    : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
                string trustPrefix = snapshot.TrustScore > 0 ? "+" : string.Empty;
                string moodBadge = NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant() + " | " + trustPrefix + snapshot.TrustScore;
                string moodTone = snapshot.Mood == NpcMood.Hostile || snapshot.Mood == NpcMood.Annoyed
                    ? "warning"
                    : (snapshot.Mood == NpcMood.Friendly || snapshot.Mood == NpcMood.Happy ? "success" : "muted");

                Dictionary<string, int> npcPocket = GetOrInitNpcInventory(snapshot.PedHandle, snapshot.ModelHash, snapshot.Archetype, snapshot.SocioTier);
                int npcPocketSlotsUsed = npcPocket != null ? npcPocket.Count : 0;
                int npcPocketWeightGrams = (int)Math.Round(NpcTradeEvaluator.ComputeNpcPocketWeightGrams(npcPocket, ResolveItemUnitWeightGrams));
                int playerWeightGrams = (_inventoryService != null && _inventoryService.Inventory != null)
                    ? (int)Math.Round(_inventoryService.Inventory.TotalWeightGrams())
                    : 0;

                _overlayTradeItemBuffer.Clear();
                for (int i = 0; i < _giveChoices.Count; i++)
                {
                    NpcGiveChoice ch = _giveChoices[i];
                    if (ch.IsCash)
                    {
                        _overlayTradeItemBuffer.Add(new OverlayNpcTradeItem(
                            key: (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                            index: i,
                            isBuy: true,
                            icon: "cash",
                            label: "Uang Tunai",
                            quantity: 1,
                            price: ch.Amount,
                            isIllegal: false,
                            useTransfer: false,
                            maxQty: 1,
                            unitWeightGrams: 0,
                            payMethod: "cash",
                            blockReason: string.Empty));
                    }
                    else
                    {
                        string cleanLabel = ch.Label ?? string.Empty;
                        int qty = 1;
                        int parenIdx = cleanLabel.LastIndexOf(" (x", StringComparison.Ordinal);
                        if (parenIdx > 0 && cleanLabel.EndsWith(")", StringComparison.Ordinal))
                        {
                            string qtyStr = cleanLabel.Substring(parenIdx + 3, cleanLabel.Length - parenIdx - 4);
                            if (int.TryParse(qtyStr, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int parsedQty) && parsedQty > 0)
                            {
                                qty = parsedQty;
                            }

                            cleanLabel = cleanLabel.Substring(0, parenIdx);
                        }

                        float unitW = ResolveItemUnitWeightGrams(ch.DefName);
                        int maxGive = NpcTradeEvaluator.ComputeMaxNpcPocketAddQty(
                            npcPocket,
                            ch.DefName,
                            unitW,
                            ResolveItemUnitWeightGrams,
                            qty);
                        string blockReason = maxGive <= 0 ? "Saku NPC penuh" : string.Empty;

                        _overlayTradeItemBuffer.Add(new OverlayNpcTradeItem(
                            key: (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                            index: i,
                            isBuy: false,
                            icon: ResolveItemIconName(ch.DefName),
                            label: cleanLabel,
                            quantity: qty,
                            price: ch.HealAmount,
                            isIllegal: false,
                            useTransfer: false,
                            maxQty: maxGive,
                            unitWeightGrams: (int)Math.Round(unitW),
                            payMethod: "cash",
                            blockReason: blockReason));
                    }
                }

                tradeState = new OverlayNpcTrade(
                    visible: true,
                    mode: "give",
                    npcName: npcTitle,
                    badge: moodBadge,
                    badgeTone: moodTone,
                    playerCash: snapshot.PlayerCash,
                    playerBank: playerBank,
                    npcCash: snapshot.NpcPocketCash,
                    selectedIndex: _giveSelectedIndex,
                    items: _overlayTradeItemBuffer,
                    npcTransferRemaining: NpcTradeEvaluator.GetRemainingNpcTransferLimit(snapshot),
                    npcPocketSlotsUsed: npcPocketSlotsUsed,
                    npcPocketSlotsMax: NpcTradeEvaluator.MaxNpcPocketSlots,
                    npcPocketWeightGrams: npcPocketWeightGrams,
                    npcPocketMaxWeightGrams: (int)NpcTradeEvaluator.MaxNpcPocketWeightGrams,
                    playerWeightGrams: playerWeightGrams,
                    playerMaxWeightGrams: (int)InventoryData.MaxWeightGrams);
            }
            else if (IsPickingTrade && snapshot != null && _tradeChoices != null && _tradeChoices.Count > 0)
            {
                string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                    ? snapshot.NpcName.ToUpperInvariant()
                    : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
                string trustPrefix = snapshot.TrustScore > 0 ? "+" : string.Empty;
                string moodBadge = NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant() + " | " + trustPrefix + snapshot.TrustScore;
                string moodTone = snapshot.Mood == NpcMood.Hostile || snapshot.Mood == NpcMood.Annoyed
                    ? "warning"
                    : (snapshot.Mood == NpcMood.Friendly || snapshot.Mood == NpcMood.Happy ? "success" : "muted");

                Dictionary<string, int> npcPocket = GetOrInitNpcInventory(snapshot.PedHandle, snapshot.ModelHash, snapshot.Archetype, snapshot.SocioTier);
                int npcPocketSlotsUsed = npcPocket != null ? npcPocket.Count : 0;
                int npcPocketWeightGrams = (int)Math.Round(NpcTradeEvaluator.ComputeNpcPocketWeightGrams(npcPocket, ResolveItemUnitWeightGrams));
                int playerWeightGrams = (_inventoryService != null && _inventoryService.Inventory != null)
                    ? (int)Math.Round(_inventoryService.Inventory.TotalWeightGrams())
                    : 0;
                int npcTransferRem = (snapshot.NpcHasPhone && snapshot.PlayerHasPhone)
                    ? NpcTradeEvaluator.GetRemainingNpcTransferLimit(snapshot)
                    : 0;

                _overlayTradeItemBuffer.Clear();
                for (int i = 0; i < _tradeChoices.Count; i++)
                {
                    NpcTradeChoice ch = _tradeChoices[i];
                    bool isBuy = ch.Direction == NpcTradeDirection.PlayerBuysFromNpc;
                    bool isDirty = !isBuy && ch.IsIllegalItem;
                    bool useTransfer = !isDirty && ((isBuy && ch.OpeningPrice > snapshot.PlayerCash) ||
                                                    (!isBuy && ch.OpeningPrice > snapshot.NpcPocketCash));
                    string payMethod = isDirty ? "dirty" : (useTransfer ? "bank" : "cash");
                    int maxQty = ComputeMaxTradeQty(ch, snapshot, npcPocket, out string blockReason);
                    float unitW = ResolveItemUnitWeightGrams(ch.ItemDefName);

                    _overlayTradeItemBuffer.Add(new OverlayNpcTradeItem(
                        key: (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                        index: i,
                        isBuy: isBuy,
                        icon: ResolveItemIconName(ch.ItemDefName),
                        label: ch.ItemLabel,
                        quantity: ch.AvailableQty,
                        price: ch.OpeningPrice,
                        isIllegal: ch.IsIllegalItem,
                        useTransfer: useTransfer,
                        maxQty: maxQty,
                        unitWeightGrams: (int)Math.Round(unitW),
                        payMethod: payMethod,
                        blockReason: blockReason));
                }

                tradeState = new OverlayNpcTrade(
                    visible: true,
                    mode: "picker",
                    npcName: npcTitle,
                    badge: moodBadge,
                    badgeTone: moodTone,
                    playerCash: snapshot.PlayerCash,
                    playerBank: playerBank,
                    npcCash: snapshot.NpcPocketCash,
                    selectedIndex: _tradeSelectedIndex,
                    items: _overlayTradeItemBuffer,
                    npcTransferRemaining: npcTransferRem,
                    npcPocketSlotsUsed: npcPocketSlotsUsed,
                    npcPocketSlotsMax: NpcTradeEvaluator.MaxNpcPocketSlots,
                    npcPocketWeightGrams: npcPocketWeightGrams,
                    npcPocketMaxWeightGrams: (int)NpcTradeEvaluator.MaxNpcPocketWeightGrams,
                    playerWeightGrams: playerWeightGrams,
                    playerMaxWeightGrams: (int)InventoryData.MaxWeightGrams);
            }
            else if (IsHagglingTrade && snapshot != null)
            {
                string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                    ? snapshot.NpcName.ToUpperInvariant()
                    : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
                bool isBuy = _activeTradeChoice.Direction == NpcTradeDirection.PlayerBuysFromNpc;
                int currentPrice = _activeTradeCurrentPrice;
                int gentleOffer = isBuy
                    ? Math.Max(1, (int)Math.Round(currentPrice * 0.88))
                    : Math.Max(1, (int)Math.Round(currentPrice * 1.12));
                int hardOffer = isBuy
                    ? Math.Max(1, (int)Math.Round(currentPrice * 0.72))
                    : Math.Max(1, (int)Math.Round(currentPrice * 1.28));
                bool isDirty = !isBuy && _activeTradeChoice.IsIllegalItem;
                bool haggleTransfer = !isDirty && ((isBuy && currentPrice > snapshot.PlayerCash) || (!isBuy && currentPrice > snapshot.NpcPocketCash));
                string hagglePayMethod = isDirty ? "dirty" : (haggleTransfer ? "bank" : "cash");

                _overlayTradeOptionBuffer.Clear();
                _overlayTradeOptionBuffer.Add(new OverlayNpcTradeOption(
                    "1",
                    "Setuju",
                    "$" + currentPrice.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                    "DEAL",
                    isRisky: false));
                _overlayTradeOptionBuffer.Add(new OverlayNpcTradeOption(
                    "2",
                    "Tawar Tipis",
                    "$" + gentleOffer.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                    isBuy ? "-12%" : "+12%",
                    isRisky: false));
                _overlayTradeOptionBuffer.Add(new OverlayNpcTradeOption(
                    "3",
                    "Tawar Sadis",
                    "$" + hardOffer.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                    isBuy ? "-28%" : "+28%",
                    isRisky: true));
                _overlayTradeOptionBuffer.Add(new OverlayNpcTradeOption(
                    "4",
                    "Lanjut Tawar di Chat AI",
                    string.Empty,
                    "AI",
                    isRisky: false));

                tradeState = new OverlayNpcTrade(
                    visible: true,
                    mode: "haggle",
                    npcName: npcTitle,
                    badge: $"SABAR {_activeTradePatience}/{_activeTradeChoice.MaxPatience}",
                    badgeTone: _activeTradePatience <= 1 ? "warning" : "success",
                    playerCash: snapshot.PlayerCash,
                    playerBank: playerBank,
                    npcCash: snapshot.NpcPocketCash,
                    selectedIndex: _haggleSelectedIndex,
                    activeIsBuy: isBuy,
                    activeIcon: ResolveItemIconName(_activeTradeChoice.ItemDefName),
                    activeLabel: string.IsNullOrWhiteSpace(_activeTradeChoice.ItemLabel) ? "Barang" : _activeTradeChoice.ItemLabel,
                    activeQty: Math.Max(1, _activeTradeQty),
                    openingPrice: _activeTradeOpeningPrice > 0 ? _activeTradeOpeningPrice : _activeTradeChoice.OpeningPrice,
                    currentPrice: currentPrice,
                    activeIsIllegal: _activeTradeChoice.IsIllegalItem,
                    activeUseTransfer: haggleTransfer,
                    patience: _activeTradePatience,
                    maxPatience: _activeTradeChoice.MaxPatience,
                    options: _overlayTradeOptionBuffer,
                    activePayMethod: hagglePayMethod);
            }
            else if (IsConfirmingAiTrade && _pendingAiTrade.HasValue && _pendingAiTrade.Value.HasProposal)
            {
                NpcTradeProposal proposal = _pendingAiTrade.Value;
                NpcContextSnapshot aiSnap = _pendingAiTradeSnapshot ?? snapshot;
                bool isBuy = proposal.Direction == NpcTradeDirection.PlayerBuysFromNpc;
                bool isIllegalAi = NpcTradeEvaluator.IsIllegalTradeItem(proposal.ItemDefName);
                string npcTitle = (aiSnap != null && !string.IsNullOrWhiteSpace(aiSnap.NpcName))
                    ? aiSnap.NpcName.ToUpperInvariant()
                    : "NPC";
                int pCash = aiSnap != null ? aiSnap.PlayerCash : 0;
                int nCash = aiSnap != null ? aiSnap.NpcPocketCash : 0;
                bool isDirtyAi = !isBuy && isIllegalAi;
                bool aiTransfer = !isDirtyAi && ((isBuy && proposal.Price > pCash) || (!isBuy && proposal.Price > nCash));
                string aiPayMethod = isDirtyAi ? "dirty" : (aiTransfer ? "bank" : "cash");
                string priceFmt = "$" + proposal.Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

                _overlayTradeOptionBuffer.Clear();
                _overlayTradeOptionBuffer.Add(new OverlayNpcTradeOption(
                    "1", "Setuju & Transaksi", priceFmt, "DEAL", isRisky: false));
                _overlayTradeOptionBuffer.Add(new OverlayNpcTradeOption(
                    "2", "Tawar Lagi di Chat AI", string.Empty, "AI", isRisky: false));

                tradeState = new OverlayNpcTrade(
                    visible: true,
                    mode: "ai_confirm",
                    npcName: npcTitle,
                    badge: proposal.Status == NpcTradeStatus.Accepted ? "DEAL AI" : "TAWARAN AI",
                    badgeTone: "success",
                    playerCash: pCash,
                    playerBank: playerBank,
                    npcCash: nCash,
                    selectedIndex: _aiTradeConfirmSelectedIndex,
                    activeIsBuy: isBuy,
                    activeIcon: ResolveItemIconName(proposal.ItemDefName),
                    activeLabel: string.IsNullOrWhiteSpace(proposal.ItemLabel) ? "Barang" : proposal.ItemLabel,
                    activeQty: proposal.Quantity,
                    openingPrice: proposal.Price,
                    currentPrice: proposal.Price,
                    activeIsIllegal: isIllegalAi,
                    activeUseTransfer: aiTransfer,
                    patience: 0,
                    maxPatience: 0,
                    options: _overlayTradeOptionBuffer,
                    activePayMethod: aiPayMethod);
            }
            else if (!stage2Or3ModalOpen && menuVisible && snapshot != null && _activeMenuEntries != null && _activeMenuEntries.Count > 0)
            {
                string baseName = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                    ? snapshot.NpcName.ToUpperInvariant()
                    : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
                string title = _activeMenuCategory == NpcMenuCategory.Root
                    ? baseName
                    : NpcInteractionMenuBuilder.GetCategoryTitle(_activeMenuCategory);

                string trustPrefix = snapshot.TrustScore > 0 ? "+" : string.Empty;
                string compLabel = snapshot.IsStayingAtSafehouse
                    ? "DI APARTEMEN"
                    : (snapshot.IsDrivingToWaypoint
                        ? "MENYETIR"
                        : (snapshot.IsGuarding ? "JAGA AREA" : (snapshot.IsWaiting ? "MENUNGGU" : "PENDAMPING")));
                string badgeText = snapshot.IsCompanion
                    ? compLabel + " | " + trustPrefix + snapshot.TrustScore
                    : NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant() + " | " + trustPrefix + snapshot.TrustScore;
                string badgeTone = snapshot.IsCompanion
                    ? "success"
                    : (snapshot.Mood == NpcMood.Hostile || snapshot.Mood == NpcMood.Annoyed
                        ? "warning"
                        : (snapshot.Mood == NpcMood.Friendly || snapshot.Mood == NpcMood.Happy ? "success" : "muted"));
                string catKey = _activeMenuCategory == NpcMenuCategory.Social
                    ? "social"
                    : (_activeMenuCategory == NpcMenuCategory.Profession
                        ? "profession"
                        : (_activeMenuCategory == NpcMenuCategory.Tactical ? "tactical" : "root"));

                _overlayMenuItemBuffer.Clear();
                for (int i = 0; i < _activeMenuEntries.Count; i++)
                {
                    NpcMenuEntry entry = _activeMenuEntries[i];
                    _overlayMenuItemBuffer.Add(new OverlayNpcMenuItem(
                        key: entry.IsBack ? "<" : (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                        label: entry.Label,
                        isSubmenu: entry.IsSubmenu,
                        isBack: entry.IsBack,
                        isHostile: entry.IsHostile,
                        rightTag: entry.IsSubmenu ? (entry.SubmenuCount + " >") : string.Empty));
                }

                menuState = new OverlayNpcMenu(
                    visible: true,
                    title: title,
                    badge: badgeText,
                    badgeTone: badgeTone,
                    category: catKey,
                    selectedIndex: _selectedIndex,
                    hasAnchor: false,
                    x: 0.78f,
                    y: 0.50f,
                    items: _overlayMenuItemBuffer);
            }

            OverlayNpcDialogue dialogueState = default;
            if (!IsTypingChat && !IsPickingGive && !IsPickingTrade)
            {
                if (isWaitingAi && snapshot != null)
                {
                    dialogueState = new OverlayNpcDialogue(
                        visible: true,
                        speaker: NpcInteractionLabels.FormatSpeakerTitle(snapshot),
                        text: "Sedang menanggapi",
                        tag: providerBadge ?? string.Empty,
                        isHostile: false,
                        isThinking: true);
                }
                else if (_ui.TryGetActiveToast(nowMs, out string spk, out string txt, out string tag, out bool hostile))
                {
                    dialogueState = new OverlayNpcDialogue(
                        visible: true,
                        speaker: spk,
                        text: txt,
                        tag: tag,
                        isHostile: hostile,
                        isThinking: false);
                }
            }

            OverlayNpcQuest questState = default;
            if (_activeQuest != null)
            {
                string giver = string.IsNullOrWhiteSpace(_activeQuest.GiverName)
                    ? "WARGA"
                    : _activeQuest.GiverName.Trim().ToUpperInvariant();
                string rewardTag = _activeQuest.RewardCash > 0
                    ? "+$" + _activeQuest.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                    : "TRUST +30";

                string sub;
                if (_activeQuest.Type == NpcQuestType.EscortToZone)
                {
                    string distText = questDistanceMeters >= 0f
                        ? " (" + Math.Round(questDistanceMeters).ToString(System.Globalization.CultureInfo.InvariantCulture) + "m)"
                        : string.Empty;
                    sub = "Antar ke " + _activeQuest.TargetLabel + distText;
                }
                else if (_activeQuest.Type == NpcQuestType.DonateCash)
                {
                    sub = "Progres: $" + _activeQuest.CurrentProgress + " / $" + _activeQuest.TargetAmount + " (Menu [E] -> Beri)";
                }
                else
                {
                    sub = "Target: " + _activeQuest.TargetAmount + "x " + _activeQuest.TargetLabel + " (Menu [E] -> Beri)";
                }

                questState = new OverlayNpcQuest(
                    visible: true,
                    giver: giver,
                    rewardTag: rewardTag,
                    description: _activeQuest.Description ?? string.Empty,
                    subText: sub);
            }

            OverlayNpcChat chatState = default;
            if (IsTypingChat && snapshot != null)
            {
                string chatSpeaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
                string trustPrefix = snapshot.TrustScore > 0 ? "+" : string.Empty;
                string moodBadge = NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant() + " | " + trustPrefix + snapshot.TrustScore;
                string moodTone = snapshot.Mood == NpcMood.Hostile || snapshot.Mood == NpcMood.Annoyed
                    ? "warning"
                    : (snapshot.Mood == NpcMood.Friendly || snapshot.Mood == NpcMood.Happy ? "success" : "muted");
                string safeProvider = string.IsNullOrWhiteSpace(providerBadge) ? "OFFLINE" : providerBadge;
                bool isLiveAi = safeProvider.StartsWith("AI:", StringComparison.OrdinalIgnoreCase);

                _overlayChatTurnBuffer.Clear();
                if (recentHistory != null && recentHistory.Count > 0)
                {
                    int take = Math.Min(4, recentHistory.Count);
                    int start = recentHistory.Count - take;
                    for (int i = start; i < recentHistory.Count; i++)
                    {
                        NpcChatTurn turn = recentHistory[i];
                        _overlayChatTurnBuffer.Add(new OverlayNpcChatTurn(turn.IsPlayer, turn.Text));
                    }
                }

                chatState = new OverlayNpcChat(
                    visible: true,
                    speaker: chatSpeaker,
                    moodBadge: moodBadge,
                    moodTone: moodTone,
                    providerBadge: safeProvider,
                    isLiveAi: isLiveAi,
                    buffer: _chatBuffer ?? string.Empty,
                    maxLength: MaxChatInputLength,
                    history: _overlayChatTurnBuffer);
            }

            var payload = new OverlayNpcSnapshot(
                isSandboxActive: true,
                prompt: promptState,
                menu: menuState,
                dialogue: dialogueState,
                quest: questState,
                chat: chatState,
                trade: tradeState);

            bool streamAnchor = promptActive || (menuState.Visible && hasMenuAnchor);
            int pxNorm = 5000;
            int pyNorm = 5000;
            if (streamAnchor)
            {
                float anchorX = promptActive ? promptAnchorX : menuAnchorX;
                float anchorY = promptActive ? promptAnchorY : menuAnchorY;
                pxNorm = Math.Max(0, Math.Min(10000, (int)Math.Round((anchorX / screenW) * 10000f)));
                pyNorm = Math.Max(0, Math.Min(10000, (int)Math.Round((anchorY / 1080f) * 10000f)));
            }

            _stagedOverlay = payload;
            _stagedHasAnchor = streamAnchor;
            _stagedAnchorXNorm = pxNorm;
            _stagedAnchorYNorm = pyNorm;
            _hasStagedOverlay = true;
        }

        /// <summary>
        /// Flushes the per-frame <c>npc_state</c> overlay after all modules have ticked,
        /// seamlessly merging non-NPC world prompts and context action menus from
        /// <see cref="WorldOverlayFeed"/> when no NPC prompt or menu is active.
        /// </summary>
        public void FlushOverlay(bool isSandboxActive, bool suppressPrompts = false)
        {
            if (_overlayBridge == null || !_overlayBridge.HasConnectedClients)
            {
                _hasStagedOverlay = false;
                return;
            }

            if (!isSandboxActive)
            {
                _hasStagedOverlay = false;
                var hiddenPayload = new OverlayNpcSnapshot(
                    isSandboxActive: false,
                    prompt: default,
                    menu: default,
                    dialogue: default,
                    quest: default,
                    chat: default,
                    trade: default);
                string hiddenJson = hiddenPayload.ToJson();
                if (!string.Equals(hiddenJson, _lastNpcOverlayJson, StringComparison.Ordinal))
                {
                    _lastNpcOverlayJson = hiddenJson;
                    _overlayBridge.BroadcastJson(hiddenJson);
                }
                return;
            }

            OverlayNpcPrompt prompt = (_hasStagedOverlay && !suppressPrompts) ? _stagedOverlay.Prompt : default;
            OverlayNpcMenu menu = _hasStagedOverlay ? _stagedOverlay.Menu : default;
            OverlayNpcDialogue dialogue = _hasStagedOverlay ? _stagedOverlay.Dialogue : default;
            OverlayNpcQuest quest = _hasStagedOverlay ? _stagedOverlay.Quest : default;
            OverlayNpcChat chat = _hasStagedOverlay ? _stagedOverlay.Chat : default;
            OverlayNpcTrade trade = _hasStagedOverlay ? _stagedOverlay.Trade : default;

            bool streamAnchor = _hasStagedOverlay && _stagedHasAnchor && (!suppressPrompts || menu.Visible);
            int pxNorm = _stagedAnchorXNorm;
            int pyNorm = _stagedAnchorYNorm;

            if (!menu.Visible && WorldOverlayFeed.TryGetMenu(out OverlayNpcMenu worldMenu, out bool wmHasAnchor, out int wmX, out int wmY))
            {
                menu = worldMenu;
                prompt = default;
                streamAnchor = wmHasAnchor;
                if (wmHasAnchor)
                {
                    pxNorm = wmX;
                    pyNorm = wmY;
                }
            }
            else if (!suppressPrompts && !prompt.Visible && !menu.Visible && WorldOverlayFeed.TryGetPrompt(out OverlayNpcPrompt worldPrompt, out int wpX, out int wpY))
            {
                prompt = worldPrompt;
                streamAnchor = true;
                pxNorm = wpX;
                pyNorm = wpY;
            }

            _hasStagedOverlay = false;

            var finalPayload = new OverlayNpcSnapshot(
                isSandboxActive: true,
                prompt: prompt,
                menu: menu,
                dialogue: dialogue,
                quest: quest,
                chat: chat,
                trade: trade);

            string json = finalPayload.ToJson();
            if (!string.Equals(json, _lastNpcOverlayJson, StringComparison.Ordinal))
            {
                _lastNpcOverlayJson = json;
                _overlayBridge.BroadcastJson(json);
            }

            if (streamAnchor)
            {
                if (_lastPromptAnchorXNorm < 0 ||
                    pxNorm != _lastPromptAnchorXNorm ||
                    pyNorm != _lastPromptAnchorYNorm)
                {
                    _lastPromptAnchorXNorm = pxNorm;
                    _lastPromptAnchorYNorm = pyNorm;
                    _overlayBridge.BroadcastJson(OverlayNpcSnapshot.BuildAnchorJson(pxNorm, pyNorm));
                }
            }
            else if (_lastPromptAnchorXNorm >= 0)
            {
                _lastPromptAnchorXNorm = -1;
                _lastPromptAnchorYNorm = -1;
            }
        }

        private bool IsInteractiveDealOverlayActive =>
            IsPickingGive || IsPickingTrade || IsHagglingTrade || IsConfirmingAiTrade;

        private void HandleDealOverlayBack()
        {
            if (IsConfirmingAiTrade)
            {
                ClearPendingAiTrade();
                return;
            }

            if (IsHagglingTrade)
            {
                _isHagglingTrade = false;
                _isPickingTrade = _tradeChoices.Count > 0;
                return;
            }

            if (IsPickingTrade)
            {
                ClearTradeUiState();
                return;
            }

            if (IsPickingGive)
            {
                _isPickingGive = false;
                _giveChoices = Array.Empty<NpcGiveChoice>();
                _giveSelectedIndex = 0;
            }
        }

        private void DrainDealOverlayCommands()
        {
            if (!IsInteractiveDealOverlayActive || _overlayBridge == null)
            {
                return;
            }

            while (_overlayBridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd))
                {
                    continue;
                }

                if (!TryReadNpcCmdString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "back", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(action, "close", StringComparison.OrdinalIgnoreCase))
                {
                    HandleDealOverlayBack();
                    return;
                }

                int index = TryReadNpcCmdInt(cmd, "index", out int parsedIdx) ? parsedIdx : -1;
                int qty = TryReadNpcCmdInt(cmd, "quantity", out int parsedQty) ? Math.Max(1, parsedQty) : 1;

                if (string.Equals(action, "focus_give", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsPickingGive && index >= 0 && index < _giveChoices.Count)
                    {
                        _giveSelectedIndex = index;
                    }
                    continue;
                }

                if (string.Equals(action, "give", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsPickingGive && index >= 0 && index < _giveChoices.Count)
                    {
                        _giveSelectedIndex = index;
                        ExecuteGiveChoice(index, qty);
                    }
                    continue;
                }

                if (string.Equals(action, "give_cash", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsPickingGive && TryReadNpcCmdInt(cmd, "amount", out int cashAmt) && cashAmt > 0)
                    {
                        ExecuteGiveCustomCash(cashAmt);
                    }
                    continue;
                }

                if (string.Equals(action, "focus_trade", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsPickingTrade && index >= 0 && index < _tradeChoices.Count)
                    {
                        _tradeSelectedIndex = index;
                    }
                    continue;
                }

                if (string.Equals(action, "pick_trade", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsPickingTrade && index >= 0 && index < _tradeChoices.Count)
                    {
                        _tradeSelectedIndex = index;
                        BeginHaggleForTradeChoice(index, qty);
                    }
                    continue;
                }

                if (string.Equals(action, "haggle", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsHagglingTrade && index >= 0 && index < 4)
                    {
                        _haggleSelectedIndex = index;
                        ExecuteHaggleOption(index);
                    }
                    continue;
                }

                if (string.Equals(action, "ai_confirm", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsConfirmingAiTrade && (index == 0 || index == 1))
                    {
                        _aiTradeConfirmSelectedIndex = index;
                        ExecuteAiTradeConfirmOption(index);
                    }
                }
            }
        }

        private void SyncDealInteractiveCursor(long nowMs)
        {
            if (IsInteractiveDealOverlayActive && _overlayBridge != null && _overlayBridge.HasConnectedClients)
            {
                if (!_dealOverlaySession.WasOverlayOpen)
                {
                    _dealCursorCanvas.ResetInputState();
                    _dealOverlaySession.ResetCache();
                    _dealWaitAcceptRelease = true;
                }

                _dealOverlaySession.ApplyGameState(true);
                _dealCursorCanvas.BeginFrame(_dealWaitAcceptRelease, out _dealWaitAcceptRelease, useVirtualCursor: true);

                if (EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.FrontendPauseAlternate))
                {
                    HandleDealOverlayBack();
                    if (!IsInteractiveDealOverlayActive)
                    {
                        _dealOverlaySession.ApplyGameState(false);
                        _dealOverlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(true));
                        return;
                    }
                }

                float screenW = 1080f * Math.Max(1f, GTA.UI.Screen.AspectRatio);
                int cx = EvoVMath.ClampInt((int)Math.Round((_dealCursorCanvas.Cursor.X / screenW) * 10000f), 0, 10000);
                int cy = EvoVMath.ClampInt((int)Math.Round((_dealCursorCanvas.Cursor.Y / 1080f) * 10000f), 0, 10000);
                bool lbtn = _dealCursorCanvas.LeftPressed;
                bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)GTA.Control.CursorCancel);
                int wheel = _dealCursorCanvas.ScrollUp ? 120 : (_dealCursorCanvas.ScrollDown ? -120 : 0);

                _dealOverlaySession.SyncCursor(_overlayBridge, nowMs, cx, cy, lbtn, rbtn, wheel);
            }
            else if (_dealOverlaySession.WasOverlayOpen)
            {
                _dealOverlaySession.ApplyGameState(false);
                _dealOverlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(true));
                _dealWaitAcceptRelease = false;
            }
        }

        private static bool TryReadNpcCmdString(string json, string key, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key))
            {
                return false;
            }

            string needle = "\"" + key + "\"";
            int keyIdx = json.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (keyIdx < 0)
            {
                return false;
            }

            int colon = json.IndexOf(':', keyIdx + needle.Length);
            if (colon < 0)
            {
                return false;
            }

            int q1 = json.IndexOf('"', colon + 1);
            if (q1 < 0)
            {
                return false;
            }

            int q2 = json.IndexOf('"', q1 + 1);
            if (q2 < 0)
            {
                return false;
            }

            value = json.Substring(q1 + 1, q2 - q1 - 1);
            return true;
        }

        private static bool TryReadNpcCmdInt(string json, string key, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key))
            {
                return false;
            }

            string needle = "\"" + key + "\"";
            int keyIdx = json.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (keyIdx < 0)
            {
                return false;
            }

            int colon = json.IndexOf(':', keyIdx + needle.Length);
            if (colon < 0)
            {
                return false;
            }

            int i = colon + 1;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t'))
            {
                i++;
            }

            int start = i;
            if (i < json.Length && json[i] == '-')
            {
                i++;
            }

            while (i < json.Length && json[i] >= '0' && json[i] <= '9')
            {
                i++;
            }

            if (i <= start)
            {
                return false;
            }

            return int.TryParse(
                json.Substring(start, i - start),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);
        }

        private static bool TryProjectPedAnchor(Ped ped, out float canvasX, out float canvasY)
        {
            canvasX = 0f;
            canvasY = 0f;
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            try
            {
                Vector3 worldPos;
                try
                {
                    worldPos = ped.Bones[Bone.SkelSpine3].Position + new Vector3(0f, 0f, 0.22f);
                }
                catch
                {
                    worldPos = ped.Position + new Vector3(0f, 0f, 0.62f);
                }

                if (!EvoVNatives.TryWorld3DToScreen2D(worldPos.X, worldPos.Y, worldPos.Z, out float sx, out float sy))
                {
                    return false;
                }

                float screenW = 1080f * Math.Max(1f, LemonUI.Tools.GameScreen.AspectRatio);
                canvasX = sx * screenW;
                canvasY = sy * 1080f;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void UpdateTypingMode(Ped player)
        {
            if (_activePed == null || !_activePed.Exists() || !IsPedStillInteractableForOpenMenu(_activePed, player, extraRange: 1.5f))
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            ApplyInteractionSlowMo(true);

            // Disable all gameplay controls while typing so WASD/E/F/R/G/T never leak into GTA V
            for (int i = 0; i < AllControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(0, (int)AllControls[i], true);
            }
        }

        private void UpdateOpenMenu(Ped player)
        {
            Ped trackedPed = IsConfirmingAiTrade ? _pendingAiTradePed : _activePed;
            float extraRange = IsConfirmingAiTrade ? 2.5f : 0f;
            if (trackedPed == null || !trackedPed.Exists() || !IsPedStillInteractableForOpenMenu(trackedPed, player, extraRange))
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            ApplyInteractionSlowMo(true);

            // Disable conflicting weapon wheel / phone / pause controls while choosing a command
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Phone, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.SelectWeapon, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelNext, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelPrev, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPauseAlternate, true);

            // Allow closing with E when on foot (inside vehicle, [G] closes via HandleKeyDown so [E] stays horn)
            if (!player.IsInVehicle() && EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.Context))
            {
                CloseMenu(suppressCombat: false);
            }
        }


        private bool TryExecuteQuickSlot(int index)
        {
            if (index < 0 || index >= _activeMenuEntries.Count)
            {
                return false;
            }

            SelectMenuEntry(index);
            return true;
        }

        private void SelectMenuEntry(int index)
        {
            if (!IsOpen || index < 0 || index >= _activeMenuEntries.Count)
            {
                return;
            }

            NpcMenuEntry entry = _activeMenuEntries[index];
            if (entry.IsBack)
            {
                _activeMenuCategory = NpcMenuCategory.Root;
                RefreshVisibleMenuEntries();
                return;
            }

            if (entry.IsSubmenu)
            {
                _activeMenuCategory = entry.TargetCategory;
                RefreshVisibleMenuEntries();
                return;
            }

            ExecuteSelectedCommand(entry.Option);
        }

        private void ExecuteSelectedCommand(NpcCommandOption chosen)
        {
            if (!IsOpen)
            {
                return;
            }

            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists())
            {
                CloseMenu(suppressCombat: false);
                return;
            }
            if (chosen.Intent == NpcCommandIntent.Frisk)
            {
                NpcContextSnapshot friskSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);

                bool started = _tryBeginFrisk != null && _tryBeginFrisk(player, target, _lastNowMs);
                if (!started)
                {
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(friskSnap),
                        "Tidak ada barang lagi yang bisa digeledah.",
                        _lastNowMs,
                        "KOSONG",
                        false);
                }

                return;
            }

            if (chosen.Intent == NpcCommandIntent.RestrainToggle)
            {
                CloseMenu(suppressCombat: false);
                _tryToggleRestrain?.Invoke();
                return;
            }

            if (chosen.Intent == NpcCommandIntent.CarryBody)
            {
                CloseMenu(suppressCombat: false);
                _tryToggleCarry?.Invoke();
                return;
            }

            if (chosen.Intent == NpcCommandIntent.FreeChat)
            {
                _isTypingChat = true;
                _chatBuffer = string.Empty;
                return;
            }

            if (chosen.Intent == NpcCommandIntent.Trade)
            {
                OpenTradePicker(target, _activeSnapshot);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.SpendIntimateTime)
            {
                NpcContextSnapshot intimateSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);
                TryStartIntimateTime(target, intimateSnap, _lastNowMs);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.GiveOffer)
            {
                IReadOnlyList<NpcGiveChoice> choices = BuildGiveChoices();
                if (choices.Count == 0)
                {
                    string speaker = NpcInteractionLabels.FormatSpeakerTitle(_activeSnapshot);
                    _ui.ShowDialogue(speaker, "Tas dan uang tunaimu sedang kosong.", _lastNowMs, "TAS KOSONG", false);
                    CloseMenu(suppressCombat: false);
                    return;
                }

                _giveChoices = choices;
                _giveSelectedIndex = 0;
                _isPickingGive = true;
                return;
            }

            if (chosen.Intent == NpcCommandIntent.SaveContact)
            {
                NpcContextSnapshot saveSnap = BuildContextSnapshot(target, player);
                bool saved = SavePedAsPhoneContact(target, saveSnap, pushWelcomeSms: true);
                string speaker = NpcInteractionLabels.FormatSpeakerTitle(saveSnap);
                _ui.ShowDialogue(
                    speaker,
                    saved ? "Oke, nomor saya sudah masuk HP kamu. Hubungi kapan saja!" : "HP tidak tersedia saat ini.",
                    _lastNowMs,
                    saved ? "KONTAK DISIMPAN" : null,
                    false);
                CloseMenu(suppressCombat: false);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.CancelQuest)
            {
                if (_activeQuest != null && _activeQuest.GiverPedHandle == target.Handle)
                {
                    NpcContextSnapshot cancelSnap = BuildContextSnapshot(target, player);
                    _activeQuest = null;
                    int curTrust = _trustByPedHandle.TryGetValue(target.Handle, out int et) ? et : 0;
                    _trustByPedHandle[target.Handle] = NpcInteractionEngine.ClampTrust(curTrust - 5);
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(cancelSnap),
                        "Yah, tidak apa-apa kalau kamu lagi sibuk. Lain kali saja ya.",
                        _lastNowMs,
                        "MISI DIBATALKAN",
                        true);
                }

                CloseMenu(suppressCombat: false);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.AskForJob)
            {
                NpcContextSnapshot jobSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);

                if (_activeQuest != null)
                {
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(jobSnap),
                        "Selesaikan dulu misi yang sedang kamu jalankan ya.",
                        _lastNowMs,
                        null,
                        false);
                    return;
                }

                bool aiReady = _config != null && _config.EnableAiNpcChat &&
                    NpcAiChatEngine.FormatProviderBadge(_config.EnableAiNpcChat, _config.AiProvider, _config.AiApiKey)
                        .StartsWith("AI:", StringComparison.OrdinalIgnoreCase);

                if (aiReady)
                {
                    IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);
                    string prompt = "[AKSI PEMAIN] Pemain bertanya apakah kamu butuh bantuan atau ada misi spontan kecil yang bisa dikerjakan. Tawarkan 1 misi (action OFFER_QUEST) yang sesuai situasi & identitasmu.";
                    Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, jobSnap, historyCopy, prompt, _rng.Next(0, 100));
                    _pendingAi = new PendingAiRequest
                    {
                        TargetPed = target,
                        Snapshot = jobSnap,
                        PlayerMessage = "Ada yang bisa saya bantu?",
                        Task = task
                    };
                }
                else
                {
                    NpcQuestOffer offer = NpcInteractionEngine.GenerateOfflineQuestOffer(jobSnap, _rng.Next(0, 100));
                    string offerReply = offer.RewardCash > 0
                        ? $"Kebetulan banget! {offer.Description}. Kalau beres saya kasih ${offer.RewardCash}."
                        : $"Lagi kepepet banget nih... {offer.Description}. Kalau kamu bantu, saya nggak bakal lupa jasamu!";
                    var jobOutcome = new NpcInteractionOutcome(
                        offerReply,
                        "GENERIC_YES",
                        NpcCommandIntent.OfferQuest,
                        trustDelta: 2,
                        updatedMood: NpcMood.Friendly,
                        questOffer: offer);
                    ApplyOutcome(target, player, jobSnap, jobOutcome, isHostileCommand: false, usedLiveAi: false);
                }

                return;
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            if (chosen.Intent == NpcCommandIntent.Intimidate &&
                _zoneHeatTracker != null &&
                _zoneHeatTracker.IsGlobalCooldownActive(_lastNowMs, out long remMs))
            {
                int sec = Math.Max(1, (int)Math.Ceiling(remMs / 1000.0));
                _ui.ShowDialogue("EvoV", $"Tunggu {sec} detik sebelum mengancam target lain.", _lastNowMs, "COOLDOWN", isHostile: false);
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(snapshot, chosen.Intent, _rng.Next(0, 100));

            ApplyOutcome(target, player, snapshot, outcome, chosen.IsHostile, usedLiveAi: false, isIntimidateAction: chosen.Intent == NpcCommandIntent.Intimidate);
            CloseMenu(suppressCombat: false);
        }

        private IReadOnlyList<NpcGiveChoice> BuildGiveChoices()
        {
            var list = new List<NpcGiveChoice>(16);
            if (_inventoryService == null)
            {
                return list;
            }

            int cash = _inventoryService.GetCashTotal();
            if (cash >= 20)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $20", amount: 20));
            }

            if (cash >= 50)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $50", amount: 50));
            }

            if (cash >= 200)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $200", amount: 200));
            }

            if (cash >= 500)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $500", amount: 500));
            }

            InventoryData inv = _inventoryService.Inventory;
            ItemDefCatalog catalog = _inventoryService.Catalog;
            if (inv?.Items == null || inv.Items.Count == 0)
            {
                return list;
            }

            // Pass 1: consumables first (water, burger, snack, bandage, medkit, etc.)
            AddGiveItemsByFilter(list, inv.Items, catalog, pass: 0);
            // Pass 2: general items & ammo (non-consumable, non-weapon, non-money)
            AddGiveItemsByFilter(list, inv.Items, catalog, pass: 1);
            // Pass 3: unequipped weapons
            AddGiveItemsByFilter(list, inv.Items, catalog, pass: 2);

            return list;
        }

        private void AddGiveItemsByFilter(
            List<NpcGiveChoice> targetList,
            List<InventoryItem> items,
            ItemDefCatalog catalog,
            int pass)
        {
            for (int i = 0; i < items.Count && targetList.Count < 64; i++)
            {
                InventoryItem item = items[i];
                if (item == null || item.Amount <= 0 || string.IsNullOrWhiteSpace(item.DefName))
                {
                    continue;
                }

                if (ItemDef.IsMoneyName(item.DefName))
                {
                    continue;
                }

                if (_inventoryService.IsSlotEquipped(item.Slot))
                {
                    continue;
                }

                ItemDef def = null;
                catalog?.TryGet(item.DefName, out def);
                bool isConsumable = def != null && string.Equals(def.Type, ItemDef.TypeConsumable, StringComparison.OrdinalIgnoreCase);
                bool isWeapon = def != null && string.Equals(def.Type, ItemDef.TypeWeapon, StringComparison.OrdinalIgnoreCase);

                if (pass == 0 && !isConsumable)
                {
                    continue;
                }

                if (pass == 1 && (isConsumable || isWeapon))
                {
                    continue;
                }

                if (pass == 2 && !isWeapon)
                {
                    continue;
                }

                string label = (def != null && !string.IsNullOrWhiteSpace(def.Label)) ? def.Label : item.DefName;
                string display = $"{label} (x{item.Amount})";
                int heal = def != null ? Math.Max(def.HealAmount, def.HungerAmount > 0 ? 15 : 0) : 0;
                targetList.Add(new NpcGiveChoice(false, item.Slot, item.DefName, display, 1, heal));
            }
        }

        private void ExecuteGiveCustomCash(int amount)
        {
            if (!IsPickingGive || _inventoryService == null)
            {
                return;
            }

            int cash = _inventoryService.GetCashTotal();
            int safeAmount = Math.Max(0, Math.Min(cash, amount));
            if (safeAmount <= 0)
            {
                return;
            }

            var customChoice = new NpcGiveChoice(
                isCash: true,
                slot: -1,
                defName: ItemDef.NameCash,
                label: $"Beri Uang ${safeAmount}",
                amount: safeAmount);
            ExecuteGiveResolvedChoice(customChoice, safeAmount);
        }

        private void ExecuteGiveChoice(int index, int requestedQty = 1)
        {
            if (!IsPickingGive || index < 0 || index >= _giveChoices.Count)
            {
                return;
            }

            NpcGiveChoice choice = _giveChoices[index];
            int qty = choice.IsCash ? choice.Amount : Math.Max(1, requestedQty);
            ExecuteGiveResolvedChoice(choice, qty);
        }

        private void ExecuteGiveResolvedChoice(NpcGiveChoice choice, int qty)
        {
            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists() || _inventoryService == null)
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            int actualQty = Math.Max(1, qty);
            if (!choice.IsCash)
            {
                NpcContextSnapshot preSnap = BuildContextSnapshot(target, player);
                Dictionary<string, int> npcPocket = GetOrInitNpcInventory(target.Handle, preSnap.ModelHash, preSnap.Archetype, preSnap.SocioTier);
                float unitW = ResolveItemUnitWeightGrams(choice.DefName);
                int maxNpcAccept = NpcTradeEvaluator.ComputeMaxNpcPocketAddQty(
                    npcPocket,
                    choice.DefName,
                    unitW,
                    ResolveItemUnitWeightGrams,
                    actualQty);
                if (maxNpcAccept <= 0)
                {
                    string spk = NpcInteractionLabels.FormatSpeakerTitle(preSnap);
                    _ui.ShowDialogue(spk, "Saku NPC penuh, tidak muat menerima barang lagi.", _lastNowMs, "SAKU PENUH", false);
                    return;
                }

                actualQty = Math.Min(actualQty, maxNpcAccept);
            }

            bool transferred = choice.IsCash
                ? _inventoryService.ApplyCashDelta(-actualQty, "give-npc-cash")
                : _inventoryService.TransferSlotToNpc(choice.Slot, actualQty);

            if (!transferred)
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcGiveChoice effectiveChoice = new NpcGiveChoice(
                choice.IsCash,
                choice.Slot,
                choice.DefName,
                choice.Label,
                actualQty,
                choice.HealAmount);

            // If player gave cash, add it to the ped's pocket; if item, add to NPC's own inventory and heal if consumable.
            try
            {
                if (effectiveChoice.IsCash)
                {
                    int pedMoney = EvoVNatives.GetPedMoney(target.Handle);
                    EvoVNatives.SetPedMoney(target.Handle, pedMoney + effectiveChoice.Amount);
                    if (_assignedTasksByPedHandle.TryGetValue(target.Handle, out NpcAssignedTaskRecord taskRec))
                    {
                        taskRec.PaidSoFar += effectiveChoice.Amount;
                    }
                }
                else
                {
                    NpcContextSnapshot postSnap = BuildContextSnapshot(target, player);
                    Dictionary<string, int> pocket = GetOrInitNpcInventory(target.Handle, postSnap.ModelHash, postSnap.Archetype, postSnap.SocioTier);
                    pocket[effectiveChoice.DefName] = (pocket.TryGetValue(effectiveChoice.DefName, out int curQty) ? curQty : 0) + effectiveChoice.Amount;

                    if (effectiveChoice.HealAmount > 0 && target.Health < target.MaxHealth)
                    {
                        int totalHeal = Math.Min(target.MaxHealth - target.Health, effectiveChoice.HealAmount * effectiveChoice.Amount);
                        target.Health = Math.Min(target.MaxHealth, target.Health + totalHeal);
                    }
                }
            }
            catch
            {
                // Non-fatal
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            int totalGiftValue = effectiveChoice.IsCash
                ? effectiveChoice.Amount
                : NpcTradeEvaluator.GetBaseItemPrice(effectiveChoice.DefName) * effectiveChoice.Amount;
            ApplyGiftTrustGain(target.Handle, totalGiftValue);
            ApplyGiftAffectionBonus(target, snapshot, effectiveChoice.IsCash, effectiveChoice.Amount);
            IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);
            string cleanItemLabel = effectiveChoice.Label;
            int parenIdx = cleanItemLabel.IndexOf(" (x", StringComparison.Ordinal);
            if (!effectiveChoice.IsCash && parenIdx > 0)
            {
                cleanItemLabel = cleanItemLabel.Substring(0, parenIdx);
            }

            CloseMenu(suppressCombat: false);

            if (TryAdvanceQuestFromGift(target, player, effectiveChoice))
            {
                return;
            }

            try
            {
                EvoVNatives.TaskStandStill(target.Handle, 6500);
                EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 6500);
            }
            catch
            {
                // Non-fatal
            }

            string eventPrompt = NpcAiChatEngine.BuildGiftEventPromptMessage(cleanItemLabel, effectiveChoice.Amount, effectiveChoice.IsCash);
            bool aiReady = _config != null && _config.EnableAiNpcChat &&
                NpcAiChatEngine.FormatProviderBadge(_config.EnableAiNpcChat, _config.AiProvider, _config.AiApiKey)
                    .StartsWith("AI:", StringComparison.OrdinalIgnoreCase);

            if (aiReady)
            {
                int roll = _rng.Next(0, 100);
                Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, snapshot, historyCopy, eventPrompt, roll);
                _pendingAi = new PendingAiRequest
                {
                    TargetPed = target,
                    Snapshot = snapshot,
                    PlayerMessage = effectiveChoice.IsCash ? $"Memberi ${effectiveChoice.Amount}" : $"Memberi {effectiveChoice.Amount}x {cleanItemLabel}",
                    Task = task
                };
            }
            else
            {
                NpcInteractionOutcome offlineGift = NpcAiChatEngine.EvaluateOfflineGiftReaction(snapshot, cleanItemLabel, effectiveChoice.Amount, effectiveChoice.IsCash);
                // Prevent duplicate trust gain from offline reaction since ApplyGiftTrustGain already handled diminishing-return trust
                var throttledOutcome = new NpcInteractionOutcome(
                    offlineGift.ReplyText,
                    offlineGift.SpeechName,
                    offlineGift.ResolvedAction,
                    offlineGift.CashHandedOver,
                    trustDelta: 0,
                    offlineGift.UpdatedMood,
                    offlineGift.GiftItemDefName,
                    offlineGift.GiftItemAmount,
                    offlineGift.MemoryNote,
                    offlineGift.QuestOffer,
                    offlineGift.AssignedTask,
                    offlineGift.TradeProposal,
                    offlineGift.AffectionDelta,
                    offlineGift.RelationshipStageOverride);
                AppendHistory(target.Handle, effectiveChoice.IsCash ? $"Memberi ${effectiveChoice.Amount}" : $"Memberi {effectiveChoice.Amount}x {cleanItemLabel}", throttledOutcome.ReplyText);
                ApplyOutcome(target, player, snapshot, throttledOutcome, isHostileCommand: false, usedLiveAi: false);
            }
        }
    }
}
