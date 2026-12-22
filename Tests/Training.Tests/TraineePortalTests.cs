using System.Security.Claims;
using Application.DTOs.Dropdown;
using Application.DTOs.Training;
using Application.Interfaces;
using Application.Services.Training;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;

namespace Training.Tests
{
    /// <summary>Trainee Self Service Portal Phase 1: login mapping, data isolation between trainees, HR login management. EF InMemory, real ApplicationDbContext.</summary>
    public class TraineePortalTests
    {
        private const string Tenant = "T1";

        private sealed class FakeTenant : ITenantService, ICurrentUserProvider
        {
            public string GetTenantId() => Tenant;
            public void SetTenantId(string tenantId) { }
            public string? GetUserId() => "HR1";
        }

        private static ApplicationDbContext NewDb() => new(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new FakeTenant());

        private static ClaimsPrincipal Hr() => new(new ClaimsIdentity(new[] { new Claim("UserId", "HR1"), new Claim("TenantId", Tenant), new Claim("CompanyId", "C1") }, "test"));

        private static IBranchEmployeeService Scope()
        {
            var m = new Mock<IBranchEmployeeService>();
            m.Setup(x => x.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new BranchAccessScope { TenantId = Tenant, UserId = "HR1", AllBranches = true });
            return m.Object;
        }

        private static Trainee NewTrainee(string id, string code) => new()
        {
            Id = id, TenantId = Tenant, TraineeCode = code, FullName = "Trainee " + code, Gender = "Male", TrainingCategoryId = "CAT1",
            LegalClassification = "Intern", JoiningDate = DateTime.Today.AddDays(-30), Status = TraineeStatus.InTraining, CompanyId = "C1", CreatedBy = "seed"
        };

        /// <summary>Two trainees (TA/UA, TB/UB) in one Ongoing batch with 2 sessions (1 completed, 1 upcoming) and one scheduled assessment.</summary>
        private static ApplicationDbContext Seed()
        {
            var db = NewDb();
            db.Trainees.AddRange(NewTrainee("TA", "TRN-A"), NewTrainee("TB", "TRN-B"));
            foreach (var (u, t) in new[] { ("UA", "TA"), ("UB", "TB") })
            {
                db.Users.Add(new User { Id = u, TenantId = Tenant, Username = u, PasswordHash = "x", CompanyId = "C1", CreatedBy = "seed" });
                db.TraineeUserMappings.Add(new TraineeUserMapping { Id = "M" + u, TenantId = Tenant, TraineeId = t, UserId = u, CreatedBy = "seed" });
            }
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "PRG-001", Name = "CNC", TrainingCategoryId = "CAT1", Status = "Active", CreatedBy = "seed" });
            db.TrainingBatches.Add(new TrainingBatch { Id = "B1", TenantId = Tenant, Code = "BAT-001", Name = "Batch 1", TrainingProgramId = "P1", BranchId = "BR1", StartDate = DateTime.Today.AddDays(-10), EndDate = DateTime.Today.AddDays(60), Capacity = 20, Status = TrainingBatchStatus.Ongoing, CreatedBy = "seed" });
            foreach (var t in new[] { "TA", "TB" })
                db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "BT" + t, TenantId = Tenant, TrainingBatchId = "B1", TraineeId = t, Status = "Enrolled", CreatedBy = "seed" });
            db.TrainingSessions.Add(new TrainingSession { Id = "S1", TenantId = Tenant, Code = "SES-001", TrainingBatchId = "B1", Title = "Day 1", SessionDate = DateTime.Today.AddDays(-1), StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(13), Status = TrainingSessionStatus.Completed, CreatedBy = "seed" });
            db.TrainingSessions.Add(new TrainingSession { Id = "S2", TenantId = Tenant, Code = "SES-002", TrainingBatchId = "B1", Title = "Day 2", SessionDate = DateTime.Today.AddDays(2), StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(13), Status = TrainingSessionStatus.Scheduled, CreatedBy = "seed" });
            db.TrainingAttendances.Add(new TrainingAttendance { Id = "AA", TenantId = Tenant, TrainingSessionId = "S1", TraineeId = "TA", Status = "Present", CreatedBy = "seed" });
            db.TrainingAttendances.Add(new TrainingAttendance { Id = "AB", TenantId = Tenant, TrainingSessionId = "S1", TraineeId = "TB", Status = "Absent", CreatedBy = "seed" });
            db.TrainingAssessments.Add(new TrainingAssessment { Id = "AS1", TenantId = Tenant, Code = "ASM-001", TrainingBatchId = "B1", Title = "Test 1", AssessmentType = "Written", AssessmentDate = DateTime.Today.AddDays(5), MaxMarks = 50, PassMarks = 20, Status = TrainingAssessmentStatus.Scheduled, CreatedBy = "seed" });
            db.SaveChanges();
            return db;
        }

        [Fact]
        public async Task Resolve_returns_trainee_only_for_an_active_mapped_login()
        {
            var db = Seed(); var s = new TraineePortalService(db);
            (await s.ResolveTraineeIdAsync("UA", Tenant)).Should().Be("TA");
            (await s.ResolveTraineeIdAsync("HR1", Tenant)).Should().BeNull();
            (await s.ResolveTraineeIdAsync("UA", "OTHER-TENANT")).Should().BeNull();
            (await db.TraineeUserMappings.FindAsync("MUA"))!.IsActive = false; db.SaveChanges();
            (await s.ResolveTraineeIdAsync("UA", Tenant)).Should().BeNull();
        }

        [Fact]
        public async Task Dashboard_shows_only_the_signed_in_trainees_own_data()
        {
            var db = Seed(); var s = new TraineePortalService(db);
            var a = await s.DashboardAsync("UA", Tenant);
            a.Profile.TraineeCode.Should().Be("TRN-A");
            a.Attendance.Total.Should().Be(1); a.Attendance.Present.Should().Be(1); a.Attendance.Absent.Should().Be(0); a.Attendance.Percent.Should().Be(100m);
            a.Kpis.EnrolledPrograms.Should().Be(1); a.Kpis.ActivePrograms.Should().Be(1); a.Kpis.PendingAssessments.Should().Be(1);
            a.ActiveTrainings.Should().ContainSingle().Which.ProgressPercent.Should().Be(50);
            a.UpcomingSessions.Should().ContainSingle().Which.Title.Should().Be("Day 2");

            var b = await s.DashboardAsync("UB", Tenant);
            b.Profile.TraineeCode.Should().Be("TRN-B");
            b.Attendance.Absent.Should().Be(1); b.Attendance.Percent.Should().Be(0m);
        }

        [Fact]
        public async Task Dashboard_is_refused_for_a_login_that_is_not_a_trainee()
        {
            var s = new TraineePortalService(Seed());
            await FluentActions.Awaiting(() => s.DashboardAsync("HR1", Tenant)).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Hr_creates_a_trainee_login_with_trainee_role_and_mapping()
        {
            var db = NewDb(); db.Trainees.Add(NewTrainee("TC", "TRN-C")); db.SaveChanges();
            var acc = new TraineeAccessService(db, Scope()); var portal = new TraineePortalService(db);

            await FluentActions.Awaiting(() => acc.CreateLoginAsync(Hr(), new TraineeLoginCreateRequest { TraineeId = "TC", Password = "short" })).Should().ThrowAsync<InvalidOperationException>();
            await acc.CreateLoginAsync(Hr(), new TraineeLoginCreateRequest { TraineeId = "TC", Password = "Passw0rdOK" });

            var u = await db.Users.SingleAsync();
            u.Username.Should().Be("TRN-C"); u.EmployeeId.Should().BeNull(); u.PasswordHash.Should().NotBe("Passw0rdOK");
            (await db.Roles.SingleAsync()).Code.Should().Be("TRAINEE");
            (await db.UserRoles.SingleAsync()).UserId.Should().Be(u.Id);
            (await portal.ResolveTraineeIdAsync(u.Id, Tenant)).Should().Be("TC");

            await FluentActions.Awaiting(() => acc.CreateLoginAsync(Hr(), new TraineeLoginCreateRequest { TraineeId = "TC", Password = "Passw0rdOK" })).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Deactivation_needs_a_reason_and_removes_portal_access_until_reactivated()
        {
            var db = NewDb(); db.Trainees.Add(NewTrainee("TC", "TRN-C")); db.SaveChanges();
            var acc = new TraineeAccessService(db, Scope()); var portal = new TraineePortalService(db);
            await acc.CreateLoginAsync(Hr(), new TraineeLoginCreateRequest { TraineeId = "TC", Password = "Passw0rdOK" });
            var uid = (await db.Users.SingleAsync()).Id;

            await FluentActions.Awaiting(() => acc.SetActiveAsync(Hr(), "TC", false, " ")).Should().ThrowAsync<InvalidOperationException>();
            await acc.SetActiveAsync(Hr(), "TC", false, "Left the program");
            (await portal.ResolveTraineeIdAsync(uid, Tenant)).Should().BeNull();
            (await acc.ListAsync(Hr(), new TraineeAccessQuery())).Single().LoginActive.Should().BeFalse();

            await acc.SetActiveAsync(Hr(), "TC", true, null);
            (await portal.ResolveTraineeIdAsync(uid, Tenant)).Should().Be("TC");
        }

        [Fact]
        public async Task Password_reset_replaces_the_hash_and_clears_the_lock()
        {
            var db = NewDb(); db.Trainees.Add(NewTrainee("TC", "TRN-C")); db.SaveChanges();
            var acc = new TraineeAccessService(db, Scope());
            await acc.CreateLoginAsync(Hr(), new TraineeLoginCreateRequest { TraineeId = "TC", Password = "Passw0rdOK" });
            var u = await db.Users.SingleAsync(); var old = u.PasswordHash; u.IsLocked = true; u.AccessFailedCount = 5; db.SaveChanges();

            await acc.ResetPasswordAsync(Hr(), new TraineeLoginPasswordRequest { TraineeId = "TC", Password = "NewPassw0rd1" });
            u = await db.Users.SingleAsync();
            u.PasswordHash.Should().NotBe(old); u.IsLocked.Should().BeFalse(); u.AccessFailedCount.Should().Be(0);
        }
    }
}
