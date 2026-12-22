using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Trainee side: my programs / batches, session calendar, attendance and attendance correction requests.</summary>
    public interface ITraineeLearningService
    {
        Task<List<LearningBatchItem>> MyBatchesAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task<LearningBatchDetailDto> BatchDetailAsync(string traineeId, string tenantId, string batchId, CancellationToken ct = default);
        Task<LearningCalendarDto> CalendarAsync(string traineeId, string tenantId, int year, int month, CancellationToken ct = default);
        Task<LearningAttendancePageDto> AttendanceAsync(string traineeId, string tenantId, string? batchId, DateTime? from, DateTime? to, CancellationToken ct = default);
        Task<string> RequestCorrectionAsync(string traineeId, string tenantId, string userId, AttendanceCorrectionCreate req, CancellationToken ct = default);
        Task CancelCorrectionAsync(string traineeId, string tenantId, string userId, string correctionId, CancellationToken ct = default);
    }

    /// <summary>HR side: review attendance correction requests (branch scoped). Approval writes the trainee's attendance mark.</summary>
    public interface ITraineeAttendanceCorrectionAdminService
    {
        Task<List<AttendanceCorrectionItem>> ListAsync(ClaimsPrincipal user, EnrollmentRequestQuery q, CancellationToken ct = default);
        Task ApproveAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default);
        Task RejectAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default);
    }
}
