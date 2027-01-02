using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Gangs;
using EvoV.Persistence;
using EvoV.Phone;
using Xunit;

namespace EvoV.Tests.Gangs
{
    public sealed class GangSystemTests
    {
        private static string CreateTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "evov_gang_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Fact]
        public void GangCatalog_DefaultFactionsAndZones_AreValidAndSeedJsonFile()
        {
            string tempDir = CreateTempDir();
            try
            {
                List<GangDefinition> factions = GangCatalog.LoadFactions(tempDir);
                Assert.Equal(6, factions.Count);
                Assert.True(File.Exists(Path.Combine(tempDir, "gangs", "factions.json")));

                IReadOnlyList<TurfZoneDefinition> zones = GangCatalog.GetDefaultZones();
                Assert.Equal(10, zones.Count);

                // Ensure no two turf zone area rectangles overlap on the map (flush shared borders allowed).
                for (int i = 0; i < zones.Count; i++)
                {
                    for (int j = i + 1; j < zones.Count; j++)
                    {
                        Assert.False(
                            zones[i].Area.Overlaps(zones[j].Area),
                            $"Zones '{zones[i].ZoneId}' and '{zones[j].ZoneId}' area bounds overlap.");
                    }
                }

                TurfZoneDefinition grove = GangCatalog.FindZoneContaining(95.0f, -1935.0f);
                Assert.NotNull(grove);
                Assert.Equal("grove_street", grove.ZoneId);
                Assert.Equal("ballas", grove.DefaultOwnerGangId);

                TurfZoneDefinition chamberlain = GangCatalog.FindZoneContaining(-222.35f, -1692.62f);
                Assert.NotNull(chamberlain);
                Assert.Equal("chamberlain_hills", chamberlain.ZoneId);
                Assert.Equal("families", chamberlain.DefaultOwnerGangId);

                TurfZoneDefinition linked = GangCatalog.FindZoneForShop("247_route68");
                Assert.NotNull(linked);
                Assert.Equal("harmony", linked.ZoneId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangCatalog_CorruptFactionsJson_FallsBackToDefaults()
        {
            string tempDir = CreateTempDir();
            try
            {
                string gangsDir = Path.Combine(tempDir, "gangs");
                Directory.CreateDirectory(gangsDir);
                File.WriteAllText(Path.Combine(gangsDir, "factions.json"), "{ invalid json !!!");

                List<GangDefinition> factions = GangCatalog.LoadFactions(tempDir);
                Assert.Equal(6, factions.Count);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangStore_RoundTripsCustomGangAndZones_AndIsIgnoredByProfileStore()
        {
            string tempDir = CreateTempDir();
            try
            {
                var store = new GangStore(tempDir);
                var service = new GangService(store);
                service.Load("slot_01");

                Assert.True(service.CreateCustomGang("Garuda Hitam", blipColor: 5, focus: GangAiFocus.Weapons).Success);
                Assert.True(service.SetZoneOwner("vespucci", GangCatalog.CustomPlayerGangId, strengthLevel: 3).Success);
                service.SetIncomeMode(GangIncomeMode.DirtyCash);
                service.Save();

                var reloaded = new GangService(store);
                reloaded.Load("slot_01");

                Assert.Equal(GangCatalog.CustomPlayerGangId, reloaded.PlayerGangId);
                Assert.Equal("Garuda Hitam", reloaded.GetPlayerGang()?.Name);
                Assert.Equal(GangIncomeMode.DirtyCash, reloaded.IncomeMode);

                TurfZoneState vespucci = reloaded.GetZoneState("vespucci");
                Assert.NotNull(vespucci);
                Assert.Equal(GangCatalog.CustomPlayerGangId, vespucci.OwnerGangId);
                Assert.Equal(3, vespucci.StrengthLevel);
                Assert.Equal(5, reloaded.GetZoneBlipColor("vespucci"));

                var profileStore = new ProfileStore(tempDir);
                Assert.Empty(profileStore.ListProfiles());
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangService_CreateCustomGang_RejectsTooShortOrTooLongNames()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_02");

                Assert.False(service.CreateCustomGang("AB").Success);
                Assert.False(service.CreateCustomGang("   ").Success);
                Assert.False(service.CreateCustomGang(new string('X', 33)).Success);
                Assert.False(service.HasGang);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangService_TryUpgradeZone_ValidatesOwnershipFundsAndMaxLevel()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_03");
                Assert.True(service.JoinFaction("families").Success);

                // Cannot upgrade rival zone (grove_street belongs to ballas in Canon GTA V)
                Assert.False(service.TryUpgradeZone("grove_street", (_, __) => true).Success);

                // Chamberlain Hills starts at Lv.2 for families -> upgrade cost at Lv.2 is $5,000
                int bank = 6000;
                GangOperationResult upg1 = service.TryUpgradeZone("chamberlain_hills", (cost, _) =>
                {
                    if (bank < cost) return false;
                    bank -= cost;
                    return true;
                });

                Assert.True(upg1.Success);
                Assert.Equal(5000, upg1.CostApplied);
                Assert.Equal(1000, bank);
                Assert.Equal(3, service.GetZoneState("chamberlain_hills").StrengthLevel);

                // Insufficient funds for Lv.3 -> Lv.4 ($8,500)
                GangOperationResult upgFail = service.TryUpgradeZone("chamberlain_hills", (cost, _) => bank >= cost);
                Assert.False(upgFail.Success);
                Assert.Equal(3, service.GetZoneState("chamberlain_hills").StrengthLevel);

                // Reaching MaxStrengthLevel blocks further upgrades
                service.SetZoneOwner("chamberlain_hills", "families", GangService.MaxStrengthLevel);
                Assert.Equal(0, service.GetUpgradeCost("chamberlain_hills"));
                Assert.False(service.TryUpgradeZone("chamberlain_hills", (_, __) => true).Success);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangService_IncomeCycles_RespectLaunderedBankAndDirtyCashModes()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_04");
                service.JoinFaction("families"); // Owns chamberlain_hills HQ (900, Lv.2, 2x HQ)

                // First call seeds baseline timestamp without paying
                int bankCredited = 0;
                GangIncomeCycleResult seed = service.TryProcessIncomeCycle(10_000, 1.0f, (amt, _) => { bankCredited += amt; return true; }, 1000);
                Assert.Equal(0, seed.CyclesProcessed);
                Assert.Equal(0, bankCredited);

                // Advance 2 cycles in LaunderedBank mode (65%)
                GangIncomeCycleResult bankRes = service.TryProcessIncomeCycle(12_500, 1.0f, (amt, _) => { bankCredited += amt; return true; }, 1000);
                Assert.Equal(2, bankRes.CyclesProcessed);
                Assert.Equal(1, bankRes.ZonesCount);
                Assert.True(bankRes.BankCredit > 0);
                Assert.Equal(bankRes.BankCredit, bankCredited);
                Assert.Equal(0, bankRes.DirtyCashAdded);

                // Switch to DirtyCash mode (100% net to pending dirty cash)
                service.SetIncomeMode(GangIncomeMode.DirtyCash);
                GangIncomeCycleResult dirtyRes = service.TryProcessIncomeCycle(13_500, 0.65f, (_, __) => true, 1000);
                Assert.Equal(1, dirtyRes.CyclesProcessed);
                Assert.Equal(0, dirtyRes.BankCredit);
                Assert.True(dirtyRes.DirtyCashAdded > 0);
                Assert.Equal(dirtyRes.DirtyCashAdded, service.PendingDirtyCash);

                int collected = service.CollectPendingDirtyCash();
                Assert.Equal(dirtyRes.DirtyCashAdded, collected);
                Assert.Equal(0, service.PendingDirtyCash);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void PhoneState_TurfNetApp_NavigatesJoinUpgradeAndLeaveActions()
        {
            string tempDir = CreateTempDir();
            try
            {
                var gangService = new GangService(new GangStore(tempDir));
                gangService.Load("slot_phone");

                var phone = new PhoneState
                {
                    GangServiceProvider = () => gangService
                };

                phone.Open(1000);
                // Move from Messages (dock col 0) up to Property (top col 0), then left to TurfNet (top col 2)
                phone.NavigateUp();
                phone.NavigateLeft();
                Assert.Equal((int)PhoneAppId.Gangs, phone.HomeSelectedIndex);

                phone.Activate();
                Assert.Equal(PhoneScreen.GangsHub, phone.CurrentScreen);

                // Row 0 when no gang = Create Custom Gang
                PhoneActionResult createRes = phone.Activate();
                Assert.Equal(PhoneActionKind.GangCreateCustom, createRes.Kind);

                // Move down to row 1 = Families and activate
                phone.NavigateDown();
                PhoneActionResult joinRes = phone.Activate();
                Assert.Equal(PhoneActionKind.GangJoinFaction, joinRes.Kind);
                Assert.Equal("families", joinRes.PropertyId);

                // Apply join and test active gang rows
                gangService.JoinFaction("families");
                PhoneActionResult modeRes = phone.Activate(); // row 0 = Toggle Income Mode
                Assert.Equal(PhoneActionKind.GangToggleIncomeMode, modeRes.Kind);

                phone.NavigateDown(); // row 1 = Collect Dirty Cash
                PhoneActionResult collectRes = phone.Activate();
                Assert.Equal(PhoneActionKind.GangCollectDirtyCash, collectRes.Kind);

                phone.NavigateDown(); // row 2 = Call Backup
                PhoneActionResult backupRes = phone.Activate();
                Assert.Equal(PhoneActionKind.GangCallBackup, backupRes.Kind);

                phone.NavigateDown(); // row 3 = First zone (chamberlain_hills)
                PhoneActionResult zoneRes = phone.Activate();
                Assert.Equal(PhoneActionKind.GangUpgradeOrWaypointZone, zoneRes.Kind);
                Assert.Equal("chamberlain_hills", zoneRes.PropertyId);

                // Switch to Tab 1 (Area Map) via Right arrow and navigate areas
                phone.NavigateRight();
                Assert.Equal(1, phone.GangsTabIndex);
                phone.NavigateDown();
                Assert.Equal(1, phone.GangsMapZoneIndex);
                PhoneActionResult mapAct = phone.Activate();
                Assert.Equal(PhoneActionKind.GangUpgradeOrWaypointZone, mapAct.Kind);
                Assert.Equal("grove_street", mapAct.PropertyId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangCatalog_AreaBoundsAndHqHoods_AreValidAndNonOverlapping()
        {
            IReadOnlyList<TurfZoneDefinition> zones = GangCatalog.GetDefaultZones();
            int hqCount = 0;
            int neutralCount = 0;

            for (int i = 0; i < zones.Count; i++)
            {
                TurfZoneDefinition z = zones[i];
                Assert.True(z.Area.Width > 0f && z.Area.Height > 0f, $"Zone '{z.ZoneId}' must have positive area dimensions.");
                Assert.True(z.ContainsPoint(z.CenterX, z.CenterY), $"Zone '{z.ZoneId}' area bounds must contain its center.");

                if (z.IsHoodHq)
                {
                    hqCount++;
                }

                if (string.IsNullOrWhiteSpace(z.DefaultOwnerGangId))
                {
                    neutralCount++;
                }
            }

            Assert.Equal(10, zones.Count);
            Assert.Equal(6, hqCount);
            Assert.Equal(4, neutralCount);
        }

        [Fact]
        public void GangService_DirectAttackEligibility_AllowsNeutralAndRivalHoodsWithoutBufferLock()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_hq_rules");
                Assert.True(service.JoinFaction("families").Success);

                // Own HQ cannot be attacked
                GangAttackEligibility ownHq = service.EvaluateAttackEligibility("chamberlain_hills", "families");
                Assert.False(ownHq.CanAttack);

                // Rival HQ (Ballas Grove Street) can be attacked directly without buffer lock
                GangAttackEligibility rivalHq = service.EvaluateAttackEligibility("grove_street", "families");
                Assert.True(rivalHq.CanAttack);
                Assert.False(rivalHq.IsHqLocked);

                // Neutral zone (Paleto Bay) can also be claimed directly
                GangAttackEligibility neutralZone = service.EvaluateAttackEligibility("paleto_bay", "families");
                Assert.True(neutralZone.CanAttack);

                // Verify HQ capture bonus vs regular capture bonus and 2x HQ passive income
                Assert.Equal(GangService.HqCaptureBonusCash, service.GetCaptureBonus("grove_street"));
                Assert.Equal(GangService.RegularCaptureBonusCash, service.GetCaptureBonus("paleto_bay"));

                // HQ passive income (chamberlain_hills is HQ: 900 * 1.25 * 2 = 2250)
                GangIncomeCycleResult econ = service.ComputeSingleCycleEconomics("families", 1.0f);
                Assert.True(econ.GrossIncome >= 2200);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
