using System.ComponentModel.DataAnnotations;

namespace Application.DTOs.Permissions
{
    public class PermissionDto
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Permission name is required.")]
        [MaxLength(150)]
        public string Name { get; set; }

        [MaxLength(100)]
        public string? Code { get; set; }

        [MaxLength(100)]
        public string? Module { get; set; }   // derived from the selected feature when omitted

        [Required(ErrorMessage = "Please select the feature this permission applies to.")]
        public string FeatureId { get; set; }
        public string? FeatureName { get; set; }

        [Required(ErrorMessage = "Please select an action.")]
        public string Action { get; set; }

        public string? Description { get; set; }

        public int DisplayOrder { get; set; }

        public bool IsActive { get; set; } = true;

        public string? CreatedBy { get; set; }
        public DateTime? ModifiedOn { get; set; }
        public string? ModifiedBy { get; set; }
    }

    public class PermissionListDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string? Code { get; set; }
        public string Module { get; set; }
        public string? FeatureId { get; set; }
        public string? FeatureName { get; set; }
        public string Action { get; set; }
        public string? Description { get; set; }
        public bool IsActive { get; set; }
        public int RoleCount { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? ModifiedOn { get; set; }

        // AppFeatures.Id of the feature (FeatureId above holds its Code).
        public string? FeatureRefId { get; set; }
    }

    public class PermissionFeatureLookupDto
    {
        public string Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string? Module { get; set; }
        public string? ParentId { get; set; }   // AppFeatures.ParentFeatureId - drives the feature tree
        public string? Icon { get; set; }
    }

    // ---------------- Bulk permission creation ----------------
    // One feature, many actions, one request. Permission codes are always
    // generated server-side ({FEATURE}_{ACTION}); the client never supplies them.
    public class CreatePermissionsBulkRequestDto
    {
        [Required(ErrorMessage = "Please select a feature.")]
        public string FeatureId { get; set; }          // AppFeatures.Id

        public bool IsActive { get; set; } = true;

        public List<BulkPermissionItemDto> Items { get; set; } = new();
    }

    public class BulkPermissionItemDto
    {
        public string Action { get; set; }

        [MaxLength(150)]
        public string Name { get; set; }

        public string? Description { get; set; }
    }

    public class BulkPermissionErrorDto
    {
        public string Action { get; set; }
        public string Field { get; set; }              // Name | Description | Action | Feature
        public string Code { get; set; }               // DUPLICATE | INVALID_ACTION | REQUIRED | TOO_LONG | ...
        public string Message { get; set; }
    }

    public class BulkPermissionCreatedDto
    {
        public string Id { get; set; }
        public string Action { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
    }

    public class CreatePermissionsBulkResultDto
    {
        public int Created { get; set; }
        public List<BulkPermissionCreatedDto> Permissions { get; set; } = new();
    }

    // Multi-feature x multi-action bulk creation. The client sends the selected
    // feature ids (parent selection is expanded client-side) and action names;
    // the server revalidates everything, skips combinations that already exist
    // and creates the rest in ONE transaction.
    public class CreatePermissionsMatrixRequestDto
    {
        public List<string> FeatureIds { get; set; } = new();
        public List<string> Actions { get; set; } = new();
        public bool IsActive { get; set; } = true;
        public string? NameFormat { get; set; }          // "{Feature} - {Action}" | "{Feature} {Action}"
        public bool GenerateDescription { get; set; } = true;
    }

    public class CreatePermissionsMatrixResultDto
    {
        public int Candidates { get; set; }
        public int Created { get; set; }
        public int SkippedExisting { get; set; }
        public int Failed { get; set; }
    }
}
