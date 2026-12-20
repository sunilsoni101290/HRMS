using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>
    /// Trainee registration. Independent from Employee Master. Every read and write is tenant scoped and limited to the
    /// caller's branch scope (IBranchEmployeeService) - a user can never see or touch a trainee of a branch they cannot access.
    /// </summary>
    public class TraineeService : ITraineeService
    {
        private const int ExportCap = 20000;
        private static readonly Regex MobileRx = new(@"^\+?[0-9][0-9 \-]{7,18}$", RegexOptions.Compiled);
        private static readonly Regex EmailRx = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

        // Allowed manual status moves. "Converted" is only ever set by Employee Conversion (Phase 5).
        private static readonly Dictionary<string, string[]> Transitions = new()
        {
            [TraineeStatus.Registered] = new[] { TraineeStatus.InTraining, TraineeStatus.OnHold, TraineeStatus.Discontinued },
            [TraineeStatus.InTraining] = new[] { TraineeStatus.OnHold, TraineeStatus.Extended, TraineeStatus.Completed, TraineeStatus.Failed, TraineeStatus.Discontinued },
            [TraineeStatus.OnHold] = new[] { TraineeStatus.InTraining, TraineeStatus.Discontinued },
            [TraineeStatus.Extended] = new[] { TraineeStatus.InTraining, TraineeStatus.OnHold, TraineeStatus.Completed, TraineeStatus.Failed, TraineeStatus.Discontinued },
            [TraineeStatus.Completed] = Array.Empty<string>(),
            [TraineeStatus.Failed] = new[] { TraineeStatus.InTraining, TraineeStatus.Discontinued },
            [TraineeStatus.Discontinued] = new[] { TraineeStatus.Registered },
            [TraineeStatus.Converted] = Array.Empty<string>()
        };

        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        private readonly ISequenceService _sequence;

        public TraineeService(ApplicationDbContext db, IBranchEmployeeService branchScope, ISequenceService sequence)
        { _db = db; _branchScope = branchScope; _sequence = sequence; }

        private static InvalidOperationException Err(string m) => new(m);
        private static string UserId(ClaimsPrincipal u) => u.FindFirst("UserId")?.Value ?? "System";
        private static string? Clean(string? v, int max) { v = v?.Trim(); if (string.IsNullOrEmpty(v)) return null; return v.Length > max ? v[..max] : v; }

        // ------------------------------------------------------------------ scope

        private async Task<(string TenantId, Application.DTOs.Dropdown.BranchAccessScope Scope)> ScopeAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, scope);
        }

        private IQueryable<Trainee> Scoped(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope)
        {
            var q = _db.Trainees.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches)
            {
                var ids = scope.BranchIds.ToList();
                q = q.Where(x => x.BranchId != null && ids.Contains(x.BranchId));
            }
            if (!string.IsNullOrEmpty(scope.DepartmentId)) { var d = scope.DepartmentId; q = q.Where(x => x.DepartmentId == d); }
            return q;
        }

        private static IQueryable<Trainee> Filter(IQueryable<Trainee> q, TraineeListQuery f, bool withStatus)
        {
            var s = f.Search?.Trim();
            if (!string.IsNullOrEmpty(s))
                q = q.Where(x => x.FullName.Contains(s) || x.TraineeCode.Contains(s) || (x.Mobile != null && x.Mobile.Contains(s)) || (x.Email != null && x.Email.Contains(s)));
            if (!string.IsNullOrEmpty(f.CategoryId)) q = q.Where(x => x.TrainingCategoryId == f.CategoryId);
            if (!string.IsNullOrEmpty(f.BranchId)) q = q.Where(x => x.BranchId == f.BranchId);
            if (!string.IsNullOrEmpty(f.DepartmentId)) q = q.Where(x => x.DepartmentId == f.DepartmentId);
            if (!string.IsNullOrEmpty(f.LegalClassification)) q = q.Where(x => x.LegalClassification == f.LegalClassification);
            if (f.JoiningFrom.HasValue) { var d = f.JoiningFrom.Value.Date; q = q.Where(x => x.JoiningDate >= d); }
            if (f.JoiningTo.HasValue) { var d = f.JoiningTo.Value.Date.AddDays(1); q = q.Where(x => x.JoiningDate < d); }
            if (withStatus && !string.IsNullOrEmpty(f.Status)) q = q.Where(x => x.Status == f.Status);
            return q;
        }

        // ------------------------------------------------------------------ list / export

        public async Task<TraineeListResult> ListAsync(ClaimsPrincipal user, TraineeListQuery query, CancellationToken ct = default)
        {
            query ??= new TraineeListQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            int page = query.Page < 1 ? 1 : query.Page, size = Math.Clamp(query.PageSize, 1, 200);

            var noStatus = Filter(Scoped(tenant, scope), query, false);
            var counts = await noStatus.GroupBy(x => x.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            int Cnt(params string[] st) => counts.Where(c => st.Contains(c.Key)).Sum(c => c.C);
            var summary = new TraineeSummary
            {
                Total = counts.Sum(c => c.C),
                Registered = Cnt(TraineeStatus.Registered),
                InTraining = Cnt(TraineeStatus.InTraining, TraineeStatus.Extended),
                Completed = Cnt(TraineeStatus.Completed, TraineeStatus.Converted),
                Discontinued = Cnt(TraineeStatus.Discontinued)
            };
            summary.Other = summary.Total - summary.Registered - summary.InTraining - summary.Completed - summary.Discontinued;

            var main = Filter(Scoped(tenant, scope), query, true);
            var total = await main.CountAsync(ct);
            var items = await Project(main.OrderByDescending(x => x.CreatedOn).ThenBy(x => x.TraineeCode).Skip((page - 1) * size).Take(size)).ToListAsync(ct);
            return new TraineeListResult { Items = items, TotalCount = total, Page = page, PageSize = size, Summary = summary };
        }

        public async Task<List<TraineeListItem>> ExportAsync(ClaimsPrincipal user, TraineeListQuery query, CancellationToken ct = default)
        {
            query ??= new TraineeListQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            var main = Filter(Scoped(tenant, scope), query, true);
            return await Project(main.OrderBy(x => x.TraineeCode).Take(ExportCap)).ToListAsync(ct);
        }

        private static IQueryable<TraineeListItem> Project(IQueryable<Trainee> q) => q.Select(x => new TraineeListItem
        {
            Id = x.Id, TraineeCode = x.TraineeCode, FullName = x.FullName, Gender = x.Gender, Mobile = x.Mobile, Email = x.Email,
            CategoryName = x.TrainingCategory!.Name, TypeName = x.TrainingType!.Name, LegalClassification = x.LegalClassification,
            BranchName = x.Branch!.Name, DepartmentName = x.Department!.Name, DesignationName = x.Designation!.Name,
            TrainerName = x.AssignedTrainer!.Name, JoiningDate = x.JoiningDate, TrainingStartDate = x.TrainingStartDate,
            ExpectedEndDate = x.ExpectedEndDate, DurationDays = x.DurationDays, Status = x.Status
        });

        // ------------------------------------------------------------------ get

        public async Task<TraineeDto?> GetAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var t = await Scoped(tenant, scope).AsNoTracking()
                .Include(x => x.Education).Include(x => x.Documents)
                .Include(x => x.TrainingCategory).Include(x => x.TrainingType).Include(x => x.Branch)
                .Include(x => x.Department).Include(x => x.Designation).Include(x => x.ReportingManager).Include(x => x.AssignedTrainer)
                .AsSplitQuery()
                .FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t == null) return null;

            var creators = t.Documents.Select(d => d.CreatedBy).Distinct().ToList();
            var names = await _db.Users.AsNoTracking().Where(u => creators.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);

            return new TraineeDto
            {
                Id = t.Id, TraineeCode = t.TraineeCode, FullName = t.FullName, Gender = t.Gender, DateOfBirth = t.DateOfBirth,
                Mobile = t.Mobile, Email = t.Email, Address = t.Address,
                EmergencyContactName = t.EmergencyContactName, EmergencyContactPhone = t.EmergencyContactPhone, EmergencyContactRelation = t.EmergencyContactRelation,
                TrainingCategoryId = t.TrainingCategoryId, TrainingCategoryName = t.TrainingCategory?.Name,
                TrainingTypeId = t.TrainingTypeId, TrainingTypeName = t.TrainingType?.Name, LegalClassification = t.LegalClassification,
                BranchId = t.BranchId, BranchName = t.Branch?.Name,
                DepartmentId = t.DepartmentId, DepartmentName = t.Department?.Name,
                DesignationId = t.DesignationId, DesignationName = t.Designation?.Name,
                ReportingManagerId = t.ReportingManagerId,
                ReportingManagerName = t.ReportingManager == null ? null : (t.ReportingManager.EmployeeCode + " - " + t.ReportingManager.FirstName + " " + (t.ReportingManager.LastName ?? "")).Trim(),
                AssignedTrainerId = t.AssignedTrainerId, AssignedTrainerName = t.AssignedTrainer?.Name,
                JoiningDate = t.JoiningDate, TrainingStartDate = t.TrainingStartDate, ExpectedEndDate = t.ExpectedEndDate,
                ActualEndDate = t.ActualEndDate, DurationDays = t.DurationDays, Status = t.Status, Remarks = t.Remarks,
                CreatedOn = t.CreatedOn, ModifiedOn = t.ModifiedOn,
                Education = t.Education.OrderBy(e => e.CreatedOn).Select(e => new TraineeEducationDto
                {
                    Id = e.Id, Qualification = e.Qualification, Institute = e.Institute, UniversityBoard = e.UniversityBoard,
                    PassingYear = e.PassingYear, Percentage = e.Percentage, Specialization = e.Specialization
                }).ToList(),
                Documents = t.Documents.OrderByDescending(d => d.CreatedOn).Select(d => new TraineeDocumentDto
                {
                    Id = d.Id, TraineeId = d.TraineeId, DocumentType = d.DocumentType, FileName = d.FileName, Extension = d.Extension,
                    FileSize = d.FileSize, Remarks = d.Remarks, UploadedOn = d.CreatedOn,
                    UploadedBy = names.TryGetValue(d.CreatedBy ?? "", out var n) ? n : null   // StoredPath is never returned
                }).ToList()
            };
        }

        // ------------------------------------------------------------------ save

        public async Task<TrainingActionResult> SaveAsync(ClaimsPrincipal user, TraineeDto dto, CancellationToken ct = default)
        {
            if (dto == null) throw Err("Nothing to save.");
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            bool isNew = string.IsNullOrEmpty(dto.Id);

            // ---- normalise + validate
            var name = Regex.Replace((dto.FullName ?? "").Trim(), @"\s+", " ");
            if (name.Length == 0) throw Err("Full name is required.");
            if (name.Length > 150) throw Err("Full name can be at most 150 characters.");
            var gender = TrainingOptions.Genders.FirstOrDefault(g => g.Equals(dto.Gender?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (gender == null) throw Err("Select the gender.");
            if (dto.DateOfBirth.HasValue && dto.DateOfBirth.Value.Date > DateTime.Today) throw Err("Date of birth cannot be in the future.");
            var mobile = Clean(dto.Mobile, 20);
            if (mobile == null) throw Err("Mobile number is required.");
            if (!MobileRx.IsMatch(mobile)) throw Err("Enter a valid mobile number (8-15 digits).");
            var email = Clean(dto.Email, 150);
            if (email != null && !EmailRx.IsMatch(email)) throw Err("Enter a valid email address.");
            var ecPhone = Clean(dto.EmergencyContactPhone, 20);
            if (ecPhone != null && !MobileRx.IsMatch(ecPhone)) throw Err("Enter a valid emergency contact number.");
            if (string.IsNullOrEmpty(dto.TrainingCategoryId)) throw Err("Select the trainee category.");
            if (string.IsNullOrEmpty(dto.BranchId)) throw Err("Select the branch.");
            if (!dto.JoiningDate.HasValue) throw Err("Joining date is required.");
            var legal = TrainingOptions.LegalClassifications.FirstOrDefault(l => l == dto.LegalClassification) ?? "NotClassified";

            var join = dto.JoiningDate.Value.Date;
            var start = dto.TrainingStartDate?.Date;
            var end = dto.ExpectedEndDate?.Date;
            var actual = dto.ActualEndDate?.Date;
            if (start.HasValue && start.Value < join) throw Err("Training start date cannot be before the joining date.");
            if (end.HasValue && !start.HasValue) throw Err("Enter the training start date along with the expected end date.");
            if (start.HasValue && end.HasValue && end.Value < start.Value) throw Err("Expected end date cannot be before the training start date.");
            if (actual.HasValue && actual.Value < (start ?? join)) throw Err("Actual end date cannot be before the start date.");
            int? duration = start.HasValue && end.HasValue ? (int)(end.Value - start.Value).TotalDays + 1 : null;

            // ---- references (tenant + branch scope)
            if (!scope.CanSeeBranch(dto.BranchId)) throw Err("You do not have access to the selected branch.");
            if (!await _db.Branches.AnyAsync(b => b.Id == dto.BranchId && b.TenantId == tenant, ct)) throw Err("Selected branch was not found.");
            if (!await _db.TrainingCategories.AnyAsync(c => c.Id == dto.TrainingCategoryId && c.TenantId == tenant, ct)) throw Err("Selected trainee category was not found.");
            if (!string.IsNullOrEmpty(dto.TrainingTypeId) && !await _db.TrainingTypes.AnyAsync(c => c.Id == dto.TrainingTypeId && c.TenantId == tenant, ct)) throw Err("Selected training type was not found.");
            if (!string.IsNullOrEmpty(dto.DepartmentId) && !await _db.Departments.AnyAsync(c => c.Id == dto.DepartmentId && c.TenantId == tenant, ct)) throw Err("Selected department was not found.");
            if (!string.IsNullOrEmpty(dto.DesignationId) && !await _db.Designations.AnyAsync(c => c.Id == dto.DesignationId && c.TenantId == tenant, ct)) throw Err("Selected designation was not found.");
            if (!string.IsNullOrEmpty(dto.ReportingManagerId) && !await _db.Employees.AnyAsync(c => c.Id == dto.ReportingManagerId && c.TenantId == tenant, ct)) throw Err("Selected reporting manager was not found.");
            if (!string.IsNullOrEmpty(dto.AssignedTrainerId) && !await _db.TrainingTrainers.AnyAsync(c => c.Id == dto.AssignedTrainerId && c.TenantId == tenant && c.IsActive, ct)) throw Err("Selected trainer was not found or is inactive.");

            // ---- education rows
            var edu = new List<TraineeEducationDto>();
            foreach (var e in dto.Education ?? new())
            {
                if (e == null) continue;
                var q = Clean(e.Qualification, 100);
                bool blank = q == null && string.IsNullOrWhiteSpace(e.Institute) && string.IsNullOrWhiteSpace(e.UniversityBoard) && !e.PassingYear.HasValue && !e.Percentage.HasValue && string.IsNullOrWhiteSpace(e.Specialization);
                if (blank) continue;
                if (q == null) throw Err("Qualification is required for every education row.");
                if (e.PassingYear.HasValue && (e.PassingYear < 1950 || e.PassingYear > DateTime.Today.Year + 1)) throw Err($"Passing year for '{q}' is not valid.");
                if (e.Percentage.HasValue && (e.Percentage < 0 || e.Percentage > 100)) throw Err($"Percentage for '{q}' must be between 0 and 100.");
                edu.Add(new TraineeEducationDto
                {
                    Id = e.Id, Qualification = q, Institute = Clean(e.Institute, 200), UniversityBoard = Clean(e.UniversityBoard, 200),
                    PassingYear = e.PassingYear, Percentage = e.Percentage, Specialization = Clean(e.Specialization, 150)
                });
            }

            // ---- duplicate guard (same person registered twice)
            var digits = new string(mobile.Where(char.IsDigit).ToArray());
            var possible = await _db.Trainees.AsNoTracking()
                .Where(x => x.TenantId == tenant && x.Id != dto.Id && x.FullName == name && x.Mobile != null).Select(x => new { x.TraineeCode, x.Mobile, x.DateOfBirth }).ToListAsync(ct);
            var dup = possible.FirstOrDefault(p => new string((p.Mobile ?? "").Where(char.IsDigit).ToArray()) == digits
                                                  && (!dto.DateOfBirth.HasValue || !p.DateOfBirth.HasValue || p.DateOfBirth.Value.Date == dto.DateOfBirth.Value.Date));
            if (dup != null) throw Err($"A trainee with the same name and mobile number is already registered ({dup.TraineeCode}).");

            Trainee t;
            var changes = new List<string>();
            if (isNew)
            {
                var code = await _sequence.GetNextERPIdAsync("TRN", tenant);
                if (string.IsNullOrWhiteSpace(code) || !code.StartsWith("TRN-", StringComparison.Ordinal))
                    throw Err("Could not generate the Trainee ID. Please make sure a Financial Year is configured for the current period.");
                t = new Trainee
                { Id = new Trainee().GetNewId(),
                    TenantId = tenant, CompanyId = user.FindFirst("CompanyId")?.Value, TraineeCode = code,
                    Status = TraineeStatus.Registered, CreatedBy = by, CreatedOn = DateTime.UtcNow
                };
                t.Id = t.GetNewId();
                _db.Trainees.Add(t);
            }
            else
            {
                t = await Scoped(tenant, scope).Include(x => x.Education).FirstOrDefaultAsync(x => x.Id == dto.Id, ct)
                    ?? throw Err("Trainee not found.");
                if (t.Status == TraineeStatus.Converted) throw Err("A trainee who has been converted to an employee can no longer be edited here.");
                t.ModifiedBy = by; t.ModifiedOn = DateTime.UtcNow;
            }

            void SetId(string label, string? oldV, string? newV, Action apply)
            {
                if (!isNew && !string.Equals(oldV ?? "", newV ?? "", StringComparison.Ordinal)) changes.Add($"{label} changed");
                apply();
            }
            void Set<TV>(string label, TV oldV, TV newV, Action apply)
            {
                if (!isNew && !Equals(oldV, newV)) changes.Add($"{label}: {oldV?.ToString() ?? "-"} -> {newV?.ToString() ?? "-"}");
                apply();
            }
            Set("Name", t.FullName, name, () => t.FullName = name);
            Set("Gender", t.Gender, gender, () => t.Gender = gender);
            Set("Date of birth", t.DateOfBirth?.ToString("dd-MMM-yyyy"), dto.DateOfBirth?.ToString("dd-MMM-yyyy"), () => t.DateOfBirth = dto.DateOfBirth?.Date);
            Set("Mobile", t.Mobile, mobile, () => t.Mobile = mobile);
            Set("Email", t.Email, email, () => t.Email = email);
            Set("Address", t.Address, Clean(dto.Address, 500), () => t.Address = Clean(dto.Address, 500));
            SetId("Category", t.TrainingCategoryId, dto.TrainingCategoryId, () => t.TrainingCategoryId = dto.TrainingCategoryId!);
            SetId("Training type", t.TrainingTypeId, NullIfEmpty(dto.TrainingTypeId), () => t.TrainingTypeId = NullIfEmpty(dto.TrainingTypeId));
            Set("Legal classification", t.LegalClassification, legal, () => t.LegalClassification = legal);
            SetId("Branch", t.BranchId, dto.BranchId, () => t.BranchId = dto.BranchId);
            SetId("Department", t.DepartmentId, NullIfEmpty(dto.DepartmentId), () => t.DepartmentId = NullIfEmpty(dto.DepartmentId));
            SetId("Designation", t.DesignationId, NullIfEmpty(dto.DesignationId), () => t.DesignationId = NullIfEmpty(dto.DesignationId));
            SetId("Reporting manager", t.ReportingManagerId, NullIfEmpty(dto.ReportingManagerId), () => t.ReportingManagerId = NullIfEmpty(dto.ReportingManagerId));
            SetId("Trainer", t.AssignedTrainerId, NullIfEmpty(dto.AssignedTrainerId), () => t.AssignedTrainerId = NullIfEmpty(dto.AssignedTrainerId));
            Set("Joining date", t.JoiningDate.ToString("dd-MMM-yyyy"), join.ToString("dd-MMM-yyyy"), () => t.JoiningDate = join);
            Set("Training start", t.TrainingStartDate?.ToString("dd-MMM-yyyy"), start?.ToString("dd-MMM-yyyy"), () => t.TrainingStartDate = start);
            Set("Expected end", t.ExpectedEndDate?.ToString("dd-MMM-yyyy"), end?.ToString("dd-MMM-yyyy"), () => t.ExpectedEndDate = end);
            Set("Actual end", t.ActualEndDate?.ToString("dd-MMM-yyyy"), actual?.ToString("dd-MMM-yyyy"), () => t.ActualEndDate = actual);
            t.EmergencyContactName = Clean(dto.EmergencyContactName, 150);
            t.EmergencyContactPhone = ecPhone;
            t.EmergencyContactRelation = Clean(dto.EmergencyContactRelation, 50);
            t.DurationDays = duration;
            t.Remarks = Clean(dto.Remarks, 1000);

            // education: update matching rows, add new ones, soft delete the removed ones
            var keep = new HashSet<string>(edu.Where(e => !string.IsNullOrEmpty(e.Id)).Select(e => e.Id!));
            foreach (var old in t.Education.Where(e => !e.IsDeleted && !keep.Contains(e.Id)).ToList()) old.IsDeleted = true;
            foreach (var e in edu)
            {
                var row = string.IsNullOrEmpty(e.Id) ? null : t.Education.FirstOrDefault(x => x.Id == e.Id && !x.IsDeleted);
                if (row == null)
                {
                    row = new TraineeEducation { Id = new TraineeEducation().GetNewId(), TenantId = tenant, TraineeId = t.Id, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                    row.Id = row.GetNewId();
                    _db.TraineeEducations.Add(row);
                }
                row.Qualification = e.Qualification!; row.Institute = e.Institute; row.UniversityBoard = e.UniversityBoard;
                row.PassingYear = e.PassingYear; row.Percentage = e.Percentage; row.Specialization = e.Specialization;
            }

            if (isNew)
            {
                _db.TraineeStatusHistories.Add(new TraineeStatusHistory
                { Id = new TraineeStatusHistory().GetNewId(),
                    TenantId = tenant, TraineeId = t.Id, FromStatus = null, ToStatus = t.Status, EffectiveDate = join,
                    Remarks = "Registered", ChangedBy = by, ChangedOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
                });
                Audit(tenant, by, t.Id, "Created", $"Trainee {t.TraineeCode} - {t.FullName} registered");
            }
            else if (changes.Count > 0)
                Audit(tenant, by, t.Id, "Updated", string.Join("; ", changes));
            else
                Audit(tenant, by, t.Id, "Updated", "Profile saved (education / contact details)");

            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = t.Id, Message = isNew ? $"Trainee {t.TraineeCode} registered." : "Trainee updated." };
        }

        private static string? NullIfEmpty(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;

        // ------------------------------------------------------------------ delete

        public async Task DeleteAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var t = await Scoped(tenant, scope).Include(x => x.Education).Include(x => x.Documents).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw Err("Trainee not found.");

            // Dependency checks. Batch membership, attendance, assessments and stipend records are added in later phases
            // and must extend this method; until then only the lifecycle status can make a trainee non-deletable.
            if (t.Status != TraineeStatus.Registered && t.Status != TraineeStatus.Discontinued)
                throw Err($"A trainee with status '{t.Status}' cannot be deleted. Only Registered or Discontinued trainees can be deleted; otherwise change the status.");

            t.IsDeleted = true;
            foreach (var e in t.Education) e.IsDeleted = true;
            foreach (var d in t.Documents) d.IsDeleted = true;
            Audit(tenant, by, t.Id, "Deleted", $"Trainee {t.TraineeCode} - {t.FullName} deleted");
            await _db.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ status

        public async Task ChangeStatusAsync(ClaimsPrincipal user, string id, TraineeStatusChangeRequest r, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var t = await Scoped(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Trainee not found.");
            var to = TraineeStatus.All.FirstOrDefault(s => s == r?.Status);
            if (to == null) throw Err("Select a valid status.");
            if (to == TraineeStatus.Converted) throw Err("Conversion to employee is done from Completion & Certification > Employee Conversion.");
            if (to == t.Status) throw Err($"The trainee is already '{to}'.");
            if (!Transitions.TryGetValue(t.Status, out var allowed) || !allowed.Contains(to))
                throw Err($"A trainee cannot move from '{t.Status}' to '{to}'.");
            var eff = (r!.EffectiveDate ?? DateTime.Today).Date;
            if (eff < t.JoiningDate.Date) throw Err("Effective date cannot be before the joining date.");
            if (eff > DateTime.Today.AddDays(30)) throw Err("Effective date cannot be more than 30 days in the future.");
            var remarks = Clean(r.Remarks, 500);
            if ((to == TraineeStatus.Discontinued || to == TraineeStatus.Failed || to == TraineeStatus.OnHold) && remarks == null)
                throw Err($"Remarks are required when marking a trainee as {to}.");

            var from = t.Status;
            t.Status = to;
            t.ModifiedBy = by; t.ModifiedOn = DateTime.UtcNow;
            if (to == TraineeStatus.InTraining && !t.TrainingStartDate.HasValue) t.TrainingStartDate = eff;
            if (to is TraineeStatus.Completed or TraineeStatus.Failed or TraineeStatus.Discontinued) t.ActualEndDate = eff;
            if (to is TraineeStatus.InTraining or TraineeStatus.Registered or TraineeStatus.Extended) t.ActualEndDate = null;

            _db.TraineeStatusHistories.Add(new TraineeStatusHistory
            { Id = new TraineeStatusHistory().GetNewId(),
                TenantId = tenant, TraineeId = t.Id, FromStatus = from, ToStatus = to, EffectiveDate = eff, Remarks = remarks,
                ChangedBy = by, ChangedOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });
            Audit(tenant, by, t.Id, "Status", $"{from} -> {to}" + (remarks != null ? $" ({remarks})" : ""));
            await _db.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ history

        public async Task<List<TraineeHistoryItem>> GetHistoryAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            if (!await Scoped(tenant, scope).AnyAsync(x => x.Id == id, ct)) throw Err("Trainee not found.");

            var status = await _db.TraineeStatusHistories.AsNoTracking().Where(h => h.TraineeId == id).ToListAsync(ct);
            var audit = await _db.TrainingAuditLogs.AsNoTracking().Where(a => a.TenantId == tenant && a.EntityType == "Trainee" && a.EntityId == id && a.Action != "Status").ToListAsync(ct);

            var uids = status.Select(s => s.ChangedBy).Concat(audit.Select(a => a.ActionBy)).Where(x => x != null).Distinct().ToList();
            var users = await _db.Users.AsNoTracking().Where(u => uids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
            string? Who(string? uid) => uid != null && users.TryGetValue(uid, out var n) ? n : uid;

            var list = status.Select(s => new TraineeHistoryItem
            {
                Kind = "Status", Title = s.FromStatus == null ? $"Registered ({s.ToStatus})" : $"{s.FromStatus} -> {s.ToStatus}",
                Detail = $"Effective {s.EffectiveDate:dd-MMM-yyyy}" + (string.IsNullOrEmpty(s.Remarks) ? "" : " - " + s.Remarks),
                By = Who(s.ChangedBy), On = s.ChangedOn
            }).ToList();
            list.AddRange(audit.Select(a => new TraineeHistoryItem
            {
                Kind = a.Action.StartsWith("Document", StringComparison.Ordinal) ? "Document" : "Profile",
                Title = a.Action, Detail = a.Summary, By = Who(a.ActionBy), On = a.ActionOn
            }));
            return list.OrderByDescending(x => x.On).Take(300).ToList();
        }

        // ------------------------------------------------------------------ documents

        public async Task<TraineeDocumentDto> AddDocumentAsync(ClaimsPrincipal user, string traineeId, TraineeDocumentDto doc, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var t = await Scoped(tenant, scope).FirstOrDefaultAsync(x => x.Id == traineeId, ct) ?? throw Err("Trainee not found.");
            if (doc == null || string.IsNullOrWhiteSpace(doc.StoredPath) || string.IsNullOrWhiteSpace(doc.FileName)) throw Err("Document file is missing.");
            var type = TrainingOptions.DocumentTypes.FirstOrDefault(d => d == doc.DocumentType) ?? "Other";

            var e = new TraineeDocument
            { Id = new TraineeDocument().GetNewId(),
                TenantId = tenant, TraineeId = t.Id, DocumentType = type, FileName = doc.FileName.Length > 250 ? doc.FileName[..250] : doc.FileName,
                StoredPath = doc.StoredPath, Extension = Clean(doc.Extension, 10), FileSize = doc.FileSize, Remarks = Clean(doc.Remarks, 300),
                CreatedBy = by, CreatedOn = DateTime.UtcNow
            };
            e.Id = e.GetNewId();
            _db.TraineeDocuments.Add(e);
            Audit(tenant, by, t.Id, "Document added", $"{type}: {e.FileName}");
            await _db.SaveChangesAsync(ct);
            return new TraineeDocumentDto { Id = e.Id, TraineeId = t.Id, DocumentType = e.DocumentType, FileName = e.FileName, Extension = e.Extension, FileSize = e.FileSize, Remarks = e.Remarks, UploadedOn = e.CreatedOn };
        }

        public async Task<TraineeDocumentDto?> GetDocumentAsync(ClaimsPrincipal user, string traineeId, string documentId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            if (!await Scoped(tenant, scope).AnyAsync(x => x.Id == traineeId, ct)) return null;
            var d = await _db.TraineeDocuments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == documentId && x.TraineeId == traineeId && x.TenantId == tenant, ct);
            return d == null ? null : new TraineeDocumentDto
            {
                Id = d.Id, TraineeId = d.TraineeId, DocumentType = d.DocumentType, FileName = d.FileName, StoredPath = d.StoredPath,
                Extension = d.Extension, FileSize = d.FileSize, Remarks = d.Remarks, UploadedOn = d.CreatedOn
            };
        }

        public async Task DeleteDocumentAsync(ClaimsPrincipal user, string traineeId, string documentId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            if (!await Scoped(tenant, scope).AnyAsync(x => x.Id == traineeId, ct)) throw Err("Trainee not found.");
            var d = await _db.TraineeDocuments.FirstOrDefaultAsync(x => x.Id == documentId && x.TraineeId == traineeId && x.TenantId == tenant, ct)
                ?? throw Err("Document not found.");
            d.IsDeleted = true;
            Audit(tenant, by, traineeId, "Document deleted", $"{d.DocumentType}: {d.FileName}");
            await _db.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ audit

        private void Audit(string tenant, string by, string traineeId, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            { Id = new TrainingAuditLog().GetNewId(),
                TenantId = tenant, EntityType = "Trainee", EntityId = traineeId, Action = action,
                Summary = summary.Length > 1000 ? summary[..1000] : summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });
    }
}
