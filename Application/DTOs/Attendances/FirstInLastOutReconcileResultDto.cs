namespace Application.DTOs.Attendances
{
    /// <summary>Result of reconciling Attendance FirstIn/LastOut against the raw biometric punches of a date range.</summary>
    public class FirstInLastOutReconcileResultDto
    {
        public bool Success { get; set; } = true;
        public string? ErrorMessage { get; set; }
        public int EmployeeDaysExamined { get; set; }
        public int FirstInUpdated { get; set; }
        public int LastOutUpdated { get; set; }
        public int Unchanged { get; set; }
        public int SkippedNoAttendance { get; set; }
        public int Failed { get; set; }
    }
}
