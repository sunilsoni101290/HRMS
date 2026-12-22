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
    /// <summary>Trainee Self Service Portal Phase 4: assignments (trainee submit, HR grade / return) and data isolation. EF InMemory, real ApplicationDbContext.</summary>
    public class TraineeCourseworkTests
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

        private static TrainingAssignment Asg(string id, string batch, string status, int dueDays, bool late = false, decimal max = 10) => new()
        {
            Id = id, TenantId = Tenant, Code = "ASG-" + id, TrainingBatchId = batch, Title = "Task " + id, DueDate = DateTime.Now.AddDays(dueDays),
            MaxMarks = max, AllowLateSubmission = late, Status = status, CreatedBy = "seed"
        };

        /// <summary>TA, TB enrolled in B1; TC in B2. Assignments: A1 published open, A2 draft, A3 published in B2, A4 published overdue (no late), A5 published overdue (late allowed).</summary>
        private static ApplicationDbContext Seed()
        {
            var db = NewDb();
            db.Trainees.AddRange(NewTrainee("TA", "TRN-A"), NewTrainee("TB", "TRN-B"), NewTrainee("TC", "TRN-C"));
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "PRG-001", Name = "CNC Basics", TrainingCategoryId = "CAT1", Status = TrainingProgramStatus.Active, CreatedBy = "seed" });
            foreach (var b in new[] { "B1", "B2" })
                db.TrainingBatches.Add(new TrainingBatch { Id = b, TenantId = Tenant, Code = "BAT-" + b, Name = "Batch " + b, TrainingProgramId = "P1", BranchId = "BR1", Capacity = 10,
                    StartDate = DateTime.Today.AddDays(-30), EndDate = DateTime.Today.AddDays(30), Status = TrainingBatchStatus.Ongoing, CreatedBy = "seed" });
            void Enr(string t, string b) => db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "BT" + t, TenantId = Tenant, TrainingBatchId = b, TraineeId = t, Status = "Enrolled", EnrolledOn = DateTime.UtcNow, CreatedBy = "seed" });
            Enr("TA", "B1"); Enr("TB", "B1"); Enr("TC", "B2");
            db.TrainingAssignments.AddRange(Asg("A1", "B1", AssignmentStatus.Published, 3), Asg("A2", "B1", AssignmentStatus.Draft, 3), Asg("A3", "B2", AssignmentStatus.Published, 3),
                Asg("A4", "B1", AssignmentStatus.Published, -2), Asg("A5", "B1", AssignmentStatus.Published, -2, true));
            db.SaveChanges();
            return db;
        }

        private static AssignmentSubmitPayload Text(string t = "my answer") => new() { AnswerText = t };

        [Fact]
        public async Task Trainee_sees_only_published_assignments_of_own_batch()
        {
            var s = new TraineeCourseworkService(Seed());
            var a = await s.AssignmentsAsync("TA", Tenant);
            a.Select(x => x.Id).Should().BeEquivalentTo(new[] { "A1", "A4", "A5" });
            (await s.AssignmentsAsync("TC", Tenant)).Select(x => x.Id).Should().BeEquivalentTo(new[] { "A3" });
        }

        [Fact]
        public async Task Draft_and_other_batch_assignments_cannot_be_opened()
        {
            var s = new TraineeCourseworkService(Seed());
            await Assert.ThrowsAnyAsync<Exception>(() => s.AssignmentAsync("TA", Tenant, "A2"));
            await Assert.ThrowsAnyAsync<Exception>(() => s.AssignmentAsync("TA", Tenant, "A3"));
        }

        [Fact]
        public async Task Submit_needs_text_or_file()
        {
            var s = new TraineeCourseworkService(Seed());
            await Assert.ThrowsAnyAsync<Exception>(() => s.SubmitAsync("TA", Tenant, "U1", "A1", new AssignmentSubmitPayload()));
        }

        [Fact]
        public async Task Submit_creates_one_row_and_resubmit_increments_attempt()
        {
            var db = Seed(); var s = new TraineeCourseworkService(db);
            await s.SubmitAsync("TA", Tenant, "U1", "A1", Text());
            await s.SubmitAsync("TA", Tenant, "U1", "A1", Text("v2"));
            var rows = await db.TrainingAssignmentSubmissions.Where(x => x.TraineeId == "TA").ToListAsync();
            rows.Should().HaveCount(1);
            rows[0].AttemptCount.Should().Be(2);
            rows[0].AnswerText.Should().Be("v2");
        }

        [Fact]
        public async Task Resubmit_with_new_file_returns_old_path_for_cleanup()
        {
            var s = new TraineeCourseworkService(Seed());
            await s.SubmitAsync("TA", Tenant, "U1", "A1", new AssignmentSubmitPayload { StoredPath = "p/one.pdf", FileName = "one.pdf", Extension = ".pdf", FileSize = 10 });
            var r = await s.SubmitAsync("TA", Tenant, "U1", "A1", new AssignmentSubmitPayload { StoredPath = "p/two.pdf", FileName = "two.pdf", Extension = ".pdf", FileSize = 10 });
            r.ReplacedPath.Should().Be("p/one.pdf");
        }

        [Fact]
        public async Task Overdue_is_blocked_unless_late_allowed_and_late_is_flagged()
        {
            var db = Seed(); var s = new TraineeCourseworkService(db);
            await Assert.ThrowsAnyAsync<Exception>(() => s.SubmitAsync("TA", Tenant, "U1", "A4", Text()));
            await s.SubmitAsync("TA", Tenant, "U1", "A5", Text());
            (await db.TrainingAssignmentSubmissions.SingleAsync(x => x.TrainingAssignmentId == "A5")).IsLate.Should().BeTrue();
        }

        [Fact]
        public async Task Trainee_cannot_submit_to_another_batch_or_draft()
        {
            var s = new TraineeCourseworkService(Seed());
            await Assert.ThrowsAnyAsync<Exception>(() => s.SubmitAsync("TA", Tenant, "U1", "A3", Text()));
            await Assert.ThrowsAnyAsync<Exception>(() => s.SubmitAsync("TA", Tenant, "U1", "A2", Text()));
        }

        [Fact]
        public async Task Trainees_do_not_see_each_others_submission()
        {
            var s = new TraineeCourseworkService(Seed());
            await s.SubmitAsync("TA", Tenant, "U1", "A1", Text("A's work"));
            var b = await s.AssignmentAsync("TB", Tenant, "A1");
            b.Submission.Should().BeNull();
        }

        [Fact]
        public async Task Hr_grade_is_bounded_and_graded_submission_is_locked()
        {
            var db = Seed(); var t = new TraineeCourseworkService(db); var h = new TrainingAssignmentAdminService(db, Scope());
            var r = await t.SubmitAsync("TA", Tenant, "U1", "A1", Text());
            await Assert.ThrowsAnyAsync<Exception>(() => h.GradeAsync(Hr(), new AssignmentReviewRequest { SubmissionId = r.Id, Marks = 11 }));
            await h.GradeAsync(Hr(), new AssignmentReviewRequest { SubmissionId = r.Id, Marks = 8, Feedback = "Good" });
            (await db.TrainingAssignmentSubmissions.SingleAsync()).Status.Should().Be(AssignmentSubmissionStatus.Graded);
            await Assert.ThrowsAnyAsync<Exception>(() => t.SubmitAsync("TA", Tenant, "U1", "A1", Text("again")));
        }

        [Fact]
        public async Task Return_needs_feedback_and_reopens_submission()
        {
            var db = Seed(); var t = new TraineeCourseworkService(db); var h = new TrainingAssignmentAdminService(db, Scope());
            var r = await t.SubmitAsync("TA", Tenant, "U1", "A1", Text());
            await Assert.ThrowsAnyAsync<Exception>(() => h.ReturnAsync(Hr(), new AssignmentReviewRequest { SubmissionId = r.Id }));
            await h.ReturnAsync(Hr(), new AssignmentReviewRequest { SubmissionId = r.Id, Feedback = "Add diagram" });
            await t.SubmitAsync("TA", Tenant, "U1", "A1", Text("fixed"));
            (await db.TrainingAssignmentSubmissions.SingleAsync()).Status.Should().Be(AssignmentSubmissionStatus.Submitted);
        }

        [Fact]
        public async Task Hr_save_validates_and_delete_is_blocked_after_submission()
        {
            var db = Seed(); var h = new TrainingAssignmentAdminService(db, Scope()); var t = new TraineeCourseworkService(db);
            await Assert.ThrowsAnyAsync<Exception>(() => h.SaveAsync(Hr(), new AssignmentDto { TrainingBatchId = "B1", Title = " ", MaxMarks = 10, Status = AssignmentStatus.Draft, DueDate = DateTime.Now.AddDays(1) }));
            await Assert.ThrowsAnyAsync<Exception>(() => h.SaveAsync(Hr(), new AssignmentDto { TrainingBatchId = "B1", Title = "X", MaxMarks = 0, Status = AssignmentStatus.Draft, DueDate = DateTime.Now.AddDays(1) }));
            var id = await h.SaveAsync(Hr(), new AssignmentDto { TrainingBatchId = "B1", Title = "New one", MaxMarks = 20, Status = AssignmentStatus.Published, DueDate = DateTime.Now.AddDays(2) });
            (await db.TrainingAssignments.FindAsync(id))!.Code.Should().StartWith("ASG-");
            await t.SubmitAsync("TA", Tenant, "U1", id, Text());
            await Assert.ThrowsAnyAsync<Exception>(() => h.DeleteAsync(Hr(), id));
        }
    }
}
