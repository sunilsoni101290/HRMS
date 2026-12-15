using Application.DTOs.Payroll;
using Application.Interfaces;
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
    /// <summary>
    /// Multiple salary structures: lifecycle, unique code, duplicate, assignment (overlap handling) and the
    /// delete rules. Real ApplicationDbContext on EF Core InMemory (transactions ignored - the provider has none);
    /// authored without a compiler: run `dotnet test` first.
    /// </summary>
    public class SalaryTemplateServiceTests
    {
        private const string Tenant = "TEST-TENANT";

        private static (ApplicationDbContext Ctx, SalaryTemplateService Svc) NewService()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            var tenant = new Mock<ITenantService>();
            tenant.Setup(x => x.GetTenantId()).Returns(Tenant);

            var ctx = new ApplicationDbContext(options, tenant.Object);
            return (ctx, new SalaryTemplateService(ctx));
        }

        // The InMemory provider still validates required (non-nullable) strings, so fill the ones a test does not care about.
        private static T Fill<T>(T entity)
        {
            foreach (var p in typeof(T).GetProperties())
                if (p.PropertyType == typeof(string) && p.CanWrite && p.GetValue(entity) == null)
                    p.SetValue(entity, "x");
            return entity;
        }

        private static async Task<(string Basic, string Hra)> SeedComponentsAsync(ApplicationDbContext ctx)
        {
            var basic = Fill(new SalaryComponent { Id = "C-BASIC", TenantId = Tenant, Name = "Basic", Code = "BASIC", ComponentType = SalaryComponentType.Earning, CreatedBy = "t" });
            var hra = Fill(new SalaryComponent { Id = "C-HRA", TenantId = Tenant, Name = "HRA", Code = "HRA", ComponentType = SalaryComponentType.Earning, CreatedBy = "t" });
            ctx.SalaryComponents.AddRange(basic, hra);
            await ctx.SaveChangesAsync();
            return (basic.Id, hra.Id);
        }

        private static async Task SeedEmployeesAsync(ApplicationDbContext ctx, params string[] ids)
        {
            foreach (var id in ids)
                ctx.Employees.Add(Fill(new Employee { Id = id, TenantId = Tenant, EmployeeCode = id, FirstName = id, LastName = "T", CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
        }

        private static SalaryTemplateDto Dto(string name, string? code, string basic, string hra, string status = "Active") => new()
        {
            Name = name,
            Code = code,
            SalaryType = "Staff",
            Status = status,
            EffectiveFrom = new DateTime(2026, 1, 1),
            TenantId = Tenant,
            CreatedBy = "tester",
            Details = new List<SalaryTemplateLineDto>
            {
                new() { SalaryComponentId = basic, Amount = 20000 },
                new() { SalaryComponentId = hra, Amount = 8000 }
            }
        };

        [Fact]
        public async Task Several_structures_can_be_active_together_and_code_is_the_only_unique_key()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);

            var a = await svc.CreateAsync(Dto("Management", "MGMT", basic, hra), canApprove: true);
            var b = await svc.CreateAsync(Dto("Worker", "WORK", basic, hra), canApprove: true);
            var dup = await svc.CreateAsync(Dto("Another", "mgmt", basic, hra), canApprove: true);

            a.Should().NotStartWith("ERROR:");
            b.Should().NotStartWith("ERROR:");
            dup.Should().StartWith("ERROR:").And.Contain("unique");

            (await svc.GetSummaryAsync()).Active.Should().Be(2);
        }

        [Fact]
        public async Task Without_approve_a_new_structure_is_a_draft_and_blank_code_is_generated()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);

            var id = await svc.CreateAsync(Dto("Trainee", null, basic, hra, status: "Active"), canApprove: false);
            var s = await svc.GetByIdAsync(id);

            s!.Status.Should().Be("Draft");
            s.IsActive.Should().BeFalse();
            s.Code.Should().Be("SS-0001");
        }

        [Fact]
        public async Task Duplicate_creates_an_independent_draft_with_a_new_code()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);
            var id = await svc.CreateAsync(Dto("Staff", "STAFF", basic, hra), canApprove: true);

            var copyId = await svc.DuplicateAsync(id, "tester", Tenant);
            var copy = await svc.GetByIdAsync(copyId);

            copy!.Code.Should().Be("STAFF-COPY");
            copy.Status.Should().Be("Draft");
            copy.Details.Should().HaveCount(2);
            (await svc.GetByIdAsync(id))!.Status.Should().Be("Active");
        }

        [Fact]
        public async Task Edit_bumps_version_and_keeps_the_previous_state()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);
            var id = await svc.CreateAsync(Dto("Staff", "STAFF", basic, hra), canApprove: true);

            var edit = Dto("Staff", "STAFF", basic, hra);
            edit.Details[0].Amount = 25000;
            edit.ModifiedBy = "tester";
            (await svc.UpdateAsync(id, edit, canApprove: true)).Should().Be(id);

            (await svc.GetByIdAsync(id))!.Version.Should().Be(2);
            (await ctx.SalaryTemplateVersions.CountAsync(v => v.SalaryTemplateId == id && v.Version == 1)).Should().Be(1);
        }

        [Fact]
        public async Task Unassigned_draft_and_unassigned_active_can_be_deleted()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);
            var draft = await svc.CreateAsync(Dto("D", "DRAFT", basic, hra, "Draft"), canApprove: false);
            var active = await svc.CreateAsync(Dto("A", "ACTIVE", basic, hra), canApprove: true);

            (await svc.GetDeleteCheckAsync(draft))!.Mode.Should().Be("Draft");
            (await svc.GetDeleteCheckAsync(active))!.Mode.Should().Be("ActiveUnassigned");

            (await svc.DeleteAsync(draft, "tester")).Should().BeEmpty();
            (await svc.DeleteAsync(active, "tester")).Should().BeEmpty();

            (await svc.GetByIdAsync(draft)).Should().BeNull();
            (await svc.GetByIdAsync(active)).Should().BeNull();
            ctx.SalaryTemplateAuditLogs.Count(a => a.Action == "Deleted").Should().Be(2);
        }

        [Fact]
        public async Task Assigned_structure_cannot_be_deleted_but_can_be_deactivated_and_archived()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);
            await SeedEmployeesAsync(ctx, "E1");
            var id = await svc.CreateAsync(Dto("Staff", "STAFF", basic, hra), canApprove: true);

            var assign = await svc.AssignAsync(new SalaryTemplateAssignDto
            {
                SalaryTemplateId = id, EmployeeIds = new() { "E1" }, EffectiveFrom = new DateTime(2026, 4, 1), TenantId = Tenant, CreatedBy = "tester"
            });
            assign.AppliedCount.Should().Be(1);

            var check = await svc.GetDeleteCheckAsync(id);
            check!.CanDelete.Should().BeFalse();
            check.Mode.Should().Be("Assigned");
            (await svc.DeleteAsync(id, "tester")).Should().NotBeEmpty();

            (await svc.DeactivateAsync(id, "tester", null)).Should().BeEmpty();
            (await svc.ArchiveAsync(id, "tester", null)).Should().BeEmpty();

            // history untouched
            ctx.SalaryStructures.Count(s => s.SourceTemplateId == id && !s.IsDeleted).Should().Be(1);
            ctx.SalaryDetails.Count(d => !d.IsDeleted).Should().Be(2);
        }

        [Fact]
        public async Task Structure_used_in_payroll_is_payroll_protected()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);
            await SeedEmployeesAsync(ctx, "E1");
            var id = await svc.CreateAsync(Dto("Staff", "STAFF", basic, hra), canApprove: true);
            await svc.AssignAsync(new SalaryTemplateAssignDto
            {
                SalaryTemplateId = id, EmployeeIds = new() { "E1" }, EffectiveFrom = new DateTime(2026, 4, 1), TenantId = Tenant, CreatedBy = "tester"
            });

            ctx.Payrolls.Add(Fill(new Payroll
            {
                Id = "PRL-1", TenantId = Tenant, EmployeeId = "E1", SalaryYear = 2026, SalaryMonth = 5,
                SalaryDate = new DateTime(2026, 5, 31), Status = "Processed", CreatedBy = "t"
            }));
            await ctx.SaveChangesAsync();

            var check = await svc.GetDeleteCheckAsync(id);
            check!.Mode.Should().Be("PayrollProtected");
            check.FinalizedPayrollRecords.Should().Be(1);
            check.CanDelete.Should().BeFalse();

            (await svc.DeleteAsync(id, "tester")).Should().NotBeEmpty();
            ctx.Payrolls.Single(p => p.Id == "PRL-1").Status.Should().Be("Processed");
        }

        [Fact]
        public async Task Different_employees_can_use_different_structures_and_a_revision_closes_the_previous_assignment()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);
            await SeedEmployeesAsync(ctx, "E1", "E2");
            var mgmt = await svc.CreateAsync(Dto("Management", "MGMT", basic, hra), canApprove: true);
            var work = await svc.CreateAsync(Dto("Worker", "WORK", basic, hra), canApprove: true);

            SalaryTemplateAssignDto Assign(string template, string emp, DateTime from) => new()
            {
                SalaryTemplateId = template, EmployeeIds = new() { emp }, EffectiveFrom = from, TenantId = Tenant, CreatedBy = "tester"
            };

            (await svc.AssignAsync(Assign(mgmt, "E1", new DateTime(2026, 4, 1)))).AppliedCount.Should().Be(1);
            (await svc.AssignAsync(Assign(work, "E2", new DateTime(2026, 4, 1)))).AppliedCount.Should().Be(1);

            // same date again -> skipped
            (await svc.AssignAsync(Assign(work, "E1", new DateTime(2026, 4, 1)))).SkippedCount.Should().Be(1);

            // revision: E1 moves to Worker from 1 Oct; the open Management assignment ends 30 Sep
            (await svc.AssignAsync(Assign(work, "E1", new DateTime(2026, 10, 1)))).AppliedCount.Should().Be(1);

            var first = ctx.SalaryStructures.Single(s => s.EmployeeId == "E1" && s.EffectiveFrom == new DateTime(2026, 4, 1));
            first.EffectiveTo.Should().Be(new DateTime(2026, 9, 30));
        }

        [Fact]
        public async Task Assign_rejects_inactive_structures_and_overrides_are_applied_per_assignment()
        {
            var (ctx, svc) = NewService();
            var (basic, hra) = await SeedComponentsAsync(ctx);
            await SeedEmployeesAsync(ctx, "E1");
            var draft = await svc.CreateAsync(Dto("Draft", "DRAFT", basic, hra, "Draft"), canApprove: false);
            var active = await svc.CreateAsync(Dto("Active", "ACTIVE", basic, hra), canApprove: true);

            var blocked = await svc.AssignAsync(new SalaryTemplateAssignDto
            {
                SalaryTemplateId = draft, EmployeeIds = new() { "E1" }, EffectiveFrom = new DateTime(2026, 4, 1), TenantId = Tenant, CreatedBy = "t"
            });
            blocked.AppliedCount.Should().Be(0);

            var ok = await svc.AssignAsync(new SalaryTemplateAssignDto
            {
                SalaryTemplateId = active, EmployeeIds = new() { "E1" }, EffectiveFrom = new DateTime(2026, 4, 1), TenantId = Tenant, CreatedBy = "t",
                Overrides = new() { new SalaryTemplateAmountOverrideDto { SalaryComponentId = basic, Amount = 30000 } }
            });
            ok.AppliedCount.Should().Be(1);

            ctx.SalaryDetails.Single(d => d.SalaryComponentId == basic).Amount.Should().Be(30000);
            (await svc.GetByIdAsync(active))!.Details.Single(l => l.SalaryComponentId == basic).Amount.Should().Be(20000);
        }
    }
}
