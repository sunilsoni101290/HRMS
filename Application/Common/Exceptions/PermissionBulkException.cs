using Application.DTOs.Permissions;

namespace Application.Common.Exceptions
{
    // Raised by bulk permission creation when one or more rows fail
    // validation. Nothing has been written when this is thrown.
    public class PermissionBulkException : BadRequestException
    {
        public IReadOnlyList<BulkPermissionErrorDto> Errors { get; }

        public PermissionBulkException(string message, IReadOnlyList<BulkPermissionErrorDto> errors, string errorCode = "PERMISSION_BULK_INVALID")
            : base(message, errorCode)
        {
            Errors = errors;
        }
    }
}
