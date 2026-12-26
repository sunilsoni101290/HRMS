using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    public class TraineeStipendAssignmentView
    {
        public string StructureCode { get; set; } = "";
        public int StructureVersion { get; set; }
        public decimal Amount { get; set; }
        public string PaymentFrequency { get; set; } = "";
        public string PaymentMethod { get; set; } = "";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public bool IsCancelled { get; set; }
        public bool IsCurrent { get; set; }
        public string? Remarks { get; set; }
    }

    public class TraineeStipendPaymentItem
    {
        public string LineId { get; set; } = "";
        public string RunNumber { get; set; } = "";
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        public string PeriodLabel { get; set; } = "";
        public decimal PayableDays { get; set; }
        public decimal PeriodDays { get; set; }
        public decimal Gross { get; set; }
        public decimal Deduction { get; set; }
        public decimal Net { get; set; }
        public bool IsPaid { get; set; }
        public string Status { get; set; } = "";     // Approved (payment pending) / Paid
        public DateTime? PaidOn { get; set; }
    }

    public class TraineeStipendPage
    {
        public TraineeStipendAssignmentView? Current { get; set; }
        public List<TraineeStipendAssignmentView> History { get; set; } = new();
        public List<TraineeStipendPaymentItem> Payments { get; set; } = new();
        public decimal TotalPaid { get; set; }
        public decimal PendingNet { get; set; }
        public DateTime? LastPaidOn { get; set; }
    }

    public class TraineeStipendPayslip
    {
        public string LineId { get; set; } = "";
        public string RunNumber { get; set; } = "";
        public string TraineeName { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string PeriodLabel { get; set; } = "";
        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }
        public string StructureCode { get; set; } = "";
        public decimal Rate { get; set; }
        public decimal PeriodDays { get; set; }
        public decimal PayableDays { get; set; }
        public decimal AbsentDays { get; set; }
        public decimal Hours { get; set; }
        public decimal Gross { get; set; }
        public decimal Deduction { get; set; }
        public decimal Net { get; set; }
        public string? DeductionRemarks { get; set; }
        public string? Breakdown { get; set; }
        public string PaymentMethod { get; set; } = "";
        public bool IsPaid { get; set; }
        public DateTime? PaidOn { get; set; }
        public string? PaymentReference { get; set; }
        // ---- payslip letterhead and trainee details (same layout as the employee payslip)
        public string? CompanyName { get; set; }
        public string? CompanyLogoUrl { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyPhone { get; set; }
        public string? CompanyEmail { get; set; }
        public string? CompanyWebsite { get; set; }
        public string? Designation { get; set; }
        public string? Department { get; set; }
        public string? Location { get; set; }
        public string? ProgramName { get; set; }
        public string? BatchName { get; set; }
        public DateTime? JoiningDate { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string NetInWords { get; set; } = "";
    }

    public class TraineeNotificationItem
    {
        public string Id { get; set; } = "";
        public string Category { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Message { get; set; }
        public string? LinkUrl { get; set; }
        public DateTime EventOn { get; set; }
        public bool IsRead { get; set; }
    }

    public class TraineeNotificationsPage
    {
        public List<TraineeNotificationItem> Items { get; set; } = new();
        public int Unread { get; set; }
    }
}
