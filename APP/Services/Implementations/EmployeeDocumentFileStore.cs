using System.Text.RegularExpressions;
using APP.Services.Interfaces;

namespace APP.Services.Implementations
{
    public class EmployeeDocumentFileStore : IEmployeeDocumentFileStore
    {
        private const string PrivatePrefix = "private:";
        private const string LegacyPrefix = "/Uploads/EmployeeDocuments/";

        // Executable / script extensions are refused even when they are hidden in the middle of a name ("a.exe.pdf").
        private static readonly HashSet<string> Dangerous = new(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".dll", ".bat", ".cmd", ".com", ".msi", ".scr", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".jar",
            ".sh", ".php", ".asp", ".aspx", ".cshtml", ".html", ".htm", ".svg", ".hta", ".lnk", ".reg"
        };

        private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = "application/pdf", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png",
            [".doc"] = "application/msword",
            [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            [".xls"] = "application/vnd.ms-excel",
            [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        };

        private readonly string _root;       // private storage
        private readonly string _legacyRoot; // wwwroot/Uploads/EmployeeDocuments (files saved before this change)

        public long MaxFileBytes { get; }
        public IReadOnlyList<string> AllowedExtensions { get; }
        public int ExpiringDays { get; }
        public int MaxBulkFiles { get; }
        public int MaxBulkDownload { get; }

        public EmployeeDocumentFileStore(IConfiguration config, IWebHostEnvironment env)
        {
            var s = config.GetSection("EmployeeDocuments");
            var mb = s.GetValue<int?>("MaxFileSizeMB") ?? 5;
            MaxFileBytes = Math.Clamp(mb, 1, 100) * 1024L * 1024L;
            ExpiringDays = Math.Clamp(s.GetValue<int?>("ExpiringDays") ?? 30, 1, 365);
            MaxBulkFiles = Math.Clamp(s.GetValue<int?>("MaxBulkUploadFiles") ?? 100, 1, 500);
            MaxBulkDownload = Math.Clamp(s.GetValue<int?>("MaxBulkDownloadFiles") ?? 200, 1, 1000);

            var configured = s.GetSection("AllowedExtensions").Get<string[]>();
            var exts = (configured is { Length: > 0 } ? configured : ContentTypes.Keys.ToArray())
                .Select(e => e.StartsWith('.') ? e.ToLowerInvariant() : "." + e.ToLowerInvariant())
                .Where(e => ContentTypes.ContainsKey(e) && !Dangerous.Contains(e)).Distinct().ToList();
            AllowedExtensions = exts;

            var path = s.GetValue<string>("StoragePath");
            _root = Path.GetFullPath(string.IsNullOrWhiteSpace(path)
                ? Path.Combine(env.ContentRootPath, "App_Data", "EmployeeDocuments")
                : (Path.IsPathRooted(path) ? path : Path.Combine(env.ContentRootPath, path)));
            _legacyRoot = Path.GetFullPath(Path.Combine(env.ContentRootPath, "wwwroot", "Uploads", "EmployeeDocuments"));
        }

        public string ContentTypeFor(string? extension) =>
            extension != null && ContentTypes.TryGetValue(extension.StartsWith('.') ? extension : "." + extension, out var ct)
                ? ct : "application/octet-stream";

        // ---- validation ----

        public async Task<string?> ValidateAsync(IFormFile? file, CancellationToken ct = default)
        {
            if (file == null || file.Length == 0) return "The file is empty.";
            var name = Path.GetFileName(file.FileName ?? "");
            if (name.Length == 0 || name.Length > 250) return "Invalid file name.";

            foreach (var part in name.Split('.').Skip(1))
                if (Dangerous.Contains("." + part)) return "This file type is not allowed.";

            var ext = Path.GetExtension(name).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext))
                return "Only " + string.Join(", ", AllowedExtensions.Select(e => e.TrimStart('.').ToUpperInvariant())) + " files are allowed.";
            if (file.Length > MaxFileBytes)
                return $"File is larger than {MaxFileBytes / 1024 / 1024} MB.";

            // The extension is only a claim - check the first bytes really match it.
            var head = new byte[8];
            int read;
            await using (var s = file.OpenReadStream())
                read = await s.ReadAsync(head.AsMemory(0, 8), ct);
            if (!SignatureMatches(ext, head, read)) return "The file content does not match its extension.";
            return null;
        }

        private static bool SignatureMatches(string ext, byte[] h, int n)
        {
            bool Starts(params byte[] sig) => n >= sig.Length && sig.Select((b, i) => h[i] == b).All(x => x);
            return ext switch
            {
                ".pdf" => Starts(0x25, 0x50, 0x44, 0x46),
                ".jpg" or ".jpeg" => Starts(0xFF, 0xD8, 0xFF),
                ".png" => Starts(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A),
                ".docx" or ".xlsx" => Starts(0x50, 0x4B, 0x03, 0x04),
                ".doc" or ".xls" => Starts(0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1),
                _ => false
            };
        }

        // ---- storage ----

        public async Task<StoredDocumentFile> SaveAsync(IFormFile file, string? tenantId, CancellationToken ct = default)
        {
            var ext = Path.GetExtension(Path.GetFileName(file.FileName)).ToLowerInvariant();
            var tenantSeg = Regex.Replace(tenantId ?? "common", @"[^A-Za-z0-9_\-]", "_");
            if (tenantSeg.Length == 0 || tenantSeg.Length > 60) tenantSeg = "common";

            var stored = Guid.NewGuid().ToString("N") + ext;      // server-generated: no user-controlled path part
            var folder = Path.Combine(_root, tenantSeg);
            Directory.CreateDirectory(folder);
            var full = Path.GetFullPath(Path.Combine(folder, stored));
            if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Invalid storage path.");

            await using (var fs = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await file.CopyToAsync(fs, ct);

            return new StoredDocumentFile(Path.GetFileName(file.FileName), PrivatePrefix + tenantSeg + "/" + stored, ext, file.Length);
        }

        public string? ResolvePhysicalPath(string? storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath)) return null;
            string root, rel;
            if (storedPath.StartsWith(PrivatePrefix, StringComparison.Ordinal))
            { root = _root; rel = storedPath[PrivatePrefix.Length..]; }
            else if (storedPath.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase))
            { root = _legacyRoot; rel = storedPath[LegacyPrefix.Length..]; }
            else return null;

            if (rel.Contains("..") || rel.Contains(':')) return null;
            var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;   // path traversal guard
            return File.Exists(full) ? full : null;
        }

        public void DiscardUnreferenced(string? storedPath)
        {
            // Only files this store created in the current request may be discarded; legacy paths and anything else are left alone.
            if (storedPath == null || !storedPath.StartsWith(PrivatePrefix, StringComparison.Ordinal)) return;
            var p = ResolvePhysicalPath(storedPath);
            try { if (p != null) File.Delete(p); } catch { /* best effort */ }
        }
    }
}
