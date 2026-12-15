using Application.Interfaces.Attendances;
using Application.Interfaces.Taxation;
using Application.Services.PayrollService;
using Domain.Entities;
using Domain.Helper;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;
using static Domain.Enums.EnumExtensions;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>
    /// Calendar-days salary rule: divisor = days in the payroll month, LOP is deducted exactly once, total paid days = calendar days - LOP days.
    /// Authored without a compiler - run `dotnet test` first.
    /// </summary>
    public class CalendarDaysPolicyTests
    {
        [Theory]
        [InlineData(2026, 2, 28)]
        [InlineData(2028, 2, 29)]
        [InlineData(2026, 4, 30)]
        [InlineData(2026, 12, 31)]
        public void The_divisor_is_the_number_of_days_in_the_month(int y, int m, int expected) =>
            PayrollPolicy.CalendarDays(y, m).Should().Be(expected);

        [Theory]
        [InlineData(31000, 31, 1000)]
        [InlineData(28000, 28, 1000)]
        [InlineData(30000, 30, 1000)]
        public void Daily_rate_is_monthly_over_the_calendar_days(decimal monthly, int days, decimal expected) =>
            PayrollPolicy.DailyRate(monthly, days).Should().Be(expected);

        [Theory]
        [InlineData(28)]
        [InlineData(29)]
        [InlineData(30)]
        [InlineData(31)]
        public void Full_attendance_pays_100_percent_in_every_month_length(int days) =>
            PayrollPolicy.Split(31000m, 0, 0, days).Payable.Should().Be(31000m);

        [Fact]
        public void One_lop_day_in_a_31_day_month_deducts_one_thirty_first()
        {
            var s = PayrollPolicy.Split(31000m, 0, 1, 31);
            s.LopDeduction.Should().Be(1000m);
            s.Payable.Should().Be(30000m);
        }

        [Fact]
        public void February_uses_28_days_and_a_leap_february_uses_29()
        {
            PayrollPolicy.Split(31000m, 0, 1, 28).Payable.Should().Be(29892.86m);   // 31000 - 31000/28
            PayrollPolicy.Split(31000m, 0, 1, 29).Payable.Should().Be(29931.03m);   // 31000 - 31000/29
        }

        [Fact]
        public void December_2026_with_18_lop_days_pays_13_of_31_days()
        {
            // 62,345.85 x 13 / 31 = 26,145.03 (NOT 26,145.84).
            var s = PayrollPolicy.Split(62345.85m, 0, 18, 31);
            s.LopDeduction.Should().Be(36200.82m);
            s.Payable.Should().Be(26145.03m);
            PayrollPolicy.PaidDays(0, 18, 31).Should().Be(13m);
        }

        [Fact]
        public void The_payslip_components_are_each_prorated_and_add_up_with_their_lop_to_the_monthly_amount()
        {
            var parts = new[] { 33870.97m, 13548.39m, 3387.10m, 1935.48m, 9603.91m };
            var splits = parts.Select(p => PayrollPolicy.Split(p, 0, 18, 31)).ToList();
            for (var i = 0; i < parts.Length; i++)
                (splits[i].Payable + splits[i].LopDeduction).Should().Be(parts[i]);   // LOP taken exactly once per component
            splits.Sum(s => s.Payable).Should().Be(26145.04m);                          // per-component rounding (within 1 paisa of 26,145.03)
        }

        [Theory]
        [InlineData(2026, 2, 0, 28)]
        [InlineData(2028, 2, 3, 26)]
        [InlineData(2026, 4, 5, 25)]
        [InlineData(2026, 12, 18, 13)]
        public void Total_paid_days_is_calendar_days_minus_lop_days(int y, int m, int lop, int expected) =>
            PayrollPolicy.PaidDays(0, lop, PayrollPolicy.CalendarDays(y, m)).Should().Be(expected);

        [Fact]
        public void Zero_lop_pays_everything_and_all_days_on_lop_pays_nothing()
        {
            PayrollPolicy.Split(31000m, 0, 0, 31).Payable.Should().Be(31000m);
            PayrollPolicy.Split(31000m, 0, 31, 31).Payable.Should().Be(0m);
            PayrollPolicy.Split(31000m, 0, 40, 31).Payable.Should().Be(0m);   // LOP can never exceed the days
            PayrollPolicy.PaidDays(0, 40, 31).Should().Be(0m);
        }

        [Fact]
        public void A_joiner_is_prorated_on_the_calendar_days_of_that_month()
        {
            PayrollPolicy.EligibleDays(14, 28).Should().Be(14m);
            PayrollPolicy.Split(31000m, 14, 0, 28).Payable.Should().Be(15500m);
            var s = PayrollPolicy.Split(31000m, 14, 2, 28);
            s.JoiningExitDeduction.Should().Be(15500m);
            s.LopDeduction.Should().Be(2214.29m);
            s.Payable.Should().Be(13285.71m);
        }

        [Fact]
        public void Paid_weekly_offs_are_the_paid_days_that_are_neither_attended_nor_paid_leave()
        {
            PayrollPolicy.PaidWeeklyOffDays(13m, 7m, 0m).Should().Be(6m);    // December 2026 example
            PayrollPolicy.PaidWeeklyOffDays(31m, 25m, 2m).Should().Be(4m);
            PayrollPolicy.PaidWeeklyOffDays(5m, 7m, 0m).Should().Be(0m);     // never negative
        }

        [Theory]
        [InlineData(27)]
        [InlineData(32)]
        public void An_impossible_month_length_is_rejected_instead_of_silently_used(int days)
        {
            Action a = () => PayrollPolicy.Split(1000m, 0, 0, days);
            a.Should().Throw<ArgumentOutOfRangeException>();
        }

        [Theory]
        [InlineData(28, 0, 1)]
        [InlineData(29, 5, 3)]
        [InlineData(30, 10, 0)]
        [InlineData(31, 14, 2)]
        public void Joining_exit_deduction_plus_lop_deduction_plus_payable_always_equals_the_monthly_amount(int days, decimal joinExit, decimal lop)
        {
            var s = PayrollPolicy.Split(48123.77m, joinExit, lop, days);
            (s.Payable + s.JoiningExitDeduction + s.LopDeduction).Should().Be(48123.77m);
        }
    }

    public class CalendarDaysSalaryServiceTests
    {
        private const string Tenant = "TEST-TENANT";

        private static (ApplicationDbContext Ctx, SalaryCalculationService Svc) New(decimal? monthlyTds = null)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var tenant = new Mock<ITenantService>();
            tenant.Setup(x => x.GetTenantId()).Returns(Tenant);
            var ctx = new ApplicationDbContext(options, tenant.Object);
            ITaxComputationService? tax = null;
            if (monthlyTds.HasValue)
            {
                var m = new Mock<ITaxComputationService>();
                m.Setup(x => x.GetMonthlyTdsAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<string>())).ReturnsAsync(monthlyTds.Value);
                tax = m.Object;
            }
            return (ctx, new SalaryCalculationService(ctx, new Mock<IAttendancePolicyService>().Object, tax));
        }

        private static T Fill<T>(T e)
        {
            foreach (var p in typeof(T).GetProperties())
                if (p.PropertyType == typeof(string) && p.CanWrite && p.GetValue(e) == null) p.SetValue(e, "x");
            return e;
        }

        private static async Task Setup(ApplicationDbContext ctx, DateTime joining, decimal basic = 15500m, decimal hra = 15500m, decimal deduction = 0m)
        {
            ctx.Employees.Add(Fill(new Employee { Id = "E1", TenantId = Tenant, EmployeeCode = "E1", FirstName = "A", LastName = "B", JoiningDate = joining, CreatedBy = "t" }));
            var c1 = Fill(new SalaryComponent { Id = "C1", TenantId = Tenant, Name = "Basic", Code = "BASIC", ComponentType = SalaryComponentType.Earning, CreatedBy = "t" });
            var c2 = Fill(new SalaryComponent { Id = "C2", TenantId = Tenant, Name = "HRA", Code = "HRA", ComponentType = SalaryComponentType.Earning, CreatedBy = "t" });
            var c3 = Fill(new SalaryComponent { Id = "C3", TenantId = Tenant, Name = "PF", Code = "PF", ComponentType = SalaryComponentType.Deduction, CreatedBy = "t" });
            ctx.SalaryComponents.AddRange(c1, c2, c3);
            var ss = Fill(new SalaryStructure { Id = "S1", TenantId = Tenant, EmployeeId = "E1", EffectiveFrom = new DateTime(2025, 1, 1), CreatedBy = "t",
                SalaryDetails = new List<SalaryDetail>
                {
                    Fill(new SalaryDetail { Id = "D1", TenantId = Tenant, SalaryStructureId = "S1", SalaryComponentId = "C1", Amount = basic, CreatedBy = "t" }),
                    Fill(new SalaryDetail { Id = "D2", TenantId = Tenant, SalaryStructureId = "S1", SalaryComponentId = "C2", Amount = hra, CreatedBy = "t" }),
                    Fill(new SalaryDetail { Id = "D3", TenantId = Tenant, SalaryStructureId = "S1", SalaryComponentId = "C3", Amount = deduction, CreatedBy = "t" })
                } });
            ctx.SalaryStructures.Add(ss);
            await ctx.SaveChangesAsync();
        }

        private static async Task Days(ApplicationDbContext ctx, int year, int month, int from, int to, AttendanceStatus status)
        {
            for (var d = from; d <= to; d++)
                ctx.Attendances.Add(Fill(new Attendance { Id = $"A{year}{month}{d}{status}", TenantId = Tenant, EmployeeId = "E1", Date = new DateTime(year, month, d), Status = status, CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
        }

        [Theory]
        [InlineData(2026, 2, 28)]
        [InlineData(2028, 2, 29)]
        [InlineData(2026, 4, 30)]
        [InlineData(2026, 12, 31)]
        public async Task A_full_month_pays_100_percent_and_the_divisor_is_that_months_calendar_days(int y, int m, int daysInMonth)
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, y, m, 1, daysInMonth, AttendanceStatus.Present);
            var r = await svc.CalculateAsync("E1", y, m, Tenant);
            r.GrossSalary.Should().Be(31000m);
            r.TotalDaysInPeriod.Should().Be(daysInMonth);
            r.CalendarDays.Should().Be(daysInMonth);
            r.PayableDays.Should().Be(daysInMonth);
            r.LopDays.Should().Be(0m);
            r.ProrationBasisUsed.Should().Be((int)SalaryProrationBasis.CalendarDays);
            r.FormulaVersion.Should().Be(PayrollPolicy.FormulaVersion);
        }

        [Theory]
        [InlineData(2026, 2, 28, 29892.86, 1107.14)]
        [InlineData(2028, 2, 29, 29931.04, 1068.96)]
        [InlineData(2026, 4, 30, 29966.66, 1033.34)]
        [InlineData(2026, 12, 31, 30000.00, 1000.00)]
        public async Task One_lop_day_is_deducted_as_one_calendar_day_of_that_month(int y, int m, int daysInMonth, double gross, double lopDeduction)
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, y, m, 1, daysInMonth - 1, AttendanceStatus.Present);
            await Days(ctx, y, m, daysInMonth, daysInMonth, AttendanceStatus.Absent);
            var r = await svc.CalculateAsync("E1", y, m, Tenant);
            r.LopDays.Should().Be(1m);
            r.PayableDays.Should().Be(daysInMonth - 1);
            r.GrossSalary.Should().Be((decimal)gross);
            r.LopDeduction.Should().Be((decimal)lopDeduction);
            (r.GrossSalary + r.LopDeduction).Should().Be(r.MonthlySalary);   // LOP taken exactly once
        }

        [Fact]
        public async Task December_2026_with_sundays_and_alternate_saturdays_off_and_18_lop_days()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1), deduction: 1800m);
            var weekOffs = new[] { 6, 13, 20, 27, 12, 26 };            // 4 Sundays + 2 alternate Saturdays
            foreach (var d in weekOffs) await Days(ctx, 2026, 12, d, d, AttendanceStatus.WeekOff);
            var working = Enumerable.Range(1, 31).Where(d => !weekOffs.Contains(d)).ToList();   // 25 scheduled working days
            working.Count.Should().Be(25);
            foreach (var d in working.Take(7)) await Days(ctx, 2026, 12, d, d, AttendanceStatus.Present);
            foreach (var d in working.Skip(7)) await Days(ctx, 2026, 12, d, d, AttendanceStatus.Absent);

            var r = await svc.CalculateAsync("E1", 2026, 12, Tenant);

            r.TotalDaysInPeriod.Should().Be(31m);
            r.PresentDays.Should().Be(7m);
            r.LopDays.Should().Be(18m);
            r.PayableDays.Should().Be(13m);                              // calendar days - LOP days
            PayrollPolicy.PaidWeeklyOffDays(r.PayableDays, r.PresentDays, r.PaidLeaveDays).Should().Be(6m);
            r.GrossSalary.Should().Be(13000m);                           // 31000 x 13 / 31
            r.LopDeduction.Should().Be(18000m);
            r.TotalDeductions.Should().Be(1800m);                        // statutory-style deductions stay flat
            r.NetSalary.Should().Be(r.GrossSalary - r.TotalDeductions);  // net reconciles
            r.NetSalary.Should().Be(11200m);
        }

        [Fact]
        public async Task Monthly_tds_from_the_taxation_module_is_deducted_as_a_flat_line_and_net_reconciles()
        {
            var (ctx, svc) = New(1500m); await Setup(ctx, new DateTime(2025, 4, 1), deduction: 1800m);
            ctx.SalaryComponents.Add(Fill(new SalaryComponent { Id = "C9", TenantId = Tenant, Name = "TDS", Code = "TDS", ComponentType = SalaryComponentType.Deduction, CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
            await Days(ctx, 2026, 3, 1, 31, AttendanceStatus.Present);
            var r = await svc.CalculateAsync("E1", 2026, 3, Tenant);
            r.GrossSalary.Should().Be(31000m);
            r.TotalDeductions.Should().Be(3300m);                         // 1800 existing + 1500 TDS
            r.NetSalary.Should().Be(27700m);
            r.Lines.Should().Contain(l => l.SalaryComponentId == "C9" && l.FullAmount == 1500m);
        }

        [Fact]
        public async Task Tds_is_not_deducted_when_no_tds_component_exists_and_a_warning_is_raised()
        {
            var (ctx, svc) = New(1500m); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, 2026, 3, 1, 31, AttendanceStatus.Present);
            var r = await svc.CalculateAsync("E1", 2026, 3, Tenant);
            r.TotalDeductions.Should().Be(0m);
            r.Warnings.Should().Contain(w => w.Contains("TDS"));
        }

        [Fact]
        public async Task Tds_can_never_take_the_net_pay_below_zero()
        {
            var (ctx, svc) = New(50000m); await Setup(ctx, new DateTime(2025, 4, 1));
            ctx.SalaryComponents.Add(Fill(new SalaryComponent { Id = "C9", TenantId = Tenant, Name = "TDS", Code = "TDS", ComponentType = SalaryComponentType.Deduction, CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
            await Days(ctx, 2026, 3, 1, 31, AttendanceStatus.Present);
            var r = await svc.CalculateAsync("E1", 2026, 3, Tenant);
            r.NetSalary.Should().Be(0m);
            r.Warnings.Should().Contain(w => w.Contains("reduced"));
        }

        [Fact]
        public async Task Missing_punches_alone_never_create_lop()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, 2026, 3, 1, 10, AttendanceStatus.Present);   // rest of the month has no rows at all
            var r = await svc.CalculateAsync("E1", 2026, 3, Tenant);
            r.GrossSalary.Should().Be(31000m);
            r.LopDays.Should().Be(0m);
        }

        [Fact]
        public async Task Approved_paid_leave_does_not_reduce_salary_and_pending_leave_is_not_lop()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            ctx.LeaveTypes.Add(Fill(new LeaveType { Id = "LT1", TenantId = Tenant, IsPaid = true, CreatedBy = "t" }));
            ctx.LeaveTypes.Add(Fill(new LeaveType { Id = "LT2", TenantId = Tenant, IsPaid = false, CreatedBy = "t" }));
            ctx.LeaveApplications.Add(Fill(new LeaveApplication { Id = "L1", TenantId = Tenant, EmployeeId = "E1", LeaveTypeId = "LT1", FromDate = new DateTime(2026, 4, 6), ToDate = new DateTime(2026, 4, 8), TotalDays = 3, Status = ApprovalStatus.Approved, CreatedBy = "t" }));
            ctx.LeaveApplications.Add(Fill(new LeaveApplication { Id = "L2", TenantId = Tenant, EmployeeId = "E1", LeaveTypeId = "LT2", FromDate = new DateTime(2026, 4, 20), ToDate = new DateTime(2026, 4, 21), TotalDays = 2, Status = ApprovalStatus.Pending, CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
            await Days(ctx, 2026, 4, 1, 5, AttendanceStatus.Present);
            var r = await svc.CalculateAsync("E1", 2026, 4, Tenant);
            r.GrossSalary.Should().Be(31000m);
            r.PaidLeaveDays.Should().Be(3m);
            r.PayableDays.Should().Be(30m);
            r.Warnings.Should().Contain(w => w.Contains("pending"));
        }

        [Fact]
        public async Task The_same_absence_as_approved_unpaid_leave_and_as_an_absent_row_is_deducted_once()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            ctx.LeaveTypes.Add(Fill(new LeaveType { Id = "LT2", TenantId = Tenant, IsPaid = false, CreatedBy = "t" }));
            ctx.LeaveApplications.Add(Fill(new LeaveApplication { Id = "L2", TenantId = Tenant, EmployeeId = "E1", LeaveTypeId = "LT2", FromDate = new DateTime(2026, 5, 11), ToDate = new DateTime(2026, 5, 11), TotalDays = 1, Status = ApprovalStatus.Approved, CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
            await Days(ctx, 2026, 5, 11, 11, AttendanceStatus.Absent);
            var r = await svc.CalculateAsync("E1", 2026, 5, Tenant);
            r.LopDays.Should().Be(1m);
            r.GrossSalary.Should().Be(30000m);   // May has 31 days: 31000 - 31000/31
        }

        [Fact]
        public async Task A_mid_month_joiner_is_prorated_on_the_calendar_days_of_that_month()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2026, 2, 15));
            var r = await svc.CalculateAsync("E1", 2026, 2, Tenant);
            r.TotalDaysInPeriod.Should().Be(28m);
            r.JoiningExitNonPayableDays.Should().Be(14m);
            r.EligibleDays.Should().Be(14m);
            r.GrossSalary.Should().Be(15500m);   // 31000 x 14 / 28
        }

        [Fact]
        public async Task Recalculating_gives_identical_results_so_a_draft_rerun_cannot_double_deduct()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, 2026, 2, 1, 26, AttendanceStatus.Present);
            await Days(ctx, 2026, 2, 27, 28, AttendanceStatus.Absent);
            var a = await svc.CalculateAsync("E1", 2026, 2, Tenant);
            var b = await svc.CalculateAsync("E1", 2026, 2, Tenant);
            b.GrossSalary.Should().Be(a.GrossSalary);
            b.LopDeduction.Should().Be(a.LopDeduction);
        }
    }
}
