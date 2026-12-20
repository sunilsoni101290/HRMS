using Application.DTOs.Attendances;
using Application.DTOs.Leaves;
using Application.Interfaces.Attendances;
using Application.Interfaces.EmployeeInterface;
using Application.Interfaces.Leaves;
using Application.Services.Ess;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;
using static Domain.Enums.EnumExtensions;

namespace Ess.Tests
{
    public class AttendanceLeaveTests
    {
        private const string Tenant = "T1";
        private sealed class FakeTenant : ITenantService, ICurrentUserProvider
        {
            public string GetTenantId() => Tenant;
            public void SetTenantId(string tenantId) { }
            public string? GetUserId() => "U1";
        }

        private static ApplicationDbContext NewDb()
        {
            var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new FakeTenant());
            foreach (var (id, user) in new[] { ("E1", "U1"), ("E2", "U2") })
            {
                db.Employees.Add(new Employee { Id = id, TenantId = Tenant, EmployeeCode = id, FirstName = id, CompanyId = "C1", ShiftId = "S1", CreatedBy = "seed" });
                db.Users.Add(new User { Id = user, TenantId = Tenant, Username = user, PasswordHash = "x", CompanyId = "C1", EmployeeId = id, CreatedBy = "seed" });
            }
            db.SaveChanges();
            return db;
        }

        private static ProfileChangeService Profile(ApplicationDbContext db) => new(db, new Mock<IEmployeeProfileService>().Object);

        [Fact]
        public async Task Calendar_kpis_follow_the_shared_day_classification()
        {
            var db = NewDb();
            var days = new List<AttendanceCalendarDayDto>();
            string[] st = { "Present", "Present", "Late", "HalfDay", "Absent", "Leave", "WeekOff", "Holiday", "None" };
            for (int i = 0; i < st.Length; i++) days.Add(new AttendanceCalendarDayDto { Date = new DateTime(2026, 12, i + 1), Status = st[i], TotalWorkingHours = st[i] == "Present" ? 9 : 0 });
            var att = new Mock<IAttendanceService>();
            att.Setup(a => a.GetCalendarAsync("E1", 12, 2026, Tenant)).ReturnsAsync(days);
            var r = await new EssAttendanceService(db, att.Object, Profile(db)).CalendarAsync("U1", Tenant, 2026, 12);
            r.HasEmployee.Should().BeTrue();
            r.Kpis.PresentDays.Should().Be(4);            // Present x2 + Late + HalfDay
            r.Kpis.AbsentDays.Should().Be(1); r.Kpis.LeaveDays.Should().Be(1); r.Kpis.WeekOffDays.Should().Be(1); r.Kpis.Holidays.Should().Be(1);
            r.Insights.WorkingDays.Should().Be(6);        // everything except WeekOff / Holiday / None
            r.Kpis.AttendancePercent.Should().Be(66.7m);
            r.Insights.AvgDailyHours.Should().Be(9);
        }

        [Fact]
        public async Task Calendar_asks_the_attendance_service_for_the_callers_own_employee_only()
        {
            var db = NewDb();
            var att = new Mock<IAttendanceService>();
            att.Setup(a => a.GetCalendarAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>())).ReturnsAsync(new List<AttendanceCalendarDayDto>());
            await new EssAttendanceService(db, att.Object, Profile(db)).CalendarAsync("U2", Tenant, 2026, 12);
            att.Verify(a => a.GetCalendarAsync("E2", 12, 2026, Tenant), Times.Once);
            att.Verify(a => a.GetCalendarAsync("E1", It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()), Times.Never);
        }

        private static async Task<string> SeedLeave(ApplicationDbContext db, string emp, ApprovalStatus s, DateTime from)
        {
            var l = new LeaveApplication { Id = Guid.NewGuid().ToString(), TenantId = Tenant, CompanyId = "C1", EmployeeId = emp, LeaveTypeId = "LT1", FromDate = from, ToDate = from, TotalDays = 1, Status = s, CreatedBy = "seed" };
            db.LeaveApplications.Add(l); await db.SaveChangesAsync(); return l.Id;
        }

        [Fact]
        public async Task Cancel_rejects_other_employees_requests_and_started_leave_but_cancels_own_pending()
        {
            var db = NewDb();
            var leave = new Mock<ILeaveApplicationService>();
            leave.Setup(x => x.CancelLeaveAsync(It.IsAny<CancelLeaveRequestDto>())).ReturnsAsync(true);
            var svc = new EssLeaveService(db, Profile(db), leave.Object);

            var others = await SeedLeave(db, "E2", ApprovalStatus.Pending, DateTime.Today.AddDays(5));
            var past = await SeedLeave(db, "E1", ApprovalStatus.Approved, DateTime.Today.AddDays(-2));
            var own = await SeedLeave(db, "E1", ApprovalStatus.Pending, DateTime.Today.AddDays(5));

            await FluentActions.Awaiting(() => svc.CancelAsync("U1", Tenant, others)).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => svc.CancelAsync("U1", Tenant, past)).Should().ThrowAsync<InvalidOperationException>().WithMessage("*HR*");
            await svc.CancelAsync("U1", Tenant, own);
            leave.Verify(x => x.CancelLeaveAsync(It.Is<CancelLeaveRequestDto>(d => d.LeaveApplicationId == own && d.CancelledBy == "U1")), Times.Once);
            leave.Verify(x => x.CancelLeaveAsync(It.Is<CancelLeaveRequestDto>(d => d.LeaveApplicationId == others)), Times.Never);
        }

        [Fact]
        public async Task My_leave_lists_only_own_requests_and_flags_cancellable_ones()
        {
            var db = NewDb();
            var year = DateTime.Today.Year;
            await SeedLeave(db, "E2", ApprovalStatus.Pending, new DateTime(year, 6, 1));
            await SeedLeave(db, "E1", ApprovalStatus.Rejected, new DateTime(year, 6, 2));
            await SeedLeave(db, "E1", ApprovalStatus.Pending, new DateTime(year, 6, 3));
            var r = await new EssLeaveService(db, Profile(db), new Mock<ILeaveApplicationService>().Object).MyLeaveAsync("U1", Tenant, year);
            r.Requests.Should().HaveCount(2);
            r.Requests.Single(x => x.Status == "Pending").CanCancel.Should().BeTrue();
            r.Requests.Single(x => x.Status == "Rejected").CanCancel.Should().BeFalse();
        }
    }
}
