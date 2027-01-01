using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.Gangs
{
    public sealed partial class GangModule
    {
        private sealed class TrackedWarPed
        {
            public Ped Ped;
            public int Handle;
            public int BlipHandle;
            public int ExpectedModelHash;
            public uint WeaponHash;
            public Vector3 LastPos;
            public long LastMovedMs;
            public int StuckCount;
            public bool CountedDead;
        }

        private static readonly string[] NativeAmbientGangGroups =
        {
            "AMBIENT_GANG_BALLAS",
            "AMBIENT_GANG_FAMILY",
            "AMBIENT_GANG_MEXICAN",
            "AMBIENT_GANG_LOST",
            "AMBIENT_GANG_SALVA",
            "AMBIENT_GANG_WEICHENG",
            "AMBIENT_GANG_MARABUNTE",
            "AMBIENT_GANG_HILLBILLY",
            "AMBIENT_GANG_CULT",
            "GANG_1",
            "GANG_2",
            "GANG_9",
            "GANG_10"
        };

        private readonly GangWarEngine _warEngine = new GangWarEngine();
        private readonly List<TrackedWarPed> _enemyPeds = new List<TrackedWarPed>();
        private readonly HashSet<int> _protectedGangPedHandles = new HashSet<int>();
        private readonly HashSet<int> _countedProvocationDeadHandles = new HashSet<int>();

        private uint _warAllyGroupHash;
        private uint _warEnemyGroupHash;
        private int _spawnCounter;
        private long _lastProvocationScanMs;
        private bool _isWarInIntermission;
        private bool _isPlayerInsideWarZone = true;
        private bool _hqLieutenantSpawned;

        public GangWarEngine WarEngine => _warEngine;
        public bool IsWarActive => _warEngine.IsWarActive;
        public bool ShouldSuppressPolice =>
            _config != null &&
            _config.SuppressPoliceDuringGangWar &&
            _warEngine.IsWarActive &&
            _warEngine.Mode == GangWarMode.Takeover;
        public int AliveWarEnemyCount => _enemyPeds.Count;
        public bool IsWarInIntermission => _isWarInIntermission;
        public bool IsPlayerInsideWarZone => _isPlayerInsideWarZone;

        public bool IsProtectedGangPed(int pedHandle)
        {
            return pedHandle != 0 && _protectedGangPedHandles.Contains(pedHandle);
        }

        public GangOperationResult TryStartZoneAttack(string zoneId, long nowMs)
        {
            if (!_service.HasGang)
            {
                EvoVToast.Post("TurfNet: Gabung atau buat gang terlebih dahulu.", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Belum tergabung dalam gang.");
            }

            if (_warEngine.IsWarActive)
            {
                EvoVToast.Post("TurfNet: Perang wilayah masih berlangsung.", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Perang masih aktif.");
            }

            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            TurfZoneState state = _service.GetZoneState(zoneId);
            if (def == null || state == null)
            {
                return new GangOperationResult(false, "Zona tidak ditemukan.");
            }

            if (string.Equals(state.OwnerGangId, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                EvoVToast.Post($"TurfNet: {def.DisplayName} sudah dikuasai gang kamu.", EvoVToastTone.Info);
                return new GangOperationResult(false, "Zona sudah milik sendiri.");
            }

            GangAttackEligibility eligibility = _service.EvaluateAttackEligibility(zoneId, _service.PlayerGangId);
            if (!eligibility.CanAttack)
            {
                SetZoneWaypoint(zoneId);
                EvoVToast.Post($"TurfNet: {eligibility.Reason}", EvoVToastTone.Warning, isImportant: true);
                return new GangOperationResult(false, eligibility.Reason);
            }

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (_service.IsZoneOnWarCooldown(zoneId, nowUnix))
            {
                EvoVToast.Post($"TurfNet: {def.DisplayName} sedang masa tenang setelah perang.", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Zona sedang cooldown.");
            }

            Ped player = Game.Player.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return new GangOperationResult(false, "Pemain tidak valid.");
            }

            if (!def.IsWithinExtendedBounds(player.Position.X, player.Position.Y, 45f))
            {
                SetZoneWaypoint(zoneId);
                EvoVToast.Post($"TurfNet: Datangi {def.DisplayName} untuk memulai serangan (GPS disetel).", EvoVToastTone.Info);
                return new GangOperationResult(false, "Pemain terlalu jauh dari zona.");
            }

            EnsureWarRelationshipGroups(player.Handle);

            if (!_warEngine.StartWar(
                zoneId,
                attackerGangId: _service.PlayerGangId,
                defenderGangId: state.OwnerGangId,
                zoneStrengthLevel: state.StrengthLevel,
                nowMs: nowMs,
                isPlayerDefending: false))
            {
                return new GangOperationResult(false, "Gagal memulai perang wilayah.");
            }

            _spawnCounter = 0;
            _isWarInIntermission = false;
            _isPlayerInsideWarZone = true;
            _hqLieutenantSpawned = false;
            PreloadFactionWeaponAssets(state.OwnerGangId);
            PreloadFactionWeaponAssets(_service.PlayerGangId);

            // Direct Wave 1 Conversion (Opsi 1): convert existing rival Hood/hangout members directly into Wave 1.
            GangDefinition defenderFaction = _service.GetFaction(state.OwnerGangId);
            int convertedWaveOne = ConvertAmbientTurfPedsToWaveOne(zoneId, defenderFaction, state.StrengthLevel, nowMs);
            if (convertedWaveOne > 0)
            {
                _warEngine.ConsumeEnemySpawnTickets(convertedWaveOne);
            }

            CleanupAmbientTurfPeds();
            ApplyAmbientGangWarRelationships(isPlayerDefending: false);

            SetZoneBlipFlashing(zoneId, true);
            PlayWarAudioCue("FocusIn", "HintCamSounds");
            string warLabel = def.IsHoodHq ? "RAID HQ" : "TAKEOVER";
            EvoVToast.Post(
                $"{warLabel}: {def.DisplayName} — Wave 1/{_warEngine.TargetWaveCount} dimulai!",
                EvoVToastTone.Warning,
                isImportant: true);
            _logger?.Info("GangModule", $"Started turf takeover at '{zoneId}' (hq={def.IsHoodHq}, Lv.{state.StrengthLevel}, convertedW1={convertedWaveOne}, tickets={_warEngine.Budget.TotalTickets}).");

            UpdateTurfWar(nowMs);
            return new GangOperationResult(true, $"Takeover di {def.DisplayName} dimulai!");
        }

        public GangOperationResult TryStartZoneHit(string zoneId, long nowMs)
        {
            if (!_service.HasGang)
            {
                EvoVToast.Post("TurfNet: Gabung gang terlebih dahulu.", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Belum tergabung dalam gang.");
            }

            if (_warEngine.IsWarActive)
            {
                EvoVToast.Post("TurfNet: Pertempuran wilayah masih berlangsung.", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Perang masih aktif.");
            }

            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            TurfZoneState state = _service.GetZoneState(zoneId);
            if (def == null || state == null)
            {
                return new GangOperationResult(false, "Zona tidak ditemukan.");
            }

            if (string.IsNullOrWhiteSpace(state.OwnerGangId))
            {
                EvoVToast.Post($"TurfNet: {def.DisplayName} zona netral — gunakan Takeover untuk mengklaim.", EvoVToastTone.Info);
                return new GangOperationResult(false, "Zona netral tidak bisa di-Hit.");
            }

            if (string.Equals(state.OwnerGangId, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                EvoVToast.Post($"TurfNet: {def.DisplayName} sudah dikuasai gang kamu.", EvoVToastTone.Info);
                return new GangOperationResult(false, "Zona sudah milik sendiri.");
            }

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (_service.IsZoneOnWarCooldown(zoneId, nowUnix))
            {
                EvoVToast.Post($"TurfNet: {def.DisplayName} sedang masa tenang setelah perang.", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Zona sedang cooldown.");
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return new GangOperationResult(false, "Pemain tidak valid.");
            }

            if (!def.IsWithinExtendedBounds(player.Position.X, player.Position.Y, 45f))
            {
                SetZoneWaypoint(zoneId);
                EvoVToast.Post($"TurfNet: Datangi {def.DisplayName} untuk melakukan Hit (GPS disetel).", EvoVToastTone.Info);
                return new GangOperationResult(false, "Pemain terlalu jauh dari zona.");
            }

            EnsureWarRelationshipGroups(player.Handle);
            if (!_warEngine.StartWar(
                zoneId,
                attackerGangId: _service.PlayerGangId,
                defenderGangId: state.OwnerGangId,
                zoneStrengthLevel: state.StrengthLevel,
                nowMs: nowMs,
                isPlayerDefending: false,
                mode: GangWarMode.Hit))
            {
                return new GangOperationResult(false, "Gagal memulai Hit.");
            }

            _spawnCounter = 0;
            _isWarInIntermission = false;
            _isPlayerInsideWarZone = true;
            _hqLieutenantSpawned = false;
            PreloadFactionWeaponAssets(state.OwnerGangId);
            PreloadFactionWeaponAssets(_service.PlayerGangId);

            GangDefinition defenderFaction = _service.GetFaction(state.OwnerGangId);
            int convertedWaveOne = ConvertAmbientTurfPedsToWaveOne(zoneId, defenderFaction, state.StrengthLevel, nowMs);
            if (convertedWaveOne > 0)
            {
                _warEngine.ConsumeEnemySpawnTickets(convertedWaveOne);
            }

            CleanupAmbientTurfPeds();
            ApplyAmbientGangWarRelationships(isPlayerDefending: false);

            SetZoneBlipFlashing(zoneId, true);
            PlayWarAudioCue("FocusIn", "HintCamSounds");
            EvoVToast.Post(
                $"HIT WILAYAH: {def.DisplayName} — Habisi 1 wave rival!",
                EvoVToastTone.Warning,
                isImportant: true);
            _logger?.Info("GangModule", $"Started turf hit at '{zoneId}' (Lv.{state.StrengthLevel}, convertedW1={convertedWaveOne}, tickets={_warEngine.Budget.TotalTickets}).");

            UpdateTurfWar(nowMs);
            return new GangOperationResult(true, $"Hit di {def.DisplayName} dimulai!");
        }

        private void UpdateTurfWar(long nowMs)
        {
            if (!_warEngine.IsWarActive)
            {
                CheckAmbientProvocationKills(nowMs);
                return;
            }

            Ped player = Game.Player.Character;
            bool isPlayerAlive = player != null && player.Exists() && !player.IsDead;
            TurfZoneDefinition def = GangCatalog.FindZoneById(_warEngine.ActiveZoneId);
            if (def == null)
            {
                _warEngine.AbortWar();
                FinishWarAndCleanup(GangWarOutcome.Aborted);
                return;
            }

            Vector3 zoneCenter = new Vector3(def.CenterX, def.CenterY, def.CenterZ);
            bool isInsideZone = isPlayerAlive && def.IsWithinExtendedBounds(player.Position.X, player.Position.Y, 55f);
            _isPlayerInsideWarZone = isInsideZone;

            int aliveEnemies = UpdateTrackedEnemies(nowMs, player, zoneCenter);
            GangWarTickDecision decision = _warEngine.Tick(nowMs, isPlayerAlive, isInsideZone, aliveEnemies);
            _isWarInIntermission = decision.IsInIntermission;

            if (decision.ResolvedOutcome != GangWarOutcome.None)
            {
                FinishWarAndCleanup(decision.ResolvedOutcome);
                return;
            }

            if (decision.WaveAdvanced)
            {
                PlayWarAudioCue("CHECKPOINT_NORMAL", "HUD_MINI_GAME_SOUNDSET");
                EvoVToast.Post(
                    $"TAKEOVER: Wave {decision.CurrentWave}/{_warEngine.TargetWaveCount} tiba!",
                    EvoVToastTone.Warning,
                    isImportant: true);
            }

            if (decision.EnemiesToSpawn > 0 && isPlayerAlive)
            {
                int spawned = SpawnEnemyWaveBatch(decision.EnemiesToSpawn, def, player, nowMs);
                if (spawned > 0)
                {
                    _warEngine.ConsumeEnemySpawnTickets(spawned);
                }
            }
        }

        private void CheckAmbientProvocationKills(long nowMs)
        {
            if (!_service.HasGang || nowMs - _lastProvocationScanMs < 750)
            {
                return;
            }

            _lastProvocationScanMs = nowMs;
            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return;
            }

            TurfZoneDefinition currentZone = FindZoneContainingPosition(player.Position);
            if (currentZone == null)
            {
                return;
            }

            TurfZoneState state = _service.GetZoneState(currentZone.ZoneId);
            if (state == null ||
                string.IsNullOrWhiteSpace(state.OwnerGangId) ||
                string.Equals(state.OwnerGangId, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (_service.IsZoneOnWarCooldown(currentZone.ZoneId, nowUnix))
            {
                return;
            }

            Ped[] nearby = World.GetNearbyPeds(player, 45f);
            if (nearby == null || nearby.Length == 0)
            {
                return;
            }

            for (int i = 0; i < nearby.Length; i++)
            {
                Ped p = nearby[i];
                if (p == null || !p.Exists() || p.IsPlayer || !p.IsHuman || !p.IsDead)
                {
                    continue;
                }

                int handle = p.Handle;
                if (_protectedGangPedHandles.Contains(handle) || _countedProvocationDeadHandles.Contains(handle))
                {
                    continue;
                }

                int pedType = EvoVNatives.GetPedType(handle);
                if (pedType != 26 && pedType != 20 && pedType != 29)
                {
                    continue;
                }

                Entity killer = p.Killer;
                bool killedByPlayerOrBackup = killer != null && killer.Exists() &&
                    (killer.Handle == player.Handle || _protectedGangPedHandles.Contains(killer.Handle));
                if (!killedByPlayerOrBackup)
                {
                    continue;
                }

                _countedProvocationDeadHandles.Add(handle);
                if (_countedProvocationDeadHandles.Count > 64)
                {
                    _countedProvocationDeadHandles.Clear();
                    _countedProvocationDeadHandles.Add(handle);
                }

                GangAttackEligibility provElig = _service.EvaluateAttackEligibility(currentZone.ZoneId, _service.PlayerGangId);
                if (!provElig.CanAttack)
                {
                    EvoVToast.Post($"TurfNet: {provElig.Reason}", EvoVToastTone.Warning);
                    return;
                }

                bool warTriggered = _warEngine.RegisterProvocationKill(
                    currentZone.ZoneId,
                    _service.PlayerGangId,
                    state.OwnerGangId,
                    state.StrengthLevel,
                    nowMs);

                if (warTriggered)
                {
                    EnsureWarRelationshipGroups(player.Handle);
                    _spawnCounter = 0;
                    _isWarInIntermission = false;
                    _isPlayerInsideWarZone = true;
                    _hqLieutenantSpawned = false;
                    PreloadFactionWeaponAssets(state.OwnerGangId);
                    PreloadFactionWeaponAssets(_service.PlayerGangId);

                    GangDefinition defenderFaction = _service.GetFaction(state.OwnerGangId);
                    int convertedWaveOne = ConvertAmbientTurfPedsToWaveOne(currentZone.ZoneId, defenderFaction, state.StrengthLevel, nowMs);
                    if (convertedWaveOne > 0)
                    {
                        _warEngine.ConsumeEnemySpawnTickets(convertedWaveOne);
                    }

                    CleanupAmbientTurfPeds();
                    ApplyAmbientGangWarRelationships(isPlayerDefending: false);
                    SetZoneBlipFlashing(currentZone.ZoneId, true);
                    PlayWarAudioCue("FocusIn", "HintCamSounds");
                    EvoVToast.Post(
                        $"HIT TERPICU: {currentZone.DisplayName} — Habisi 1 wave rival!",
                        EvoVToastTone.Warning,
                        isImportant: true);
                    UpdateTurfWar(nowMs);
                    return;
                }

                EvoVToast.Post(
                    $"TurfNet: Provokasi di {currentZone.DisplayName} — habisi rival lagi untuk memicu Hit (1 Wave)!",
                    EvoVToastTone.Info);
            }
        }

        private TurfZoneDefinition FindZoneContainingPosition(Vector3 pos)
        {
            return GangCatalog.FindZoneContaining(pos.X, pos.Y);
        }

        private int UpdateTrackedEnemies(long nowMs, Ped player, Vector3 zoneCenter)
        {
            int aliveCount = 0;
            bool hasPlayer = player != null && player.Exists();
            Vector3 targetPos = hasPlayer ? player.Position : zoneCenter;
            bool playerOutdoors = hasPlayer && EvoVNatives.GetInteriorFromEntity(player.Handle) == 0;

            for (int i = _enemyPeds.Count - 1; i >= 0; i--)
            {
                TrackedWarPed entry = _enemyPeds[i];
                bool recycledHandle = entry.Ped != null && entry.Ped.Exists() &&
                    entry.ExpectedModelHash != 0 && entry.Ped.Model.Hash != entry.ExpectedModelHash;

                if (entry.Ped == null || !entry.Ped.Exists() || recycledHandle)
                {
                    if (!entry.CountedDead)
                    {
                        entry.CountedDead = true;
                        _warEngine.RecordEnemyKilled();
                    }

                    RemoveProtectedPedBlip(entry.BlipHandle);
                    _protectedGangPedHandles.Remove(entry.Handle);
                    _enemyPeds.RemoveAt(i);
                    continue;
                }

                if (entry.Ped.IsDead)
                {
                    if (!entry.CountedDead)
                    {
                        entry.CountedDead = true;
                        _warEngine.RecordEnemyKilled();
                    }

                    RemoveProtectedPedBlip(entry.BlipHandle);
                    _protectedGangPedHandles.Remove(entry.Handle);
                    try
                    {
                        entry.Ped.MarkAsNoLongerNeeded();
                    }
                    catch
                    {
                        // Ignore cleanup errors.
                    }

                    _enemyPeds.RemoveAt(i);
                    continue;
                }

                aliveCount++;

                // Ensure war enemy always keeps its assigned firearm equipped.
                Weapon curWep = entry.Ped.Weapons?.Current;
                if (entry.WeaponHash != 0u && (curWep == null || curWep.Hash == WeaponHash.Unarmed))
                {
                    EquipPedWeaponReliable(entry.Ped, entry.WeaponHash);
                }

                Vector3 currentPos = entry.Ped.Position;
                bool trappedInInterior = playerOutdoors && EvoVNatives.GetInteriorFromEntity(entry.Handle) != 0;
                bool trappedOnRoofOrBelow = Math.Abs(currentPos.Z - targetPos.Z) > 9.5f && currentPos.DistanceToSquared(entry.LastPos) <= 2.25f;

                if (!trappedInInterior && currentPos.DistanceToSquared(entry.LastPos) > 2.25f)
                {
                    entry.LastPos = currentPos;
                    entry.LastMovedMs = nowMs;
                    entry.StuckCount = 0;
                }
                else if (trappedInInterior ||
                         (nowMs - entry.LastMovedMs >= GangWarEngine.StuckReissueIntervalMs &&
                          (currentPos.DistanceTo2D(targetPos) > 20f || trappedOnRoofOrBelow)))
                {
                    entry.LastMovedMs = nowMs;
                    entry.StuckCount++;

                    if (trappedInInterior || trappedOnRoofOrBelow || entry.StuckCount >= 2)
                    {
                        if (TryPickSafeSpawnPosition(targetPos, new List<(float X, float Y)>(), out Vector3 unstuckPos))
                        {
                            entry.Ped.Position = unstuckPos;
                            entry.LastPos = unstuckPos;
                            entry.StuckCount = 0;
                            EvoVNatives.TaskCombatHatedTargetsAroundPed(entry.Handle, 110f);
                        }
                    }
                    else
                    {
                        EvoVNatives.TaskGoToCoordAnyMeans(entry.Handle, targetPos.X, targetPos.Y, targetPos.Z, 2.0f);
                    }
                }
            }

            return aliveCount;
        }

        private int SpawnEnemyWaveBatch(int count, TurfZoneDefinition zone, Ped player, long nowMs)
        {
            string enemyFactionId = _warEngine.IsPlayerDefending ? _warEngine.AttackerGangId : _warEngine.DefenderGangId;
            GangDefinition faction = _service.GetFaction(enemyFactionId) ?? _service.GetBuiltinFactions()[0];
            TurfZoneState zState = _service.GetZoneState(zone.ZoneId);
            int strengthLevel = zState != null ? zState.StrengthLevel : 1;

            var existingCoords = new List<(float X, float Y)>(_enemyPeds.Count);
            for (int i = 0; i < _enemyPeds.Count; i++)
            {
                if (_enemyPeds[i].Ped != null && _enemyPeds[i].Ped.Exists())
                {
                    Vector3 p = _enemyPeds[i].Ped.Position;
                    existingCoords.Add((p.X, p.Y));
                }
            }

            Vector3 playerPos = player.Position;
            int spawned = 0;

            for (int n = 0; n < count; n++)
            {
                if (!TryPickSafeSpawnPosition(playerPos, existingCoords, out Vector3 spawnPos))
                {
                    break;
                }

                string modelName = faction.PedModels.Count > 0
                    ? faction.PedModels[SharedRng.Instance.Next(faction.PedModels.Count)]
                    : "g_m_y_ballaeast_01";

                try
                {
                    var model = new Model(modelName);
                    if (!model.IsLoaded)
                    {
                        model.Request(500);
                    }

                    if (!model.IsLoaded)
                    {
                        continue;
                    }

                    int modelHash = model.Hash;
                    int pedHandle = EvoVNatives.CreatePed(26, unchecked((uint)modelHash), spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
                    model.MarkAsNoLongerNeeded();
                    Ped ped = pedHandle != 0 ? Entity.FromHandle(pedHandle) as Ped : null;
                    if (ped == null || !ped.Exists())
                    {
                        continue;
                    }

                    EvoVNatives.SetEntityAsMissionEntity(ped.Handle, true, true);
                    uint weaponHash = ConfigureWarPed(ped, faction, strengthLevel, isEnemy: true, _spawnCounter++);

                    // Wave 3 HQ Hood Boss / Lieutenant (Takeover only)
                    bool promoteLieutenant = zone.IsHoodHq &&
                        !_warEngine.IsPlayerDefending &&
                        _warEngine.Mode == GangWarMode.Takeover &&
                        _warEngine.CurrentWave == GangWarEngine.TotalWaves &&
                        !_hqLieutenantSpawned;
                    if (promoteLieutenant)
                    {
                        _hqLieutenantSpawned = true;
                        ped.MaxHealth = 320;
                        ped.Health = 320;
                        EvoVNatives.SetPedArmour(ped.Handle, 100);
                        EvoVNatives.SetPedAccuracy(ped.Handle, 85);
                        EvoVNatives.SetPedCombatAbility(ped.Handle, 2);
                        EvoVToast.Post($"RAID HQ: Letnan {faction.Name} turun mempertahankan markas!", EvoVToastTone.Warning, isImportant: true);
                    }

                    int blipHandle = CreateProtectedPedBlip(ped.Handle, colour: promoteLieutenant ? 5 : 1, scale: promoteLieutenant ? 0.95f : 0.75f);
                    _enemyPeds.Add(new TrackedWarPed
                    {
                        Ped = ped,
                        Handle = ped.Handle,
                        BlipHandle = blipHandle,
                        ExpectedModelHash = modelHash,
                        WeaponHash = weaponHash,
                        LastPos = ped.Position,
                        LastMovedMs = nowMs,
                        StuckCount = 0,
                        CountedDead = false
                    });
                    _protectedGangPedHandles.Add(ped.Handle);
                    existingCoords.Add((spawnPos.X, spawnPos.Y));
                    spawned++;
                }
                catch (Exception ex)
                {
                    _logger?.Warn("GangModule", $"Failed spawning war ped '{modelName}': {ex.Message}");
                }
            }

            return spawned;
        }

        private uint ConfigureWarPed(Ped ped, GangDefinition faction, int strengthLevel, bool isEnemy, int spawnIndex)
        {
            int handle = ped.Handle;
            EvoVNatives.SetPedRelationshipGroupHash(handle, isEnemy ? _warEnemyGroupHash : _warAllyGroupHash);

            int waveIdx = Math.Max(0, Math.Min(faction.WeaponTiers.Count - 1, Math.Max(0, _warEngine.CurrentWave - 1)));
            string weaponName = faction.WeaponTiers.Count > 0 ? faction.WeaponTiers[waveIdx] : "WEAPON_PISTOL";
            uint weaponHash = EvoVNatives.GetHashKey(weaponName);
            if (weaponHash == 0u)
            {
                weaponHash = EvoVNatives.GetHashKey("WEAPON_PISTOL");
            }

            bool weaponModelLoaded = EquipPedWeaponReliable(ped, weaponHash);
            _logger?.Debug("GangModule", $"Configured war ped (wave={_warEngine.CurrentWave}, enemy={isEnemy}, weapon={weaponName}, hash=0x{weaponHash:X8}, modelLoaded={weaponModelLoaded}, current={ped.Weapons?.Current?.Hash}).");

            int armour = Math.Min(100, (strengthLevel - 1) * 18 + (faction.AiFocus == GangAiFocus.Armor ? 25 : 0));
            EvoVNatives.SetPedArmour(handle, armour);

            int accuracy = Math.Min(85, 32 + strengthLevel * 8 + (faction.AiFocus == GangAiFocus.Weapons ? 10 : 0));
            EvoVNatives.SetPedAccuracy(handle, accuracy);
            EvoVNatives.SetPedCombatAbility(handle, strengthLevel >= 4 ? 2 : 1);

            bool isAttacker = isEnemy ? _warEngine.IsPlayerDefending : !_warEngine.IsPlayerDefending;
            GangCombatMovement move = GangWarEngine.SelectCombatMovement(isAttacker, spawnIndex);
            EvoVNatives.SetPedCombatMovement(handle, (int)move);
            EvoVNatives.SetPedCombatRange(handle, 1);

            // Prevent gang peds from panicking, fleeing, or rushing with fists instead of shooting.
            EvoVNatives.SetPedFleeAttributes(handle, 0, false);
            EvoVNatives.SetPedCombatAttributes(handle, 46, true);  // BF_AlwaysFight
            EvoVNatives.SetPedCombatAttributes(handle, 5, false);  // Do not rush unarmed melee
            EvoVNatives.SetPedCombatAttributes(handle, 17, false); // BF_AlwaysFlee = false
            EvoVNatives.SetPedCombatAttributes(handle, 58, true);  // BF_DisableFleeFromCombat
            EvoVNatives.SetPedSeeingRange(handle, 85f);
            EvoVNatives.SetPedHearingRange(handle, 65f);

            if (isEnemy)
            {
                EvoVNatives.TaskCombatHatedTargetsAroundPed(handle, 110f);
            }

            return weaponHash;
        }

        private void PreloadFactionWeaponAssets(string factionId)
        {
            GangDefinition faction = _service.GetFaction(factionId);
            if (faction == null || faction.WeaponTiers == null)
            {
                return;
            }

            for (int i = 0; i < faction.WeaponTiers.Count; i++)
            {
                uint hash = EvoVNatives.GetHashKey(faction.WeaponTiers[i]);
                if (hash != 0u)
                {
                    EvoVNatives.RequestWeaponAsset(hash);
                    int modelHash = EvoVNatives.GetWeaponTypeModel(hash);
                    if (modelHash != 0)
                    {
                        var wModel = new Model(modelHash);
                        if (!wModel.IsLoaded)
                        {
                            wModel.Request();
                        }
                    }
                }
            }
        }

        private static bool EquipPedWeaponReliable(Ped ped, uint weaponHash)
        {
            if (ped == null || !ped.Exists() || weaponHash == 0u)
            {
                return false;
            }

            EvoVNatives.RequestWeaponAsset(weaponHash);
            bool modelLoaded = false;
            int weaponModelHash = EvoVNatives.GetWeaponTypeModel(weaponHash);
            if (weaponModelHash != 0)
            {
                var wModel = new Model(weaponModelHash);
                if (!wModel.IsLoaded)
                {
                    wModel.Request(500);
                }

                modelLoaded = wModel.IsLoaded;
            }

            WeaponHash shvHash = (WeaponHash)weaponHash;
            ped.Weapons.Give(shvHash, 240, equipNow: true, isAmmoLoaded: true);
            EvoVNatives.SetCurrentPedWeapon(ped.Handle, weaponHash, forceInHand: true);
            EvoVNatives.SetPedCurrentWeaponVisible(ped.Handle, true);
            return modelLoaded;
        }

        private int CreateProtectedPedBlip(int pedHandle, int colour, float scale)
        {
            try
            {
                int blip = EvoVNatives.AddBlipForEntity(pedHandle);
                if (blip != 0)
                {
                    EvoVNatives.SetBlipColour(blip, colour);
                    EvoVNatives.SetBlipScale(blip, scale);
                    EvoVNatives.SetBlipAsShortRange(blip, false);
                    _protectedBlipHandles.Add(blip);
                }

                return blip;
            }
            catch
            {
                return 0;
            }
        }

        private void RemoveProtectedPedBlip(int blipHandle)
        {
            if (blipHandle == 0)
            {
                return;
            }

            _protectedBlipHandles.Remove(blipHandle);
            try
            {
                EvoVNatives.RemoveBlip(blipHandle);
            }
            catch
            {
                // Ignore cleanup errors.
            }
        }

        private static void PlayWarAudioCue(string soundName, string soundSet)
        {
            try
            {
                EvoVNatives.PlaySoundFrontend(soundName, soundSet);
            }
            catch
            {
                // Ignore audio errors.
            }
        }

        private bool TryPickSafeSpawnPosition(Vector3 playerPos, List<(float X, float Y)> existingCoords, out Vector3 result)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                double angle = SharedRng.Instance.NextDouble() * Math.PI * 2.0;
                float dist = GangWarEngine.MinSpawnDistanceMeters +
                    (float)(SharedRng.Instance.NextDouble() * (GangWarEngine.MaxSpawnDistanceMeters - GangWarEngine.MinSpawnDistanceMeters - 15f));

                float candX = playerPos.X + (float)Math.Cos(angle) * dist;
                float candY = playerPos.Y + (float)Math.Sin(angle) * dist;

                if (!GangWarEngine.IsSpawnPointSafe(candX, candY, playerPos.X, playerPos.Y, existingCoords))
                {
                    continue;
                }

                // Prefer validated outdoor sidewalk node at similar elevation (never rooftops/interiors).
                Vector3 probe = new Vector3(candX, candY, playerPos.Z);
                Vector3 sidewalk = World.GetNextPositionOnSidewalk(probe);
                if (IsValidOutdoorSpawnNode(sidewalk, playerPos, existingCoords))
                {
                    result = sidewalk;
                    return true;
                }

                // Fallback to nearest public road node (guaranteed outdoors and navigable).
                if (EvoVNatives.TryGetClosestVehicleNode(candX, candY, playerPos.Z, out Vector3 roadPos) &&
                    IsValidOutdoorSpawnNode(roadPos, playerPos, existingCoords))
                {
                    result = roadPos;
                    return true;
                }
            }

            // Final 8-direction road node sweep around the player (never spawns inside buildings).
            for (int dir = 0; dir < 8; dir++)
            {
                double angle = (Math.PI * 2.0 * dir) / 8.0;
                float rx = playerPos.X + (float)Math.Cos(angle) * (GangWarEngine.MinSpawnDistanceMeters + 8f);
                float ry = playerPos.Y + (float)Math.Sin(angle) * (GangWarEngine.MinSpawnDistanceMeters + 8f);
                if (EvoVNatives.TryGetClosestVehicleNode(rx, ry, playerPos.Z, out Vector3 roadPos) &&
                    roadPos != Vector3.Zero &&
                    Math.Abs(roadPos.Z - playerPos.Z) <= 10f &&
                    EvoVNatives.GetInteriorAtCoords(roadPos.X, roadPos.Y, roadPos.Z) == 0 &&
                    GangWarEngine.IsSpawnPointSafe(roadPos.X, roadPos.Y, playerPos.X, playerPos.Y, existingCoords))
                {
                    result = roadPos;
                    return true;
                }
            }

            result = Vector3.Zero;
            return false;
        }

        private static bool IsValidOutdoorSpawnNode(Vector3 candidate, Vector3 playerPos, List<(float X, float Y)> existingCoords)
        {
            if (candidate == Vector3.Zero)
            {
                return false;
            }

            if (Math.Abs(candidate.Z - playerPos.Z) > 7.5f)
            {
                return false;
            }

            if (EvoVNatives.GetInteriorAtCoords(candidate.X, candidate.Y, candidate.Z) != 0)
            {
                return false;
            }

            return GangWarEngine.IsSpawnPointSafe(candidate.X, candidate.Y, playerPos.X, playerPos.Y, existingCoords);
        }

        private void EnsureWarRelationshipGroups(int playerHandle)
        {
            if (_warAllyGroupHash == 0u)
            {
                _warAllyGroupHash = EvoVNatives.AddRelationshipGroup("EVOV_WAR_ALLY");
            }

            if (_warEnemyGroupHash == 0u)
            {
                _warEnemyGroupHash = EvoVNatives.AddRelationshipGroup("EVOV_WAR_ENEMY");
            }

            uint playerGroup = EvoVNatives.GetPedRelationshipGroupHash(playerHandle);
            if (playerGroup != 0u)
            {
                EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelCompanion, _warAllyGroupHash, playerGroup);
                EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelCompanion, playerGroup, _warAllyGroupHash);
                EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelHate, _warEnemyGroupHash, playerGroup);
                EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelHate, playerGroup, _warEnemyGroupHash);
            }

            EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelHate, _warEnemyGroupHash, _warAllyGroupHash);
            EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelHate, _warAllyGroupHash, _warEnemyGroupHash);
            EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelCompanion, _warEnemyGroupHash, _warEnemyGroupHash);
            EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelCompanion, _warAllyGroupHash, _warAllyGroupHash);
        }

        private void ApplyAmbientGangWarRelationships(bool isPlayerDefending)
        {
            uint friendlyToLocals = isPlayerDefending ? _warAllyGroupHash : _warEnemyGroupHash;
            uint hostileToLocals = isPlayerDefending ? _warEnemyGroupHash : _warAllyGroupHash;

            for (int i = 0; i < NativeAmbientGangGroups.Length; i++)
            {
                uint ambientHash = EvoVNatives.GetHashKey(NativeAmbientGangGroups[i]);
                if (ambientHash == 0u)
                {
                    continue;
                }

                if (friendlyToLocals != 0u)
                {
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelCompanion, friendlyToLocals, ambientHash);
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelCompanion, ambientHash, friendlyToLocals);
                }

                if (hostileToLocals != 0u)
                {
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, hostileToLocals, ambientHash);
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, ambientHash, hostileToLocals);
                }
            }
        }

        private void ResetAmbientGangWarRelationships()
        {
            for (int i = 0; i < NativeAmbientGangGroups.Length; i++)
            {
                uint ambientHash = EvoVNatives.GetHashKey(NativeAmbientGangGroups[i]);
                if (ambientHash == 0u)
                {
                    continue;
                }

                if (_warEnemyGroupHash != 0u)
                {
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, _warEnemyGroupHash, ambientHash);
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, ambientHash, _warEnemyGroupHash);
                }

                if (_warAllyGroupHash != 0u)
                {
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, _warAllyGroupHash, ambientHash);
                    EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, ambientHash, _warAllyGroupHash);
                }
            }
        }

        private void FinishWarAndCleanup(GangWarOutcome outcome)
        {
            string zoneId = _warEngine.ActiveZoneId;
            bool isHitMode = _warEngine.Mode == GangWarMode.Hit;
            int preStrengthLevel = _service.GetZoneState(zoneId)?.StrengthLevel ?? GangService.MinStrengthLevel;
            SetZoneBlipFlashing(zoneId, false);
            _isWarInIntermission = false;

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string rivalId = _warEngine.IsPlayerDefending ? _warEngine.AttackerGangId : _warEngine.DefenderGangId;
            GangOperationResult record = isHitMode
                ? _service.RecordHitResult(
                    zoneId,
                    _warEngine.AttackerGangId,
                    _warEngine.DefenderGangId,
                    outcome)
                : _service.RecordWarResult(
                    zoneId,
                    _warEngine.AttackerGangId,
                    _warEngine.DefenderGangId,
                    outcome,
                    _warEngine.IsPlayerDefending,
                    nowUnix);

            bool capturedEnemyZone = !isHitMode && outcome == GangWarOutcome.Victory && !_warEngine.IsPlayerDefending;
            int hitLootAwarded = 0;

            if (outcome == GangWarOutcome.Victory)
            {
                _service.AddGangHeat(isHitMode ? 12 : (_warEngine.IsPlayerDefending ? 10 : 20));
                PlayWarAudioCue("Mission_Pass_Notify", "DLC_HEISTS_GENERAL_FRONTEND_SOUNDS");

                if (isHitMode)
                {
                    int hitLoot = _service.GetHitLootBonus(preStrengthLevel);
                    if (hitLoot > 0)
                    {
                        bool addedDirty = _inventoryService != null && _inventoryService.AddItem("dirty_money", hitLoot);
                        if (addedDirty)
                        {
                            hitLootAwarded = hitLoot;
                        }
                        else if (_tryApplyBankDelta != null)
                        {
                            TurfZoneDefinition hitDef = GangCatalog.FindZoneById(zoneId);
                            if (_tryApplyBankDelta(hitLoot, "gang-turf-hit", $"Jarahan Hit: {hitDef?.DisplayName ?? zoneId}"))
                            {
                                hitLootAwarded = hitLoot;
                            }
                        }
                    }
                }
                else if (capturedEnemyZone)
                {
                    int captureBonus = _service.GetCaptureBonus(zoneId);
                    TurfZoneDefinition capturedDef = GangCatalog.FindZoneById(zoneId);
                    string bonusTitle = capturedDef != null && capturedDef.IsHoodHq
                        ? $"Bonus Raid HQ: {capturedDef.DisplayName}"
                        : $"Bonus Rebut Wilayah: {capturedDef?.DisplayName ?? zoneId}";
                    if (captureBonus > 0 && _tryApplyBankDelta != null)
                    {
                        _tryApplyBankDelta(captureBonus, "gang-turf-capture", bonusTitle);
                    }
                }
            }
            else if (outcome == GangWarOutcome.DefeatPlayerDied || outcome == GangWarOutcome.DefeatLeftZone)
            {
                _service.AddGangHeat(isHitMode ? 5 : 8);
                PlayWarAudioCue("ScreenFlash", "MissionFailedSounds");
            }

            if (!string.IsNullOrWhiteSpace(rivalId) &&
                !string.Equals(rivalId, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                _service.AdjustDiplomacyStanding(rivalId, isHitMode ? -10 : -25, nowUnix, record.Message);
                if (!isHitMode)
                {
                    SendRivalDiplomacySms(rivalId, nowUnix, "war_resolved");
                }
            }

            _warEngine.BeginCleanup();
            CleanupWarEntities();
            ResetAmbientGangWarRelationships();
            _warEngine.CompleteCleanup();

            RefreshAllTurfBlips();
            _service.SaveIfDirty();

            EvoVToastTone tone = outcome == GangWarOutcome.Victory ? EvoVToastTone.Success : EvoVToastTone.Warning;
            if (isHitMode && hitLootAwarded > 0)
            {
                EvoVToast.Post($"TurfNet: {record.Message} (+${hitLootAwarded:N0})", tone, isImportant: true);
            }
            else if (capturedEnemyZone)
            {
                int bonus = _service.GetCaptureBonus(zoneId);
                EvoVToast.Post($"TurfNet: {record.Message} (+${bonus:N0})", tone, isImportant: true);
            }
            else
            {
                EvoVToast.Post($"TurfNet: {record.Message}", tone, isImportant: true);
            }
        }

        public bool StartDefenseWar(string zoneId, string attackerGangId, long nowMs)
        {
            if (!_service.HasGang || _warEngine.IsWarActive)
            {
                return false;
            }

            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            TurfZoneState state = _service.GetZoneState(zoneId);
            if (def == null || state == null)
            {
                return false;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return false;
            }

            EnsureWarRelationshipGroups(player.Handle);
            if (!_warEngine.StartWar(
                zoneId,
                attackerGangId,
                _service.PlayerGangId,
                state.StrengthLevel,
                nowMs,
                isPlayerDefending: true))
            {
                return false;
            }

            CleanupAmbientTurfPeds();
            ApplyAmbientGangWarRelationships(isPlayerDefending: true);

            _spawnCounter = 0;
            _isWarInIntermission = false;
            _isPlayerInsideWarZone = true;
            PreloadFactionWeaponAssets(attackerGangId);
            PreloadFactionWeaponAssets(_service.PlayerGangId);
            SetZoneBlipFlashing(zoneId, true);
            SetZoneWaypoint(zoneId);
            PlayWarAudioCue("FocusIn", "HintCamSounds");
            string attackerName = _service.GetFaction(attackerGangId)?.Name ?? attackerGangId;
            EvoVToast.Post(
                $"PERINGATAN TURF: {attackerName} menyerang {def.DisplayName}! Segera pertahankan wilayah!",
                EvoVToastTone.Warning,
                isImportant: true);
            UpdateTurfWar(nowMs);
            return true;
        }

        private void CleanupWarEntities()
        {
            for (int i = 0; i < _enemyPeds.Count; i++)
            {
                TrackedWarPed entry = _enemyPeds[i];
                RemoveProtectedPedBlip(entry.BlipHandle);
                _protectedGangPedHandles.Remove(entry.Handle);
                try
                {
                    if (entry.Ped != null && entry.Ped.Exists())
                    {
                        entry.Ped.MarkAsNoLongerNeeded();
                    }
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }

            _enemyPeds.Clear();
        }
    }
}
