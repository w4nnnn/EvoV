using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using EvoV.Interiors;

namespace EvoV.Shops
{
    public enum ShopStaffShift
    {
        Day = 0,
        Night = 1,
        Logistics = 2
    }

    public enum ShopStaffTier
    {
        Apprentice = 1,
        Regular = 2,
        Senior = 3
    }

    public enum ShopStaffTrait
    {
        None = 0,
        Friendly = 1,
        NightOwl = 2,
        Vigilant = 3,
        Clumsy = 4,
        FastScanner = 5
    }

    [DataContract]
    public sealed class ShopStaffMember
    {
        [DataMember]
        public string Id { get; set; } = string.Empty;

        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public string PedModelName { get; set; } = ShopClerkPolicy.DefaultClerkModelName;

        [DataMember]
        public ShopStaffTier Tier { get; set; } = ShopStaffTier.Regular;

        [DataMember]
        public ShopStaffTrait Trait { get; set; } = ShopStaffTrait.None;

        [DataMember]
        public ShopStaffShift Shift { get; set; } = ShopStaffShift.Day;

        [DataMember]
        public int DailyWage { get; set; }

        [DataMember]
        public int UnpaidDays { get; set; }

        [DataMember]
        public long TraumaLeaveRemainingMs { get; set; }

        [DataMember]
        public int LifetimeSalesHandled { get; set; }

        [DataMember]
        public long LifetimeWagesPaid { get; set; }

        public bool IsOnTraumaLeave => TraumaLeaveRemainingMs > 0L;

        public ShopStaffMember Clone()
        {
            return new ShopStaffMember
            {
                Id = Id,
                Name = Name,
                PedModelName = PedModelName,
                Tier = Tier,
                Trait = Trait,
                Shift = Shift,
                DailyWage = DailyWage,
                UnpaidDays = UnpaidDays,
                TraumaLeaveRemainingMs = TraumaLeaveRemainingMs,
                LifetimeSalesHandled = LifetimeSalesHandled,
                LifetimeWagesPaid = LifetimeWagesPaid
            };
        }
    }

    [DataContract]
    public sealed class ShopStaffApplicant
    {
        [DataMember]
        public string Id { get; set; } = string.Empty;

        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public string PedModelName { get; set; } = ShopClerkPolicy.DefaultClerkModelName;

        [DataMember]
        public ShopStaffTier Tier { get; set; } = ShopStaffTier.Regular;

        [DataMember]
        public ShopStaffTrait Trait { get; set; } = ShopStaffTrait.None;

        [DataMember]
        public int HireFee { get; set; }

        [DataMember]
        public int DayWage { get; set; }

        [DataMember]
        public int NightWage { get; set; }

        [DataMember]
        public int LogisticsWage { get; set; }

        public int GetWageForShift(ShopStaffShift shift)
        {
            if (shift == ShopStaffShift.Night) return NightWage;
            if (shift == ShopStaffShift.Logistics) return LogisticsWage > 0 ? LogisticsWage : Math.Max(50, (int)Math.Round(DayWage * 0.85));
            return DayWage;
        }

        public ShopStaffApplicant Clone()
        {
            return new ShopStaffApplicant
            {
                Id = Id,
                Name = Name,
                PedModelName = PedModelName,
                Tier = Tier,
                Trait = Trait,
                HireFee = HireFee,
                DayWage = DayWage,
                NightWage = NightWage,
                LogisticsWage = LogisticsWage
            };
        }
    }

    /// <summary>
    /// Pure-C# rules, pricing, attribute scaling, and deterministic applicant generation
    /// for retail store cashier staff (Day 06:00-21:59 &amp; Night 22:00-05:59 shifts).
    /// </summary>
    public static class ShopStaffCatalog
    {
        public const int ApplicantPoolSize = 4;
        public const int ApplicantRefreshFee = 50;
        public const int MaxUnpaidDaysBeforeResign = 2;
        public const long ApplicantRefreshIntervalMs = 3L * PropertyLabels.InGameDayRealMs;
        public const long StandardTraumaLeaveMs = 2L * PropertyLabels.InGameDayRealMs;
        public const long VigilantTraumaLeaveMs = 1L * PropertyLabels.InGameDayRealMs;

        private static readonly string[] MaleFirstNames =
        {
            "Raka", "Budi", "Andre", "Kevin", "Fajar", "Tomi",
            "Hendra", "Yoga", "Bagas", "Dimas", "Rizky", "Reza",
            "Galih", "Bayu", "Ardi", "Ilham", "Satria", "Panji",
            "Gilang", "Farhan", "Marco", "Devon", "Carlos", "Nathan"
        };

        private static readonly string[] FemaleFirstNames =
        {
            "Dina", "Sari", "Maya", "Nadia", "Lina", "Rina",
            "Clara", "Sinta", "Dewi", "Ayu", "Putri", "Wulan",
            "Citra", "Indah", "Ratna", "Laras", "Hana", "Intan",
            "Nabila", "Mila", "Elena", "Sofia", "Bella", "Vanessa"
        };

        private static readonly string[] LastNames =
        {
            "Pratama", "Wijaya", "Santoso", "Kusuma", "Saputra", "Putri",
            "Hidayat", "Mahendra", "Nugroho", "Ramadhan", "Lestari", "Permana",
            "Setiawan", "Anggraini", "Kurniawan", "Utami", "Wibowo", "Gunawan",
            "Hartono", "Susanto", "Hakim", "Salim", "Morales", "Carter"
        };

        // Verified vanilla GTA V Legacy civilian/shopkeeper ped models split by gender.
        private static readonly string[] MaleStaffPedModels =
        {
            "mp_m_shopkeep_01",
            "a_m_y_hipster_01",
            "a_m_m_indian_01",
            "a_m_m_eastsa_02",
            "a_m_m_business_01",
            "a_m_y_skater_01"
        };

        private static readonly string[] FemaleStaffPedModels =
        {
            "a_f_y_business_01",
            "a_f_y_hipster_01",
            "a_f_y_indian_01",
            "a_f_m_downtown_01",
            "a_f_y_tourist_01",
            "a_f_y_fitness_01"
        };

        public static bool IsFemalePedModelName(string pedModelName)
        {
            if (string.IsNullOrWhiteSpace(pedModelName))
            {
                return false;
            }

            string lower = pedModelName.Trim().ToLowerInvariant();
            return lower.Contains("_f_");
        }

        public static bool? InferGenderIsFemaleFromName(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return null;
            }

            string trimmed = fullName.Trim();
            int spaceIdx = trimmed.IndexOf(' ');
            string firstName = spaceIdx > 0 ? trimmed.Substring(0, spaceIdx) : trimmed;

            for (int i = 0; i < FemaleFirstNames.Length; i++)
            {
                if (string.Equals(FemaleFirstNames[i], firstName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            for (int i = 0; i < MaleFirstNames.Length; i++)
            {
                if (string.Equals(MaleFirstNames[i], firstName, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return null;
        }

        public static string ResolveGenderMatchedPedModel(string fullName, string currentPedModelName)
        {
            bool? expectedFemale = InferGenderIsFemaleFromName(fullName);
            if (!expectedFemale.HasValue)
            {
                return string.IsNullOrWhiteSpace(currentPedModelName)
                    ? ShopClerkPolicy.DefaultClerkModelName
                    : currentPedModelName;
            }

            bool currentIsFemale = IsFemalePedModelName(currentPedModelName);
            if (!string.IsNullOrWhiteSpace(currentPedModelName) && currentIsFemale == expectedFemale.Value)
            {
                return currentPedModelName;
            }

            string[] pool = expectedFemale.Value ? FemaleStaffPedModels : MaleStaffPedModels;
            int hash = Math.Abs((fullName ?? string.Empty).GetHashCode());
            return pool[hash % pool.Length];
        }

        public static ShopStaffShift GetShiftForHour(int inGameHour)
        {
            int h = ((inGameHour % 24) + 24) % 24;
            return (h >= 22 || h < 6) ? ShopStaffShift.Night : ShopStaffShift.Day;
        }

        public static string ShiftLabel(ShopStaffShift shift)
        {
            if (shift == ShopStaffShift.Logistics) return "LOGISTIK & GUDANG";
            return shift == ShopStaffShift.Night ? "SHIFT MALAM (22:00-06:00)" : "SHIFT SIANG (06:00-22:00)";
        }

        public static string ShortShiftLabel(ShopStaffShift shift)
        {
            if (shift == ShopStaffShift.Logistics) return "LOGISTIK";
            return shift == ShopStaffShift.Night ? "MALAM" : "SIANG";
        }

        public static string TierLabel(ShopStaffTier tier)
        {
            switch (tier)
            {
                case ShopStaffTier.Senior: return "SENIOR";
                case ShopStaffTier.Regular: return "KASIR TETAP";
                default: return "MAGANG";
            }
        }

        public static string TraitLabel(ShopStaffTrait trait)
        {
            switch (trait)
            {
                case ShopStaffTrait.Friendly: return "Ramah";
                case ShopStaffTrait.NightOwl: return "Shift Malam";
                case ShopStaffTrait.Vigilant: return "Waspada";
                case ShopStaffTrait.Clumsy: return "Ceroboh";
                case ShopStaffTrait.FastScanner: return "Cepat Scan";
                default: return "Standar";
            }
        }

        public static string TraitSummary(ShopStaffTrait trait)
        {
            switch (trait)
            {
                case ShopStaffTrait.Friendly: return "+8% nilai belanja";
                case ShopStaffTrait.NightOwl: return "-25% gaji & +10% malam";
                case ShopStaffTrait.Vigilant: return "+20% aman, cuti singkat";
                case ShopStaffTrait.Clumsy: return "-15% gaji, risiko selisih";
                case ShopStaffTrait.FastScanner: return "+12% kecepatan layan";
                default: return "Kinerja seimbang";
            }
        }

        public static double GetTierStoreWageScale(ShopBusinessTier storeTier)
        {
            switch (storeTier)
            {
                case ShopBusinessTier.Tier3Urban: return 1.25;
                case ShopBusinessTier.Tier2Suburban: return 1.00;
                default: return 0.75;
            }
        }

        public static int ComputeHireFee(ShopStaffTier staffTier, ShopBusinessTier storeTier)
        {
            int baseFee;
            switch (staffTier)
            {
                case ShopStaffTier.Senior: baseFee = 650; break;
                case ShopStaffTier.Regular: baseFee = 350; break;
                default: baseFee = 150; break;
            }

            return Math.Max(50, (int)Math.Round(baseFee * GetTierStoreWageScale(storeTier)));
        }

        public static int ComputeDailyWage(
            ShopStaffTier staffTier,
            ShopStaffTrait trait,
            ShopStaffShift shift,
            ShopBusinessTier storeTier)
        {
            int baseWage;
            if (shift == ShopStaffShift.Night)
            {
                switch (staffTier)
                {
                    case ShopStaffTier.Senior: baseWage = 500; break;
                    case ShopStaffTier.Regular: baseWage = 290; break;
                    default: baseWage = 150; break;
                }
            }
            else if (shift == ShopStaffShift.Logistics)
            {
                switch (staffTier)
                {
                    case ShopStaffTier.Senior: baseWage = 360; break;
                    case ShopStaffTier.Regular: baseWage = 200; break;
                    default: baseWage = 100; break;
                }
            }
            else
            {
                switch (staffTier)
                {
                    case ShopStaffTier.Senior: baseWage = 420; break;
                    case ShopStaffTier.Regular: baseWage = 240; break;
                    default: baseWage = 120; break;
                }
            }

            double mult = GetTierStoreWageScale(storeTier);
            if (trait == ShopStaffTrait.NightOwl && shift == ShopStaffShift.Night)
            {
                mult *= 0.75;
            }
            else if (trait == ShopStaffTrait.Clumsy)
            {
                mult *= 0.85;
            }

            return Math.Max(50, (int)Math.Round(baseWage * mult));
        }

        /// <summary>
        /// Multiplier on passive customer arrival speed (higher = faster sales during peak/normal hours).
        /// </summary>
        public static double GetSalesEfficiencyMultiplier(ShopStaffMember staff, ShopStaffShift activeShift)
        {
            if (staff == null)
            {
                return 0.0;
            }

            double mult;
            switch (staff.Tier)
            {
                case ShopStaffTier.Senior: mult = 1.18; break;
                case ShopStaffTier.Regular: mult = 1.00; break;
                default: mult = 0.78; break;
            }

            if (staff.Trait == ShopStaffTrait.FastScanner)
            {
                mult *= 1.12;
            }
            else if (staff.Trait == ShopStaffTrait.NightOwl && activeShift == ShopStaffShift.Night)
            {
                mult *= 1.10;
            }

            return mult;
        }

        /// <summary>
        /// Multiplier on credited dollar value per transaction (incorporating Friendly tips and Apprentice/Clumsy register slippage).
        /// </summary>
        public static double GetSaleValueMultiplier(ShopStaffMember staff)
        {
            if (staff == null)
            {
                return 0.0;
            }

            double mult = 1.0;
            if (staff.Tier == ShopStaffTier.Apprentice)
            {
                mult *= 0.96; // 4% average register/change slippage for apprentices
            }
            else if (staff.Tier == ShopStaffTier.Regular)
            {
                mult *= 0.99;
            }

            if (staff.Trait == ShopStaffTrait.Friendly)
            {
                mult *= 1.08;
            }
            else if (staff.Trait == ShopStaffTrait.Clumsy)
            {
                mult *= 0.95;
            }

            return mult;
        }

        /// <summary>
        /// Fraction of thief safe loss prevented when this cashier is on duty (0.0 to 0.85).
        /// </summary>
        public static double GetThiefLossReductionFraction(ShopStaffMember staff)
        {
            if (staff == null)
            {
                return 0.0;
            }

            double reduction;
            switch (staff.Tier)
            {
                case ShopStaffTier.Senior: reduction = 0.65; break;
                case ShopStaffTier.Regular: reduction = 0.40; break;
                default: reduction = 0.15; break;
            }

            if (staff.Trait == ShopStaffTrait.Vigilant)
            {
                reduction += 0.20;
            }

            return Math.Max(0.0, Math.Min(0.85, reduction));
        }

        public static long GetLogisticsTripDurationMs(ShopStaffMember staff)
        {
            if (staff == null)
            {
                return 180000L;
            }

            long baseMs;
            switch (staff.Tier)
            {
                case ShopStaffTier.Senior: baseMs = 90000L; break;
                case ShopStaffTier.Regular: baseMs = 120000L; break;
                default: baseMs = 180000L; break;
            }

            double mult = 1.0;
            if (staff.Trait == ShopStaffTrait.FastScanner || staff.Trait == ShopStaffTrait.Vigilant)
            {
                mult = 0.85;
            }
            else if (staff.Trait == ShopStaffTrait.Clumsy)
            {
                mult = 1.20;
            }

            return Math.Max(30000L, (long)Math.Round(baseMs * mult));
        }

        public static float GetLogisticsMaxTripWeightKg(ShopStaffMember staff)
        {
            if (staff == null)
            {
                return 60f;
            }

            switch (staff.Tier)
            {
                case ShopStaffTier.Senior: return 160f;
                case ShopStaffTier.Regular: return 100f;
                default: return 60f;
            }
        }

        public static float GetLogisticsAutoFillTargetFraction(ShopStaffMember staff)
        {
            if (staff == null)
            {
                return 0.75f;
            }

            switch (staff.Tier)
            {
                case ShopStaffTier.Senior: return 1.00f;
                case ShopStaffTier.Regular: return 0.90f;
                default: return 0.75f;
            }
        }

        public static double GetLogisticsWholesaleDiscount(ShopStaffMember staff)
        {
            return staff != null && staff.Tier == ShopStaffTier.Senior ? 0.05 : 0.0;
        }

        public static long GetTraumaLeaveDurationMs(ShopStaffMember staff)
        {
            if (staff != null && staff.Trait == ShopStaffTrait.Vigilant)
            {
                return VigilantTraumaLeaveMs;
            }

            return StandardTraumaLeaveMs;
        }

        public static List<ShopStaffApplicant> GenerateApplicants(
            ShopBusinessTier storeTier,
            int seedCounter,
            Random rng = null)
        {
            var list = new List<ShopStaffApplicant>(ApplicantPoolSize);
            // Guarantee balanced pool: 1 Apprentice, 2 Regular, 1 Senior
            ShopStaffTier[] tiers =
            {
                ShopStaffTier.Apprentice,
                ShopStaffTier.Regular,
                ShopStaffTier.Regular,
                ShopStaffTier.Senior
            };

            ShopStaffTrait[] allTraits =
            {
                ShopStaffTrait.Friendly,
                ShopStaffTrait.NightOwl,
                ShopStaffTrait.Vigilant,
                ShopStaffTrait.Clumsy,
                ShopStaffTrait.FastScanner,
                ShopStaffTrait.None
            };

            int baseSeed = Math.Abs(seedCounter * 31 + (int)storeTier * 17);
            for (int i = 0; i < tiers.Length; i++)
            {
                ShopStaffTier tier = tiers[i];
                bool isFemale = rng != null ? (rng.Next(2) == 1) : (((baseSeed + i) & 1) == 1);
                string[] firstPool = isFemale ? FemaleFirstNames : MaleFirstNames;
                string[] modelPool = isFemale ? FemaleStaffPedModels : MaleStaffPedModels;

                int fIdx = rng != null ? rng.Next(firstPool.Length) : (baseSeed + i * 5) % firstPool.Length;
                int lIdx = rng != null ? rng.Next(LastNames.Length) : (baseSeed + i * 7 + 3) % LastNames.Length;
                int mIdx = rng != null ? rng.Next(modelPool.Length) : (baseSeed + i * 3) % modelPool.Length;
                int tIdx = rng != null ? rng.Next(allTraits.Length) : (baseSeed + i * 2) % allTraits.Length;

                ShopStaffTrait trait = allTraits[tIdx];
                // Senior cashiers should not roll Clumsy
                if (tier == ShopStaffTier.Senior && trait == ShopStaffTrait.Clumsy)
                {
                    trait = ShopStaffTrait.Vigilant;
                }

                list.Add(new ShopStaffApplicant
                {
                    Id = $"app_{baseSeed}_{i}",
                    Name = $"{firstPool[fIdx]} {LastNames[lIdx]}",
                    PedModelName = modelPool[mIdx],
                    Tier = tier,
                    Trait = trait,
                    HireFee = ComputeHireFee(tier, storeTier),
                    DayWage = ComputeDailyWage(tier, trait, ShopStaffShift.Day, storeTier),
                    NightWage = ComputeDailyWage(tier, trait, ShopStaffShift.Night, storeTier),
                    LogisticsWage = ComputeDailyWage(tier, trait, ShopStaffShift.Logistics, storeTier)
                });
            }

            return list;
        }
    }
}
