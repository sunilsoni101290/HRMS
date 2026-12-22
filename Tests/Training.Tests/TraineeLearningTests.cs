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
    /// <summary>Trainee Self Service Portal Phase 3: My Learning, calendar, attendance and attendance corrections. EF InMemory, real ApplicationDbContext.</summary>
    public class TraineeLearningTests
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
            Id = id, TenantId = Tenant, TraineeCode = code, FullName = "Trainee " + code, Gender = "Male", TrainingCategoryId = "CAT1", BranchId = "BR1",
            LegalClassification = "Intern", JoiningDate = DateTime.Today.AddDays(-60), Status = TraineeStatus.InTraining, CompanyId = "C1", CreatedBy = "seed"
        };

        private static TrainingSession Session(string id, int dayOffset, string status) => new()
        {
            Id = id, TenantId = Tenant, Code = "SES-" + id, TrainingBatchId = "B1", Title = "Session " + id, SessionDate = DateTime.Today.AddDays(dayOffset),
            StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(13), Status = status, CreatedBy = "seed"
        };

        /// <summary>TA and TB enrolled in B1; TC not enrolled. Sessions: S1 (-20, done), S2 (-2, done), S3 (-1, done, unmarked), S4 (+3, scheduled), S5 (-3, cancelled).</summary>
        private static ApplicationDbContext Seed()
        {
            var db = NewDb();
            db.Trainees.AddRange(NewTrainee("TA", "TRN-A"), NewTrainee("TB", "TRN-B"), NewTrainee("TC", "TRN-C"));
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "PRG-001", Name = "CNC Basics", TrainingCategoryId = "CAT1", Status = TrainingProgramStatus.Active, CreatedBy = "seed" });
            db.TrainingBatches.Add(new TrainingBatch { Id = "B1", TenantId = Tenant, Code = "BAT-001", Name = "Batch 1", TrainingProgramId = "P1", BranchId = "BR1", Capacity = 10,
                StartDate = DateTime.Today.AddDays(-30), EndDate = DateTime.Today.AddDays(30), Status = TrainingBatchStatus.Ongoing, CreatedBy = "seed" });
            foreach (var t in new[] { "TA", "TB" }) db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "BT" + t, TenantId = Tenant, TrainingBatchId = "B1", TraineeId = t, Status = "Enrolled", EnrolledOn = DateTime.UtcNow, CreatedBy = "seed" });
            db.TrainingSessions.AddRange(Session("S1", -20, TrainingSessionStatus.Completed), Session("S2", -2, TrainingSessionStatus.Completed), Session("S3", -1, TrainingSessionStatus.Completed),
                Session("S4", 3, TrainingSessionStatus.Scheduled), Session("S5", -3, TrainingSessionStatus.Cancelled));
            void Att(string id, string s, string t, string st) => db.TrainingAttendances.Add(new TrainingAttendance { Id = id, TenantId = Tenant, TrainingSessionId = s, TraineeId = t, Status = st, CreatedBy = "seed" });
            Att("A1", "S1", "TA", "Present"); Att("A2", "S2", "TA", "Absent"); Att("A3", "S1", "TB", "Absent"); Att("A4", "S2", "TB", "Absent");
            db.SaveChanges();
            return db;
        }

        [Fact]
        public async Task My_batches_show_own_progress_and_attendance_only()
        {
            var s = new TraineeLearningService(Seed());
            var a = (await s.MyBatchesAsync("TA", Tenant)).Should().ContainSingle().Subject;
            a.TotalSessions.Should().Be(4, "the cancelled session is not counted"); a.CompletedSessions.Should().Be(3); a.ProgressPercent.Should().Be(75);
            a.AttendancePercent.Should().Be(50m, "1 present / (1 present + 1 absent); the unmarked session is not counted");
            (await s.MyBatchesAsync("TB", Tenant)).Single().AttendancePercent.Should().Be(0m);
            (await s.MyBatchesAsync("TC", Tenant)).Should().BeEmpty();
        }

        [Fact]
        public async Task Batch_detail_is_refused_for_a_batch_the_trainee_is_not_enrolled_in()
        {
            var s = new TraineeLearningService(Seed());
            await FluentActions.Awaiting(() => s.BatchDetailAsync("TC", Tenant, "B1")).Should().ThrowAsync<InvalidOperationException>();
            var d = await s.BatchDetailAsync("TA", Tenant, "B1");
            d.Sessions.Should().HaveCount(5); d.Attendance.Present.Should().Be(1); d.Attendance.Absent.Should().Be(1); d.Attendance.NotMarked.Should().Be(1);
            d.Sessions.Single(x => x.SessionId == "S2").CanRequestCorrection.Should().BeTrue();
            d.Sessions.Single(x => x.SessionId == "S1").CanRequestCorrection.Should().BeFalse("already Present / outside the window");
            d.Sessions.Single(x => x.SessionId == "S4").CanRequestCorrection.Should().BeFalse("future session");
        }

        [Fact]
        public async Task Calendar_returns_only_the_requested_month()
        {
            var s = new TraineeLearningService(Seed());
            var now = DateTime.Today;
            var cal = await s.CalendarAsync("TA", Tenant, now.Year, now.Month);
            cal.Sessions.Should().OnlyContain(x => x.Date.Month == now.Month && x.Date.Year == now.Year);
            (await s.CalendarAsync("TC", Tenant, now.Year, now.Month)).Sessions.Should().BeEmpty();
        }

        [Fact]
        public async Task Correction_request_rules()
        {
            var db = Seed(); var s = new TraineeLearningService(db);
            Task Req(string sid, string st = "Present", string reason = "I was present, trainer missed me") => s.RequestCorrectionAsync("TA", Tenant, "UA", new AttendanceCorrectionCreate { SessionId = sid, RequestedStatus = st, Reason = reason });

            await FluentActions.Awaiting(() => Req("S2", "Present", "no")).Should().ThrowAsync<InvalidOperationException>("reason too short");
            await FluentActions.Awaiting(() => Req("S2", "Absent")).Should().ThrowAsync<InvalidOperationException>("cannot ask to be marked absent");
            await FluentActions.Awaiting(() => Req("S4")).Should().ThrowAsync<InvalidOperationException>("future session");
            await FluentActions.Awaiting(() => Req("S1", "Late")).Should().ThrowAsync<InvalidOperationException>("outside the correction window");
            await FluentActions.Awaiting(() => Req("S5")).Should().ThrowAsync<InvalidOperationException>("cancelled session");
            await FluentActions.Awaiting(() => s.RequestCorrectionAsync("TC", Tenant, "UC", new AttendanceCorrectionCreate { SessionId = "S2", Reason = "valid reason" })).Should().ThrowAsync<InvalidOperationException>("not enrolled");

            await Req("S2");
            await FluentActions.Awaiting(() => Req("S2")).Should().ThrowAsync<InvalidOperationException>("already pending");
            (await s.BatchDetailAsync("TA", Tenant, "B1")).Sessions.Single(x => x.SessionId == "S2").CorrectionPending.Should().BeTrue();
            db.TrainingAttendances.Single(x => x.Id == "A2").Status.Should().Be("Absent", "a request never edits attendance");
            await Req("S3");   // unmarked session can be corrected too
        }

        [Fact]
        public async Task Hr_approval_updates_or_creates_the_attendance_mark_and_rejection_needs_a_reason()
        {
            var db = Seed(); var s = new TraineeLearningService(db);
            var c1 = await s.RequestCorrectionAsync("TA", Tenant, "UA", new AttendanceCorrectionCreate { SessionId = "S2", RequestedStatus = "Present", Reason = "I attended the session" });
            var c2 = await s.RequestCorrectionAsync("TA", Tenant, "UA", new AttendanceCorrectionCreate { SessionId = "S3", RequestedStatus = "Late", Reason = "Came late, not marked" });
            var admin = new TraineeAttendanceCorrectionAdminService(db, Scope());

            await FluentActions.Awaiting(() => admin.RejectAsync(Hr(), new EnrollmentRequestDecision { Id = c2, Remarks = "" })).Should().ThrowAsync<InvalidOperationException>();
            await admin.ApproveAsync(Hr(), new EnrollmentRequestDecision { Id = c1 });
            db.TrainingAttendances.Single(x => x.Id == "A2").Status.Should().Be("Present");

            await admin.ApproveAsync(Hr(), new EnrollmentRequestDecision { Id = c2 });
            db.TrainingAttendances.Single(x => x.TrainingSessionId == "S3" && x.TraineeId == "TA").Status.Should().Be("Late");
            await FluentActions.Awaiting(() => admin.ApproveAsync(Hr(), new EnrollmentRequestDecision { Id = c1 })).Should().ThrowAsync<InvalidOperationException>("already decided");

            (await s.BatchDetailAsync("TA", Tenant, "B1")).Attendance.Absent.Should().Be(0);
            (await admin.ListAsync(Hr(), new EnrollmentRequestQuery { Status = "Approved" })).Should().HaveCount(2);
        }

        [Fact]
        public async Task A_trainee_can_cancel_only_their_own_pending_correction()
        {
            var db = Seed(); var s = new TraineeLearningService(db);
            var id = await s.RequestCorrectionAsync("TA", Tenant, "UA", new AttendanceCorrectionCreate { SessionId = "S2", Reason = "I attended the session" });
            await FluentActions.Awaiting(() => s.CancelCorrectionAsync("TB", Tenant, "UB", id)).Should().ThrowAsync<InvalidOperationException>();
            await s.CancelCorrectionAsync("TA", Tenant, "UA", id);
            (await db.TraineeAttendanceCorrections.FindAsync(id))!.Status.Should().Be(EnrollmentRequestStatus.Cancelled);

            var admin = new TraineeAttendanceCorrectionAdminService(db, Scope());
            await FluentActions.Awaiting(() => admin.ApproveAsync(Hr(), new EnrollmentRequestDecision { Id = id })).Should().ThrowAsync<InvalidOperationException>();
            (await s.AttendanceAsync("TA", Tenant, null, null, null)).Corrections.Should().ContainSingle();
            (await s.AttendanceAsync("TB", Tenant, null, null, null)).Corrections.Should().BeEmpty();
        }
    }
}
