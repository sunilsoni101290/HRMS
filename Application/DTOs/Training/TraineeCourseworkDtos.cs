using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    /// <summary>Server-to-server file reference. StoredPath never reaches a browser: the APP streams the file after the API authorised it.</summary>
    public class StoredFileInfo
    {
        public string? StoredPath { get; set; }
        public string? FileName { get; set; }
        public string? Extension { get; set; }
        public string? ExternalUrl { get; set; }
    }

    // ---------------- trainee: materials ----------------
    public class TraineeMaterialItem
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string MaterialType { get; set; } = "";
        public string? Description { get; set; }
        public string ProgramName { get; set; } = "";
        public string? BatchName { get; set; }
        public bool HasFile { get; set; }
        public bool HasLink { get; set; }
        public string? FileName { get; set; }
        public long FileSize { get; set; }
        public DateTime UploadedOn { get; set; }
    }

    // ---------------- trainee: assignments ----------------
    public class TraineeAssignmentItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string BatchName { get; set; } = "";
        public DateTime DueDate { get; set; }
        public decimal MaxMarks { get; set; }
        public bool AllowLateSubmission { get; set; }
        /// <summary>Pending | Submitted | Graded | Returned | Overdue | Missed</summary>
        public string MyStatus { get; set; } = "Pending";
        public decimal? Marks { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public bool IsLate { get; set; }
    }

    public class TraineeSubmissionView
    {
        public DateTime SubmittedOn { get; set; }
        public string? AnswerText { get; set; }
        public string? FileName { get; set; }
        public long FileSize { get; set; }
        public bool IsLate { get; set; }
        public int AttemptCount { get; set; }
        public string Status { get; set; } = "";
        public decimal? Marks { get; set; }
        public string? Feedback { get; set; }
        public DateTime? GradedOn { get; set; }
    }

    public class TraineeAssignmentDetail
    {
        public TraineeAssignmentItem Item { get; set; } = new();
        public string? Instructions { get; set; }
        public bool HasAttachment { get; set; }
        public string? AttachmentName { get; set; }
        public TraineeSubmissionView? Submission { get; set; }
        public bool CanSubmit { get; set; }
        public string? CannotSubmitReason { get; set; }
    }

    /// <summary>Built by the APP after it stored the uploaded file; the file fields are never bound from the browser.</summary>
    public class AssignmentSubmitPayload
    {
        public string? AnswerText { get; set; }
        public string? FileName { get; set; }
        public string? StoredPath { get; set; }
        public string? Extension { get; set; }
        public long FileSize { get; set; }
    }

    public class AssignmentSubmitResult
    {
        public string Id { get; set; } = "";
        public string Message { get; set; } = "";
        /// <summary>Stored file replaced by this submission - the APP deletes it from the private store.</summary>
        public string? ReplacedPath { get; set; }
    }

    // ---------------- HR: assignment management ----------------
    public class AssignmentQuery
    {
        public string? BatchId { get; set; }
        public string? Status { get; set; }
        public string? Search { get; set; }
    }

    public class AssignmentListItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string BatchId { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public DateTime DueDate { get; set; }
        public decimal MaxMarks { get; set; }
        public string Status { get; set; } = "";
        public int Enrolled { get; set; }
        public int Submitted { get; set; }
        public int Graded { get; set; }
    }

    public class AssignmentDto
    {
        public string? Id { get; set; }
        public string? Code { get; set; }
        public string TrainingBatchId { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Instructions { get; set; }
        public DateTime DueDate { get; set; } = DateTime.Today.AddDays(7).AddHours(18);
        public decimal MaxMarks { get; set; } = 10;
        public bool AllowLateSubmission { get; set; }
        public string Status { get; set; } = "Draft";
        public string? AttachmentName { get; set; }
        public string? AttachmentPath { get; set; }
        public string? AttachmentExtension { get; set; }
        public long AttachmentSize { get; set; }
        /// <summary>Set by the APP when a new file was uploaded with this save.</summary>
        public bool ReplaceAttachment { get; set; }
        public bool RemoveAttachment { get; set; }
    }

    public class AssignmentBatchOption
    {
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
    }

    public class AssignmentSubmissionRow
    {
        public string? SubmissionId { get; set; }
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string TraineeName { get; set; } = "";
        /// <summary>Not submitted | Submitted | Graded | Returned</summary>
        public string Status { get; set; } = "Not submitted";
        public DateTime? SubmittedOn { get; set; }
        public bool IsLate { get; set; }
        public int AttemptCount { get; set; }
        public string? AnswerText { get; set; }
        public string? FileName { get; set; }
        public decimal? Marks { get; set; }
        public string? Feedback { get; set; }
    }

    public class AssignmentSubmissionsDto
    {
        public AssignmentListItem Assignment { get; set; } = new();
        public string? Instructions { get; set; }
        public List<AssignmentSubmissionRow> Rows { get; set; } = new();
    }

    public class AssignmentReviewRequest
    {
        public string SubmissionId { get; set; } = "";
        public decimal? Marks { get; set; }
        public string? Feedback { get; set; }
    }
}
