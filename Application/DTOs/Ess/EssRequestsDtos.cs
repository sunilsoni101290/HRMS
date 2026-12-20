namespace Application.DTOs.Ess
{
    public class EssRequestRowDto
    {
        public string Type { get; set; } = "";
        public string Id { get; set; } = "";
        public string Period { get; set; } = "";
        public string Status { get; set; } = "";
        public bool IsPending { get; set; }
        public DateTime SubmittedOn { get; set; }
        /// <summary>Existing MVC controller whose Details action shows this record (empty = no detail page).</summary>
        public string DetailsController { get; set; } = "";
        public string DetailsAction { get; set; } = "Details";
    }

    public class EssRequestsDto
    {
        public bool HasEmployee { get; set; }
        public int PendingCount { get; set; }
        public List<string> Types { get; set; } = new();
        public List<EssRequestRowDto> Rows { get; set; } = new();
    }
}
