using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public sealed partial class CrimeWitnessAndBoloEngine
    {
        public void Reset()
        {
            _lastUpdateMs = 0;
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
            _activeWitnesses.Clear();
            _investigationReportCount = 0;
            CurrentBoloPhase = BoloPhase.Idle;
            ActiveBolo = null;
            ActiveDpo = null;
            FastEscalationActive = false;
            _notifiedMissedCopHandles.Clear();
            LkpX = 0f;
            LkpY = 0f;
            LkpZ = 0f;
        }

        private void CompleteActiveWitness(long nowMs, bool enableWanted)
        {
            _activeWitnesses.Clear();

            if (!enableWanted)
            {
                _pendingWitnessBolo = null;
                return;
            }

            ActiveBolo = _pendingWitnessBolo;
            LkpX = _pendingCrimeX;
            LkpY = _pendingCrimeY;
            LkpZ = _pendingCrimeZ;

            // A second heavy crime (or a third report) during a live BOLO search is enough
            // evidence to stop investigating and start chasing.
            if (CurrentBoloPhase == BoloPhase.Investigating)
            {
                _investigationReportCount++;
                bool heavyCrime = _pendingCrimeKind == CrimeEventKind.Gunfire ||
                                  _pendingCrimeKind == CrimeEventKind.VehicularAssault ||
                                  _pendingCrimeKind == CrimeEventKind.VehicleTheft ||
                                  _pendingCrimeKind == CrimeEventKind.Murder;
                if (heavyCrime || _investigationReportCount >= 3)
                {
                    EnterHotPursuitFromReport(nowMs, _pendingCrimeX, _pendingCrimeY, _pendingCrimeZ);
                    _pendingWitnessBolo = null;
                    _notifiedMissedCopHandles.Clear();
                    _lastUpdateMs = nowMs;
                    return;
                }
            }
            else
            {
                _investigationReportCount = 1;
            }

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

        private void EnterHotPursuitFromReport(long nowMs, float x, float y, float z)
        {
            LkpX = x;
            LkpY = y;
            LkpZ = z;
            LastSeenX = x;
            LastSeenY = y;
            LastSeenZ = z;
            InitLastSeenMotion(nowMs, _pendingWitnessBolo != null && _pendingWitnessBolo.WasInVehicle);
            CurrentBoloPhase = BoloPhase.HotPursuit;
            _hotPursuitStartedMs = nowMs;
            _sawPositiveVanillaWanted = false;
            _pendingImmediateHotPursuitTrigger = true;
            _pendingWantedLevel = _pendingCrimeKind == CrimeEventKind.Gunfire ? 2 : 1;
            FastEscalationActive = false;
        }
    }
}
