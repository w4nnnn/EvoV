using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Phone;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        private void ScanClosestInteractablePed(Ped player)
        {
            Ped bestPed = null;
            float bestScore = float.MaxValue;
            bool bestInSameVehicle = false;
            Vector3 playerPos = player.Position;
            Vector3 lookDir;
            try
            {
                lookDir = GameplayCamera.Direction;
                if (lookDir.LengthSquared() < 0.01f)
                {
                    lookDir = player.ForwardVector;
                }
            }
            catch
            {
                lookDir = player.ForwardVector;
            }

            int prevHandle = _candidatePed != null && _candidatePed.Exists() ? _candidatePed.Handle : 0;
            bool playerInVeh = player.IsInVehicle();
            Vehicle playerVeh = playerInVeh ? player.CurrentVehicle : null;
            float vehSpeed = (playerVeh != null && playerVeh.Exists()) ? playerVeh.Speed : 0f;
            float scanRadius = playerInVeh
                ? (vehSpeed <= VehicleOutsideMaxSpeedMps ? VehicleOutsideInteractRangeMeters + 0.5f : 5.0f)
                : InteractRangeMeters + 0.8f;

            Ped[] nearby = World.GetNearbyPeds(player, scanRadius);
            if (nearby != null)
            {
                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped ped = nearby[i];
                    if (ped == null || !ped.Exists() || ped.Handle == player.Handle)
                    {
                        continue;
                    }

                    bool sameVeh = playerInVeh && playerVeh != null && playerVeh.Exists() && ped.IsInVehicle(playerVeh);
                    if (playerInVeh)
                    {
                        if (!sameVeh)
                        {
                            if (vehSpeed > VehicleOutsideMaxSpeedMps)
                            {
                                continue;
                            }

                            if (!IsPedInteractable(ped, player, VehicleOutsideInteractRangeMeters, allowInSameVehicle: false))
                            {
                                continue;
                            }
                        }
                        else if (!IsPedInteractable(ped, player, 6.0f, allowInSameVehicle: true))
                        {
                            continue;
                        }
                    }
                    else
                    {
                        bool companionInCar = ped.IsInVehicle() && _companions.ContainsKey(ped.Handle);
                        float range = companionInCar ? 3.8f : InteractRangeMeters;
                        if (!IsPedInteractable(ped, player, range, allowInSameVehicle: companionInCar))
                        {
                            continue;
                        }
                    }

                    Vector3 delta = ped.Position - playerPos;
                    float dist = delta.Length();
                    float dot = dist > 0.01f ? Vector3.Dot(delta / dist, lookDir) : 1f;
                    float score = dist - Math.Max(0f, dot) * 0.9f;

                    // Prioritize passengers in the same vehicle over outside pedestrians
                    if (sameVeh)
                    {
                        score -= 3.0f;
                    }

                    // Light hysteresis so the floating world-space badge stays steady in crowds
                    if (ped.Handle == prevHandle)
                    {
                        score -= 0.30f;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPed = ped;
                        bestInSameVehicle = sameVeh;
                    }
                }
            }

            _candidatePed = bestPed;
            _candidateIsInSameVehicle = bestPed != null && bestInSameVehicle;
            _candidateArchetype = bestPed != null ? ResolveArchetype(bestPed) : NpcArchetype.Civilian;
            if (bestPed != null && bestPed.Exists())
            {
                if (_customIdentityByPedHandle.TryGetValue(bestPed.Handle, out NpcIdentityProfile customId))
                {
                    _candidateShortName = customId.Name;
                    _candidateRoleLabel = customId.Occupation;
                    _candidateDisplayName = customId.Name + " (" + customId.Occupation + ")";
                }
                else
                {
                    uint mh = unchecked((uint)bestPed.Model.Hash);
                    NpcPersonalityTrait pTrait = NpcInteractionEngine.ResolvePersonality(bestPed.Handle, mh, _candidateArchetype);
                    Vector3 bPos = bestPed.Position;
                    string zc = EvoVNatives.GetNameOfZone(bPos.X, bPos.Y, bPos.Z);
                    NpcIdentityProfile id = NpcInteractionEngine.ResolveIdentity(
                        bestPed.Handle,
                        mh,
                        _candidateArchetype,
                        pTrait,
                        bestPed.Gender == Gender.Female,
                        zc);
                    _candidateShortName = id.Name;
                    _candidateRoleLabel = id.Occupation;
                    _candidateDisplayName = id.Name + " (" + id.Occupation + ")";
                }
            }
            else
            {
                _candidateShortName = string.Empty;
                _candidateRoleLabel = string.Empty;
                _candidateDisplayName = string.Empty;
            }
        }

        private bool IsPedStillInteractableForOpenMenu(Ped ped, Ped player, float extraRange)
        {
            if (ped == null || !ped.Exists() || player == null || !player.Exists())
            {
                return false;
            }

            bool playerInVeh = player.IsInVehicle();
            Vehicle playerVeh = playerInVeh ? player.CurrentVehicle : null;
            if (playerInVeh && playerVeh != null && playerVeh.Exists() && ped.IsInVehicle(playerVeh))
            {
                return IsPedInteractable(ped, player, 10f, allowInSameVehicle: true);
            }

            if (playerInVeh)
            {
                float speed = (playerVeh != null && playerVeh.Exists()) ? playerVeh.Speed : 0f;
                if (speed > VehicleOutsideAutoCloseSpeedMps)
                {
                    return false;
                }

                return IsPedInteractable(ped, player, VehicleOutsideAutoCloseRangeMeters + extraRange, allowInSameVehicle: false);
            }

            bool companionInCar = ped.IsInVehicle() && _companions.ContainsKey(ped.Handle);
            return IsPedInteractable(ped, player, MenuAutoCloseRangeMeters + extraRange, allowInSameVehicle: companionInCar);
        }

        private bool IsPedInteractable(Ped ped, Ped player, float maxRange, bool allowInSameVehicle = false)
        {
            if (ped == null || !ped.Exists() || ped.Handle == player.Handle)
            {
                return false;
            }

            if (_isPedStoredInTrunk != null && _isPedStoredInTrunk(ped.Handle))
            {
                return false;
            }

            if (!ped.IsHuman)
            {
                return false;
            }

            if (ped.IsDead)
            {
                if (player.IsInVehicle() || ped.IsInVehicle())
                {
                    return false;
                }
            }
            else if (ped.IsRagdoll)
            {
                return false;
            }

            if (ped.IsInVehicle() && !allowInSameVehicle)
            {
                return false;
            }

            if (Vector3.Distance(player.Position, ped.Position) > maxRange)
            {
                return false;
            }

            if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
            {
                if (tracked.IsBeingCarried)
                {
                    return false;
                }

                if (!ped.IsDead &&
                    (tracked.CurrentState == NpcBehaviorState.Combat ||
                     tracked.CurrentState == NpcBehaviorState.Fleeing))
                {
                    return false;
                }

                if (player.IsInVehicle() && tracked.CurrentState == NpcBehaviorState.Restrained)
                {
                    return false;
                }
            }

            return true;
        }

        public string RegisterOrResolvePedIdentity(int pedHandle, string overrideName = null, string overrideOccupation = null)
        {
            if (pedHandle == 0)
            {
                return string.Empty;
            }

            Ped ped = Entity.FromHandle(pedHandle) as Ped;
            if (ped == null || !ped.Exists())
            {
                return string.Empty;
            }

            NpcArchetype archetype = ResolveArchetype(ped);
            uint modelHash = unchecked((uint)ped.Model.Hash);
            NpcPersonalityTrait personality = NpcInteractionEngine.ResolvePersonality(ped.Handle, modelHash, archetype);
            bool isFemale = ped.Gender == Gender.Female;
            Vector3 pos = ped.Position;
            string zoneCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);

            NpcIdentityProfile baseId = NpcInteractionEngine.ResolveIdentity(
                ped.Handle,
                modelHash,
                archetype,
                personality,
                isFemale,
                zoneCode);

            string resolvedName = !string.IsNullOrWhiteSpace(overrideName) ? overrideName.Trim() : baseId.Name;
            string resolvedOccupation = !string.IsNullOrWhiteSpace(overrideOccupation) ? overrideOccupation.Trim() : baseId.Occupation;

            _customIdentityByPedHandle[ped.Handle] = new NpcIdentityProfile(
                resolvedName,
                resolvedOccupation,
                baseId.SpeakingStyle,
                baseId.Quirk);

            return resolvedName;
        }

        public void UnregisterPedIdentity(int pedHandle)
        {
            if (pedHandle != 0)
            {
                _customIdentityByPedHandle.Remove(pedHandle);
            }
        }

        private NpcContextSnapshot BuildContextSnapshot(Ped ped, Ped player)
        {
            NpcArchetype archetype = ResolveArchetype(ped);
            uint modelHash = unchecked((uint)ped.Model.Hash);
            NpcPersonalityTrait personality = NpcInteractionEngine.ResolvePersonality(ped.Handle, modelHash, archetype);
            bool isFemale = ped.Gender == Gender.Female;

            Vector3 pos = ped.Position;
            string zoneCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);
            string zoneName = NpcInteractionLabels.FormatZoneName(zoneCode);
            string streetName = string.Empty;
            try
            {
                streetName = World.GetStreetName(pos) ?? string.Empty;
            }
            catch
            {
                streetName = string.Empty;
            }

            NpcIdentityProfile identity = _customIdentityByPedHandle.TryGetValue(ped.Handle, out NpcIdentityProfile customIdentity)
                ? customIdentity
                : NpcInteractionEngine.ResolveIdentity(
                    ped.Handle,
                    modelHash,
                    archetype,
                    personality,
                    isFemale,
                    zoneCode);

            bool hasWeapon = false;
            bool playerHasFirearm = false;
            string weaponName = string.Empty;
            bool isAiming = false;
            int wantedLevel = 0;
            int playerHealthPct = 100;
            int npcHealthPct = 100;
            try
            {
                Weapon currentWeapon = player.Weapons?.Current;
                if (currentWeapon != null && currentWeapon.Hash != WeaponHash.Unarmed)
                {
                    hasWeapon = true;
                    playerHasFirearm = NpcThreatEvaluator.Classify(currentWeapon.Group) >= WeaponThreat.Pistol;
                    weaponName = currentWeapon.Hash.ToString();
                }

                isAiming = Game.Player != null && Game.Player.IsAiming;
                wantedLevel = Game.Player?.Wanted != null ? Game.Player.Wanted.WantedLevel : 0;
                playerHealthPct = ComputeHealthPercent(player.Health, player.MaxHealth);
                npcHealthPct = ComputeHealthPercent(ped.Health, ped.MaxHealth);
            }
            catch
            {
                hasWeapon = false;
            }

            bool npcHasWeapon = false;
            string npcWeaponName = string.Empty;
            try
            {
                Weapon npcBest = ped.Weapons?.BestWeapon;
                if (npcBest != null && npcBest.Hash != WeaponHash.Unarmed)
                {
                    npcHasWeapon = true;
                    npcWeaponName = npcBest.Hash.ToString();
                }
                else
                {
                    Weapon npcCur = ped.Weapons?.Current;
                    if (npcCur != null && npcCur.Hash != WeaponHash.Unarmed)
                    {
                        npcHasWeapon = true;
                        npcWeaponName = npcCur.Hash.ToString();
                    }
                }
            }
            catch
            {
                npcHasWeapon = false;
            }

            Vehicle nearbyVeh = FindPlayerVehicle(player);
            bool hasVehicle = nearbyVeh != null && nearbyVeh.Exists();
            string vehicleName = string.Empty;
            bool vehicleDamaged = false;
            if (hasVehicle)
            {
                try
                {
                    vehicleName = !string.IsNullOrEmpty(nearbyVeh.LocalizedName) ? nearbyVeh.LocalizedName : nearbyVeh.DisplayName;
                    vehicleDamaged = nearbyVeh.BodyHealth < 820f || nearbyVeh.EngineHealth < 800f;
                }
                catch
                {
                    vehicleName = string.Empty;
                }
            }

            bool isCompanion = _companions.TryGetValue(ped.Handle, out NpcCompanionRecord compRec);
            bool isCompanionInVehicle = false;
            if (isCompanion)
            {
                try { isCompanionInVehicle = ped.IsInVehicle(); } catch { isCompanionInVehicle = false; }
            }

            NpcPedSocialGroup socialGroup = NpcPedProfileCatalog.TryGet(modelHash, out NpcPedModelProfile modelProfile)
                ? modelProfile.SocialGroup
                : NpcPedSocialGroup.StreetUrban;
            bool isSurrendered = false;
            bool isRestrained = false;
            bool isBeingCarried = false;
            bool isWounded = false;
            bool hasBeenExtorted = false;
            bool cashAlreadyTaken = false;
            bool isRobberyLatchActive = false;
            int nearbyBystanderCount = 0;
            if (_npcRegistry != null)
            {
                if (_npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
                {
                    isSurrendered = tracked.CurrentState == NpcBehaviorState.Surrendered;
                    isRestrained = tracked.CurrentState == NpcBehaviorState.Restrained;
                    isBeingCarried = tracked.IsBeingCarried;
                    isWounded = !ped.IsDead && tracked.IsDeadOrInjured;
                    hasBeenExtorted = tracked.HasBeenExtorted;
                    cashAlreadyTaken = tracked.CashDroppedForExtortion;
                    isRobberyLatchActive = NpcThreatEvaluator.IsRobberyLatchActive(tracked.RecentRobberyUntilMs, _lastNowMs);
                }

                const float bystanderRadiusSq = 18f * 18f;
                foreach (KeyValuePair<int, NpcTrackedState> pair in _npcRegistry.States)
                {
                    NpcTrackedState other = pair.Value;
                    if (other == null || other.PedHandle == ped.Handle || other.IsDeadOrInjured || other.IsPlayerCompanion || other.IsBeingCarried)
                    {
                        continue;
                    }

                    float dx = other.X - pos.X;
                    float dy = other.Y - pos.Y;
                    float dz = other.Z - pos.Z;
                    if ((dx * dx) + (dy * dy) + (dz * dz) <= bystanderRadiusSq)
                    {
                        nearbyBystanderCount++;
                    }
                }
            }

            int zoneHeatLevel = _zoneHeatTracker != null ? _zoneHeatTracker.GetZoneHeat(zoneCode, _lastNowMs) : 0;

            int trust = _trustByPedHandle.TryGetValue(ped.Handle, out int storedTrust) ? storedTrust : 0;
            NpcMood mood = _moodByPedHandle.TryGetValue(ped.Handle, out NpcMood storedMood)
                ? storedMood
                : NpcInteractionEngine.ResolveInitialMood(personality);

            int npcPocketCash = 0;
            try
            {
                npcPocketCash = Math.Max(0, EvoVNatives.GetPedMoney(ped.Handle));
            }
            catch
            {
                npcPocketCash = 0;
            }

            NpcSocioTier socioTier = NpcSocioTier.Mid;
            if (_npcRegistry != null && _npcRegistry.TryGetState(ped.Handle, out NpcTrackedState trackedTierState))
            {
                socioTier = trackedTierState.SocioTier;
            }
            else
            {
                bool isGangOrSec = archetype == NpcArchetype.GangMember || archetype == NpcArchetype.Security;
                socioTier = NpcProfileClassifier.ClassifySocioTier(zoneCode, 4, npcPocketCash, isGangOrSec);
            }

            string npcInventorySummary = BuildNpcInventorySummary(ped.Handle, modelHash, archetype, socioTier);
            string memorySummary = _memoryByPedHandle.TryGetValue(ped.Handle, out string mem) ? mem : string.Empty;
            bool isSavedContact = _contactIdByPedHandle.ContainsKey(ped.Handle);
            string incident = DetectRecentWorldIncident(player, wantedLevel);

            return new NpcContextSnapshot
            {
                PedHandle = ped.Handle,
                ModelHash = modelHash,
                Archetype = archetype,
                SocioTier = socioTier,
                Personality = personality,
                IsFemale = isFemale,
                NpcName = identity.Name,
                NpcOccupation = identity.Occupation,
                NpcSpeakingStyle = identity.SpeakingStyle,
                NpcQuirk = identity.Quirk,
                Mood = mood,
                ZoneCode = zoneCode,
                ZoneDisplayName = zoneName,
                StreetName = streetName,
                HourOfDay = GTA.Chrono.GameClock.Hour,
                WeatherName = World.Weather.ToString(),
                PlayerWantedLevel = wantedLevel,
                PlayerHealthPercent = playerHealthPct,
                PlayerIsInjured = playerHealthPct < 65,
                PlayerIsAiming = isAiming,
                NpcHealthPercent = npcHealthPct,
                RecentWorldIncident = incident,
                PlayerHasWeapon = hasWeapon,
                PlayerHasFirearm = playerHasFirearm,
                PlayerWeaponName = weaponName,
                NpcHasWeapon = npcHasWeapon,
                NpcWeaponName = npcWeaponName,
                HasBeenExtorted = hasBeenExtorted,
                CashAlreadyTaken = cashAlreadyTaken,
                IsRobberyLatchActive = isRobberyLatchActive,
                NearbyBystanderCount = nearbyBystanderCount,
                ZoneHeatLevel = zoneHeatLevel,
                PlayerHasNearbyVehicle = hasVehicle,
                PlayerVehicleName = vehicleName ?? string.Empty,
                PlayerVehicleDamaged = vehicleDamaged,
                PlayerHasWaypoint = World.WaypointBlip != null && World.WaypointBlip.Exists(),
                NpcPocketCash = npcPocketCash,
                NpcTransferSpent = GetNpcTransferSpent(ped.Handle),
                NpcInventorySummary = npcInventorySummary,
                PlayerCash = _inventoryService != null ? _inventoryService.GetCashTotal() : 0,
                PlayerBankBalance = _getPlayerBankBalance != null ? Math.Max(0, _getPlayerBankBalance()) : 0,
                PlayerHasPhone = PlayerHasPhoneItem(),
                PlayerInventorySummary = BuildPlayerInventorySummaryForAi(),
                NpcMemorySummary = memorySummary,
                IsSavedContact = isSavedContact,
                ArrivedByPhoneMeetup = _meetupPedHandles.Contains(ped.Handle),
                NpcHasPhone = CanPedReportPolice(ped, archetype == NpcArchetype.Police, materializeLoot: false),
                HasActiveQuestWithThisNpc = _activeQuest != null && _activeQuest.GiverPedHandle == ped.Handle,
                HasAnyActiveQuest = _activeQuest != null,
                ActiveQuestSummary = _activeQuest != null && _activeQuest.GiverPedHandle == ped.Handle
                    ? _activeQuest.Description
                    : string.Empty,
                NpcAssignedTaskSummary = FormatAssignedTaskSummary(ped.Handle),
                IsCompanion = isCompanion,
                IsCoercedFollowing = IsPedCoercedFollowing(ped.Handle),
                IsWaiting = isCompanion && compRec.Mode == NpcCompanionMode.Waiting,
                IsGuarding = isCompanion && compRec.Mode == NpcCompanionMode.Guarding,
                IsDrivingToWaypoint = isCompanion && compRec.Mode == NpcCompanionMode.DrivingToWaypoint,
                IsSurrendered = isSurrendered,
                IsRestrained = isRestrained,
                IsBeingCarried = isBeingCarried,
                IsDead = ped.IsDead,
                IsWounded = isWounded,
                ActiveCompanionCount = _companions.Count,
                TrustScore = trust,
                RelationshipStage = GetPedRelationshipStage(ped.Handle),
                AffectionScore = GetPedAffectionScore(ped.Handle),
                IsInsidePlayerSafehouse = IsPlayerInsideSafehouse(),
                SocialGroup = socialGroup,
                IsCompanionInVehicle = isCompanionInVehicle,
                IsCompanionAggressive = isCompanion && compRec.IsAggressiveCombat,
                IsStayingAtSafehouse = isCompanion && compRec.Mode == NpcCompanionMode.StayingAtSafehouse,
                AllowFreeChat = true
            };
        }

        private Dictionary<string, int> GetOrInitNpcInventory(int pedHandle, uint modelHash, NpcArchetype archetype, NpcSocioTier socioTier = NpcSocioTier.Mid)
        {
            if (!_npcInventoryByPedHandle.TryGetValue(pedHandle, out Dictionary<string, int> pocket))
            {
                pocket = NpcInteractionEngine.GenerateInitialNpcInventory(pedHandle, modelHash, archetype, socioTier);
                _npcInventoryByPedHandle[pedHandle] = pocket;
            }

            return pocket;
        }

        private float ResolveItemUnitWeightGrams(string defName)
        {
            if (_inventoryService != null &&
                _inventoryService.Catalog != null &&
                _inventoryService.Catalog.TryGet(defName, out ItemDef def) &&
                def != null &&
                def.WeightGrams > 0f)
            {
                return def.WeightGrams;
            }

            return 0f;
        }

        private string TakeItemFromNpcPocket(int pedHandle, uint modelHash, NpcArchetype archetype, string preferredDefName)
        {
            Dictionary<string, int> pocket = GetOrInitNpcInventory(pedHandle, modelHash, archetype);
            if (pocket.Count == 0)
            {
                return string.Empty;
            }

            string chosen = string.Empty;
            if (!string.IsNullOrWhiteSpace(preferredDefName) &&
                pocket.TryGetValue(preferredDefName, out int qty) && qty > 0)
            {
                chosen = preferredDefName;
            }
            else
            {
                foreach (KeyValuePair<string, int> kv in pocket)
                {
                    if (kv.Value > 0)
                    {
                        chosen = kv.Key;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(chosen))
            {
                return string.Empty;
            }

            int remaining = pocket[chosen] - 1;
            if (remaining <= 0)
            {
                pocket.Remove(chosen);
            }
            else
            {
                pocket[chosen] = remaining;
            }

            return chosen;
        }

        private static int ComputeHealthPercent(int health, int maxHealth)
        {
            if (maxHealth <= 100)
            {
                if (maxHealth <= 0) return 100;
                return Math.Max(0, Math.Min(100, (int)Math.Round(health * 100.0 / maxHealth)));
            }

            double normalized = (health - 100.0) / Math.Max(1.0, maxHealth - 100.0);
            return Math.Max(0, Math.Min(100, (int)Math.Round(normalized * 100.0)));
        }

        private string BuildNpcInventorySummary(int pedHandle, uint modelHash, NpcArchetype archetype, NpcSocioTier socioTier = NpcSocioTier.Mid)
        {
            Dictionary<string, int> pocket = GetOrInitNpcInventory(pedHandle, modelHash, archetype, socioTier);
            if (pocket.Count == 0)
            {
                return string.Empty;
            }

            var pairs = new List<KeyValuePair<string, int>>(pocket.Count);
            ItemDefCatalog catalog = _inventoryService?.Catalog;
            foreach (KeyValuePair<string, int> kv in pocket)
            {
                if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key))
                {
                    continue;
                }

                string label = kv.Key;
                if (catalog != null && catalog.TryGet(kv.Key, out ItemDef def) && !string.IsNullOrWhiteSpace(def.Label))
                {
                    label = def.Label;
                }

                pairs.Add(new KeyValuePair<string, int>(label, kv.Value));
            }

            return NpcAiChatEngine.FormatInventorySummary(pairs, maxEntries: 8);
        }

        private string DetectRecentWorldIncident(Ped player, int wantedLevel)
        {
            try
            {
                if (player != null && player.Exists() && player.IsShooting)
                {
                    return "Pemain baru saja menembak senjata";
                }

                if (_npcRegistry != null)
                {
                    int panickedCount = 0;
                    foreach (KeyValuePair<int, NpcTrackedState> entry in _npcRegistry.States)
                    {
                        NpcTrackedState st = entry.Value;
                        if (st == null || st.IsPlayerCompanion)
                        {
                            continue;
                        }

                        if (st.CurrentState == NpcBehaviorState.Fleeing || st.CurrentState == NpcBehaviorState.Combat)
                        {
                            panickedCount++;
                            if (panickedCount >= 2)
                            {
                                return "Orang-orang sekitar sedang panik karena keributan/tembakan";
                            }
                        }
                    }
                }

                if (wantedLevel > 0)
                {
                    return "Sirene polisi terdengar mencari pelaku";
                }
            }
            catch
            {
                // Best-effort incident detection
            }

            return string.Empty;
        }

        private static int ComputeJoaatHash(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return 0;
            }

            uint hash = 0u;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= 'A' && c <= 'Z')
                {
                    c = (char)(c + ('a' - 'A'));
                }
                hash += c;
                hash += hash << 10;
                hash ^= hash >> 6;
            }
            hash += hash << 3;
            hash ^= hash >> 11;
            hash += hash << 15;
            return unchecked((int)hash);
        }

        private static readonly HashSet<int> SecurityModelHashes = new HashSet<int>
        {
            ComputeJoaatHash("s_m_m_security_01"),
            ComputeJoaatHash("s_m_m_highsec_01"),
            ComputeJoaatHash("s_m_m_highsec_02"),
            ComputeJoaatHash("s_m_m_armoured_01"),
            ComputeJoaatHash("s_m_m_armoured_02"),
            ComputeJoaatHash("s_m_y_doorman_01"),
            ComputeJoaatHash("s_m_m_bouncer_01"),
            ComputeJoaatHash("s_m_m_chemsec_01"),
            ComputeJoaatHash("s_m_m_prisguard_01"),
            ComputeJoaatHash("s_m_m_fibsec_01"),
            ComputeJoaatHash("s_m_m_ciasec_01"),
            ComputeJoaatHash("s_m_y_blackops_01"),
            ComputeJoaatHash("s_m_y_blackops_02"),
            ComputeJoaatHash("s_m_y_blackops_03"),
            ComputeJoaatHash("mp_m_securoguard_01")
        };

        private static readonly HashSet<int> SecurityRelGroupHashes = new HashSet<int>
        {
            ComputeJoaatHash("SECURITY_GUARD"),
            ComputeJoaatHash("PRIVATE_SECURITY"),
            ComputeJoaatHash("ARMY")
        };

        private static bool IsSecurityPed(Ped ped)
        {
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            try
            {
                if (SecurityModelHashes.Contains(ped.Model.Hash))
                {
                    return true;
                }

                int relHash = ped.RelationshipGroup.Hash;
                return SecurityRelGroupHashes.Contains(relHash);
            }
            catch
            {
                return false;
            }
        }

        private NpcArchetype ResolveArchetype(Ped ped)
        {
            if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ped.Handle, out NpcTrackedState tracked))
            {
                if (tracked.IsCop)
                {
                    return NpcArchetype.Police;
                }

                if (tracked.IsGangOrSecurity)
                {
                    int pedType = EvoVNatives.GetPedType(ped.Handle);
                    return (pedType == 6 || pedType == 27 || pedType == 26 || IsSecurityPed(ped))
                        ? NpcArchetype.Security
                        : NpcArchetype.GangMember;
                }
            }

            if (IsSecurityPed(ped))
            {
                return NpcArchetype.Security;
            }

            int rawPedType = EvoVNatives.GetPedType(ped.Handle);
            if (rawPedType == 6 || rawPedType == 27)
            {
                return NpcArchetype.Police;
            }

            if (rawPedType == 20 || rawPedType == 21)
            {
                return NpcArchetype.Worker;
            }

            uint modelHash = unchecked((uint)ped.Model.Hash);
            return NpcPedProfileCatalog.ResolveArchetypeFallback(modelHash, NpcArchetype.Civilian);
        }

        private static Vehicle FindPlayerVehicle(Ped player)
        {
            if (player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.Exists())
            {
                return player.CurrentVehicle;
            }

            Vehicle last = player.LastVehicle;
            if (last != null && last.Exists() && Vector3.Distance(player.Position, last.Position) <= CompanionVehicleSearchRadiusMeters)
            {
                return last;
            }

            return null;
        }

        private static VehicleSeat FindFreePassengerSeat(Vehicle veh)
        {
            VehicleSeat[] seats =
            {
                VehicleSeat.Passenger,
                VehicleSeat.LeftRear,
                VehicleSeat.RightRear
            };

            for (int i = 0; i < seats.Length; i++)
            {
                if (veh.IsSeatFree(seats[i]))
                {
                    return seats[i];
                }
            }

            return VehicleSeat.None;
        }

    }
}
