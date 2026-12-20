using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Application.DTOs.Training
{
    /// <summary>Option lists used by the Training screens. Statuses / classifications are data, not logic.</summary>
    public static class TrainingOptions
    {
        public static readonly string[] Genders = { "Male", "Female", "Other" };
        public static readonly string[] LegalClassifications =
            { "NotClassified", "Apprentice (Apprentices Act)", "NAPS / NATS Apprentice", "Industrial Trainee", "Intern", "Employee Training", "Other" };
        public static readonly string[] DocumentTypes =
            { "Photograph", "Resume", "Identity Document", "Educational Certificate", "Training / Appointment Letter", "Other" };
        public static readonly string[] LocationTypes = { "Classroom", "Laboratory", "Workshop", "Plant / Shop Floor", "Online", "Other" };
        public static readonly string[] TrainerTypes = { "Internal", "External" };
    }

    public class TrainingPagedResult<T>
    {
        public List<T> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    // ------------------------------------------------------------------ masters

    public static class TrainingMasterKinds
    {
        public const string Categories = "categories", Types = "types", Skills = "skills", Locations = "locations", Trainers = "trainers";
        public static readonly string[] All = { Categories, Types, Skills, Locations, Trainers };
    }

    public class TrainingMasterQuery
    {
        public string? Search { get; set; }
        /// <summary>active | inactive | all (default all)</summary>
        public string? Status { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    /// <summary>
    /// One DTO for all five masters (the service validates per master). Fields that do not apply to a master stay null.
    /// </summary>
    public class TrainingMasterDto
    {
        public string? Id { get; set; }
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        /// <summary>Rows referencing this record (read only; shown in the list and used by the delete check).</summary>
        public int UsageCount { get; set; }

        // skill
        public string? SkillGroup { get; set; }

        // location
        public string? LocationType { get; set; }
        public string? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? Address { get; set; }
        public int? Capacity { get; set; }
        public string? Facilities { get; set; }

        // trainer
        public string? TrainerType { get; set; }
        public string? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string? Organization { get; set; }
        public string? Expertise { get; set; }
        public string? Qualification { get; set; }
        public decimal? ExperienceYears { get; set; }
        public decimal? HourlyRate { get; set; }
    }

    public class TrainingLookupItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
    }

    /// <summary>Active master records for dropdowns.</summary>
    public class TrainingLookups
    {
        public List<TrainingLookupItem> Categories { get; set; } = new();
        public List<TrainingLookupItem> Types { get; set; } = new();
        public List<TrainingLookupItem> Trainers { get; set; } = new();
        public List<TrainingLookupItem> Locations { get; set; } = new();
    }

    // ------------------------------------------------------------------ trainee

    public class TraineeEducationDto
    {
        public string? Id { get; set; }
        public string? Qualification { get; set; }
        public string? Institute { get; set; }
        public string? UniversityBoard { get; set; }
        public int? PassingYear { get; set; }
        public decimal? Percentage { get; set; }
        public string? Specialization { get; set; }
    }

    public class TraineeDocumentDto
    {
        public string? Id { get; set; }
        public string? TraineeId { get; set; }
        public string DocumentType { get; set; } = "Other";
        public string FileName { get; set; } = "";
        /// <summary>Only ever filled by the web tier when it registers an upload; never returned to the browser.</summary>
        public string? StoredPath { get; set; }
        public string? Extension { get; set; }
        public long FileSize { get; set; }
        public string? Remarks { get; set; }
        public DateTime UploadedOn { get; set; }
        public string? UploadedBy { get; set; }
    }

    /// <summary>Create / edit payload and the profile view model of a trainee.</summary>
    public class TraineeDto
    {
        public string? Id { get; set; }
        public string? TraineeCode { get; set; }

        // personal
        public string? FullName { get; set; }
        public string? Gender { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? EmergencyContactRelation { get; set; }

        // classification
        public string? TrainingCategoryId { get; set; }
        public string? TrainingCategoryName { get; set; }
        public string? TrainingTypeId { get; set; }
        public string? TrainingTypeName { get; set; }
        public string? LegalClassification { get; set; } = "NotClassified";

        // organisation
        public string? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationId { get; set; }
        public string? DesignationName { get; set; }
        public string? ReportingManagerId { get; set; }
        public string? ReportingManagerName { get; set; }
        public string? AssignedTrainerId { get; set; }
        public string? AssignedTrainerName { get; set; }

        // dates / status
        public DateTime? JoiningDate { get; set; }
        public DateTime? TrainingStartDate { get; set; }
        public DateTime? ExpectedEndDate { get; set; }
        public DateTime? ActualEndDate { get; set; }
        public int? DurationDays { get; set; }
        public string? Status { get; set; }
        public string? Remarks { get; set; }

        public List<TraineeEducationDto> Education { get; set; } = new();
        public List<TraineeDocumentDto> Documents { get; set; } = new();

        public DateTime CreatedOn { get; set; }
        public DateTime? ModifiedOn { get; set; }
    }

    public class TraineeListQuery
    {
        public string? Search { get; set; }
        public string? CategoryId { get; set; }
        public string? BranchId { get; set; }
        public string? DepartmentId { get; set; }
        public string? Status { get; set; }
        public string? LegalClassification { get; set; }
        public DateTime? JoiningFrom { get; set; }
        public DateTime? JoiningTo { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class TraineeListItem
    {
        public string Id { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? Gender { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? CategoryName { get; set; }
        public string? TypeName { get; set; }
        public string? LegalClassification { get; set; }
        public string? BranchName { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
        public string? TrainerName { get; set; }
        public DateTime JoiningDate { get; set; }
        public DateTime? TrainingStartDate { get; set; }
        public DateTime? ExpectedEndDate { get; set; }
        public int? DurationDays { get; set; }
        public string Status { get; set; } = "";
    }

    public class TraineeSummary
    {
        public int Total { get; set; }
        public int Registered { get; set; }
        public int InTraining { get; set; }
        public int Completed { get; set; }
        public int Discontinued { get; set; }
        public int Other { get; set; }
    }

    public class TraineeListResult : TrainingPagedResult<TraineeListItem>
    {
        public TraineeSummary Summary { get; set; } = new();
    }

    public class TraineeStatusChangeRequest
    {
        public string? Status { get; set; }
        public DateTime? EffectiveDate { get; set; }
        public string? Remarks { get; set; }
    }

    public class TraineeHistoryItem
    {
        /// <summary>Status | Profile | Document</summary>
        public string Kind { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Detail { get; set; }
        public string? By { get; set; }
        public DateTime On { get; set; }
    }

    public class TrainingActionResult
    {
        public string? Id { get; set; }
        public string Message { get; set; } = "";
    }
}
