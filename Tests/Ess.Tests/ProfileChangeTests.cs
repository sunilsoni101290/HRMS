using Application.DTOs.EmployeeProfile;
using Application.DTOs.Ess;
using Application.Interfaces.EmployeeInterface;
using Application.Services.Ess;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;

namespace Ess.Tests
{
    /// <summary>Profile change request rules on EF InMemory with the real ApplicationDbContext (filtered unique indexes are relational-only and not covered).</summary>
    public class ProfileChangeTests
    {
        private const string Tenant = "T1";

        private sealed class FakeTenant : ITenantService, ICurrentUserProvider
        {
            public string GetTenantId() => Tenant;
            public void SetTenantId(string tenantId) { }
            public string? GetUserId() => "U-emp";
        }

        private static ApplicationDbContext NewDb() => new(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new FakeTenant());

        private static (ProfileChangeService Svc, ApplicationDbContext Db, Mock<IEmployeeProfileService> Profile) Build()
        {
            var db = NewDb();
            // two employees + their logins: E1 (U-emp, the requester) and E2 (U-hr, an HR approver)
            foreach (var (id, user) in new[] { ("E1", "U-emp"), ("E2", "U-hr") })
            {
                db.Employees.Add(new Employee { Id = id, TenantId = Tenant, EmployeeCode = id, FirstName = id, CompanyId = "C1", ShiftId = "S1", CreatedBy = "seed" });
                db.Users.Add(new User { Id = user, TenantId = Tenant, Username = user, PasswordHash = "x", CompanyId = "C1", EmployeeId = id, CreatedBy = "seed" });
            }
            db.SaveChanges();
            var p = new Mock<IEmployeeProfileService>();
            p.Setup(x => x.GetExtrasAsync(It.IsAny<string>(), It.IsAny<string?>(), false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ProfileExtrasDto
                {
                    Personal = new ProfilePersonalDto { FatherName = "Old Father", BloodGroup = "O+" },
                    Contact = new ProfileContactDto { City = "Surat", PersonalEmail = "old@x.com" }
                });
            return (new ProfileChangeService(db, p.Object), db, p);
        }

        private static ProfileChangeSubmit Personal(params (string K, string? V)[] f)
            => new() { Category = "Personal", Fields = f.ToDictionary(x => x.K, x => x.V) };

        [Fact]
        public async Task Submit_keeps_only_changed_fields_and_records_old_value()
        {
            var (s, db, _) = Build();
            await s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "New Father"), ("bloodGroup", "O+")));
            var r = await db.EmployeeProfileChangeRequests.Include(x => x.Items).SingleAsync();
            r.Status.Should().Be(ProfileChangeStatus.Pending);
            r.EmployeeId.Should().Be("E1");
            r.Items.Should().ContainSingle().Which.Should().Match<EmployeeProfileChangeItem>(i => i.FieldKey == "fatherName" && i.OldValue == "Old Father" && i.NewValue == "New Father");
        }

        [Fact]
        public async Task Submit_with_nothing_changed_is_rejected()
        {
            var (s, _, _) = Build();
            await FluentActions.Awaiting(() => s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "Old Father")))).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Second_pending_request_for_same_section_is_blocked()
        {
            var (s, _, _) = Build();
            await s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "A")));
            await FluentActions.Awaiting(() => s.SubmitAsync("U-emp", Tenant, Personal(("motherName", "B")))).Should().ThrowAsync<InvalidOperationException>().WithMessage("*pending*");
        }

        [Theory]
        [InlineData("salary", "5")]           // not a self-service field
        [InlineData("personalEmail", "x@y.z")] // belongs to Contact, not Personal
        [InlineData("bloodGroup", "Z+")]      // invalid value
        public async Task Invalid_fields_are_rejected(string key, string value)
        {
            var (s, _, _) = Build();
            await FluentActions.Awaiting(() => s.SubmitAsync("U-emp", Tenant, Personal((key, value)))).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Another_employees_request_is_not_visible()
        {
            var (s, _, _) = Build();
            var res = await s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "A")));
            (await s.MyRequestAsync("U-hr", Tenant, res.Id!)).Should().BeNull();
            (await s.MyRequestAsync("U-emp", Tenant, res.Id!)).Should().NotBeNull();
        }

        [Fact]
        public async Task Employee_cannot_approve_own_request()
        {
            var (s, _, _) = Build();
            var res = await s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "A")));
            await FluentActions.Awaiting(() => s.ReviewAsync("U-emp", Tenant, res.Id!, new ProfileChangeReview { Approve = true })).Should().ThrowAsync<InvalidOperationException>().WithMessage("*own*");
        }

        [Fact]
        public async Task Approve_applies_merged_values_through_profile_service()
        {
            var (s, db, p) = Build();
            var res = await s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "New Father")));
            await s.ReviewAsync("U-hr", Tenant, res.Id!, new ProfileChangeReview { Approve = true });
            p.Verify(x => x.SavePersonalAsync("E1", It.Is<ProfilePersonalDto>(d => d.FatherName == "New Father" && d.BloodGroup == "O+"), Tenant, "U-hr", It.IsAny<CancellationToken>()), Times.Once);
            (await db.EmployeeProfileChangeRequests.SingleAsync()).Status.Should().Be(ProfileChangeStatus.Approved);
        }

        [Fact]
        public async Task Reject_needs_a_reason_and_does_not_touch_the_profile()
        {
            var (s, db, p) = Build();
            var res = await s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "A")));
            await FluentActions.Awaiting(() => s.ReviewAsync("U-hr", Tenant, res.Id!, new ProfileChangeReview { Approve = false })).Should().ThrowAsync<InvalidOperationException>();
            await s.ReviewAsync("U-hr", Tenant, res.Id!, new ProfileChangeReview { Approve = false, Remarks = "Proof missing" });
            p.Verify(x => x.SavePersonalAsync(It.IsAny<string>(), It.IsAny<ProfilePersonalDto>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            (await db.EmployeeProfileChangeRequests.SingleAsync()).Status.Should().Be(ProfileChangeStatus.Rejected);
        }

        [Fact]
        public async Task Cancel_works_only_for_own_pending_request()
        {
            var (s, db, _) = Build();
            var res = await s.SubmitAsync("U-emp", Tenant, Personal(("fatherName", "A")));
            await FluentActions.Awaiting(() => s.CancelAsync("U-hr", Tenant, res.Id!)).Should().ThrowAsync<InvalidOperationException>();
            await s.CancelAsync("U-emp", Tenant, res.Id!);
            (await db.EmployeeProfileChangeRequests.SingleAsync()).Status.Should().Be(ProfileChangeStatus.Cancelled);
            await FluentActions.Awaiting(() => s.CancelAsync("U-emp", Tenant, res.Id!)).Should().ThrowAsync<InvalidOperationException>();
        }
    }
}
