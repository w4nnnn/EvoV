using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Phone;
using EvoV.UI;
using GTA;
using GTA.Math;
using GTA.Native;

namespace EvoV.Gangs
{
    public sealed partial class GangModule
    {
        private const long RivalEvalIntervalMs = 60_000;

        private readonly GangRivalAiEngine _rivalAiEngine = new GangRivalAiEngine();
        private readonly GangDiplomacyEngine _diplomacyEngine = new GangDiplomacyEngine();
        private long _lastRivalEvalMs;

        private int GetCurrentPoliceZoneHeat(long nowMs)
        {
            if (_zoneHeatProvider == null)
            {
                return 0;
            }

            try
            {
                Ped player = Game.Player?.Character;
                if (player == null || !player.Exists())
                {
                    return 0;
                }

                Vector3 pos = player.Position;
                string zoneCode = Function.Call<string>(Hash.GET_NAME_OF_ZONE, pos.X, pos.Y, pos.Z);
                if (string.IsNullOrWhiteSpace(zoneCode))
                {
                    return 0;
                }

                return _zoneHeatProvider(zoneCode, nowMs);
            }
            catch
            {
                return 0;
            }
        }

        private void UpdateRivalActivity(long nowMs, long nowUnix)
        {
            if (!_service.HasGang)
            {
                return;
            }

            _service.DecayGangHeat(nowUnix);

            if (_warEngine.IsWarActive || (nowMs - _lastRivalEvalMs) < RivalEvalIntervalMs)
            {
                return;
            }

            _lastRivalEvalMs = nowMs;

            if (_isInsideInterior != null && _isInsideInterior())
            {
                return;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return;
            }

            double roll = SharedRng.Instance.NextDouble();
            GangRivalRaidDecision decision = _rivalAiEngine.EvaluatePassiveRaid(_service, nowUnix, roll);
            if (!decision.ShouldTriggerRaid)
            {
                return;
            }

            if (StartDefenseWar(decision.TargetZoneId, decision.AttackerGangId, nowMs))
            {
                _service.RecordRivalRaidTriggered(nowUnix);
                SendRivalDiplomacySms(decision.AttackerGangId, nowUnix, "raid_triggered");
                _service.SaveIfDirty();
                _logger?.Info("GangModule", $"Rival passive raid triggered: {decision.Reason}");
            }
        }

        public void SendRivalDiplomacySms(string rivalGangId, long nowUnix, string triggerContext = null)
        {
            if (string.IsNullOrWhiteSpace(rivalGangId) || !_service.HasGang)
            {
                return;
            }

            GangDiplomacyEvent evt = _diplomacyEngine.EvaluateDiplomacyPulse(_service, rivalGangId, nowUnix, triggerContext);
            if (evt.ActionKind == GangDiplomacyActionKind.None || string.IsNullOrWhiteSpace(evt.SmsBody))
            {
                return;
            }

            PhoneService phone = _phoneServiceProvider?.Invoke();
            phone?.PushMessage(evt.BossName, evt.SmsBody);
        }

        public string DevClaimCurrentZone()
        {
            if (!_service.HasGang)
            {
                return "GABUNG GANG DULU";
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists())
            {
                return null;
            }

            Vector3 pos = player.Position;
            TurfZoneDefinition zone = GangCatalog.FindZoneContaining(pos.X, pos.Y);
            if (zone == null)
            {
                return "DI LUAR ZONA TURF";
            }

            GangOperationResult res = _service.SetZoneOwner(zone.ZoneId, _service.PlayerGangId, strengthLevel: 2);
            if (!res.Success)
            {
                return null;
            }

            RefreshAllTurfBlips();
            _service.SaveIfDirty();
            EvoVToast.Post($"Dev Gang: {zone.DisplayName} diklaim ke gang kamu (Lv.2).", EvoVToastTone.Success);
            return $"KLAIM: {zone.DisplayName}";
        }

        public string DevTriggerRivalRaid(long nowMs)
        {
            if (!_service.HasGang)
            {
                return "GABUNG GANG DULU";
            }

            if (_warEngine.IsWarActive)
            {
                return "PERANG MASIH AKTIF";
            }

            List<TurfZoneState> owned = _service.GetOwnedZones(_service.PlayerGangId);
            if (owned.Count == 0)
            {
                return "BELUM PUNYA ZONA";
            }

            TurfZoneState target = owned[0];
            string rivalId = "ballas";
            IReadOnlyList<GangDefinition> factions = _service.GetBuiltinFactions();
            for (int i = 0; i < factions.Count; i++)
            {
                if (!string.Equals(factions[i].Id, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
                {
                    rivalId = factions[i].Id;
                    break;
                }
            }

            if (StartDefenseWar(target.ZoneId, rivalId, nowMs))
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                SendRivalDiplomacySms(rivalId, nowUnix, "dev_raid");
                return $"RAID: {target.ZoneId}";
            }

            return null;
        }

        public string DevForceIncomeTick()
        {
            if (!_service.HasGang)
            {
                return "GABUNG GANG DULU";
            }

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            GangIncomeCycleResult econ = _service.ComputeSingleCycleEconomics(
                _service.PlayerGangId,
                _service.GetIncomeHeatPenalty());
            if (econ.ZonesCount == 0 || econ.NetIncome <= 0)
            {
                return "TIDAK ADA SETORAN";
            }

            if (_service.IncomeMode == GangIncomeMode.LaunderedBank && econ.BankCredit > 0)
            {
                _tryApplyBankDelta?.Invoke(econ.BankCredit, "gang-turf-income", "Setoran Turf (Dev)");
                return $"+${econ.BankCredit:N0} BANK";
            }

            GangIncomeCycleResult forced = _service.TryProcessIncomeCycle(
                nowUnix + GangService.DefaultIncomeCycleSeconds + 10,
                _service.GetIncomeHeatPenalty(),
                (amt, title) => _tryApplyBankDelta != null && _tryApplyBankDelta(amt, "gang-turf-income", title),
                cycleDurationSeconds: 1);
            _service.SaveIfDirty();
            return forced.DirtyCashAdded > 0 ? $"+${forced.DirtyCashAdded:N0} KOTOR" : "SETORAN DIPROSES";
        }

        public string DevClearHeat()
        {
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _service.ResetGangHeat(nowUnix);
            _service.SaveIfDirty();
            return "HEAT GANG = 0%";
        }

        public string DevAdjustPrimaryRivalDiplomacy(int delta)
        {
            if (!_service.HasGang)
            {
                return "GABUNG GANG DULU";
            }

            string rivalId = null;
            IReadOnlyList<GangDefinition> factions = _service.GetBuiltinFactions();
            for (int i = 0; i < factions.Count; i++)
            {
                if (!string.Equals(factions[i].Id, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
                {
                    rivalId = factions[i].Id;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(rivalId))
            {
                return null;
            }

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            GangDiplomacyRecord rec = _service.AdjustDiplomacyStanding(rivalId, delta, nowUnix, "Penyesuaian Dev Tools");
            SendRivalDiplomacySms(rivalId, nowUnix, "dev_diplo");
            _service.SaveIfDirty();
            string name = _service.GetFaction(rivalId)?.Name ?? rivalId;
            return $"{name}: {rec.Standing} ({rec.Status})";
        }
    }
}
