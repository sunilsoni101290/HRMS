using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    // ---------------- My Profile ----------------
    public class TraineeProfileEducationDto
    {
        public string Qualification { get; set; } = "";
        public string? Institute { get; set; }
        public string? UniversityBoard { get; set; }
        public int? PassingYear { get; set; }
        public decimal? Percentage { get; set; }
        public string? Specialization { get; set; }
    }

    public class TraineeProfileDocumentDto
    {
        public string DocumentType { get; set; } = "";
        public string FileName { get; set; } = "";
        public DateTime? UploadedOn { get; set; }
    }

    public class TraineeProfileFullDto
    {
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Gender { get; set; } = "";
        public DateTime? DateOfBirth { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? EmergencyContactRelation { get; set; }
        public string? Category { get; set; }
        public string? TrainingType { get; set; }
        public string LegalClassification { get; set; } = "";
        public string? Branch { get; set; }
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public string? Trainer { get; set; }
        public DateTime JoiningDate { get; set; }
        public DateTime? TrainingStartDate { get; set; }
        public DateTime? ExpectedEndDate { get; set; }
        public string Status { get; set; } = "";
        public List<TraineeProfileEducationDto> Education { get; set; } = new();
        public List<TraineeProfileDocumentDto> Documents { get; set; } = new();
    }

    /// <summary>Only the contact fields a trainee may change themselves. Name, DOB, category, dates and status stay HR-controlled.</summary>
    public class TraineeProfileUpdateRequest
    {
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? EmergencyContactRelation { get; set; }
    }

    // ---------------- Catalog ----------------
    public class CatalogBatchDto
    {
        public string BatchId { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? Branch { get; set; }
        public string? Location { get; set; }
        public string? Trainer { get; set; }
        public int Capacity { get; set; }
        public int SeatsLeft { get; set; }
        public string Status { get; set; } = "";
        /// <summary>Enrolled | Pending | Rejected | null</summary>
        public string? MyState { get; set; }
        public bool CanRequest { get; set; }
        public string? BlockedReason { get; set; }
    }

    public class CatalogProgramDto
    {
        public string ProgramId { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Category { get; set; }
        public string? TrainingType { get; set; }
        public string? Description { get; set; }
        public string? Objectives { get; set; }
        public int DurationDays { get; set; }
        public decimal TotalHours { get; set; }
        public decimal? PassPercentage { get; set; }
        public decimal? MinAttendancePercentage { get; set; }
        public bool RequirePractical { get; set; }
        public List<string> Skills { get; set; } = new();
        public List<CatalogBatchDto> Batches { get; set; } = new();
    }

    // ---------------- Enrollment requests ----------------
    public class EnrollmentRequestCreate
    {
        public string BatchId { get; set; } = "";
        public string? Remarks { get; set; }
    }

    public class EnrollmentRequestItem
    {
        public string Id { get; set; } = "";
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string TraineeName { get; set; } = "";
        public string TraineeStatus { get; set; } = "";
        public string? Branch { get; set; }
        public string ProgramName { get; set; } = "";
        public string BatchId { get; set; } = "";
        public string BatchCode { get; set; } = "";
        public string BatchName { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int SeatsLeft { get; set; }
        public DateTime RequestedOn { get; set; }
        public string Status { get; set; } = "";
        public string? Remarks { get; set; }
        public DateTime? DecidedOn { get; set; }
        public string? DecisionRemarks { get; set; }
    }

    public class EnrollmentRequestQuery
    {
        public string? Status { get; set; }
        public string? Search { get; set; }
    }

    public class EnrollmentRequestDecision
    {
        public string Id { get; set; } = "";
        public string? Remarks { get; set; }
    }
}
