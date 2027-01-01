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
        private const long NativeGangSweepIntervalMs = 600;
        private const long AmbientTurfUpdateIntervalMs = 1500;
        private const float NativeGangSweepRadius = 105f;
        private const float AmbientTurfDespawnRadius = 115f;
        private const float AmbientSpawnMinDist = 28f;
        private const float AmbientSpawnMaxDist = 72f;
        private const float MinHangoutClusterSeparation = 50f;
        private const int MaxTotalAmbientTurfPeds = 9;
        private const int MaxHangoutClusters = 2;
        private const int MinHangoutGroupSize = 3;
        private const int MaxHangoutGroupSize = 5;
        private const int TargetAmbientWalkers = 3;

        // Anti-"mati 1 tumbuh seribu": freeze spawns during/after combat & mark fight spots cleared.
        private const long CombatSpawnFreezeMs = 75_000;
        private const long GunshotSpawnFreezeMs = 25_000;
        private const float ClearedSpotRadius = 60f;
        private const long ClearedSpotDurationMs = 180_000;
        private const long ZoneEntryToastCooldownMs = 15_000;
        private const float HighSpeedVehicleSpawnGuardMps = 28.0f;

        private static readonly string[] NativeVanillaGangPedModels =
        {
            // Families
            "g_m_y_famca_01",
            "g_m_y_famdnf_01",
            "g_m_y_famfor_01",
            "g_f_y_families_01",
            // Ballas
            "g_m_y_ballaeast_01",
            "g_m_y_ballaorig_01",
            "g_m_y_ballasout_01",
            "g_f_y_ballas_01",
            // Vagos / Mexican
            "g_m_y_mexgang_01",
            "g_m_y_mexgoon_01",
            "g_m_y_mexgoon_02",
            "g_m_y_mexgoon_03",
            "g_f_y_vagos_01",
            "g_m_m_mexboss_01",
            "g_m_m_mexboss_02",
            // Marabunta / Salva
            "g_m_y_salvagoon_01",
            "g_m_y_salvagoon_02",
            "g_m_y_salvagoon_03",
            "g_m_y_salvaboss_01",
            // Aztecas
            "g_m_y_azteca_01",
            // Lost MC
            "g_m_y_lost_01",
            "g_m_y_lost_02",
            "g_m_y_lost_03",
            "g_f_y_lost_01",
            // Triads / Koreans / Armenian / Polish / Street Punks
            "g_m_m_chigoon_01",
            "g_m_m_chigoon_02",
            "g_m_m_chiboss_01",
            "g_m_y_korean_01",
            "g_m_y_korean_02",
            "g_m_y_korlieut_01",
            "g_m_m_korboss_01",
            "g_m_m_armgoon_01",
            "g_m_y_armgoon_02",
            "g_m_m_armboss_01",
            "g_m_y_pologoon_01",
            "g_m_y_pologoon_02",
            "g_m_y_strpunk_01",
            "g_m_y_strpunk_02"
        };

        private sealed class TrackedAmbientTurfPed
        {
            public Ped Ped;
            public int Handle;
            public int ExpectedModelHash;
            public string ZoneId;
            public string OwnerGangId;
            public bool IsPlayerGang;
            public bool IsWalker;
            public int ClusterId;
            public Vector3 ClusterCenter;
            public Vector3 LastKnownPos;
        }

        private sealed class ClearedCombatSpot
        {
            public Vector3 Position;
            public long ExpiresAtMs;
        }

        private sealed class TrackedHqVehicle
        {
            public Vehicle Vehicle;
            public int Handle;
            public string ZoneId;
            public string OwnerGangId;
        }

        private readonly List<TrackedAmbientTurfPed> _ambientTurfPeds = new List<TrackedAmbientTurfPed>();
        private readonly List<TrackedHqVehicle> _hqParkedVehicles = new List<TrackedHqVehicle>();
        private readonly List<ClearedCombatSpot> _clearedCombatSpots = new List<ClearedCombatSpot>();
        private readonly Dictionary<string, long> _lastZoneToastMsByZone = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private HashSet<uint> _nativeAmbientGangHashes;
        private HashSet<uint> _nativeGangModelHashes;
        private long _lastNativeGangSweepMs;
        private long _lastAmbientTurfUpdateMs;
        private long _ambientSpawnFreezeUntilMs;
        private int _nextHangoutClusterId = 1;
        private string _lastEnteredTurfZoneId = string.Empty;
        private float _lastAppliedWantedMultiplier = 1.0f;

        private void SetNativeGangModelsSuppressed(bool suppressed)
        {
            EnsureNativeAmbientGangLookups();
            foreach (uint modelHash in _nativeGangModelHashes)
            {
                EvoVNatives.SetPedModelIsSuppressed(modelHash, suppressed);
            }
        }

        private void EnsureNativeAmbientGangLookups()
        {
            if (_nativeAmbientGangHashes == null)
            {
                _nativeAmbientGangHashes = new HashSet<uint>();
                for (int i = 0; i < NativeAmbientGangGroups.Length; i++)
                {
                    uint h = EvoVNatives.GetHashKey(NativeAmbientGangGroups[i]);
                    if (h != 0u)
                    {
                        _nativeAmbientGangHashes.Add(h);
                    }
                }
            }

            if (_nativeGangModelHashes == null)
            {
                _nativeGangModelHashes = new HashSet<uint>();
                for (int i = 0; i < NativeVanillaGangPedModels.Length; i++)
                {
                    uint h = EvoVNatives.GetHashKey(NativeVanillaGangPedModels[i]);
                    if (h != 0u)
                    {
                        _nativeGangModelHashes.Add(h);
                    }
                }
            }
        }

        private void UpdateAmbientTurfPresence(long nowMs)
        {
            if (_warEngine.IsWarActive)
            {
                return;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return;
            }

            if (EvoVNatives.GetInteriorFromEntity(player.Handle) != 0)
            {
                return;
            }

            // Layer 1: Fast global sweep of any native vanilla gang peds anywhere in sandbox
            // (complementing SET_PED_MODEL_IS_SUPPRESSED).
            if (nowMs - _lastNativeGangSweepMs >= NativeGangSweepIntervalMs)
            {
                _lastNativeGangSweepMs = nowMs;
                SweepNativeGangPeds(player);
            }

            // Layer 2: Distance-based streaming of hangout clusters & walkers with combat freeze.
            if (nowMs - _lastAmbientTurfUpdateMs < AmbientTurfUpdateIntervalMs)
            {
                return;
            }

            _lastAmbientTurfUpdateMs = nowMs;
            PruneExpiredClearedSpots(nowMs);

            Vector3 playerPos = player.Position;
            TurfZoneDefinition currentZone = FindZoneContainingPosition(playerPos);
            TurfZoneState zoneState = currentZone != null ? _service.GetZoneState(currentZone.ZoneId) : null;
            string currentOwnerId = zoneState != null ? (zoneState.OwnerGangId ?? string.Empty) : string.Empty;

            HandleTurfZoneTransition(currentZone, zoneState, nowMs);
            SyncPoliceWantedMultiplier(currentZone);

            bool anyCombatActive = PruneAndInspectAmbientTurfPeds(playerPos, currentZone?.ZoneId, currentOwnerId, nowMs);
            PruneHqParkedVehicles(playerPos, currentZone?.ZoneId, currentOwnerId);

            if (currentZone == null || zoneState == null || string.IsNullOrWhiteSpace(currentOwnerId))
            {
                return;
            }

            if (player.IsShooting)
            {
                ExtendAmbientSpawnFreeze(nowMs + GunshotSpawnFreezeMs);
            }

            if (anyCombatActive || nowMs < _ambientSpawnFreezeUntilMs)
            {
                return;
            }

            // Skip spawning ambient clusters/walkers when speeding through turf in a fast vehicle.
            if (player.IsInVehicle())
            {
                Vehicle playerVeh = player.CurrentVehicle;
                if (playerVeh != null && playerVeh.Exists() && playerVeh.Speed > HighSpeedVehicleSpawnGuardMps)
                {
                    return;
                }
            }

            GangDefinition ownerFaction = _service.GetFaction(currentOwnerId);
            if (ownerFaction == null)
            {
                return;
            }

            // In an HQ Hood, maintain 1-2 parked faction vehicles near the Hood center.
            if (currentZone.IsHoodHq && _hqParkedVehicles.Count < 2)
            {
                TrySpawnHqParkedVehicle(playerPos, currentZone, ownerFaction);
            }

            if (_ambientTurfPeds.Count >= MaxTotalAmbientTurfPeds)
            {
                return;
            }

            bool ownedByPlayerGang = _service.HasGang &&
                string.Equals(currentOwnerId, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase);

            List<Vector3> activeClusterCenters = CollectActiveClusterCenters(out int activeWalkers);
            int remainingSlots = MaxTotalAmbientTurfPeds - _ambientTurfPeds.Count;

            // Stream 1 hangout cluster (3-5 peds) if below cluster cap and room allows.
            if (activeClusterCenters.Count < MaxHangoutClusters && remainingSlots >= MinHangoutGroupSize)
            {
                if (TrySpawnAmbientTurfHangoutGroup(
                    player,
                    playerPos,
                    currentZone,
                    ownerFaction,
                    ownedByPlayerGang,
                    activeClusterCenters,
                    remainingSlots,
                    nowMs))
                {
                    return;
                }
            }

            // Otherwise stream 1 casual sidewalk walker so blocks feel alive as the player moves around.
            if (activeWalkers < TargetAmbientWalkers && remainingSlots > 0)
            {
                TrySpawnAmbientTurfWalker(player, playerPos, currentZone, ownerFaction, ownedByPlayerGang, nowMs);
            }
        }

        private void ExtendAmbientSpawnFreeze(long untilMs)
        {
            if (untilMs > _ambientSpawnFreezeUntilMs)
            {
                _ambientSpawnFreezeUntilMs = untilMs;
            }
        }

        private void RecordClearedCombatSpot(Vector3 pos, long nowMs)
        {
            for (int i = 0; i < _clearedCombatSpots.Count; i++)
            {
                if (_clearedCombatSpots[i].Position.DistanceTo2D(pos) < 25f)
                {
                    _clearedCombatSpots[i].Position = pos;
                    _clearedCombatSpots[i].ExpiresAtMs = Math.Max(_clearedCombatSpots[i].ExpiresAtMs, nowMs + ClearedSpotDurationMs);
                    return;
                }
            }

            _clearedCombatSpots.Add(new ClearedCombatSpot
            {
                Position = pos,
                ExpiresAtMs = nowMs + ClearedSpotDurationMs
            });
        }

        private void PruneExpiredClearedSpots(long nowMs)
        {
            for (int i = _clearedCombatSpots.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _clearedCombatSpots[i].ExpiresAtMs)
                {
                    _clearedCombatSpots.RemoveAt(i);
                }
            }
        }

        private bool IsInsideClearedSpot(Vector3 pos, long nowMs)
        {
            for (int i = 0; i < _clearedCombatSpots.Count; i++)
            {
                if (nowMs < _clearedCombatSpots[i].ExpiresAtMs &&
                    _clearedCombatSpots[i].Position.DistanceTo2D(pos) < ClearedSpotRadius)
                {
                    return true;
                }
            }

            return false;
        }

        private List<Vector3> CollectActiveClusterCenters(out int activeWalkers)
        {
            var seenClusterIds = new HashSet<int>();
            var centers = new List<Vector3>();
            activeWalkers = 0;

            for (int i = 0; i < _ambientTurfPeds.Count; i++)
            {
                TrackedAmbientTurfPed entry = _ambientTurfPeds[i];
                if (entry.IsWalker)
                {
                    activeWalkers++;
                    continue;
                }

                if (entry.ClusterId != 0 && seenClusterIds.Add(entry.ClusterId))
                {
                    centers.Add(entry.ClusterCenter);
                }
            }

            return centers;
        }

        private void SweepNativeGangPeds(Ped player)
        {
            EnsureNativeAmbientGangLookups();

            Ped[] nearby = World.GetNearbyPeds(player, NativeGangSweepRadius);
            if (nearby == null || nearby.Length == 0)
            {
                return;
            }

            for (int i = 0; i < nearby.Length; i++)
            {
                Ped p = nearby[i];
                if (p == null || !p.Exists() || p.IsPlayer || !p.IsHuman || p.IsDead)
                {
                    continue;
                }

                int handle = p.Handle;
                if (_protectedGangPedHandles.Contains(handle) ||
                    IsTrackedAmbientTurfPed(handle) ||
                    IsTrackedWarEnemyPed(handle))
                {
                    continue;
                }

                // Skip drivers/passengers in moving traffic vehicles so cars are not left rolling driverless.
                if (p.IsInVehicle())
                {
                    Vehicle veh = p.CurrentVehicle;
                    if (veh != null && veh.Exists() && veh.Speed >= 2.0f)
                    {
                        continue;
                    }
                }

                int pedType = EvoVNatives.GetPedType(handle);
                uint pedRelHash = EvoVNatives.GetPedRelationshipGroupHash(handle);
                uint modelHash = unchecked((uint)p.Model.Hash);

                bool isNativeGang = pedType == 26 || pedType == 20 || pedType == 29 ||
                    (pedRelHash != 0u && _nativeAmbientGangHashes.Contains(pedRelHash)) ||
                    (modelHash != 0u && _nativeGangModelHashes.Contains(modelHash));
                if (!isNativeGang)
                {
                    continue;
                }

                try
                {
                    p.Delete();
                }
                catch
                {
                    // Ignore cleanup errors on transient ambient peds.
                }
            }
        }

        private bool TrySpawnAmbientTurfHangoutGroup(
            Ped player,
            Vector3 playerPos,
            TurfZoneDefinition zone,
            GangDefinition ownerFaction,
            bool ownedByPlayerGang,
            List<Vector3> existingClusterCenters,
            int maxSpawnCount,
            long nowMs)
        {
            if (!TryPickAmbientTurfHangoutCenter(playerPos, zone, existingClusterCenters, nowMs, out Vector3 hangoutCenter))
            {
                return false;
            }

            int desiredSize = SharedRng.Instance.Next(MinHangoutGroupSize, MaxHangoutGroupSize + 1);
            int groupSize = Math.Min(desiredSize, maxSpawnCount);
            if (groupSize < MinHangoutGroupSize)
            {
                return false;
            }

            string[] scenarios = BuildHangoutScenarioRoles(groupSize);
            int clusterId = _nextHangoutClusterId++;

            if (ownedByPlayerGang)
            {
                EnsureWarRelationshipGroups(player.Handle);
            }

            uint rivalRelHash = !ownedByPlayerGang && !string.IsNullOrWhiteSpace(ownerFaction.RelGroupName)
                ? EvoVNatives.GetHashKey(ownerFaction.RelGroupName)
                : 0u;
            if (rivalRelHash != 0u)
            {
                EnsureAmbientRivalCalmRelationship(player.Handle, rivalRelHash);
            }

            uint weaponHash = PrepareTierOneWeaponHash(ownerFaction);
            float baseRadius = groupSize >= 5 ? 1.80f : 1.45f;
            double startAngle = SharedRng.Instance.NextDouble() * Math.PI * 2.0;
            int spawnedCount = 0;

            for (int idx = 0; idx < groupSize; idx++)
            {
                double angle = startAngle + (Math.PI * 2.0 * idx / groupSize) +
                    ((SharedRng.Instance.NextDouble() - 0.5) * 0.32);
                float radius = baseRadius + (float)((SharedRng.Instance.NextDouble() - 0.5) * 0.34);

                float slotX = hangoutCenter.X + (float)Math.Cos(angle) * radius;
                float slotY = hangoutCenter.Y + (float)Math.Sin(angle) * radius;
                float groundZ = World.GetGroundHeight(new Vector2(slotX, slotY));
                float slotZ = (groundZ > -50f && Math.Abs(groundZ - hangoutCenter.Z) <= 2.5f)
                    ? groundZ
                    : hangoutCenter.Z;

                if (EvoVNatives.GetInteriorAtCoords(slotX, slotY, slotZ) != 0)
                {
                    continue;
                }

                // Face inward toward the center of the hangout circle.
                float dx = hangoutCenter.X - slotX;
                float dy = hangoutCenter.Y - slotY;
                float heading = (float)(Math.Atan2(-dx, dy) * (180.0 / Math.PI));
                if (heading < 0f)
                {
                    heading += 360f;
                }

                Ped ped = SpawnSingleAmbientGangPed(
                    ownerFaction,
                    ownedByPlayerGang,
                    rivalRelHash,
                    weaponHash,
                    slotX,
                    slotY,
                    slotZ,
                    heading,
                    out int modelHash);

                if (ped == null)
                {
                    continue;
                }

                EvoVNatives.TaskStartScenarioInPlace(ped.Handle, scenarios[idx], 0, false);

                _ambientTurfPeds.Add(new TrackedAmbientTurfPed
                {
                    Ped = ped,
                    Handle = ped.Handle,
                    ExpectedModelHash = modelHash,
                    ZoneId = zone.ZoneId,
                    OwnerGangId = ownerFaction.Id,
                    IsPlayerGang = ownedByPlayerGang,
                    IsWalker = false,
                    ClusterId = clusterId,
                    ClusterCenter = hangoutCenter,
                    LastKnownPos = new Vector3(slotX, slotY, slotZ)
                });

                spawnedCount++;
            }

            return spawnedCount > 0;
        }

        private void TrySpawnAmbientTurfWalker(
            Ped player,
            Vector3 playerPos,
            TurfZoneDefinition zone,
            GangDefinition ownerFaction,
            bool ownedByPlayerGang,
            long nowMs)
        {
            if (!TryPickAmbientTurfWalkerPos(playerPos, zone, nowMs, out Vector3 spawnPos))
            {
                return;
            }

            if (ownedByPlayerGang)
            {
                EnsureWarRelationshipGroups(player.Handle);
            }

            uint rivalRelHash = !ownedByPlayerGang && !string.IsNullOrWhiteSpace(ownerFaction.RelGroupName)
                ? EvoVNatives.GetHashKey(ownerFaction.RelGroupName)
                : 0u;
            if (rivalRelHash != 0u)
            {
                EnsureAmbientRivalCalmRelationship(player.Handle, rivalRelHash);
            }

            uint weaponHash = PrepareTierOneWeaponHash(ownerFaction);
            float heading = (float)(SharedRng.Instance.NextDouble() * 360.0);

            Ped ped = SpawnSingleAmbientGangPed(
                ownerFaction,
                ownedByPlayerGang,
                rivalRelHash,
                weaponHash,
                spawnPos.X,
                spawnPos.Y,
                spawnPos.Z,
                heading,
                out int modelHash);

            if (ped == null)
            {
                return;
            }

            EvoVNatives.TaskWanderStandard(ped.Handle);

            _ambientTurfPeds.Add(new TrackedAmbientTurfPed
            {
                Ped = ped,
                Handle = ped.Handle,
                ExpectedModelHash = modelHash,
                ZoneId = zone.ZoneId,
                OwnerGangId = ownerFaction.Id,
                IsPlayerGang = ownedByPlayerGang,
                IsWalker = true,
                ClusterId = 0,
                ClusterCenter = Vector3.Zero,
                LastKnownPos = spawnPos
            });
        }

        private uint PrepareTierOneWeaponHash(GangDefinition ownerFaction)
        {
            string weaponName = ownerFaction.WeaponTiers != null && ownerFaction.WeaponTiers.Count > 0
                ? ownerFaction.WeaponTiers[0]
                : "WEAPON_PISTOL";
            uint weaponHash = EvoVNatives.GetHashKey(weaponName);
            if (weaponHash != 0u)
            {
                int wModelHash = EvoVNatives.GetWeaponTypeModel(weaponHash);
                if (wModelHash != 0)
                {
                    var wModel = new Model(wModelHash);
                    if (!wModel.IsLoaded)
                    {
                        wModel.Request(250);
                    }
                }
            }

            return weaponHash;
        }

        private Ped SpawnSingleAmbientGangPed(
            GangDefinition ownerFaction,
            bool ownedByPlayerGang,
            uint rivalRelHash,
            uint weaponHash,
            float x,
            float y,
            float z,
            float heading,
            out int modelHash)
        {
            modelHash = 0;
            string modelName = ownerFaction.PedModels != null && ownerFaction.PedModels.Count > 0
                ? ownerFaction.PedModels[SharedRng.Instance.Next(ownerFaction.PedModels.Count)]
                : "g_m_y_famca_01";

            try
            {
                var model = new Model(modelName);
                if (!model.IsLoaded)
                {
                    model.Request(350);
                }

                if (!model.IsLoaded)
                {
                    return null;
                }

                modelHash = model.Hash;
                int pedHandle = EvoVNatives.CreatePed(26, unchecked((uint)modelHash), x, y, z, heading);
                model.MarkAsNoLongerNeeded();
                Ped ped = pedHandle != 0 ? Entity.FromHandle(pedHandle) as Ped : null;
                if (ped == null || !ped.Exists())
                {
                    return null;
                }

                if (ownedByPlayerGang)
                {
                    EvoVNatives.SetPedRelationshipGroupHash(ped.Handle, _warAllyGroupHash);
                    _protectedGangPedHandles.Add(ped.Handle);
                }
                else if (rivalRelHash != 0u)
                {
                    EvoVNatives.SetPedRelationshipGroupHash(ped.Handle, rivalRelHash);
                }

                if (weaponHash != 0u)
                {
                    ped.Weapons.Give((WeaponHash)weaponHash, 120, equipNow: false, isAmmoLoaded: true);
                }

                EvoVNatives.SetPedFleeAttributes(ped.Handle, 0, false);
                EvoVNatives.SetPedCombatAttributes(ped.Handle, 46, true);
                EvoVNatives.SetPedCombatAttributes(ped.Handle, 5, false);
                EvoVNatives.SetPedCombatAttributes(ped.Handle, 17, false);
                EvoVNatives.SetPedCombatAttributes(ped.Handle, 58, true);

                return ped;
            }
            catch (Exception ex)
            {
                _logger?.Warn("GangModule", $"Failed spawning ambient turf ped '{modelName}': {ex.Message}");
                return null;
            }
        }

        private static string[] BuildHangoutScenarioRoles(int groupSize)
        {
            var roles = new string[groupSize];
            for (int i = 0; i < groupSize; i++)
            {
                switch (i)
                {
                    case 0:
                    case 1:
                        roles[i] = "WORLD_HUMAN_HANG_OUT_STREET";
                        break;
                    case 2:
                        roles[i] = "WORLD_HUMAN_PICNIC";
                        break;
                    case 3:
                        roles[i] = "WORLD_HUMAN_STAND_MOBILE";
                        break;
                    default:
                        roles[i] = SharedRng.Instance.Next(2) == 0
                            ? "WORLD_HUMAN_PICNIC"
                            : "WORLD_HUMAN_SMOKING";
                        break;
                }
            }

            for (int i = groupSize - 1; i > 0; i--)
            {
                int j = SharedRng.Instance.Next(i + 1);
                string tmp = roles[i];
                roles[i] = roles[j];
                roles[j] = tmp;
            }

            return roles;
        }

        private bool TryPickAmbientTurfHangoutCenter(
            Vector3 playerPos,
            TurfZoneDefinition zone,
            List<Vector3> existingClusterCenters,
            long nowMs,
            out Vector3 result)
        {
            Vector3 zoneCenter = new Vector3(zone.CenterX, zone.CenterY, zone.CenterZ);
            bool anchorAtHq = zone.IsHoodHq && playerPos.DistanceTo2D(zoneCenter) <= 95f;
            float minClusterSep = anchorAtHq ? 24f : MinHangoutClusterSeparation;

            for (int attempt = 0; attempt < 14; attempt++)
            {
                double angle = SharedRng.Instance.NextDouble() * Math.PI * 2.0;
                Vector3 probe;
                if (anchorAtHq)
                {
                    float hqDist = 10f + (float)(SharedRng.Instance.NextDouble() * 38f);
                    probe = new Vector3(
                        zoneCenter.X + (float)Math.Cos(angle) * hqDist,
                        zoneCenter.Y + (float)Math.Sin(angle) * hqDist,
                        zoneCenter.Z);
                }
                else
                {
                    float dist = AmbientSpawnMinDist +
                        (float)(SharedRng.Instance.NextDouble() * (AmbientSpawnMaxDist - AmbientSpawnMinDist));
                    probe = new Vector3(
                        playerPos.X + (float)Math.Cos(angle) * dist,
                        playerPos.Y + (float)Math.Sin(angle) * dist,
                        playerPos.Z);
                }

                Vector3 sidewalk = World.GetNextPositionOnSidewalk(probe);
                float minPlayerDist = anchorAtHq ? 16f : (AmbientSpawnMinDist - 4f);
                if (sidewalk == Vector3.Zero ||
                    Math.Abs(sidewalk.Z - playerPos.Z) > 6.5f ||
                    sidewalk.DistanceTo2D(playerPos) < minPlayerDist ||
                    !zone.ContainsPoint(sidewalk.X, sidewalk.Y) ||
                    EvoVNatives.GetInteriorAtCoords(sidewalk.X, sidewalk.Y, sidewalk.Z) != 0 ||
                    IsInsideClearedSpot(sidewalk, nowMs))
                {
                    continue;
                }

                bool tooCloseToCluster = false;
                for (int i = 0; i < existingClusterCenters.Count; i++)
                {
                    if (existingClusterCenters[i].DistanceTo2D(sidewalk) < minClusterSep)
                    {
                        tooCloseToCluster = true;
                        break;
                    }
                }

                if (!tooCloseToCluster)
                {
                    result = sidewalk;
                    return true;
                }
            }

            result = Vector3.Zero;
            return false;
        }

        private bool TryPickAmbientTurfWalkerPos(Vector3 playerPos, TurfZoneDefinition zone, long nowMs, out Vector3 result)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                double angle = SharedRng.Instance.NextDouble() * Math.PI * 2.0;
                float dist = AmbientSpawnMinDist +
                    (float)(SharedRng.Instance.NextDouble() * (AmbientSpawnMaxDist - AmbientSpawnMinDist));
                Vector3 probe = new Vector3(
                    playerPos.X + (float)Math.Cos(angle) * dist,
                    playerPos.Y + (float)Math.Sin(angle) * dist,
                    playerPos.Z);

                Vector3 sidewalk = World.GetNextPositionOnSidewalk(probe);
                if (sidewalk == Vector3.Zero ||
                    Math.Abs(sidewalk.Z - playerPos.Z) > 6.5f ||
                    sidewalk.DistanceTo2D(playerPos) < AmbientSpawnMinDist - 4f ||
                    !zone.ContainsPoint(sidewalk.X, sidewalk.Y) ||
                    EvoVNatives.GetInteriorAtCoords(sidewalk.X, sidewalk.Y, sidewalk.Z) != 0 ||
                    IsInsideClearedSpot(sidewalk, nowMs))
                {
                    continue;
                }

                bool tooCloseToPed = false;
                for (int i = 0; i < _ambientTurfPeds.Count; i++)
                {
                    Ped other = _ambientTurfPeds[i].Ped;
                    if (other != null && other.Exists() && other.Position.DistanceTo2D(sidewalk) < 14f)
                    {
                        tooCloseToPed = true;
                        break;
                    }
                }

                if (!tooCloseToPed)
                {
                    result = sidewalk;
                    return true;
                }
            }

            result = Vector3.Zero;
            return false;
        }

        private bool IsTrackedAmbientTurfPed(int handle)
        {
            for (int i = 0; i < _ambientTurfPeds.Count; i++)
            {
                if (_ambientTurfPeds[i].Handle == handle)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsTrackedWarEnemyPed(int handle)
        {
            for (int i = 0; i < _enemyPeds.Count; i++)
            {
                if (_enemyPeds[i].Handle == handle)
                {
                    return true;
                }
            }

            return false;
        }

        private bool PruneAndInspectAmbientTurfPeds(Vector3 playerPos, string activeZoneId, string activeOwnerId, long nowMs)
        {
            bool anyCombatActive = false;

            for (int i = _ambientTurfPeds.Count - 1; i >= 0; i--)
            {
                TrackedAmbientTurfPed entry = _ambientTurfPeds[i];
                bool exists = entry.Ped != null && entry.Ped.Exists();
                bool recycled = exists && entry.ExpectedModelHash != 0 && entry.Ped.Model.Hash != entry.ExpectedModelHash;
                bool isDead = exists && !recycled && entry.Ped.IsDead;

                if (exists && !recycled && !isDead)
                {
                    entry.LastKnownPos = entry.Ped.Position;
                    if (entry.Ped.IsInCombat)
                    {
                        anyCombatActive = true;
                        ExtendAmbientSpawnFreeze(nowMs + CombatSpawnFreezeMs);
                    }
                }

                if (isDead)
                {
                    Vector3 deathPos = entry.Ped.Position != Vector3.Zero ? entry.Ped.Position : entry.LastKnownPos;
                    RecordClearedCombatSpot(deathPos, nowMs);
                    ExtendAmbientSpawnFreeze(nowMs + CombatSpawnFreezeMs);
                }

                bool wrongZoneOrOwner = string.IsNullOrEmpty(activeZoneId) ||
                    !string.Equals(entry.ZoneId, activeZoneId, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(entry.OwnerGangId, activeOwnerId, StringComparison.OrdinalIgnoreCase);
                bool tooFar = exists && !recycled && entry.Ped.Position.DistanceTo2D(playerPos) > AmbientTurfDespawnRadius;

                if (!exists || recycled || isDead || wrongZoneOrOwner || tooFar)
                {
                    if (entry.IsPlayerGang)
                    {
                        _protectedGangPedHandles.Remove(entry.Handle);
                    }

                    if (exists && !recycled)
                    {
                        try
                        {
                            entry.Ped.MarkAsNoLongerNeeded();
                        }
                        catch
                        {
                            // Ignore cleanup errors.
                        }
                    }

                    _ambientTurfPeds.RemoveAt(i);
                }
            }

            return anyCombatActive;
        }

        private void CleanupAmbientTurfPeds()
        {
            for (int i = 0; i < _ambientTurfPeds.Count; i++)
            {
                TrackedAmbientTurfPed entry = _ambientTurfPeds[i];
                if (entry.IsPlayerGang)
                {
                    _protectedGangPedHandles.Remove(entry.Handle);
                }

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

            _ambientTurfPeds.Clear();
            _clearedCombatSpots.Clear();
            _lastZoneToastMsByZone.Clear();
            _lastEnteredTurfZoneId = string.Empty;
            _ambientSpawnFreezeUntilMs = 0;
            if (Math.Abs(_lastAppliedWantedMultiplier - 1.0f) > 0.001f)
            {
                EvoVNatives.SetWantedLevelMultiplier(1.0f);
                _lastAppliedWantedMultiplier = 1.0f;
            }
            CleanupHqParkedVehicles();
        }

        private void HandleTurfZoneTransition(TurfZoneDefinition currentZone, TurfZoneState zoneState, long nowMs)
        {
            string newZoneId = currentZone != null ? currentZone.ZoneId : string.Empty;
            if (string.Equals(newZoneId, _lastEnteredTurfZoneId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastEnteredTurfZoneId = newZoneId;
            if (currentZone == null)
            {
                return;
            }

            if (_lastZoneToastMsByZone.TryGetValue(newZoneId, out long lastToastMs) &&
                (nowMs - lastToastMs) < ZoneEntryToastCooldownMs)
            {
                return;
            }

            _lastZoneToastMsByZone[newZoneId] = nowMs;

            string ownerId = zoneState != null ? (zoneState.OwnerGangId ?? string.Empty) : string.Empty;
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                EvoVToast.Post($"Memasuki {currentZone.DisplayName} — Wilayah Netral", EvoVToastTone.Info);
                return;
            }

            string ownerName = _service.GetFaction(ownerId)?.Name ?? ownerId;
            int level = zoneState != null ? zoneState.StrengthLevel : 1;
            bool isOwn = _service.HasGang &&
                string.Equals(ownerId, _service.PlayerGangId, StringComparison.OrdinalIgnoreCase);

            EvoVToast.Post(
                $"Memasuki {currentZone.DisplayName} — Wilayah {ownerName} (Lv.{level})",
                isOwn ? EvoVToastTone.Success : EvoVToastTone.Warning);
        }

        private void SyncPoliceWantedMultiplier(TurfZoneDefinition currentZone)
        {
            float target = currentZone != null
                ? _service.GetPoliceWantedMultiplierForZone(currentZone.ZoneId)
                : 1.0f;

            if (Math.Abs(target - _lastAppliedWantedMultiplier) > 0.001f)
            {
                EvoVNatives.SetWantedLevelMultiplier(target);
                _lastAppliedWantedMultiplier = target;
            }
        }

        private static void EnsureAmbientRivalCalmRelationship(int playerHandle, uint rivalRelHash)
        {
            if (playerHandle == 0 || rivalRelHash == 0u)
            {
                return;
            }

            uint playerGroup = EvoVNatives.GetPedRelationshipGroupHash(playerHandle);
            if (playerGroup != 0u)
            {
                EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, rivalRelHash, playerGroup);
                EvoVNatives.SetRelationshipBetweenGroups(EvoVNatives.RelNeutral, playerGroup, rivalRelHash);
            }
        }

        /// <summary>
        /// Direct Wave 1 Conversion (Opsi 1): converts living rival ambient/HQ turf peds in the war zone
        /// directly into tracked Wave 1 war enemies so they seamlessly pull weapons and fight without vanishing
        /// or spawning duplicate crowds.
        /// </summary>
        private int ConvertAmbientTurfPedsToWaveOne(string zoneId, GangDefinition enemyFaction, int strengthLevel, long nowMs)
        {
            if (enemyFaction == null || _ambientTurfPeds.Count == 0)
            {
                return 0;
            }

            int maxConvert = Math.Max(0, _warEngine.WaveTicketsRemaining);
            if (maxConvert == 0)
            {
                return 0;
            }

            int converted = 0;
            for (int i = _ambientTurfPeds.Count - 1; i >= 0 && converted < maxConvert; i--)
            {
                TrackedAmbientTurfPed entry = _ambientTurfPeds[i];
                if (entry.IsPlayerGang ||
                    !string.Equals(entry.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                    entry.Ped == null || !entry.Ped.Exists() || entry.Ped.IsDead)
                {
                    continue;
                }

                if (entry.ExpectedModelHash != 0 && entry.Ped.Model.Hash != entry.ExpectedModelHash)
                {
                    continue;
                }

                try
                {
                    EvoVNatives.ClearPedTasksImmediately(entry.Handle);
                    EvoVNatives.SetEntityAsMissionEntity(entry.Handle, true, true);
                    uint weaponHash = ConfigureWarPed(entry.Ped, enemyFaction, strengthLevel, isEnemy: true, _spawnCounter++);
                    int blipHandle = CreateProtectedPedBlip(entry.Handle, colour: 1, scale: 0.75f);

                    _enemyPeds.Add(new TrackedWarPed
                    {
                        Ped = entry.Ped,
                        Handle = entry.Handle,
                        BlipHandle = blipHandle,
                        ExpectedModelHash = entry.ExpectedModelHash,
                        WeaponHash = weaponHash,
                        LastPos = entry.Ped.Position,
                        LastMovedMs = nowMs,
                        StuckCount = 0,
                        CountedDead = false
                    });
                    _protectedGangPedHandles.Add(entry.Handle);
                    _ambientTurfPeds.RemoveAt(i);
                    converted++;
                }
                catch
                {
                    // Skip ped if conversion fails.
                }
            }

            return converted;
        }

        private void TrySpawnHqParkedVehicle(Vector3 playerPos, TurfZoneDefinition zone, GangDefinition ownerFaction)
        {
            if (ownerFaction.VehicleModels == null || ownerFaction.VehicleModels.Count == 0)
            {
                return;
            }

            Vector3 zoneCenter = new Vector3(zone.CenterX, zone.CenterY, zone.CenterZ);
            if (playerPos.DistanceTo2D(zoneCenter) > 95f)
            {
                return;
            }

            string modelName = ownerFaction.VehicleModels[SharedRng.Instance.Next(ownerFaction.VehicleModels.Count)];
            double angle = SharedRng.Instance.NextDouble() * Math.PI * 2.0;
            float dist = 14f + (float)(SharedRng.Instance.NextDouble() * 26f);
            float probeX = zoneCenter.X + (float)Math.Cos(angle) * dist;
            float probeY = zoneCenter.Y + (float)Math.Sin(angle) * dist;

            if (!EvoVNatives.TryGetClosestVehicleNode(probeX, probeY, zoneCenter.Z, out Vector3 roadPos) ||
                roadPos == Vector3.Zero ||
                roadPos.DistanceTo2D(playerPos) < 18f ||
                !zone.ContainsPoint(roadPos.X, roadPos.Y))
            {
                return;
            }

            for (int i = 0; i < _hqParkedVehicles.Count; i++)
            {
                Vehicle existing = _hqParkedVehicles[i].Vehicle;
                if (existing != null && existing.Exists() && existing.Position.DistanceTo2D(roadPos) < 14f)
                {
                    return;
                }
            }

            try
            {
                var model = new Model(modelName);
                if (!model.IsLoaded)
                {
                    model.Request(350);
                }

                if (!model.IsLoaded)
                {
                    return;
                }

                Vehicle veh = World.CreateVehicle(model, roadPos, (float)(SharedRng.Instance.NextDouble() * 360.0));
                model.MarkAsNoLongerNeeded();
                if (veh == null || !veh.Exists())
                {
                    return;
                }

                veh.IsEngineRunning = false;
                _hqParkedVehicles.Add(new TrackedHqVehicle
                {
                    Vehicle = veh,
                    Handle = veh.Handle,
                    ZoneId = zone.ZoneId,
                    OwnerGangId = ownerFaction.Id
                });
            }
            catch
            {
                // Ignore transient HQ vehicle spawn errors.
            }
        }

        private void PruneHqParkedVehicles(Vector3 playerPos, string activeZoneId, string activeOwnerId)
        {
            for (int i = _hqParkedVehicles.Count - 1; i >= 0; i--)
            {
                TrackedHqVehicle entry = _hqParkedVehicles[i];
                bool exists = entry.Vehicle != null && entry.Vehicle.Exists();
                bool wrongZoneOrOwner = string.IsNullOrEmpty(activeZoneId) ||
                    !string.Equals(entry.ZoneId, activeZoneId, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(entry.OwnerGangId, activeOwnerId, StringComparison.OrdinalIgnoreCase);
                bool tooFar = exists && entry.Vehicle.Position.DistanceTo2D(playerPos) > AmbientTurfDespawnRadius + 20f;

                if (!exists || wrongZoneOrOwner || tooFar)
                {
                    if (exists)
                    {
                        try
                        {
                            entry.Vehicle.MarkAsNoLongerNeeded();
                        }
                        catch
                        {
                            // Ignore cleanup errors.
                        }
                    }

                    _hqParkedVehicles.RemoveAt(i);
                }
            }
        }

        private void CleanupHqParkedVehicles()
        {
            for (int i = 0; i < _hqParkedVehicles.Count; i++)
            {
                try
                {
                    Vehicle veh = _hqParkedVehicles[i].Vehicle;
                    if (veh != null && veh.Exists())
                    {
                        veh.MarkAsNoLongerNeeded();
                    }
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }

            _hqParkedVehicles.Clear();
        }
    }
}
