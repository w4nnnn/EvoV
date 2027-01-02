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
