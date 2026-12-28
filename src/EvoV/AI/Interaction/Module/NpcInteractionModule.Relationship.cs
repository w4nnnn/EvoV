using System;
using System.Collections.Generic;
using System.Globalization;
using EvoV.GameBridge;
using EvoV.Phone;
using GTA;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        private sealed class PendingIntimacyFade
        {
            public int PedHandle { get; set; }
            public string SpeakerTitle { get; set; } = string.Empty;
            public string PartnerName { get; set; } = string.Empty;
            public long StartedAtMs { get; set; }
            public bool AppliedPeakEffect { get; set; }
            public bool FadeInTriggered { get; set; }
        }

        private readonly Dictionary<int, int> _affectionByPedHandle = new Dictionary<int, int>();
        private readonly Dictionary<int, NpcRelationshipStage> _relationshipByPedHandle = new Dictionary<int, NpcRelationshipStage>();
        private readonly Dictionary<int, long> _lastIntimacyMsByPedHandle = new Dictionary<int, long>();
        private PendingIntimacyFade _pendingIntimacyFade;

        private const long IntimacyFadeOutDurationMs = 900L;
        private const long IntimacyHoldBlackMs = 1500L;
        private const long IntimacyTotalDurationMs = 2500L;

        private void ClearRelationshipRuntimeCaches()
        {
            _affectionByPedHandle.Clear();
            _relationshipByPedHandle.Clear();
            _lastIntimacyMsByPedHandle.Clear();
            if (_pendingIntimacyFade != null)
            {
                try
                {
                    EvoVNatives.DoScreenFadeIn(400);
                }
                catch
                {
                    // Non-fatal
                }

                _pendingIntimacyFade = null;
            }
        }

        private void PruneRelationshipRuntimeCaches(int activeHandle, int pendingHandle)
        {
            PruneStaleHandles(_affectionByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_relationshipByPedHandle, activeHandle, pendingHandle);
            PruneStaleHandles(_lastIntimacyMsByPedHandle, activeHandle, pendingHandle);
        }

        private NpcRelationshipStage GetPedRelationshipStage(int pedHandle)
        {
            return _relationshipByPedHandle.TryGetValue(pedHandle, out NpcRelationshipStage stage)
                ? stage
                : NpcRelationshipStage.None;
        }

        private int GetPedAffectionScore(int pedHandle)
        {
            return _affectionByPedHandle.TryGetValue(pedHandle, out int score)
                ? NpcRelationshipEvaluator.ClampAffection(score)
                : 0;
        }

        private long GetPedLastIntimacyMs(int pedHandle)
        {
            return _lastIntimacyMsByPedHandle.TryGetValue(pedHandle, out long ms) ? ms : 0L;
        }

        private bool IsPlayerInsideSafehouse()
        {
            return _isInsidePlayerSafehouse != null && _isInsidePlayerSafehouse();
        }

        private string ApplyRelationshipOutcome(Ped target, NpcContextSnapshot snapshot, NpcInteractionOutcome outcome)
        {
            if (target == null || !target.Exists())
            {
                return null;
            }

            int handle = target.Handle;
            NpcRelationshipStage prevStage = GetPedRelationshipStage(handle);
            int prevAffection = GetPedAffectionScore(handle);
            int curTrust = _trustByPedHandle.TryGetValue(handle, out int t) ? t : (snapshot?.TrustScore ?? 0);

            int nextAffection = NpcRelationshipEvaluator.ClampAffection(prevAffection + outcome.AffectionDelta);
            if (outcome.AffectionDelta != 0 || _affectionByPedHandle.ContainsKey(handle))
            {
                _affectionByPedHandle[handle] = nextAffection;
            }

            NpcRelationshipStage nextStage = prevStage;
            if (outcome.RelationshipStageOverride.HasValue)
            {
                nextStage = outcome.RelationshipStageOverride.Value;
            }
            else if (outcome.AffectionDelta > 0)
            {
                nextStage = NpcRelationshipEvaluator.ResolveStageAfterAffectionChange(prevStage, curTrust, nextAffection);
            }

            if (nextStage != NpcRelationshipStage.None || _relationshipByPedHandle.ContainsKey(handle))
            {
                _relationshipByPedHandle[handle] = nextStage;
            }

            // Auto-save partner as phone contact so the relationship persists across sessions.
            if (nextStage == NpcRelationshipStage.Partner && !_contactIdByPedHandle.ContainsKey(handle) && snapshot != null)
            {
                snapshot.RelationshipStage = nextStage;
                snapshot.AffectionScore = nextAffection;
                SavePedAsPhoneContact(target, snapshot, pushWelcomeSms: false);
            }

            if (nextStage == NpcRelationshipStage.Partner && prevStage != NpcRelationshipStage.Partner)
            {
                return "RESMI PACARAN";
            }

            if (nextStage == NpcRelationshipStage.Ex && prevStage == NpcRelationshipStage.Partner)
            {
                return "PUTUS HUBUNGAN";
            }

            if (nextStage == NpcRelationshipStage.Crush && prevStage != NpcRelationshipStage.Crush)
            {
                return "STATUS: PDKT";
            }

            if (outcome.AffectionDelta != 0)
            {
                string sign = outcome.AffectionDelta > 0 ? "+" : string.Empty;
                return "AFFECTION " + sign + outcome.AffectionDelta.ToString(CultureInfo.InvariantCulture);
            }

            return null;
        }

        private void ApplyGiftAffectionBonus(Ped target, NpcContextSnapshot snapshot, bool isCash, int amount)
        {
            if (target == null || !target.Exists() || snapshot == null)
            {
                return;
            }

            int bonus = NpcRelationshipEvaluator.EvaluateGiftAffectionBonus(snapshot, isCash, amount);
            if (bonus <= 0)
            {
                return;
            }

            int handle = target.Handle;
            int nextAffection = NpcRelationshipEvaluator.ClampAffection(GetPedAffectionScore(handle) + bonus);
            _affectionByPedHandle[handle] = nextAffection;

            int curTrust = _trustByPedHandle.TryGetValue(handle, out int t) ? t : snapshot.TrustScore;
            NpcRelationshipStage prevStage = GetPedRelationshipStage(handle);
            NpcRelationshipStage nextStage = NpcRelationshipEvaluator.ResolveStageAfterAffectionChange(prevStage, curTrust, nextAffection);
            if (nextStage != prevStage)
            {
                _relationshipByPedHandle[handle] = nextStage;
            }
        }

        private void TryStartIntimateTime(Ped target, NpcContextSnapshot snapshot, long nowMs)
        {
            if (target == null || !target.Exists() || snapshot == null)
            {
                return;
            }

            string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
            if (_pendingIntimacyFade != null)
            {
                _ui.ShowDialogue(speaker, "Tunggu sebentar...", nowMs, null, false);
                return;
            }

            long lastMs = GetPedLastIntimacyMs(target.Handle);
            if (!NpcRelationshipEvaluator.CanSpendIntimateTime(
                snapshot,
                IsPlayerInsideSafehouse(),
                nowMs,
                lastMs,
                out string blockReason))
            {
                _ui.ShowDialogue(speaker, blockReason, nowMs, "BELUM TERSEDIA", false);
                return;
            }

            _pendingIntimacyFade = new PendingIntimacyFade
            {
                PedHandle = target.Handle,
                SpeakerTitle = speaker,
                PartnerName = string.IsNullOrWhiteSpace(snapshot.NpcName) ? "Pasangan" : snapshot.NpcName,
                StartedAtMs = nowMs,
                AppliedPeakEffect = false,
                FadeInTriggered = false
            };

            try
            {
                EvoVNatives.DoScreenFadeOut((int)IntimacyFadeOutDurationMs);
            }
            catch
            {
                // Non-fatal
            }

            _logger?.Info(ModuleName, $"Started fade-to-black intimate moment with '{_pendingIntimacyFade.PartnerName}'.");
        }

        private void UpdatePendingIntimacyFade(long nowMs)
        {
            if (_pendingIntimacyFade == null)
            {
                return;
            }

            long elapsed = nowMs - _pendingIntimacyFade.StartedAtMs;
            if (!_pendingIntimacyFade.AppliedPeakEffect && elapsed >= IntimacyFadeOutDurationMs + 100L)
            {
                _pendingIntimacyFade.AppliedPeakEffect = true;

                try
                {
                    EvoVNatives.AddToClockTime(NpcRelationshipEvaluator.IntimacyTimeAdvanceHours, 0, 0);
                }
                catch
                {
                    // Non-fatal
                }

                _onIntimateRestCompleted?.Invoke();

                int handle = _pendingIntimacyFade.PedHandle;
                int nextAffection = NpcRelationshipEvaluator.ClampAffection(
                    GetPedAffectionScore(handle) + NpcRelationshipEvaluator.IntimacyAffectionGain);
                _affectionByPedHandle[handle] = nextAffection;

                int curTrust = _trustByPedHandle.TryGetValue(handle, out int t) ? t : 0;
                _trustByPedHandle[handle] = NpcInteractionEngine.ClampTrust(curTrust + NpcRelationshipEvaluator.IntimacyTrustGain);
                _moodByPedHandle[handle] = NpcMood.Happy;
                _lastIntimacyMsByPedHandle[handle] = nowMs;
                _memoryByPedHandle[handle] = "Baru saja menghabiskan waktu berdua yang hangat di apartemen.";

                Ped partnerPed = FindActivePedByHandle(handle);
                Ped playerPed = Game.Player?.Character;
                if (partnerPed != null && partnerPed.Exists() && playerPed != null && playerPed.Exists())
                {
                    NpcContextSnapshot snap = BuildContextSnapshot(partnerPed, playerPed);
                    SavePedAsPhoneContact(partnerPed, snap, pushWelcomeSms: false);
                }
            }

            if (!_pendingIntimacyFade.FadeInTriggered && elapsed >= IntimacyHoldBlackMs)
            {
                _pendingIntimacyFade.FadeInTriggered = true;
                try
                {
                    EvoVNatives.DoScreenFadeIn((int)IntimacyFadeOutDurationMs);
                }
                catch
                {
                    // Non-fatal
                }
            }

            if (elapsed >= IntimacyTotalDurationMs)
            {
                string speaker = _pendingIntimacyFade.SpeakerTitle;
                _pendingIntimacyFade = null;
                _ui.ShowDialogue(
                    speaker,
                    "Makasih ya sudah luangin waktu berdua. Rasanya jauh lebih tenang dan segar sekarang.",
                    nowMs,
                    "WAKTU INTIM  |  +10 AFFECTION  +ENERGI",
                    false);
            }
        }

        private Ped FindActivePedByHandle(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return null;
            }

            Ped player = Game.Player?.Character;
            if (player != null && player.Exists())
            {
                Ped[] nearby = World.GetNearbyPeds(player, 25f);
                if (nearby != null)
                {
                    for (int i = 0; i < nearby.Length; i++)
                    {
                        if (nearby[i] != null && nearby[i].Exists() && nearby[i].Handle == pedHandle)
                        {
                            return nearby[i];
                        }
                    }
                }
            }

            return null;
        }
    }
}
