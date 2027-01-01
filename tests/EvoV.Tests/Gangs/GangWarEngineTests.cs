using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Gangs;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests.Gangs
{
    public sealed class GangWarEngineTests
    {
        private static string CreateTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "evov_gang_war_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Fact]
        public void GangWarBudget_ForZoneStrength_RespectsCapsAndTicketScaling()
        {
            GangWarBudget lv1 = GangWarBudget.ForZoneStrength(1);
            Assert.Equal(6, lv1.MaxEnemyAlive);
            Assert.Equal(4, lv1.MaxAllyAlive);
            Assert.Equal(5, lv1.Wave1Tickets);
            Assert.Equal(6, lv1.Wave2Tickets);
            Assert.Equal(7, lv1.Wave3Tickets);
            Assert.Equal(18, lv1.TotalTickets);

            GangWarBudget lv3 = GangWarBudget.ForZoneStrength(3);
            Assert.Equal(8, lv3.MaxEnemyAlive);
            Assert.Equal(5, lv3.MaxAllyAlive);
            Assert.Equal(26, lv3.TotalTickets);

            GangWarBudget lv5 = GangWarBudget.ForZoneStrength(5);
            Assert.Equal(8, lv5.MaxEnemyAlive);
            Assert.Equal(6, lv5.MaxAllyAlive);
            Assert.Equal(9, lv5.Wave1Tickets);
            Assert.Equal(10, lv5.Wave2Tickets);
            Assert.Equal(15, lv5.Wave3Tickets);
            Assert.Equal(34, lv5.TotalTickets);

            // Clamping out-of-range levels
            Assert.Equal(lv1.TotalTickets, GangWarBudget.ForZoneStrength(0).TotalTickets);
            Assert.Equal(lv5.TotalTickets, GangWarBudget.ForZoneStrength(99).TotalTickets);
        }

        [Fact]
        public void GangWarEngine_ProvocationKills_TriggerWarOnThirdKillAndResetAfterWindow()
        {
            var engine = new GangWarEngine();

            Assert.False(engine.RegisterProvocationKill("chamberlain_hills", "families", "ballas", 2, nowMs: 1_000));
            Assert.False(engine.RegisterProvocationKill("chamberlain_hills", "families", "ballas", 2, nowMs: 10_000));
            Assert.Equal(GangWarPhase.Idle, engine.Phase);

            // Window expired (> 60s) -> counter resets to 1
            Assert.False(engine.RegisterProvocationKill("chamberlain_hills", "families", "ballas", 2, nowMs: 80_000));
            Assert.False(engine.RegisterProvocationKill("chamberlain_hills", "families", "ballas", 2, nowMs: 90_000));
            Assert.Equal(GangWarPhase.Idle, engine.Phase);

            // Third kill within window -> triggers 1-wave Hit skirmish (staged escalation)
            Assert.True(engine.RegisterProvocationKill("chamberlain_hills", "families", "ballas", 2, nowMs: 100_000));
            Assert.Equal(GangWarPhase.ActiveWave, engine.Phase);
            Assert.Equal(GangWarMode.Hit, engine.Mode);
            Assert.Equal(GangWarEngine.HitTotalWaves, engine.TargetWaveCount);
            Assert.True(engine.IsWarActive);
            Assert.Equal("chamberlain_hills", engine.ActiveZoneId);
            Assert.Equal(1, engine.CurrentWave);
            Assert.Equal(6, engine.TotalEnemyTicketsRemaining); // Lv2 Hit = 4 + 2 = 6 tickets, 1 wave only

            // Clearing wave 1 immediately resolves Hit as Victory (no Wave 2/3)
            engine.ConsumeEnemySpawnTickets(6);
            for (int i = 0; i < 6; i++) engine.RecordEnemyKilled();
            GangWarTickDecision hitWin = engine.Tick(110_000, isPlayerAlive: true, isPlayerInsideZone: true, aliveEnemies: 0);
            Assert.Equal(GangWarOutcome.Victory, hitWin.ResolvedOutcome);
            Assert.Equal(GangWarPhase.Resolved, engine.Phase);
        }

        [Fact]
        public void GangService_RecordHitResult_WeakensRivalStrengthWithoutTransferringOwnershipOrCooldown()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_hit");
                service.JoinFaction("families");
                service.SetZoneOwner("grove_street", "ballas", strengthLevel: 3);

                long nowUnix = 1_700_000_000;
                Assert.Equal(1500, service.GetHitLootBonus(3));

                // First Hit victory drops Lv.3 -> Lv.2, keeps Ballas as owner, no 30-min war cooldown
                GangOperationResult hit1 = service.RecordHitResult("grove_street", "families", "ballas", GangWarOutcome.Victory);
                Assert.True(hit1.Success);
                Assert.Equal("ballas", service.GetZoneState("grove_street").OwnerGangId);
                Assert.Equal(2, service.GetZoneState("grove_street").StrengthLevel);
                Assert.False(service.IsZoneOnWarCooldown("grove_street", nowUnix + 10));

                // Second Hit drops Lv.2 -> Lv.1; third Hit at Lv.1 still succeeds without flipping ownership
                Assert.True(service.RecordHitResult("grove_street", "families", "ballas", GangWarOutcome.Victory).Success);
                Assert.Equal(1, service.GetZoneState("grove_street").StrengthLevel);
                Assert.True(service.RecordHitResult("grove_street", "families", "ballas", GangWarOutcome.Victory).Success);
                Assert.Equal("ballas", service.GetZoneState("grove_street").OwnerGangId);
                Assert.Equal(1, service.GetZoneState("grove_street").StrengthLevel);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangWarEngine_FullThreeWaveVictoryFlow_RespectsCapsIntermissionAndCleanup()
        {
            var engine = new GangWarEngine();
            Assert.True(engine.StartWar("chamberlain_hills", "families", "ballas", zoneStrengthLevel: 1, nowMs: 1_000));
            // Lv1 budget: MaxEnemyAlive=6, Wave1=5, Wave2=6, Wave3=7 (Total 18)
            Assert.Equal(18, engine.TotalEnemyTicketsRemaining);

            // Wave 1 spawn
            GangWarTickDecision d1 = engine.Tick(1_250, isPlayerAlive: true, isPlayerInsideZone: true, aliveEnemies: 0);
            Assert.Equal(5, d1.EnemiesToSpawn);
            Assert.False(d1.WaveAdvanced);
            engine.ConsumeEnemySpawnTickets(5);
            Assert.Equal(0, engine.WaveTicketsRemaining);
            Assert.Equal(13, engine.TotalEnemyTicketsRemaining);

            // While enemies alive, nothing more to spawn
            GangWarTickDecision d1Busy = engine.Tick(2_000, true, true, aliveEnemies: 3);
            Assert.Equal(0, d1Busy.EnemiesToSpawn);
            Assert.Equal(GangWarOutcome.None, d1Busy.ResolvedOutcome);

            // Wave 1 cleared -> enters 4s intermission
            for (int i = 0; i < 5; i++) engine.RecordEnemyKilled();
            GangWarTickDecision d1Done = engine.Tick(5_000, true, true, aliveEnemies: 0);
            Assert.True(d1Done.IsInIntermission);
            Assert.Equal(1, engine.CurrentWave);

            // Still in intermission at +2s
            GangWarTickDecision d1Wait = engine.Tick(7_000, true, true, aliveEnemies: 0);
            Assert.True(d1Wait.IsInIntermission);
            Assert.Equal(0, d1Wait.EnemiesToSpawn);

            // Intermission ends at +4s -> advances to Wave 2 (6 tickets)
            GangWarTickDecision d2Start = engine.Tick(9_000, true, true, aliveEnemies: 0);
            Assert.True(d2Start.WaveAdvanced);
            Assert.Equal(2, d2Start.CurrentWave);
            Assert.Equal(6, d2Start.EnemiesToSpawn);
            engine.ConsumeEnemySpawnTickets(6);

            // Wave 2 cleared -> intermission -> Wave 3 (7 tickets, capped at 6 alive initially)
            for (int i = 0; i < 6; i++) engine.RecordEnemyKilled();
            GangWarTickDecision d2Done = engine.Tick(15_000, true, true, aliveEnemies: 0);
            Assert.True(d2Done.IsInIntermission);

            GangWarTickDecision d3Start = engine.Tick(19_000, true, true, aliveEnemies: 0);
            Assert.True(d3Start.WaveAdvanced);
            Assert.Equal(3, d3Start.CurrentWave);
            Assert.Equal(6, d3Start.EnemiesToSpawn); // MaxEnemyAlive cap = 6
            engine.ConsumeEnemySpawnTickets(6);
            Assert.Equal(1, engine.WaveTicketsRemaining);

            // 1 enemy dies -> spawns remaining 1 ticket
            engine.RecordEnemyKilled();
            GangWarTickDecision d3Refill = engine.Tick(22_000, true, true, aliveEnemies: 5);
            Assert.Equal(1, d3Refill.EnemiesToSpawn);
            engine.ConsumeEnemySpawnTickets(1);
            Assert.Equal(0, engine.TotalEnemyTicketsRemaining);

            // All Wave 3 enemies eliminated -> Victory!
            for (int i = 0; i < 6; i++) engine.RecordEnemyKilled();
            GangWarTickDecision win = engine.Tick(30_000, true, true, aliveEnemies: 0);
            Assert.Equal(GangWarOutcome.Victory, win.ResolvedOutcome);
            Assert.Equal(GangWarPhase.Resolved, engine.Phase);
            Assert.Equal(18, engine.EnemiesKilled);

            engine.BeginCleanup();
            Assert.Equal(GangWarPhase.Cleanup, engine.Phase);
            engine.CompleteCleanup();
            Assert.Equal(GangWarPhase.Idle, engine.Phase);
            Assert.False(engine.IsWarActive);
        }

        [Fact]
        public void GangWarEngine_DefeatConditions_PlayerDeathAndOutOfZoneGraceTimer()
        {
            // Case 1: Player dies
            var engineDeath = new GangWarEngine();
            engineDeath.StartWar("davis", "families", "ballas", 2, nowMs: 1_000);
            GangWarTickDecision deadRes = engineDeath.Tick(2_000, isPlayerAlive: false, isPlayerInsideZone: true, aliveEnemies: 4);
            Assert.Equal(GangWarOutcome.DefeatPlayerDied, deadRes.ResolvedOutcome);
            Assert.Equal(GangWarPhase.Resolved, engineDeath.Phase);

            // Case 2: Player leaves zone, returns before 30s (timer resets), then leaves for full 30s
            var engineLeave = new GangWarEngine();
            engineLeave.StartWar("davis", "families", "ballas", 2, nowMs: 1_000);

            GangWarTickDecision left1 = engineLeave.Tick(10_000, true, isPlayerInsideZone: false, aliveEnemies: 4);
            Assert.Equal(GangWarOutcome.None, left1.ResolvedOutcome);
            Assert.Equal(GangWarEngine.OutOfZoneGraceMs, engineLeave.GetOutOfZoneRemainingMs(10_000));

            GangWarTickDecision left2 = engineLeave.Tick(30_000, true, isPlayerInsideZone: false, aliveEnemies: 4);
            Assert.Equal(GangWarOutcome.None, left2.ResolvedOutcome);
            Assert.Equal(10_000, engineLeave.GetOutOfZoneRemainingMs(30_000));

            // Return inside zone resets timer
            engineLeave.Tick(35_000, true, isPlayerInsideZone: true, aliveEnemies: 4);
            Assert.Equal(GangWarEngine.OutOfZoneGraceMs, engineLeave.GetOutOfZoneRemainingMs(35_000));

            // Leave again and stay out >= 30s -> DefeatLeftZone
            engineLeave.Tick(40_000, true, isPlayerInsideZone: false, aliveEnemies: 4);
            GangWarTickDecision defeatLeft = engineLeave.Tick(70_000, true, isPlayerInsideZone: false, aliveEnemies: 4);
            Assert.Equal(GangWarOutcome.DefeatLeftZone, defeatLeft.ResolvedOutcome);
            Assert.Equal(GangWarPhase.Resolved, engineLeave.Phase);
        }

        [Fact]
        public void GangWarEngine_CombatMovementAndAntiFloodSpawnSafety()
        {
            // Attackers always Offensive
            for (int i = 0; i < 10; i++)
            {
                Assert.Equal(GangCombatMovement.Offensive, GangWarEngine.SelectCombatMovement(isAttacker: true, i));
            }

            // Defenders 60% Defensive (3/5), 40% Offensive (2/5)
            int defensive = 0;
            int offensive = 0;
            for (int i = 0; i < 10; i++)
            {
                GangCombatMovement m = GangWarEngine.SelectCombatMovement(isAttacker: false, i);
                if (m == GangCombatMovement.Defensive) defensive++;
                else if (m == GangCombatMovement.Offensive) offensive++;
            }
            Assert.Equal(6, defensive);
            Assert.Equal(4, offensive);

            // Spawn distance & anti-flood checks (player at 0,0)
            var existing = new List<(float X, float Y)> { (40f, 0f) };

            // Too close (< 28m)
            Assert.False(GangWarEngine.IsSpawnPointSafe(20f, 0f, 0f, 0f, existing));
            // Too far (> 75m)
            Assert.False(GangWarEngine.IsSpawnPointSafe(80f, 0f, 0f, 0f, existing));
            // Too close to existing ped (< 6m)
            Assert.False(GangWarEngine.IsSpawnPointSafe(43f, 2f, 0f, 0f, existing));
            // Valid safe spot (40m away from player, > 6m from existing ped)
            Assert.True(GangWarEngine.IsSpawnPointSafe(0f, 45f, 0f, 0f, existing));
        }

        [Fact]
        public void GangService_RecordWarResultAndBackupCost_UpdateOwnershipCooldownAndCounters()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_war");
                service.JoinFaction("families");

                Assert.Equal(1350, service.GetBackupCost(3));
                Assert.Equal(450, service.GetBackupCost(1));
                Assert.Equal(450, service.GetBackupCost(0)); // clamped to min 1

                // Attack & win Ballas zone chamberlain_hills
                long nowUnix = 1_700_000_000;
                GangOperationResult winRes = service.RecordWarResult(
                    "chamberlain_hills",
                    attackerGangId: "families",
                    defenderGangId: "ballas",
                    outcome: GangWarOutcome.Victory,
                    isPlayerDefending: false,
                    nowUnix: nowUnix);

                Assert.True(winRes.Success);
                TurfZoneState zst = service.GetZoneState("chamberlain_hills");
                Assert.Equal("families", zst.OwnerGangId);
                Assert.Equal(1, zst.StrengthLevel);
                Assert.True(service.IsZoneOnWarCooldown("chamberlain_hills", nowUnix + 60));
                Assert.False(service.IsZoneOnWarCooldown("chamberlain_hills", nowUnix + GangService.DefaultWarCooldownSeconds + 1));

                // Defend & lose grove_street -> ownership flips to attacker (vagos)
                GangOperationResult loseDef = service.RecordWarResult(
                    "grove_street",
                    attackerGangId: "vagos",
                    defenderGangId: "families",
                    outcome: GangWarOutcome.DefeatPlayerDied,
                    isPlayerDefending: true,
                    nowUnix: nowUnix + 5000);

                Assert.False(loseDef.Success);
                Assert.Equal("vagos", service.GetZoneState("grove_street").OwnerGangId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
