using System.Net;
using Application.DTOs.Employee;
using Application.DTOs.EmployeeDocuments;
using Application.Interfaces;
using Application.Interfaces.Communication;
using Application.Interfaces.EmployeeInterface;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.EmployeeServices
{
    public class EmployeeDocumentService : IEmployeeDocumentService
    {
        private const int Batch = 200;
        private const int MaxReminderBatch = 200;

        private readonly ApplicationDbContext _context;
        private readonly IEmailSender? _email;
        private readonly INotificationService? _notifications;

        // Email + notification are optional so the service can be constructed without them (tests, older call sites);
        // reminders then report "not sent" per record instead of failing.
        public EmployeeDocumentService(ApplicationDbContext context, IEmailSender? email = null, INotificationService? notifications = null)
        {
            _context = context;
            _email = email;
            _notifications = notifications;
        }

        #region Helpers

        private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        private IQueryable<EmployeeDocument> Scope(string? tenantId)
        {
            var q = _context.EmployeeDocuments.Where(x => !x.IsDeleted);
            return string.IsNullOrEmpty(tenantId) ? q : q.Where(x => x.TenantId == tenantId);
        }

        private void AddAudit(string documentId, string? employeeId, string? tenantId, string action,
            string? oldValue, string? newValue, string? details, string? userId, string? batchId = null)
        {
            string? Cut(string? v, int n) => v == null ? null : v.Length > n ? v[..n] : v;
            var row = new EmployeeDocumentAuditLog
            {
                DocumentId = documentId,
                EmployeeId = employeeId,
                TenantId = tenantId,
                Action = action,
                OldValue = Cut(oldValue, 500),
                NewValue = Cut(newValue, 500),
                Details = Cut(details, 1000),
                BatchId = batchId,
                PerformedBy = userId,
                PerformedOn = DateTime.UtcNow,
                CreatedBy = userId ?? "system",
                CreatedOn = DateTime.UtcNow
            };
            row.Id = IDManager.GetNewId(row);
            _context.EmployeeDocumentAuditLogs.Add(row);
        }

        private static string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "-";

        private static void SetVerification(EmployeeDocument doc, string status, string? userId)
        {
            doc.VerificationStatus = status;
            doc.IsVerified = status == DocumentVerificationStatuses.Verified;
            doc.VerifiedOn = doc.IsVerified ? DateTime.UtcNow : null;
            doc.VerifiedBy = doc.IsVerified ? userId : null;
        }

        private static string Label(EmployeeDocument d) =>
            $"{d.Employee?.EmployeeCode} - {EmployeeDocumentRules.TypeText(d.DocumentType)}" +
            (string.IsNullOrWhiteSpace(d.DocumentName) ? "" : $" ({d.DocumentName})");

        /// <summary>Checks everything that does not need a file. Returns the first user-facing problem or null.</summary>
        private async Task<string?> CheckRulesAsync(string employeeId, EmployeeDocumentType type, string? number, DateTime? issue, DateTime? expiry,
            string? excludeDocId, string? tenantId, bool requireUniqueNumber, CancellationToken ct)
        {
            var dateErr = EmployeeDocumentRules.ValidateDates(issue, expiry);
            if (dateErr != null) return dateErr;

            var numErr = EmployeeDocumentRules.ValidateNumber(type, number);
            if (numErr != null) return numErr;

            var n = EmployeeDocumentRules.Normalize(number);
            if (string.IsNullOrEmpty(n) || !requireUniqueNumber) return null;

            // Candidates are narrowed in SQL by type, then compared on the normalised number in memory (spaces / hyphens ignored).
            var sameType = await Scope(tenantId)
                .Where(x => x.DocumentType == type && x.DocumentNumber != null && (excludeDocId == null || x.Id != excludeDocId))
                .Select(x => new { x.EmployeeId, x.DocumentNumber, x.Employee.EmployeeCode })
                .ToListAsync(ct);

            var clash = sameType.FirstOrDefault(x => EmployeeDocumentRules.Normalize(x.DocumentNumber) == n);
            if (clash == null) return null;

            if (clash.EmployeeId == employeeId)
                return $"This employee already has a {EmployeeDocumentRules.TypeText(type)} with the same number.";
            if (EmployeeDocumentRules.UniqueAcrossEmployees.Contains(type))
                return $"This {EmployeeDocumentRules.TypeText(type)} number is already recorded for employee {clash.EmployeeCode}.";
            return null;
        }

        private EmployeeDocumentDto MapToDto(EmployeeDocument e)
        {
            var today = EmployeeDocumentRules.Today();
            return new EmployeeDocumentDto
            {
                Id = e.Id,
                EmployeeId = e.EmployeeId,
                EmployeeCode = e.Employee?.EmployeeCode,
                EmployeeName = e.Employee == null ? "" : (e.Employee.FirstName + " " + e.Employee.LastName).Trim(),
                DocumentType = e.DocumentType,
                DocumentTypeText = EmployeeDocumentRules.TypeText(e.DocumentType),
                DocumentNumber = e.DocumentNumber,
                DocumentNumberMasked = EmployeeDocumentRules.Mask(e.DocumentNumber, e.DocumentType),
                DocumentName = e.DocumentName,
                FileName = e.FileName,
                FilePath = e.FilePath,
                FileExtension = e.FileExtension,
                FileSize = e.FileSize,
                IssueDate = e.IssueDate,
                ExpiryDate = e.ExpiryDate,
                IssuedBy = e.IssuedBy,
                IsVerified = e.IsVerified,
                VerifiedOn = e.VerifiedOn,
                VerifiedBy = e.VerifiedBy,
                VerificationStatus = e.VerificationStatus,
                DocumentStatus = e.DocumentStatus,
                ExpiryReminderEnabled = e.ExpiryReminderEnabled,
                ApplyToCompliance = e.ApplyToCompliance,
                LastReminderSentOn = e.LastReminderSentOn,
                DisplayStatus = EmployeeDocumentRules.DisplayStatus(e.DocumentStatus, e.VerificationStatus, e.ExpiryDate, today),
                Remarks = e.Remarks,
                TenantId = e.TenantId,
                CreatedOn = e.CreatedOn,
                CreatedBy = e.CreatedBy,
                ModifiedOn = e.ModifiedOn,
                ModifiedBy = e.ModifiedBy
            };
        }

        #endregion

        #region Single-record reads (unchanged contracts)

        public async Task<List<EmployeeDocumentDto>> GetAllAsync()
        {
            try
            {
                var documents = await _context.EmployeeDocuments.AsNoTracking()
                    .Include(x => x.Employee).Where(x => !x.IsDeleted)
                    .OrderByDescending(x => x.CreatedOn).ToListAsync();
                return documents.Select(MapToDto).ToList();
            }
            catch (Exception) { return new List<EmployeeDocumentDto>(); }
        }

        public async Task<EmployeeDocumentDto> GetByIdAsync(string id)
        {
            try
            {
                var d = await _context.EmployeeDocuments.AsNoTracking().Include(x => x.Employee)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                return d == null ? null! : MapToDto(d);
            }
            catch (Exception) { return null!; }
        }

        public async Task<List<EmployeeDocumentDto>> GetByEmployeeAsync(string employeeId)
        {
            try
            {
                var documents = await _context.EmployeeDocuments.AsNoTracking().Include(x => x.Employee)
                    .Where(x => x.EmployeeId == employeeId && !x.IsDeleted)
                    .OrderByDescending(x => x.CreatedOn).ToListAsync();
                return documents.Select(MapToDto).ToList();
            }
            catch (Exception) { return new List<EmployeeDocumentDto>(); }
        }

        public async Task<List<EmployeeDocumentDto>> GetByDocumentTypeAsync(EmployeeDocumentType documentType)
        {
            try
            {
                var documents = await _context.EmployeeDocuments.AsNoTracking().Include(x => x.Employee)
                    .Where(x => x.DocumentType == documentType && !x.IsDeleted)
                    .OrderByDescending(x => x.CreatedOn).ToListAsync();
                return documents.Select(MapToDto).ToList();
            }
            catch (Exception) { return new List<EmployeeDocumentDto>(); }
        }

        public async Task<List<EmployeeDocumentDto>> GetExpiredDocumentsAsync()
        {
            try
            {
                var today = EmployeeDocumentRules.Today();
                var documents = await _context.EmployeeDocuments.AsNoTracking().Include(x => x.Employee)
                    .Where(x => !x.IsDeleted && x.ExpiryDate.HasValue && x.ExpiryDate.Value < today)
                    .OrderBy(x => x.ExpiryDate).ToListAsync();
                return documents.Select(MapToDto).ToList();
            }
            catch (Exception) { return new List<EmployeeDocumentDto>(); }
        }

        public async Task<List<EmployeeDocumentDto>> GetExpiringDocumentsAsync(int days)
        {
            try
            {
                var today = EmployeeDocumentRules.Today();
                var end = today.AddDays(days + 1);
                var documents = await _context.EmployeeDocuments.AsNoTracking().Include(x => x.Employee)
                    .Where(x => !x.IsDeleted && x.ExpiryDate.HasValue && x.ExpiryDate.Value >= today && x.ExpiryDate.Value < end)
                    .OrderBy(x => x.ExpiryDate).ToListAsync();
                return documents.Select(MapToDto).ToList();
            }
            catch (Exception) { return new List<EmployeeDocumentDto>(); }
        }

        public async Task<bool> DocumentExistsAsync(string employeeId, EmployeeDocumentType documentType)
        {
            try
            {
                return await _context.EmployeeDocuments
                    .AnyAsync(x => x.EmployeeId == employeeId && x.DocumentType == documentType && !x.IsDeleted);
            }
            catch (Exception) { return false; }
        }

        #endregion

        #region Single-record writes

        public async Task<EmployeeDocumentDto> CreateAsync(EmployeeDocumentDto dto)
        {
            var problem = await CheckRulesAsync(dto.EmployeeId, dto.DocumentType, dto.DocumentNumber, dto.IssueDate, dto.ExpiryDate,
                null, dto.TenantId, requireUniqueNumber: true, default);
            if (problem != null) throw new InvalidOperationException(problem);
            if (EmployeeDocumentRules.ValidateStatus(dto.DocumentStatus) is { } se) throw new InvalidOperationException(se);
            if (EmployeeDocumentRules.ValidateVerification(dto.VerificationStatus) is { } ve) throw new InvalidOperationException(ve);

            var entity = new EmployeeDocument
            {
                Id = IDManager.GetNewId(new EmployeeDocument()),
                EmployeeId = dto.EmployeeId,
                DocumentType = dto.DocumentType,
                DocumentNumber = Clean(dto.DocumentNumber),
                DocumentName = Clean(dto.DocumentName),
                FileName = dto.FileName,
                FilePath = dto.FilePath ?? "",
                FileExtension = dto.FileExtension,
                FileSize = dto.FileSize,
                IssueDate = dto.IssueDate,
                ExpiryDate = dto.ExpiryDate,
                IssuedBy = Clean(dto.IssuedBy),
                Remarks = Clean(dto.Remarks),
                DocumentStatus = Clean(dto.DocumentStatus) ?? EmployeeDocumentStatuses.Active,
                ExpiryReminderEnabled = dto.ExpiryReminderEnabled,
                ApplyToCompliance = dto.ApplyToCompliance,
                TenantId = dto.TenantId,
                CreatedOn = DateTime.UtcNow,
                CreatedBy = dto.CreatedBy ?? "system"
            };
            SetVerification(entity, Clean(dto.VerificationStatus) ?? DocumentVerificationStatuses.Pending, dto.CreatedBy);

            _context.EmployeeDocuments.Add(entity);
            AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "Created", null,
                EmployeeDocumentRules.TypeText(entity.DocumentType), $"File: {entity.FileName}", dto.CreatedBy);
            await _context.SaveChangesAsync();

            return await GetByIdAsync(entity.Id);
        }

        public async Task<EmployeeDocumentDto> UpdateAsync(string id, EmployeeDocumentDto dto)
        {
            var entity = await _context.EmployeeDocuments.Include(x => x.Employee)
                .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (entity == null) return null!;

            if (EmployeeDocumentRules.ValidateStatus(dto.DocumentStatus) is { } se) throw new InvalidOperationException(se);
            if (EmployeeDocumentRules.ValidateVerification(dto.VerificationStatus) is { } ve) throw new InvalidOperationException(ve);

            var problem = await CheckRulesAsync(entity.EmployeeId, dto.DocumentType, dto.DocumentNumber, dto.IssueDate, dto.ExpiryDate,
                id, entity.TenantId, requireUniqueNumber: true, default);
            if (problem != null) throw new InvalidOperationException(problem);

            var by = dto.ModifiedBy;
            void Change(string field, string? o, string? n)
            {
                if (!string.Equals(o ?? "", n ?? "", StringComparison.Ordinal))
                    AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "Updated", o, n, field, by);
            }

            Change("Document Type", EmployeeDocumentRules.TypeText(entity.DocumentType), EmployeeDocumentRules.TypeText(dto.DocumentType));
            Change("Document Number", EmployeeDocumentRules.Mask(entity.DocumentNumber, entity.DocumentType),
                EmployeeDocumentRules.Mask(dto.DocumentNumber, dto.DocumentType));
            Change("Issue Date", D(entity.IssueDate), D(dto.IssueDate));
            Change("Expiry Date", D(entity.ExpiryDate), D(dto.ExpiryDate));
            Change("Issued By", entity.IssuedBy, Clean(dto.IssuedBy));
            Change("Remarks", entity.Remarks, Clean(dto.Remarks));

            entity.DocumentType = dto.DocumentType;
            entity.DocumentNumber = Clean(dto.DocumentNumber);
            entity.DocumentName = Clean(dto.DocumentName);
            entity.IssueDate = dto.IssueDate;
            entity.ExpiryDate = dto.ExpiryDate;
            entity.IssuedBy = Clean(dto.IssuedBy);
            entity.Remarks = Clean(dto.Remarks);
            entity.ExpiryReminderEnabled = dto.ExpiryReminderEnabled;
            entity.ApplyToCompliance = dto.ApplyToCompliance;

            // Replacing the file keeps the old one on disk and records which file it displaced.
            if (!string.IsNullOrWhiteSpace(dto.FilePath))
            {
                AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "FileReplaced", entity.FileName, dto.FileName,
                    $"Previous stored file retained: {entity.FilePath}", by);
                entity.FileName = dto.FileName;
                entity.FilePath = dto.FilePath;
                entity.FileExtension = dto.FileExtension;
                entity.FileSize = dto.FileSize;
            }

            if (!string.IsNullOrWhiteSpace(dto.DocumentStatus) && dto.DocumentStatus != entity.DocumentStatus)
            {
                AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "StatusChanged", entity.DocumentStatus, dto.DocumentStatus, null, by);
                entity.DocumentStatus = dto.DocumentStatus!;
            }
            if (!string.IsNullOrWhiteSpace(dto.VerificationStatus) && dto.VerificationStatus != entity.VerificationStatus)
            {
                AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "VerificationChanged", entity.VerificationStatus, dto.VerificationStatus, null, by);
                SetVerification(entity, dto.VerificationStatus!, by);
            }

            entity.ModifiedOn = DateTime.UtcNow;
            entity.ModifiedBy = by;
            await _context.SaveChangesAsync();
            return await GetByIdAsync(entity.Id);
        }

        public async Task<bool> DeleteAsync(string id)
        {
            var entity = await _context.EmployeeDocuments.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (entity == null) return false;

            // Soft delete only: the row and the stored file are retained (history / retention); the soft-delete pipeline stamps who and when.
            entity.IsDeleted = true;
            entity.ModifiedOn = DateTime.UtcNow;
            AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "Deleted", entity.FileName, null, "Soft delete", null);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> VerifyDocumentAsync(string id, string verifiedBy, string? remarks)
        {
            var entity = await _context.EmployeeDocuments.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (entity == null) return false;

            AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "VerificationChanged", entity.VerificationStatus,
                DocumentVerificationStatuses.Verified, remarks, verifiedBy);
            SetVerification(entity, DocumentVerificationStatuses.Verified, verifiedBy);
            if (!string.IsNullOrWhiteSpace(remarks)) entity.Remarks = remarks.Trim();
            entity.ModifiedOn = DateTime.UtcNow;
            entity.ModifiedBy = verifiedBy;
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> UnVerifyDocumentAsync(string id)
        {
            var entity = await _context.EmployeeDocuments.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (entity == null) return false;

            AddAudit(entity.Id, entity.EmployeeId, entity.TenantId, "VerificationChanged", entity.VerificationStatus,
                DocumentVerificationStatuses.Pending, null, null);
            SetVerification(entity, DocumentVerificationStatuses.Pending, null);
            entity.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        #endregion

        #region Register: search / summary / templates

        public async Task<PagedDocumentsDto> SearchAsync(EmployeeDocumentFilterDto f, string? tenantId, string? scopeEmployeeId = null, CancellationToken ct = default)
        {
            var today = EmployeeDocumentRules.Today();
            var days = f.ExpiringDays <= 0 ? 30 : f.ExpiringDays;
            var windowEnd = today.AddDays(days + 1);

            var baseQ = Scope(tenantId).AsNoTracking();
            if (!string.IsNullOrEmpty(scopeEmployeeId)) baseQ = baseQ.Where(x => x.EmployeeId == scopeEmployeeId);
            var total = await baseQ.CountAsync(ct);

            var q = baseQ;
            if (f.Ids is { Count: > 0 }) q = q.Where(x => f.Ids.Contains(x.Id));
            if (!string.IsNullOrWhiteSpace(f.EmployeeId)) q = q.Where(x => x.EmployeeId == f.EmployeeId);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) q = q.Where(x => x.Employee.DepartmentId == f.DepartmentId);
            if (f.DocumentType.HasValue) { var t = (EmployeeDocumentType)f.DocumentType.Value; q = q.Where(x => x.DocumentType == t); }
            if (!string.IsNullOrWhiteSpace(f.DocumentStatus)) q = q.Where(x => x.DocumentStatus == f.DocumentStatus);
            if (!string.IsNullOrWhiteSpace(f.VerificationStatus)) q = q.Where(x => x.VerificationStatus == f.VerificationStatus);
            if (f.IssueFrom.HasValue) q = q.Where(x => x.IssueDate >= f.IssueFrom.Value.Date);
            if (f.IssueTo.HasValue) { var to = f.IssueTo.Value.Date.AddDays(1); q = q.Where(x => x.IssueDate < to); }
            if (f.ExpiryFrom.HasValue) q = q.Where(x => x.ExpiryDate >= f.ExpiryFrom.Value.Date);
            if (f.ExpiryTo.HasValue) { var to = f.ExpiryTo.Value.Date.AddDays(1); q = q.Where(x => x.ExpiryDate < to); }

            switch ((f.Validity ?? "").ToLowerInvariant())
            {
                case "expired": q = q.Where(x => x.ExpiryDate != null && x.ExpiryDate < today); break;
                case "expiring": q = q.Where(x => x.ExpiryDate != null && x.ExpiryDate >= today && x.ExpiryDate < windowEnd); break;
                case "valid": q = q.Where(x => x.ExpiryDate == null || x.ExpiryDate >= windowEnd); break;
                case "noexpiry": q = q.Where(x => x.ExpiryDate == null); break;
            }

            if (!string.IsNullOrWhiteSpace(f.Search))
            {
                var s = f.Search.Trim();
                q = q.Where(x => x.Employee.EmployeeCode.Contains(s)
                              || x.Employee.FirstName.Contains(s)
                              || (x.Employee.LastName != null && x.Employee.LastName.Contains(s))
                              || (x.Employee.FirstName + " " + x.Employee.LastName).Contains(s)
                              || (x.DocumentName != null && x.DocumentName.Contains(s)));
            }

            var filtered = await q.CountAsync(ct);

            var desc = string.Equals(f.SortDir, "desc", StringComparison.OrdinalIgnoreCase);
            IOrderedQueryable<EmployeeDocument> ordered = (f.SortBy ?? "").ToLowerInvariant() switch
            {
                "employeecode" => desc ? q.OrderByDescending(x => x.Employee.EmployeeCode) : q.OrderBy(x => x.Employee.EmployeeCode),
                "employeename" => desc ? q.OrderByDescending(x => x.Employee.FirstName) : q.OrderBy(x => x.Employee.FirstName),
                "department" => desc ? q.OrderByDescending(x => x.Employee.Department!.Name) : q.OrderBy(x => x.Employee.Department!.Name),
                "documenttype" => desc ? q.OrderByDescending(x => x.DocumentType) : q.OrderBy(x => x.DocumentType),
                "issuedate" => desc ? q.OrderByDescending(x => x.IssueDate) : q.OrderBy(x => x.IssueDate),
                "expirydate" => desc ? q.OrderByDescending(x => x.ExpiryDate) : q.OrderBy(x => x.ExpiryDate),
                "status" => desc ? q.OrderByDescending(x => x.DocumentStatus) : q.OrderBy(x => x.DocumentStatus),
                "verification" => desc ? q.OrderByDescending(x => x.VerificationStatus) : q.OrderBy(x => x.VerificationStatus),
                "uploadedon" => desc ? q.OrderByDescending(x => x.CreatedOn) : q.OrderBy(x => x.CreatedOn),
                _ => q.OrderByDescending(x => x.CreatedOn)
            };

            var take = Math.Clamp(f.Take <= 0 ? 10 : f.Take, 1, 500);
            var rows = await ordered.ThenBy(x => x.Id).Skip(Math.Max(0, f.Skip)).Take(take)
                .Select(x => new
                {
                    x.Id, x.EmployeeId, x.Employee.EmployeeCode, x.Employee.FirstName, x.Employee.LastName,
                    Department = x.Employee.Department != null ? x.Employee.Department.Name : null,
                    Designation = x.Employee.Designation != null ? x.Employee.Designation.Name : null,
                    x.DocumentType, x.DocumentName, x.DocumentNumber, x.IssueDate, x.ExpiryDate,
                    x.DocumentStatus, x.VerificationStatus, x.FileName, x.FileSize, x.FileExtension, x.FilePath, x.CreatedOn
                }).ToListAsync(ct);

            return new PagedDocumentsDto
            {
                TotalCount = total,
                FilteredCount = filtered,
                Items = rows.Select(r => new EmployeeDocumentListItemDto
                {
                    Id = r.Id,
                    EmployeeId = r.EmployeeId,
                    EmployeeCode = r.EmployeeCode,
                    EmployeeName = ((r.FirstName ?? "") + " " + (r.LastName ?? "")).Trim(),
                    DepartmentName = r.Department,
                    DesignationName = r.Designation,
                    DocumentType = (int)r.DocumentType,
                    DocumentTypeText = EmployeeDocumentRules.TypeText(r.DocumentType),
                    DocumentName = r.DocumentName,
                    DocumentNumberMasked = EmployeeDocumentRules.Mask(r.DocumentNumber, r.DocumentType),
                    IsSensitive = EmployeeDocumentRules.IsSensitive(r.DocumentType),
                    IssueDate = r.IssueDate,
                    ExpiryDate = r.ExpiryDate,
                    DocumentStatus = r.DocumentStatus,
                    VerificationStatus = r.VerificationStatus,
                    ValidityStatus = EmployeeDocumentRules.ValidityOf(r.ExpiryDate, today, days),
                    DisplayStatus = EmployeeDocumentRules.DisplayStatus(r.DocumentStatus, r.VerificationStatus, r.ExpiryDate, today, days),
                    FileName = r.FileName,
                    FileSize = r.FileSize,
                    FileExtension = r.FileExtension,
                    HasFile = !string.IsNullOrWhiteSpace(r.FilePath),
                    FilePath = r.FilePath,
                    UploadedOn = r.CreatedOn
                }).ToList()
            };
        }

        public async Task<EmployeeDocumentSummaryDto> GetSummaryAsync(string? tenantId, int expiringDays = 30, CancellationToken ct = default)
        {
            var today = EmployeeDocumentRules.Today();
            var days = expiringDays <= 0 ? 30 : expiringDays;
            var end = today.AddDays(days + 1);
            var q = Scope(tenantId).AsNoTracking();

            return new EmployeeDocumentSummaryDto
            {
                ExpiringDays = days,
                Total = await q.CountAsync(ct),
                Active = await q.CountAsync(x => x.DocumentStatus == EmployeeDocumentStatuses.Active
                                              && (x.ExpiryDate == null || x.ExpiryDate >= today), ct),
                ExpiringSoon = await q.CountAsync(x => x.DocumentStatus != EmployeeDocumentStatuses.Archived
                                                    && x.ExpiryDate != null && x.ExpiryDate >= today && x.ExpiryDate < end, ct),
                Expired = await q.CountAsync(x => x.DocumentStatus != EmployeeDocumentStatuses.Archived
                                               && x.ExpiryDate != null && x.ExpiryDate < today, ct),
                PendingVerification = await q.CountAsync(x => x.DocumentStatus == EmployeeDocumentStatuses.Active
                                                           && x.VerificationStatus == DocumentVerificationStatuses.Pending, ct)
            };
        }

        public async Task<List<EmployeeDocumentListItemDto>> GetByIdsAsync(IEnumerable<string> ids, string? tenantId, CancellationToken ct = default)
        {
            var list = new List<EmployeeDocumentListItemDto>();
            foreach (var chunk in ids.Distinct().Chunk(Batch))
            {
                var part = await SearchAsync(new EmployeeDocumentFilterDto { Ids = chunk.ToList(), Take = Batch }, tenantId, null, ct);
                list.AddRange(part.Items);
            }
            return list;
        }

        public async Task<List<DocumentTemplateDto>> GetTemplatesAsync(string? tenantId, int expiringDays = 30, CancellationToken ct = default)
        {
            var today = EmployeeDocumentRules.Today();
            var end = today.AddDays((expiringDays <= 0 ? 30 : expiringDays) + 1);
            var stats = await Scope(tenantId).AsNoTracking()
                .GroupBy(x => x.DocumentType)
                .Select(g => new
                {
                    Type = g.Key,
                    Count = g.Count(),
                    Expiring = g.Count(x => x.ExpiryDate != null && x.ExpiryDate >= today && x.ExpiryDate < end),
                    Expired = g.Count(x => x.ExpiryDate != null && x.ExpiryDate < today)
                }).ToListAsync(ct);

            return Enum.GetValues(typeof(EmployeeDocumentType)).Cast<EmployeeDocumentType>()
                .Select(t =>
                {
                    var s = stats.FirstOrDefault(x => x.Type == t);
                    return new DocumentTemplateDto
                    {
                        Value = (int)t,
                        Name = EmployeeDocumentRules.TypeText(t),
                        IsSensitive = EmployeeDocumentRules.IsSensitive(t),
                        NumberRule = EmployeeDocumentRules.NumberRule(t),
                        Count = s?.Count ?? 0,
                        Expiring = s?.Expiring ?? 0,
                        Expired = s?.Expired ?? 0
                    };
                }).ToList();
        }

        #endregion

        #region Bulk update / delete

        private async Task<List<EmployeeDocument>> LoadForBulkAsync(IEnumerable<string> ids, string? tenantId, CancellationToken ct)
        {
            var docs = new List<EmployeeDocument>();
            foreach (var chunk in ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Chunk(Batch))
                docs.AddRange(await Scope(tenantId).Include(x => x.Employee).Where(x => chunk.Contains(x.Id)).ToListAsync(ct));
            return docs;
        }

        public async Task<BulkResultDto> BulkUpdateAsync(BulkDocumentRequestDto req, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var result = new BulkResultDto { Operation = "Bulk Update", Preview = req.Preview, BatchId = Guid.NewGuid().ToString("N") };
            var fx = req.Fields ?? new BulkDocumentFieldsDto();

            if (EmployeeDocumentRules.ValidateStatus(fx.DocumentStatus) is { } se) throw new InvalidOperationException(se);
            if (EmployeeDocumentRules.ValidateVerification(fx.VerificationStatus) is { } ve) throw new InvalidOperationException(ve);
            if (fx.DocumentType.HasValue && !Enum.IsDefined(typeof(EmployeeDocumentType), fx.DocumentType.Value))
                throw new InvalidOperationException("Invalid document type.");
            var anything = fx.DocumentType.HasValue || fx.IssueDate.HasValue || fx.ExpiryDate.HasValue || fx.ClearExpiry
                || !string.IsNullOrWhiteSpace(fx.VerificationStatus) || !string.IsNullOrWhiteSpace(fx.DocumentStatus)
                || !string.IsNullOrWhiteSpace(fx.Remarks) || fx.ExpiryReminderEnabled.HasValue;
            if (!anything) throw new InvalidOperationException("Choose at least one field to update.");
            if (fx.ClearExpiry && fx.ExpiryDate.HasValue) throw new InvalidOperationException("Set an expiry date or clear it - not both.");

            var docs = await LoadForBulkAsync(req.Ids, tenantId, ct);
            foreach (var id in req.Ids.Distinct().Where(i => docs.All(d => d.Id != i)))
                result.Items.Add(new BulkItemResultDto { Id = id, Label = id, Success = false, Message = "Document not found." });

            var toApply = new List<(EmployeeDocument Doc, List<string> Changes)>();
            foreach (var d in docs)
            {
                var item = new BulkItemResultDto { Id = d.Id, Label = Label(d) };
                result.Items.Add(item);

                var type = fx.DocumentType.HasValue ? (EmployeeDocumentType)fx.DocumentType.Value : d.DocumentType;
                var issue = fx.IssueDate ?? d.IssueDate;
                var expiry = fx.ClearExpiry ? null : (fx.ExpiryDate ?? d.ExpiryDate);

                var problem = EmployeeDocumentRules.ValidateDates(issue, expiry);
                if (problem == null && type != d.DocumentType)
                {
                    // changing the type must not break the number rules / uniqueness of the existing document number
                    problem = await CheckRulesAsync(d.EmployeeId, type, d.DocumentNumber, issue, expiry, d.Id, tenantId, true, ct);
                }
                if (problem != null) { item.Success = false; item.Message = problem; continue; }

                var changes = new List<string>();
                if (type != d.DocumentType) changes.Add($"Type: {EmployeeDocumentRules.TypeText(d.DocumentType)} → {EmployeeDocumentRules.TypeText(type)}");
                if (fx.IssueDate.HasValue && fx.IssueDate.Value.Date != d.IssueDate?.Date) changes.Add($"Issue Date: {D(d.IssueDate)} → {D(issue)}");
                if ((fx.ClearExpiry && d.ExpiryDate != null) || (fx.ExpiryDate.HasValue && fx.ExpiryDate.Value.Date != d.ExpiryDate?.Date))
                    changes.Add($"Expiry Date: {D(d.ExpiryDate)} → {D(expiry)}");
                if (!string.IsNullOrWhiteSpace(fx.VerificationStatus) && fx.VerificationStatus != d.VerificationStatus)
                    changes.Add($"Verification: {d.VerificationStatus} → {fx.VerificationStatus}");
                if (!string.IsNullOrWhiteSpace(fx.DocumentStatus) && fx.DocumentStatus != d.DocumentStatus)
                    changes.Add($"Status: {d.DocumentStatus} → {fx.DocumentStatus}");
                if (!string.IsNullOrWhiteSpace(fx.Remarks)) changes.Add(fx.AppendRemarks ? "Remarks appended" : "Remarks replaced");
                if (fx.ExpiryReminderEnabled.HasValue && fx.ExpiryReminderEnabled.Value != d.ExpiryReminderEnabled)
                    changes.Add($"Expiry reminder: {(d.ExpiryReminderEnabled ? "On" : "Off")} → {(fx.ExpiryReminderEnabled.Value ? "On" : "Off")}");

                item.Success = true;
                item.Message = changes.Count == 0 ? "No change needed." : (req.Preview ? "Will change - " : "Updated - ") + string.Join("; ", changes);
                if (changes.Count > 0) toApply.Add((d, changes));
            }

            if (!req.Preview && toApply.Count > 0)
            {
                var strategy = _context.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    foreach (var (d, changes) in toApply)
                    {
                        var type = fx.DocumentType.HasValue ? (EmployeeDocumentType)fx.DocumentType.Value : d.DocumentType;
                        d.DocumentType = type;
                        if (fx.IssueDate.HasValue) d.IssueDate = fx.IssueDate.Value.Date;
                        if (fx.ClearExpiry) d.ExpiryDate = null; else if (fx.ExpiryDate.HasValue) d.ExpiryDate = fx.ExpiryDate.Value.Date;
                        if (!string.IsNullOrWhiteSpace(fx.DocumentStatus)) d.DocumentStatus = fx.DocumentStatus!;
                        if (!string.IsNullOrWhiteSpace(fx.VerificationStatus) && fx.VerificationStatus != d.VerificationStatus)
                            SetVerification(d, fx.VerificationStatus!, userId);
                        if (fx.ExpiryReminderEnabled.HasValue) d.ExpiryReminderEnabled = fx.ExpiryReminderEnabled.Value;
                        if (!string.IsNullOrWhiteSpace(fx.Remarks))
                        {
                            var add = fx.Remarks!.Trim();
                            var merged = fx.AppendRemarks && !string.IsNullOrWhiteSpace(d.Remarks) ? d.Remarks + " | " + add : add;
                            d.Remarks = merged.Length > 500 ? merged[..500] : merged;
                        }
                        d.ModifiedOn = DateTime.UtcNow;
                        d.ModifiedBy = userId;
                        foreach (var c in changes)
                            AddAudit(d.Id, d.EmployeeId, d.TenantId, "BulkUpdated", null, c, req.Reason, userId, result.BatchId);
                    }
                    await _context.SaveChangesAsync(ct);
                });
            }
            return result;
        }

        public async Task<BulkResultDto> BulkDeleteAsync(BulkDocumentRequestDto req, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var result = new BulkResultDto { Operation = "Bulk Delete", Preview = req.Preview, BatchId = Guid.NewGuid().ToString("N") };
            var docs = await LoadForBulkAsync(req.Ids, tenantId, ct);

            foreach (var id in req.Ids.Distinct().Where(i => docs.All(d => d.Id != i)))
                result.Items.Add(new BulkItemResultDto { Id = id, Label = id, Success = false, Message = "Document not found or already deleted." });

            foreach (var d in docs)
                result.Items.Add(new BulkItemResultDto
                {
                    Id = d.Id, Label = Label(d), Success = true,
                    Message = req.Preview ? "Will be moved to the recycle bin (file retained)." : "Deleted (soft delete, file retained)."
                });

            if (!req.Preview && docs.Count > 0)
            {
                var strategy = _context.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    foreach (var d in docs)
                    {
                        d.IsDeleted = true;       // DeletedOn / DeletedBy are stamped by the soft-delete pipeline
                        d.ModifiedOn = DateTime.UtcNow;
                        d.ModifiedBy = userId;
                        AddAudit(d.Id, d.EmployeeId, d.TenantId, "Deleted", d.FileName, null,
                            string.IsNullOrWhiteSpace(req.Reason) ? "Bulk delete (soft)" : "Bulk delete (soft): " + req.Reason, userId, result.BatchId);
                    }
                    await _context.SaveChangesAsync(ct);
                });
            }
            return result;
        }

        #endregion

        #region Reminders

        public async Task<BulkResultDto> SendRemindersAsync(IEnumerable<string> ids, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var result = new BulkResultDto { Operation = "Expiry Reminder", BatchId = Guid.NewGuid().ToString("N") };
            var list = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            if (list.Count > MaxReminderBatch)
                throw new InvalidOperationException($"Select at most {MaxReminderBatch} documents per reminder run.");

            var docs = await LoadForBulkAsync(list, tenantId, ct);
            foreach (var id in list.Where(i => docs.All(d => d.Id != i)))
                result.Items.Add(new BulkItemResultDto { Id = id, Label = id, Success = false, Message = "Document not found." });

            var employeeIds = docs.Select(d => d.EmployeeId).Distinct().ToList();
            var users = await _context.Users.AsNoTracking()
                .Where(u => u.EmployeeId != null && employeeIds.Contains(u.EmployeeId))
                .Select(u => new { u.Id, u.EmployeeId }).ToListAsync(ct);

            var today = EmployeeDocumentRules.Today();
            foreach (var d in docs)
            {
                var item = new BulkItemResultDto { Id = d.Id, Label = Label(d) };
                result.Items.Add(item);

                if (!d.ExpiryDate.HasValue) { item.Message = "No expiry date - nothing to remind about."; continue; }

                var left = (d.ExpiryDate.Value.Date - today).Days;
                var when = left < 0 ? $"expired on {D(d.ExpiryDate)}" : left == 0 ? "expires today" : $"expires on {D(d.ExpiryDate)} ({left} day(s) left)";
                var typeText = EmployeeDocumentRules.TypeText(d.DocumentType);
                var name = (d.Employee.FirstName + " " + d.Employee.LastName).Trim();
                var title = $"{typeText} {(left < 0 ? "expired" : "expiring")}";
                var message = $"Your {typeText} {when}. Please submit a renewed copy to HR.";

                var channels = new List<string>();
                var problems = new List<string>();

                if (_notifications != null)
                {
                    var user = users.FirstOrDefault(u => u.EmployeeId == d.EmployeeId);
                    if (user != null)
                    {
                        var nid = await _notifications.CreateDirectAsync(user.Id, title, message, "DocumentExpiry",
                            "/EmployeeDocument/MyDocuments", "EMPLOYEE_DOCUMENT", d.Id, d.TenantId, userId);
                        if (nid != null) channels.Add("in-app"); else problems.Add("in-app notification failed");
                    }
                    else problems.Add("employee has no login");
                }

                if (!string.IsNullOrWhiteSpace(d.Employee.Email) && _email != null)
                {
                    var body = $"<p>Dear {WebUtility.HtmlEncode(name)},</p><p>{WebUtility.HtmlEncode(message)}</p><p>Regards,<br/>HR</p>";
                    var ok = await _email.SendAsync(d.Employee.Email!, title, body, true);
                    if (ok) channels.Add("email"); else problems.Add("email could not be sent");
                }
                else problems.Add("no email address");

                item.Success = channels.Count > 0;
                item.Message = item.Success
                    ? "Sent via " + string.Join(" + ", channels) + (problems.Count > 0 ? $" ({string.Join(", ", problems)})" : "")
                    : "Not sent - " + string.Join(", ", problems);

                if (item.Success)
                {
                    d.LastReminderSentOn = DateTime.UtcNow;
                    AddAudit(d.Id, d.EmployeeId, d.TenantId, "ReminderSent", null, string.Join(" + ", channels), when, userId, result.BatchId);
                }
            }

            await _context.SaveChangesAsync(ct);
            return result;
        }

        #endregion

        #region Bulk upload

        public async Task<List<ValidateUploadResultDto>> ValidateUploadAsync(IEnumerable<ValidateUploadItemDto> items, string? tenantId, CancellationToken ct = default)
        {
            var list = items.ToList();
            var codes = list.Where(i => string.IsNullOrWhiteSpace(i.EmployeeId) && !string.IsNullOrWhiteSpace(i.EmployeeCode))
                            .Select(i => i.EmployeeCode!.Trim()).Distinct().ToList();
            var ids = list.Where(i => !string.IsNullOrWhiteSpace(i.EmployeeId)).Select(i => i.EmployeeId!).Distinct().ToList();

            var emps = await _context.Employees.AsNoTracking()
                .Where(e => (tenantId == null || e.TenantId == tenantId) && (codes.Contains(e.EmployeeCode) || ids.Contains(e.Id)))
                .Select(e => new { e.Id, e.EmployeeCode, e.FirstName, e.LastName }).ToListAsync(ct);

            var results = new List<ValidateUploadResultDto>();
            var seen = new HashSet<string>();
            foreach (var i in list)
            {
                var r = new ValidateUploadResultDto { Key = i.Key, DocumentTypeText = i.DocumentTypeText };
                results.Add(r);

                var emp = !string.IsNullOrWhiteSpace(i.EmployeeId)
                    ? emps.FirstOrDefault(e => e.Id == i.EmployeeId)
                    : emps.FirstOrDefault(e => string.Equals(e.EmployeeCode, i.EmployeeCode?.Trim(), StringComparison.OrdinalIgnoreCase));
                if (emp == null) { r.Errors.Add("Employee not found."); continue; }
                r.EmployeeId = emp.Id; r.EmployeeCode = emp.EmployeeCode;
                r.EmployeeName = ((emp.FirstName ?? "") + " " + (emp.LastName ?? "")).Trim();

                EmployeeDocumentType type;
                if (i.DocumentType.HasValue && Enum.IsDefined(typeof(EmployeeDocumentType), i.DocumentType.Value)) type = (EmployeeDocumentType)i.DocumentType.Value;
                else if (!EmployeeDocumentRules.TryParseType(i.DocumentTypeText, out type)) { r.Errors.Add("Unknown document type."); continue; }
                r.DocumentType = (int)type; r.DocumentTypeText = EmployeeDocumentRules.TypeText(type);

                var dup = $"{emp.Id}|{(int)type}|{EmployeeDocumentRules.Normalize(i.DocumentNumber)}";
                if (!seen.Add(dup) && !string.IsNullOrEmpty(EmployeeDocumentRules.Normalize(i.DocumentNumber)))
                { r.Errors.Add("Same employee, type and number appear more than once in this upload."); continue; }

                var existing = await Scope(tenantId).AsNoTracking()
                    .Where(x => x.EmployeeId == emp.Id && x.DocumentType == type).Select(x => new { x.DocumentNumber }).ToListAsync(ct);
                var n = EmployeeDocumentRules.Normalize(i.DocumentNumber);
                var sameNumber = !string.IsNullOrEmpty(n) && existing.Any(x => EmployeeDocumentRules.Normalize(x.DocumentNumber) == n);

                if (i.Replace)
                {
                    if (existing.Count > 0) { r.WillReplace = true; r.Warnings.Add("The existing file of this type will be replaced (the old file is kept for history)."); }
                    else r.Warnings.Add("Replace requested but there is no existing document - a new one will be created.");
                }
                else if (existing.Count > 0)
                {
                    if (sameNumber) { r.Errors.Add("This employee already has this document. Tick Replace to replace its file."); continue; }
                    r.Warnings.Add($"Employee already has {existing.Count} {r.DocumentTypeText} document(s); this will be added as another.");
                }

                var problem = await CheckRulesAsync(emp.Id, type, i.DocumentNumber, i.IssueDate, i.ExpiryDate, null, tenantId,
                    requireUniqueNumber: !i.Replace, ct);
                if (problem != null) r.Errors.Add(problem);
            }
            return results;
        }

        public async Task<List<BulkCreateResultItemDto>> BulkCreateAsync(BulkCreateRequestDto request, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var results = new List<BulkCreateResultItemDto>();
            var batchId = Guid.NewGuid().ToString("N");

            foreach (var i in request.Items)
            {
                var r = new BulkCreateResultItemDto { Key = i.Key };
                results.Add(r);
                try
                {
                    var emp = await _context.Employees.AsNoTracking()
                        .Where(e => e.Id == i.EmployeeId && (tenantId == null || e.TenantId == tenantId))
                        .Select(e => e.Id).FirstOrDefaultAsync(ct);
                    if (emp == null) { r.Message = "Employee not found."; continue; }
                    if (!Enum.IsDefined(typeof(EmployeeDocumentType), i.DocumentType)) { r.Message = "Unknown document type."; continue; }
                    var type = (EmployeeDocumentType)i.DocumentType;
                    var vs = Clean(i.VerificationStatus) ?? DocumentVerificationStatuses.Pending;
                    if (EmployeeDocumentRules.ValidateVerification(vs) is { } vErr) { r.Message = vErr; continue; }

                    EmployeeDocument? target = null;
                    if (i.Replace)
                    {
                        var n = EmployeeDocumentRules.Normalize(i.DocumentNumber);
                        var candidates = await Scope(tenantId).Where(x => x.EmployeeId == i.EmployeeId && x.DocumentType == type)
                            .OrderByDescending(x => x.CreatedOn).ToListAsync(ct);
                        target = string.IsNullOrEmpty(n)
                            ? candidates.FirstOrDefault()
                            : candidates.FirstOrDefault(x => EmployeeDocumentRules.Normalize(x.DocumentNumber) == n) ?? candidates.FirstOrDefault();
                    }

                    var problem = await CheckRulesAsync(i.EmployeeId, type, i.DocumentNumber, i.IssueDate, i.ExpiryDate,
                        target?.Id, tenantId, requireUniqueNumber: true, ct);
                    if (problem != null) { r.Message = problem; continue; }

                    if (target != null)
                    {
                        r.PreviousFilePath = target.FilePath;
                        AddAudit(target.Id, target.EmployeeId, target.TenantId, "FileReplaced", target.FileName, i.FileName,
                            $"Bulk upload. Previous stored file retained: {target.FilePath}", userId, batchId);
                        target.FileName = i.FileName; target.FilePath = i.FilePath;
                        target.FileExtension = i.FileExtension; target.FileSize = i.FileSize;
                        if (!string.IsNullOrWhiteSpace(i.DocumentNumber)) target.DocumentNumber = Clean(i.DocumentNumber);
                        if (i.IssueDate.HasValue) target.IssueDate = i.IssueDate;
                        if (i.ExpiryDate.HasValue) target.ExpiryDate = i.ExpiryDate;
                        // a new file has not been checked yet
                        SetVerification(target, DocumentVerificationStatuses.Pending, null);
                        target.ModifiedOn = DateTime.UtcNow; target.ModifiedBy = userId;
                        r.DocumentId = target.Id; r.Action = "Replaced";
                    }
                    else
                    {
                        var e = new EmployeeDocument
                        {
                            Id = IDManager.GetNewId(new EmployeeDocument()),
                            EmployeeId = i.EmployeeId, DocumentType = type,
                            DocumentNumber = Clean(i.DocumentNumber), DocumentName = Clean(i.DocumentName),
                            FileName = i.FileName, FilePath = i.FilePath, FileExtension = i.FileExtension, FileSize = i.FileSize,
                            IssueDate = i.IssueDate, ExpiryDate = i.ExpiryDate, IssuedBy = Clean(i.IssuedBy), Remarks = Clean(i.Remarks),
                            ExpiryReminderEnabled = i.ExpiryReminderEnabled, ApplyToCompliance = i.ApplyToCompliance,
                            TenantId = tenantId, CreatedBy = userId ?? "system", CreatedOn = DateTime.UtcNow
                        };
                        SetVerification(e, vs, userId);
                        _context.EmployeeDocuments.Add(e);
                        AddAudit(e.Id, e.EmployeeId, tenantId, "Created", null, EmployeeDocumentRules.TypeText(type), $"Bulk upload: {i.FileName}", userId, batchId);
                        r.DocumentId = e.Id; r.Action = "Created";
                    }

                    // one save per file: a failure here only fails this file
                    await _context.SaveChangesAsync(ct);
                    r.Success = true;
                    r.Message = r.Action == "Replaced" ? "File replaced." : "Document created.";
                }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    r.Success = false;
                    r.DocumentId = null;
                    r.Message = ex.InnerException?.Message ?? ex.Message;
                }
            }
            return results;
        }

        #endregion

        #region Sensitive access / history

        public async Task<string?> GetEmployeeIdForUserAsync(string? userId, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(userId)) return null;
            return await _context.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.EmployeeId).FirstOrDefaultAsync(ct);
        }

        public async Task<string?> RevealNumberAsync(string id, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var d = await Scope(tenantId).AsNoTracking().Where(x => x.Id == id)
                .Select(x => new { x.Id, x.EmployeeId, x.TenantId, x.DocumentNumber }).FirstOrDefaultAsync(ct);
            if (d == null) return null;
            AddAudit(d.Id, d.EmployeeId, d.TenantId, "NumberRevealed", null, null, "Full document number viewed", userId);
            await _context.SaveChangesAsync(ct);
            return d.DocumentNumber;
        }

        public async Task LogAsync(IEnumerable<string> documentIds, string action, string? details, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var ids = documentIds.Distinct().ToList();
            if (ids.Count == 0) return;
            var rows = await Scope(tenantId).AsNoTracking().Where(x => ids.Contains(x.Id))
                .Select(x => new { x.Id, x.EmployeeId, x.TenantId }).ToListAsync(ct);
            var batch = ids.Count > 1 ? Guid.NewGuid().ToString("N") : null;
            foreach (var r in rows) AddAudit(r.Id, r.EmployeeId, r.TenantId, action, null, null, details, userId, batch);
            await _context.SaveChangesAsync(ct);
        }

        public async Task<List<DocumentAuditDto>> GetAuditAsync(string documentId, string? tenantId, CancellationToken ct = default)
        {
            var q = _context.EmployeeDocumentAuditLogs.AsNoTracking().Where(x => x.DocumentId == documentId);
            if (!string.IsNullOrEmpty(tenantId)) q = q.Where(x => x.TenantId == tenantId);
            var rows = await q.OrderByDescending(x => x.PerformedOn).Take(200).ToListAsync(ct);

            var userIds = rows.Select(r => r.PerformedBy).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var names = await _context.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
                .Select(u => new { u.Id, u.Username }).ToDictionaryAsync(u => u.Id, u => u.Username, ct);

            return rows.Select(r => new DocumentAuditDto
            {
                Action = r.Action, OldValue = r.OldValue, NewValue = r.NewValue, Details = r.Details,
                PerformedBy = r.PerformedBy != null && names.TryGetValue(r.PerformedBy, out var n) ? n : r.PerformedBy,
                PerformedOn = r.PerformedOn
            }).ToList();
        }

        #endregion
    }
}
