using System;
using System.Collections.Generic;
using EvoV.Interiors;
using EvoV.Inventory;

namespace EvoV.Shops
{
    public sealed partial class ShopBusinessService
    {
        // =========================================================================
        // CASHIER STAFF MANAGEMENT, PAYROLL & TRAUMA RECOVERY
        // =========================================================================

        public ShopStaffMember GetAssignedStaff(string storeId, ShopStaffShift shift)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return null;
            }

            if (shift == ShopStaffShift.Night) return rec.NightStaff;
            if (shift == ShopStaffShift.Logistics) return rec.LogisticsStaff;
            return rec.DayStaff;
        }

        public ShopStaffMember GetActiveStaffForHour(string storeId, int inGameHour)
        {
            ShopStaffShift shift = ShopStaffCatalog.GetShiftForHour(inGameHour);
            ShopStaffMember staff = GetAssignedStaff(storeId, shift);
            if (staff == null || staff.IsOnTraumaLeave)
            {
                return null;
            }

            return staff;
        }

        public bool HasActiveCashierAtHour(string storeId, int inGameHour)
        {
            return GetActiveStaffForHour(storeId, inGameHour) != null;
        }

        public int GetAssignedStaffCount(string storeId)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return 0;
            }

            int count = 0;
            if (rec.DayStaff != null) count++;
            if (rec.NightStaff != null) count++;
            if (rec.LogisticsStaff != null) count++;
            return count;
        }

        public int GetTotalDailyWages(string storeId)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return 0;
            }

            int total = 0;
            if (rec.DayStaff != null) total += Math.Max(0, rec.DayStaff.DailyWage);
            if (rec.NightStaff != null) total += Math.Max(0, rec.NightStaff.DailyWage);
            if (rec.LogisticsStaff != null) total += Math.Max(0, rec.LogisticsStaff.DailyWage);
            return total;
        }

        public IReadOnlyList<ShopStaffApplicant> GetApplicants(string storeId, Random rng = null)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return Array.Empty<ShopStaffApplicant>();
            }

            if (rec.Applicants == null || rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                IsDirty = true;
            }

            return rec.Applicants;
        }

        public bool TryRefreshApplicants(
            string storeId,
            int availableBank,
            Func<int, string, bool> debitBank,
            Random rng,
            out string message)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            int fee = ShopStaffCatalog.ApplicantRefreshFee;
            if (availableBank < fee)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${fee:N0} untuk iklan lowongan).";
                return false;
            }

            if (debitBank == null || !debitBank(fee, $"Iklan Lowongan {storeId}"))
            {
                message = "Pembayaran iklan lowongan gagal diproses.";
                return false;
            }

            rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
            rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
            IsDirty = true;
            message = $"Daftar pelamar baru tersedia (-${fee:N0}).";
            return true;
        }

        public bool TryHireApplicant(
            string storeId,
            string applicantId,
            ShopStaffShift shift,
            int availableBank,
            Func<int, string, bool> debitBank,
            out string message)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            ShopStaffMember existing = GetAssignedStaff(spec.StoreId, shift);
            if (existing != null)
            {
                message = $"Slot {ShopStaffCatalog.ShortShiftLabel(shift)} sudah terisi oleh {existing.Name}. Pecat dulu sebelum merekrut baru.";
                return false;
            }

            if (rec.Applicants == null || rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, null);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
            }

            int idx = -1;
            for (int i = 0; i < rec.Applicants.Count; i++)
            {
                if (rec.Applicants[i] != null && string.Equals(rec.Applicants[i].Id, applicantId, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }

            if (idx < 0)
            {
                message = "Pelamar tidak ditemukan di daftar saat ini.";
                return false;
            }

            ShopStaffApplicant app = rec.Applicants[idx];
            int fee = Math.Max(0, app.HireFee);
            if (availableBank < fee)
            {
                message = $"Saldo Maze Bank tidak cukup (biaya rekrut ${fee:N0}).";
                return false;
            }

            if (fee > 0 && (debitBank == null || !debitBank(fee, $"Rekrut Kasir {app.Name}")))
            {
                message = "Pembayaran biaya rekrut gagal diproses.";
                return false;
            }

            int wage = app.GetWageForShift(shift);
            var hired = new ShopStaffMember
            {
                Id = app.Id,
                Name = app.Name,
                PedModelName = ShopStaffCatalog.ResolveGenderMatchedPedModel(app.Name, app.PedModelName),
                Tier = app.Tier,
                Trait = app.Trait,
                Shift = shift,
                DailyWage = wage,
                UnpaidDays = 0,
                TraumaLeaveRemainingMs = 0L,
                LifetimeSalesHandled = 0,
                LifetimeWagesPaid = 0L
            };

            if (shift == ShopStaffShift.Night)
            {
                rec.NightStaff = hired;
            }
            else if (shift == ShopStaffShift.Logistics)
            {
                rec.LogisticsStaff = hired;
                rec.AutoRestockEnabled = true;
            }
            else
            {
                rec.DayStaff = hired;
            }

            rec.Applicants.RemoveAt(idx);
            if (rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, null);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
            }

            IsDirty = true;
            message = $"{hired.Name} ({ShopStaffCatalog.TierLabel(hired.Tier)}) direkrut ke Shift {ShopStaffCatalog.ShortShiftLabel(shift)} (${wage:N0}/hari).";
            return true;
        }

        public bool TryFireStaff(string storeId, ShopStaffShift shift, out string message)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            ShopStaffMember target = GetAssignedStaff(storeId, shift);
            if (target == null)
            {
                message = $"Slot {ShopStaffCatalog.ShortShiftLabel(shift)} sudah kosong.";
                return false;
            }

            if (shift == ShopStaffShift.Logistics && rec.LogisticsTripRemainingMs > 0L)
            {
                message = $"{target.Name} sedang dalam perjalanan belanja stok. Tunggu pengiriman selesai dulu sebelum memberhentikan.";
                return false;
            }

            string name = target.Name;
            if (shift == ShopStaffShift.Night)
            {
                rec.NightStaff = null;
            }
            else if (shift == ShopStaffShift.Logistics)
            {
                rec.LogisticsStaff = null;
                rec.LogisticsTripRemainingMs = 0L;
                rec.LogisticsTripTotalMs = 0L;
                rec.PendingLogisticsCargo?.Clear();
                rec.PendingLogisticsCost = 0;
                rec.PendingLogisticsWasAuto = false;
            }
            else
            {
                rec.DayStaff = null;
            }

            IsDirty = true;
            message = $"{name} diberhentikan dari {ShopStaffCatalog.ShortShiftLabel(shift)}.";
            return true;
        }

        public bool ApplyStaffTraumaLeave(string storeId, int inGameHour, List<ShopBusinessTickEvent> outEvents = null)
        {
            ShopStaffMember duty = GetActiveStaffForHour(storeId, inGameHour);
            if (duty == null)
            {
                return false;
            }

            duty.TraumaLeaveRemainingMs = ShopStaffCatalog.GetTraumaLeaveDurationMs(duty);
            IsDirty = true;
            int days = (int)Math.Max(1, Math.Round(duty.TraumaLeaveRemainingMs / (double)PropertyLabels.InGameDayRealMs));
            outEvents?.Add(new ShopBusinessTickEvent(
                storeId,
                ShopBusinessTickEventKind.StaffTraumaLeaveStarted,
                days,
                $"{duty.Name} (Shift {ShopStaffCatalog.ShortShiftLabel(duty.Shift)})"));
            return true;
        }

        private void AdvanceStaffRecovery(ShopBusinessRecord rec, long deltaMs, List<ShopBusinessTickEvent> outEvents)
        {
            AdvanceSingleStaffRecovery(rec.StoreId, rec.DayStaff, deltaMs, outEvents);
            AdvanceSingleStaffRecovery(rec.StoreId, rec.NightStaff, deltaMs, outEvents);
            AdvanceSingleStaffRecovery(rec.StoreId, rec.LogisticsStaff, deltaMs, outEvents);
        }

        private void AdvanceSingleStaffRecovery(string storeId, ShopStaffMember staff, long deltaMs, List<ShopBusinessTickEvent> outEvents)
        {
            if (staff == null || staff.TraumaLeaveRemainingMs <= 0L)
            {
                return;
            }

            staff.TraumaLeaveRemainingMs = Math.Max(0L, staff.TraumaLeaveRemainingMs - deltaMs);
            IsDirty = true;
            if (staff.TraumaLeaveRemainingMs <= 0L)
            {
                outEvents?.Add(new ShopBusinessTickEvent(
                    storeId,
                    ShopBusinessTickEventKind.StaffTraumaLeaveEnded,
                    0,
                    $"{staff.Name} (Shift {ShopStaffCatalog.ShortShiftLabel(staff.Shift)})"));
            }
        }

        private void AdvanceApplicantRefresh(ShopBusinessRecord rec, ShopBusinessSpec spec, long deltaMs, Random rng)
        {
            if (rec.Applicants == null || rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                IsDirty = true;
                return;
            }

            if (rec.ApplicantRefreshRemainingMs <= 0L)
            {
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                return;
            }

            rec.ApplicantRefreshRemainingMs -= deltaMs;
            if (rec.ApplicantRefreshRemainingMs <= 0L)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                IsDirty = true;
            }
        }

        private void AdvanceDailyPayroll(
            ShopBusinessRecord rec,
            ShopBusinessSpec spec,
            long deltaMs,
            Func<int, string, bool> debitBankForPayroll,
            List<ShopBusinessTickEvent> outEvents)
        {
            if (rec.DayStaff == null && rec.NightStaff == null && rec.LogisticsStaff == null)
            {
                rec.PayrollAccumMs = 0L;
                return;
            }

            rec.PayrollAccumMs += deltaMs;
            int safety = 0;
            while (rec.PayrollAccumMs >= PropertyLabels.InGameDayRealMs && safety++ < 14)
            {
                rec.PayrollAccumMs -= PropertyLabels.InGameDayRealMs;
                PaySingleStaffDailyWage(rec, ShopStaffShift.Day, debitBankForPayroll, outEvents);
                PaySingleStaffDailyWage(rec, ShopStaffShift.Night, debitBankForPayroll, outEvents);
                PaySingleStaffDailyWage(rec, ShopStaffShift.Logistics, debitBankForPayroll, outEvents);
            }
        }

        private void PaySingleStaffDailyWage(
            ShopBusinessRecord rec,
            ShopStaffShift shift,
            Func<int, string, bool> debitBankForPayroll,
            List<ShopBusinessTickEvent> outEvents)
        {
            ShopStaffMember staff = shift == ShopStaffShift.Night
                ? rec.NightStaff
                : (shift == ShopStaffShift.Logistics ? rec.LogisticsStaff : rec.DayStaff);
            if (staff == null || staff.IsOnTraumaLeave)
            {
                return;
            }

            int wage = Math.Max(0, staff.DailyWage);
            if (wage <= 0)
            {
                return;
            }

            bool paid = false;
            if (rec.SafeCash >= wage)
            {
                rec.SafeCash -= wage;
                rec.SentSafeFullAlert = false;
                paid = true;
            }
            else
            {
                int fromSafe = Math.Max(0, rec.SafeCash);
                int remaining = wage - fromSafe;
                if (debitBankForPayroll != null && debitBankForPayroll(remaining, $"Gaji Kasir {staff.Name} ({rec.StoreId})"))
                {
                    rec.SafeCash -= fromSafe;
                    rec.SentSafeFullAlert = false;
                    paid = true;
                }
            }

            if (paid)
            {
                staff.UnpaidDays = 0;
                staff.LifetimeWagesPaid += wage;
                rec.LifetimeWagesPaid += wage;
                IsDirty = true;
                return;
            }

            staff.UnpaidDays++;
            IsDirty = true;
            string detail = $"{staff.Name} (Shift {ShopStaffCatalog.ShortShiftLabel(shift)})";
            if (staff.UnpaidDays >= ShopStaffCatalog.MaxUnpaidDaysBeforeResign)
            {
                if (shift == ShopStaffShift.Night)
                {
                    rec.NightStaff = null;
                }
                else if (shift == ShopStaffShift.Logistics)
                {
                    int pendingRefund = Math.Max(0, rec.PendingLogisticsCost);
                    if (pendingRefund > 0)
                    {
                        long nextSafe = (long)rec.SafeCash + pendingRefund;
                        rec.SafeCash = nextSafe > int.MaxValue ? int.MaxValue : (int)nextSafe;
                        rec.LifetimeRestockCost = Math.Max(0, rec.LifetimeRestockCost - pendingRefund);
                        rec.SentSafeFullAlert = false;
                    }

                    rec.LogisticsStaff = null;
                    rec.LogisticsTripRemainingMs = 0L;
                    rec.LogisticsTripTotalMs = 0L;
                    rec.PendingLogisticsCargo?.Clear();
                    rec.PendingLogisticsCost = 0;
                    rec.PendingLogisticsWasAuto = false;
                }
                else
                {
                    rec.DayStaff = null;
                }

                outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.StaffResigned, wage, detail));
            }
            else
            {
                outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.StaffPayrollUnpaid, wage, detail));
            }
        }

        private static void NormalizeStaffMember(ShopStaffMember staff, ShopStaffShift expectedShift, ShopBusinessTier storeTier)
        {
            if (staff == null)
            {
                return;
            }

            staff.Shift = expectedShift;
            if (string.IsNullOrWhiteSpace(staff.Name))
            {
                staff.Name = "Kasir Toko";
            }

            if (string.IsNullOrWhiteSpace(staff.PedModelName))
            {
                staff.PedModelName = ShopClerkPolicy.DefaultClerkModelName;
            }

            staff.PedModelName = ShopStaffCatalog.ResolveGenderMatchedPedModel(staff.Name, staff.PedModelName);

            if (staff.DailyWage <= 0)
            {
                staff.DailyWage = ShopStaffCatalog.ComputeDailyWage(staff.Tier, staff.Trait, expectedShift, storeTier);
            }

            staff.UnpaidDays = Math.Max(0, staff.UnpaidDays);
            staff.TraumaLeaveRemainingMs = Math.Max(0L, staff.TraumaLeaveRemainingMs);
            staff.LifetimeSalesHandled = Math.Max(0, staff.LifetimeSalesHandled);
            staff.LifetimeWagesPaid = Math.Max(0L, staff.LifetimeWagesPaid);
        }
    }
}
