using System;
using System.Collections.Generic;

namespace EvoV.Gangs
{
    public enum GangWarPhase
    {
        Idle = 0,
        Provoked = 1,
        ActiveWave = 2,
        Resolved = 3,
        Cleanup = 4
    }

    public enum GangWarOutcome
    {
        None = 0,
        Victory = 1,
        DefeatPlayerDied = 2,
        DefeatLeftZone = 3,
        Aborted = 4
    }

    public enum GangWarMode
    {
        Takeover = 0,
        Hit = 1
    }

    public enum GangCombatMovement
    {
        Stationary = 0,
        Defensive = 1,
        Offensive = 2,
        Suicidal = 3
    }

    public readonly struct GangWarBudget
    {
        public int MaxEnemyAlive { get; }
        public int MaxAllyAlive { get; }
        public int Wave1Tickets { get; }
        public int Wave2Tickets { get; }
        public int Wave3Tickets { get; }
        public int TotalTickets => Wave1Tickets + Wave2Tickets + Wave3Tickets;

        public GangWarBudget(int maxEnemyAlive, int maxAllyAlive, int wave1, int wave2, int wave3)
        {
            MaxEnemyAlive = maxEnemyAlive;
            MaxAllyAlive = maxAllyAlive;
            Wave1Tickets = wave1;
            Wave2Tickets = wave2;
            Wave3Tickets = wave3;
        }

        public int GetWaveTickets(int waveNumber)
        {
            switch (waveNumber)
            {
                case 1: return Wave1Tickets;
                case 2: return Wave2Tickets;
                case 3: return Wave3Tickets;
                default: return 0;
            }
        }

        public static GangWarBudget ForZoneStrength(int strengthLevel)
        {
            int level = strengthLevel < 1 ? 1 : (strengthLevel > 5 ? 5 : strengthLevel);
            int maxEnemy = Math.Min(8, 5 + level);                 // Lv1=6, Lv2=7, Lv3..5=8
            int maxAlly = Math.Min(6, 3 + ((level + 1) / 2));      // Lv1..2=4, Lv3..4=5, Lv5=6
            int w1 = 4 + level;                                    // 5..9
            int w2 = 5 + level;                                    // 6..10
            int w3 = 5 + (level * 2);                              // 7..15 (Total: 18..34)
            return new GangWarBudget(maxEnemy, maxAlly, w1, w2, w3);
        }

        public static GangWarBudget ForHit(int strengthLevel)
        {
            int level = strengthLevel < 1 ? 1 : (strengthLevel > 5 ? 5 : strengthLevel);
            int maxEnemy = Math.Min(7, 4 + level);                 // Lv1=5, Lv2=6, Lv3..5=7
            int w1 = 4 + level;                                    // 5..9 (1 wave skirmish)
            return new GangWarBudget(maxEnemy, maxAllyAlive: 4, wave1: w1, wave2: 0, wave3: 0);
        }
    }

    public readonly struct GangWarTickDecision
    {
        public int EnemiesToSpawn { get; }
        public bool WaveAdvanced { get; }
        public int CurrentWave { get; }
        public GangWarOutcome ResolvedOutcome { get; }
        public bool IsInIntermission { get; }

        public GangWarTickDecision(
            int enemiesToSpawn,
            bool waveAdvanced,
            int currentWave,
            GangWarOutcome resolvedOutcome,
            bool isInIntermission)
        {
            EnemiesToSpawn = enemiesToSpawn;
            WaveAdvanced = waveAdvanced;
            CurrentWave = currentWave;
            ResolvedOutcome = resolvedOutcome;
            IsInIntermission = isInIntermission;
        }
    }

    /// <summary>
    /// Pure C# 5-state machine governing 3-wave ticket-based turf wars with strict ped caps and anti-flood math.
    /// </summary>
    public sealed class GangWarEngine
    {
        public const int TotalWaves = 3;
        public const int HitTotalWaves = 1;
        public const int ProvocationKillsRequired = 3;
        public const long ProvocationWindowMs = 60_000;
        public const long OutOfZoneGraceMs = 30_000;
        public const long WaveIntermissionMs = 4_000;
        public const float MinSpawnDistanceMeters = 28f;
        public const float MaxSpawnDistanceMeters = 75f;
        public const float AntiFloodMinSpacingMeters = 6f;
        public const long StuckReissueIntervalMs = 12_000;

        private string _provocationZoneId = string.Empty;
        private int _provocationKillCount;
        private long _provocationLastKillMs;

        private long _outOfZoneStartedMs = -1;
        private long _intermissionUntilMs = -1;

        public GangWarPhase Phase { get; private set; } = GangWarPhase.Idle;
        public GangWarOutcome Outcome { get; private set; } = GangWarOutcome.None;
        public GangWarMode Mode { get; private set; } = GangWarMode.Takeover;
        public string ActiveZoneId { get; private set; } = string.Empty;
        public string AttackerGangId { get; private set; } = string.Empty;
        public string DefenderGangId { get; private set; } = string.Empty;
        public bool IsPlayerDefending { get; private set; }
        public int CurrentWave { get; private set; }
        public int TargetWaveCount => Mode == GangWarMode.Hit ? HitTotalWaves : TotalWaves;
        public int WaveTicketsRemaining { get; private set; }
        public int EnemiesKilled { get; private set; }
        public GangWarBudget Budget { get; private set; }

        public bool IsWarActive => Phase == GangWarPhase.Provoked || Phase == GangWarPhase.ActiveWave;

        public int TotalEnemyTicketsRemaining
        {
            get
            {
                if (Phase != GangWarPhase.ActiveWave)
                {
                    return 0;
                }

                int total = Math.Max(0, WaveTicketsRemaining);
                for (int w = CurrentWave + 1; w <= TargetWaveCount; w++)
                {
                    total += Budget.GetWaveTickets(w);
                }

                return total;
            }
        }

        public long GetOutOfZoneRemainingMs(long nowMs)
        {
            if (_outOfZoneStartedMs < 0 || Phase != GangWarPhase.ActiveWave)
            {
                return OutOfZoneGraceMs;
            }

            long elapsed = Math.Max(0, nowMs - _outOfZoneStartedMs);
            return Math.Max(0, OutOfZoneGraceMs - elapsed);
        }

        public bool RegisterProvocationKill(
            string zoneId,
            string attackerGangId,
            string defenderGangId,
            int zoneStrengthLevel,
            long nowMs)
        {
            if (Phase != GangWarPhase.Idle || string.IsNullOrWhiteSpace(zoneId) || string.IsNullOrWhiteSpace(attackerGangId))
            {
                return false;
            }

            if (!string.Equals(_provocationZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                (nowMs - _provocationLastKillMs) > ProvocationWindowMs)
            {
                _provocationZoneId = zoneId;
                _provocationKillCount = 0;
            }

            _provocationKillCount++;
            _provocationLastKillMs = nowMs;

            if (_provocationKillCount < ProvocationKillsRequired)
            {
                return false;
            }

            _provocationKillCount = 0;
            _provocationZoneId = string.Empty;
            return StartWar(
                zoneId,
                attackerGangId,
                defenderGangId,
                zoneStrengthLevel,
                nowMs,
                isPlayerDefending: false,
                mode: GangWarMode.Hit);
        }

        public bool StartWar(
            string zoneId,
            string attackerGangId,
            string defenderGangId,
            int zoneStrengthLevel,
            long nowMs,
            bool isPlayerDefending = false,
            GangWarMode mode = GangWarMode.Takeover)
        {
            if (Phase != GangWarPhase.Idle ||
                string.IsNullOrWhiteSpace(zoneId) ||
                string.IsNullOrWhiteSpace(attackerGangId))
            {
                return false;
            }

            ActiveZoneId = zoneId;
            AttackerGangId = attackerGangId;
            DefenderGangId = defenderGangId ?? string.Empty;
            IsPlayerDefending = isPlayerDefending;
            Mode = mode;
            Budget = mode == GangWarMode.Hit
                ? GangWarBudget.ForHit(zoneStrengthLevel)
                : GangWarBudget.ForZoneStrength(zoneStrengthLevel);
            CurrentWave = 1;
            WaveTicketsRemaining = Budget.GetWaveTickets(1);
            EnemiesKilled = 0;
            Outcome = GangWarOutcome.None;
            _outOfZoneStartedMs = -1;
            _intermissionUntilMs = -1;
            Phase = GangWarPhase.ActiveWave;
            return true;
        }

        public GangWarTickDecision Tick(
            long nowMs,
            bool isPlayerAlive,
            bool isPlayerInsideZone,
            int aliveEnemies)
        {
            if (Phase != GangWarPhase.ActiveWave)
            {
                return new GangWarTickDecision(0, false, CurrentWave, Outcome, false);
            }

            if (!isPlayerAlive)
            {
                return ResolveWar(GangWarOutcome.DefeatPlayerDied);
            }

            if (!isPlayerInsideZone)
            {
                if (_outOfZoneStartedMs < 0)
                {
                    _outOfZoneStartedMs = nowMs;
                }
                else if (nowMs - _outOfZoneStartedMs >= OutOfZoneGraceMs)
                {
                    return ResolveWar(GangWarOutcome.DefeatLeftZone);
                }
            }
            else
            {
                _outOfZoneStartedMs = -1;
            }

            int clampedAlive = Math.Max(0, aliveEnemies);

            // Handle intermission between waves
            if (_intermissionUntilMs >= 0)
            {
                if (nowMs < _intermissionUntilMs)
                {
                    return new GangWarTickDecision(0, false, CurrentWave, GangWarOutcome.None, true);
                }

                _intermissionUntilMs = -1;
                CurrentWave++;
                WaveTicketsRemaining = Budget.GetWaveTickets(CurrentWave);
                int initialBatch = Math.Min(WaveTicketsRemaining, Math.Max(0, Budget.MaxEnemyAlive - clampedAlive));
                return new GangWarTickDecision(initialBatch, true, CurrentWave, GangWarOutcome.None, false);
            }

            // Check wave completion
            if (WaveTicketsRemaining <= 0 && clampedAlive == 0)
            {
                if (CurrentWave >= TargetWaveCount)
                {
                    return ResolveWar(GangWarOutcome.Victory);
                }

                _intermissionUntilMs = nowMs + WaveIntermissionMs;
                return new GangWarTickDecision(0, false, CurrentWave, GangWarOutcome.None, true);
            }

            int room = Math.Max(0, Budget.MaxEnemyAlive - clampedAlive);
            int toSpawn = Math.Min(WaveTicketsRemaining, room);
            return new GangWarTickDecision(toSpawn, false, CurrentWave, GangWarOutcome.None, false);
        }

        public void ConsumeEnemySpawnTickets(int count)
        {
            if (count <= 0 || Phase != GangWarPhase.ActiveWave)
            {
                return;
            }

            WaveTicketsRemaining = Math.Max(0, WaveTicketsRemaining - count);
        }

        public void RecordEnemyKilled()
        {
            if (Phase == GangWarPhase.ActiveWave)
            {
                EnemiesKilled++;
            }
        }

        public void AbortWar()
        {
            if (Phase == GangWarPhase.Idle || Phase == GangWarPhase.Cleanup)
            {
                return;
            }

            ResolveWar(GangWarOutcome.Aborted);
        }

        public void BeginCleanup()
        {
            if (Phase == GangWarPhase.Resolved)
            {
                Phase = GangWarPhase.Cleanup;
            }
        }

        public void CompleteCleanup()
        {
            Phase = GangWarPhase.Idle;
            Outcome = GangWarOutcome.None;
            Mode = GangWarMode.Takeover;
            ActiveZoneId = string.Empty;
            AttackerGangId = string.Empty;
            DefenderGangId = string.Empty;
            IsPlayerDefending = false;
            CurrentWave = 0;
            WaveTicketsRemaining = 0;
            EnemiesKilled = 0;
            _outOfZoneStartedMs = -1;
            _intermissionUntilMs = -1;
            _provocationKillCount = 0;
            _provocationZoneId = string.Empty;
        }

        /// <summary>
        /// Attackers push aggressively (Offensive); defenders mix 60% Defensive / 40% Offensive to avoid stalemates.
        /// </summary>
        public static GangCombatMovement SelectCombatMovement(bool isAttacker, int spawnIndex)
        {
            if (isAttacker)
            {
                return GangCombatMovement.Offensive;
            }

            int mod = Math.Abs(spawnIndex) % 5;
            return mod < 3 ? GangCombatMovement.Defensive : GangCombatMovement.Offensive;
        }

        /// <summary>
        /// Enforces safe spawn distance (28–75 m from player) and anti-flood spacing (>= 6 m from existing peds).
        /// </summary>
        public static bool IsSpawnPointSafe(
            float candidateX,
            float candidateY,
            float playerX,
            float playerY,
            IReadOnlyList<(float X, float Y)> existingPedPositions)
        {
            float dxPlayer = candidateX - playerX;
            float dyPlayer = candidateY - playerY;
            float playerDistSq = dxPlayer * dxPlayer + dyPlayer * dyPlayer;
            if (playerDistSq < MinSpawnDistanceMeters * MinSpawnDistanceMeters ||
                playerDistSq > MaxSpawnDistanceMeters * MaxSpawnDistanceMeters)
            {
                return false;
            }

            if (existingPedPositions != null)
            {
                float minSpacingSq = AntiFloodMinSpacingMeters * AntiFloodMinSpacingMeters;
                for (int i = 0; i < existingPedPositions.Count; i++)
                {
                    float dx = candidateX - existingPedPositions[i].X;
                    float dy = candidateY - existingPedPositions[i].Y;
                    if (dx * dx + dy * dy < minSpacingSq)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private GangWarTickDecision ResolveWar(GangWarOutcome outcome)
        {
            Outcome = outcome;
            Phase = GangWarPhase.Resolved;
            _intermissionUntilMs = -1;
            _outOfZoneStartedMs = -1;
            return new GangWarTickDecision(0, false, CurrentWave, outcome, false);
        }
    }
}
