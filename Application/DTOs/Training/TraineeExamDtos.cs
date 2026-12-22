using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    // ---------------------------------------------------------------- trainee side
    public class TraineeExamItem
    {
        public string AssessmentId { get; set; } = "";
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string AssessmentType { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string BatchName { get; set; } = "";
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public int DurationMinutes { get; set; }
        public int QuestionCount { get; set; }
        public DateTime? OpensOn { get; set; }
        public DateTime? ClosesOn { get; set; }
        /// <summary>NotOpen / Available / InProgress / Submitted / Missed</summary>
        public string MyStatus { get; set; } = "";
        public decimal? Score { get; set; }
        public string? Result { get; set; }   // Pass / Fail
    }

    /// <summary>One row of "My Results": every assessment of the trainee's batches that has a result (online or entered by HR).</summary>
    public class TraineeResultItem
    {
        public string AssessmentId { get; set; } = "";
        public string Title { get; set; } = "";
        public string AssessmentType { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string BatchName { get; set; } = "";
        public DateTime AssessmentDate { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public decimal? Marks { get; set; }
        public bool IsAbsent { get; set; }
        public decimal? Percent { get; set; }
        public string Result { get; set; } = "";   // Pass / Fail / Absent
        public bool IsOnline { get; set; }
        public string? Remarks { get; set; }
    }

    public class TraineeExamsPage
    {
        public List<TraineeExamItem> Exams { get; set; } = new();
        public List<TraineeResultItem> Results { get; set; } = new();
    }

    public class ExamQuestionView
    {
        public string Id { get; set; } = "";
        public int No { get; set; }
        public string Text { get; set; } = "";
        public decimal Marks { get; set; }
        public Dictionary<string, string> Options { get; set; } = new();
        public string? Selected { get; set; }
        // review only (after submit, when the exam allows it)
        public string? CorrectOption { get; set; }
        public string? Explanation { get; set; }
        public bool? IsCorrect { get; set; }
    }

    public class ExamSession
    {
        public string AssessmentId { get; set; } = "";
        public string Title { get; set; } = "";
        public string BatchName { get; set; } = "";
        public decimal MaxMarks { get; set; }
        public int DurationMinutes { get; set; }
        public int RemainingSeconds { get; set; }
        public List<ExamQuestionView> Questions { get; set; } = new();
    }

    public class ExamAnswerRequest { public string QuestionId { get; set; } = ""; public string? Option { get; set; } }

    public class ExamSubmitRequest { public List<ExamAnswerRequest> Answers { get; set; } = new(); }

    public class ExamResultView
    {
        public string AssessmentId { get; set; } = "";
        public string Title { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime? SubmittedOn { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public decimal Score { get; set; }
        public decimal Percent { get; set; }
        public int CorrectCount { get; set; }
        public int QuestionCount { get; set; }
        public string Result { get; set; } = "";
        public bool ShowAnswers { get; set; }
        public List<ExamQuestionView> Review { get; set; } = new();
    }

    // ---------------------------------------------------------------- HR side
    public class ExamAssessmentRow
    {
        public string AssessmentId { get; set; } = "";
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string AssessmentType { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public DateTime AssessmentDate { get; set; }
        public string Status { get; set; } = "";
        public decimal MaxMarks { get; set; }
        public int Questions { get; set; }
        public bool IsPublished { get; set; }
        public int Attempts { get; set; }
    }

    public class ExamConfigDto
    {
        public string TrainingAssessmentId { get; set; } = "";
        public int DurationMinutes { get; set; } = 30;
        public DateTime? OpensOn { get; set; }
        public DateTime? ClosesOn { get; set; }
        public bool IsPublished { get; set; }
        public bool ShowAnswersAfterSubmit { get; set; }
    }

    public class ExamQuestionDto
    {
        public string? Id { get; set; }
        public string TrainingAssessmentId { get; set; } = "";
        public int SortOrder { get; set; }
        public string Text { get; set; } = "";
        public string OptionA { get; set; } = "";
        public string OptionB { get; set; } = "";
        public string? OptionC { get; set; }
        public string? OptionD { get; set; }
        public string CorrectOption { get; set; } = "A";
        public decimal Marks { get; set; } = 1;
        public string? Explanation { get; set; }
    }

    public class ExamAttemptRow
    {
        public string AttemptId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string TraineeName { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime StartedOn { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public int CorrectCount { get; set; }
        public int QuestionCount { get; set; }
        public decimal? Score { get; set; }
    }

    public class ExamAdminDto
    {
        public ExamAssessmentRow Assessment { get; set; } = new();
        public decimal PassMarks { get; set; }
        public ExamConfigDto Config { get; set; } = new();
        public List<ExamQuestionDto> Questions { get; set; } = new();
        public List<ExamAttemptRow> Attempts { get; set; } = new();
        public decimal TotalQuestionMarks { get; set; }
    }
}
