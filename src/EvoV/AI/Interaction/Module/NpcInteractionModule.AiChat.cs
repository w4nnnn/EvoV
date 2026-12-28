using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Phone;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        private void SubmitFreeChat(string playerMessage)
        {
            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists())
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);

            _isTypingChat = false;
            _chatBuffer = string.Empty;
            _activePed = null;
            _activeSnapshot = null;
            _activeCommands = Array.Empty<NpcCommandOption>();
            _selectedIndex = 0;
            ApplyInteractionSlowMo(false);

            try
            {
                EvoVNatives.TaskStandStill(target.Handle, 6500);
                EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 6500);
            }
            catch
            {
                // Ignore transient native failures
            }

            int roll = _rng.Next(0, 100);
            Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, snapshot, historyCopy, playerMessage, roll);
            _pendingAi = new PendingAiRequest
            {
                TargetPed = target,
                Snapshot = snapshot,
                PlayerMessage = playerMessage,
                Task = task
            };
        }


        private void PollPendingAiResponse(Ped player)
        {
            if (_pendingAi == null)
            {
                return;
            }

            if (!_pendingAi.Task.IsCompleted)
            {
                Ped waitingPed = _pendingAi.TargetPed;
                if (waitingPed != null && waitingPed.Exists() && !waitingPed.IsDead &&
                    !waitingPed.IsRagdoll && !waitingPed.IsInVehicle() && !waitingPed.IsInCombat && !waitingPed.IsFleeing &&
                    _lastNowMs - _pendingAi.LastFaceRefreshMs >= 1500)
                {
                    _pendingAi.LastFaceRefreshMs = _lastNowMs;
                    try
                    {
                        EvoVNatives.TaskStandStill(waitingPed.Handle, 2500);
                        EvoVNatives.TaskTurnPedToFaceEntity(waitingPed.Handle, player.Handle, 2500);
                    }
                    catch
                    {
                        // Non-fatal
                    }
                }

                return;
            }

            PendingAiRequest done = _pendingAi;
            _pendingAi = null;

            if (done.TargetPed == null || !done.TargetPed.Exists() || done.TargetPed.IsDead)
            {
                return;
            }

            NpcAiChatResult result;
            try
            {
                result = done.Task.Result;
            }
            catch
            {
                result = new NpcAiChatResult(
                    NpcAiChatEngine.EvaluateOfflineFreeChat(done.Snapshot, done.PlayerMessage, _rng.Next(0, 100)),
                    usedLiveAi: false);
            }

            AppendHistory(done.TargetPed.Handle, done.PlayerMessage, result.Outcome.ReplyText);
            ApplyOutcome(done.TargetPed, player, done.Snapshot, result.Outcome, isHostileCommand: false, usedLiveAi: result.UsedLiveAi);
        }


        private void ApplyOutcome(
            Ped target,
            Ped player,
            NpcContextSnapshot snapshot,
            NpcInteractionOutcome outcome,
            bool isHostileCommand,
            bool usedLiveAi,
            bool isIntimidateAction = false)
        {
            if (outcome.TrustDelta != 0)
            {
                int currentTrust = _trustByPedHandle.TryGetValue(target.Handle, out int existing) ? existing : 0;
                int nextTrust = NpcInteractionEngine.ClampTrust(currentTrust + outcome.TrustDelta);
                _trustByPedHandle[target.Handle] = nextTrust;
                if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord rec))
                {
                    rec.TrustScore = nextTrust;
                }
            }

            if (outcome.UpdatedMood.HasValue)
            {
                _moodByPedHandle[target.Handle] = outcome.UpdatedMood.Value;
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.HandsUp ||
                     outcome.ResolvedAction == NpcCommandIntent.Flee ||
                     outcome.ResolvedAction == NpcCommandIntent.CoercedFollow)
            {
                _moodByPedHandle[target.Handle] = NpcMood.Scared;
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.Attack)
            {
                _moodByPedHandle[target.Handle] = NpcMood.Hostile;
            }

            if (!string.IsNullOrWhiteSpace(outcome.MemoryNote))
            {
                string existingMem = _memoryByPedHandle.TryGetValue(target.Handle, out string m) ? m : string.Empty;
                _memoryByPedHandle[target.Handle] = NpcAiChatEngine.MergeMemorySummary(existingMem, outcome.MemoryNote);
            }

            if (!string.IsNullOrEmpty(outcome.SpeechName))
            {
                try
                {
                    EvoVNatives.PlayPedAmbientSpeechNative(target.Handle, outcome.SpeechName, "SPEECH_PARAMS_FORCE_NORMAL");
                }
                catch
                {
                    // Ambient speech is best-effort
                }
            }

            string extraTag = usedLiveAi ? "AI" : null;
            bool isHostileToast = isHostileCommand || outcome.ResolvedAction == NpcCommandIntent.Attack ||
                outcome.ResolvedAction == NpcCommandIntent.CallPolice || outcome.ResolvedAction == NpcCommandIntent.CallBackup;
            if (outcome.CashHandedOver > 0)
            {
                bool cashAdded = _inventoryService != null && _inventoryService.ApplyCashDelta(outcome.CashHandedOver, "npc-intimidate");
                if (cashAdded)
                {
                    try
                    {
                        int pedMoney = EvoVNatives.GetPedMoney(target.Handle);
                        EvoVNatives.SetPedMoney(target.Handle, Math.Max(0, pedMoney - outcome.CashHandedOver));
                    }
                    catch
                    {
                        // Non-fatal
                    }

                    extraTag = "+$" + outcome.CashHandedOver.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                }
                else
                {
                    extraTag = "TAS PENUH";
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.GiveItem &&
                     outcome.GiftItemAmount > 0 &&
                     _inventoryService != null)
            {
                string itemToGive = TakeItemFromNpcPocket(target.Handle, snapshot.ModelHash, snapshot.Archetype, outcome.GiftItemDefName);
                if (!string.IsNullOrEmpty(itemToGive) && _inventoryService.AddItem(itemToGive, outcome.GiftItemAmount))
                {
                    _inventoryService.SaveNow("npc-give-item");
                    string itemLabel = itemToGive;
                    if (_inventoryService.Catalog != null &&
                        _inventoryService.Catalog.TryGet(itemToGive, out ItemDef giftDef) &&
                        giftDef != null)
                    {
                        itemLabel = string.IsNullOrWhiteSpace(giftDef.Label) ? itemToGive : giftDef.Label;
                        _inventoryService.NotifyItemToast(giftDef, ItemToastKind.Received, "DITERIMA", "x" + outcome.GiftItemAmount);
                    }

                    extraTag = "+" + outcome.GiftItemAmount + " " + itemLabel.ToUpperInvariant();
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.SaveContact)
            {
                if (SavePedAsPhoneContact(target, snapshot, pushWelcomeSms: true))
                {
                    extraTag = "KONTAK DISIMPAN";
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.OfferQuest &&
                     outcome.QuestOffer.HasValue &&
                     outcome.QuestOffer.Value.HasOffer &&
                     _activeQuest == null)
            {
                StartNpcQuest(target, player, snapshot, outcome.QuestOffer.Value);
                extraTag = outcome.QuestOffer.Value.RewardCash > 0
                    ? "MISI BARU | +$" + outcome.QuestOffer.Value.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                    : "MISI BARU | TRUST +30";
            }
            else if (outcome.AssignedTask.HasValue && outcome.AssignedTask.Value.HasTask)
            {
                NpcAssignedTaskInfo taskInfo = outcome.AssignedTask.Value;
                if (taskInfo.Status == NpcAssignedTaskStatus.Completed)
                {
                    _assignedTasksByPedHandle.Remove(target.Handle);
                    extraTag = "TUGAS SELESAI";
                }
                else
                {
                    if (!_assignedTasksByPedHandle.TryGetValue(target.Handle, out NpcAssignedTaskRecord existingTask))
                    {
                        existingTask = new NpcAssignedTaskRecord { AssignedAtMs = _lastNowMs };
                        _assignedTasksByPedHandle[target.Handle] = existingTask;
                    }

                    existingTask.Status = taskInfo.Status;
                    if (!string.IsNullOrWhiteSpace(taskInfo.Description))
                    {
                        existingTask.Description = taskInfo.Description;
                    }

                    if (taskInfo.AgreedFee > 0)
                    {
                        existingTask.RequestedFee = taskInfo.AgreedFee;
                    }

                    if (taskInfo.Status == NpcAssignedTaskStatus.Negotiating)
                    {
                        extraTag = existingTask.RequestedFee > 0
                            ? "TAWAR $" + existingTask.RequestedFee.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                            : "TAWAR TUGAS";
                    }
                    else
                    {
                        extraTag = existingTask.RequestedFee > 0
                            ? "TUGAS DITERIMA | $" + existingTask.RequestedFee.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                            : "TUGAS DITERIMA";
                    }
                }
            }
            else if (outcome.TradeProposal.HasValue && outcome.TradeProposal.Value.HasProposal)
            {
                string tradeTag = TryHandleIncomingAiTradeProposal(target, snapshot, outcome.TradeProposal.Value);
                if (!string.IsNullOrEmpty(tradeTag))
                {
                    extraTag = tradeTag;
                }
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.CoercedFollow)
            {
                extraTag = "PAKSA IKUT";
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.CreateDistraction)
            {
                extraTag = "DISTRAKSI";
            }
            string relTag = ApplyRelationshipOutcome(target, snapshot, outcome);
            if (string.IsNullOrEmpty(extraTag) && !string.IsNullOrEmpty(relTag))
            {
                extraTag = usedLiveAi ? ("AI | " + relTag) : relTag;
            }
            else if (string.IsNullOrEmpty(extraTag) && outcome.TrustDelta != 0)
            {
                string sign = outcome.TrustDelta > 0 ? "+" : string.Empty;
                string trustTag = "TRUST " + sign + outcome.TrustDelta.ToString(System.Globalization.CultureInfo.InvariantCulture);
                extraTag = usedLiveAi ? ("AI | " + trustTag) : trustTag;
            }

            if (_contactIdByPedHandle.ContainsKey(target.Handle))
            {
                SavePedAsPhoneContact(target, snapshot, pushWelcomeSms: false);
            }

            string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
            _ui.ShowDialogue(speaker, outcome.ReplyText, _lastNowMs, extraTag, isHostileToast);

            if (outcome.ResolvedAction == NpcCommandIntent.HandsUp ||
                outcome.ResolvedAction == NpcCommandIntent.CoercedFollow ||
                outcome.ResolvedAction == NpcCommandIntent.CreateDistraction ||
                outcome.ResolvedAction == NpcCommandIntent.Flee ||
                outcome.ResolvedAction == NpcCommandIntent.CallPolice ||
                outcome.ResolvedAction == NpcCommandIntent.Attack ||
                outcome.ResolvedAction == NpcCommandIntent.CallBackup)
            {
                if (IsOpen && _activePed != null && _activePed.Handle == target.Handle)
                {
                    CloseMenu(suppressCombat: false);
                }
            }

            ApplyPhysicalAction(target, player, snapshot, outcome.ResolvedAction);

            bool triggeredRobberyOrExtortion = isIntimidateAction || outcome.CashHandedOver > 0;
            if (triggeredRobberyOrExtortion)
            {
                if (_npcRegistry != null)
                {
                    Vector3 tPos = target.Position;
                    bool isTargetCop = snapshot.Archetype == NpcArchetype.Police;
                    bool isTargetGang = snapshot.Archetype == NpcArchetype.GangMember || snapshot.Archetype == NpcArchetype.Security;
                    NpcTrackedState st = _npcRegistry.EnsureTracked(target.Handle, tPos.X, tPos.Y, tPos.Z, isTargetCop, isTargetGang, _lastNowMs);
                    if (st != null)
                    {
                        st.HasBeenExtorted = true;
                        st.RecentRobberyUntilMs = Math.Max(st.RecentRobberyUntilMs, _lastNowMs + NpcLootEvaluator.LootRobberyLatchMs);
                        if (outcome.CashHandedOver > 0 || outcome.ResolvedAction == NpcCommandIntent.HandsUp)
                        {
                            st.CashDroppedForExtortion = true;
                            st.PedMoney = 0;
                            try { EvoVNatives.SetPedMoney(target.Handle, 0); } catch { }
                        }
                    }
                }

                // Sync with NpcBrainModule: Zone Heat, crowd panic, and Witness -> BOLO -> DPO
                _reportExtortionCrime?.Invoke(_lastNowMs, target.Position, target.Handle, snapshot.ZoneCode, snapshot.PlayerHasFirearm);
            }

            bool shouldReportPolice = snapshot.Archetype != NpcArchetype.GangMember;
            bool isCop = snapshot.Archetype == NpcArchetype.Police;
            if (outcome.ResolvedAction == NpcCommandIntent.HandsUp)
            {
                SchedulePostRobberyReaction(target, speaker, isCop, alreadyFleeing: false, willReportPolice: shouldReportPolice);
            }
            else if (outcome.ResolvedAction == NpcCommandIntent.Flee &&
                     shouldReportPolice &&
                     (triggeredRobberyOrExtortion || outcome.TrustDelta <= -8 || outcome.UpdatedMood == NpcMood.Scared))
            {
                bool hasPhone = CanPedReportPolice(target, isCop, materializeLoot: true);
                if (hasPhone)
                {
                    SchedulePostRobberyReaction(target, speaker, isCop, alreadyFleeing: true, willReportPolice: true);
                }
                else
                {
                    _ui.ShowDialogue(speaker, "Korban kabur, tapi tidak punya HP untuk melapor polisi!", _lastNowMs, "TANPA HP", isHostile: false);
                }
            }
        }

    }
}
