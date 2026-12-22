using Application.DTOs.Ess;

namespace APP.Models
{
    public class EssFieldMeta
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public int Max { get; set; } = 100;
        public bool Multiline { get; set; }
        public string Type { get; set; } = "text";   // text | email | tel | blood
        public string? Current { get; set; }
    }

    public class ProfileChangeFormVm
    {
        public string Category { get; set; } = "Personal";
        public string? Reason { get; set; }
        public List<EssFieldMeta> Fields { get; set; } = new();
        public Dictionary<string, string?> Values { get; set; } = new();
    }

    public class ProfileChangeListVm
    {
        public ProfileChangePage Page { get; set; } = new();
        public ProfileChangeQuery Q { get; set; } = new();
        public bool CanReview { get; set; }
    }
}
