using System;
using EvoV.Fishing;

namespace EvoV.AI
{
    public enum NpcTradeDirection
    {
        None = 0,
        PlayerBuysFromNpc = 1,
        PlayerSellsToNpc = 2
    }

    public enum NpcTradeStatus
    {
        None = 0,
        Offered = 1,
        Accepted = 2,
        Rejected = 3
    }

    public enum NpcTradePaymentMethod
    {
        Cash = 0,
        BankTransfer = 1,
        DirtyMoney = 2
    }

    public readonly struct NpcTradeProposal
    {
        public NpcTradeProposal(
            NpcTradeStatus status,
            NpcTradeDirection direction,
            string itemDefName,
            string itemLabel,
            int quantity,
            int price)
        {
            Status = status;
            Direction = direction;
            ItemDefName = itemDefName ?? string.Empty;
            ItemLabel = itemLabel ?? string.Empty;
            Quantity = Math.Max(1, quantity);
            Price = Math.Max(0, price);
        }

        public NpcTradeStatus Status { get; }
        public NpcTradeDirection Direction { get; }
        public string ItemDefName { get; }
        public string ItemLabel { get; }
        public int Quantity { get; }
        public int Price { get; }

        public bool HasProposal =>
            Status != NpcTradeStatus.None &&
            Direction != NpcTradeDirection.None &&
            !string.IsNullOrWhiteSpace(ItemDefName);
    }

    public readonly struct NpcTradeBounds
    {
        public NpcTradeBounds(
            int baseUnitPrice,
            int openingPrice,
            int minAcceptablePrice,
            int maxAcceptablePrice,
            int maxPatience,
            bool isIllegalItem,
            bool isRejectedByRole,
            string rejectionReason = "",
            NpcTradePaymentMethod suggestedPaymentMethod = NpcTradePaymentMethod.Cash)
        {
            BaseUnitPrice = Math.Max(1, baseUnitPrice);
            OpeningPrice = Math.Max(1, openingPrice);
            MinAcceptablePrice = Math.Max(1, minAcceptablePrice);
            MaxAcceptablePrice = Math.Max(0, maxAcceptablePrice);
            MaxPatience = Math.Max(1, maxPatience);
            IsIllegalItem = isIllegalItem;
            IsRejectedByRole = isRejectedByRole;
            RejectionReason = rejectionReason ?? string.Empty;
            SuggestedPaymentMethod = suggestedPaymentMethod;
        }

        public int BaseUnitPrice { get; }
        public int OpeningPrice { get; }
        public int MinAcceptablePrice { get; }
        public int MaxAcceptablePrice { get; }
        public int MaxPatience { get; }
        public bool IsIllegalItem { get; }
        public bool IsRejectedByRole { get; }
        public string RejectionReason { get; }
        public NpcTradePaymentMethod SuggestedPaymentMethod { get; }
    }

    public readonly struct NpcTradeChoice
    {
        public NpcTradeChoice(
            NpcTradeDirection direction,
            int playerSlot,
            string itemDefName,
            string itemLabel,
            int availableQty,
            int openingPrice,
            int minAcceptablePrice,
            int maxAcceptablePrice,
            int maxPatience,
            bool isIllegalItem,
            NpcTradePaymentMethod suggestedPaymentMethod = NpcTradePaymentMethod.Cash)
        {
            Direction = direction;
            PlayerSlot = playerSlot;
            ItemDefName = itemDefName ?? string.Empty;
            ItemLabel = itemLabel ?? string.Empty;
            AvailableQty = Math.Max(1, availableQty);
            OpeningPrice = Math.Max(1, openingPrice);
            MinAcceptablePrice = Math.Max(1, minAcceptablePrice);
            MaxAcceptablePrice = Math.Max(0, maxAcceptablePrice);
            MaxPatience = Math.Max(1, maxPatience);
            IsIllegalItem = isIllegalItem;
            SuggestedPaymentMethod = suggestedPaymentMethod;
        }

        public NpcTradeDirection Direction { get; }
        public int PlayerSlot { get; }
        public string ItemDefName { get; }
        public string ItemLabel { get; }
        public int AvailableQty { get; }
        public int OpeningPrice { get; }
        public int MinAcceptablePrice { get; }
        public int MaxAcceptablePrice { get; }
        public int MaxPatience { get; }
        public bool IsIllegalItem { get; }
        public NpcTradePaymentMethod SuggestedPaymentMethod { get; }
    }

    public readonly struct NpcTradeHaggleResult
    {
        public NpcTradeHaggleResult(
            NpcTradeStatus status,
            int counterOrAgreedPrice,
            string replyText,
            int trustDelta,
            NpcMood? updatedMood,
            int patienceRemaining,
            bool shouldCallPolice = false,
            bool shouldAttack = false)
        {
            Status = status;
            CounterOrAgreedPrice = Math.Max(0, counterOrAgreedPrice);
            ReplyText = replyText ?? string.Empty;
            TrustDelta = trustDelta;
            UpdatedMood = updatedMood;
            PatienceRemaining = Math.Max(0, patienceRemaining);
            ShouldCallPolice = shouldCallPolice;
            ShouldAttack = shouldAttack;
        }

        public NpcTradeStatus Status { get; }
        public int CounterOrAgreedPrice { get; }
        public string ReplyText { get; }
        public int TrustDelta { get; }
        public NpcMood? UpdatedMood { get; }
        public int PatienceRemaining { get; }
        public bool ShouldCallPolice { get; }
        public bool ShouldAttack { get; }
    }

    /// <summary>
    /// Deterministic bargaining, street-price bounds, role/trust legality, bank-transfer fallback,
    /// and AI guardrail evaluator for NPC street trading (Phase 1 AI Chat + Phase 2 Quick Haggle Menu).
    /// </summary>
    public static class NpcTradeEvaluator
    {
        public const int MaxTradeQuantity = 50;
        public const int MaxSingleTradePrice = 25000;
        public const int MaxNpcPocketSlots = 10;
        public const float MaxNpcPocketWeightGrams = 12000f;

        public const int WeaponMinTrust = 40;
        public const int AmmoMinTrust = 20;
        public const int ArmorMinTrust = 15;
        public const int SavedContactIllegalMinTrust = 25;

        public const long TradeTrustCooldownMs = 300_000L;
        public const int MaxTradeTrustPerNpc = 8;
        public const long TradeLockoutDurationMs = 180_000L;
        public const int MaxGiftTrustPerNpc = 12;
        public const long GiftTrustCooldownMs = 180_000L;

        public static float ComputeNpcPocketWeightGrams(
            System.Collections.Generic.IDictionary<string, int> pocket,
            Func<string, float> unitWeightGramsResolver)
        {
            if (pocket == null || pocket.Count == 0 || unitWeightGramsResolver == null)
            {
                return 0f;
            }

            float total = 0f;
            foreach (System.Collections.Generic.KeyValuePair<string, int> kv in pocket)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0)
                {
                    continue;
                }

                float w = unitWeightGramsResolver(kv.Key);
                if (w > 0f)
                {
                    total += w * kv.Value;
                }
            }

            return total;
        }

        public static int ComputeMaxNpcPocketAddQty(
            System.Collections.Generic.IDictionary<string, int> pocket,
            string itemDefName,
            float unitWeightGrams,
            Func<string, float> unitWeightGramsResolver,
            int maxDesired)
        {
            if (maxDesired <= 0 || string.IsNullOrWhiteSpace(itemDefName))
            {
                return 0;
            }

            if (pocket != null)
            {
                bool alreadyHasSlot = pocket.TryGetValue(itemDefName, out int existing) && existing > 0;
                if (!alreadyHasSlot && pocket.Count >= MaxNpcPocketSlots)
                {
                    return 0;
                }
            }

            float currentWeight = ComputeNpcPocketWeightGrams(pocket, unitWeightGramsResolver);
            float remainingWeight = Math.Max(0f, MaxNpcPocketWeightGrams - currentWeight);
            if (unitWeightGrams > 0f)
            {
                int byWeight = (int)Math.Floor((remainingWeight + 0.01f) / unitWeightGrams);
                return Math.Max(0, Math.Min(maxDesired, byWeight));
            }

            return maxDesired;
        }

        public static int ComputeGiftTrustGain(int totalGiftValue, int priorGiftTrustEarned, long lastGiftTrustMs, long nowMs)
        {
            if (totalGiftValue <= 0)
            {
                return 0;
            }

            int remainingCap = MaxGiftTrustPerNpc - Math.Max(0, priorGiftTrustEarned);
            if (remainingCap <= 0)
            {
                return 0;
            }

            int rawGain = totalGiftValue < 25 ? 1
                : (totalGiftValue < 100 ? 2
                : (totalGiftValue < 300 ? 4 : 6));

            // Diminishing returns when gifting repeatedly within cooldown window
            if (lastGiftTrustMs > 0 && nowMs >= lastGiftTrustMs && (nowMs - lastGiftTrustMs) < GiftTrustCooldownMs)
            {
                rawGain = Math.Max(0, rawGain / 3);
            }
            else if (priorGiftTrustEarned >= 6)
            {
                rawGain = Math.Max(1, rawGain / 2);
            }

            return Math.Min(rawGain, remainingCap);
        }

        public static bool IsRestrictedWeapon(string itemDefName)
        {
            if (string.IsNullOrWhiteSpace(itemDefName))
            {
                return false;
            }

            return itemDefName.Trim().StartsWith("weapon_", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsRestrictedAmmo(string itemDefName)
        {
            if (string.IsNullOrWhiteSpace(itemDefName))
            {
                return false;
            }

            return itemDefName.Trim().StartsWith("ammo_", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsRestrictedArmor(string itemDefName)
        {
            if (string.IsNullOrWhiteSpace(itemDefName))
            {
                return false;
            }

            string id = itemDefName.Trim().ToLowerInvariant();
            return id == "armor" || id == "heavy_armor";
        }

        public static bool IsIllegalTradeItem(string itemDefName)
        {
            if (string.IsNullOrWhiteSpace(itemDefName))
            {
                return false;
            }

            string id = itemDefName.Trim().ToLowerInvariant();
            if (id == "lockpick" ||
                id == "handcuffs" ||
                id == "dirty_money" ||
                id.StartsWith("weapon_", StringComparison.Ordinal) ||
                id.StartsWith("ammo_", StringComparison.Ordinal) ||
                id.StartsWith("illegal_", StringComparison.Ordinal))
            {
                return true;
            }

            if (TryFindFishSpecies(id, out FishSpeciesDef species))
            {
                return species.IsIllegal;
            }

            return false;
        }

        public static bool IsLegalShopItem(string itemDefName)
        {
            if (string.IsNullOrWhiteSpace(itemDefName))
            {
                return false;
            }

            switch (itemDefName.Trim().ToLowerInvariant())
            {
                case "water":
                case "snack":
                case "coffee":
                case "energy_drink":
                case "burger":
                case "bandage":
                case "painkillers":
                case "medkit":
                case "flashlight":
                case "jerrycan":
                case "repair_kit":
                case "radio":
                case "phone":
                case "rope":
                case "fishing_rod":
                case "fishing_bait":
                    return true;
                default:
                    return false;
            }
        }

        public static int GetBaseItemPrice(string itemDefName)
        {
            if (string.IsNullOrWhiteSpace(itemDefName))
            {
                return 25;
            }

            string id = itemDefName.Trim().ToLowerInvariant();
            switch (id)
            {
                // Synced with 24/7 & Pharmacy catalog prices in ShopModels.cs
                case "water": return 5;
                case "snack": return 8;
                case "coffee": return 10;
                case "energy_drink": return 15;
                case "fishing_bait": return 15;
                case "burger": return 18;
                case "bandage": return 30;
                case "painkillers": return 60;
                case "rope": return 65;
                case "jerrycan": return 75;
                case "flashlight": return 95;
                case "repair_kit": return 150;
                case "medkit": return 180;
                case "radio": return 220;
                case "fishing_rod": return 250;
                case "phone": return 350;

                // Tactical & street-only gear
                case "lockpick": return 150;
                case "handcuffs": return 220;
                case "armor": return 320;
                case "heavy_armor": return 480;

                default:
                    if (TryFindFishSpecies(id, out FishSpeciesDef species) && species.SellPrice > 0)
                    {
                        return species.SellPrice;
                    }

                    if (id.StartsWith("fish_", StringComparison.Ordinal))
                    {
                        return id.Contains("shark") || id.Contains("marlin") || id.Contains("tuna")
                            ? 160
                            : (id.Contains("illegal") ? 210 : 55);
                    }

                    if (id.StartsWith("weapon_", StringComparison.Ordinal))
                    {
                        return GetWeaponTierBasePrice(id);
                    }

                    if (id.StartsWith("ammo_", StringComparison.Ordinal))
                    {
                        return 60;
                    }

                    return 30;
            }
        }

        public static int GetWeaponTierBasePrice(string weaponDefName)
        {
            if (string.IsNullOrWhiteSpace(weaponDefName))
            {
                return 450;
            }

            string id = weaponDefName.Trim().ToLowerInvariant();
            if (id.Contains("knife") || id.Contains("bat") || id.Contains("crowbar") ||
                id.Contains("hammer") || id.Contains("bottle") || id.Contains("dagger") ||
                id.Contains("hatchet") || id.Contains("machete") || id.Contains("switchblade") ||
                id.Contains("nightstick") || id.Contains("knuckle") || id.Contains("golfclub") ||
                id.Contains("wrench") || id.Contains("poolcue") || id.Contains("battleaxe") ||
                id.Contains("flashlight"))
            {
                return 120;
            }

            if (id.Contains("rifle") || id.Contains("carbine") || id.Contains("sniper") ||
                id.Contains("mg") && !id.Contains("smg") || id.Contains("rpg") ||
                id.Contains("grenade") || id.Contains("minigun") || id.Contains("railgun") ||
                id.Contains("musket"))
            {
                return 1500;
            }

            if (id.Contains("smg") || id.Contains("pdw") || id.Contains("shotgun") || id.Contains("sweeper"))
            {
                return 950;
            }

            if (id.Contains("pistol") || id.Contains("revolver") || id.Contains("stungun") ||
                id.Contains("flaregun") || id.Contains("ceramic") || id.Contains("sns"))
            {
                return 450;
            }

            return 450;
        }

        public static int GetNpcTransferLimit(NpcContextSnapshot ctx)
        {
            if (ctx == null || !ctx.NpcHasPhone)
            {
                return 0;
            }

            if (ctx.Archetype == NpcArchetype.Security)
            {
                return 2500;
            }

            if (ctx.Archetype == NpcArchetype.GangMember)
            {
                return 1500;
            }

            if (ctx.Archetype == NpcArchetype.Police)
            {
                return 1000;
            }

            int tierLimit;
            switch (ctx.SocioTier)
            {
                case NpcSocioTier.High:
                    tierLimit = 3500;
                    break;
                case NpcSocioTier.Mid:
                    tierLimit = 1000;
                    break;
                default:
                    tierLimit = 300;
                    break;
            }

            if (ctx.IsSavedContact && ctx.TrustScore >= 30)
            {
                return Math.Max(tierLimit, 2500);
            }

            return tierLimit;
        }

        public static int GetRemainingNpcTransferLimit(NpcContextSnapshot ctx)
        {
            int totalLimit = GetNpcTransferLimit(ctx);
            if (totalLimit <= 0 || ctx == null)
            {
                return 0;
            }

            int spent = Math.Max(0, ctx.NpcTransferSpent);
            return Math.Max(0, totalLimit - spent);
        }

        public static int ComputeTradeTrustGain(int dealPrice, int priorTradeTrustEarned, long lastTrustGainMs, long nowMs)
        {
            if (dealPrice <= 0)
            {
                return 0;
            }

            int remainingCap = MaxTradeTrustPerNpc - Math.Max(0, priorTradeTrustEarned);
            if (remainingCap <= 0)
            {
                return 0;
            }

            if (lastTrustGainMs > 0 && nowMs >= lastTrustGainMs && (nowMs - lastTrustGainMs) < TradeTrustCooldownMs)
            {
                return 0;
            }

            int rawGain = dealPrice < 30 ? 1 : (dealPrice < 150 ? 2 : 4);
            return Math.Min(rawGain, remainingCap);
        }

        public static bool IsTradeLockedOut(long lockoutUntilMs, long nowMs)
        {
            return lockoutUntilMs > 0 && nowMs < lockoutUntilMs;
        }

        public static int ComputeLootableCashAddedToNpc(int cashPaidByPlayer)
        {
            if (cashPaidByPlayer <= 0)
            {
                return 0;
            }

            return Math.Min(20, cashPaidByPlayer / 5);
        }

        public static bool TryResolvePaymentMethod(
            NpcTradeDirection direction,
            int price,
            NpcContextSnapshot ctx,
            out NpcTradePaymentMethod method,
            out string failureReason,
            bool isIllegalItem = false)
        {
            method = NpcTradePaymentMethod.Cash;
            failureReason = string.Empty;

            int safePrice = Math.Max(1, price);
            if (ctx == null)
            {
                if (direction == NpcTradeDirection.PlayerSellsToNpc && isIllegalItem)
                {
                    method = NpcTradePaymentMethod.DirtyMoney;
                }
                return true;
            }

            if (direction == NpcTradeDirection.PlayerSellsToNpc)
            {
                if (isIllegalItem)
                {
                    if (ctx.NpcPocketCash >= safePrice)
                    {
                        method = NpcTradePaymentMethod.DirtyMoney;
                        return true;
                    }

                    failureReason = $"Uang tunai NPC kurang (tersedia ${ctx.NpcPocketCash}) — barang ilegal hanya bisa dibayar tunai uang kotor.";
                    return false;
                }

                if (ctx.NpcPocketCash >= safePrice)
                {
                    method = NpcTradePaymentMethod.Cash;
                    return true;
                }

                int remainingTransfer = GetRemainingNpcTransferLimit(ctx);
                if (ctx.NpcHasPhone && ctx.PlayerHasPhone && safePrice <= remainingTransfer)
                {
                    method = NpcTradePaymentMethod.BankTransfer;
                    return true;
                }

                if (!ctx.NpcHasPhone)
                {
                    failureReason = "Uang saku NPC kurang dan dia tidak bawa HP untuk transfer.";
                }
                else if (!ctx.PlayerHasPhone)
                {
                    failureReason = "Melebihi uang saku NPC — kamu butuh HP di tas untuk terima transfer bank.";
                }
                else if (remainingTransfer <= 0)
                {
                    failureReason = "Batas transfer harian NPC ini sudah habis.";
                }
                else
                {
                    failureReason = $"Harga melebihi sisa batas transfer NPC (sisa maks ${remainingTransfer}).";
                }

                return false;
            }
            else if (direction == NpcTradeDirection.PlayerBuysFromNpc)
            {
                if (ctx.PlayerCash >= safePrice)
                {
                    method = NpcTradePaymentMethod.Cash;
                    return true;
                }

                if (ctx.PlayerHasPhone && ctx.NpcHasPhone && ctx.PlayerBankBalance >= safePrice)
                {
                    method = NpcTradePaymentMethod.BankTransfer;
                    return true;
                }

                if (ctx.PlayerBankBalance >= safePrice && (!ctx.PlayerHasPhone || !ctx.NpcHasPhone))
                {
                    failureReason = !ctx.PlayerHasPhone
                        ? "Uang tunai kurang — kamu butuh HP di tas untuk bayar via transfer bank."
                        : "Uang tunai kurang dan NPC tidak bawa HP untuk terima transfer.";
                }
                else
                {
                    failureReason = $"Uang tunai dan saldo bankmu tidak cukup (butuh ${safePrice}).";
                }

                return false;
            }

            return false;
        }

        public static NpcTradeBounds ComputeTradeBounds(
            NpcTradeDirection direction,
            string itemDefName,
            int quantity,
            NpcContextSnapshot ctx)
        {
            int qty = Math.Max(1, Math.Min(MaxTradeQuantity, quantity));
            int unitBase = GetBaseItemPrice(itemDefName);
            int totalBase = unitBase * qty;
            bool isIllegal = IsIllegalTradeItem(itemDefName);
            bool isWeapon = IsRestrictedWeapon(itemDefName);
            bool isAmmo = IsRestrictedAmmo(itemDefName);
            bool isArmor = IsRestrictedArmor(itemDefName);

            NpcArchetype archetype = ctx?.Archetype ?? NpcArchetype.Civilian;
            NpcPersonalityTrait personality = ctx?.Personality ?? NpcPersonalityTrait.Chill;
            NpcMood mood = ctx?.Mood ?? NpcMood.Neutral;
            int trust = ctx?.TrustScore ?? 0;
            bool isSavedContact = ctx != null && ctx.IsSavedContact;
            int npcCash = ctx != null ? Math.Max(0, ctx.NpcPocketCash) : 100;
            bool canTransfer = ctx != null && ctx.NpcHasPhone && ctx.PlayerHasPhone;

            // 1. Strict role & trust legality checks (apply to both buying & selling)
            if (archetype == NpcArchetype.Police)
            {
                if (isIllegal)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: true,
                        isRejectedByRole: true,
                        rejectionReason: "Petugas LSPD menolak barang ilegal!");
                }

                if (isArmor)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: false,
                        isRejectedByRole: true,
                        rejectionReason: "Perlengkapan taktis tidak diperjualbelikan di jalan.");
                }
            }

            if (isWeapon)
            {
                bool allowedRole = archetype == NpcArchetype.GangMember || isSavedContact;
                if (!allowedRole)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: true,
                        isRejectedByRole: true,
                        rejectionReason: "Warga biasa tidak mau berurusan dengan transaksi senjata!");
                }

                if (trust < WeaponMinTrust)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: true,
                        isRejectedByRole: true,
                        rejectionReason: $"Gue belum kenal lo dekat (butuh Trust {WeaponMinTrust}+). Jangan transaksi senjata sembarangan, lo intel ya?");
                }
            }
            else if (isAmmo)
            {
                bool allowedRole = archetype == NpcArchetype.GangMember || isSavedContact;
                if (!allowedRole)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: true,
                        isRejectedByRole: true,
                        rejectionReason: "Warga biasa menolak transaksi amunisi.");
                }

                if (trust < AmmoMinTrust)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: true,
                        isRejectedByRole: true,
                        rejectionReason: $"Belum cukup percaya buat transaksi amunisi (butuh Trust {AmmoMinTrust}+).");
                }
            }
            else if (isArmor)
            {
                bool allowedRole = archetype == NpcArchetype.GangMember || archetype == NpcArchetype.Security || isSavedContact;
                if (!allowedRole)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: false,
                        isRejectedByRole: true,
                        rejectionReason: "Warga biasa tidak butuh rompi anti peluru.");
                }

                if (trust < ArmorMinTrust)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: false,
                        isRejectedByRole: true,
                        rejectionReason: $"Belum cukup akrab buat transaksi armor (butuh Trust {ArmorMinTrust}+).");
                }
            }
            else if (isIllegal)
            {
                bool allowedRole = archetype == NpcArchetype.GangMember ||
                    personality == NpcPersonalityTrait.Hostile ||
                    (isSavedContact && trust >= SavedContactIllegalMinTrust);
                if (!allowedRole)
                {
                    return new NpcTradeBounds(
                        unitBase,
                        totalBase,
                        totalBase,
                        0,
                        1,
                        isIllegalItem: true,
                        isRejectedByRole: true,
                        rejectionReason: "Warga ini tidak mau berurusan dengan barang ilegal.");
                }
            }

            // 2. Trust, Mood, and Gang illegal multipliers
            double trustFactor = Math.Max(-0.15, Math.Min(0.15, trust / 500.0));
            double moodFactor = 0.0;
            if (mood == NpcMood.Happy || mood == NpcMood.Friendly) moodFactor = 0.06;
            else if (mood == NpcMood.Annoyed) moodFactor = -0.10;
            else if (mood == NpcMood.Hostile) moodFactor = -0.18;

            double gangIllegalBonus = (isIllegal && archetype == NpcArchetype.GangMember) ? 0.18 : 0.0;

            int maxPatience = 3;
            if (personality == NpcPersonalityTrait.Friendly || personality == NpcPersonalityTrait.Chill)
            {
                maxPatience = 4;
            }
            else if (personality == NpcPersonalityTrait.Hostile || mood == NpcMood.Annoyed || mood == NpcMood.Hostile)
            {
                maxPatience = 2;
            }

            if (direction == NpcTradeDirection.PlayerBuysFromNpc)
            {
                // Anti-arbitrage spread: NPC selling price floor is always strictly above any NPC buyback ceiling
                // Legal floor >= 95% of base; Illegal floor >= 106% of base
                double openMult = 1.28 - trustFactor - moodFactor + gangIllegalBonus;
                double floorMult = isIllegal
                    ? Math.Max(1.06, 1.12 - (trustFactor * 0.4) + (gangIllegalBonus * 0.25))
                    : Math.Max(0.95, 1.02 - (trustFactor * 0.4));

                int minAcceptable = Math.Max(2, (int)Math.Ceiling(totalBase * floorMult));
                int opening = Math.Max(minAcceptable, (int)Math.Round(totalBase * Math.Max(1.05, openMult)));

                int maxReasonable = Math.Min(MaxSingleTradePrice, Math.Max(opening + 20, (int)Math.Round(totalBase * 2.0)));
                NpcTradePaymentMethod suggested = (ctx != null && opening > ctx.PlayerCash && canTransfer)
                    ? NpcTradePaymentMethod.BankTransfer
                    : NpcTradePaymentMethod.Cash;

                return new NpcTradeBounds(unitBase, opening, minAcceptable, maxReasonable, maxPatience, isIllegal, false, string.Empty, suggested);
            }
            else
            {
                // Player sells to NPC (anti-arbitrage ceiling strictly below PlayerBuysFromNpc floor)
                double openMult = 0.66 + trustFactor + moodFactor + (isIllegal && archetype == NpcArchetype.GangMember ? 0.14 : 0.0);
                double ceilMult = 0.82 + (trustFactor * 0.4) + (isIllegal && archetype == NpcArchetype.GangMember ? 0.20 : 0.0);

                if (isIllegal)
                {
                    double maxIllegalCeil = archetype == NpcArchetype.GangMember ? 1.02 : 0.98;
                    openMult = Math.Max(0.45, Math.Min(0.92, openMult));
                    ceilMult = Math.Max(0.60, Math.Min(maxIllegalCeil, ceilMult));
                }
                else
                {
                    // Legal items (shop, fish, armor, misc): never exceed 85% of base price
                    openMult = Math.Max(0.45, Math.Min(0.68, openMult));
                    ceilMult = Math.Max(0.55, Math.Min(0.85, ceilMult));
                }

                int rawMax = Math.Max(1, (int)Math.Floor(totalBase * ceilMult));
                int rawOpening = Math.Max(1, Math.Min(rawMax, (int)Math.Round(totalBase * openMult)));

                // NPC spending capacity: illegal items are paid strictly in cash (DirtyMoney), no bank transfer.
                int maxSpendingPower = npcCash;
                if (!isIllegal && canTransfer)
                {
                    maxSpendingPower = Math.Max(maxSpendingPower, GetRemainingNpcTransferLimit(ctx));
                }

                int cappedMax = Math.Min(MaxSingleTradePrice, Math.Min(rawMax, maxSpendingPower));
                int cappedOpening = Math.Min(rawOpening, cappedMax);
                if (cappedOpening < 1 && cappedMax > 0)
                {
                    cappedOpening = cappedMax;
                }

                int minReasonable = Math.Max(1, Math.Min(cappedOpening, (int)Math.Round(totalBase * 0.35)));
                NpcTradePaymentMethod suggested = isIllegal
                    ? NpcTradePaymentMethod.DirtyMoney
                    : ((cappedOpening > npcCash && canTransfer)
                        ? NpcTradePaymentMethod.BankTransfer
                        : NpcTradePaymentMethod.Cash);

                return new NpcTradeBounds(unitBase, Math.Max(1, cappedOpening), minReasonable, cappedMax, maxPatience, isIllegal, false, string.Empty, suggested);
            }
        }

        public static NpcTradeHaggleResult EvaluateHaggleOffer(
            NpcTradeDirection direction,
            string itemDefName,
            int quantity,
            int proposedPrice,
            int currentNpcPrice,
            int currentPatience,
            NpcContextSnapshot ctx)
        {
            NpcTradeBounds bounds = ComputeTradeBounds(direction, itemDefName, quantity, ctx);
            string itemLabel = NpcInteractionEngine.FormatQuestItemLabel(itemDefName);
            NpcArchetype archetype = ctx?.Archetype ?? NpcArchetype.Civilian;

            if (bounds.IsRejectedByRole)
            {
                if (archetype == NpcArchetype.Police && bounds.IsIllegalItem)
                {
                    return new NpcTradeHaggleResult(
                        NpcTradeStatus.Rejected,
                        0,
                        $"Kamu berani nawarin {itemLabel} ilegal ke polisi?! Angkat tangan!",
                        trustDelta: -18,
                        updatedMood: NpcMood.Hostile,
                        patienceRemaining: 0,
                        shouldCallPolice: true);
                }

                string reason = !string.IsNullOrWhiteSpace(bounds.RejectionReason)
                    ? bounds.RejectionReason
                    : $"Maaf, saya nggak mau berurusan sama {itemLabel}. Cari orang lain aja.";

                return new NpcTradeHaggleResult(
                    NpcTradeStatus.Rejected,
                    0,
                    reason,
                    trustDelta: -4,
                    updatedMood: NpcMood.Annoyed,
                    patienceRemaining: 0);
            }

            if (direction == NpcTradeDirection.PlayerSellsToNpc && bounds.MaxAcceptablePrice <= 0)
            {
                string msg = (ctx != null && ctx.NpcHasPhone && !ctx.PlayerHasPhone)
                    ? "Uang saku saya kurang dan kamu nggak bawa HP buat transfer."
                    : "Dompet saya lagi kosong, nggak ada uang buat beli itu.";
                return new NpcTradeHaggleResult(
                    NpcTradeStatus.Rejected,
                    0,
                    msg,
                    trustDelta: 0,
                    updatedMood: null,
                    patienceRemaining: 0);
            }

            int safeProposed = Math.Max(1, proposedPrice);
            int safeCurrent = currentNpcPrice > 0 ? currentNpcPrice : bounds.OpeningPrice;

            if (direction == NpcTradeDirection.PlayerBuysFromNpc)
            {
                if (safeProposed >= bounds.MinAcceptablePrice)
                {
                    return new NpcTradeHaggleResult(
                        NpcTradeStatus.Accepted,
                        safeProposed,
                        $"Oke deal! ${safeProposed} buat {itemLabel}, langsung ambil aja.",
                        trustDelta: 4,
                        updatedMood: NpcMood.Friendly,
                        patienceRemaining: currentPatience);
                }

                // Extreme lowball (< 65% of min acceptable) drains 2 patience
                bool extremeLowball = safeProposed < (int)(bounds.MinAcceptablePrice * 0.65);
                int nextPatience = Math.Max(0, currentPatience - (extremeLowball ? 2 : 1));
                if (nextPatience <= 0)
                {
                    bool gangHostile = extremeLowball && archetype == NpcArchetype.GangMember;
                    return new NpcTradeHaggleResult(
                        NpcTradeStatus.Rejected,
                        0,
                        gangHostile
                            ? "Nawar kok ngelunjak banget? Mending lu pergi sebelum ribut!"
                            : "Nggak jadi deh, nawarmu terlalu sadis.",
                        trustDelta: extremeLowball ? -8 : -4,
                        updatedMood: gangHostile ? NpcMood.Hostile : NpcMood.Annoyed,
                        patienceRemaining: 0,
                        shouldAttack: false);
                }

                int nextCounter = Math.Max(bounds.MinAcceptablePrice, (safeCurrent + bounds.MinAcceptablePrice) / 2);
                if (nextCounter == safeCurrent && nextCounter > bounds.MinAcceptablePrice)
                {
                    nextCounter--;
                }

                return new NpcTradeHaggleResult(
                    NpcTradeStatus.Offered,
                    nextCounter,
                    extremeLowball
                        ? $"Kejauhan bro! Paling mentok saya turunin ke ${nextCounter}."
                        : $"Belum masuk kalau segitu, gimana kalau ${nextCounter}?",
                    trustDelta: extremeLowball ? -3 : 0,
                    updatedMood: extremeLowball ? NpcMood.Annoyed : (NpcMood?)null,
                    patienceRemaining: nextPatience);
            }
            else
            {
                // Player sells to NPC
                if (safeProposed <= bounds.MaxAcceptablePrice)
                {
                    bool viaTransfer = !bounds.IsIllegalItem && ctx != null && safeProposed > ctx.NpcPocketCash;
                    string acceptMsg = bounds.IsIllegalItem
                        ? $"Sip, saya ambil {itemLabel}-nya ${safeProposed} pakai uang kotor!"
                        : (viaTransfer
                            ? $"Sip, saya ambil {itemLabel}-nya ${safeProposed}, langsung saya transfer ya!"
                            : $"Sip, saya ambil {itemLabel}-nya seharga ${safeProposed}!");
                    return new NpcTradeHaggleResult(
                        NpcTradeStatus.Accepted,
                        safeProposed,
                        acceptMsg,
                        trustDelta: 4,
                        updatedMood: NpcMood.Friendly,
                        patienceRemaining: currentPatience);
                }

                bool extremeOvercharge = safeProposed > (int)Math.Max(bounds.MaxAcceptablePrice + 25, bounds.MaxAcceptablePrice * 1.40);
                int nextPatience = Math.Max(0, currentPatience - (extremeOvercharge ? 2 : 1));
                if (nextPatience <= 0)
                {
                    return new NpcTradeHaggleResult(
                        NpcTradeStatus.Rejected,
                        0,
                        "Kemahalan bro, nggak jadi beli deh.",
                        trustDelta: extremeOvercharge ? -6 : -3,
                        updatedMood: NpcMood.Annoyed,
                        patienceRemaining: 0);
                }

                int nextCounter = Math.Min(bounds.MaxAcceptablePrice, (safeCurrent + bounds.MaxAcceptablePrice + 1) / 2);
                return new NpcTradeHaggleResult(
                    NpcTradeStatus.Offered,
                    nextCounter,
                    extremeOvercharge
                        ? $"Mahal amat! Paling mentok saya masuk di ${nextCounter}."
                        : $"Agak tinggi sih, saya berani bayar ${nextCounter} gimana?",
                    trustDelta: extremeOvercharge ? -2 : 0,
                    updatedMood: extremeOvercharge ? NpcMood.Annoyed : (NpcMood?)null,
                    patienceRemaining: nextPatience);
            }
        }

        /// <summary>
        /// Clamps and validates an AI-emitted trade proposal against deterministic bounds and role/trust rules
        /// so the LLM can never break the economy or violate weapon/ammo/armor/police rules.
        /// </summary>
        public static NpcTradeProposal SanitizeAiTradeProposal(NpcTradeProposal raw, NpcContextSnapshot ctx)
        {
            if (!raw.HasProposal)
            {
                return default;
            }

            string cleanId = (raw.ItemDefName ?? string.Empty).Trim().ToLowerInvariant();
            int qty = Math.Max(1, Math.Min(MaxTradeQuantity, raw.Quantity));
            NpcTradeBounds bounds = ComputeTradeBounds(raw.Direction, cleanId, qty, ctx);
            string label = string.IsNullOrWhiteSpace(raw.ItemLabel)
                ? NpcInteractionEngine.FormatQuestItemLabel(cleanId)
                : raw.ItemLabel.Trim();

            if (raw.Status == NpcTradeStatus.Rejected || bounds.IsRejectedByRole)
            {
                return new NpcTradeProposal(NpcTradeStatus.Rejected, raw.Direction, cleanId, label, qty, 0);
            }

            if (raw.Direction == NpcTradeDirection.PlayerSellsToNpc && bounds.MaxAcceptablePrice <= 0)
            {
                return new NpcTradeProposal(NpcTradeStatus.Rejected, raw.Direction, cleanId, label, qty, 0);
            }

            int clampedPrice;
            if (raw.Direction == NpcTradeDirection.PlayerBuysFromNpc)
            {
                int desired = raw.Price > 0 ? raw.Price : bounds.OpeningPrice;
                clampedPrice = Math.Max(bounds.MinAcceptablePrice, Math.Min(bounds.MaxAcceptablePrice, desired));
            }
            else
            {
                int desired = raw.Price > 0 ? raw.Price : bounds.OpeningPrice;
                clampedPrice = Math.Max(1, Math.Min(bounds.MaxAcceptablePrice, desired));
            }

            return new NpcTradeProposal(raw.Status, raw.Direction, cleanId, label, qty, clampedPrice);
        }

        private static bool TryFindFishSpecies(string itemDefName, out FishSpeciesDef species)
        {
            species = null;
            if (string.IsNullOrWhiteSpace(itemDefName))
            {
                return false;
            }

            for (int i = 0; i < FishingCatalog.Species.Count; i++)
            {
                FishSpeciesDef sp = FishingCatalog.Species[i];
                if (sp != null && string.Equals(sp.ItemName, itemDefName, StringComparison.OrdinalIgnoreCase))
                {
                    species = sp;
                    return true;
                }
            }

            return false;
        }
    }
}
