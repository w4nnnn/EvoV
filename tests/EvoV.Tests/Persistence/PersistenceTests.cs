using System;
using System.IO;
using System.Linq;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests.Persistence
{
    public class PersistenceTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "evov-tests-" + Guid.NewGuid().ToString("N"));

        public PersistenceTests() => Directory.CreateDirectory(_tempDir);

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        [Fact]
        public void ConfigStore_RoundTripAndCorruptFallback_WorksWithoutThrowing()
        {
            string path = Path.Combine(_tempDir, "config.json");
            var store = new ConfigStore(path);

            EvoVConfig cfg = store.LoadOrCreate();
            cfg.ToggleMenuKey = "F9";
            cfg.PedDensity = 0.45f;
            store.Save(cfg);

            EvoVConfig reloaded = store.LoadOrCreate();
            Assert.Equal("F9", reloaded.ToggleMenuKey);
            Assert.Equal(0.45f, reloaded.PedDensity);

            File.WriteAllText(path, "{ broken json !!!");
            EvoVConfig recovered = store.LoadOrCreate();
            Assert.Equal("F7", recovered.ToggleMenuKey);
            Assert.NotEmpty(Directory.GetFiles(_tempDir, "config.json.corrupt.*"));
        }

        [Fact]
        public void ConfigStore_LockedFile_DoesNotQuarantineOrOverwrite()
        {
            string path = Path.Combine(_tempDir, "locked-config.json");
            var store = new ConfigStore(path);
            EvoVConfig custom = EvoVConfig.CreateDefault();
            custom.ToggleMenuKey = "F9";
            store.Save(custom);

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                EvoVConfig loaded = store.LoadOrCreate();
                Assert.Equal("F7", loaded.ToggleMenuKey);
            }

            Assert.Empty(Directory.GetFiles(_tempDir, "locked-config.json.corrupt.*"));
            Assert.Equal("F9", store.LoadOrCreate().ToggleMenuKey);
        }

        [Fact]
        public void WalletIsolationService_LockedBackup_RefusesToOverwrite()
        {
            string path = Path.Combine(_tempDir, "story_cash_backup.json");
            var backupStore = new EvoV.Persistence.StoryCashBackupStore(path);
            backupStore.Save(new EvoV.Survival.StoryCashBackup
            {
                MichaelCash = 12345,
                IsActive = true
            });

            var stats = new EvoV.Survival.DictionaryStatStore();
            var service = new EvoV.Survival.WalletIsolationService(backupStore, stats: stats);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Throws<IOException>(() => service.EnterSandboxWallet(0, 0));
            }

            Assert.False(service.IsIsolated);
            Assert.Empty(Directory.GetFiles(_tempDir, "story_cash_backup.json.corrupt.*"));
            Assert.Equal(12345, backupStore.Load().MichaelCash);
        }

        [Fact]
        public void ProfileStore_MultiSlotCrudAndCorruptProfileQuarantine()
        {
            string dir = Path.Combine(_tempDir, "characters");
            var store = new ProfileStore(dir);

            CharacterProfile p1 = CharacterProfile.CreateNewHardcore("slot-alpha", "Alpha", CharacterGender.Male, SpawnPresets.Default);
            p1.Cash = 250;
            store.SaveProfile(p1);

            CharacterProfile p2 = CharacterProfile.CreateNewHardcore("slot-beta", "Beta", CharacterGender.Female, SpawnPresets.Default);
            store.SaveProfile(p2);

            File.WriteAllText(Path.Combine(dir, "broken.json"), "not-json");

            var list = store.ListProfiles();
            Assert.Equal(2, list.Count);
            Assert.Equal(250, store.LoadProfile("slot-alpha").Cash);
            Assert.Null(store.LoadProfile("broken"));
            Assert.True(store.DeleteProfile("slot-beta"));
            Assert.False(store.DeleteProfile("slot-beta"));
            Assert.Single(store.ListProfiles());
        }

        [Fact]
        public void ProfileStore_ListProfiles_IgnoresInventoryFiles()
        {
            string dir = Path.Combine(_tempDir, "characters-inv");
            var store = new ProfileStore(dir);

            CharacterProfile p = CharacterProfile.CreateNewHardcore("slot-gamma", "Gamma", CharacterGender.Male, SpawnPresets.Default);
            store.SaveProfile(p);

            File.WriteAllText(Path.Combine(dir, "slot-gamma.inventory.json"), "{}");
            File.WriteAllText(Path.Combine(dir, "phantom.inventory.json"), "{}");

            var list = store.ListProfiles();
            Assert.Single(list);
            Assert.Equal("slot-gamma", list[0].Id);

            Assert.True(store.DeleteProfile("slot-gamma"));
            Assert.Empty(store.ListProfiles());
            // Inventory deletion is the inventory store's job now; the profile delete must
            // leave sidecar files alone.
            var inventoryStore = new InventoryStore(dir);
            inventoryStore.Delete("slot-gamma");
            string[] leftovers = Directory.GetFiles(dir, "*.inventory.json");
            Assert.Equal(new[] { Path.Combine(dir, "phantom.inventory.json") }, leftovers);
        }

        [Theory]
        [InlineData("../../etc/passwd", "etc-passwd")]
        [InlineData("   ", "character")]
        [InlineData("John Doe!@#", "john-doe")]
        public void SanitizeProfileId_ProducesSafeFilenameSlug(string input, string expectedPrefix)
        {
            string slug = ProfileStore.SanitizeProfileId(input);
            Assert.DoesNotContain("..", slug);
            Assert.DoesNotContain("/", slug);
            Assert.DoesNotContain("\\", slug);
            Assert.StartsWith(expectedPrefix, slug);
        }

        [Fact]
        public void EvoVLogger_FiltersDebugLogsRotatesAndCapturesExceptions()
        {
            string logPath = Path.Combine(_tempDir, "logs", "evov.log");
            bool debugEnabled = false;
            var logger = new EvoVLogger(logPath, () => debugEnabled, maxFileSizeKb: 1);

            logger.Debug("Test", "hidden-debug");
            logger.Info("Test", "visible-info");
            logger.Error("Test", "failure", new InvalidOperationException("bad state"));

            string content = File.ReadAllText(logPath);
            Assert.DoesNotContain("hidden-debug", content);
            Assert.Contains("visible-info", content);
            Assert.Contains("InvalidOperationException: bad state", content);

            debugEnabled = true;
            for (int i = 0; i < 60; i++)
            {
                logger.Debug("Stress", "entry-" + i + "-" + new string('x', 80));
            }

            Assert.True(File.Exists(Path.Combine(_tempDir, "logs", "evov.prev.log")));
            Assert.Equal(10, logger.GetRecentEntries(10).Count);
            var maxBuffered = logger.GetRecentEntries(100);
            Assert.Equal(50, maxBuffered.Count);
            Assert.Contains("entry-59-", maxBuffered[maxBuffered.Count - 1].Message);
            Assert.Contains("EvoV", logger.FormatDiagnosticsHeader());
        }

        [Fact]
        public void EvoVLogger_DynamicMaxFileSizeKbProvider_ControlsRotation()
        {
            string logPath = Path.Combine(_tempDir, "logs", "dynamic.log");
            string prevPath = Path.Combine(_tempDir, "logs", "dynamic.prev.log");
            int configuredMaxKb = 100;
            var logger = new EvoVLogger(
                logPath,
                debugEnabledProvider: null,
                maxFileSizeKb: 1,
                maxFileSizeKbProvider: () => configuredMaxKb);

            for (int i = 0; i < 20; i++)
            {
                logger.Info("Test", "payload-" + i + "-" + new string('a', 100));
            }

            Assert.True(new FileInfo(logPath).Length > 1024);
            Assert.False(File.Exists(prevPath));

            configuredMaxKb = 1;
            logger.Info("Test", "trigger-rotation");

            Assert.True(File.Exists(prevPath));
        }

        [Fact]
        public void JsonCodec_RoundTripsComplexProfileAndHandlesWhitespace()
        {
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("slot-gamma", "Gamma", CharacterGender.Female, SpawnPresets.All[1]);
            profile.Cash = 1234;
            profile.Weapons.Add(new WeaponLoadoutEntry
            {
                WeaponHash = 0x1B06D571,
                Ammo = 48,
                TintIndex = 2
            });

            string json = JsonCodec.Serialize(profile);
            CharacterProfile restored = JsonCodec.Deserialize<CharacterProfile>(json);

            Assert.NotNull(restored);
            Assert.Equal("slot-gamma", restored.Id);
            Assert.Equal(CharacterGender.Female, restored.Gender);
            Assert.Equal(1234, restored.Cash);
            Assert.Single(restored.Weapons);
            Assert.Equal(0x1B06D571u, restored.Weapons[0].WeaponHash);
            Assert.Null(JsonCodec.Deserialize<CharacterProfile>("   "));
        }

        [Fact]
        public void ConfigStore_NullJsonLiteral_QuarantinesAndLogsWarning()
        {
            string logPath = Path.Combine(_tempDir, "logs", "evov.log");
            string cfgPath = Path.Combine(_tempDir, "config.json");
            var logger = new EvoVLogger(logPath);
            File.WriteAllText(cfgPath, "null");

            var store = new ConfigStore(cfgPath, logger);
            EvoVConfig cfg = store.LoadOrCreate();

            Assert.Equal("F7", cfg.ToggleMenuKey);
            Assert.NotEmpty(Directory.GetFiles(_tempDir, "config.json.corrupt.*"));
            Assert.Contains(logger.GetRecentEntries(10), e => e.Level == LogLevel.Warn);
            Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));
        }

        [Fact]
        public void StoragePathResolver_PrefersBaseDirectoryScriptsFolderOverShadowCopyAssemblyLocation()
        {
            string scriptsDir = @"S:\steamapps\common\Grand Theft Auto V Enhanced\scripts\";
            string shadowLocation = @"C:\users\steamuser\AppData\Local\assembly\dl3\ABC\EvoV.DLL";

            string resolved = StoragePathResolver.ResolveStorageRoot(scriptsDir, shadowLocation);

            Assert.Equal(Path.Combine(scriptsDir, "EvoV"), resolved);
        }

        [Fact]
        public void StoragePathResolver_FallsBackToAssemblyDirectoryWhenBaseDirectoryEmpty()
        {
            string assemblyLocation = "/tmp/custom/scripts/EvoV.dll";
            string resolved = StoragePathResolver.ResolveStorageRoot(string.Empty, assemblyLocation);
            Assert.Equal(Path.Combine("/tmp/custom/scripts", "EvoV"), resolved);
        }

        [Fact]
        public void JsonCodec_LegacyConfigWithoutNewMembersUsesEnabledDefaults()
        {
            const string legacyJson =
                "{\"ToggleMenuKey\":\"F8\",\"AutoSaveIntervalSeconds\":10,\"PedDensity\":0.5," +
                "\"VehicleDensity\":0.4,\"EnableWanted\":false,\"ThreatRadiusMeters\":20," +
                "\"EnableDebugLog\":true,\"ShowDebugOverlay\":false,\"MaxLogFileSizeKb\":512," +
                "\"LastActiveProfileId\":\"legacy\"}";

            EvoVConfig loaded = JsonCodec.Deserialize<EvoVConfig>(legacyJson);

            Assert.NotNull(loaded);
            Assert.Equal("F8", loaded.ToggleMenuKey);
            Assert.False(loaded.EnableWanted);
            Assert.True(loaded.EnableWeaponIntimidation);
            Assert.True(loaded.EnableBodyCarry);
            Assert.Equal(2.0f, loaded.NpcMaxHealthMultiplier);
            Assert.Equal(0.1f, loaded.WoundedHealthFraction);
            Assert.Equal(20, loaded.WoundedSurrenderLockSeconds);
            Assert.Equal("T", loaded.RestrainKey);
            Assert.Equal(1.8f, loaded.CarryDistanceMeters);
            Assert.Equal(30, loaded.SurrenderLockSeconds);
            Assert.Equal(10, loaded.RobberyCooldownMinutes);
        }

        [Fact]
        public void JsonCodec_ExplicitFalseBooleanIsNotOverwrittenByDefaults()
        {
            const string json = "{\"EnableWeaponIntimidation\":false,\"EnableBodyCarry\":false}";

            EvoVConfig loaded = JsonCodec.Deserialize<EvoVConfig>(json);

            Assert.NotNull(loaded);
            Assert.False(loaded.EnableWeaponIntimidation);
            Assert.False(loaded.EnableBodyCarry);
        }

        [Theory]
        [InlineData(0, 3, 0, 1)]
        [InlineData(121, 120, 121, 120)]
        [InlineData(3, 3, 0, 1)]
        public void ConfigStore_NormalizesSurrenderLockAndRobberyCooldown(
            int configuredLockSeconds,
            int expectedLockSeconds,
            int configuredRobberyMinutes,
            int expectedRobberyMinutes)
        {
            string path = Path.Combine(_tempDir, "config.json");
            File.WriteAllText(
                path,
                "{\"SurrenderLockSeconds\":" + configuredLockSeconds +
                ",\"RobberyCooldownMinutes\":" + configuredRobberyMinutes + "}");

            var store = new ConfigStore(path);
            EvoVConfig loaded = store.LoadOrCreate();

            Assert.Equal(expectedLockSeconds, loaded.SurrenderLockSeconds);
            Assert.Equal(expectedRobberyMinutes, loaded.RobberyCooldownMinutes);
        }

        [Fact]
        public void CreateDefault_StillAppliesAllDefaultsWithoutPropertyInitializers()
        {
            EvoVConfig config = EvoVConfig.CreateDefault();

            Assert.Equal("F7", config.ToggleMenuKey);
            Assert.True(config.EnableWanted);
            Assert.True(config.EnableWeaponIntimidation);
            Assert.Equal(2.0f, config.ThreatRadiusMeters);
            Assert.Equal(2.0f, config.NpcMaxHealthMultiplier);
            Assert.Equal(0.1f, config.WoundedHealthFraction);
            Assert.Equal(20, config.WoundedSurrenderLockSeconds);
            Assert.Equal(30, config.SurrenderLockSeconds);
            Assert.Equal(10, config.RobberyCooldownMinutes);
            Assert.True(config.EnableBodyCarry);
            Assert.True(config.EnableInteriors);
            Assert.True(config.ShowInteriorBlips);
            Assert.Equal("T", config.RestrainKey);
            Assert.Equal(1.8f, config.CarryDistanceMeters);
            Assert.Equal(1024, config.MaxLogFileSizeKb);
            Assert.Equal(string.Empty, config.LastActiveProfileId);
        }

        [Fact]
        public void ConfigStore_RoundTripsAndNormalizesRestrainKey()
        {
            string path = Path.Combine(_tempDir, "config-restrain.json");
            var store = new ConfigStore(path);

            EvoVConfig cfg = store.LoadOrCreate();
            Assert.Equal("T", cfg.RestrainKey);

            cfg.RestrainKey = "R";
            store.Save(cfg);
            Assert.Equal("R", store.LoadOrCreate().RestrainKey);

            File.WriteAllText(path, "{\"RestrainKey\":\"   \"}");
            Assert.Equal("T", store.LoadOrCreate().RestrainKey);
        }

        [Fact]
        public void ConfigStore_RoundTripsInteriorSettingsAndPreservesLegacyDefaults()
        {
            string path = Path.Combine(_tempDir, "config-interiors.json");
            var store = new ConfigStore(path);

            // Legacy config without interior fields should keep defaults (true).
            File.WriteAllText(path, "{\"ToggleMenuKey\":\"F8\"}");
            EvoVConfig legacyLoaded = store.LoadOrCreate();
            Assert.Equal("F8", legacyLoaded.ToggleMenuKey);
            Assert.True(legacyLoaded.EnableInteriors);
            Assert.True(legacyLoaded.ShowInteriorBlips);

            // Toggling to false should persist cleanly across save/load.
            legacyLoaded.EnableInteriors = false;
            legacyLoaded.ShowInteriorBlips = false;
            store.Save(legacyLoaded);

            EvoVConfig reloaded = store.LoadOrCreate();
            Assert.False(reloaded.EnableInteriors);
            Assert.False(reloaded.ShowInteriorBlips);
        }

        [Fact]
        public void InventoryStore_LockedFile_BlocksOverwriteUntilCleanReload()
        {
            var store = new InventoryStore(_tempDir);
            var original = new EvoV.Inventory.InventoryData();
            original.Items.Add(new EvoV.Inventory.InventoryItem { DefName = "cash", Slot = 0, Amount = 5000 });
            store.Save("hero", original);

            string invPath = Path.Combine(_tempDir, "hero.inventory.json");
            Assert.True(File.Exists(invPath));

            // Simulate transient file lock (FileShare.None) during Load.
            using (new FileStream(invPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                EvoV.Inventory.InventoryData fallback = store.Load("hero");
                Assert.Empty(fallback.Items);
            }

            // Subsequent Save while marked read-failed must NOT overwrite the valid file on disk.
            store.Save("hero", new EvoV.Inventory.InventoryData());

            // Once unlocked, a clean Load recovers the original $5,000 stack intact.
            EvoV.Inventory.InventoryData recovered = store.Load("hero");
            Assert.Equal(5000, recovered.GetTotalAmount("cash"));
        }

        [Fact]
        public void ProfileSidecarStore_LockedFile_BlocksOverwriteUntilCleanReload()
        {
            var store = new PhoneStore(_tempDir);
            var data = new EvoV.Phone.PhoneSaveData { HasReceivedWelcomeMessage = true };
            data.Contacts.Add(new EvoV.Phone.PhoneNpcContact { Id = "npc_1", Name = "Budi" });
            store.Save("hero", data);

            string phonePath = Path.Combine(_tempDir, "hero.phone.json");
            Assert.True(File.Exists(phonePath));

            using (new FileStream(phonePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                EvoV.Phone.PhoneSaveData fallback = store.Load("hero");
                Assert.Empty(fallback.Contacts);
            }

            // Saving empty state after a transient read failure must not wipe the valid file.
            store.Save("hero", new EvoV.Phone.PhoneSaveData());

            EvoV.Phone.PhoneSaveData recovered = store.Load("hero");
            Assert.Single(recovered.Contacts);
            Assert.Equal("Budi", recovered.Contacts[0].Name);
        }

        [Fact]
        public void BankingService_TryRemoveBatchById_MarksDirty_AndRequeueRestoresBatch()
        {
            var service = new EvoV.Banking.BankingService();
            var spot = new EvoV.Banking.LaunderSpotSpec(
                "spot_test",
                "Test Laundromat",
                "Test",
                0f,
                0f,
                0f,
                0f,
                0.15f,
                500,
                60_000L);
            EvoV.Banking.LaunderSubmitResult submit = service.TrySubmitLaunderBatch(spot, 1000, 1000);
            Assert.Equal(EvoV.Banking.LaunderSubmitStatus.Success, submit.Status);

            service.Load(service.Export());
            Assert.False(service.IsDirty);
            Assert.True(service.TryRemoveBatchById(submit.Batch.BatchId));
            Assert.True(service.IsDirty);
            Assert.Empty(service.ActiveBatches);

            service.Load(service.Export());
            Assert.False(service.IsDirty);
            service.RequeueBatch(submit.Batch, 5000L);
            Assert.True(service.IsDirty);
            Assert.Single(service.ActiveBatches);
            Assert.Equal(5000L, service.ActiveBatches[0].RemainingMs);
        }
    }
}
