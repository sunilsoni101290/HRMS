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
    /// <summary>Trainee Self Service Portal Phase 5: online exams, scoring, deadline, isolation, HR question rules. EF InMemory, real ApplicationDbContext.</summary>
    public class TraineeExamTests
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

        private static OnlineExamQuestion Q(string id, int order, string correct, decimal marks = 1) => new()
        {
            Id = id, TenantId = Tenant, TrainingAssessmentId = "AS1", SortOrder = order, Text = "Question " + id, OptionA = "a", OptionB = "b", OptionC = "c", OptionD = "d", CorrectOption = correct, Marks = marks, CreatedBy = "seed", CreatedOn = DateTime.UtcNow
        };

        /// <summary>TA, TB in B1; TC in B2. AS1 (B1, max 10, pass 5, 4 questions) published; AS2 (B1) has no exam; AS3 (B2) published.</summary>
        private static ApplicationDbContext Seed(bool published = true, DateTime? opens = null, DateTime? closes = null)
        {
            var db = NewDb();
            db.Trainees.AddRange(NewTrainee("TA", "TRN-A"), NewTrainee("TB", "TRN-B"), NewTrainee("TC", "TRN-C"));
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "PRG-001", Name = "CNC Basics", TrainingCategoryId = "CAT1", Status = TrainingProgramStatus.Active, CreatedBy = "seed" });
            foreach (var b in new[] { "B1", "B2" })
                db.TrainingBatches.Add(new TrainingBatch { Id = b, TenantId = Tenant, Code = "BAT-" + b, Name = "Batch " + b, TrainingProgramId = "P1", BranchId = "BR1", Capacity = 10,
                    StartDate = DateTime.Today.AddDays(-30), EndDate = DateTime.Today.AddDays(30), Status = TrainingBatchStatus.Ongoing, CreatedBy = "seed" });
            void Enr(string t, string b) => db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "BT" + t, TenantId = Tenant, TrainingBatchId = b, TraineeId = t, Status = "Enrolled", EnrolledOn = DateTime.UtcNow, CreatedBy = "seed" });
            Enr("TA", "B1"); Enr("TB", "B1"); Enr("TC", "B2");
            TrainingAssessment As(string id, string batch) => new() { Id = id, TenantId = Tenant, Code = "ASM-" + id, TrainingBatchId = batch, Title = "Exam " + id, AssessmentType = "Quiz", AssessmentDate = DateTime.Today, MaxMarks = 10, PassMarks = 5, Status = TrainingAssessmentStatus.Scheduled, CreatedBy = "seed" };
            db.TrainingAssessments.AddRange(As("AS1", "B1"), As("AS2", "B1"), As("AS3", "B2"));
            db.OnlineExamQuestions.AddRange(Q("Q1", 1, "A"), Q("Q2", 2, "B"), Q("Q3", 3, "C"), Q("Q4", 4, "D"));
            db.OnlineExamConfigs.Add(new OnlineExamConfig { Id = "C1", TenantId = Tenant, TrainingAssessmentId = "AS1", DurationMinutes = 30, IsPublished = published, OpensOn = opens, ClosesOn = closes, ShowAnswersAfterSubmit = true, CreatedBy = "seed" });
            db.OnlineExamConfigs.Add(new OnlineExamConfig { Id = "C3", TenantId = Tenant, TrainingAssessmentId = "AS3", DurationMinutes = 30, IsPublished = true, CreatedBy = "seed" });
            db.OnlineExamQuestions.Add(new OnlineExamQuestion { Id = "Q9", TenantId = Tenant, TrainingAssessmentId = "AS3", SortOrder = 1, Text = "Other batch", OptionA = "a", OptionB = "b", CorrectOption = "A", Marks = 1, CreatedBy = "seed" });
            db.SaveChanges();
            return db;
        }

        private static ExamSubmitRequest Answers(params (string q, string o)[] a) => new() { Answers = a.Select(x => new ExamAnswerRequest { QuestionId = x.q, Option = x.o }).ToList() };

        [Fact]
        public async Task Overview_lists_only_published_exams_of_own_batch()
        {
            var s = new TraineeExamService(Seed());
            (await s.OverviewAsync("TA", Tenant)).Exams.Select(x => x.AssessmentId).Should().BeEquivalentTo(new[] { "AS1" });
            (await s.OverviewAsync("TC", Tenant)).Exams.Select(x => x.AssessmentId).Should().BeEquivalentTo(new[] { "AS3" });
        }

        [Fact]
        public async Task Unpublished_or_foreign_exam_cannot_be_started()
        {
            var s = new TraineeExamService(Seed(published: false));
            await Assert.ThrowsAnyAsync<Exception>(() => s.StartAsync("TA", Tenant, "U1", "AS1"));
            var s2 = new TraineeExamService(Seed());
            await Assert.ThrowsAnyAsync<Exception>(() => s2.StartAsync("TA", Tenant, "U1", "AS3"));
            await Assert.ThrowsAnyAsync<Exception>(() => s2.StartAsync("TA", Tenant, "U1", "AS2"));
        }

        [Fact]
        public async Task Exam_outside_its_window_cannot_be_started()
        {
            await Assert.ThrowsAnyAsync<Exception>(() => new TraineeExamService(Seed(opens: DateTime.Now.AddHours(2))).StartAsync("TA", Tenant, "U1", "AS1"));
            await Assert.ThrowsAnyAsync<Exception>(() => new TraineeExamService(Seed(closes: DateTime.Now.AddHours(-1))).StartAsync("TA", Tenant, "U1", "AS1"));
        }

        [Fact]
        public async Task Session_never_contains_the_correct_answer_and_start_is_resumable()
        {
            var s = new TraineeExamService(Seed());
            var a = await s.StartAsync("TA", Tenant, "U1", "AS1");
            a.Questions.Should().HaveCount(4);
            a.RemainingSeconds.Should().BeInRange(1700, 1800);
            System.Text.Json.JsonSerializer.Serialize(a).Should().NotContain("CorrectOption\":\"A");
            var b = await s.StartAsync("TA", Tenant, "U1", "AS1");
            b.Questions.Should().HaveCount(4);
        }

        [Fact]
        public async Task Submit_scores_scales_and_writes_the_assessment_result()
        {
            var db = Seed(); var s = new TraineeExamService(db);
            await s.StartAsync("TA", Tenant, "U1", "AS1");
            var r = await s.SubmitAsync("TA", Tenant, "U1", "AS1", Answers(("Q1", "A"), ("Q2", "B"), ("Q3", "A"), ("Q4", "")));
            r.CorrectCount.Should().Be(2);
            r.Score.Should().Be(5m);          // 2 of 4 marks, scaled to max 10
            r.Result.Should().Be("Pass");
            var res = await db.TrainingAssessmentResults.SingleAsync(x => x.TraineeId == "TA");
            res.MarksObtained.Should().Be(5m); res.IsAbsent.Should().BeFalse();
            r.Review.Should().HaveCount(4);
            r.Review[0].CorrectOption.Should().Be("A");
        }

        [Fact]
        public async Task Autosaved_answers_count_when_submit_comes_without_answers()
        {
            var s = new TraineeExamService(Seed());
            await s.StartAsync("TA", Tenant, "U1", "AS1");
            await s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q1", Option = "A" });
            await s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q2", Option = "B" });
            await s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q2", Option = "C" });   // changed mind
            var r = await s.SubmitAsync("TA", Tenant, "U1", "AS1", null);
            r.CorrectCount.Should().Be(1);
            r.Score.Should().Be(2.5m);
            r.Result.Should().Be("Fail");
        }

        [Fact]
        public async Task Invalid_option_is_rejected_and_second_attempt_is_blocked()
        {
            var s = new TraineeExamService(Seed());
            await s.StartAsync("TA", Tenant, "U1", "AS1");
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q1", Option = "Z" }));
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q9", Option = "A" }));
            await s.SubmitAsync("TA", Tenant, "U1", "AS1", null);
            await Assert.ThrowsAnyAsync<Exception>(() => s.StartAsync("TA", Tenant, "U1", "AS1"));
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q1", Option = "A" }));
        }

        [Fact]
        public async Task Expired_attempt_is_auto_submitted_with_saved_answers()
        {
            var db = Seed(); var s = new TraineeExamService(db);
            await s.StartAsync("TA", Tenant, "U1", "AS1");
            await s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q1", Option = "A" });
            var at = await db.OnlineExamAttempts.SingleAsync(); at.DeadlineOn = DateTime.UtcNow.AddMinutes(-5); await db.SaveChangesAsync();
            var o = await s.OverviewAsync("TA", Tenant);
            o.Exams.Single().MyStatus.Should().Be("Submitted");
            (await db.OnlineExamAttempts.SingleAsync()).Status.Should().Be(ExamAttemptStatus.Expired);
            (await db.TrainingAssessmentResults.SingleAsync()).MarksObtained.Should().Be(2.5m);
            await Assert.ThrowsAnyAsync<Exception>(() => s.SaveAnswerAsync("TA", Tenant, "AS1", new ExamAnswerRequest { QuestionId = "Q2", Option = "B" }));
        }

        [Fact]
        public async Task Trainees_cannot_see_each_others_result()
        {
            var s = new TraineeExamService(Seed());
            await s.StartAsync("TA", Tenant, "U1", "AS1");
            await s.SubmitAsync("TA", Tenant, "U1", "AS1", Answers(("Q1", "A")));
            await Assert.ThrowsAnyAsync<Exception>(() => s.ResultAsync("TB", Tenant, "AS1"));
            (await s.OverviewAsync("TB", Tenant)).Results.Should().BeEmpty();
        }

        [Fact]
        public async Task Results_page_includes_marks_entered_by_hr()
        {
            var db = Seed();
            db.TrainingAssessmentResults.Add(new TrainingAssessmentResult { Id = "R1", TenantId = Tenant, TrainingAssessmentId = "AS2", TraineeId = "TA", MarksObtained = 3, CreatedBy = "seed" });
            db.TrainingAssessmentResults.Add(new TrainingAssessmentResult { Id = "R2", TenantId = Tenant, TrainingAssessmentId = "AS2", TraineeId = "TB", MarksObtained = 9, CreatedBy = "seed" });
            await db.SaveChangesAsync();
            var r = (await new TraineeExamService(db).OverviewAsync("TA", Tenant)).Results;
            r.Should().HaveCount(1);
            r[0].Result.Should().Be("Fail"); r[0].IsOnline.Should().BeFalse();
        }

        // ------------------------------------------------------------------ HR side
        private static ExamQuestionDto Dto(string correct = "A") => new() { TrainingAssessmentId = "AS2", Text = "New?", OptionA = "x", OptionB = "y", CorrectOption = correct, Marks = 2 };

        [Fact]
        public async Task Hr_question_validation()
        {
            var h = new TrainingExamAdminService(Seed(), Scope());
            await Assert.ThrowsAnyAsync<Exception>(() => h.SaveQuestionAsync(Hr(), Dto("C")));            // option C does not exist
            var d = Dto(); d.OptionB = "x"; await Assert.ThrowsAnyAsync<Exception>(() => h.SaveQuestionAsync(Hr(), d));   // identical options
            d = Dto(); d.Marks = 0; await Assert.ThrowsAnyAsync<Exception>(() => h.SaveQuestionAsync(Hr(), d));
            d = Dto(); d.OptionD = "z"; await Assert.ThrowsAnyAsync<Exception>(() => h.SaveQuestionAsync(Hr(), d));       // D without C
            (await h.SaveQuestionAsync(Hr(), Dto())).Should().NotBeNullOrEmpty();
        }

        [Fact]
        public async Task Hr_cannot_publish_without_questions_and_questions_freeze_after_an_attempt()
        {
            var db = Seed(); var h = new TrainingExamAdminService(db, Scope()); var s = new TraineeExamService(db);
            await Assert.ThrowsAnyAsync<Exception>(() => h.SaveConfigAsync(Hr(), new ExamConfigDto { TrainingAssessmentId = "AS2", DurationMinutes = 20, IsPublished = true }));
            await s.StartAsync("TA", Tenant, "U1", "AS1");
            var d = Dto(); d.TrainingAssessmentId = "AS1";
            await Assert.ThrowsAnyAsync<Exception>(() => h.SaveQuestionAsync(Hr(), d));
            await Assert.ThrowsAnyAsync<Exception>(() => h.DeleteQuestionAsync(Hr(), "Q1"));
        }

        [Fact]
        public async Task Hr_reset_lets_the_trainee_retake_and_clears_the_online_mark()
        {
            var db = Seed(); var h = new TrainingExamAdminService(db, Scope()); var s = new TraineeExamService(db);
            await s.StartAsync("TA", Tenant, "U1", "AS1");
            await s.SubmitAsync("TA", Tenant, "U1", "AS1", Answers(("Q1", "A")));
            var id = (await db.OnlineExamAttempts.SingleAsync()).Id;
            await h.ResetAttemptAsync(Hr(), id);
            (await db.TrainingAssessmentResults.SingleAsync()).MarksObtained.Should().BeNull();
            (await s.StartAsync("TA", Tenant, "U1", "AS1")).Questions.Should().HaveCount(4);
        }
    }
}
