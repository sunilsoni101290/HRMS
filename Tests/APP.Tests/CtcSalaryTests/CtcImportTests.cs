using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Application.Services.PayrollService;
using Domain.Entities;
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
    /// <summary>Excel import / export server logic. Authored without a compiler: run `dotnet test` first.</summary>
    public class CtcImportTests
    {
        private const string Tenant = "T1";

        private class Env
        {
            public ApplicationDbContext Db = null!;
            public Mock<ICtcStatutoryConfigService> Config = new();
            public Mock<ISalaryTemplateService> Templates = new();
            public CtcBuilderService Svc = null!;
        }

        private static async Task<Env> NewEnv(bool configOk = true)
        {
            var o = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
            var t = new Mock<ITenantService>(); t.Setup(x => x.GetTenantId()).Returns(Tenant);
            var e = new Env { Db = new ApplicationDbContext(o, t.Object) };

            e.Db.Employees.AddRange(
                new Employee { Id = "E1", EmployeeCode = "E001", FirstName = "Asha", LastName = "Rao", TenantId = Tenant },
                new Employee { Id = "E2", EmployeeCode = "E002", FirstName = "Ravi", LastName = "Shah", TenantId = Tenant });
            e.Db.SalaryComponents.Add(new SalaryComponent { Id = "C-BASIC", Code = "BASIC", Name = "Basic", ComponentType = SalaryComponentType.Earning, TenantId = Tenant });
            await e.Db.SaveChangesAsync();

            var calc = new CtcStatutoryResult { CtcEntered = 70000m, CtcUsed = 70000m, Gross = 64424.04m, EmployerCost = 5575.96m, NetMonthly = 60000m, ConfigName = "Haryana 2026" };
            calc.Lines.Add(new CtcStatLine { Code = "BASIC", Name = "Basic", Group = "Earning", Monthly = 35000m });
            calc.Lines.Add(new CtcStatLine { Code = "EPF_ER", Name = "Employer EPF", Group = "EmployerContribution", Monthly = 558m });
            if (!configOk) calc.Errors.Add("No approved statutory configuration is effective.");
            e.Config.Setup(c => c.CalculateAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CtcStatutoryInput>())).ReturnsAsync(calc);

            e.Templates.Setup(s => s.CreateAsync(It.IsAny<SalaryTemplateDto>(), It.IsAny<bool>())).ReturnsAsync("TPL1");
            e.Templates.Setup(s => s.AssignAsync(It.IsAny<SalaryTemplateAssignDto>())).ReturnsAsync((SalaryTemplateAssignDto d) =>
            {
                var r = new SalaryTemplateAssignResultDto { TotalSelected = d.EmployeeIds.Count, AppliedCount = d.EmployeeIds.Count };
                foreach (var id in d.EmployeeIds) r.Results.Add(new SalaryTemplateAssignResultLineDto { EmployeeId = id, Success = true, Message = "Applied." });
                return r;
            });
            e.Svc = new CtcBuilderService(e.Db, e.Config.Object, e.Templates.Object);
            return e;
        }

        private static CtcImportRow Row(int n, string code, decimal ctc = 70000m, string? state = "HARYANA") =>
            new() { RowNumber = n, EmployeeCode = code, MonthlyCtc = ctc, EffectiveFrom = new DateTime(2026, 4, 1), StateName = state };

        [Fact]
        public async Task DryRun_calculates_but_saves_and_assigns_nothing()
        {
            var e = await NewEnv();
            var res = await e.Svc.ImportAsync(Tenant, "u", true, new CtcImportRequest { DryRun = true, Rows = { Row(2, "E001") } });
            res.Rows.Single().Success.Should().BeTrue();
            res.Rows.Single().Gross.Should().Be(64424.04m);
            res.Rows.Single().Amounts.Should().ContainKey("EPF_ER");
            e.Templates.Verify(s => s.CreateAsync(It.IsAny<SalaryTemplateDto>(), It.IsAny<bool>()), Times.Never);
            e.Templates.Verify(s => s.AssignAsync(It.IsAny<SalaryTemplateAssignDto>()), Times.Never);
        }

        [Fact]
        public async Task Unknown_employee_is_reported_per_row_without_stopping_others()
        {
            var e = await NewEnv();
            var res = await e.Svc.ImportAsync(Tenant, "u", true, new CtcImportRequest { DryRun = true, Rows = { Row(2, "NOPE"), Row(3, "E001") } });
            res.Rows[0].Success.Should().BeFalse();
            res.Rows[0].Message.Should().Contain("NOPE");
            res.Rows[1].Success.Should().BeTrue();
            res.Failed.Should().Be(1);
        }

        [Fact]
        public async Task Duplicate_employee_in_file_is_rejected()
        {
            var e = await NewEnv();
            var res = await e.Svc.ImportAsync(Tenant, "u", true, new CtcImportRequest { DryRun = true, Rows = { Row(2, "E001"), Row(3, "e001") } });
            res.Rows[0].Success.Should().BeTrue();
            res.Rows[1].Success.Should().BeFalse();
            res.Rows[1].Message.Should().Contain("more than once");
        }

        [Fact]
        public async Task Zero_ctc_and_missing_date_are_rejected()
        {
            var e = await NewEnv();
            var noDate = Row(3, "E002"); noDate.EffectiveFrom = null;
            var res = await e.Svc.ImportAsync(Tenant, "u", true, new CtcImportRequest { DryRun = true, Rows = { Row(2, "E001", 0m), noDate } });
            res.Rows.Should().OnlyContain(r => !r.Success);
        }

        [Fact]
        public async Task Engine_errors_become_the_row_message()
        {
            var e = await NewEnv(configOk: false);
            var res = await e.Svc.ImportAsync(Tenant, "u", true, new CtcImportRequest { DryRun = true, Rows = { Row(2, "E001") } });
            res.Rows.Single().Success.Should().BeFalse();
            res.Rows.Single().Message.Should().Contain("statutory configuration");
        }

        [Fact]
        public async Task Real_import_shares_one_template_between_identical_rows()
        {
            var e = await NewEnv();
            var res = await e.Svc.ImportAsync(Tenant, "u", true, new CtcImportRequest { Rows = { Row(2, "E001"), Row(3, "E002") } });
            res.Succeeded.Should().Be(2);
            e.Templates.Verify(s => s.CreateAsync(It.IsAny<SalaryTemplateDto>(), true), Times.Once);
            e.Templates.Verify(s => s.AssignAsync(It.Is<SalaryTemplateAssignDto>(d => d.EmployeeIds.Count == 2 && d.SalaryTemplateId == "TPL1")), Times.Once);
        }

        [Fact]
        public async Task Different_ctc_gets_its_own_template()
        {
            var e = await NewEnv();
            await e.Svc.ImportAsync(Tenant, "u", true, new CtcImportRequest { Rows = { Row(2, "E001", 70000m), Row(3, "E002", 50000m) } });
            e.Templates.Verify(s => s.CreateAsync(It.IsAny<SalaryTemplateDto>(), It.IsAny<bool>()), Times.Exactly(2));
        }

        [Fact]
        public async Task User_without_approve_permission_gets_draft_and_rows_fail_clearly()
        {
            var e = await NewEnv();
            var res = await e.Svc.ImportAsync(Tenant, "u", canApprove: false, new CtcImportRequest { Rows = { Row(2, "E001") } });
            res.Rows.Single().Success.Should().BeFalse();
            res.Rows.Single().Message.Should().Contain("Draft");
            e.Templates.Verify(s => s.AssignAsync(It.IsAny<SalaryTemplateAssignDto>()), Times.Never);
        }

        [Fact]
        public async Task Export_returns_current_structure_with_gross_and_deductions()
        {
            var e = await NewEnv();
            e.Db.SalaryComponents.Add(new SalaryComponent { Id = "C-PF", Code = "EPF_EE", Name = "Employee PF", ComponentType = SalaryComponentType.Deduction, TenantId = Tenant });
            e.Db.SalaryStructures.Add(new SalaryStructure { Id = "S1", EmployeeId = "E1", TenantId = Tenant, EffectiveFrom = new DateTime(2026, 4, 1) });
            e.Db.Set<SalaryDetail>().AddRange(
                new SalaryDetail { Id = "D1", SalaryStructureId = "S1", SalaryComponentId = "C-BASIC", Amount = 35000m, TenantId = Tenant },
                new SalaryDetail { Id = "D2", SalaryStructureId = "S1", SalaryComponentId = "C-PF", Amount = 1800m, TenantId = Tenant });
            await e.Db.SaveChangesAsync();

            var rows = await e.Svc.GetStructuresAsync(Tenant, new DateTime(2026, 5, 1));
            var r = rows.Single();
            r.EmployeeCode.Should().Be("E001");
            r.MonthlyGross.Should().Be(35000m);
            r.MonthlyDeductions.Should().Be(1800m);
            r.MonthlyNet.Should().Be(33200m);
            r.AnnualGross.Should().Be(420000m);
            (await e.Svc.GetStructuresAsync(Tenant, new DateTime(2026, 3, 1))).Should().BeEmpty();
        }
    }
}
