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
            => EvoV.Overlay.OverlayHudSnapshot.TryReadJsonString(json, key, out value);

        private static bool TryReadNpcCmdInt(string json, string key, out int value)
            => EvoV.Overlay.OverlayHudSnapshot.TryReadJsonInt(json, key, out value);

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

    }
}
