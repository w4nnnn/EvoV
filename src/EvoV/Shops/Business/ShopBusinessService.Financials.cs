using System;
using EvoV.Interiors;

namespace EvoV.Shops
{
    public sealed partial class ShopBusinessService
    {
        public ShopBusinessFinancialSnapshot GetFinancialSnapshot(string storeId)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            if (spec == null)
            {
                return default;
            }

            ShopBusinessRecord rec = GetRecord(spec.StoreId);
            bool isOwned = rec != null && rec.IsOwned;
            bool isLeased = rec != null && !rec.IsOwned && rec.RemainingLeaseMs > 0;

            double dayEff = (rec?.DayStaff != null && !rec.DayStaff.IsOnTraumaLeave)
                ? ShopStaffCatalog.GetSalesEfficiencyMultiplier(rec.DayStaff, ShopStaffShift.Day)
                : 0.0;
            double nightEff = (rec?.NightStaff != null && !rec.NightStaff.IsOnTraumaLeave)
                ? ShopStaffCatalog.GetSalesEfficiencyMultiplier(rec.NightStaff, ShopStaffShift.Night)
                : 0.0;
            double weightedEff = (dayEff * 16.0 + nightEff * 8.0) / 24.0;

            double cyclesPerDay = weightedEff > 0.0 && spec.StockCycleInGameDays > 0.0
                ? (weightedEff / spec.StockCycleInGameDays)
                : 0.0;

            int cycleGross = spec.GrossRevenuePerCycle;
            int cycleEffective = spec.GetEffectiveRevenuePerCycle(isOwned);
            int cycleFranchise = Math.Max(0, cycleGross - cycleEffective);
            int cycleRestock = spec.RestockFullCost;

            int estDailyGross = (int)Math.Round(cycleGross * cyclesPerDay);
            int estDailyFranchise = isOwned ? 0 : (int)Math.Round(cycleFranchise * cyclesPerDay);
            int estDailyEffective = estDailyGross - estDailyFranchise;
            int estDailyRestock = (int)Math.Round(cycleRestock * cyclesPerDay);
            int estDailyCourierSurcharge = (int)Math.Round(Math.Max(50.0, cycleRestock * 0.15) * cyclesPerDay);

            int dailyWages = GetTotalDailyWages(spec.StoreId);
            int dailyLeaseAmortized = isLeased
                ? (int)Math.Round(spec.WeeklyLeasePrice / (double)ShopBusinessSpec.DefaultLeaseDays)
                : 0;

            int estDailyOperatingNet = estDailyEffective - estDailyRestock - dailyWages;
            int estDailyNetProfit = estDailyOperatingNet - dailyLeaseAmortized;

            double netMarginPercent = estDailyGross > 0
                ? (estDailyNetProfit * 100.0 / estDailyGross)
                : (estDailyNetProfit < 0 ? -100.0 : 0.0);

            int cycleWages = 0;
            int cycleLease = 0;
            int cycleNet = 0;
            if (cyclesPerDay > 0.0)
            {
                double daysPerActiveCycle = 1.0 / cyclesPerDay;
                cycleWages = (int)Math.Round(dailyWages * daysPerActiveCycle);
                cycleLease = (int)Math.Round(dailyLeaseAmortized * daysPerActiveCycle);
                cycleNet = cycleEffective - cycleRestock - cycleWages - cycleLease;
            }

            long lifetimeRev = rec != null ? Math.Max(0L, rec.LifetimeRevenue) : 0L;
            long lifetimeRestock = rec != null ? Math.Max(0L, rec.LifetimeRestockCost) : 0L;
            long lifetimeWages = rec != null ? Math.Max(0L, rec.LifetimeWagesPaid) : 0L;
            long lifetimeLeaseBuy = rec != null ? Math.Max(0L, rec.LifetimeLeaseAndBuyCost) : 0L;
            long lifetimeTheft = rec != null ? Math.Max(0L, rec.LifetimeTheftLoss) : 0L;

            long lifetimeOpsExp = lifetimeRestock + lifetimeWages + lifetimeTheft;
            long lifetimeOpsProfit = lifetimeRev - lifetimeOpsExp;
            long lifetimeNetCashflow = lifetimeOpsProfit - lifetimeLeaseBuy;
            double roiPercent = lifetimeLeaseBuy > 0L
                ? Math.Max(0.0, (lifetimeOpsProfit * 100.0) / lifetimeLeaseBuy)
                : 0.0;

            return new ShopBusinessFinancialSnapshot(
                isOwned,
                isLeased,
                weightedEff,
                spec.StockCycleInGameDays,
                estDailyGross,
                estDailyFranchise,
                estDailyEffective,
                estDailyRestock,
                estDailyCourierSurcharge,
                dailyWages,
                dailyLeaseAmortized,
                estDailyOperatingNet,
                estDailyNetProfit,
                netMarginPercent,
                cycleGross,
                cycleFranchise,
                cycleRestock,
                cycleWages,
                cycleLease,
                cycleNet,
                lifetimeRev,
                lifetimeRestock,
                lifetimeWages,
                lifetimeLeaseBuy,
                lifetimeTheft,
                lifetimeOpsExp,
                lifetimeOpsProfit,
                lifetimeNetCashflow,
                roiPercent);
        }

        public static string FormatCycleSpeed(double inGameDays)
        {
            if (inGameDays < 1.0)
            {
                int hours = Math.Max(1, (int)Math.Round(inGameDays * 24.0));
                return $"{hours} Jam/Siklus";
            }

            return $"{inGameDays:0.0} Hari/Siklus";
        }

        public static string FormatRemainingLease(long remainingMs)
        {
            if (remainingMs <= 0)
            {
                return "Habis";
            }

            double days = remainingMs / (double)PropertyLabels.InGameDayRealMs;
            if (days >= 1.0)
            {
                return $"{days:0.0} Hari";
            }

            int hours = Math.Max(1, (int)Math.Ceiling(remainingMs / (double)PropertyLabels.InGameHourRealMs));
            return $"{hours} Jam";
        }
    }
}
