using Application.Interfaces.Attendances;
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

namespace CtcSalary.Tests
{
    /// <summary>Fixed 31-day divisor rule. Authored without a compiler - run `dotnet test` first.</summary>
    public class PayrollPolicyTests
    {
        [Fact]
        public void The_divisor_is_always_31() { PayrollPolicy.FixedDivisor.Should().Be(31); PayrollPolicy.Divisor.Should().Be(31m); }

        [Theory]
        [InlineData(0, 31000)]
        [InlineData(1, 30000)]
        [InlineData(2, 29000)]
        [InlineData(3, 28000)]
        public void Lop_days_reduce_a_31000_salary_by_1000_each(decimal lop, decimal expected) =>
            PayrollPolicy.Split(31000m, 0, lop).Payable.Should().Be(expected);

        [Fact]
        public void Daily_rate_is_monthly_over_31() => PayrollPolicy.DailyRate(31000m).Should().Be(1000m);

        [Fact]
        public void A_full_month_pays_the_complete_salary_even_when_it_does_not_divide_by_31()
        {
            PayrollPolicy.Split(10000m, 0, 0).Payable.Should().Be(10000m);
            PayrollPolicy.Split(10000m, 0, 1).Payable.Should().Be(9677.42m);
            PayrollPolicy.Split(10000m, 0, 1).LopDeduction.Should().Be(322.58m);
        }

        [Fact]
        public void Joining_or_exit_uses_31_minus_non_payable_days_and_lop_is_applied_once_on_top()
        {
            PayrollPolicy.EligibleDays(14).Should().Be(17);
            PayrollPolicy.Split(31000m, 14, 0).Payable.Should().Be(17000m);
            var s = PayrollPolicy.Split(31000m, 14, 2);
            s.JoiningExitDeduction.Should().Be(14000m);
            s.LopDeduction.Should().Be(2000m);
            s.Payable.Should().Be(15000m);
        }

        [Fact]
        public void Lop_can_never_exceed_the_eligible_days()
        {
            var s = PayrollPolicy.Split(31000m, 20, 40);
            s.Payable.Should().Be(0m);
            (s.JoiningExitDeduction + s.LopDeduction).Should().Be(31000m);
        }

        [Fact]
        public void Components_add_up_exactly_to_the_total_split()
        {
            var parts = new[] { 15500m, 6200m, 9300m };
            var payable = parts.Sum(p => PayrollPolicy.Split(p, 0, 0).Payable);
            payable.Should().Be(31000m);
        }
    }

    public class FixedDivisorSalaryServiceTests
    {
        private const string Tenant = "TEST-TENANT";

        private static (ApplicationDbContext Ctx, SalaryCalculationService Svc) New()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var tenant = new Mock<ITenantService>();
            tenant.Setup(x => x.GetTenantId()).Returns(Tenant);
            var ctx = new ApplicationDbContext(options, tenant.Object);
            return (ctx, new SalaryCalculationService(ctx, new Mock<IAttendancePolicyService>().Object));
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
        [InlineData(2026, 1, 31)]
        public async Task A_full_month_pays_31000_in_every_month_length(int y, int m, int daysInMonth)
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, y, m, 1, daysInMonth, AttendanceStatus.Present);
            var r = await svc.CalculateAsync("E1", y, m, Tenant);
            r.GrossSalary.Should().Be(31000m);
            r.TotalDaysInPeriod.Should().Be(31m);
            r.PayableDays.Should().Be(31m);
            r.LopDays.Should().Be(0m);
        }

        [Theory]
        [InlineData(1, 30000)]
        [InlineData(2, 29000)]
        [InlineData(3, 28000)]
        public async Task Unpaid_absence_days_reduce_salary_by_one_thirty_first_each(int absent, decimal expected)
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, 2026, 2, 1, 28 - absent, AttendanceStatus.Present);
            await Days(ctx, 2026, 2, 29 - absent, 28, AttendanceStatus.Absent);
            var r = await svc.CalculateAsync("E1", 2026, 2, Tenant);
            r.GrossSalary.Should().Be(expected);
            r.LopDays.Should().Be(absent);
            r.LopDeduction.Should().Be(absent * 1000m);
        }

        [Fact]
        public async Task Missing_punches_alone_never_create_lop()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1));
            await Days(ctx, 2026, 3, 1, 10, AttendanceStatus.Present); // rest of the month has no rows at all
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
            r.GrossSalary.Should().Be(30000m);
        }

        [Fact]
        public async Task A_mid_month_joiner_is_prorated_on_31_not_on_the_calendar_days()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2026, 2, 15));
            var r = await svc.CalculateAsync("E1", 2026, 2, Tenant);
            r.JoiningExitNonPayableDays.Should().Be(14m);
            r.EligibleDays.Should().Be(17m);
            r.GrossSalary.Should().Be(17000m);
        }

        [Fact]
        public async Task Deductions_stay_flat_and_net_is_gross_minus_deductions_with_lop_taken_only_from_earnings()
        {
            var (ctx, svc) = New(); await Setup(ctx, new DateTime(2025, 4, 1), deduction: 1800m);
            await Days(ctx, 2026, 2, 1, 27, AttendanceStatus.Present);
            await Days(ctx, 2026, 2, 28, 28, AttendanceStatus.Absent);
            var r = await svc.CalculateAsync("E1", 2026, 2, Tenant);
            r.GrossSalary.Should().Be(30000m);
            r.TotalDeductions.Should().Be(1800m);
            r.NetSalary.Should().Be(28200m);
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
