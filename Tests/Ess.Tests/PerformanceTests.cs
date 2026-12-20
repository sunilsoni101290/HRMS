using Application.DTOs.EmployeeProfile;
using Application.DTOs.Performance;
using Application.Interfaces.EmployeeInterface;
using Application.Interfaces.Permissions;
using Application.Services.Ess;
using Application.Services.Performance;
using Domain.Entities;
using Domain.Helper;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;

namespace Ess.Tests
{
    /// <summary>Goal / appraisal / 360 / nomination rules on EF InMemory with the real ApplicationDbContext. E1 reports to E2 (manager); U-hr holds PERFORMANCE_ADMIN.</summary>
    public class PerformanceTests
    {
        private const string Tenant = "T1";

        private sealed class FakeTenant : ITenantService, ICurrentUserProvider
        {
            public string GetTenantId() => Tenant;
            public void SetTenantId(string tenantId) { }
            public string? GetUserId() => "U-emp";
        }

        private static (PerformanceService Svc, ApplicationDbContext Db) Build()
        {
            var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new FakeTenant());
            foreach (var (id, user, mgr) in new[] { ("E1", "U-emp", "E2"), ("E2", "U-mgr", null), ("E3", "U-hr", null), ("E4", "U-peer", "E2") })
            {
                db.Employees.Add(new Employee { Id = id, TenantId = Tenant, EmployeeCode = id, FirstName = id, CompanyId = "C1", ShiftId = "S1", ReportingManagerId = mgr, CreatedBy = "seed" });
                db.Users.Add(new User { Id = user, TenantId = Tenant, Username = user, PasswordHash = "x", CompanyId = "C1", EmployeeId = id, CreatedBy = "seed" });
            }
            db.SaveChanges();
            var perm = new Mock<IPermissionService>();
            perm.Setup(p => p.HasPermissionAsync(It.IsAny<string?>(), AppFeatureConstants.PERFORMANCE_ADMIN, Actions.Approve)).ReturnsAsync((string? u, string f, string a) => u == "U-hr");
            var profile = new ProfileChangeService(db, new Mock<IEmployeeProfileService>().Object);
            return (new PerformanceService(db, profile, perm.Object), db);
        }

        private static GoalSaveDto Kra(decimal w) => new() { Type = "KRA", Title = "Sales", Weightage = w, StartDate = DateTime.Today, DueDate = DateTime.Today.AddMonths(6) };

        [Fact]
        public async Task Goal_needs_manager_approval_and_cannot_be_self_approved()
        {
            var (s, db) = Build();
            var id = (await s.SaveGoalAsync("U-emp", Tenant, Kra(40))).Id!;
            await s.SubmitGoalAsync("U-emp", Tenant, id);
            await FluentActions.Awaiting(() => s.DecideGoalAsync("U-emp", Tenant, id, true, null)).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => s.DecideGoalAsync("U-peer", Tenant, id, true, null)).Should().ThrowAsync<InvalidOperationException>();
            await s.DecideGoalAsync("U-mgr", Tenant, id, true, null);
            (await db.PerfGoals.SingleAsync()).Status.Should().Be(GoalStatus.Approved);
        }

        [Fact]
        public async Task Progress_is_blocked_until_approved_and_cannot_go_down()
        {
            var (s, _) = Build();
            var id = (await s.SaveGoalAsync("U-emp", Tenant, Kra(30))).Id!;
            await FluentActions.Awaiting(() => s.UpdateProgressAsync("U-emp", Tenant, id, 10, null)).Should().ThrowAsync<InvalidOperationException>();
            await s.SubmitGoalAsync("U-emp", Tenant, id);
            await s.DecideGoalAsync("U-mgr", Tenant, id, true, null);
            await s.UpdateProgressAsync("U-emp", Tenant, id, 50, null);
            await FluentActions.Awaiting(() => s.UpdateProgressAsync("U-emp", Tenant, id, 20, null)).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Kra_weightage_cannot_exceed_100()
        {
            var (s, _) = Build();
            var a = (await s.SaveGoalAsync("U-emp", Tenant, Kra(70))).Id!;
            var b = (await s.SaveGoalAsync("U-emp", Tenant, Kra(40))).Id!;
            await s.SubmitGoalAsync("U-emp", Tenant, a);
            await FluentActions.Awaiting(() => s.SubmitGoalAsync("U-emp", Tenant, b)).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Appraisal_runs_self_then_manager_then_hr_and_hides_manager_rating_until_final()
        {
            var (s, _) = Build();
            await FluentActions.Awaiting(() => s.CyclesAsync("U-emp", Tenant)).Should().ThrowAsync<InvalidOperationException>(); // not HR
            var cycleId = (await s.SaveCycleAsync("U-hr", Tenant, new CycleSaveDto { Name = "FY26" })).Id!;
            await s.OpenCycleAsync("U-hr", Tenant, cycleId);
            var mine = (await s.MyAppraisalsAsync("U-emp", Tenant)).Items.Single();
            mine.CanSelf.Should().BeTrue();
            await s.SubmitSelfAsync("U-emp", Tenant, mine.Id, 4, "Good year");
            await FluentActions.Awaiting(() => s.SubmitManagerAsync("U-emp", Tenant, mine.Id, 5, "me")).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => s.SubmitManagerAsync("U-peer", Tenant, mine.Id, 5, "not my report")).Should().ThrowAsync<InvalidOperationException>();
            await s.SubmitManagerAsync("U-mgr", Tenant, mine.Id, 3, "Solid");
            (await s.MyAppraisalsAsync("U-emp", Tenant)).Items.Single().ManagerRating.Should().BeNull();
            await s.FinalizeAsync("U-hr", Tenant, mine.Id, 4, "Agreed");
            var done = (await s.MyAppraisalsAsync("U-emp", Tenant)).Items.Single();
            done.ManagerRating.Should().Be(3);
            done.FinalRating.Should().Be(4);
        }

        [Fact]
        public async Task Feedback360_results_stay_hidden_below_three_responses()
        {
            var (s, _) = Build();
            await s.Create360Async("U-hr", Tenant, "E1", new() { "E2", "E3", "E4" }, "Peer");
            (await s.Pending360Async("U-mgr", Tenant)).Should().HaveCount(1);
            await s.Submit360Async("U-mgr", Tenant, (await s.Pending360Async("U-mgr", Tenant)).Single().Id, 4, "a", "b");
            await s.Submit360Async("U-hr", Tenant, (await s.Pending360Async("U-hr", Tenant)).Single().Id, 5, "c", "d");
            (await s.My360ResultAsync("U-emp", Tenant)).Enough.Should().BeFalse();
            await s.Submit360Async("U-peer", Tenant, (await s.Pending360Async("U-peer", Tenant)).Single().Id, 3, "e", "f");
            var r = await s.My360ResultAsync("U-emp", Tenant);
            r.Enough.Should().BeTrue();
            r.Average.Should().Be(4.0m);
        }

        [Fact]
        public async Task Employee_cannot_review_themselves_in_360()
        {
            var (s, _) = Build();
            await FluentActions.Awaiting(() => s.Create360Async("U-hr", Tenant, "E1", new() { "E1" }, "Peer")).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Nomination_request_needs_manager_and_respects_capacity()
        {
            var (s, db) = Build();
            db.TrainingBatches.Add(new TrainingBatch { Id = "B1", TenantId = Tenant, Code = "B1", Name = "Excel", TrainingProgramId = "P1", BranchId = "BR1", StartDate = DateTime.Today.AddDays(5), EndDate = DateTime.Today.AddDays(9), Capacity = 1, Status = TrainingBatchStatus.Planned, CreatedBy = "seed" });
            await db.SaveChangesAsync();
            var n = (await s.NominateAsync("U-emp", Tenant, "B1", null, "please")).Id!;
            await FluentActions.Awaiting(() => s.NominateAsync("U-emp", Tenant, "B1", null, null)).Should().ThrowAsync<InvalidOperationException>(); // duplicate
            await FluentActions.Awaiting(() => s.DecideNominationAsync("U-emp", Tenant, n, true, null)).Should().ThrowAsync<InvalidOperationException>(); // self
            await s.DecideNominationAsync("U-mgr", Tenant, n, true, null);
            // batch is now full: the manager cannot add another report
            await FluentActions.Awaiting(() => s.NominateAsync("U-mgr", Tenant, "B1", "E4", null)).Should().ThrowAsync<InvalidOperationException>();
            // a manager cannot nominate someone who is not their report
            await FluentActions.Awaiting(() => s.NominateAsync("U-emp", Tenant, "B1", "E4", null)).Should().ThrowAsync<InvalidOperationException>();
        }
    }
}
