using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Phone;
using GTA;
using GTA.Math;
using GTA.UI;
using EvoV.UI;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        private void StartNpcQuest(Ped target, Ped player, NpcContextSnapshot snapshot, NpcQuestOffer offer)
        {
            string giverName = !string.IsNullOrWhiteSpace(snapshot?.NpcName) ? snapshot.NpcName : "Warga";
            _activeQuest = new ActiveNpcQuest
            {
                GiverPedHandle = target.Handle,
                GiverName = giverName,
                Type = offer.Type,
                TargetId = offer.TargetId,
                TargetLabel = offer.TargetLabel,
                TargetAmount = offer.TargetAmount,
                CurrentProgress = 0,
                RewardCash = offer.RewardCash,
                Description = offer.Description,
                DestX = offer.DestX,
                DestY = offer.DestY,
                DestZ = offer.DestZ,
                AcceptedAtMs = _lastNowMs
            };

            if (offer.Type == NpcQuestType.EscortToZone)
            {
                EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Following);
                IssueFollowOrder(target, player, 0);
                try
                {
                    EvoVNatives.SetNewWaypoint(offer.DestX, offer.DestY);
                }
                catch
                {
                    // Non-fatal
                }

                _phoneService?.PushMessage(
                    giverName,
                    $"Misi aktif: {offer.Description}. Reward: ${offer.RewardCash}. GPS tujuan sudah dipasang.",
                    hasWaypoint: true,
                    waypointX: offer.DestX,
                    waypointY: offer.DestY,
                    waypointLabel: offer.TargetLabel);
            }
            else
            {
                string rewardText = offer.RewardCash > 0
                    ? $"Reward: ${offer.RewardCash}."
                    : "Imbalan: Trust +30 & kontak HP.";
                _phoneService?.PushMessage(
                    giverName,
                    $"Misi aktif: {offer.Description}. {rewardText}");
            }
        }

        private void TickActiveQuest(Ped player)
        {
            if (_activeQuest == null || player == null || !player.Exists())
            {
                return;
            }

            Ped giver = Entity.FromHandle(_activeQuest.GiverPedHandle) as Ped;
            if (giver == null || !giver.Exists() || giver.IsDead)
            {
                if (_activeQuest.Type == NpcQuestType.EscortToZone)
                {
                    string giverName = _activeQuest.GiverName;
                    _activeQuest = null;
                    _ui.ShowDialogue(giverName, "Misi pengawalan gagal karena NPC hilang atau pingsan.", _lastNowMs, "MISI GAGAL", true);
                }

                return;
            }

            if (_activeQuest.Type == NpcQuestType.EscortToZone)
            {
                var dest = new Vector3(_activeQuest.DestX, _activeQuest.DestY, _activeQuest.DestZ);
                float playerDist = Vector3.Distance(player.Position, dest);
                float giverDist = Vector3.Distance(giver.Position, dest);
                bool sameVehicle = player.IsInVehicle() && giver.IsInVehicle() && player.CurrentVehicle == giver.CurrentVehicle;

                if (playerDist <= 35f && (giverDist <= 45f || sameVehicle))
                {
                    CompleteActiveQuest(player, giver);
                }
            }
        }

        private bool TryAdvanceQuestFromGift(Ped target, Ped player, NpcGiveChoice choice)
        {
            if (_activeQuest == null || target == null || _activeQuest.GiverPedHandle != target.Handle)
            {
                return false;
            }

            if (_activeQuest.Type == NpcQuestType.DeliverItem &&
                !choice.IsCash &&
                string.Equals(_activeQuest.TargetId, choice.DefName, StringComparison.OrdinalIgnoreCase))
            {
                _activeQuest.CurrentProgress += choice.Amount;
                if (_activeQuest.CurrentProgress >= _activeQuest.TargetAmount)
                {
                    CompleteActiveQuest(player, target);
                    return true;
                }
            }
            else if (_activeQuest.Type == NpcQuestType.DonateCash && choice.IsCash)
            {
                _activeQuest.CurrentProgress += choice.Amount;
                if (_activeQuest.CurrentProgress >= _activeQuest.TargetAmount)
                {
                    CompleteActiveQuest(player, target);
                    return true;
                }

                int remaining = Math.Max(0, _activeQuest.TargetAmount - _activeQuest.CurrentProgress);
                _ui.ShowDialogue(
                    _activeQuest.GiverName,
                    $"Makasih! Masih kurang ${remaining} lagi untuk menyelesaikan bantuan ini.",
                    _lastNowMs,
                    $"MISI ${_activeQuest.CurrentProgress}/${_activeQuest.TargetAmount}",
                    false);
                return true;
            }

            return false;
        }

        private void CompleteActiveQuest(Ped player, Ped giver)
        {
            ActiveNpcQuest completed = _activeQuest;
            _activeQuest = null;
            if (completed == null)
            {
                return;
            }

            bool isCashReward = completed.RewardCash > 0;
            if (isCashReward)
            {
                bool cashAdded = _inventoryService != null && _inventoryService.ApplyCashDelta(completed.RewardCash, "npc-quest-reward");
                if (!cashAdded)
                {
                    EvoVToast.Post("~y~Tas penuh — hadiah tunai misi tidak bisa masuk ke tas!", false);
                }
            }

            string bonusGiftLabel = string.Empty;
            int trustBonus = completed.Type == NpcQuestType.DonateCash ? 30 : 18;
            if (giver != null && giver.Exists())
            {
                int curTrust = _trustByPedHandle.TryGetValue(giver.Handle, out int et) ? et : 0;
                int nextTrust = NpcInteractionEngine.ClampTrust(curTrust + trustBonus);
                _trustByPedHandle[giver.Handle] = nextTrust;
                _moodByPedHandle[giver.Handle] = NpcMood.Happy;

                string existingMem = _memoryByPedHandle.TryGetValue(giver.Handle, out string m) ? m : string.Empty;
                _memoryByPedHandle[giver.Handle] = NpcAiChatEngine.MergeMemorySummary(
                    existingMem,
                    "Pemain membantu misi: " + completed.Description);

                if (_companions.TryGetValue(giver.Handle, out NpcCompanionRecord rec))
                {
                    rec.TrustScore = nextTrust;
                }

                try
                {
                    EvoVNatives.PlayPedAmbientSpeechNative(giver.Handle, "GENERIC_THANKS", "SPEECH_PARAMS_FORCE_NORMAL");
                }
                catch
                {
                    // Best-effort
                }

                // For DonateCash (no cash payout), NPC shares their phone contact and hands over 1 spare pocket item if available
                if (completed.Type == NpcQuestType.DonateCash && player != null && player.Exists())
                {
                    NpcContextSnapshot updatedSnap = BuildContextSnapshot(giver, player);
                    SavePedAsPhoneContact(giver, updatedSnap, pushWelcomeSms: false);

                    if (_inventoryService != null)
                    {
                        string spareItem = TakeItemFromNpcPocket(giver.Handle, updatedSnap.ModelHash, updatedSnap.Archetype, string.Empty);
                        if (!string.IsNullOrEmpty(spareItem) && _inventoryService.AddItem(spareItem, 1))
                        {
                            _inventoryService.SaveNow("npc-quest-thank-gift");
                            bonusGiftLabel = NpcInteractionEngine.FormatQuestItemLabel(spareItem);
                            if (_inventoryService.Catalog != null &&
                                _inventoryService.Catalog.TryGet(spareItem, out ItemDef giftDef) &&
                                giftDef != null)
                            {
                                _inventoryService.NotifyItemToast(giftDef, ItemToastKind.Received, "TANDA TERIMA KASIH", "x1");
                            }
                        }
                    }
                }
                else if (_contactIdByPedHandle.ContainsKey(giver.Handle) && player != null && player.Exists())
                {
                    NpcContextSnapshot updatedSnap = BuildContextSnapshot(giver, player);
                    SavePedAsPhoneContact(giver, updatedSnap, pushWelcomeSms: false);
                }
            }

            if (isCashReward)
            {
                string rewardTag = "MISI SELESAI | +$" + completed.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                _ui.ShowDialogue(
                    completed.GiverName,
                    $"Terima kasih banyak! Ini imbalan ${completed.RewardCash} buat kamu.",
                    _lastNowMs,
                    rewardTag,
                    false,
                    6000);

                _phoneService?.PushMessage(
                    completed.GiverName,
                    $"Misi selesai ({completed.Description}). Terima kasih sudah membantu! Reward +${completed.RewardCash} sudah diterima.");
            }
            else
            {
                string giftNote = !string.IsNullOrEmpty(bonusGiftLabel)
                    ? $" Ambil {bonusGiftLabel} di kantong saya ini dan simpan nomor HP saya ya!"
                    : " Simpan nomor HP saya ya, hubungi kapan saja kalau butuh teman!";
                string tag = !string.IsNullOrEmpty(bonusGiftLabel)
                    ? $"MISI SELESAI | TRUST +{trustBonus} & +1 {bonusGiftLabel.ToUpperInvariant()}"
                    : $"MISI SELESAI | TRUST +{trustBonus} & KONTAK";
                _ui.ShowDialogue(
                    completed.GiverName,
                    "Makasih banyak, kamu benar-benar nyelametin saya!" + giftNote,
                    _lastNowMs,
                    tag,
                    false,
                    6000);

                _phoneService?.PushMessage(
                    completed.GiverName,
                    $"Terima kasih sudah membantu ({completed.Description}). Nomor saya sudah tersimpan di Kontak HP kamu!",
                    contactId: _contactIdByPedHandle.TryGetValue(completed.GiverPedHandle, out string cid) ? cid : null);
            }
        }

    }
}
