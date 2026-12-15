using Application.DTOs.Attendances;
using Infrastructure.Interfaces;
using Application.Interfaces.Communication;
using Application.Services.Attendances;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;
using static Domain.Enums.EnumExtensions;

namespace APP.Tests.AttendanceRegularizationTests.Integration
{
    /// <summary>
    /// Service-level tests on EF InMemory. Covers request creation rules
    /// (type, duplicate, window, ownership) and cancellation. The multi-level
    /// approval/apply path depends on Department/Designation/RolePermission
    /// seed data and should be added once the suite builds locally.
    /// </summary>
    public class AttendanceRegularizationServiceTests
    {
        private const string TenantId = "T1";
        private const string EmpId = "EMP-1";

        private static async Task<(ApplicationDbContext ctx, AttendanceRegularizationService svc)> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            var tenant = new Mock<ITenantService>();
            tenant.Setup(x => x.GetTenantId()).Returns(TenantId);

            var ctx = new ApplicationDbContext(options, tenant.Object);

            ctx.Tenants.Add(new Tenant
            {
                Id = TenantId, Name = "T", Code = "T", Phone = "9999999999", Address = "A", Pincode = "123456",
                CountryId = "C", StateId = "S", CityId = "CI", CreatedBy = "SEED"
            });
            ctx.Shifts.Add(new Shift
            {
                Id = "SH-1", TenantId = TenantId, Name = "General", StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(18, 0, 0), HalfDayMinutes = 240, FullDayMinutes = 480,
                MinimumWorkingMinutes = 480, MaximumWorkingMinutes = 720, IsDefaultShift = true, CreatedBy = "SEED"
            });
            ctx.Employees.Add(new Employee
            {
                Id = EmpId, TenantId = TenantId, EmployeeCode = "E001", FirstName = "Test", LastName = "Emp",
                CompanyId = "CO", DepartmentId = "D", DesignationId = "DG", Phone = "9999999999",
                Address = "A", Pincode = "123456", JoiningDate = new DateTime(2024, 1, 1),
                EmploymentType = EmploymentType.Permanent, Gender = Gender.Male,
                MaritalStatus = MaritalStatus.Unmarried, ShiftId = "SH-1", CreatedBy = "SEED"
            });
            await ctx.SaveChangesAsync();

            var notifier = new Mock<INotificationService>();
            return (ctx, new AttendanceRegularizationService(ctx, notifier.Object));
        }

        private static RequestRegularizationDto Request(DateTime date, RegularizationType type = RegularizationType.MissingInAndOut) => new()
        {
            TenantId = TenantId,
            EmployeeId = EmpId,
            RegularizationType = type,
            Date = date.Date,
            RequestedFirstIn = date.Date.AddHours(9),
            RequestedLastOut = date.Date.AddHours(18),
            Reason = "Biometric device was offline"
        };

        [Fact]
        public async Task Create_ValidRequest_IsPendingWithRequestNumber()
        {
            var (_, svc) = await CreateAsync();
            var dto = await svc.CreateAsync(Request(DateTime.Today.AddDays(-1)));

            dto.RequestNumber.Should().StartWith("REG-");
            dto.Status.Should().Be(ApprovalStatus.Pending);
        }

        [Fact]
        public async Task Create_FutureDate_IsRejected()
        {
            var (_, svc) = await CreateAsync();
            var act = () => svc.CreateAsync(Request(DateTime.Today.AddDays(2)));
            await act.Should().ThrowAsync<Exception>();
        }

        [Fact]
        public async Task Create_DuplicateActiveRequest_IsRejected()
        {
            var (_, svc) = await CreateAsync();
            var date = DateTime.Today.AddDays(-2);
            await svc.CreateAsync(Request(date));

            var act = () => svc.CreateAsync(Request(date));
            await act.Should().ThrowAsync<Exception>();
        }

        [Fact]
        public async Task Create_MissingIn_WithoutInTime_IsRejected()
        {
            var (_, svc) = await CreateAsync();
            var r = Request(DateTime.Today.AddDays(-1), RegularizationType.MissingIn);
            r.RequestedFirstIn = null;

            var act = () => svc.CreateAsync(r);
            await act.Should().ThrowAsync<Exception>();
        }

        [Fact]
        public async Task Create_DoesNotTouchAttendanceOrLogs()
        {
            var (ctx, svc) = await CreateAsync();
            await svc.CreateAsync(Request(DateTime.Today.AddDays(-1)));

            (await ctx.Attendances.CountAsync()).Should().Be(0);
            (await ctx.AttendanceLogs.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task Cancel_ByRequester_MovesPendingToCancelled()
        {
            var (ctx, svc) = await CreateAsync();
            var dto = await svc.CreateAsync(Request(DateTime.Today.AddDays(-1)));

            var ok = await svc.CancelAsync(new CancelRegularizationRequestDto
            {
                AttendanceRegularizationId = dto.Id, CancelledBy = EmpId, CancelledOn = DateTime.Now
            });

            ok.Should().BeTrue();
            (await ctx.AttendanceRegularizations.FindAsync(dto.Id))!.Status
                .Should().Be(ApprovalStatus.Cancelled);
        }
    }
}
