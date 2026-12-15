namespace APP.Services.Interfaces
{
    public record StoredDocumentFile(string FileName, string StoredPath, string Extension, long Size);

    /// <summary>
    /// Private storage for employee document files. Files are written outside wwwroot under generated names and are only ever
    /// served through authorised controller actions - a stored path never reaches the browser.
    /// </summary>
    public interface IEmployeeDocumentFileStore
    {
        long MaxFileBytes { get; }
        IReadOnlyList<string> AllowedExtensions { get; }
        int ExpiringDays { get; }
        int MaxBulkFiles { get; }
        int MaxBulkDownload { get; }

        /// <summary>Extension allow-list, size limit and a check that the content really is what the extension claims. Null = acceptable.</summary>
        Task<string?> ValidateAsync(IFormFile? file, CancellationToken ct = default);

        Task<StoredDocumentFile> SaveAsync(IFormFile file, string? tenantId, CancellationToken ct = default);

        /// <summary>Absolute path of a stored file, or null when the value is unknown, outside the storage roots or missing.</summary>
        string? ResolvePhysicalPath(string? storedPath);

        /// <summary>Removes a file that was stored in this request but never became a document (failed save). Never used for existing records.</summary>
        void DiscardUnreferenced(string? storedPath);

        string ContentTypeFor(string? extension);
    }
}
