using System;

namespace Application.DTOs.Attendances
{
    // One entry per calendar day for AttendanceService.GetCalendarAsync.
    // Status uses the same classification values as the ESS dashboard's
    // Week Attendance strip - see Domain/Helper/AttendanceStatusHelper.cs.
    public class AttendanceCalendarDayDto
    {
        public DateTime Date { get; set; }

        public string Status { get; set; }

        public TimeSpan? FirstIn { get; set; }
        public TimeSpan? LastOut { get; set; }

        public decimal? TotalWorkingHours { get; set; }

        public string? ShiftName { get; set; }

        // True if an Approved AttendanceRegularization exists for this
        // employee/date.
        public bool IsRegularized { get; set; }

        // Latest non-cancelled regularization request for the date:
        // Pending | Returned | Approved | Applied | Rejected (null = none).
        public string? RegularizationStatus { get; set; }
        public string? RegularizationRequestId { get; set; }
        public string? RegularizationRequestNumber { get; set; }

        // Punches as originally recorded, only set once a correction was
        // applied (FirstIn / LastOut above are then the corrected ones).
        public TimeSpan? OriginalFirstIn { get; set; }
        public TimeSpan? OriginalLastOut { get; set; }

        // Past date, inside the HR-configured window, not a holiday / week
        // off / leave, and no live request already open for it.
        public bool CanRegularize { get; set; }
    }
}
