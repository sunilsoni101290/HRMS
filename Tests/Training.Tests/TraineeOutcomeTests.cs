using Application.DTOs.Training;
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
    /// <summary>Trainee Self Service Portal Phase 6: feedback, completion progress and certificates. EF InMemory, real ApplicationDbContext.</summary>
    public class TraineeOutcomeTests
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

        /// <summary>TA (user UA) and TB (user UB) enrolled in B1 Ongoing; TA also in B2 Planned. TC is in nothing.</summary>
        private static ApplicationDbContext Seed()
        {
            var db = NewDb();
            db.Trainees.AddRange(NewTrainee("TA", "TRN-A"), NewTrainee("TB", "TRN-B"), NewTrainee("TC", "TRN-C"));
            db.TraineeUserMappings.AddRange(new TraineeUserMapping { Id = "M1", TenantId = Tenant, TraineeId = "TA", UserId = "UA", CreatedBy = "seed" }, new TraineeUserMapping { Id = "M2", TenantId = Tenant, TraineeId = "TB", UserId = "UB", CreatedBy = "seed" });
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "PRG-001", Name = "CNC Basics", TrainingCategoryId = "CAT1", Status = TrainingProgramStatus.Active, CreatedBy = "seed" });
            db.TrainingBatches.Add(new TrainingBatch { Id = "B1", TenantId = Tenant, Code = "BAT-1", Name = "Batch 1", TrainingProgramId = "P1", BranchId = "BR1", Capacity = 10, StartDate = DateTime.Today.AddDays(-30), EndDate = DateTime.Today.AddDays(30), Status = TrainingBatchStatus.Ongoing, CreatedBy = "seed" });
            db.TrainingBatches.Add(new TrainingBatch { Id = "B2", TenantId = Tenant, Code = "BAT-2", Name = "Batch 2", TrainingProgramId = "P1", BranchId = "BR1", Capacity = 10, StartDate = DateTime.Today.AddDays(10), EndDate = DateTime.Today.AddDays(60), Status = TrainingBatchStatus.Planned, CreatedBy = "seed" });
            void Enr(string id, string t, string b) => db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = id, TenantId = Tenant, TrainingBatchId = b, TraineeId = t, Status = "Enrolled", EnrolledOn = DateTime.UtcNow, CreatedBy = "seed" });
            Enr("E1", "TA", "B1"); Enr("E2", "TB", "B1"); Enr("E3", "TA", "B2");
            db.SaveChanges();
            return db;
        }

        private static TraineeFeedbackSave Fb(string batch = "B1", int r = 4) => new() { BatchId = batch, ContentRating = r, TrainerRating = r, FacilityRating = r, OverallRating = r, Comments = "  good  " };

        [Fact]
        public async Task Feedback_lists_own_batches_and_opens_only_for_started_batches()
        {
            var l = await new TraineeOutcomeService(Seed()).FeedbackAsync("TA", Tenant);
            l.Should().HaveCount(2);
            l.Single(x => x.BatchId == "B1").CanSubmit.Should().BeTrue();
            l.Single(x => x.BatchId == "B2").CanSubmit.Should().BeFalse();
            (await new TraineeOutcomeService(Seed()).FeedbackAsync("TC", Tenant)).Should().BeEmpty();
        }

        [Fact]
        public async Task Submit_creates_one_feedback_and_second_save_edits_it()
        {
            var db = Seed(); var s = new TraineeOutcomeService(db);
            await s.SaveFeedbackAsync("TA", Tenant, "UA", Fb(r: 4));
            await s.SaveFeedbackAsync("TA", Tenant, "UA", Fb(r: 5));
            var rows = await db.TrainingFeedbacks.ToListAsync();
            rows.Should().HaveCount(1);
            rows[0].OverallRating.Should().Be(5); rows[0].Comments.Should().Be("good");
            (await s.FeedbackAsync("TA", Tenant)).Single(x => x.BatchId == "B1").Submitted.Should().BeTrue();
        }

        [Fact]
        public async Task Feedback_validation_and_batch_ownership()
        {
            var s = new TraineeOutcomeService(Seed());
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveFeedbackAsync("TA", Tenant, "UA", Fb(r: 0)));
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveFeedbackAsync("TA", Tenant, "UA", Fb(r: 6)));
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveFeedbackAsync("TA", Tenant, "UA", Fb("B2")));   // not started
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveFeedbackAsync("TC", Tenant, "UC", Fb("B1")));   // not enrolled
            var f = Fb(); f.Comments = new string('x', 1001);
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveFeedbackAsync("TA", Tenant, "UA", f));
        }

        [Fact]
        public async Task Feedback_recorded_by_hr_or_past_the_edit_window_cannot_be_changed()
        {
            var db = Seed(); var s = new TraineeOutcomeService(db);
            db.TrainingFeedbacks.Add(new TrainingFeedback { Id = "F1", TenantId = Tenant, TrainingBatchId = "B1", TraineeId = "TB", ContentRating = 3, TrainerRating = 3, FacilityRating = 3, OverallRating = 3, CreatedBy = "HR1", CreatedOn = DateTime.UtcNow });
            await db.SaveChangesAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveFeedbackAsync("TB", Tenant, "UB", Fb()));
            (await s.FeedbackAsync("TB", Tenant)).Single().CanSubmit.Should().BeFalse();

            await s.SaveFeedbackAsync("TA", Tenant, "UA", Fb());
            var f = await db.TrainingFeedbacks.SingleAsync(x => x.TraineeId == "TA"); f.CreatedOn = DateTime.UtcNow.AddDays(-10); await db.SaveChangesAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveFeedbackAsync("TA", Tenant, "UA", Fb(r: 2)));
        }

        [Fact]
        public async Task Certification_shows_only_own_completion_and_certificates()
        {
            var db = Seed();
            db.TrainingCompletions.Add(new TrainingCompletion { Id = "CP1", TenantId = Tenant, TraineeId = "TA", TrainingBatchId = "B1", Status = TrainingCompletionStatus.Completed, Grade = "A", CreatedBy = "seed" });
            db.TrainingCompletions.Add(new TrainingCompletion { Id = "CP2", TenantId = Tenant, TraineeId = "TB", TrainingBatchId = "B1", Status = TrainingCompletionStatus.InProgress, CreatedBy = "seed" });
            db.TrainingCertificates.Add(new TrainingCertificate { Id = "CE1", TenantId = Tenant, CertificateNumber = "CERT-1", VerificationCode = "V1", TraineeId = "TA", TrainingCompletionId = "CP1", TraineeName = "Trainee TRN-A", TraineeCode = "TRN-A", ProgramName = "CNC Basics", BatchName = "Batch 1", Status = TrainingCertificateStatus.Issued, CreatedBy = "seed" });
            db.TrainingCertificates.Add(new TrainingCertificate { Id = "CE2", TenantId = Tenant, CertificateNumber = "CERT-2", VerificationCode = "V2", TraineeId = "TB", TrainingCompletionId = "CP2", TraineeName = "Trainee TRN-B", TraineeCode = "TRN-B", ProgramName = "CNC Basics", BatchName = "Batch 1", Status = TrainingCertificateStatus.Issued, CreatedBy = "seed" });
            await db.SaveChangesAsync();
            var s = new TraineeOutcomeService(db);
            var p = await s.CertificationAsync("TA", Tenant);
            p.Completions.Single().Status.Should().Be(TrainingCompletionStatus.Completed);
            p.Certificates.Single().CertificateNumber.Should().Be("CERT-1");
            (await s.CertificateAsync("TA", Tenant, "CE1")).TraineeName.Should().Be("Trainee TRN-A");
            await Assert.ThrowsAnyAsync<Exception>(() => s.CertificateAsync("TA", Tenant, "CE2"));
        }
    }
}
