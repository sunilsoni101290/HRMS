namespace Application.DTOs.Ess
{
    public class EssFeedbackItemDto
    {
        public DateTime Date { get; set; }
        public string Category { get; set; } = "";
        public int? Rating { get; set; }
        public string? Strengths { get; set; }
        public string? AreasOfImprovement { get; set; }
        public string? Comments { get; set; }
    }

    public class EssTrainingItemDto
    {
        public string Program { get; set; } = "";
        public string Batch { get; set; } = "";
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public string BatchStatus { get; set; } = "";
        public string CompletionStatus { get; set; } = "";
        public decimal AttendancePercentage { get; set; }
        public int AssessmentsPassed { get; set; }
        public int AssessmentsTotal { get; set; }
    }

    public class EssCertificateDto
    {
        public string Number { get; set; } = "";
        public string Program { get; set; } = "";
        public DateTime CompletionDate { get; set; }
        public string? Grade { get; set; }
        public string Status { get; set; } = "";
    }

    /// <summary>Performance &amp; development: only what the system actually stores for this employee - visible manager/HR feedback and training taken before conversion to employee.</summary>
    public class EssGrowthDto
    {
        public bool HasEmployee { get; set; }
        public decimal? AverageRating { get; set; }
        public List<EssFeedbackItemDto> Feedback { get; set; } = new();
        public List<EssTrainingItemDto> Training { get; set; } = new();
        public List<EssCertificateDto> Certificates { get; set; } = new();
    }
}
