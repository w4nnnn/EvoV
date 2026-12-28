using System;
using System.Collections.Generic;
using EvoV.Inventory;

namespace EvoV.Shops
{
    /// <summary>
    /// Retail chain brand for convenience stores and hospital pharmacies across San Andreas.
    /// </summary>
    public enum ShopBrand
    {
        Store247 = 0,
        LtdGasoline = 1,
        RobsLiquor = 2,
        AceLiquor = 3,
        HospitalPharmacy = 4
    }

    /// <summary>
    /// Filter tabs displayed in the convenience store UI.
    /// </summary>
    public enum ShopCategory
    {
        All = 0,
        FoodAndDrink = 1,
        Medical = 2,
        Utility = 3
    }

    /// <summary>
    /// Payment method accepted at legal convenience stores and hospital pharmacies.
    /// </summary>
    public enum ShopPaymentMethod
    {
        Cash = 0,
        BankTransfer = 1
    }

    /// <summary>
    /// Reason a shop purchase attempt was rejected before or during execution.
    /// </summary>
    public enum ShopPurchaseFailure
    {
        None = 0,
        InvalidOffer = 1,
        InvalidQuantity = 2,
        UnknownItem = 3,
        InsufficientCash = 4,
        InventoryFull = 5,
        CashDebitFailed = 6,
        ItemAddFailed = 7,
        OutOfStock = 8
    }

    /// <summary>
    /// Pure-C# hysteresis rules for streaming store clerk NPCs near the player.
    /// </summary>
    public static class ShopClerkPolicy
    {
        public const string DefaultClerkModelName = "mp_m_shopkeep_01";
        public const string HospitalClerkModelName = "s_m_m_doctor_01";
        public const float SpawnRadiusMeters = 35f;
        public const float DespawnRadiusMeters = 48f;
        public const float SpawnRadiusSq = SpawnRadiusMeters * SpawnRadiusMeters;
        public const float DespawnRadiusSq = DespawnRadiusMeters * DespawnRadiusMeters;

        public static bool ShouldClerkBeSpawned(bool currentlySpawned, float distanceSquared)
        {
            if (float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared) || distanceSquared < 0f)
            {
                return false;
            }

            return currentlySpawned
                ? distanceSquared <= DespawnRadiusSq
                : distanceSquared <= SpawnRadiusSq;
        }
    }

    /// <summary>
    /// Physical door lock rule for an optional walk-in MLO shop/pharmacy.
    /// </summary>
    public readonly struct ShopDoorLockSpec
    {
        public ShopDoorLockSpec(int modelHash, float x, float y, float z, bool locked, string label = null)
        {
            ModelHash = modelHash;
            X = x;
            Y = y;
            Z = z;
            Locked = locked;
            Label = label ?? string.Empty;
        }

        public int ModelHash { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public bool Locked { get; }
        public string Label { get; }
    }

    /// <summary>
    /// Immutable descriptor for one convenience store counter, cashier NPC, and back-room safe.
    /// </summary>
    public sealed class ShopLocation
    {
        public const int DefaultStoreBlipSprite = 52;
        public const int HospitalBlipSprite = 61;
        public const int BlipColor247 = 2;        // Green
        public const int BlipColorLtd = 5;        // Yellow
        public const int BlipColorRobs = 3;       // Blue
        public const int BlipColorAce = 47;       // Orange
        public const int BlipColorHospital = 1;   // Red (Medical Cross)
        public const int BlipColorCooldown = 40;  // Grey (closed / recently robbed)
        public const float DefaultInteractRadius = 2.6f;
        public const float DefaultSafeInteractRadius = 2.3f;

        public ShopLocation(
            string id,
            string name,
            string area,
            ShopBrand brand,
            float counterX,
            float counterY,
            float counterZ,
            float clerkX,
            float clerkY,
            float clerkZ,
            float clerkHeading,
            float safeX,
            float safeY,
            float safeZ,
            int registerPayoutMin,
            int registerPayoutMax,
            int safePayoutMin,
            int safePayoutMax,
            int safeComboCount = 3,
            float interactRadius = DefaultInteractRadius,
            float safeInteractRadius = DefaultSafeInteractRadius,
            int blipSprite = DefaultStoreBlipSprite,
            int? blipColor = null,
            bool blipShortRange = true,
            bool canBeRobbed = true,
            bool requiresInteriorLoaded = false,
            IReadOnlyList<ShopDoorLockSpec> doorLocks = null,
            string clerkScenario = null)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Area = area ?? string.Empty;
            Brand = brand;
            CounterX = counterX;
            CounterY = counterY;
            CounterZ = counterZ;
            ClerkX = clerkX;
            ClerkY = clerkY;
            ClerkZ = clerkZ;
            ClerkHeading = clerkHeading;
            SafeX = safeX;
            SafeY = safeY;
            SafeZ = safeZ;
            RegisterPayoutMin = registerPayoutMin;
            RegisterPayoutMax = registerPayoutMax;
            SafePayoutMin = safePayoutMin;
            SafePayoutMax = safePayoutMax;
            SafeComboCount = Math.Max(3, Math.Min(4, safeComboCount));
            InteractRadius = interactRadius > 0f ? interactRadius : DefaultInteractRadius;
            SafeInteractRadius = safeInteractRadius > 0f ? safeInteractRadius : DefaultSafeInteractRadius;
            BlipSprite = blipSprite;
            BlipColor = blipColor ?? DefaultColorForBrand(brand);
            BlipShortRange = blipShortRange;
            CanBeRobbed = canBeRobbed;
            RequiresInteriorLoaded = requiresInteriorLoaded;
            DoorLocks = doorLocks;
            ClerkScenario = clerkScenario;
        }

        public string Id { get; }

        public string Name { get; }

        public string Area { get; }

        public ShopBrand Brand { get; }

        public float CounterX { get; }

        public float CounterY { get; }

        public float CounterZ { get; }

        public float ClerkX { get; }

        public float ClerkY { get; }

        public float ClerkZ { get; }

        public float ClerkHeading { get; }

        public float SafeX { get; }

        public float SafeY { get; }

        public float SafeZ { get; }

        public int RegisterPayoutMin { get; }

        public int RegisterPayoutMax { get; }

        public int SafePayoutMin { get; }

        public int SafePayoutMax { get; }

        public int SafeComboCount { get; }

        public float InteractRadius { get; }

        public float SafeInteractRadius { get; }

        public int BlipSprite { get; }

        public int BlipColor { get; }

        public bool BlipShortRange { get; }

        public bool CanBeRobbed { get; }

        public bool RequiresInteriorLoaded { get; }

        public IReadOnlyList<ShopDoorLockSpec> DoorLocks { get; }

        public string ClerkScenario { get; }

        public static int DefaultColorForBrand(ShopBrand brand)
        {
            switch (brand)
            {
                case ShopBrand.LtdGasoline: return BlipColorLtd;
                case ShopBrand.RobsLiquor: return BlipColorRobs;
                case ShopBrand.AceLiquor: return BlipColorAce;
                case ShopBrand.HospitalPharmacy: return BlipColorHospital;
                default: return BlipColor247;
            }
        }

        public bool IsValid()
        {
            bool baseValid = !string.IsNullOrWhiteSpace(Id)
                && !string.IsNullOrWhiteSpace(Name)
                && InteractRadius > 0f
                && IsFinite(CounterX) && IsFinite(CounterY) && IsFinite(CounterZ)
                && IsFinite(ClerkX) && IsFinite(ClerkY) && IsFinite(ClerkZ)
                && IsFinite(ClerkHeading);

            if (!baseValid)
            {
                return false;
            }

            if (!CanBeRobbed)
            {
                return true;
            }

            return SafeInteractRadius > 0f
                && RegisterPayoutMin > 0 && RegisterPayoutMax >= RegisterPayoutMin
                && SafePayoutMin > 0 && SafePayoutMax >= SafePayoutMin
                && IsFinite(SafeX) && IsFinite(SafeY) && IsFinite(SafeZ);
        }

        public float DistanceSquaredTo(float x, float y, float z)
        {
            float dx = x - CounterX;
            float dy = y - CounterY;
            float dz = z - CounterZ;
            return dx * dx + dy * dy + dz * dz;
        }

        public float ClerkDistanceSquaredTo(float x, float y, float z)
        {
            float dx = x - ClerkX;
            float dy = y - ClerkY;
            float dz = z - ClerkZ;
            return dx * dx + dy * dy + dz * dz;
        }

        public float SafeDistanceSquaredTo(float x, float y, float z)
        {
            float dx = x - SafeX;
            float dy = y - SafeY;
            float dz = z - SafeZ;
            return dx * dx + dy * dy + dz * dz;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>
    /// One item sold at a convenience store counter.
    /// </summary>
    public sealed class ShopOffer
    {
        public ShopOffer(string itemName, int price, ShopCategory category, int maxPerPurchase = 10)
        {
            ItemName = itemName ?? string.Empty;
            Price = price;
            Category = category;
            MaxPerPurchase = maxPerPurchase > 0 ? maxPerPurchase : 1;
        }

        public string ItemName { get; }

        public int Price { get; }

        public ShopCategory Category { get; }

        public int MaxPerPurchase { get; }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(ItemName) && Price > 0 && MaxPerPurchase > 0;
        }
    }

    /// <summary>
    /// Result of validating or executing a shop purchase.
    /// </summary>
    public sealed class ShopPurchaseResult
    {
        private ShopPurchaseResult(
            bool success,
            ShopPurchaseFailure failure,
            int totalCost,
            int quantity,
            ItemDef itemDef,
            string message)
        {
            Success = success;
            Failure = failure;
            TotalCost = totalCost;
            Quantity = quantity;
            ItemDef = itemDef;
            Message = message ?? string.Empty;
        }

        public bool Success { get; }

        public ShopPurchaseFailure Failure { get; }

        public int TotalCost { get; }

        public int Quantity { get; }

        public ItemDef ItemDef { get; }

        public string Message { get; }

        public static ShopPurchaseResult Ok(ItemDef def, int quantity, int totalCost)
        {
            string label = def?.Label ?? "Item";
            string msg = $"Berhasil membeli {quantity}x {label} (-${totalCost:N0})";
            return new ShopPurchaseResult(true, ShopPurchaseFailure.None, totalCost, quantity, def, msg);
        }

        public static ShopPurchaseResult Fail(ShopPurchaseFailure failure, string message, int totalCost = 0, int quantity = 0, ItemDef def = null)
        {
            return new ShopPurchaseResult(false, failure, totalCost, quantity, def, message);
        }
    }

    /// <summary>
    /// Static catalog of all 20 GTA V convenience stores (9x 24/7 Supermarket, 5x LTD Gasoline,
    /// 5x Rob's Liquor, 1x Ace Liquor) with counter, clerk, and back-room safe coordinates.
    /// Pure C# so unit tests verify all entries directly.
    /// </summary>
    public static class ShopCatalog
    {
        public static readonly IReadOnlyList<ShopLocation> DefaultLocations = new List<ShopLocation>
        {
            // 24/7 Supermarket (9 cabang)
            new ShopLocation("247_innocence", "24/7 Innocence Blvd", "Strawberry", ShopBrand.Store247,
                25.74f, -1346.84f, 29.50f, 24.47f, -1346.62f, 28.50f, 271.66f,
                28.20f, -1339.18f, 29.50f, 450, 850, 1600, 2800, safeComboCount: 4),
            new ShopLocation("247_clinton", "24/7 Clinton Ave", "Downtown Vinewood", ShopBrand.Store247,
                373.88f, 326.89f, 103.57f, 372.66f, 326.98f, 102.57f, 253.73f,
                378.16f, 333.42f, 103.57f, 480, 900, 1750, 2950, safeComboCount: 4),
            new ShopLocation("247_ineseno", "24/7 Ineseno Rd", "Banham Canyon", ShopBrand.Store247,
                -3039.54f, 585.86f, 7.91f, -3039.54f, 584.38f, 6.91f, 17.27f,
                -3047.82f, 585.62f, 7.91f, 420, 780, 1500, 2550, safeComboCount: 4),
            new ShopLocation("247_barbareno", "24/7 Barbareno Rd", "Chumash", ShopBrand.Store247,
                -3242.97f, 1001.33f, 12.83f, -3242.97f, 1000.01f, 11.83f, 357.57f,
                -3250.05f, 1004.44f, 12.83f, 420, 780, 1500, 2550, safeComboCount: 4),
            new ShopLocation("247_tataviam", "24/7 Palomino Fwy", "Tataviam Mountains", ShopBrand.Store247,
                2556.65f, 382.16f, 108.62f, 2556.65f, 380.84f, 107.62f, 356.67f,
                2549.24f, 384.91f, 108.62f, 340, 640, 1200, 2050, safeComboCount: 3),
            new ShopLocation("247_senora_fwy", "24/7 Senora Fwy", "Grand Senora Desert", ShopBrand.Store247,
                2678.09f, 3280.67f, 55.24f, 2677.47f, 3279.76f, 54.24f, 335.08f,
                2672.73f, 3286.60f, 55.24f, 320, 620, 1150, 1950, safeComboCount: 3),
            new ShopLocation("247_route68", "24/7 Route 68", "Harmony", ShopBrand.Store247,
                547.43f, 2671.71f, 42.16f, 549.13f, 2670.85f, 41.16f, 99.39f,
                546.41f, 2662.82f, 42.16f, 320, 620, 1150, 1950, safeComboCount: 3),
            new ShopLocation("247_sandy", "24/7 Alhambra Dr", "Sandy Shores", ShopBrand.Store247,
                1961.46f, 3740.67f, 32.34f, 1959.82f, 3740.48f, 31.34f, 301.57f,
                1959.22f, 3748.91f, 32.34f, 320, 620, 1100, 1900, safeComboCount: 3),
            new ShopLocation("247_chiliad", "24/7 Great Ocean Hwy", "Mount Chiliad", ShopBrand.Store247,
                1729.22f, 6414.13f, 35.04f, 1728.07f, 6415.63f, 34.04f, 242.95f,
                1734.77f, 6420.85f, 35.04f, 320, 620, 1100, 1900, safeComboCount: 3),

            // LTD Gasoline (5 cabang)
            new ShopLocation("ltd_grove", "LTD Gasoline Grove St", "Davis", ShopBrand.LtdGasoline,
                -48.52f, -1757.51f, 29.42f, -47.02f, -1758.23f, 28.42f, 45.05f,
                -43.40f, -1748.31f, 29.42f, 360, 700, 1300, 2200, safeComboCount: 3),
            new ShopLocation("ltd_littleseoul", "LTD Gasoline Ginger St", "Little Seoul", ShopBrand.LtdGasoline,
                -707.50f, -914.26f, 19.22f, -706.06f, -913.97f, 18.22f, 88.04f,
                -709.72f, -904.14f, 19.22f, 400, 760, 1450, 2450, safeComboCount: 4),
            new ShopLocation("ltd_mirrorpark", "LTD Gasoline Mirror Park", "Mirror Park", ShopBrand.LtdGasoline,
                1163.37f, -323.80f, 69.21f, 1164.71f, -322.94f, 68.21f, 101.72f,
                1159.48f, -314.08f, 69.21f, 400, 760, 1450, 2450, safeComboCount: 4),
            new ShopLocation("ltd_richman", "LTD Gasoline North Rockford", "Richman Glen", ShopBrand.LtdGasoline,
                -1820.52f, 792.52f, 138.11f, -1820.02f, 794.03f, 137.11f, 135.45f,
                -1829.27f, 798.76f, 138.19f, 420, 780, 1500, 2550, safeComboCount: 4),
            new ShopLocation("ltd_grapeseed", "LTD Gasoline Grapeseed", "Grapeseed", ShopBrand.LtdGasoline,
                1698.39f, 4924.40f, 42.06f, 1697.87f, 4922.96f, 41.06f, 324.71f,
                1707.98f, 4920.44f, 42.06f, 330, 640, 1150, 1950, safeComboCount: 3),

            // Rob's Liquor (5 cabang)
            new ShopLocation("robs_vespucci", "Rob's Liquor San Andreas Ave", "Vespucci Canals", ShopBrand.RobsLiquor,
                -1222.91f, -906.98f, 12.33f, -1221.58f, -908.15f, 11.33f, 35.49f,
                -1220.85f, -916.02f, 11.33f, 400, 760, 1450, 2450, safeComboCount: 4),
            new ShopLocation("robs_murrieta", "Rob's Liquor El Rancho Blvd", "Murrieta Heights", ShopBrand.RobsLiquor,
                1135.81f, -982.28f, 46.42f, 1134.20f, -982.91f, 45.42f, 277.24f,
                1126.82f, -980.04f, 45.42f, 380, 720, 1350, 2300, safeComboCount: 3),
            new ShopLocation("robs_morningwood", "Rob's Liquor Prosperity St", "Morningwood", ShopBrand.RobsLiquor,
                -1487.55f, -379.11f, 40.16f, -1486.59f, -377.68f, 39.16f, 139.51f,
                -1478.90f, -375.46f, 39.16f, 420, 780, 1500, 2550, safeComboCount: 4),
            new ShopLocation("robs_banham", "Rob's Liquor Great Ocean Hwy", "Banham Canyon", ShopBrand.RobsLiquor,
                -2968.24f, 390.91f, 15.04f, -2966.39f, 391.42f, 14.04f, 87.48f,
                -2959.62f, 387.05f, 14.04f, 380, 720, 1350, 2300, safeComboCount: 3),
            new ShopLocation("robs_harmony", "Rob's Liquor Route 68", "Harmony", ShopBrand.RobsLiquor,
                1166.02f, 2708.93f, 38.16f, 1165.89f, 2710.80f, 37.16f, 179.82f,
                1169.34f, 2717.81f, 37.16f, 340, 660, 1200, 2050, safeComboCount: 3),

            // Ace Liquor (toko ke-20 — Sandy Shores)
            new ShopLocation("ace_sandy", "Ace Liquor", "Sandy Shores", ShopBrand.AceLiquor,
                1392.56f, 3604.68f, 34.98f, 1392.12f, 3606.21f, 33.98f, 200.46f,
                1395.08f, 3609.32f, 34.98f, 360, 700, 1250, 2150, safeComboCount: 3)
        };

        /// <summary>
        /// Optional walk-in MLO pharmacy locations (auto-enabled only when the MLO interior is installed).
        /// </summary>
        public static readonly IReadOnlyList<ShopLocation> DefaultMloPharmacyLocations = new List<ShopLocation>
        {
            new ShopLocation(
                "mlo_pharmacy_little_seoul",
                "Apotek Little Seoul",
                "Little Seoul",
                ShopBrand.HospitalPharmacy,
                counterX: -658.37f,
                counterY: -867.69f,
                counterZ: 24.58f,
                clerkX: -659.28f,
                clerkY: -867.79f,
                clerkZ: 23.78f,
                clerkHeading: 271.0f,
                safeX: 0f,
                safeY: 0f,
                safeZ: 0f,
                registerPayoutMin: 0,
                registerPayoutMax: 0,
                safePayoutMin: 0,
                safePayoutMax: 0,
                interactRadius: 2.6f,
                blipSprite: ShopLocation.HospitalBlipSprite,
                blipColor: ShopLocation.BlipColorHospital,
                blipShortRange: true,
                canBeRobbed: false,
                requiresInteriorLoaded: true,
                doorLocks: new List<ShopDoorLockSpec>
                {
                    new ShopDoorLockSpec(-52575179, -655.5247f, -871.3666f, 24.8427f, locked: false, "Pintu Utama"),
                    new ShopDoorLockSpec(1939954886, -660.2747f, -873.1987f, 24.9254f, locked: true, "Pintu Gudang"),
                    new ShopDoorLockSpec(263193286, -660.4904f, -876.7087f, 24.8073f, locked: true, "Pintu Ruang Perawatan"),
                    new ShopDoorLockSpec(1173348778, -661.7864f, -876.7380f, 24.9411f, locked: true, "Pintu Lorong Belakang"),
                    new ShopDoorLockSpec(1173348778, -675.5421f, -885.6037f, 24.8489f, locked: true, "Pintu Keluar Belakang")
                }),
            new ShopLocation(
                "mlo_pharmacy_grapeseed",
                "Klinik & Apotek Grapeseed",
                "Grapeseed",
                ShopBrand.HospitalPharmacy,
                counterX: 1651.14f,
                counterY: 4869.98f,
                counterZ: 42.05f,
                clerkX: 1650.25f,
                clerkY: 4870.28f,
                clerkZ: 41.10f,
                clerkHeading: 281.7f,
                safeX: 0f,
                safeY: 0f,
                safeZ: 0f,
                registerPayoutMin: 0,
                registerPayoutMax: 0,
                safePayoutMin: 0,
                safePayoutMax: 0,
                interactRadius: 2.6f,
                blipSprite: ShopLocation.HospitalBlipSprite,
                blipColor: ShopLocation.BlipColorHospital,
                blipShortRange: true,
                canBeRobbed: false,
                requiresInteriorLoaded: true,
                doorLocks: new List<ShopDoorLockSpec>
                {
                    new ShopDoorLockSpec(481938334, 1654.6840f, 4873.5680f, 42.2630f, locked: false, "Pintu Utama"),
                    new ShopDoorLockSpec(-1893735662, 1647.3600f, 4871.2820f, 42.6351f, locked: true, "Pintu Ruang Konsultasi"),
                    new ShopDoorLockSpec(1939954886, 1644.2960f, 4873.4260f, 42.2618f, locked: true, "Pintu Ruang Tindakan"),
                    new ShopDoorLockSpec(-624865139, 1639.4360f, 4871.3220f, 42.2506f, locked: true, "Pintu WC"),
                    new ShopDoorLockSpec(1562995625, 1639.8410f, 4874.1240f, 42.2669f, locked: true, "Pintu Ruang Belakang"),
                    new ShopDoorLockSpec(-316280517, 1638.4550f, 4875.6920f, 42.1286f, locked: true, "Pintu Keluar Belakang")
                }),
            new ShopLocation(
                "mlo_pharmacy_downtown",
                "Apotek Pop's Pills",
                "Hawick",
                ShopBrand.HospitalPharmacy,
                counterX: 109.51f,
                counterY: 4.77f,
                counterZ: 67.45f,
                clerkX: 110.11f,
                clerkY: 5.63f,
                clerkZ: 66.77f,
                clerkHeading: 170.0f,
                safeX: 0f,
                safeY: 0f,
                safeZ: 0f,
                registerPayoutMin: 0,
                registerPayoutMax: 0,
                safePayoutMin: 0,
                safePayoutMax: 0,
                interactRadius: 2.6f,
                blipSprite: ShopLocation.HospitalBlipSprite,
                blipColor: ShopLocation.BlipColorHospital,
                blipShortRange: true,
                canBeRobbed: false,
                requiresInteriorLoaded: true,
                doorLocks: new List<ShopDoorLockSpec>
                {
                    new ShopDoorLockSpec(-595689818, 113.2784f, -4.9104f, 68.3425f, locked: false, "Pintu Utama Kiri"),
                    new ShopDoorLockSpec(-595689818, 115.3203f, -4.1672f, 68.3425f, locked: false, "Pintu Utama Kanan"),
                    new ShopDoorLockSpec(-184941205, 114.1363f, 6.4773f, 67.9432f, locked: true, "Pintu Ruang Staf"),
                    new ShopDoorLockSpec(968861972, 106.1614f, 9.4067f, 67.9432f, locked: true, "Pintu Ruang Belakang")
                },
                clerkScenario: "amb@prop_human_seat_chair@male@generic@base"),
            new ShopLocation(
                "mlo_pharmacy_southside",
                "Apotek Southside",
                "Davis",
                ShopBrand.HospitalPharmacy,
                counterX: 211.21f,
                counterY: -1839.00f,
                counterZ: 27.39f,
                clerkX: 210.79f,
                clerkY: -1839.41f,
                clerkZ: 26.57f,
                clerkHeading: 329.2f,
                safeX: 0f,
                safeY: 0f,
                safeZ: 0f,
                registerPayoutMin: 0,
                registerPayoutMax: 0,
                safePayoutMin: 0,
                safePayoutMax: 0,
                interactRadius: 2.6f,
                blipSprite: ShopLocation.HospitalBlipSprite,
                blipColor: ShopLocation.BlipColorHospital,
                blipShortRange: true,
                canBeRobbed: false,
                requiresInteriorLoaded: true,
                doorLocks: new List<ShopDoorLockSpec>
                {
                    new ShopDoorLockSpec(580361003, 214.0652f, -1836.0400f, 27.7838f, locked: false, "Pintu Utama"),
                    new ShopDoorLockSpec(-1625169788, 208.1532f, -1838.5530f, 27.6450f, locked: true, "Pintu Ruang Staf"),
                    new ShopDoorLockSpec(-1726331785, 211.5767f, -1841.7430f, 27.7154f, locked: true, "Pintu Ruang Belakang"),
                    new ShopDoorLockSpec(452874391, 206.4332f, -1850.6710f, 27.5967f, locked: true, "Pintu Keluar Belakang")
                }),
            new ShopLocation(
                "mlo_hospital_paleto_bay",
                "Rumah Sakit Paleto Bay",
                "Paleto Bay",
                ShopBrand.HospitalPharmacy,
                counterX: -254.70f,
                counterY: 6331.08f,
                counterZ: 32.52f,
                clerkX: -255.73f,
                clerkY: 6330.35f,
                clerkZ: 31.43f,
                clerkHeading: 298.1f,
                safeX: 0f,
                safeY: 0f,
                safeZ: 0f,
                registerPayoutMin: 0,
                registerPayoutMax: 0,
                safePayoutMin: 0,
                safePayoutMax: 0,
                interactRadius: 2.6f,
                blipSprite: ShopLocation.HospitalBlipSprite,
                blipColor: ShopLocation.BlipColorHospital,
                blipShortRange: true,
                canBeRobbed: false,
                requiresInteriorLoaded: true,
                doorLocks: null)
        };

        /// <summary>
        /// All 20 default retail convenience store locations.
        /// </summary>
        public static readonly IReadOnlyList<ShopLocation> AllDefaultLocations = BuildAllDefaultLocations();

        /// <summary>
        /// Combined list of all default locations plus optional walk-in MLO pharmacies.
        /// </summary>
        public static readonly IReadOnlyList<ShopLocation> AllLocationsWithMlo = BuildAllLocationsWithMlo();

        /// <summary>
        /// Resolves a human-readable door label for a world door by matching registered MLO door specs
        /// (hash + spatial proximity). Falls back to "Pintu Terdekat" when not registered.
        /// </summary>
        public static string ResolveDoorDisplayName(
            int modelHash,
            float x,
            float y,
            float z,
            float maxDistance = 2.0f)
        {
            float maxDistSq = maxDistance * maxDistance;
            string bestLabel = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < AllLocationsWithMlo.Count; i++)
            {
                ShopLocation loc = AllLocationsWithMlo[i];
                if (loc == null || loc.DoorLocks == null || loc.DoorLocks.Count == 0)
                {
                    continue;
                }

                for (int d = 0; d < loc.DoorLocks.Count; d++)
                {
                    ShopDoorLockSpec spec = loc.DoorLocks[d];
                    if (spec.ModelHash != modelHash || string.IsNullOrWhiteSpace(spec.Label))
                    {
                        continue;
                    }

                    float dx = spec.X - x;
                    float dy = spec.Y - y;
                    float dz = spec.Z - z;
                    float distSq = dx * dx + dy * dy + dz * dz;
                    if (distSq <= maxDistSq && distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestLabel = spec.Label.Trim();
                    }
                }
            }

            return !string.IsNullOrEmpty(bestLabel) ? bestLabel : "Pintu Terdekat";
        }

        private static IReadOnlyList<ShopLocation> BuildAllDefaultLocations()
        {
            var combined = new List<ShopLocation>(DefaultLocations.Count);
            for (int i = 0; i < DefaultLocations.Count; i++)
            {
                combined.Add(DefaultLocations[i]);
            }

            return combined;
        }

        private static IReadOnlyList<ShopLocation> BuildAllLocationsWithMlo()
        {
            var combined = new List<ShopLocation>(AllDefaultLocations.Count + DefaultMloPharmacyLocations.Count);
            for (int i = 0; i < AllDefaultLocations.Count; i++)
            {
                combined.Add(AllDefaultLocations[i]);
            }

            for (int i = 0; i < DefaultMloPharmacyLocations.Count; i++)
            {
                combined.Add(DefaultMloPharmacyLocations[i]);
            }

            return combined;
        }

        public static readonly IReadOnlyList<ShopOffer> Default247Offers = new List<ShopOffer>
        {
            // Makanan & Minuman
            new ShopOffer("water", 5, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("snack", 8, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("coffee", 10, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("energy_drink", 15, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("burger", 18, ShopCategory.FoodAndDrink, maxPerPurchase: 10),

            // Medis ringan saja di toko kelontong
            new ShopOffer("bandage", 35, ShopCategory.Medical, maxPerPurchase: 10),

            // Perlengkapan
            new ShopOffer("flashlight", 95, ShopCategory.Utility, maxPerPurchase: 1),
            new ShopOffer("jerrycan", 75, ShopCategory.Utility, maxPerPurchase: 2),
            new ShopOffer("repair_kit", 150, ShopCategory.Utility, maxPerPurchase: 3),
            new ShopOffer("radio", 220, ShopCategory.Utility, maxPerPurchase: 2),
            new ShopOffer("phone", 350, ShopCategory.Utility, maxPerPurchase: 1),
            new ShopOffer("rope", 65, ShopCategory.Utility, maxPerPurchase: 3),
            new ShopOffer("fishing_rod", 250, ShopCategory.Utility, maxPerPurchase: 1),
            new ShopOffer("fishing_bait", 15, ShopCategory.Utility, maxPerPurchase: 20)
        };

        public static readonly IReadOnlyList<ShopOffer> DefaultHospitalOffers = new List<ShopOffer>
        {
            new ShopOffer("bandage", 30, ShopCategory.Medical, maxPerPurchase: 10),
            new ShopOffer("painkillers", 60, ShopCategory.Medical, maxPerPurchase: 5),
            new ShopOffer("medkit", 180, ShopCategory.Medical, maxPerPurchase: 3)
        };

        public static IReadOnlyList<ShopOffer> OffersForBrand(ShopBrand brand)
        {
            return brand == ShopBrand.HospitalPharmacy ? DefaultHospitalOffers : Default247Offers;
        }

        public static string BrandBlipName(ShopBrand brand)
        {
            switch (brand)
            {
                case ShopBrand.LtdGasoline: return "LTD Gasoline";
                case ShopBrand.RobsLiquor: return "Rob's Liquor";
                case ShopBrand.AceLiquor: return "Ace Liquor";
                case ShopBrand.HospitalPharmacy: return "Apotek";
                default: return "24/7 Supermarket";
            }
        }

        public static ShopLocation FindStoreInRange(
            float x,
            float y,
            float z,
            IReadOnlyList<ShopLocation> locations = null)
        {
            IReadOnlyList<ShopLocation> list = locations ?? DefaultLocations;
            ShopLocation nearest = null;
            float nearestDistSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                ShopLocation loc = list[i];
                if (loc == null || !loc.IsValid())
                {
                    continue;
                }

                float radiusSq = loc.InteractRadius * loc.InteractRadius;
                float distSq = loc.DistanceSquaredTo(x, y, z);
                if (distSq <= radiusSq && distSq < nearestDistSq)
                {
                    nearest = loc;
                    nearestDistSq = distSq;
                }
            }

            return nearest;
        }

        public static ShopLocation FindNearestStoreWithin(
            float x,
            float y,
            float z,
            float maxDistanceMeters,
            IReadOnlyList<ShopLocation> locations = null)
        {
            IReadOnlyList<ShopLocation> list = locations ?? DefaultLocations;
            float maxDistSq = maxDistanceMeters * maxDistanceMeters;
            ShopLocation nearest = null;
            float nearestDistSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                ShopLocation loc = list[i];
                if (loc == null || !loc.IsValid())
                {
                    continue;
                }

                float distSq = loc.DistanceSquaredTo(x, y, z);
                if (distSq <= maxDistSq && distSq < nearestDistSq)
                {
                    nearest = loc;
                    nearestDistSq = distSq;
                }
            }

            return nearest;
        }

        public static ShopLocation FindSafeInRange(
            float x,
            float y,
            float z,
            IReadOnlyList<ShopLocation> locations = null)
        {
            IReadOnlyList<ShopLocation> list = locations ?? DefaultLocations;
            ShopLocation nearest = null;
            float nearestDistSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                ShopLocation loc = list[i];
                if (loc == null || !loc.IsValid() || !loc.CanBeRobbed)
                {
                    continue;
                }

                float radiusSq = loc.SafeInteractRadius * loc.SafeInteractRadius;
                float distSq = loc.SafeDistanceSquaredTo(x, y, z);
                if (distSq <= radiusSq && distSq < nearestDistSq)
                {
                    nearest = loc;
                    nearestDistSq = distSq;
                }
            }

            return nearest;
        }

        public static List<ShopOffer> FilterByCategory(
            ShopCategory category,
            IReadOnlyList<ShopOffer> offers = null)
        {
            IReadOnlyList<ShopOffer> list = offers ?? Default247Offers;
            var result = new List<ShopOffer>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                ShopOffer offer = list[i];
                if (offer == null || !offer.IsValid())
                {
                    continue;
                }

                if (category == ShopCategory.All || offer.Category == category)
                {
                    result.Add(offer);
                }
            }

            return result;
        }

        public static string CategoryLabel(ShopCategory category)
        {
            switch (category)
            {
                case ShopCategory.FoodAndDrink: return "MAKANAN";
                case ShopCategory.Medical: return "MEDIS";
                case ShopCategory.Utility: return "ALAT";
                default: return "SEMUA";
            }
        }
    }

    /// <summary>
    /// Pure-C# purchase validation and atomic execution (check capacity &amp; cash before
    /// debiting, with automatic refund if item insertion fails).
    /// </summary>
    public static class ShopPurchaseEvaluator
    {
        public static ShopPurchaseResult Validate(
            InventoryData inventory,
            ItemDef itemDef,
            ShopOffer offer,
            int quantity,
            int availableCash,
            ShopPaymentMethod paymentMethod = ShopPaymentMethod.Cash)
        {
            if (offer == null || !offer.IsValid())
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.InvalidOffer, "Item tidak valid.");
            }

            if (itemDef == null || string.IsNullOrWhiteSpace(itemDef.Name))
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.UnknownItem, "Definisi item tidak ditemukan.");
            }

            if (quantity <= 0 || quantity > offer.MaxPerPurchase)
            {
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.InvalidQuantity,
                    $"Jumlah pembelian harus antara 1 dan {offer.MaxPerPurchase}.",
                    quantity: quantity,
                    def: itemDef);
            }

            long totalCostLong = (long)offer.Price * quantity;
            if (totalCostLong <= 0 || totalCostLong > int.MaxValue)
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.InvalidQuantity, "Total harga tidak valid.", def: itemDef);
            }

            int totalCost = (int)totalCostLong;
            if (availableCash < totalCost)
            {
                string fundsLabel = paymentMethod == ShopPaymentMethod.BankTransfer
                    ? "Saldo bank tidak cukup"
                    : "Uang tunai tidak cukup";
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.InsufficientCash,
                    $"{fundsLabel} (butuh ${totalCost:N0}).",
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            if (inventory == null || !inventory.CanAdd(itemDef, quantity))
            {
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.InventoryFull,
                    "Tas penuh atau melebihi batas berat.",
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            return ShopPurchaseResult.Ok(itemDef, quantity, totalCost);
        }

        public static ShopPurchaseResult Execute(
            InventoryData inventory,
            ItemDef itemDef,
            ShopOffer offer,
            int quantity,
            Func<int> getAvailableCash,
            Func<int, string, bool> applyCashDelta,
            Func<string, int, bool> addItem,
            ShopPaymentMethod paymentMethod = ShopPaymentMethod.Cash)
        {
            int availableCash = getAvailableCash != null ? getAvailableCash() : 0;
            ShopPurchaseResult validation = Validate(inventory, itemDef, offer, quantity, availableCash, paymentMethod);
            if (!validation.Success)
            {
                return validation;
            }

            int totalCost = validation.TotalCost;
            if (applyCashDelta == null || !applyCashDelta(-totalCost, "shop-buy:" + itemDef.Name))
            {
                string debitErr = paymentMethod == ShopPaymentMethod.BankTransfer
                    ? "Gagal memotong saldo bank."
                    : "Gagal memotong uang tunai.";
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.CashDebitFailed,
                    debitErr,
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            if (addItem == null || !addItem(itemDef.Name, quantity))
            {
                // Roll back the deduction if adding the item unexpectedly failed.
                applyCashDelta(totalCost, "shop-refund:" + itemDef.Name);
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.ItemAddFailed,
                    "Gagal memasukkan item ke tas. Dana dikembalikan.",
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            return ShopPurchaseResult.Ok(itemDef, quantity, totalCost);
        }
    }
}
