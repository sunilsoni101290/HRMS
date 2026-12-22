using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    public class TraineeFeedbackItem
    {
        public string BatchId { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string BatchStatus { get; set; } = "";
        public DateTime EndDate { get; set; }
        public bool Submitted { get; set; }
        public int ContentRating { get; set; }
        public int TrainerRating { get; set; }
        public int FacilityRating { get; set; }
        public int OverallRating { get; set; }
        public bool? WouldRecommend { get; set; }
        public string? Comments { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public bool CanSubmit { get; set; }
        public string? Note { get; set; }
    }

    public class TraineeFeedbackSave
    {
        public string BatchId { get; set; } = "";
        public int ContentRating { get; set; }
        public int TrainerRating { get; set; }
        public int FacilityRating { get; set; }
        public int OverallRating { get; set; }
        public bool? WouldRecommend { get; set; }
        public string? Comments { get; set; }
    }

    public class TraineeCompletionItem
    {
        public string BatchId { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string Status { get; set; } = "";
        public int SessionsHeld { get; set; }
        public int SessionsAttended { get; set; }
        public int PendingSessions { get; set; }
        public decimal AttendancePercentage { get; set; }
        public int AssessmentsTotal { get; set; }
        public int AssessmentsPassed { get; set; }
        public bool AttendanceMet { get; set; }
        public bool SessionsMet { get; set; }
        public bool AssessmentMet { get; set; }
        public bool PracticalMet { get; set; }
        public bool TrainerApproved { get; set; }
        public DateTime? CompletionDate { get; set; }
        public string? Grade { get; set; }
        public string? Remarks { get; set; }
    }

    public class TraineeCertificateItem
    {
        public string Id { get; set; } = "";
        public string CertificateNumber { get; set; } = "";
        public string VerificationCode { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string BatchName { get; set; } = "";
        public DateTime CompletionDate { get; set; }
        public DateTime IssuedOn { get; set; }
        public string? Grade { get; set; }
        public string Status { get; set; } = "";
    }

    public class TraineeCertificationPage
    {
        public List<TraineeCompletionItem> Completions { get; set; } = new();
        public List<TraineeCertificateItem> Certificates { get; set; } = new();
    }
}
