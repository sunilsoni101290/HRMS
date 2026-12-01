using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Stipend Salary Structure master. Independent of the regular CTC / salary-structure / payroll services.
    /// Rules: Draft/Rejected edited in place; Approved/Inactive are never overwritten (a new version is created);
    /// Pending is locked; every status change is written to StipendApprovalHistories; every query is tenant-scoped.
    /// </summary>
    public class StipendStructureService : IStipendStructureService
    {
        public static readonly string[] Types = { "Internship", "Trainee", "Apprentice", "Other" };
        public static readonly string[] Frequencies = { "Monthly", "Weekly", "BiWeekly", "Daily", "OneTime" };
        private static readonly string[] Roundings = { "None", "Nearest", "Up", "Down" };
        private static readonly string[] Bases = { "CalendarDays", "WorkingDays", "Fixed30" };
        private static readonly string[] Holidays = { "PaidHolidaysAndWeeklyOff", "ExcludeHolidaysAndWeeklyOff" };

        private readonly ApplicationDbContext _db;
        public StipendStructureService(ApplicationDbContext db) { _db = db; }

        // ------------------------------------------------------------------ list
        private IQueryable<StipendSalaryStructure> Base(string tenantId)
            => _db.StipendSalaryStructures.AsNoTracking().Where(x => x.TenantId == tenantId);

        public async Task<StipendListResult> ListAsync(string tenantId, StipendListQuery q)
        {
            var today = DateTime.Today;
            var query = Base(tenantId);
            if (!string.IsNullOrWhiteSpace(q.Code)) { var t = q.Code.Trim(); query = query.Where(x => x.StructureCode.Contains(t)); }
            if (!string.IsNullOrWhiteSpace(q.Name)) { var t = q.Name.Trim(); query = query.Where(x => x.Name.Contains(t)); }
            if (!string.IsNullOrWhiteSpace(q.Type)) query = query.Where(x => x.StipendType == q.Type);
            if (!string.IsNullOrWhiteSpace(q.Frequency)) query = query.Where(x => x.PaymentFrequency == q.Frequency);
            if (q.EffectiveDate.HasValue)
            {
                var d = q.EffectiveDate.Value.Date;
                query = query.Where(x => x.EffectiveFrom <= d && (x.EffectiveTo == null || x.EffectiveTo >= d));
            }
            query = q.Status switch
            {
                "Draft" => query.Where(x => x.Status == StipendStructureStatus.Draft),
                "Pending" => query.Where(x => x.Status == StipendStructureStatus.Pending),
                "Rejected" => query.Where(x => x.Status == StipendStructureStatus.Rejected),
                "Active" => query.Where(x => x.Status == StipendStructureStatus.Approved && x.EffectiveFrom <= today && (x.EffectiveTo == null || x.EffectiveTo >= today)),
                "Upcoming" => query.Where(x => x.Status == StipendStructureStatus.Approved && x.EffectiveFrom > today),
                "Inactive" => query.Where(x => x.Status == StipendStructureStatus.Inactive || (x.Status == StipendStructureStatus.Approved && x.EffectiveTo != null && x.EffectiveTo < today)),
                _ => query
            };

            int size = q.PageSize is < 5 or > 100 ? 20 : q.PageSize;
            int page = q.Page < 1 ? 1 : q.Page;
            int total = await query.CountAsync();
            var rows = await query.OrderBy(x => x.StructureCode).ThenByDescending(x => x.Version)
                .Skip((page - 1) * size).Take(size).ToListAsync();

            var all = Base(tenantId);
            var summary = new StipendSummaryDto
            {
                Total = await all.CountAsync(),
                Active = await all.CountAsync(x => x.Status == StipendStructureStatus.Approved && x.EffectiveFrom <= today && (x.EffectiveTo == null || x.EffectiveTo >= today)),
                Draft = await all.CountAsync(x => x.Status == StipendStructureStatus.Draft || x.Status == StipendStructureStatus.Rejected),
                Pending = await all.CountAsync(x => x.Status == StipendStructureStatus.Pending),
                Upcoming = await all.CountAsync(x => x.Status == StipendStructureStatus.Approved && x.EffectiveFrom > today),
                Inactive = await all.CountAsync(x => x.Status == StipendStructureStatus.Inactive || (x.Status == StipendStructureStatus.Approved && x.EffectiveTo != null && x.EffectiveTo < today))
            };

            var names = await NamesAsync(rows.Select(r => r.CreatedBy));
            return new StipendListResult
            {
                Items = rows.Select(r => ToDto(r, names)).ToList(),
                TotalCount = total, Page = page, PageSize = size, Summary = summary
            };
        }

        // ---------------------------------------------------------------- detail
        public async Task<StipendDetailDto?> GetAsync(string tenantId, string id)
        {
            var e = await Base(tenantId).FirstOrDefaultAsync(x => x.Id == id);
            if (e == null) return null;

            var hist = await _db.StipendApprovalHistories.AsNoTracking()
                .Where(h => h.TenantId == tenantId && h.EntityType == "Structure" && h.EntityId == id)
                .OrderBy(h => h.ActionOn).ToListAsync();
            var versions = await Base(tenantId).Where(x => x.StructureCode == e.StructureCode)
                .OrderByDescending(x => x.Version).ToListAsync();

            var names = await NamesAsync(hist.Select(h => h.ActionBy).Concat(new[] { e.CreatedBy, e.SubmittedBy, e.ApprovedBy, e.RejectedBy }));
            return new StipendDetailDto
            {
                Structure = ToDto(e, names),
                Versions = versions.Select(v => ToDto(v, names)).ToList(),
                History = hist.Select(h => new StipendHistoryDto
                {
                    Action = h.Action, Version = h.Version,
                    PreviousStatus = h.PreviousStatus.HasValue ? StatusText(h.PreviousStatus.Value) : null,
                    NewStatus = StatusText(h.NewStatus), Remarks = h.Remarks,
                    ActionBy = Nm(names, h.ActionBy), ActionOn = h.ActionOn
                }).ToList(),
                Preview = BuildPreview(e)
            };
        }

        // ------------------------------------------------------------ validation
        public async Task<StipendValidationResult> ValidateAsync(string tenantId, StipendStructureDto d)
        {
            var r = new StipendValidationResult();
            Check(d, r);
            // overlap information (a new version supersedes the previous one on approval, so this is a warning)
            if (!string.IsNullOrWhiteSpace(d.StructureCode))
            {
                var clash = await Base(tenantId).AnyAsync(x => x.StructureCode == d.StructureCode && x.Id != d.Id
                    && x.Status == StipendStructureStatus.Approved && x.EffectiveFrom == d.EffectiveFrom.Date);
                if (clash) r.Warnings.Add("An approved version of this structure already starts on the same date; approving this one will retire it.");
            }
            if (d.CalculationMethod == StipendCalcMethod.Custom)
                r.Warnings.Add("Custom calculation uses the Monthly Stipend as its base; any further rule must be agreed with payroll before processing is enabled.");
            return r;
        }

        private static void Check(StipendStructureDto d, StipendValidationResult r)
        {
            var e = r.Errors; var w = r.Warnings;
            if (string.IsNullOrWhiteSpace(d.Name)) e.Add("Structure name is required.");
            else if (d.Name.Trim().Length > 150) e.Add("Structure name cannot exceed 150 characters.");
            if (!Types.Contains(d.StipendType)) e.Add("Stipend category is invalid.");
            if (d.EffectiveFrom.Year < 2000 || d.EffectiveFrom.Year > 2100) e.Add("Effective From date is invalid.");
            if (d.EffectiveTo.HasValue && d.EffectiveTo.Value.Date < d.EffectiveFrom.Date) e.Add("Effective To cannot be before Effective From.");
            if (!Frequencies.Contains(d.PaymentFrequency)) e.Add("Payment frequency is invalid.");
            if (!Frequencies.Contains(d.PaymentCycle)) e.Add("Payment cycle is invalid.");
            if (d.CalculationMethod is < 1 or > 4) e.Add("Calculation method is invalid.");

            if (d.MonthlyAmount < 0 || d.DailyRate < 0 || d.HourlyRate < 0 || (d.MinAmount ?? 0) < 0 || (d.MaxAmount ?? 0) < 0)
                e.Add("Stipend amounts cannot be negative.");
            if (d.CalculationMethod is StipendCalcMethod.FixedMonthly or StipendCalcMethod.Custom && d.MonthlyAmount <= 0) e.Add("Monthly stipend amount must be greater than zero.");
            if (d.CalculationMethod == StipendCalcMethod.DailyRate && d.DailyRate <= 0) e.Add("Daily stipend rate must be greater than zero.");
            if (d.CalculationMethod == StipendCalcMethod.HourlyRate && d.HourlyRate <= 0) e.Add("Hourly stipend rate must be greater than zero.");
            if (d.MinAmount.HasValue && d.MaxAmount.HasValue && d.MinAmount > d.MaxAmount) e.Add("Minimum amount cannot exceed the maximum amount.");
            var configured = d.CalculationMethod == StipendCalcMethod.DailyRate ? d.DailyRate : d.CalculationMethod == StipendCalcMethod.HourlyRate ? d.HourlyRate : d.MonthlyAmount;
            if (d.MaxAmount.HasValue && d.MaxAmount > 0 && configured > d.MaxAmount) e.Add("The configured stipend exceeds the maximum amount.");
            if (d.MinAmount.HasValue && configured > 0 && configured < d.MinAmount) e.Add("The configured stipend is below the minimum amount.");

            if (!Roundings.Contains(d.RoundingRule)) e.Add("Rounding rule is invalid.");
            if (d.RoundingPrecision is not (1 or 5 or 10 or 50 or 100)) e.Add("Rounding precision must be 1, 5, 10, 50 or 100.");
            if (d.PaymentDay is < 0 or > 31) e.Add("Payment day must be between 1 and 31 (0 = month end).");
            if (!Bases.Contains(d.ProrationBasis)) e.Add("Proration basis is invalid.");
            if (!Holidays.Contains(d.HolidayTreatment)) e.Add("Holiday / weekly-off treatment is invalid.");
            if ((d.JoiningDateProration || d.ExitDateProration) && !d.ProrationApplicable) e.Add("Joining / exit date proration requires 'Proration Applicable'.");
            if (d.UnpaidAbsenceDeduction && !d.AttendanceBased) e.Add("Unpaid absence deduction requires 'Attendance-Based Calculation'.");
            if (d.CalculationMethod != StipendCalcMethod.FixedMonthly && d.ProrationApplicable)
                w.Add("Proration normally applies to a fixed monthly stipend only; daily / hourly rates are paid on approved days / hours.");

            if (d.ApprovalRequired)
            {
                if (string.IsNullOrWhiteSpace(d.ApprovalAuthority)) e.Add("Approval authority is required when approval is required.");
                if (d.ApprovalLevel is < 1 or > 3) e.Add("Approval level must be 1 to 3.");
            }
            if (d.PtApplicable || d.TdsApplicable)
                w.Add("Professional Tax / TDS are enabled: confirm the statutory treatment for this stipend category with payroll / legal. PF, ESI and gratuity are never applied automatically.");
        }

        // ------------------------------------------------------------------ save
        public async Task<StipendSaveResult> SaveAsync(string tenantId, string? userId, StipendStructureDto d)
        {
            // A draft may be saved with business-rule gaps, but never with structurally invalid or negative values.
            if (string.IsNullOrWhiteSpace(d.Name)) throw new InvalidOperationException("Structure name is required.");
            if (d.EffectiveFrom.Year < 2000 || d.EffectiveFrom.Year > 2100) throw new InvalidOperationException("Effective From date is invalid.");
            if (d.EffectiveTo.HasValue && d.EffectiveTo.Value.Date < d.EffectiveFrom.Date) throw new InvalidOperationException("Effective To cannot be before Effective From.");
            if (d.MonthlyAmount < 0 || d.DailyRate < 0 || d.HourlyRate < 0 || (d.MinAmount ?? 0) < 0 || (d.MaxAmount ?? 0) < 0)
                throw new InvalidOperationException("Stipend amounts cannot be negative.");
            if (!Types.Contains(d.StipendType)) throw new InvalidOperationException("Stipend category is invalid.");

            StipendSalaryStructure e; bool revision = false; string msg;
            if (string.IsNullOrEmpty(d.Id))
            {
                e = new StipendSalaryStructure
                {
                    Id = IDManager.GetNewId(new StipendSalaryStructure()), TenantId = tenantId,
                    StructureCode = await NextCodeAsync(tenantId), Version = 1, Status = StipendStructureStatus.Draft,
                    CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
                };
                Copy(e, d);
                _db.StipendSalaryStructures.Add(e);
                AddHistory(e, "Created", null, userId, null);
                msg = "Stipend structure saved as draft.";
            }
            else
            {
                var src = await _db.StipendSalaryStructures.FirstOrDefaultAsync(x => x.Id == d.Id && x.TenantId == tenantId)
                    ?? throw new InvalidOperationException("Stipend structure not found.");
                if (src.Status == StipendStructureStatus.Pending)
                    throw new InvalidOperationException("This structure is awaiting approval and cannot be modified. Ask the approver to reject it first.");

                if (src.Status is StipendStructureStatus.Draft or StipendStructureStatus.Rejected)
                {
                    e = src; int prev = e.Status;
                    Copy(e, d);
                    e.Status = StipendStructureStatus.Draft; e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
                    AddHistory(e, "Updated", prev, userId, null);
                    msg = "Stipend structure updated.";
                }
                else
                {
                    // Approved / Inactive: never overwritten - create the next version as a draft.
                    var maxVer = await _db.StipendSalaryStructures.IgnoreQueryFilters()
                        .Where(x => x.TenantId == tenantId && x.StructureCode == src.StructureCode).MaxAsync(x => x.Version);
                    e = new StipendSalaryStructure
                    {
                        Id = IDManager.GetNewId(new StipendSalaryStructure()), TenantId = tenantId,
                        StructureCode = src.StructureCode, Version = maxVer + 1, RevisionOfId = src.Id,
                        Status = StipendStructureStatus.Draft, CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
                    };
                    Copy(e, d);
                    _db.StipendSalaryStructures.Add(e);
                    AddHistory(e, "Revision", null, userId, $"Revision of v{src.Version}");
                    revision = true;
                    msg = $"An approved structure cannot be edited directly. Version {e.Version} was created as a draft.";
                }
            }
            await _db.SaveChangesAsync();
            return new StipendSaveResult { Id = e.Id, StructureCode = e.StructureCode, Version = e.Version, IsRevision = revision, Message = msg };
        }

        private static void Copy(StipendSalaryStructure e, StipendStructureDto d)
        {
            e.CompanyId = string.IsNullOrWhiteSpace(d.CompanyId) ? e.CompanyId : d.CompanyId;
            e.Name = d.Name!.Trim();
            e.Description = string.IsNullOrWhiteSpace(d.Description) ? null : d.Description.Trim();
            e.StipendType = d.StipendType;
            e.EffectiveFrom = d.EffectiveFrom.Date; e.EffectiveTo = d.EffectiveTo?.Date;
            e.CalculationMethod = d.CalculationMethod; e.MonthlyAmount = d.MonthlyAmount; e.DailyRate = d.DailyRate; e.HourlyRate = d.HourlyRate;
            e.PaymentFrequency = d.PaymentFrequency; e.Currency = string.IsNullOrWhiteSpace(d.Currency) ? "INR" : d.Currency.Trim().ToUpperInvariant();
            e.MinAmount = d.MinAmount; e.MaxAmount = d.MaxAmount; e.RoundingRule = d.RoundingRule; e.RoundingPrecision = d.RoundingPrecision;
            e.PaymentCycle = d.PaymentCycle; e.PaymentDay = d.PaymentDay;
            e.ProrationApplicable = d.ProrationApplicable; e.ProrationBasis = d.ProrationBasis;
            e.AttendanceBased = d.AttendanceBased; e.UnpaidAbsenceDeduction = d.UnpaidAbsenceDeduction;
            e.JoiningDateProration = d.JoiningDateProration; e.ExitDateProration = d.ExitDateProration; e.HolidayTreatment = d.HolidayTreatment;
            e.PtApplicable = d.PtApplicable; e.TdsApplicable = d.TdsApplicable; e.OtherDeductionsApplicable = d.OtherDeductionsApplicable;
            e.RecoveryApplicable = d.RecoveryApplicable; e.AdvanceAdjustmentApplicable = d.AdvanceAdjustmentApplicable;
            e.ApprovalRequired = d.ApprovalRequired; e.ApprovalAuthority = string.IsNullOrWhiteSpace(d.ApprovalAuthority) ? null : d.ApprovalAuthority.Trim();
            e.ApprovalLevel = d.ApprovalLevel;
        }

        // -------------------------------------------------------------- workflow
        private async Task<StipendSalaryStructure> LoadAsync(string tenantId, string id)
            => await _db.StipendSalaryStructures.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
               ?? throw new InvalidOperationException("Stipend structure not found.");

        public async Task SubmitAsync(string tenantId, string id, string? userId)
        {
            var e = await LoadAsync(tenantId, id);
            if (e.Status is not (StipendStructureStatus.Draft or StipendStructureStatus.Rejected))
                throw new InvalidOperationException("Only a draft or rejected structure can be submitted.");
            var v = await ValidateAsync(tenantId, ToDto(e, new()));
            if (!v.IsValid) throw new InvalidOperationException("Cannot submit: " + string.Join(" ", v.Errors));

            int prev = e.Status;
            e.SubmittedBy = userId; e.SubmittedOn = DateTime.UtcNow; e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            e.RejectedBy = null; e.RejectedOn = null;
            if (e.ApprovalRequired)
            {
                e.Status = StipendStructureStatus.Pending;
                AddHistory(e, "Submitted", prev, userId, null);
                await _db.SaveChangesAsync();
            }
            else
            {
                AddHistory(e, "Submitted", prev, userId, "Approval not required");
                await ApproveCoreAsync(e, userId ?? "System", "Auto-approved (approval not required)");
            }
        }

        public async Task ApproveAsync(string tenantId, string id, string userId, string? remarks)
        {
            var e = await LoadAsync(tenantId, id);
            if (e.Status != StipendStructureStatus.Pending) throw new InvalidOperationException("Only a structure pending approval can be approved.");
            await ApproveCoreAsync(e, userId, remarks);
        }

        private async Task ApproveCoreAsync(StipendSalaryStructure e, string userId, string? remarks)
        {
            var v = await ValidateAsync(e.TenantId!, ToDto(e, new()));
            if (!v.IsValid) throw new InvalidOperationException("Cannot approve: " + string.Join(" ", v.Errors));

            var others = await _db.StipendSalaryStructures
                .Where(x => x.TenantId == e.TenantId && x.StructureCode == e.StructureCode && x.Id != e.Id && x.Status == StipendStructureStatus.Approved)
                .ToListAsync();
            if (others.Any(o => o.EffectiveFrom > e.EffectiveFrom))
                throw new InvalidOperationException("A later version of this structure is already approved. Choose an Effective From date after it.");
            foreach (var o in others)
            {
                int prevO = o.Status;
                if (o.EffectiveFrom == e.EffectiveFrom) { o.Status = StipendStructureStatus.Inactive; o.EffectiveTo = o.EffectiveFrom; }
                else if (o.EffectiveTo == null || o.EffectiveTo >= e.EffectiveFrom) o.EffectiveTo = e.EffectiveFrom.AddDays(-1);
                o.ModifiedBy = userId; o.ModifiedOn = DateTime.UtcNow;
                AddHistory(o, "Superseded", prevO, userId, $"Replaced by v{e.Version} from {e.EffectiveFrom:dd-MMM-yyyy}");
            }

            int prev = e.Status;
            e.Status = StipendStructureStatus.Approved; e.ApprovedBy = userId; e.ApprovedOn = DateTime.UtcNow;
            e.ApprovalRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddHistory(e, "Approved", prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        public async Task RejectAsync(string tenantId, string id, string? userId, string? remarks)
        {
            var e = await LoadAsync(tenantId, id);
            if (e.Status != StipendStructureStatus.Pending) throw new InvalidOperationException("Only a structure pending approval can be rejected.");
            if (string.IsNullOrWhiteSpace(remarks)) throw new InvalidOperationException("Remarks are required to reject a structure.");
            int prev = e.Status;
            e.Status = StipendStructureStatus.Rejected; e.RejectedBy = userId; e.RejectedOn = DateTime.UtcNow;
            e.ApprovalRemarks = remarks.Trim(); e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddHistory(e, "Rejected", prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        public async Task DeactivateAsync(string tenantId, string id, string? userId, string? remarks)
        {
            var e = await LoadAsync(tenantId, id);
            if (e.Status != StipendStructureStatus.Approved) throw new InvalidOperationException("Only an approved structure can be deactivated.");
            bool inFlight = await _db.StipendProcessingDetails.AnyAsync(d => d.TenantId == tenantId && d.Counted && d.StructureCode == e.StructureCode && d.StructureVersion == e.Version
                && (d.Processing!.Status == StipendProcessingStatus.Draft || d.Processing.Status == StipendProcessingStatus.Pending || d.Processing.Status == StipendProcessingStatus.Approved));
            if (inFlight) throw new InvalidOperationException("This structure is used by a stipend run that is still in progress. Finish or cancel that run first.");
            int prev = e.Status;
            e.Status = StipendStructureStatus.Inactive;
            if (e.EffectiveTo == null || e.EffectiveTo > DateTime.Today) e.EffectiveTo = DateTime.Today;
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddHistory(e, "Deactivated", prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        public async Task ActivateAsync(string tenantId, string id, string? userId, string? remarks)
        {
            var e = await LoadAsync(tenantId, id);
            if (e.Status != StipendStructureStatus.Inactive) throw new InvalidOperationException("Only an inactive structure can be activated.");
            var clash = await _db.StipendSalaryStructures.AnyAsync(x => x.TenantId == tenantId && x.StructureCode == e.StructureCode
                && x.Id != e.Id && x.Status == StipendStructureStatus.Approved && (x.EffectiveTo == null || x.EffectiveTo >= e.EffectiveFrom));
            if (clash) throw new InvalidOperationException("Another approved version of this structure is in effect. Create a new version instead.");
            int prev = e.Status;
            e.Status = StipendStructureStatus.Approved; e.EffectiveTo = null;
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddHistory(e, "Activated", prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        public async Task<StipendSaveResult> DuplicateAsync(string tenantId, string id, string? userId)
        {
            var src = await LoadAsync(tenantId, id);
            var dto = ToDto(src, new());
            var copy = new StipendSalaryStructure
            {
                Id = IDManager.GetNewId(new StipendSalaryStructure()), TenantId = tenantId,
                StructureCode = await NextCodeAsync(tenantId), Version = 1, Status = StipendStructureStatus.Draft,
                CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            };
            Copy(copy, dto);
            copy.CompanyId = src.CompanyId;
            copy.Name = (src.Name.Length > 135 ? src.Name[..135] : src.Name) + " (Copy)";
            copy.EffectiveTo = null;
            _db.StipendSalaryStructures.Add(copy);
            AddHistory(copy, "Created", null, userId, $"Duplicated from {src.StructureCode} v{src.Version}");
            await _db.SaveChangesAsync();
            return new StipendSaveResult { Id = copy.Id, StructureCode = copy.StructureCode, Version = 1, Message = $"Duplicated as {copy.StructureCode} (draft)." };
        }

        public async Task DeleteDraftAsync(string tenantId, string id, string? userId)
        {
            var e = await LoadAsync(tenantId, id);
            if (e.Status is not (StipendStructureStatus.Draft or StipendStructureStatus.Rejected))
                throw new InvalidOperationException("Only a draft or rejected structure can be deleted.");
            int prev = e.Status;
            e.IsDeleted = true; e.DeletedOn = DateTime.UtcNow; e.DeletedBy = userId;   // soft delete (project convention)
            AddHistory(e, "Deleted", prev, userId, null);
            await _db.SaveChangesAsync();
        }

        // --------------------------------------------------------------- helpers
        private void AddHistory(StipendSalaryStructure e, string action, int? prev, string? userId, string? remarks)
            => _db.StipendApprovalHistories.Add(new StipendApprovalHistory
            {
                Id = IDManager.GetNewId(new StipendApprovalHistory()), TenantId = e.TenantId,
                EntityType = "Structure", EntityId = e.Id, Version = e.Version, Action = action,
                PreviousStatus = prev, NewStatus = e.Status, Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim(),
                ActionBy = userId, ActionOn = DateTime.UtcNow, CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            });

        private async Task<string> NextCodeAsync(string tenantId)
        {
            var codes = await _db.StipendSalaryStructures.IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId).Select(x => x.StructureCode).Distinct().ToListAsync();
            int n = codes.Count + 1; string code;
            do { code = $"STP-{n:000}"; n++; } while (codes.Contains(code));
            return code;
        }

        public static string StatusText(int s) => s switch
        {
            StipendStructureStatus.Draft => "Draft", StipendStructureStatus.Pending => "Pending Approval",
            StipendStructureStatus.Approved => "Approved", StipendStructureStatus.Rejected => "Rejected",
            StipendStructureStatus.Inactive => "Inactive", _ => "Unknown"
        };

        public static string MethodText(int m) => m switch
        {
            StipendCalcMethod.FixedMonthly => "Fixed Monthly Amount", StipendCalcMethod.DailyRate => "Daily Rate",
            StipendCalcMethod.HourlyRate => "Hourly Rate", StipendCalcMethod.Custom => "Custom Configured", _ => ""
        };

        private static string Money(decimal v) => v.ToString("#,##0.00", new System.Globalization.CultureInfo("en-IN"));

        private static StipendStructureDto ToDto(StipendSalaryStructure e, Dictionary<string, string> names)
        {
            var today = DateTime.Today;
            string display = e.Status switch
            {
                StipendStructureStatus.Draft => "Draft", StipendStructureStatus.Pending => "Pending",
                StipendStructureStatus.Rejected => "Rejected", StipendStructureStatus.Inactive => "Inactive",
                _ => e.EffectiveFrom > today ? "Upcoming" : (e.EffectiveTo.HasValue && e.EffectiveTo.Value < today ? "Expired" : "Active")
            };
            string rate = e.CalculationMethod == StipendCalcMethod.DailyRate ? "₹ " + Money(e.DailyRate) + " / day"
                        : e.CalculationMethod == StipendCalcMethod.HourlyRate ? "₹ " + Money(e.HourlyRate) + " / hr"
                        : "₹ " + Money(e.MonthlyAmount);
            return new StipendStructureDto
            {
                Id = e.Id, TenantId = e.TenantId, CompanyId = e.CompanyId, StructureCode = e.StructureCode, Version = e.Version,
                Name = e.Name, Description = e.Description, StipendType = e.StipendType, RevisionOfId = e.RevisionOfId,
                Status = e.Status, EffectiveFrom = e.EffectiveFrom, EffectiveTo = e.EffectiveTo,
                CalculationMethod = e.CalculationMethod, MonthlyAmount = e.MonthlyAmount, DailyRate = e.DailyRate, HourlyRate = e.HourlyRate,
                PaymentFrequency = e.PaymentFrequency, Currency = e.Currency, MinAmount = e.MinAmount, MaxAmount = e.MaxAmount,
                RoundingRule = e.RoundingRule, RoundingPrecision = e.RoundingPrecision, PaymentCycle = e.PaymentCycle, PaymentDay = e.PaymentDay,
                ProrationApplicable = e.ProrationApplicable, ProrationBasis = e.ProrationBasis, AttendanceBased = e.AttendanceBased,
                UnpaidAbsenceDeduction = e.UnpaidAbsenceDeduction, JoiningDateProration = e.JoiningDateProration,
                ExitDateProration = e.ExitDateProration, HolidayTreatment = e.HolidayTreatment,
                PtApplicable = e.PtApplicable, TdsApplicable = e.TdsApplicable, OtherDeductionsApplicable = e.OtherDeductionsApplicable,
                RecoveryApplicable = e.RecoveryApplicable, AdvanceAdjustmentApplicable = e.AdvanceAdjustmentApplicable,
                ApprovalRequired = e.ApprovalRequired, ApprovalAuthority = e.ApprovalAuthority, ApprovalLevel = e.ApprovalLevel,
                StatusText = StatusText(e.Status), DisplayStatus = display, MethodText = MethodText(e.CalculationMethod), RateText = rate,
                CreatedByName = Nm(names, e.CreatedBy), CreatedOn = e.CreatedOn,
                SubmittedBy = Nm(names, e.SubmittedBy), SubmittedOn = e.SubmittedOn, ApprovedBy = Nm(names, e.ApprovedBy), ApprovedOn = e.ApprovedOn,
                RejectedBy = Nm(names, e.RejectedBy), RejectedOn = e.RejectedOn, ApprovalRemarks = e.ApprovalRemarks,
                IsLocked = e.Status is StipendStructureStatus.Pending or StipendStructureStatus.Approved or StipendStructureStatus.Inactive
            };
        }

        public static decimal Round(decimal v, string rule, int precision)
        {
            if (rule == "None" || precision <= 0) return Math.Round(v, 2);
            decimal p = precision;
            return rule switch
            {
                "Up" => Math.Ceiling(v / p) * p,
                "Down" => Math.Floor(v / p) * p,
                _ => Math.Round(v / p, MidpointRounding.AwayFromZero) * p
            };
        }

        /// <summary>Illustrative amounts for the structure's own rules (no employee data, no deductions).</summary>
        public static StipendPreviewDto BuildPreview(StipendSalaryStructure e)
        {
            var p = new StipendPreviewDto();
            decimal Clamp(decimal v)
            {
                if (e.MaxAmount.HasValue && e.MaxAmount > 0 && v > e.MaxAmount) v = e.MaxAmount.Value;
                if (e.MinAmount.HasValue && v < e.MinAmount && v > 0) v = e.MinAmount.Value;
                return v;
            }
            if (e.CalculationMethod == StipendCalcMethod.DailyRate)
            {
                p.Basis = "26 payable days x daily rate";
                p.GrossFullMonth = Round(Clamp(26 * e.DailyRate), e.RoundingRule, e.RoundingPrecision);
                p.ProratedExample = Round(Clamp(13 * e.DailyRate), e.RoundingRule, e.RoundingPrecision);
                p.ProratedNote = "13 approved days";
            }
            else if (e.CalculationMethod == StipendCalcMethod.HourlyRate)
            {
                p.Basis = "208 payable hours (26 days x 8 h) x hourly rate";
                p.GrossFullMonth = Round(Clamp(208 * e.HourlyRate), e.RoundingRule, e.RoundingPrecision);
                p.ProratedExample = Round(Clamp(104 * e.HourlyRate), e.RoundingRule, e.RoundingPrecision);
                p.ProratedNote = "104 approved hours";
            }
            else
            {
                p.Basis = "Configured monthly stipend";
                p.GrossFullMonth = Round(Clamp(e.MonthlyAmount), e.RoundingRule, e.RoundingPrecision);
                if (e.ProrationApplicable)
                {
                    int den = e.ProrationBasis == "WorkingDays" ? 26 : 30;
                    int days = den / 2;
                    p.ProratedExample = Round(Clamp(e.MonthlyAmount * days / den), e.RoundingRule, e.RoundingPrecision);
                    p.ProratedNote = $"{days} payable days of {den} ({(e.ProrationBasis == "WorkingDays" ? "working days" : e.ProrationBasis == "Fixed30" ? "fixed 30 days" : "calendar month, illustrated as 30")})";
                }
            }
            return p;
        }

        private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string?> ids)
        {
            var set = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct().ToList();
            var map = new Dictionary<string, string>();
            if (set.Count == 0) return map;
            var users = await _db.Users.Where(u => set.Contains(u.Id))
                .Select(u => new { u.Id, u.Username, First = u.Employee != null ? u.Employee.FirstName : null, Last = u.Employee != null ? u.Employee.LastName : null })
                .ToListAsync();
            foreach (var u in users)
            {
                var full = $"{u.First} {u.Last}".Trim();
                map[u.Id] = string.IsNullOrEmpty(full) ? (u.Username ?? u.Id) : full;
            }
            return map;
        }

        private static string? Nm(Dictionary<string, string> map, string? id)
            => string.IsNullOrEmpty(id) ? null : (map.TryGetValue(id, out var n) ? n : id);
    }
}
