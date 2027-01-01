using System;
using System.Collections.Generic;
using EvoV.Diagnostics;
using EvoV.Persistence;
using EvoV.Shops;

namespace EvoV.Gangs
{
    /// <summary>
    /// Pure C# domain service for EvoV gang membership, turf zone ownership, upgrades, and passive economy.
    /// </summary>
    public sealed class GangService
    {
        public const int MinStrengthLevel = 1;
        public const int MaxStrengthLevel = 5;
        public const int UpkeepPerOwnedZone = 180;
        public const int BackupCostPerMember = 450;
        public const double HqIncomeMultiplier = 2.0;
        public const int HqCaptureBonusCash = 4000;
        public const int RegularCaptureBonusCash = 1500;
        public const long DefaultWarCooldownSeconds = 1800; // 30 minutes
        public const float LaunderedBankPayoutRate = 0.65f;
        public const long DefaultIncomeCycleSeconds = 2880; // 48 real minutes = 1 GTA in-game day
        public const int MaxGangHeat = 100;
        public const long HeatDecayIntervalSeconds = 600; // -5 heat every 10 real minutes
        public const int HeatDecayPerInterval = 5;
        public const double OwnedTurfShopRevenueMultiplier = 1.08;
        public const double OwnedTurfShopThiefRiskMultiplier = 0.50;
        public const double OwnedTurfShopThiefLossMultiplier = 0.50;
        public const double RivalTurfShopRevenueMultiplier = 0.85;
        public const double RivalTurfShopThiefRiskMultiplier = 1.35;
        public const double RivalTurfShopThiefLossMultiplier = 1.20;

        private static readonly int[] UpgradeCosts = { 0, 2500, 5000, 8500, 13000 };

        private readonly GangStore _store;
        private readonly EvoVLogger _logger;
        private readonly List<GangDefinition> _factions;
        private readonly Dictionary<string, TurfZoneState> _zoneMap = new Dictionary<string, TurfZoneState>(StringComparer.OrdinalIgnoreCase);

        private GangSaveData _data = new GangSaveData();
        private string _activeProfileId = string.Empty;

        public GangService(GangStore store, string storageRoot = null, EvoVLogger logger = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _logger = logger;
            _factions = GangCatalog.LoadFactions(storageRoot, logger);
            EnsureZoneDefaults();
        }

        public bool IsDirty { get; private set; }
        public string ActiveProfileId => _activeProfileId;
        public string PlayerGangId => _data.PlayerGangId ?? string.Empty;
        public bool HasGang => !string.IsNullOrWhiteSpace(_data.PlayerGangId);
        public GangIncomeMode IncomeMode => _data.IncomeMode;
        public int PendingDirtyCash => Math.Max(0, _data.PendingDirtyCash);
        public int TotalWarsWon => _data.TotalWarsWon;
        public int TotalWarsLost => _data.TotalWarsLost;
        public int GangHeat => Math.Max(0, Math.Min(MaxGangHeat, _data.GangHeat));
        public long LastRivalRaidUnix => _data.LastRivalRaidUnix;

        public void Load(string profileId)
        {
            _activeProfileId = profileId ?? string.Empty;
            _data = string.IsNullOrWhiteSpace(_activeProfileId)
                ? new GangSaveData()
                : _store.Load(_activeProfileId);

            if (_data == null)
            {
                _data = new GangSaveData();
            }

            if (_data.PendingDirtyCash < 0)
            {
                _data.PendingDirtyCash = 0;
            }

            EnsureZoneDefaults();
            IsDirty = false;
        }

        public void Save()
        {
            if (string.IsNullOrWhiteSpace(_activeProfileId))
            {
                return;
            }

            _data.Zones = new List<TurfZoneState>(_zoneMap.Values);
            _store.Save(_activeProfileId, _data);
            IsDirty = false;
        }

        public void SaveIfDirty()
        {
            if (IsDirty)
            {
                Save();
            }
        }

        public void Reset()
        {
            _activeProfileId = string.Empty;
            _data = new GangSaveData();
            EnsureZoneDefaults();
            IsDirty = false;
        }

        public IReadOnlyList<GangDefinition> GetBuiltinFactions() => _factions;

        public GangDefinition GetFaction(string factionId)
        {
            if (string.IsNullOrWhiteSpace(factionId))
            {
                return null;
            }

            if (_data.CustomGang != null &&
                string.Equals(_data.CustomGang.Id, factionId, StringComparison.OrdinalIgnoreCase))
            {
                return _data.CustomGang;
            }

            for (int i = 0; i < _factions.Count; i++)
            {
                if (string.Equals(_factions[i].Id, factionId, StringComparison.OrdinalIgnoreCase))
                {
                    return _factions[i];
                }
            }

            return null;
        }

        public GangDefinition GetPlayerGang() => GetFaction(PlayerGangId);

        public IReadOnlyList<TurfZoneDefinition> GetAllZoneDefinitions() => GangCatalog.GetDefaultZones();

        public TurfZoneState GetZoneState(string zoneId)
        {
            if (string.IsNullOrWhiteSpace(zoneId))
            {
                return null;
            }

            return _zoneMap.TryGetValue(zoneId, out TurfZoneState state) ? state : null;
        }

        public List<TurfZoneState> GetOwnedZones(string gangId)
        {
            var owned = new List<TurfZoneState>();
            if (string.IsNullOrWhiteSpace(gangId))
            {
                return owned;
            }

            IReadOnlyList<TurfZoneDefinition> defs = GangCatalog.GetDefaultZones();
            for (int i = 0; i < defs.Count; i++)
            {
                if (_zoneMap.TryGetValue(defs[i].ZoneId, out TurfZoneState state) &&
                    string.Equals(state.OwnerGangId, gangId, StringComparison.OrdinalIgnoreCase))
                {
                    owned.Add(state);
                }
            }

            return owned;
        }

        public int GetZoneBlipColor(string zoneId)
        {
            TurfZoneState state = GetZoneState(zoneId);
            if (state == null || string.IsNullOrWhiteSpace(state.OwnerGangId))
            {
                return GangCatalog.NeutralBlipColor;
            }

            GangDefinition owner = GetFaction(state.OwnerGangId);
            return owner != null ? owner.BlipColor : GangCatalog.NeutralBlipColor;
        }

        public GangOperationResult JoinFaction(string factionId)
        {
            if (string.IsNullOrWhiteSpace(factionId))
            {
                return new GangOperationResult(false, "ID faksi tidak valid.");
            }

            GangDefinition target = null;
            for (int i = 0; i < _factions.Count; i++)
            {
                if (string.Equals(_factions[i].Id, factionId, StringComparison.OrdinalIgnoreCase))
                {
                    target = _factions[i];
                    break;
                }
            }

            if (target == null)
            {
                return new GangOperationResult(false, $"Faksi '{factionId}' tidak ditemukan.");
            }

            _data.PlayerGangId = target.Id;
            IsDirty = true;
            _logger?.Info("GangService", $"Player joined faction '{target.Name}' ({target.Id}).");
            return new GangOperationResult(true, $"Bergabung dengan {target.Name}.");
        }

        public GangOperationResult CreateCustomGang(
            string name,
            int blipColor = 5,
            GangAiFocus focus = GangAiFocus.Balanced,
            IEnumerable<string> pedModels = null,
            IEnumerable<string> vehicleModels = null)
        {
            string trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length < 3 || trimmed.Length > 32)
            {
                return new GangOperationResult(false, "Nama gang harus 3–32 karakter.");
            }

            var peds = pedModels != null ? new List<string>(pedModels) : new List<string>();
            if (peds.Count == 0)
            {
                peds.AddRange(new[] { "g_m_y_famca_01", "g_m_y_korean_01", "g_m_m_armgoon_01" });
            }

            var vehicles = vehicleModels != null ? new List<string>(vehicleModels) : new List<string>();
            if (vehicles.Count == 0)
            {
                vehicles.AddRange(new[] { "sultan", "kuruma", "granger" });
            }

            _data.CustomGang = new GangDefinition
            {
                Id = GangCatalog.CustomPlayerGangId,
                Name = trimmed,
                IsCustom = true,
                BlipColor = blipColor,
                RelGroupName = "EVOV_PLAYER_GANG",
                AiFocus = focus,
                PedModels = peds,
                VehicleModels = vehicles,
                WeaponTiers = new List<string> { "WEAPON_PISTOL", "WEAPON_SMG", "WEAPON_CARBINERIFLE" }
            };
            _data.PlayerGangId = GangCatalog.CustomPlayerGangId;
            IsDirty = true;

            _logger?.Info("GangService", $"Player created custom gang '{trimmed}'.");
            return new GangOperationResult(true, $"Gang '{trimmed}' berhasil dibentuk.");
        }

        public GangOperationResult LeaveGang()
        {
            if (!HasGang)
            {
                return new GangOperationResult(false, "Kamu belum tergabung dalam gang.");
            }

            string previous = GetPlayerGang()?.Name ?? PlayerGangId;
            _data.PlayerGangId = string.Empty;
            IsDirty = true;
            return new GangOperationResult(true, $"Keluar dari {previous}.");
        }

        public GangOperationResult SetZoneOwner(string zoneId, string newOwnerGangId, int? strengthLevel = null)
        {
            TurfZoneState state = GetZoneState(zoneId);
            if (state == null)
            {
                return new GangOperationResult(false, $"Zona '{zoneId}' tidak ditemukan.");
            }

            state.OwnerGangId = (newOwnerGangId ?? string.Empty).Trim();
            if (strengthLevel.HasValue)
            {
                state.StrengthLevel = ClampStrength(strengthLevel.Value);
            }
            else if (string.IsNullOrEmpty(state.OwnerGangId))
            {
                state.StrengthLevel = MinStrengthLevel;
            }

            IsDirty = true;
            return new GangOperationResult(true, $"Kepemilikan zona {zoneId} diperbarui.");
        }

        public int GetUpgradeCost(string zoneId)
        {
            TurfZoneState state = GetZoneState(zoneId);
            if (state == null || state.StrengthLevel >= MaxStrengthLevel)
            {
                return 0;
            }

            int idx = ClampStrength(state.StrengthLevel);
            return idx < UpgradeCosts.Length ? UpgradeCosts[idx] : UpgradeCosts[UpgradeCosts.Length - 1];
        }

        public GangOperationResult TryUpgradeZone(string zoneId, Func<int, string, bool> trySpendFunds)
        {
            if (!HasGang)
            {
                return new GangOperationResult(false, "Bergabung atau buat gang terlebih dahulu.");
            }

            TurfZoneState state = GetZoneState(zoneId);
            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            if (state == null || def == null)
            {
                return new GangOperationResult(false, "Zona tidak ditemukan.");
            }

            if (!string.Equals(state.OwnerGangId, PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return new GangOperationResult(false, $"{def.DisplayName} bukan milik gang kamu.");
            }

            if (state.StrengthLevel >= MaxStrengthLevel)
            {
                return new GangOperationResult(false, $"{def.DisplayName} sudah mencapai level maksimum (Lv.{MaxStrengthLevel}).");
            }

            int cost = GetUpgradeCost(zoneId);
            if (trySpendFunds != null && !trySpendFunds(cost, $"Upgrade Turf: {def.DisplayName}"))
            {
                return new GangOperationResult(false, $"Saldo tidak cukup (butuh ${cost:N0}).");
            }

            state.StrengthLevel = ClampStrength(state.StrengthLevel + 1);
            IsDirty = true;
            return new GangOperationResult(true, $"{def.DisplayName} naik ke Lv.{state.StrengthLevel}.", cost);
        }

        public void SetIncomeMode(GangIncomeMode mode)
        {
            if (_data.IncomeMode != mode)
            {
                _data.IncomeMode = mode;
                IsDirty = true;
            }
        }

        public GangIncomeCycleResult ComputeSingleCycleEconomics(string gangId, float heatPenalty = 1.0f)
        {
            if (string.IsNullOrWhiteSpace(gangId))
            {
                return default;
            }

            float clampedHeat = heatPenalty < 0.65f ? 0.65f : (heatPenalty > 1.0f ? 1.0f : heatPenalty);
            List<TurfZoneState> owned = GetOwnedZones(gangId);
            if (owned.Count == 0)
            {
                return default;
            }

            double gross = 0.0;
            for (int i = 0; i < owned.Count; i++)
            {
                TurfZoneState st = owned[i];
                TurfZoneDefinition def = GangCatalog.FindZoneById(st.ZoneId);
                if (def == null)
                {
                    continue;
                }

                int level = ClampStrength(st.StrengthLevel);
                double levelMultiplier = 1.0 + 0.25 * (level - 1);
                double hqMultiplier = def.IsHoodHq ? HqIncomeMultiplier : 1.0;
                gross += def.BaseIncomePerCycle * levelMultiplier * hqMultiplier * clampedHeat;
            }

            int grossRounded = (int)Math.Round(gross);
            int upkeep = owned.Count * UpkeepPerOwnedZone;
            int net = Math.Max(0, grossRounded - upkeep);
            int bankCredit = _data.IncomeMode == GangIncomeMode.LaunderedBank
                ? (int)Math.Round(net * LaunderedBankPayoutRate)
                : 0;
            int dirtyCash = _data.IncomeMode == GangIncomeMode.DirtyCash ? net : 0;

            return new GangIncomeCycleResult(owned.Count, grossRounded, upkeep, net, bankCredit, dirtyCash, 1);
        }

        public GangIncomeCycleResult TryProcessIncomeCycle(
            long nowUnix,
            float heatPenalty,
            Func<int, string, bool> tryCreditBank,
            long cycleDurationSeconds = DefaultIncomeCycleSeconds)
        {
            if (!HasGang || cycleDurationSeconds <= 0)
            {
                return default;
            }

            if (_data.LastIncomeCycleUnix <= 0)
            {
                _data.LastIncomeCycleUnix = nowUnix;
                IsDirty = true;
                return default;
            }

            long elapsed = nowUnix - _data.LastIncomeCycleUnix;
            if (elapsed < cycleDurationSeconds)
            {
                return default;
            }

            int cycles = (int)Math.Min(14, elapsed / cycleDurationSeconds);
            GangIncomeCycleResult perCycle = ComputeSingleCycleEconomics(PlayerGangId, heatPenalty);
            _data.LastIncomeCycleUnix += cycles * cycleDurationSeconds;

            if (perCycle.ZonesCount == 0 || perCycle.NetIncome <= 0)
            {
                IsDirty = true;
                return new GangIncomeCycleResult(perCycle.ZonesCount, 0, 0, 0, 0, 0, cycles);
            }

            int totalGross = perCycle.GrossIncome * cycles;
            int totalUpkeep = perCycle.UpkeepCost * cycles;
            int totalNet = perCycle.NetIncome * cycles;
            int totalBank = perCycle.BankCredit * cycles;
            int totalDirty = perCycle.DirtyCashAdded * cycles;

            if (totalBank > 0 && tryCreditBank != null)
            {
                string gangName = GetPlayerGang()?.Name ?? "Gang";
                if (!tryCreditBank(totalBank, $"Setoran Turf ({gangName})"))
                {
                    totalBank = 0;
                }
            }

            if (totalDirty > 0)
            {
                _data.PendingDirtyCash += totalDirty;
            }

            IsDirty = true;
            return new GangIncomeCycleResult(
                perCycle.ZonesCount,
                totalGross,
                totalUpkeep,
                totalNet,
                totalBank,
                totalDirty,
                cycles);
        }

        public int CollectPendingDirtyCash()
        {
            int amount = Math.Max(0, _data.PendingDirtyCash);
            if (amount > 0)
            {
                _data.PendingDirtyCash = 0;
                IsDirty = true;
            }

            return amount;
        }

        public int GetBackupCost(int squadSize)
        {
            int clamped = squadSize < 1 ? 1 : (squadSize > 4 ? 4 : squadSize);
            return clamped * BackupCostPerMember;
        }

        public bool IsZoneOnWarCooldown(string zoneId, long nowUnix)
        {
            TurfZoneState state = GetZoneState(zoneId);
            return state != null && state.UnderAttackCooldownUntilUnix > nowUnix;
        }

        public int GetCaptureBonus(string zoneId)
        {
            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            return def != null && def.IsHoodHq ? HqCaptureBonusCash : RegularCaptureBonusCash;
        }

        public GangAttackEligibility EvaluateAttackEligibility(string zoneId, string attackerGangId)
        {
            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            TurfZoneState state = GetZoneState(zoneId);
            if (def == null || state == null)
            {
                return new GangAttackEligibility(false, "Zona tidak ditemukan.");
            }

            if (string.IsNullOrWhiteSpace(attackerGangId))
            {
                return new GangAttackEligibility(false, "Gabung atau buat gang terlebih dahulu.");
            }

            if (string.Equals(state.OwnerGangId, attackerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return new GangAttackEligibility(false, $"{def.DisplayName} sudah dikuasai gang kamu.");
            }

            if (string.IsNullOrWhiteSpace(state.OwnerGangId))
            {
                return new GangAttackEligibility(true, $"Wilayah netral {def.DisplayName} siap diklaim.");
            }

            string ownerName = GetFaction(state.OwnerGangId)?.Name ?? state.OwnerGangId;
            return def.IsHoodHq
                ? new GangAttackEligibility(true, $"Hood {def.DisplayName} ({ownerName}) siap diserang.")
                : new GangAttackEligibility(true, $"Wilayah {def.DisplayName} ({ownerName}) siap direbut.");
        }

        public GangOperationResult RecordWarResult(
            string zoneId,
            string attackerGangId,
            string defenderGangId,
            GangWarOutcome outcome,
            bool isPlayerDefending,
            long nowUnix,
            long cooldownSeconds = DefaultWarCooldownSeconds)
        {
            TurfZoneState state = GetZoneState(zoneId);
            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            if (state == null || def == null)
            {
                return new GangOperationResult(false, "Zona tidak ditemukan.");
            }

            if (outcome == GangWarOutcome.Aborted || outcome == GangWarOutcome.None)
            {
                return new GangOperationResult(false, $"Perang di {def.DisplayName} dibatalkan.");
            }

            state.UnderAttackCooldownUntilUnix = nowUnix + Math.Max(0, cooldownSeconds);

            if (outcome == GangWarOutcome.Victory)
            {
                _data.TotalWarsWon++;
                if (!isPlayerDefending)
                {
                    state.OwnerGangId = attackerGangId ?? string.Empty;
                    state.StrengthLevel = MinStrengthLevel;
                    IsDirty = true;
                    return new GangOperationResult(true, $"{def.DisplayName} berhasil direbut!");
                }

                IsDirty = true;
                return new GangOperationResult(true, $"{def.DisplayName} berhasil dipertahankan!");
            }

            // Defeat (player died or left zone)
            _data.TotalWarsLost++;
            if (isPlayerDefending)
            {
                state.OwnerGangId = attackerGangId ?? string.Empty;
                state.StrengthLevel = MinStrengthLevel;
                IsDirty = true;
                return new GangOperationResult(false, $"{def.DisplayName} jatuh ke tangan lawan.");
            }

            // Attack failed; defender keeps zone
            state.OwnerGangId = defenderGangId ?? state.OwnerGangId;
            IsDirty = true;
            return new GangOperationResult(false, $"Serangan ke {def.DisplayName} gagal.");
        }

        public int GetHitLootBonus(int zoneStrengthLevel)
        {
            int level = Math.Max(MinStrengthLevel, Math.Min(MaxStrengthLevel, zoneStrengthLevel));
            return 750 + (level * 250);
        }

        /// <summary>
        /// Resolves a 1-wave Hit skirmish on a rival zone: weakens strength level by 1 (min Lv.1)
        /// without transferring ownership and without locking out an immediate follow-up Takeover.
        /// </summary>
        public GangOperationResult RecordHitResult(
            string zoneId,
            string attackerGangId,
            string defenderGangId,
            GangWarOutcome outcome)
        {
            TurfZoneState state = GetZoneState(zoneId);
            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            if (state == null || def == null)
            {
                return new GangOperationResult(false, "Zona tidak ditemukan.");
            }

            if (outcome == GangWarOutcome.Aborted || outcome == GangWarOutcome.None)
            {
                return new GangOperationResult(false, $"Hit di {def.DisplayName} dibatalkan.");
            }

            if (outcome == GangWarOutcome.Victory)
            {
                if (state.StrengthLevel > MinStrengthLevel)
                {
                    state.StrengthLevel--;
                    IsDirty = true;
                    return new GangOperationResult(
                        true,
                        $"Hit di {def.DisplayName} sukses! Level rival turun ke Lv.{state.StrengthLevel}.");
                }

                IsDirty = true;
                return new GangOperationResult(
                    true,
                    $"Hit di {def.DisplayName} sukses! Pertahanan rival lemah (Lv.1) — siap di-Takeover.");
            }

            return new GangOperationResult(false, $"Hit di {def.DisplayName} gagal.");
        }

        public int AddGangHeat(int delta)
        {
            int next = Math.Max(0, Math.Min(MaxGangHeat, _data.GangHeat + delta));
            if (next != _data.GangHeat)
            {
                _data.GangHeat = next;
                IsDirty = true;
            }

            return _data.GangHeat;
        }

        public int DecayGangHeat(long nowUnix)
        {
            if (_data.GangHeat <= 0)
            {
                _data.LastHeatDecayUnix = nowUnix;
                return 0;
            }

            if (_data.LastHeatDecayUnix <= 0)
            {
                _data.LastHeatDecayUnix = nowUnix;
                IsDirty = true;
                return 0;
            }

            long elapsed = nowUnix - _data.LastHeatDecayUnix;
            if (elapsed < HeatDecayIntervalSeconds)
            {
                return 0;
            }

            int steps = (int)Math.Min(20, elapsed / HeatDecayIntervalSeconds);
            int reduced = Math.Min(_data.GangHeat, steps * HeatDecayPerInterval);
            _data.GangHeat -= reduced;
            _data.LastHeatDecayUnix += steps * HeatDecayIntervalSeconds;
            IsDirty = true;
            return reduced;
        }

        public void RecordRivalRaidTriggered(long nowUnix)
        {
            _data.LastRivalRaidUnix = nowUnix;
            IsDirty = true;
        }

        /// <summary>
        /// Computes turf income multiplier from combined GangHeat (0..100) and police ZoneHeat (0..4):
        /// 1.00 (safe) down to 0.65 (high heat).
        /// </summary>
        public float GetIncomeHeatPenalty(int externalPoliceZoneHeat = 0)
        {
            float gangRatio = GangHeat / (float)MaxGangHeat; // 0..1
            float policeRatio = Math.Max(0, Math.Min(4, externalPoliceZoneHeat)) / 4.0f; // 0..1
            float combined = Math.Max(0f, Math.Min(1f, (gangRatio * 0.7f) + (policeRatio * 0.3f)));
            return 1.0f - (0.35f * combined);
        }

        /// <summary>
        /// Returns police wanted-level sensitivity multiplier (SET_WANTED_LEVEL_MULTIPLIER)
        /// for the given zone: 1.0f outside player-owned turf, scaling down from 0.80f (Lv.1)
        /// to 0.25f (Lv.5) inside player-owned turf without capping max wanted stars.
        /// </summary>
        public float GetPoliceWantedMultiplierForZone(string zoneId)
        {
            if (!HasGang || string.IsNullOrWhiteSpace(zoneId))
            {
                return 1.0f;
            }

            TurfZoneState state = GetZoneState(zoneId);
            if (state == null || !string.Equals(state.OwnerGangId, PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return 1.0f;
            }

            int level = Math.Max(MinStrengthLevel, Math.Min(MaxStrengthLevel, state.StrengthLevel));
            switch (level)
            {
                case 1: return 0.80f;
                case 2: return 0.65f;
                case 3: return 0.50f;
                case 4: return 0.35f;
                default: return 0.25f;
            }
        }

        /// <summary>
        /// Evaluates how gang turf ownership impacts a 24/7 convenience store business.
        /// Checks physical store coordinates against TurfAreaBounds first, falling back to LinkedShopIds.
        /// Stores in player-owned turf get +8% revenue and -50% thief risk/loss;
        /// stores in rival turf suffer -15% extortion cut and +35% thief risk.
        /// </summary>
        public GangShopTurfImpact EvaluateShopTurfImpact(string storeId)
        {
            if (string.IsNullOrWhiteSpace(storeId))
            {
                return GangShopTurfImpact.Neutral();
            }

            ShopLocation shopLoc = FindShopLocationById(storeId);
            if (shopLoc != null)
            {
                return EvaluateShopTurfImpact(storeId, shopLoc.CounterX, shopLoc.CounterY);
            }

            return EvaluateShopTurfImpactForZone(GangCatalog.FindZoneForShop(storeId));
        }

        /// <summary>
        /// Evaluates turf impact for a store using explicit world coordinates first,
        /// falling back to manual LinkedShopIds mapping when outside rectangular bounds.
        /// </summary>
        public GangShopTurfImpact EvaluateShopTurfImpact(string storeId, float shopX, float shopY)
        {
            TurfZoneDefinition zone = GangCatalog.FindZoneContaining(shopX, shopY)
                ?? GangCatalog.FindZoneForShop(storeId);
            return EvaluateShopTurfImpactForZone(zone);
        }

        private static ShopLocation FindShopLocationById(string storeId)
        {
            var locations = ShopCatalog.DefaultLocations;
            for (int i = 0; i < locations.Count; i++)
            {
                if (string.Equals(locations[i].Id, storeId, StringComparison.OrdinalIgnoreCase))
                {
                    return locations[i];
                }
            }

            return null;
        }

        private GangShopTurfImpact EvaluateShopTurfImpactForZone(TurfZoneDefinition zone)
        {
            if (zone == null)
            {
                return GangShopTurfImpact.Neutral();
            }

            TurfZoneState state = GetZoneState(zone.ZoneId);
            if (state == null || string.IsNullOrWhiteSpace(state.OwnerGangId))
            {
                return GangShopTurfImpact.Neutral(zone.ZoneId, zone.DisplayName);
            }

            string ownerName = GetFaction(state.OwnerGangId)?.Name ?? state.OwnerGangId;
            if (HasGang && string.Equals(state.OwnerGangId, PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return new GangShopTurfImpact(
                    GangShopTurfStatus.ProtectedByPlayerGang,
                    zone.ZoneId,
                    zone.DisplayName,
                    state.OwnerGangId,
                    ownerName,
                    OwnedTurfShopRevenueMultiplier,
                    OwnedTurfShopThiefRiskMultiplier,
                    OwnedTurfShopThiefLossMultiplier);
            }

            return new GangShopTurfImpact(
                GangShopTurfStatus.ExtortedByRivalGang,
                zone.ZoneId,
                zone.DisplayName,
                state.OwnerGangId,
                ownerName,
                RivalTurfShopRevenueMultiplier,
                RivalTurfShopThiefRiskMultiplier,
                RivalTurfShopThiefLossMultiplier);
        }

        public GangDiplomacyRecord GetDiplomacyRecord(string rivalGangId)
        {
            if (!HasGang || string.IsNullOrWhiteSpace(rivalGangId) ||
                string.Equals(rivalGangId, PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (_data.Diplomacy == null)
            {
                _data.Diplomacy = new List<GangDiplomacyRecord>();
            }

            for (int i = 0; i < _data.Diplomacy.Count; i++)
            {
                GangDiplomacyRecord rec = _data.Diplomacy[i];
                if (rec == null)
                {
                    continue;
                }

                bool directMatch = string.Equals(rec.FactionA, PlayerGangId, StringComparison.OrdinalIgnoreCase) &&
                                   string.Equals(rec.FactionB, rivalGangId, StringComparison.OrdinalIgnoreCase);
                bool reverseMatch = string.Equals(rec.FactionA, rivalGangId, StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(rec.FactionB, PlayerGangId, StringComparison.OrdinalIgnoreCase);
                if (directMatch || reverseMatch)
                {
                    return rec;
                }
            }

            var created = new GangDiplomacyRecord
            {
                FactionA = PlayerGangId,
                FactionB = rivalGangId,
                Standing = 0,
                Status = GangDiplomacyStatus.Neutral,
                TruceExpiresAtUnix = 0,
                LastEventSummary = string.Empty
            };
            _data.Diplomacy.Add(created);
            return created;
        }

        public bool IsTruceActive(string rivalGangId, long nowUnix)
        {
            GangDiplomacyRecord rec = GetDiplomacyRecord(rivalGangId);
            return rec != null && rec.TruceExpiresAtUnix > nowUnix;
        }

        public GangDiplomacyRecord AdjustDiplomacyStanding(
            string rivalGangId,
            int delta,
            long nowUnix,
            string eventSummary = null)
        {
            GangDiplomacyRecord rec = GetDiplomacyRecord(rivalGangId);
            if (rec == null)
            {
                return null;
            }

            rec.Standing = GangDiplomacyEngine.ClampStanding(rec.Standing + delta);
            bool truceActive = rec.TruceExpiresAtUnix > nowUnix;
            if (delta < 0 && rec.Standing < -10)
            {
                rec.TruceExpiresAtUnix = 0;
                truceActive = false;
            }

            rec.Status = GangDiplomacyEngine.ComputeStatus(rec.Standing, truceActive);
            if (!string.IsNullOrWhiteSpace(eventSummary))
            {
                rec.LastEventSummary = eventSummary.Trim();
            }

            IsDirty = true;
            return rec;
        }

        public GangOperationResult TrySignTruce(
            string rivalGangId,
            long nowUnix,
            int tributeCost,
            Func<int, string, bool> trySpendFunds,
            long truceDurationSeconds = GangDiplomacyEngine.DefaultTruceDurationSeconds)
        {
            if (!HasGang)
            {
                return new GangOperationResult(false, "Belum tergabung dalam gang.");
            }

            GangDefinition rival = GetFaction(rivalGangId);
            if (rival == null || string.Equals(rival.Id, PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return new GangOperationResult(false, "Faksi rival tidak valid.");
            }

            int cost = Math.Max(0, tributeCost);
            if (cost > 0 && (trySpendFunds == null || !trySpendFunds(cost, $"Gencatan Senjata ({rival.Name})")))
            {
                return new GangOperationResult(false, $"Dana bank tidak cukup (butuh ${cost:N0}).");
            }

            GangDiplomacyRecord rec = GetDiplomacyRecord(rival.Id);
            rec.Standing = Math.Max(rec.Standing, 20);
            rec.TruceExpiresAtUnix = nowUnix + Math.Max(60, truceDurationSeconds);
            rec.Status = GangDiplomacyStatus.Truce;
            rec.LastEventSummary = $"Gencatan senjata disepakati (${cost:N0}).";
            IsDirty = true;

            return new GangOperationResult(true, $"Gencatan senjata dengan {rival.Name} aktif.", cost);
        }

        public void ResetGangHeat(long nowUnix)
        {
            _data.GangHeat = 0;
            _data.LastHeatDecayUnix = nowUnix;
            IsDirty = true;
        }

        public void DeleteProfile(string profileId)
        {
            if (!string.IsNullOrWhiteSpace(profileId))
            {
                _store.Delete(profileId);
            }
        }

        private void EnsureZoneDefaults()
        {
            _zoneMap.Clear();

            if (_data.Zones != null)
            {
                for (int i = 0; i < _data.Zones.Count; i++)
                {
                    TurfZoneState existing = _data.Zones[i];
                    if (existing == null || string.IsNullOrWhiteSpace(existing.ZoneId))
                    {
                        continue;
                    }

                    existing.StrengthLevel = ClampStrength(existing.StrengthLevel);
                    existing.OwnerGangId = existing.OwnerGangId ?? string.Empty;
                    _zoneMap[existing.ZoneId] = existing;
                }
            }

            IReadOnlyList<TurfZoneDefinition> defs = GangCatalog.GetDefaultZones();
            for (int i = 0; i < defs.Count; i++)
            {
                TurfZoneDefinition def = defs[i];
                if (!_zoneMap.ContainsKey(def.ZoneId))
                {
                    _zoneMap[def.ZoneId] = new TurfZoneState
                    {
                        ZoneId = def.ZoneId,
                        OwnerGangId = def.DefaultOwnerGangId,
                        StrengthLevel = string.IsNullOrEmpty(def.DefaultOwnerGangId) ? MinStrengthLevel : 2
                    };
                }
            }

            _data.Zones = new List<TurfZoneState>(_zoneMap.Values);
        }

        private static int ClampStrength(int level)
        {
            if (level < MinStrengthLevel) return MinStrengthLevel;
            if (level > MaxStrengthLevel) return MaxStrengthLevel;
            return level;
        }
    }
}
