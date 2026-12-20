namespace Application.DTOs.Ess
{
    // ------------------------------------------------------------ attendance calendar
    public class EssDayDto
    {
        public string Date { get; set; } = "";          // yyyy-MM-dd
        public int Day { get; set; }
        public string Weekday { get; set; } = "";
        public string Status { get; set; } = "";        // Present / Absent / Late / HalfDay / Leave / Holiday / WeekOff / None ...
        public string? FirstIn { get; set; }            // HH:mm
        public string? LastOut { get; set; }
        public decimal WorkingHours { get; set; }
        public decimal BreakHours { get; set; }
        public decimal OvertimeHours { get; set; }
        public bool IsLate { get; set; }
        public int? LateMinutes { get; set; }
        public bool IsEarlyExit { get; set; }
        public bool MissingPunch { get; set; }
        public string? ShiftName { get; set; }
        public string? ShiftTime { get; set; }          // "09:00 - 18:00"
        public string? RegularizationStatus { get; set; }
        public string? RegularizationRequestNo { get; set; }
        public bool IsRegularized { get; set; }
        public bool CanRegularize { get; set; }
        public string? OriginalFirstIn { get; set; }
        public string? OriginalLastOut { get; set; }
        public string? Remarks { get; set; }
    }

    public class EssAttendanceKpis
    {
        public decimal PresentDays { get; set; }
        public int AbsentDays { get; set; }
        public int LeaveDays { get; set; }
        public int WeekOffDays { get; set; }
        public int Holidays { get; set; }
        public int LateArrivals { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal AttendancePercent { get; set; }
    }

    public class EssAttendanceInsights
    {
        public int WorkingDays { get; set; }
        public decimal TotalWorkingHours { get; set; }
        public decimal AvgDailyHours { get; set; }
        public int LateDays { get; set; }
        public int EarlyDepartureDays { get; set; }
        public decimal OvertimeHours { get; set; }
        public int MissingPunchDays { get; set; }
        public int PendingRegularization { get; set; }
    }

    public class EssAttendanceCalendarDto
    {
        public bool HasEmployee { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public string MonthName { get; set; } = "";
        public string Today { get; set; } = "";
        public List<EssDayDto> Days { get; set; } = new();
        public EssAttendanceKpis Kpis { get; set; } = new();
        public EssAttendanceInsights Insights { get; set; } = new();
    }

    public class EssTrendPoint
    {
        public string Label { get; set; } = "";
        public decimal PresentDays { get; set; }
        public decimal Percent { get; set; }
    }

    // ------------------------------------------------------------ leave
    public class EssLeaveBalanceDto
    {
        public string LeaveTypeId { get; set; } = "";
        public string LeaveType { get; set; } = "";
        public decimal Opening { get; set; }
        public decimal Allocated { get; set; }
        public decimal Credited { get; set; }
        public decimal CarryForward { get; set; }
        public decimal Used { get; set; }
        public decimal Pending { get; set; }
        public decimal Available { get; set; }
    }

    public class EssLeaveItemDto
    {
        public string Id { get; set; } = "";
        public string LeaveType { get; set; } = "";
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public decimal Days { get; set; }
        public string Status { get; set; } = "";
        public string? Reason { get; set; }
        public string? RejectedReason { get; set; }
        public bool CanCancel { get; set; }
    }

    public class EssLeaveDto
    {
        public bool HasEmployee { get; set; }
        public int Year { get; set; }
        public List<EssLeaveBalanceDto> Balances { get; set; } = new();
        public List<EssLeaveItemDto> Requests { get; set; } = new();
        public decimal TotalAvailable { get; set; }
        public decimal TotalUsed { get; set; }
        public decimal TotalPending { get; set; }
    }
}
