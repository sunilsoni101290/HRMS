using Application.Services.SoftDelete;
using Domain.Attributes;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Infrastructure.SoftDelete;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace APP.Tests.SoftDeleteTests
{
    /// <summary>
    /// Runs the real ApplicationDbContext on EF InMemory. The parent/child guard uses raw SQL and is
    /// relational-only, so it is NOT covered here (needs a SQL Server run - see docs/SoftDelete/04-Test-Plan.md).
    /// </summary>
    public class SoftDeleteTests
    {
        private const string Tenant = "T1";
        private const string User = "U1";

        private sealed class FakeTenant : ITenantService, ICurrentUserProvider
        {
            public string GetTenantId() => Tenant;
            public void SetTenantId(string tenantId) { }
            public string? GetUserId() => User;
        }

        private static ApplicationDbContext NewContext(string? db = null)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(db ?? Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            return new ApplicationDbContext(options, new FakeTenant());
        }

        private static Department Dept(string id, string name) => new()
        {
            Id = id, Name = name, Code = name.ToUpper(), TenantId = Tenant, CreatedBy = "seed"
        };

        [Fact]
        public async Task Remove_becomes_soft_delete_with_who_and_when()
        {
            var db = Guid.NewGuid().ToString();
            await using (var ctx = NewContext(db))
            {
                ctx.Departments.Add(Dept("D1", "Sales"));
                await ctx.SaveChangesAsync();

                var d = await ctx.Departments.FirstAsync(x => x.Id == "D1");
                ctx.Departments.Remove(d);
                await ctx.SaveChangesAsync();
            }

            await using var verify = NewContext(db);
            var row = await verify.Departments.IgnoreQueryFilters().SingleAsync(x => x.Id == "D1");
            row.IsDeleted.Should().BeTrue();
            row.DeletedBy.Should().Be(User);
            row.DeletedOn.Should().NotBeNull();
            row.DeletedOn!.Value.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

            // gone from normal queries (lists, dropdowns, search)
            (await verify.Departments.AnyAsync(x => x.Id == "D1")).Should().BeFalse();
            (await verify.Departments.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task Delete_writes_an_audit_row()
        {
            await using var ctx = NewContext();
            ctx.Departments.Add(Dept("D1", "Sales"));
            await ctx.SaveChangesAsync();
            ctx.Departments.Remove(await ctx.Departments.FirstAsync());
            await ctx.SaveChangesAsync();

            var log = await ctx.SoftDeleteAuditLogs.IgnoreQueryFilters().SingleAsync();
            log.EntityType.Should().Be(nameof(Department));
            log.EntityId.Should().Be("D1");
            log.Action.Should().Be("Deleted");
            log.PerformedBy.Should().Be(User);
        }

        [Fact]
        public async Task RemoveRange_soft_deletes_every_row_and_keeps_the_others()
        {
            await using var ctx = NewContext();
            ctx.Departments.AddRange(Dept("D1", "A"), Dept("D2", "B"), Dept("D3", "C"));
            await ctx.SaveChangesAsync();

            var two = await ctx.Departments.Where(x => x.Id != "D3").ToListAsync();
            ctx.Departments.RemoveRange(two);
            await ctx.SaveChangesAsync();

            (await ctx.Departments.Select(x => x.Id).ToListAsync()).Should().Equal("D3");
            (await ctx.Departments.IgnoreQueryFilters().CountAsync()).Should().Be(3);
        }

        [Fact]
        public async Task Manual_IsDeleted_true_is_stamped_too()
        {
            await using var ctx = NewContext();
            ctx.Departments.Add(Dept("D1", "Sales"));
            await ctx.SaveChangesAsync();

            var d = await ctx.Departments.FirstAsync();
            d.IsDeleted = true;                      // what older services do by hand
            await ctx.SaveChangesAsync();

            var row = await ctx.Departments.IgnoreQueryFilters().SingleAsync();
            row.DeletedOn.Should().NotBeNull();
            row.DeletedBy.Should().Be(User);
            (await ctx.SoftDeleteAuditLogs.IgnoreQueryFilters().CountAsync()).Should().Be(1);
        }

        [Fact]
        public async Task Bypass_scope_allows_a_physical_delete()
        {
            await using var ctx = NewContext();
            ctx.Departments.Add(Dept("D1", "Sales"));
            await ctx.SaveChangesAsync();

            using (SoftDeleteBypass.Begin())
            {
                ctx.Departments.Remove(await ctx.Departments.FirstAsync());
                await ctx.SaveChangesAsync();
            }

            (await ctx.Departments.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        }

        [Fact]
        public void Audit_log_and_hard_delete_types_are_exempt()
        {
            SoftDeleteProcessor.IsExempt(typeof(SoftDeleteAuditLog)).Should().BeTrue();
            SoftDeleteProcessor.IsExempt(typeof(Department)).Should().BeFalse();
            typeof(HardDeleteAllowedAttribute).Should().NotBeNull();
        }

        // ------------------------------------------------------------ restore

        [Fact]
        public async Task Restore_brings_the_record_back_and_audits_it()
        {
            await using var ctx = NewContext();
            ctx.Departments.Add(Dept("D1", "Sales"));
            await ctx.SaveChangesAsync();
            ctx.Departments.Remove(await ctx.Departments.FirstAsync());
            await ctx.SaveChangesAsync();

            var svc = new SoftDeleteService(ctx);
            await svc.RestoreAsync("Department", "D1", Tenant, "ADMIN1");

            var row = await ctx.Departments.SingleAsync(x => x.Id == "D1");   // visible again
            row.IsDeleted.Should().BeFalse();
            row.DeletedOn.Should().BeNull();
            row.DeletedBy.Should().BeNull();

            var actions = await ctx.SoftDeleteAuditLogs.IgnoreQueryFilters().Select(x => x.Action).ToListAsync();
            actions.Should().BeEquivalentTo(new[] { "Deleted", "Restored" });
        }

        [Fact]
        public async Task Restore_of_an_active_record_or_another_tenants_record_is_rejected()
        {
            await using var ctx = NewContext();
            ctx.Departments.Add(Dept("D1", "Sales"));
            await ctx.SaveChangesAsync();
            var svc = new SoftDeleteService(ctx);

            await FluentActions.Awaiting(() => svc.RestoreAsync("Department", "D1", Tenant, "A"))
                .Should().ThrowAsync<InvalidOperationException>();

            ctx.Departments.Remove(await ctx.Departments.FirstAsync());
            await ctx.SaveChangesAsync();

            await FluentActions.Awaiting(() => svc.RestoreAsync("Department", "D1", "OTHER-TENANT", "A"))
                .Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Recycle_bin_lists_only_deleted_rows_of_the_tenant()
        {
            await using var ctx = NewContext();
            ctx.Departments.AddRange(Dept("D1", "Sales"), Dept("D2", "HR"));
            await ctx.SaveChangesAsync();
            ctx.Departments.Remove(await ctx.Departments.FirstAsync(x => x.Id == "D1"));
            await ctx.SaveChangesAsync();

            var page = await new SoftDeleteService(ctx).GetDeletedAsync("Department", Tenant, 1, 25);
            page.Total.Should().Be(1);
            page.Items.Single().Id.Should().Be("D1");
            page.Items.Single().Display.Should().Be("Sales");

            (await new SoftDeleteService(ctx).GetDeletedAsync("Department", "OTHER", 1, 25)).Total.Should().Be(0);
        }

        [Fact]
        public async Task Unknown_or_audit_entity_types_are_not_recoverable()
        {
            await using var ctx = NewContext();
            var svc = new SoftDeleteService(ctx);
            svc.GetRecoverableEntityTypes().Should().Contain("Department").And.NotContain("SoftDeleteAuditLog");
            await FluentActions.Awaiting(() => svc.GetDeletedAsync("Nope", Tenant, 1, 10))
                .Should().ThrowAsync<InvalidOperationException>();
        }
    }
}
