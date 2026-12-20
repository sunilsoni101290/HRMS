using System.Security.Claims;
using Application.DTOs.Dropdown;
using Application.DTOs.Training;
using Application.Interfaces;
using Application.Interfaces.Training;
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
    /// <summary>Trainee Self Service Portal Phase 2: profile, catalog, enrollment requests and HR approval. EF InMemory, real ApplicationDbContext.</summary>
    public class TraineeSelfServiceTests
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

        private static Trainee NewTrainee(string id, string code, string status = TraineeStatus.InTraining) => new()
        {
            Id = id, TenantId = Tenant, TraineeCode = code, FullName = "Trainee " + code, Gender = "Male", TrainingCategoryId = "CAT1", BranchId = "BR1",
            LegalClassification = "Intern", JoiningDate = DateTime.Today.AddDays(-30), Status = status, CompanyId = "C1", CreatedBy = "seed"
        };

        private static TrainingBatch NewBatch(string id, string code, int capacity, int startOffset, int endOffset, string branch = "BR1", string status = TrainingBatchStatus.Planned) => new()
        {
            Id = id, TenantId = Tenant, Code = code, Name = "Batch " + code, TrainingProgramId = "P1", BranchId = branch, Capacity = capacity,
            StartDate = DateTime.Today.AddDays(startOffset), EndDate = DateTime.Today.AddDays(endOffset), Status = status, CreatedBy = "seed"
        };

        /// <summary>Trainees TA, TB (branch BR1); program P1; open batches B1 (cap 2), B2 (cap 1), BX (other branch).</summary>
        private static ApplicationDbContext Seed()
        {
            var db = NewDb();
            db.Trainees.AddRange(NewTrainee("TA", "TRN-A"), NewTrainee("TB", "TRN-B"));
            db.TrainingPrograms.Add(new TrainingProgram { Id = "P1", TenantId = Tenant, Code = "PRG-001", Name = "CNC Basics", TrainingCategoryId = "CAT1", Status = TrainingProgramStatus.Active, TotalHours = 40, DurationDays = 10, CreatedBy = "seed" });
            db.TrainingBatches.AddRange(NewBatch("B1", "BAT-001", 2, 5, 15), NewBatch("B2", "BAT-002", 1, 40, 50), NewBatch("BX", "BAT-003", 5, 5, 15, branch: "BR2"));
            db.SaveChanges();
            return db;
        }

        [Fact]
        public async Task Profile_update_changes_only_contact_fields_and_validates_input()
        {
            var db = Seed(); var s = new TraineeSelfService(db);
            await FluentActions.Awaiting(() => s.UpdateProfileAsync("TA", Tenant, "UA", new TraineeProfileUpdateRequest { Email = "not-an-email" })).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => s.UpdateProfileAsync("TA", Tenant, "UA", new TraineeProfileUpdateRequest { Mobile = "abc" })).Should().ThrowAsync<InvalidOperationException>();

            await s.UpdateProfileAsync("TA", Tenant, "UA", new TraineeProfileUpdateRequest { Mobile = "+91 98765 43210", Email = "a@b.com", Address = "Pune" });
            var p = await s.ProfileAsync("TA", Tenant);
            p.Mobile.Should().Be("+91 98765 43210"); p.Email.Should().Be("a@b.com"); p.FullName.Should().Be("Trainee TRN-A"); p.Status.Should().Be(TraineeStatus.InTraining);
            (await s.ProfileAsync("TB", Tenant)).Mobile.Should().BeNull();
            db.TrainingAuditLogs.Should().ContainSingle(x => x.Action == "ProfileUpdated");
        }

        [Fact]
        public async Task Catalog_lists_open_batches_of_the_trainees_branch_only()
        {
            var s = new TraineeSelfService(Seed());
            var cat = await s.CatalogAsync("TA", Tenant, null);
            var p = cat.Should().ContainSingle().Subject;
            p.Batches.Select(b => b.Code).Should().BeEquivalentTo("BAT-001", "BAT-002");
            p.Batches.Should().OnlyContain(b => b.CanRequest);
            (await s.CatalogAsync("TA", Tenant, "no-such-program")).Should().BeEmpty();
        }

        [Fact]
        public async Task Request_creates_a_pending_record_and_blocks_duplicates()
        {
            var db = Seed(); var s = new TraineeSelfService(db);
            var id = await s.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "B1", Remarks = "keen" });
            (await db.TraineeEnrollmentRequests.FindAsync(id))!.Status.Should().Be(EnrollmentRequestStatus.Pending);
            db.TrainingBatchTrainees.Should().BeEmpty("a request never enrols by itself");

            await FluentActions.Awaiting(() => s.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "B1" })).Should().ThrowAsync<InvalidOperationException>();
            var cat = await s.CatalogAsync("TA", Tenant, null);
            cat[0].Batches.Single(b => b.Code == "BAT-001").MyState.Should().Be("Pending");
            (await s.MyRequestsAsync("TB", Tenant)).Should().BeEmpty("one trainee never sees another trainee's requests");
        }

        [Fact]
        public async Task Request_is_refused_for_other_branch_full_batch_clash_or_inactive_trainee()
        {
            var db = Seed(); var s = new TraineeSelfService(db);
            await FluentActions.Awaiting(() => s.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "BX" })).Should().ThrowAsync<InvalidOperationException>();

            db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "E1", TenantId = Tenant, TrainingBatchId = "B2", TraineeId = "TB", Status = "Enrolled", EnrolledOn = DateTime.UtcNow, CreatedBy = "seed" });
            db.SaveChanges();
            await FluentActions.Awaiting(() => s.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "B2" })).Should().ThrowAsync<InvalidOperationException>("capacity 1 and already taken");

            db.TrainingBatchTrainees.Add(new TrainingBatchTrainee { Id = "E2", TenantId = Tenant, TrainingBatchId = "B1", TraineeId = "TA", Status = "Enrolled", EnrolledOn = DateTime.UtcNow, CreatedBy = "seed" });
            db.TrainingBatches.Add(NewBatch("B3", "BAT-004", 5, 10, 20)); db.SaveChanges();
            await FluentActions.Awaiting(() => s.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "B3" })).Should().ThrowAsync<InvalidOperationException>("overlaps enrolled batch B1");

            db.Trainees.Add(NewTrainee("TC", "TRN-C", TraineeStatus.Completed)); db.SaveChanges();
            await FluentActions.Awaiting(() => s.RequestEnrollmentAsync("TC", Tenant, "UC", new EnrollmentRequestCreate { BatchId = "B1" })).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task A_trainee_can_cancel_only_their_own_pending_request()
        {
            var db = Seed(); var s = new TraineeSelfService(db);
            var id = await s.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "B1" });
            await FluentActions.Awaiting(() => s.CancelRequestAsync("TB", Tenant, "UB", id)).Should().ThrowAsync<InvalidOperationException>();
            await s.CancelRequestAsync("TA", Tenant, "UA", id);
            (await db.TraineeEnrollmentRequests.FindAsync(id))!.Status.Should().Be(EnrollmentRequestStatus.Cancelled);
            await FluentActions.Awaiting(() => s.CancelRequestAsync("TA", Tenant, "UA", id)).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Hr_approval_enrols_through_the_batch_rules_and_a_rule_failure_keeps_the_request_pending()
        {
            var db = Seed(); var self = new TraineeSelfService(db);
            var id = await self.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "B1" });

            var planning = new Mock<ITrainingPlanningService>();
            planning.SetupSequence(x => x.EnrollAsync(It.IsAny<ClaimsPrincipal>(), "B1", It.IsAny<BatchEnrollRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Capacity exceeded"))
                .ReturnsAsync(new TrainingActionResult());
            var admin = new TraineeEnrollmentAdminService(db, Scope(), planning.Object);

            await FluentActions.Awaiting(() => admin.ApproveAsync(Hr(), new EnrollmentRequestDecision { Id = id })).Should().ThrowAsync<InvalidOperationException>().WithMessage("Capacity exceeded");
            (await db.TraineeEnrollmentRequests.FindAsync(id))!.Status.Should().Be(EnrollmentRequestStatus.Pending);

            await admin.ApproveAsync(Hr(), new EnrollmentRequestDecision { Id = id, Remarks = "ok" });
            var r = (await db.TraineeEnrollmentRequests.FindAsync(id))!;
            r.Status.Should().Be(EnrollmentRequestStatus.Approved); r.DecidedBy.Should().Be("HR1");
            planning.Verify(x => x.EnrollAsync(It.IsAny<ClaimsPrincipal>(), "B1", It.Is<BatchEnrollRequest>(b => b.TraineeIds.Single() == "TA"), It.IsAny<CancellationToken>()), Times.Exactly(2));

            await FluentActions.Awaiting(() => admin.ApproveAsync(Hr(), new EnrollmentRequestDecision { Id = id })).Should().ThrowAsync<InvalidOperationException>("already decided");
        }

        [Fact]
        public async Task Rejection_needs_a_reason_and_the_list_filters_by_status()
        {
            var db = Seed(); var self = new TraineeSelfService(db);
            var id1 = await self.RequestEnrollmentAsync("TA", Tenant, "UA", new EnrollmentRequestCreate { BatchId = "B1" });
            await self.RequestEnrollmentAsync("TB", Tenant, "UB", new EnrollmentRequestCreate { BatchId = "B1" });
            var admin = new TraineeEnrollmentAdminService(db, Scope(), new Mock<ITrainingPlanningService>().Object);

            await FluentActions.Awaiting(() => admin.RejectAsync(Hr(), new EnrollmentRequestDecision { Id = id1, Remarks = " " })).Should().ThrowAsync<InvalidOperationException>();
            await admin.RejectAsync(Hr(), new EnrollmentRequestDecision { Id = id1, Remarks = "Not eligible" });

            (await admin.ListAsync(Hr(), new EnrollmentRequestQuery { Status = "Pending" })).Should().ContainSingle(x => x.TraineeCode == "TRN-B");
            (await admin.ListAsync(Hr(), new EnrollmentRequestQuery { Status = "Rejected" })).Should().ContainSingle(x => x.DecisionRemarks == "Not eligible");
            (await admin.ListAsync(Hr(), new EnrollmentRequestQuery())).Should().HaveCount(2);
            // a rejected trainee may ask again
            (await self.CatalogAsync("TA", Tenant, null))[0].Batches.Single(b => b.Code == "BAT-001").MyState.Should().Be("Rejected");
        }
    }
}
