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
    /// <summary>
    /// Completion / certificate / conversion / report rules on EF InMemory with the real ApplicationDbContext.
    /// Filtered unique indexes and raw SQL are relational-only and are NOT exercised here (run the SQL script on SQL Server for those).
    /// </summary>
    public class TrainingPhase56Tests
    {
        private const string Tenant = "T1";
        private const string UserId = "U1";

        private sealed class FakeTenant : ITenantService, ICurrentUserProvider
        {
            public string GetTenantId() => Tenant;
            public void SetTenantId(string tenantId) { }
            public string? GetUserId() => UserId;
        }

        private static ApplicationDbContext NewDb(string? name = null) => new(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(name ?? Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new FakeTenant());

        private static ClaimsPrincipal User() => new(new ClaimsIdentity(new[] { new Claim("UserId", UserId), new Claim("TenantId", Tenant) }, "test"));

        private static IBranchEmployeeService Scope(bool all, params string[] branches)
        {
            var m = new Mock<IBranchEmployeeService>();
            m.Setup(x => x.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new BranchAccessScope { TenantId = Tenant, UserId = UserId, AllBranches = all, BranchIds = new HashSet<string>(branches) });
            return m.Object;
        }

        // one program (min attendance 75, practical not required), one ongoing batch with 2 held sessions, one enrolled trainee
        private static async Task<(string BatchId, string TraineeId)> SeedAsync(ApplicationDbContext db, int presentOfTwo, bool assessmentPassed, string traineeStatus = TraineeStatus.InTraining)
        {
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "P1", Name = "Tailoring", TrainingCategoryId = "C1", MinAttendancePercentage = 75, CreatedBy = "seed" });
            db.TrainingBatches.Add(new TrainingBatch { Id = "B1", TenantId = Tenant, Code = "B1", Name = "Batch 1", TrainingProgramId = "P1", BranchId = "BR1", StartDate = DateTime.Today.AddDays(-10), EndDate = DateTime.Today, Status = TrainingBatchStatus.Ongoing, CreatedBy = "seed" });
            db.Trainees.Add(new Trainee { Id = "TR1", TenantId = Tenant, TraineeCode = "TRN-001", FullName = "Asha", Gender = "Female", TrainingCategoryId = "C1", BranchId = "BR1", JoiningDate = DateTime.Today.AddDays(-12), Status = traineeStatus, CreatedBy = "seed" });
            db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "BT1", TenantId = Tenant, TrainingBatchId = "B1", TraineeId = "TR1", Status = "Enrolled", EnrolledOn = DateTime.Today.AddDays(-10), CreatedBy = "seed" });
            for (int i = 1; i <= 2; i++)
            {
                db.TrainingSessions.Add(new TrainingSession { Id = $"S{i}", TenantId = Tenant, Code = $"S{i}", Title = $"Session {i}", TrainingBatchId = "B1", SessionDate = DateTime.Today.AddDays(-i), Status = TrainingSessionStatus.Completed, CreatedBy = "seed" });
                db.TrainingAttendances.Add(new TrainingAttendance { Id = $"A{i}", TenantId = Tenant, TrainingSessionId = $"S{i}", TraineeId = "TR1", Status = i <= presentOfTwo ? TrainingAttendanceStatus.Present : TrainingAttendanceStatus.Absent, CreatedBy = "seed" });
            }
            db.TrainingAssessments.Add(new TrainingAssessment { Id = "AS1", TenantId = Tenant, Code = "AS1", Title = "Final", TrainingBatchId = "B1", AssessmentType = "Written", MaxMarks = 100, PassMarks = 40, Status = TrainingAssessmentStatus.Completed, CreatedBy = "seed" });
            db.TrainingAssessmentResults.Add(new TrainingAssessmentResult { Id = "R1", TenantId = Tenant, TrainingAssessmentId = "AS1", TraineeId = "TR1", MarksObtained = assessmentPassed ? 70 : 20, CreatedBy = "seed" });
            await db.SaveChangesAsync();
            return ("B1", "TR1");
        }

        private static TrainingCompletionService Svc(ApplicationDbContext db, bool all = true, params string[] branches) => new(db, Scope(all, branches));

        [Fact]
        public async Task Evaluate_computes_attendance_and_criteria_from_data()
        {
            await using var db = NewDb();
            var (b, _) = await SeedAsync(db, presentOfTwo: 1, assessmentPassed: true);
            await Svc(db).EvaluateAsync(User(), b);
            var c = await db.TrainingCompletions.SingleAsync();
            c.AttendancePercentage.Should().Be(50m);
            c.AttendanceMet.Should().BeFalse();       // 50% < 75% configured on the program
            c.AssessmentMet.Should().BeTrue();
            c.SessionsMet.Should().BeTrue();
        }

        [Fact]
        public async Task Cannot_complete_when_criteria_not_met_or_trainer_not_approved()
        {
            await using var db = NewDb();
            var (b, _) = await SeedAsync(db, presentOfTwo: 1, assessmentPassed: true);
            var svc = Svc(db);
            await svc.EvaluateAsync(User(), b);
            var id = (await db.TrainingCompletions.SingleAsync()).Id;
            await svc.TrainerApprovalAsync(User(), id, new CompletionTrainerRequest { Approved = true });
            var act = () => svc.DecideAsync(User(), id, new CompletionDecisionRequest { Decision = "Completed" });
            (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*criteria*");
        }

        [Fact]
        public async Task Completion_updates_trainee_status_and_history_once_criteria_and_trainer_ok()
        {
            await using var db = NewDb();
            var (b, t) = await SeedAsync(db, presentOfTwo: 2, assessmentPassed: true);
            var svc = Svc(db);
            await svc.EvaluateAsync(User(), b);
            var id = (await db.TrainingCompletions.SingleAsync()).Id;

            var noTrainer = () => svc.DecideAsync(User(), id, new CompletionDecisionRequest { Decision = "Completed" });
            (await noTrainer.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*trainer*");

            await svc.TrainerApprovalAsync(User(), id, new CompletionTrainerRequest { Approved = true });
            await svc.DecideAsync(User(), id, new CompletionDecisionRequest { Decision = "Completed", Grade = "A" });

            (await db.Trainees.SingleAsync(x => x.Id == t)).Status.Should().Be(TraineeStatus.Completed);
            (await db.TraineeStatusHistories.CountAsync(h => h.TraineeId == t && h.ToStatus == TraineeStatus.Completed)).Should().Be(1);
            var again = () => svc.DecideAsync(User(), id, new CompletionDecisionRequest { Decision = "Failed", Remarks = "x" });
            await again.Should().ThrowAsync<InvalidOperationException>();   // decided rows are frozen
        }

        [Fact]
        public async Task Certificate_is_unique_per_completion_and_reissue_replaces_it()
        {
            await using var db = NewDb();
            var (b, _) = await SeedAsync(db, 2, true);
            var svc = Svc(db);
            await svc.EvaluateAsync(User(), b);
            var cid = (await db.TrainingCompletions.SingleAsync()).Id;
            await svc.TrainerApprovalAsync(User(), cid, new CompletionTrainerRequest { Approved = true });
            await svc.DecideAsync(User(), cid, new CompletionDecisionRequest { Decision = "Completed" });

            var first = await svc.IssueCertificateAsync(User(), new CertificateIssueRequest { CompletionId = cid });
            var dup = () => svc.IssueCertificateAsync(User(), new CertificateIssueRequest { CompletionId = cid });
            await dup.Should().ThrowAsync<InvalidOperationException>();

            var re = await svc.ReissueCertificateAsync(User(), first.Id!, new CertificateReasonRequest { Remarks = "Name spelling" });
            var certs = await db.TrainingCertificates.ToListAsync();
            certs.Count(c => c.Status == TrainingCertificateStatus.Issued).Should().Be(1);
            certs.Single(c => c.Id == first.Id).Status.Should().Be(TrainingCertificateStatus.Cancelled);
            certs.Select(c => c.CertificateNumber).Distinct().Count().Should().Be(2);
            (await svc.VerifyAsync(User(), certs.Single(c => c.Id == re.Id).VerificationCode)).Should().NotBeNull();
        }

        [Fact]
        public async Task Conversion_can_only_start_for_a_completed_trainee()
        {
            await using var db = NewDb();
            await SeedAsync(db, 2, true, TraineeStatus.InTraining);
            var svc = Svc(db);
            var dto = new ConversionDto { TraineeId = "TR1", BranchId = "BR1", DepartmentId = "D1", DesignationId = "G1", ProposedJoiningDate = DateTime.Today };

            var early = () => svc.InitiateConversionAsync(User(), dto);
            (await early.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*completed*");
        }

        [Fact]
        public async Task User_outside_branch_scope_cannot_see_the_batch()
        {
            await using var db = NewDb();
            var (b, _) = await SeedAsync(db, 2, true);
            var other = Svc(db, all: false, "SOME-OTHER-BRANCH");
            var act = () => other.BatchAsync(User(), b);
            (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*not found*");
        }

        [Fact]
        public async Task Stipend_reports_and_figures_are_hidden_without_stipend_permission()
        {
            await using var db = NewDb();
            await SeedAsync(db, 2, true);
            var rep = new TrainingReportService(db, Scope(true));

            var act = () => rep.RunAsync(User(), new ReportQuery { Type = "stipend-register" }, includeStipend: false);
            await act.Should().ThrowAsync<UnauthorizedAccessException>();
            (await rep.LookupsAsync(User(), false)).Types.Should().NotContain(t => t.Restricted);

            var d = await rep.DashboardAsync(User(), includeStipend: false);
            d.StipendVisible.Should().BeFalse();
            d.MonthlyStipendExpense.Should().BeNull();
            d.Expense.Should().BeEmpty();
            d.TotalTrainees.Should().Be(1);
            d.ActiveBatches.Should().Be(1);
        }

        [Fact]
        public async Task Trainee_register_report_returns_scoped_rows()
        {
            await using var db = NewDb();
            await SeedAsync(db, 2, true);
            var all = await new TrainingReportService(db, Scope(true)).RunAsync(User(), new ReportQuery { Type = "trainee-register" }, false);
            all.Rows.Should().HaveCount(1);
            var none = await new TrainingReportService(db, Scope(false, "OTHER")).RunAsync(User(), new ReportQuery { Type = "trainee-register" }, false);
            none.Rows.Should().BeEmpty();
        }
    }
}
