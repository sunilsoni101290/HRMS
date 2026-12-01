namespace Application.DTOs.SoftDelete
{
    public class DeletedRecordDto
    {
        public string Id { get; set; } = "";
        public string EntityType { get; set; } = "";
        public string Display { get; set; } = "";
        public DateTime? DeletedOn { get; set; }
        public string? DeletedBy { get; set; }
    }

    public class DeletedRecordPageDto
    {
        public string EntityType { get; set; } = "";
        public int Total { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public List<DeletedRecordDto> Items { get; set; } = new();
    }

    public class SoftDeleteAuditDto
    {
        public string EntityType { get; set; } = "";
        public string EntityId { get; set; } = "";
        public string Action { get; set; } = "";
        public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; }
    }
}
