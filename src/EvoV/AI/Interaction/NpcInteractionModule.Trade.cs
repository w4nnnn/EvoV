using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using EvoV.GameBridge;
using EvoV.Inventory;
using GTA;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        private bool _isPickingTrade;
        private IReadOnlyList<NpcTradeChoice> _tradeChoices = Array.Empty<NpcTradeChoice>();
        private int _tradeSelectedIndex;

        private bool _isHagglingTrade;
        private NpcTradeChoice _activeTradeChoice;
        private int _activeTradeCurrentPrice;
        private int _activeTradePatience;
        private int _haggleSelectedIndex;

        private NpcTradeProposal? _pendingAiTrade;
        private Ped _pendingAiTradePed;
        private NpcContextSnapshot _pendingAiTradeSnapshot;
        private int _aiTradeConfirmSelectedIndex;

        // Per-ped anti-exploit runtime caches (cleared on sandbox enter/exit & pruned on despawn)
        private readonly Dictionary<int, int> _npcTransferSpentByPedHandle = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _tradeTrustEarnedByPedHandle = new Dictionary<int, int>();
        private readonly Dictionary<int, long> _lastTradeTrustMsByPedHandle = new Dictionary<int, long>();
        private readonly Dictionary<int, long> _tradeLockoutUntilMsByPedHandle = new Dictionary<int, long>();

        private void ClearTradeRuntimeCaches()
        {
            _npcTransferSpentByPedHandle.Clear();
            _tradeTrustEarnedByPedHandle.Clear();
            _lastTradeTrustMsByPedHandle.Clear();
            _tradeLockoutUntilMsByPedHandle.Clear();
        }

        private void PruneTradeRuntimeCaches(int activeHandle, int pendingHandle)
        {
            PruneStaleHandles(_npcTransferSpentByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_tradeTrustEarnedByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_lastTradeTrustMsByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_tradeLockoutUntilMsByPedHandle, activeHandle, pendingHandle);
        }

        private int GetNpcTransferSpent(int pedHandle)
        {
            return _npcTransferSpentByPedHandle.TryGetValue(pedHandle, out int spent) ? Math.Max(0, spent) : 0;
        }

        private bool IsPedTradeLockedOut(int pedHandle)
        {
            return _tradeLockoutUntilMsByPedHandle.TryGetValue(pedHandle, out long untilMs) &&
                   NpcTradeEvaluator.IsTradeLockedOut(untilMs, _lastNowMs);
        }

        private void SetPedTradeLockout(int pedHandle)
        {
            _tradeLockoutUntilMsByPedHandle[pedHandle] = _lastNowMs + NpcTradeEvaluator.TradeLockoutDurationMs;
        }

        private int ApplyTradeTrustGain(int pedHandle, int dealPrice)
        {
            int priorEarned = _tradeTrustEarnedByPedHandle.TryGetValue(pedHandle, out int e) ? e : 0;
            long lastMs = _lastTradeTrustMsByPedHandle.TryGetValue(pedHandle, out long t) ? t : 0L;
            int gain = NpcTradeEvaluator.ComputeTradeTrustGain(dealPrice, priorEarned, lastMs, _lastNowMs);
            if (gain > 0)
            {
                int curTrust = _trustByPedHandle.TryGetValue(pedHandle, out int tr) ? tr : 0;
                _trustByPedHandle[pedHandle] = NpcInteractionEngine.ClampTrust(curTrust + gain);
                _tradeTrustEarnedByPedHandle[pedHandle] = priorEarned + gain;
                _lastTradeTrustMsByPedHandle[pedHandle] = _lastNowMs;
            }

            return gain;
        }

        public bool IsPickingTrade => _isPickingTrade && _activePed != null && _activeSnapshot != null && _tradeChoices.Count > 0;

        public bool IsHagglingTrade => _isHagglingTrade && _activePed != null && _activeSnapshot != null;

        public bool IsConfirmingAiTrade =>
            _pendingAiTrade.HasValue &&
            _pendingAiTrade.Value.HasProposal &&
            _pendingAiTradePed != null &&
            _pendingAiTradePed.Exists();

        private void ClearTradeUiState()
        {
            _isPickingTrade = false;
            _tradeChoices = Array.Empty<NpcTradeChoice>();
            _tradeSelectedIndex = 0;

            _isHagglingTrade = false;
            _activeTradeChoice = default;
            _activeTradeCurrentPrice = 0;
            _activeTradePatience = 0;
            _haggleSelectedIndex = 0;
        }

        private void ClearPendingAiTrade()
        {
            _pendingAiTrade = null;
            _pendingAiTradePed = null;
            _pendingAiTradeSnapshot = null;
            _aiTradeConfirmSelectedIndex = 0;
        }

        private string BuildPlayerInventorySummaryForAi()
        {
            if (_inventoryService == null || _inventoryService.Inventory == null)
            {
                return string.Empty;
            }

            var pairs = new List<KeyValuePair<string, int>>(10);
            InventoryData inv = _inventoryService.Inventory;
            for (int i = 0; i < inv.Items.Count; i++)
            {
                InventoryItem item = inv.Items[i];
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

                pairs.Add(new KeyValuePair<string, int>(item.DefName, item.Amount));
            }

            return NpcAiChatEngine.FormatInventorySummary(pairs, maxEntries: 8);
        }

        private void OpenTradePicker(Ped target, NpcContextSnapshot snapshot)
        {
            ClearPendingAiTrade();
            if (target != null && target.Exists() && IsPedTradeLockedOut(target.Handle))
            {
                string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
                _ui.ShowDialogue(speaker, "Saya lagi malas transaksi sama kamu, coba lagi nanti.", _lastNowMs, "COOLDOWN", false);
                CloseMenu(suppressCombat: false);
                return;
            }

            IReadOnlyList<NpcTradeChoice> choices = BuildTradeChoices(target, snapshot);
            if (choices.Count == 0)
            {
                string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
                _ui.ShowDialogue(speaker, "Tidak ada barang yang bisa diperdagangkan saat ini.", _lastNowMs, "KOSONG", false);
                CloseMenu(suppressCombat: false);
                return;
            }

            _tradeChoices = choices;
            _tradeSelectedIndex = 0;
            _isPickingTrade = true;
            _isHagglingTrade = false;
        }

        private IReadOnlyList<NpcTradeChoice> BuildTradeChoices(Ped target, NpcContextSnapshot snapshot)
        {
            var list = new List<NpcTradeChoice>(6);
            if (target == null || !target.Exists() || snapshot == null)
            {
                return list;
            }

            // 1. Items in NPC pocket that player can BUY (NPC sells their items)
            Dictionary<string, int> pocket = GetOrInitNpcInventory(target.Handle, snapshot.ModelHash, snapshot.Archetype);
            foreach (KeyValuePair<string, int> kv in pocket)
            {
                if (list.Count >= 4)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0)
                {
                    continue;
                }

                NpcTradeBounds bounds = NpcTradeEvaluator.ComputeTradeBounds(
                    NpcTradeDirection.PlayerBuysFromNpc,
                    kv.Key,
                    1,
                    snapshot);

                string label = ResolveItemDisplayLabel(kv.Key);
                list.Add(new NpcTradeChoice(
                    NpcTradeDirection.PlayerBuysFromNpc,
                    playerSlot: -1,
                    kv.Key,
                    label,
                    kv.Value,
                    bounds.OpeningPrice,
                    bounds.MinAcceptablePrice,
                    bounds.MaxAcceptablePrice,
                    bounds.MaxPatience,
                    bounds.IsIllegalItem,
                    bounds.SuggestedPaymentMethod));
            }

            // 2. Items in player inventory that player can SELL to NPC
            if (_inventoryService != null && _inventoryService.Inventory != null)
            {
                InventoryData inv = _inventoryService.Inventory;
                var addedSellDefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < inv.Items.Count && list.Count < 8; i++)
                {
                    InventoryItem item = inv.Items[i];
                    if (item == null || item.Amount <= 0 || string.IsNullOrWhiteSpace(item.DefName))
                    {
                        continue;
                    }

                    if (ItemDef.IsMoneyName(item.DefName) || _inventoryService.IsSlotEquipped(item.Slot))
                    {
                        continue;
                    }

                    if (!addedSellDefs.Add(item.DefName))
                    {
                        continue;
                    }

                    NpcTradeBounds bounds = NpcTradeEvaluator.ComputeTradeBounds(
                        NpcTradeDirection.PlayerSellsToNpc,
                        item.DefName,
                        1,
                        snapshot);

                    string label = ResolveItemDisplayLabel(item.DefName);
                    list.Add(new NpcTradeChoice(
                        NpcTradeDirection.PlayerSellsToNpc,
                        playerSlot: item.Slot,
                        item.DefName,
                        label,
                        item.Amount,
                        bounds.OpeningPrice,
                        bounds.MinAcceptablePrice,
                        bounds.MaxAcceptablePrice,
                        bounds.MaxPatience,
                        bounds.IsIllegalItem,
                        bounds.SuggestedPaymentMethod));
                }
            }

            return list;
        }

        private string ResolveItemDisplayLabel(string defName)
        {
            if (_inventoryService != null &&
                _inventoryService.Catalog != null &&
                _inventoryService.Catalog.TryGet(defName, out ItemDef def) &&
                def != null &&
                !string.IsNullOrWhiteSpace(def.Label))
            {
                return def.Label;
            }

            return NpcInteractionEngine.FormatQuestItemLabel(defName);
        }

        private bool HandleTradePickerKeyDown(Keys key)
        {
            int count = _tradeChoices.Count;
            switch (key)
            {
                case Keys.Up:
                    _tradeSelectedIndex = (_tradeSelectedIndex - 1 + count) % count;
                    return true;

                case Keys.Down:
                    _tradeSelectedIndex = (_tradeSelectedIndex + 1) % count;
                    return true;

                case Keys.Enter:
                    BeginHaggleForTradeChoice(_tradeSelectedIndex);
                    return true;

                case Keys.D1:
                case Keys.NumPad1:
                    return TryPickTradeSlot(0);
                case Keys.D2:
                case Keys.NumPad2:
                    return TryPickTradeSlot(1);
                case Keys.D3:
                case Keys.NumPad3:
                    return TryPickTradeSlot(2);
                case Keys.D4:
                case Keys.NumPad4:
                    return TryPickTradeSlot(3);
                case Keys.D5:
                case Keys.NumPad5:
                    return TryPickTradeSlot(4);
                case Keys.D6:
                case Keys.NumPad6:
                    return TryPickTradeSlot(5);

                case Keys.Escape:
                case Keys.Back:
                    ClearTradeUiState();
                    return true;

                default:
                    return false;
            }
        }

        private bool TryPickTradeSlot(int index)
        {
            if (index < 0 || index >= _tradeChoices.Count)
            {
                return false;
            }

            BeginHaggleForTradeChoice(index);
            return true;
        }

        private void BeginHaggleForTradeChoice(int index)
        {
            if (!IsPickingTrade || index < 0 || index >= _tradeChoices.Count)
            {
                return;
            }

            NpcTradeChoice ch = _tradeChoices[index];
            _isPickingTrade = false;
            _isHagglingTrade = true;
            _activeTradeChoice = ch;
            _activeTradeCurrentPrice = ch.OpeningPrice;
            _activeTradePatience = ch.MaxPatience;
            _haggleSelectedIndex = 0;
        }

        private bool HandleTradeHaggleKeyDown(Keys key)
        {
            const int HaggleOptionCount = 4;
            switch (key)
            {
                case Keys.Up:
                    _haggleSelectedIndex = (_haggleSelectedIndex - 1 + HaggleOptionCount) % HaggleOptionCount;
                    return true;

                case Keys.Down:
                    _haggleSelectedIndex = (_haggleSelectedIndex + 1) % HaggleOptionCount;
                    return true;

                case Keys.Enter:
                    ExecuteHaggleOption(_haggleSelectedIndex);
                    return true;

                case Keys.D1:
                case Keys.NumPad1:
                    ExecuteHaggleOption(0);
                    return true;
                case Keys.D2:
                case Keys.NumPad2:
                    ExecuteHaggleOption(1);
                    return true;
                case Keys.D3:
                case Keys.NumPad3:
                    ExecuteHaggleOption(2);
                    return true;
                case Keys.D4:
                case Keys.NumPad4:
                    ExecuteHaggleOption(3);
                    return true;

                case Keys.Escape:
                case Keys.Back:
                    _isHagglingTrade = false;
                    _isPickingTrade = _tradeChoices.Count > 0;
                    return true;

                default:
                    return false;
            }
        }

        private void ExecuteHaggleOption(int optionIndex)
        {
            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            NpcContextSnapshot snapshot = _activeSnapshot;
            if (player == null || !player.Exists() || target == null || !target.Exists() || snapshot == null)
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcTradeChoice choice = _activeTradeChoice;
            string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);

            if (optionIndex == 0)
            {
                // Accept current price immediately (still check role legality!)
                NpcTradeHaggleResult acceptCheck = NpcTradeEvaluator.EvaluateHaggleOffer(
                    choice.Direction,
                    choice.ItemDefName,
                    1,
                    _activeTradeCurrentPrice,
                    _activeTradeCurrentPrice,
                    _activeTradePatience,
                    snapshot);

                if (acceptCheck.Status == NpcTradeStatus.Rejected)
                {
                    ApplyHaggleRejection(target, player, snapshot, acceptCheck);
                    return;
                }

                CloseMenu(suppressCombat: false);
                ExecuteAtomicTrade(
                    target,
                    player,
                    snapshot,
                    choice.Direction,
                    choice.ItemDefName,
                    1,
                    _activeTradeCurrentPrice,
                    choice.PlayerSlot);
                return;
            }

            if (optionIndex == 3)
            {
                // Hand off to FreeChat AI with a pre-filled negotiation starter
                int suggested = choice.Direction == NpcTradeDirection.PlayerBuysFromNpc
                    ? Math.Max(1, (int)Math.Round(_activeTradeCurrentPrice * 0.85))
                    : Math.Max(1, (int)Math.Round(_activeTradeCurrentPrice * 1.15));
                string verb = choice.Direction == NpcTradeDirection.PlayerBuysFromNpc ? "beli" : "jual";
                ClearTradeUiState();
                _isTypingChat = true;
                _chatBuffer = $"Boleh {verb} {choice.ItemLabel} di harga ${suggested}?";
                return;
            }

            // Option 1 = gentle haggle (±12%), Option 2 = aggressive haggle (±28%)
            double pct = optionIndex == 1 ? 0.12 : 0.28;
            int proposed = choice.Direction == NpcTradeDirection.PlayerBuysFromNpc
                ? Math.Max(1, (int)Math.Round(_activeTradeCurrentPrice * (1.0 - pct)))
                : Math.Max(1, (int)Math.Round(_activeTradeCurrentPrice * (1.0 + pct)));

            NpcTradeHaggleResult res = NpcTradeEvaluator.EvaluateHaggleOffer(
                choice.Direction,
                choice.ItemDefName,
                1,
                proposed,
                _activeTradeCurrentPrice,
                _activeTradePatience,
                snapshot);

            if (res.TrustDelta != 0 && res.Status != NpcTradeStatus.Accepted)
            {
                int cur = _trustByPedHandle.TryGetValue(target.Handle, out int t) ? t : 0;
                _trustByPedHandle[target.Handle] = NpcInteractionEngine.ClampTrust(cur + res.TrustDelta);
            }

            if (res.UpdatedMood.HasValue)
            {
                _moodByPedHandle[target.Handle] = res.UpdatedMood.Value;
            }

            if (res.Status == NpcTradeStatus.Accepted)
            {
                _ui.ShowDialogue(speaker, res.ReplyText, _lastNowMs, "DEAL $" + res.CounterOrAgreedPrice.ToString("N0", CultureInfo.InvariantCulture), false);
                CloseMenu(suppressCombat: false);
                ExecuteAtomicTrade(
                    target,
                    player,
                    snapshot,
                    choice.Direction,
                    choice.ItemDefName,
                    1,
                    res.CounterOrAgreedPrice,
                    choice.PlayerSlot);
                return;
            }

            if (res.Status == NpcTradeStatus.Rejected)
            {
                ApplyHaggleRejection(target, player, snapshot, res);
                return;
            }

            // Counter-offer: stay in haggle card with updated price & remaining patience
            _activeTradeCurrentPrice = res.CounterOrAgreedPrice;
            _activeTradePatience = res.PatienceRemaining;
            _ui.ShowDialogue(
                speaker,
                res.ReplyText,
                _lastNowMs,
                $"TAWAR BALIK ${res.CounterOrAgreedPrice.ToString("N0", CultureInfo.InvariantCulture)}",
                false);
        }

        private void ApplyHaggleRejection(Ped target, Ped player, NpcContextSnapshot snapshot, NpcTradeHaggleResult res)
        {
            if (target != null && target.Exists())
            {
                SetPedTradeLockout(target.Handle);
            }

            string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
            _ui.ShowDialogue(speaker, res.ReplyText, _lastNowMs, res.ShouldCallPolice ? "ILEGAL!" : "BATAL", isHostile: res.ShouldCallPolice || res.ShouldAttack);
            CloseMenu(suppressCombat: false);

            if (res.ShouldCallPolice)
            {
                ApplyPhysicalAction(target, player, snapshot, NpcCommandIntent.CallPolice);
            }
            else if (res.ShouldAttack)
            {
                ApplyPhysicalAction(target, player, snapshot, NpcCommandIntent.Attack);
            }
        }

        private bool HandleAiTradeConfirmKeyDown(Keys key)
        {
            if (!IsConfirmingAiTrade)
            {
                return false;
            }

            switch (key)
            {
                case Keys.Up:
                case Keys.Down:
                    _aiTradeConfirmSelectedIndex = 1 - _aiTradeConfirmSelectedIndex;
                    return true;

                case Keys.Enter:
                    ExecuteAiTradeConfirmOption(_aiTradeConfirmSelectedIndex);
                    return true;

                case Keys.D1:
                case Keys.NumPad1:
                    ExecuteAiTradeConfirmOption(0);
                    return true;

                case Keys.D2:
                case Keys.NumPad2:
                    ExecuteAiTradeConfirmOption(1);
                    return true;

                case Keys.Escape:
                case Keys.Back:
                    ClearPendingAiTrade();
                    return true;

                default:
                    return false;
            }
        }

        private void ExecuteAiTradeConfirmOption(int optionIndex)
        {
            if (!IsConfirmingAiTrade)
            {
                ClearPendingAiTrade();
                return;
            }

            Ped player = Game.Player?.Character;
            Ped target = _pendingAiTradePed;
            NpcContextSnapshot snapshot = _pendingAiTradeSnapshot;
            NpcTradeProposal proposal = _pendingAiTrade.Value;
            ClearPendingAiTrade();

            if (player == null || !player.Exists() || target == null || !target.Exists())
            {
                return;
            }

            if (optionIndex == 0)
            {
                ExecuteAtomicTrade(
                    target,
                    player,
                    snapshot,
                    proposal.Direction,
                    proposal.ItemDefName,
                    proposal.Quantity,
                    proposal.Price);
            }
            else
            {
                // Re-open chat with this NPC to continue haggling
                OpenMenuForPed(target, player);
                if (_activePed != null && _activePed.Handle == target.Handle)
                {
                    _isTypingChat = true;
                    _chatBuffer = string.Empty;
                }
            }
        }

        private string TryHandleIncomingAiTradeProposal(Ped target, NpcContextSnapshot snapshot, NpcTradeProposal proposal)
        {
            if (!proposal.HasProposal)
            {
                return null;
            }

            if (proposal.Status == NpcTradeStatus.Rejected)
            {
                if (target != null && target.Exists())
                {
                    SetPedTradeLockout(target.Handle);
                }

                ClearPendingAiTrade();
                return "TAWARAN DITOLAK";
            }

            if (target != null && target.Exists() && IsPedTradeLockedOut(target.Handle))
            {
                ClearPendingAiTrade();
                return "DAGANG DITOLAK";
            }

            _pendingAiTrade = proposal;
            _pendingAiTradePed = target;
            _pendingAiTradeSnapshot = snapshot;
            _aiTradeConfirmSelectedIndex = 0;

            string dirTag = proposal.Direction == NpcTradeDirection.PlayerBuysFromNpc ? "BELI" : "JUAL";
            return $"{dirTag} ${proposal.Price.ToString("N0", CultureInfo.InvariantCulture)} | ENTER DEAL";
        }

        private bool PlayerHasPhoneItem()
        {
            if (_inventoryService == null || _inventoryService.Inventory == null)
            {
                return false;
            }

            InventoryData inv = _inventoryService.Inventory;
            for (int i = 0; i < inv.Items.Count; i++)
            {
                InventoryItem item = inv.Items[i];
                if (item != null &&
                    item.Amount > 0 &&
                    string.Equals(item.DefName, "phone", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private bool ExecuteAtomicTrade(
            Ped target,
            Ped player,
            NpcContextSnapshot snapshot,
            NpcTradeDirection direction,
            string itemDefName,
            int quantity,
            int price,
            int preferredPlayerSlot = -1)
        {
            if (_inventoryService == null || target == null || !target.Exists() || player == null || !player.Exists())
            {
                return false;
            }

            string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
            string npcShortName = snapshot != null && !string.IsNullOrWhiteSpace(snapshot.NpcName) ? snapshot.NpcName : "Warga";
            string itemLabel = ResolveItemDisplayLabel(itemDefName);
            int safeQty = Math.Max(1, quantity);
            int safePrice = Math.Max(1, price);

            if (IsPedTradeLockedOut(target.Handle))
            {
                _ui.ShowDialogue(speaker, "Saya lagi malas transaksi sama kamu, coba lagi nanti.", _lastNowMs, "COOLDOWN", false);
                return false;
            }

            // Refresh live cash/bank/phone state before validating payment & legality
            NpcContextSnapshot liveSnap = BuildContextSnapshot(target, player);
            NpcTradeBounds bounds = NpcTradeEvaluator.ComputeTradeBounds(direction, itemDefName, safeQty, liveSnap);
            if (bounds.IsRejectedByRole)
            {
                bool copAlert = liveSnap.Archetype == NpcArchetype.Police && bounds.IsIllegalItem;
                string rejectMsg = !string.IsNullOrWhiteSpace(bounds.RejectionReason)
                    ? bounds.RejectionReason
                    : $"Transaksi {itemLabel} ditolak.";
                _ui.ShowDialogue(speaker, rejectMsg, _lastNowMs, copAlert ? "POLISI!" : "DITOLAK", copAlert);
                if (copAlert)
                {
                    ApplyPhysicalAction(target, player, liveSnap, NpcCommandIntent.CallPolice);
                }

                return false;
            }

            if (!NpcTradeEvaluator.TryResolvePaymentMethod(direction, safePrice, liveSnap, out NpcTradePaymentMethod payMethod, out string payFailReason))
            {
                _ui.ShowDialogue(speaker, payFailReason, _lastNowMs, "DANA KURANG", false);
                return false;
            }

            bool isTransfer = payMethod == NpcTradePaymentMethod.BankTransfer;

            if (direction == NpcTradeDirection.PlayerBuysFromNpc)
            {
                Dictionary<string, int> pocket = GetOrInitNpcInventory(target.Handle, liveSnap.ModelHash, liveSnap.Archetype);
                if (!pocket.TryGetValue(itemDefName, out int npcQty) || npcQty < safeQty)
                {
                    _ui.ShowDialogue(speaker, $"Barang {itemLabel} sudah habis di kantong NPC.", _lastNowMs, "STOK HABIS", false);
                    return false;
                }

                if (isTransfer)
                {
                    if (_applyPlayerBankDelta == null ||
                        !_applyPlayerBankDelta(-safePrice, $"Transfer ke {npcShortName} (Beli {safeQty}x {itemLabel})"))
                    {
                        _ui.ShowDialogue(speaker, "Gagal memproses transfer bank.", _lastNowMs, "TRANSFER GAGAL", false);
                        return false;
                    }
                }
                else
                {
                    if (!_inventoryService.ApplyCashDelta(-safePrice, "npc-trade-buy"))
                    {
                        _ui.ShowDialogue(speaker, "Gagal memproses pembayaran tunai.", _lastNowMs, "GAGAL", false);
                        return false;
                    }
                }

                if (!_inventoryService.AddItem(itemDefName, safeQty))
                {
                    // Atomic rollback
                    if (isTransfer)
                    {
                        _applyPlayerBankDelta?.Invoke(safePrice, $"Refund Transfer ({itemLabel})");
                    }
                    else
                    {
                        _inventoryService.ApplyCashDelta(safePrice, "npc-trade-buy-rollback");
                    }

                    _ui.ShowDialogue(speaker, "Tas penuh (batas 45 kg), transaksi dibatalkan.", _lastNowMs, "TAS PENUH", false);
                    return false;
                }

                int remaining = npcQty - safeQty;
                if (remaining <= 0) pocket.Remove(itemDefName);
                else pocket[itemDefName] = remaining;

                if (!isTransfer)
                {
                    try
                    {
                        int lootableAdd = NpcTradeEvaluator.ComputeLootableCashAddedToNpc(safePrice);
                        if (lootableAdd > 0)
                        {
                            int pedMoney = EvoVNatives.GetPedMoney(target.Handle);
                            EvoVNatives.SetPedMoney(target.Handle, pedMoney + lootableAdd);
                        }
                    }
                    catch
                    {
                        // Non-fatal
                    }
                }

                _inventoryService.SaveNow("npc-trade-buy");
                if (_inventoryService.Catalog != null && _inventoryService.Catalog.TryGet(itemDefName, out ItemDef def) && def != null)
                {
                    string badge = isTransfer ? "BELI [TF]" : "BELI";
                    _inventoryService.NotifyItemToast(def, ItemToastKind.Received, badge, $"x{safeQty} (-${safePrice})");
                }

                ApplyTradeTrustGain(target.Handle, safePrice);
                string dealMsg = isTransfer
                    ? $"Transfer masuk! Ini {safeQty}x {itemLabel} buat kamu."
                    : $"Sip, {safeQty}x {itemLabel} buat kamu. Makasih ya!";
                string dealTag = isTransfer
                    ? $"TRANSFER -${safePrice.ToString("N0", CultureInfo.InvariantCulture)}"
                    : $"DEAL -${safePrice.ToString("N0", CultureInfo.InvariantCulture)}";
                _ui.ShowDialogue(speaker, dealMsg, _lastNowMs, dealTag, false);
                return true;
            }
            else if (direction == NpcTradeDirection.PlayerSellsToNpc)
            {
                List<KeyValuePair<int, int>> sellPlan = PlanPlayerSellSlots(itemDefName, safeQty, preferredPlayerSlot);
                if (sellPlan == null)
                {
                    _ui.ShowDialogue(speaker, $"Kamu tidak punya {safeQty}x {itemLabel} yang siap dijual.", _lastNowMs, "TIDAK ADA ITEM", false);
                    return false;
                }

                int transferredQty = 0;
                for (int i = 0; i < sellPlan.Count; i++)
                {
                    KeyValuePair<int, int> step = sellPlan[i];
                    if (!_inventoryService.TransferSlotToNpc(step.Key, step.Value))
                    {
                        if (transferredQty > 0)
                        {
                            _inventoryService.AddItem(itemDefName, transferredQty);
                        }

                        _ui.ShowDialogue(speaker, "Gagal menyerahkan barang ke NPC.", _lastNowMs, "GAGAL", false);
                        return false;
                    }

                    transferredQty += step.Value;
                }

                bool paidOk;
                if (isTransfer)
                {
                    paidOk = _applyPlayerBankDelta != null &&
                        _applyPlayerBankDelta(safePrice, $"Transfer dari {npcShortName} (Jual {safeQty}x {itemLabel})");
                }
                else
                {
                    paidOk = _inventoryService.ApplyCashDelta(safePrice, "npc-trade-sell");
                }

                if (!paidOk)
                {
                    // Atomic rollback
                    _inventoryService.AddItem(itemDefName, safeQty);
                    _ui.ShowDialogue(
                        speaker,
                        isTransfer ? "Gagal menerima transfer bank, barang dikembalikan." : "Gagal menerima uang tunai, barang dikembalikan.",
                        _lastNowMs,
                        "GAGAL",
                        false);
                    return false;
                }

                // Anti-exploit: NPC keeps bought items for personal use (do not re-add to lootable/resellable pocket)
                if (isTransfer)
                {
                    _npcTransferSpentByPedHandle[target.Handle] = GetNpcTransferSpent(target.Handle) + safePrice;
                }
                else
                {
                    try
                    {
                        int pedMoney = Math.Max(0, EvoVNatives.GetPedMoney(target.Handle));
                        EvoVNatives.SetPedMoney(target.Handle, Math.Max(0, pedMoney - safePrice));
                    }
                    catch
                    {
                        // Non-fatal
                    }
                }

                _inventoryService.SaveNow("npc-trade-sell");
                ApplyTradeTrustGain(target.Handle, safePrice);
                string sellMsg = isTransfer
                    ? $"Deal! Sudah saya transfer ${safePrice.ToString("N0", CultureInfo.InvariantCulture)} ke rekeningmu buat {safeQty}x {itemLabel}."
                    : $"Deal! Ini ${safePrice.ToString("N0", CultureInfo.InvariantCulture)} tunai buat {safeQty}x {itemLabel}-nya.";
                string sellTag = isTransfer
                    ? $"TRANSFER +${safePrice.ToString("N0", CultureInfo.InvariantCulture)}"
                    : $"TERJUAL +${safePrice.ToString("N0", CultureInfo.InvariantCulture)}";
                _ui.ShowDialogue(speaker, sellMsg, _lastNowMs, sellTag, false);
                return true;
            }

            return false;
        }

        private List<KeyValuePair<int, int>> PlanPlayerSellSlots(string itemDefName, int totalQty, int preferredSlot)
        {
            if (_inventoryService == null || _inventoryService.Inventory == null || totalQty <= 0)
            {
                return null;
            }

            InventoryData inv = _inventoryService.Inventory;
            var plan = new List<KeyValuePair<int, int>>(4);
            int remaining = totalQty;

            if (preferredSlot >= 0)
            {
                for (int i = 0; i < inv.Items.Count; i++)
                {
                    InventoryItem pref = inv.Items[i];
                    if (pref != null &&
                        pref.Slot == preferredSlot &&
                        pref.Amount > 0 &&
                        string.Equals(pref.DefName, itemDefName, StringComparison.OrdinalIgnoreCase) &&
                        !_inventoryService.IsSlotEquipped(preferredSlot))
                    {
                        int take = Math.Min(pref.Amount, remaining);
                        plan.Add(new KeyValuePair<int, int>(preferredSlot, take));
                        remaining -= take;
                        break;
                    }
                }
            }

            if (remaining > 0)
            {
                for (int i = 0; i < inv.Items.Count && remaining > 0; i++)
                {
                    InventoryItem st = inv.Items[i];
                    if (st == null ||
                        st.Amount <= 0 ||
                        st.Slot == preferredSlot ||
                        !string.Equals(st.DefName, itemDefName, StringComparison.OrdinalIgnoreCase) ||
                        _inventoryService.IsSlotEquipped(st.Slot))
                    {
                        continue;
                    }

                    int take = Math.Min(st.Amount, remaining);
                    plan.Add(new KeyValuePair<int, int>(st.Slot, take));
                    remaining -= take;
                }
            }

            return remaining == 0 ? plan : null;
        }
    }
}
