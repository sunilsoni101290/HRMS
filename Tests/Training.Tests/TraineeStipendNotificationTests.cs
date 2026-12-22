using Application.Services.Training;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Training.Tests
{
    /// <summary>Trainee Self Service Portal Phase 7: own stipend visibility and derived notifications. EF InMemory, real ApplicationDbContext.</summary>
    public class TraineeStipendNotificationTests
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

        private static Trainee NewTrainee(string id, string code) => new()
        {
            Id = id, TenantId = Tenant, TraineeCode = code, FullName = "Trainee " + code, Gender = "Male", TrainingCategoryId = "CAT1", BranchId = "BR1",
            LegalClassification = "Intern", JoiningDate = DateTime.Today.AddDays(-60), Status = TraineeStatus.InTraining, CompanyId = "C1", CreatedBy = "seed"
        };

        private static TraineeStipendRun Run(string id, string status, int month) => new()
        {
            Id = id, TenantId = Tenant, RunNumber = "SR-" + id, PeriodYear = DateTime.Today.Year, PeriodMonth = month, PeriodFrom = new DateTime(DateTime.Today.Year, month, 1), PeriodTo = new DateTime(DateTime.Today.Year, month, 28),
            Status = status, PaidOn = status == TraineeStipendRunStatus.Paid ? DateTime.UtcNow : null, ApprovedOn = DateTime.UtcNow, CreatedBy = "seed"
        };

        private static TraineeStipendRunLine Line(string id, string run, string trainee, int month, decimal net, bool excluded = false) => new()
        {
            Id = id, TenantId = Tenant, RunId = run, TraineeId = trainee, PeriodYear = DateTime.Today.Year, PeriodMonth = month, StructureCode = "STP-1", Rate = 5000, PeriodDays = 30, PayableDays = 28,
            GrossAmount = net + 100, DeductionAmount = 100, NetAmount = net, Excluded = excluded, CreatedBy = "seed"
        };

        /// <summary>TA and TB. Runs: R1 Paid (Jan), R2 Approved (Feb), R3 Draft (Mar), R4 Cancelled (Apr).</summary>
        private static ApplicationDbContext SeedStipend()
        {
            var db = NewDb();
            db.Trainees.AddRange(NewTrainee("TA", "TRN-A"), NewTrainee("TB", "TRN-B"));
            db.TraineeStipendRuns.AddRange(Run("R1", TraineeStipendRunStatus.Paid, 1), Run("R2", TraineeStipendRunStatus.Approved, 2), Run("R3", TraineeStipendRunStatus.Draft, 3), Run("R4", TraineeStipendRunStatus.Cancelled, 4));
            db.TraineeStipendRunLines.AddRange(Line("L1", "R1", "TA", 1, 4000), Line("L2", "R2", "TA", 2, 4500), Line("L3", "R3", "TA", 3, 9999), Line("L4", "R4", "TA", 4, 9999), Line("L5", "R1", "TB", 1, 7000), Line("L6", "R2", "TA", 2, 1, excluded: true));
            db.SaveChanges();
            return db;
        }

        [Fact]
        public async Task Trainee_sees_only_own_approved_or_paid_non_excluded_lines()
        {
            var p = await new TraineeStipendService(SeedStipend()).StipendAsync("TA", Tenant);
            p.Payments.Select(x => x.LineId).Should().BeEquivalentTo(new[] { "L1", "L2" });
            p.TotalPaid.Should().Be(4000m);
            p.PendingNet.Should().Be(4500m);
            p.Payments.Single(x => x.LineId == "L1").IsPaid.Should().BeTrue();
            p.Payments.Single(x => x.LineId == "L2").IsPaid.Should().BeFalse();
        }

        [Fact]
        public async Task Payslip_is_available_only_for_own_visible_line()
        {
            var s = new TraineeStipendService(SeedStipend());
            (await s.PayslipAsync("TA", Tenant, "L1")).Net.Should().Be(4000m);
            await Assert.ThrowsAnyAsync<Exception>(() => s.PayslipAsync("TA", Tenant, "L5"));   // someone else's
            await Assert.ThrowsAnyAsync<Exception>(() => s.PayslipAsync("TA", Tenant, "L3"));   // draft run
            await Assert.ThrowsAnyAsync<Exception>(() => s.PayslipAsync("TA", Tenant, "L4"));   // cancelled run
            await Assert.ThrowsAnyAsync<Exception>(() => s.PayslipAsync("TA", Tenant, "L6"));   // excluded line
        }

        [Fact]
        public async Task Current_assignment_is_detected()
        {
            var db = SeedStipend();
            db.TraineeStipendAssignments.Add(new TraineeStipendAssignment { Id = "A1", TenantId = Tenant, TraineeId = "TA", StructureId = "S1", StructureCode = "STP-1", StructureVersion = 1, Amount = 5000, EffectiveFrom = DateTime.Today.AddDays(-10), CreatedBy = "seed" });
            db.TraineeStipendAssignments.Add(new TraineeStipendAssignment { Id = "A2", TenantId = Tenant, TraineeId = "TA", StructureId = "S1", StructureCode = "OLD", StructureVersion = 1, Amount = 3000, EffectiveFrom = DateTime.Today.AddDays(-100), EffectiveTo = DateTime.Today.AddDays(-11), CreatedBy = "seed" });
            db.TraineeStipendAssignments.Add(new TraineeStipendAssignment { Id = "A3", TenantId = Tenant, TraineeId = "TB", StructureId = "S1", StructureCode = "OTHER", StructureVersion = 1, Amount = 9000, EffectiveFrom = DateTime.Today.AddDays(-10), CreatedBy = "seed" });
            await db.SaveChangesAsync();
            var p = await new TraineeStipendService(db).StipendAsync("TA", Tenant);
            p.Current!.Amount.Should().Be(5000m);
            p.History.Should().ContainSingle().Which.StructureCode.Should().Be("OLD");
        }

        private static ApplicationDbContext SeedNotes()
        {
            var db = SeedStipend();
            db.TraineeUserMappings.Add(new TraineeUserMapping { Id = "M1", TenantId = Tenant, TraineeId = "TA", UserId = "UA", CreatedBy = "seed" });
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "PRG-001", Name = "CNC Basics", TrainingCategoryId = "CAT1", Status = TrainingProgramStatus.Active, CreatedBy = "seed" });
            db.TrainingBatches.Add(new TrainingBatch { Id = "B1", TenantId = Tenant, Code = "BAT-1", Name = "Batch 1", TrainingProgramId = "P1", BranchId = "BR1", Capacity = 10, StartDate = DateTime.Today.AddDays(-30), EndDate = DateTime.Today.AddDays(30), Status = TrainingBatchStatus.Ongoing, CreatedBy = "seed" });
            db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "E1", TenantId = Tenant, TrainingBatchId = "B1", TraineeId = "TA", Status = "Enrolled", EnrolledOn = DateTime.UtcNow, CreatedBy = "seed" });
            db.TrainingAssignments.Add(new TrainingAssignment { Id = "AG1", TenantId = Tenant, Code = "ASG-1", TrainingBatchId = "B1", Title = "Lathe report", DueDate = DateTime.Now.AddDays(3), MaxMarks = 10, Status = AssignmentStatus.Published, CreatedBy = "seed", CreatedOn = DateTime.UtcNow });
            db.TrainingAssignments.Add(new TrainingAssignment { Id = "AG2", TenantId = Tenant, Code = "ASG-2", TrainingBatchId = "B1", Title = "Draft task", DueDate = DateTime.Now.AddDays(3), MaxMarks = 10, Status = AssignmentStatus.Draft, CreatedBy = "seed", CreatedOn = DateTime.UtcNow });
            db.SaveChanges();
            return db;
        }

        [Fact]
        public async Task Notifications_are_derived_once_and_only_for_the_trainee()
        {
            var db = SeedNotes(); var s = new TraineeNotificationService(db);
            var first = await s.ListAsync("TA", Tenant, false);
            first.Items.Select(x => x.Category).Should().Contain(new[] { "Assignment", "Stipend" });
            first.Items.Should().NotContain(x => x.Title.Contains("Draft task"));          // draft assignment is not announced
            first.Items.Count(x => x.Category == "Stipend").Should().Be(2);                 // L1 paid + L2 approved, never draft / cancelled / someone else's
            var n = first.Items.Count;
            (await s.ListAsync("TA", Tenant, false)).Items.Count.Should().Be(n);           // second call creates nothing new
            (await s.ListAsync("TB", Tenant, false)).Items.Should().NotContain(x => x.Category == "Assignment");
        }

        [Fact]
        public async Task Mark_read_changes_unread_and_cannot_touch_another_trainees_notification()
        {
            var db = SeedNotes(); var s = new TraineeNotificationService(db);
            var list = await s.ListAsync("TA", Tenant, false);
            var before = list.Unread; before.Should().BeGreaterThan(1);
            await s.MarkReadAsync("TA", Tenant, list.Items[0].Id);
            (await s.UnreadCountAsync("TA", Tenant)).Should().Be(before - 1);
            await Assert.ThrowsAnyAsync<Exception>(() => s.MarkReadAsync("TB", Tenant, list.Items[1].Id));
            await s.MarkAllReadAsync("TA", Tenant);
            (await s.UnreadCountAsync("TA", Tenant)).Should().Be(0);
            (await s.ListAsync("TA", Tenant, true)).Items.Should().BeEmpty();
        }

        [Fact]
        public async Task Graded_assignment_notifies_with_marks_and_a_new_attempt_notifies_again()
        {
            var db = SeedNotes(); var s = new TraineeNotificationService(db);
            db.TrainingAssignmentSubmissions.Add(new TrainingAssignmentSubmission { Id = "S1", TenantId = Tenant, TrainingAssignmentId = "AG1", TraineeId = "TA", SubmittedOn = DateTime.UtcNow, AttemptCount = 1, Status = AssignmentSubmissionStatus.Returned, Feedback = "fix", GradedOn = DateTime.UtcNow, CreatedBy = "seed" });
            await db.SaveChangesAsync();
            (await s.ListAsync("TA", Tenant, false)).Items.Should().Contain(x => x.Title.StartsWith("Assignment returned"));
            var sub = await db.TrainingAssignmentSubmissions.SingleAsync(); sub.AttemptCount = 2; sub.Status = AssignmentSubmissionStatus.Graded; sub.Marks = 8; sub.GradedOn = DateTime.UtcNow; await db.SaveChangesAsync();
            var items = (await s.ListAsync("TA", Tenant, false)).Items;
            items.Should().Contain(x => x.Title.StartsWith("Assignment graded") && x.Message!.Contains("8"));
            items.Should().Contain(x => x.Title.StartsWith("Assignment returned"));        // earlier event is kept
        }
    }
}
