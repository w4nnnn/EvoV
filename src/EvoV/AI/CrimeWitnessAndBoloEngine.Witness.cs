using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public sealed partial class CrimeWitnessAndBoloEngine
    {
        public void Reset()
        {
            _lastUpdateMs = 0;
            _witnessRemainingMs = 0;
            _investigationRemainingMs = 0;
            _hotPursuitStartedMs = 0;
            _searchingRemainingMs = 0;
            _dpoPatrolUntilMs = 0;
            LastSeenX = 0f;
            LastSeenY = 0f;
            LastSeenZ = 0f;
            ClearLastSeenMotion();
            _sawPositiveVanillaWanted = false;
            _pendingImmediateHotPursuitTrigger = false;
            _pendingWantedLevel = 1;
            _pendingWitnessBolo = null;
            ActiveWitnessPedHandle = 0;
            CurrentBoloPhase = BoloPhase.Idle;
            ActiveBolo = null;
            ActiveDpo = null;
            FastEscalationActive = false;
            _notifiedMissedCopHandles.Clear();
            LkpX = 0f;
            LkpY = 0f;
            LkpZ = 0f;
        }

        private void CancelActiveWitness()
        {
            ActiveWitnessPedHandle = 0;
            _witnessRemainingMs = 0;
            _pendingWitnessBolo = null;
        }

        private void CompleteActiveWitness(long nowMs, bool enableWanted)
        {
            ActiveWitnessPedHandle = 0;
            _witnessRemainingMs = 0;

            if (!enableWanted)
            {
                _pendingWitnessBolo = null;
                return;
            }

            ActiveBolo = _pendingWitnessBolo;
            LkpX = _pendingCrimeX;
            LkpY = _pendingCrimeY;
            LkpZ = _pendingCrimeZ;

            // If a persistent DPO/DPK exists and this new report matches it, a rare NPC tip
            // escalates the investigation (cops have prior info): wider recognition distance
            // and a looser change threshold.
            FastEscalationActive = false;
            if (ActiveDpo != null && ActiveDpo.TryMatch(_pendingWitnessBolo, GeneralBoloLosMeters, playerHoldingFirearm: false))
            {
                double roll = RollOverride != null ? RollOverride() : _rng.NextDouble();
                if (roll < DpoNpcReportChance)
                {
                    FastEscalationActive = true;
                }
            }

            _pendingWitnessBolo = null;
            _notifiedMissedCopHandles.Clear();
            _investigationRemainingMs = InvestigationDurationMs;
            CurrentBoloPhase = BoloPhase.Investigating;
            _lastUpdateMs = nowMs;
        }
    }
}
