using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Assigns an APPROVED stipend structure to an employee. Independent of regular payroll.
    /// Rules: one live assignment per employee per date range (overlap needs an authorised override with a reason);
    /// only intern / trainee / apprentice employees are eligible (override needed otherwise, also when the employee has a
    /// regular salary structure); amount / structure / start date are never edited in place - Revise creates a new row and
    /// closes the previous one; every change is written to the append-only history. Everything is tenant-scoped.
    /// </summary>
    public class StipendAssignmentService : IStipendAssignmentService
    {
        private static readonly string[] PaymentMethods = { "BankTransfer", "Cash", "Cheque", "UPI" };
        private static readonly EmploymentType[] Eligible = { EmploymentType.Intern, EmploymentType.Trainee, EmploymentType.Apprentice };

        private readonly ApplicationDbContext _db;
        public StipendAssignmentService(ApplicationDbContext db) { _db = db; }

        // ------------------------------------------------------------------ list
        private IQueryable<StipendSalaryAssignment> Base(string tenantId)
            => _db.StipendSalaryAssignments.AsNoTracking().Where(x => x.TenantId == tenantId);

        public async Task<StipendAssignmentListResult> ListAsync(string tenantId, StipendAssignmentQuery q)
        {
            var today = DateTime.Today;
            var query = Base(tenantId);
            if (!string.IsNullOrWhiteSpace(q.EmployeeId)) query = query.Where(x => x.EmployeeId == q.EmployeeId);
            if (!string.IsNullOrWhiteSpace(q.Employee))
            {
                var t = q.Employee.Trim();
                query = query.Where(x => x.Employee!.EmployeeCode.Contains(t) || x.Employee.FirstName.Contains(t)
                    || (x.Employee.LastName != null && x.Employee.LastName.Contains(t)));
            }
            if (!string.IsNullOrWhiteSpace(q.StructureId)) query = query.Where(x => x.StructureId == q.StructureId);
            if (!string.IsNullOrWhiteSpace(q.Type)) query = query.Where(x => x.Structure!.StipendType == q.Type);
            if (q.EffectiveDate.HasValue)
            {
                var d = q.EffectiveDate.Value.Date;
                query = query.Where(x => x.Status == StipendAssignmentStatus.Active && x.EffectiveFrom <= d && (x.EffectiveTo == null || x.EffectiveTo >= d));
            }
            query = q.Status switch
            {
                "Cancelled" => query.Where(x => x.Status == StipendAssignmentStatus.Cancelled),
                "Upcoming" => query.Where(x => x.Status == StipendAssignmentStatus.Active && x.EffectiveFrom > today),
                "Active" => query.Where(x => x.Status == StipendAssignmentStatus.Active && x.EffectiveFrom <= today && (x.EffectiveTo == null || x.EffectiveTo >= today)),
                "Ended" => query.Where(x => x.Status == StipendAssignmentStatus.Active && x.EffectiveTo != null && x.EffectiveTo < today),
                _ => query
            };

            int size = q.PageSize is < 5 or > 100 ? 20 : q.PageSize;
            int page = q.Page < 1 ? 1 : q.Page;
            int total = await query.CountAsync();
            var rows = await query.Include(x => x.Employee).ThenInclude(e => e!.Department)
                .Include(x => x.Employee).ThenInclude(e => e!.Designation)
                .Include(x => x.Employee).ThenInclude(e => e!.Branch)
                .Include(x => x.Structure)
                .OrderBy(x => x.Employee!.EmployeeCode).ThenByDescending(x => x.EffectiveFrom)
                .Skip((page - 1) * size).Take(size).ToListAsync();

            var all = Base(tenantId);
            var summary = new StipendAssignmentSummary
            {
                Total = await all.CountAsync(),
                Active = await all.CountAsync(x => x.Status == StipendAssignmentStatus.Active && x.EffectiveFrom <= today && (x.EffectiveTo == null || x.EffectiveTo >= today)),
                Upcoming = await all.CountAsync(x => x.Status == StipendAssignmentStatus.Active && x.EffectiveFrom > today),
                Ended = await all.CountAsync(x => x.Status == StipendAssignmentStatus.Active && x.EffectiveTo != null && x.EffectiveTo < today),
                Cancelled = await all.CountAsync(x => x.Status == StipendAssignmentStatus.Cancelled)
            };
            var names = await NamesAsync(rows.Select(r => r.CreatedBy));
            return new StipendAssignmentListResult { Items = rows.Select(r => ToDto(r, names)).ToList(), TotalCount = total, Page = page, PageSize = size, Summary = summary };
        }

        // ---------------------------------------------------------------- detail
        public async Task<StipendAssignmentDetailDto?> GetAsync(string tenantId, string id)
        {
            var e = await WithRefs(Base(tenantId)).FirstOrDefaultAsync(x => x.Id == id);
            if (e == null) return null;

            var history = await WithRefs(Base(tenantId)).Where(x => x.EmployeeId == e.EmployeeId)
                .OrderByDescending(x => x.EffectiveFrom).ToListAsync();
            var revs = await _db.StipendSalaryRevisions.AsNoTracking()
                .Where(r => r.TenantId == tenantId && r.EmployeeId == e.EmployeeId).OrderByDescending(r => r.EffectiveFrom).ToListAsync();
            var ids = history.Select(h => h.Id).ToList();
            var events = await _db.StipendApprovalHistories.AsNoTracking()
                .Where(h => h.TenantId == tenantId && h.EntityType == "Assignment" && ids.Contains(h.EntityId))
                .OrderBy(h => h.ActionOn).ToListAsync();

            var names = await NamesAsync(history.Select(h => h.CreatedBy).Concat(revs.Select(r => r.RevisedBy)).Concat(events.Select(h => h.ActionBy)).Concat(new[] { e.OverrideBy }));
            return new StipendAssignmentDetailDto
            {
                Assignment = ToDto(e, names),
                History = history.Select(h => ToDto(h, names)).ToList(),
                Revisions = revs.Select(r => new StipendRevisionDto
                {
                    OldStructureCode = r.OldStructureCode, NewStructureCode = r.NewStructureCode, OldAmount = r.OldAmount, NewAmount = r.NewAmount,
                    EffectiveFrom = r.EffectiveFrom, Reason = r.Reason, RevisedBy = Nm(names, r.RevisedBy), RevisedOn = r.RevisedOn
                }).ToList(),
                Events = events.Select(h => new StipendHistoryDto
                {
                    Action = h.Action, Version = h.Version, NewStatus = h.NewStatus == StipendAssignmentStatus.Cancelled ? "Cancelled" : "Active",
                    Remarks = h.Remarks, ActionBy = Nm(names, h.ActionBy), ActionOn = h.ActionOn
                }).ToList(),
                Preview = e.Structure != null ? StipendStructureService.BuildPreview(e.Structure) : new StipendPreviewDto()
            };
        }

        private static IQueryable<StipendSalaryAssignment> WithRefs(IQueryable<StipendSalaryAssignment> q)
            => q.Include(x => x.Employee).ThenInclude(e => e!.Department)
                .Include(x => x.Employee).ThenInclude(e => e!.Designation)
                .Include(x => x.Employee).ThenInclude(e => e!.Branch)
                .Include(x => x.Structure);

        // ------------------------------------------------------ employee + structures
        public async Task<EmployeeStipendInfoDto?> GetEmployeeInfoAsync(string tenantId, string employeeId)
        {
            var emp = await _db.Employees.AsNoTracking().Include(e => e.Department).Include(e => e.Designation).Include(e => e.Branch)
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.TenantId == tenantId);
            if (emp == null) return null;

            var info = new EmployeeStipendInfoDto
            {
                Id = emp.Id, EmployeeCode = emp.EmployeeCode, FullName = $"{emp.FirstName} {emp.LastName}".Trim(),
                Department = emp.Department?.Name, Designation = emp.Designation?.Name, Branch = emp.Branch?.Name,
                JoiningDate = emp.JoiningDate, EmploymentType = emp.EmploymentType.ToString(),
                IsEligible = Eligible.Contains(emp.EmploymentType)
            };
            if (!emp.IsActive) info.Warnings.Add("This employee is inactive.");
            if (!info.IsEligible) info.Warnings.Add($"Employment type '{emp.EmploymentType}' is not an intern / trainee / apprentice category. An authorised override is required.");
            if (await HasRegularSalaryAsync(tenantId, emp.Id)) info.Warnings.Add("This employee has a regular salary structure. Stipend must not run alongside regular payroll without an authorised override.");

            var banks = await _db.Set<EmployeeBankDetail>().AsNoTracking().Where(b => b.EmployeeId == emp.Id && b.TenantId == tenantId)
                .OrderByDescending(b => b.IsPrimary).ToListAsync();
            info.BankAccounts = banks.Select(b => new StipendBankOptionDto { Id = b.Id, IsPrimary = b.IsPrimary, Reference = MaskBank(b.BankName, b.AccountNumber) }).ToList();

            var list = await WithRefs(Base(tenantId)).Where(x => x.EmployeeId == emp.Id).OrderByDescending(x => x.EffectiveFrom).ToListAsync();
            info.Assignments = list.Select(a => ToDto(a, new())).ToList();
            return info;
        }

        public async Task<List<StipendStructureOptionDto>> GetAvailableStructuresAsync(string tenantId, DateTime? asOf)
        {
            var d = (asOf ?? DateTime.Today).Date;
            var list = await _db.StipendSalaryStructures.AsNoTracking()
                .Where(s => s.TenantId == tenantId && s.Status == StipendStructureStatus.Approved && (s.EffectiveTo == null || s.EffectiveTo >= d))
                .OrderBy(s => s.StructureCode).ThenByDescending(s => s.Version).ToListAsync();
            return list.Select(s =>
            {
                var p = StipendStructureService.BuildPreview(s);
                return new StipendStructureOptionDto
                {
                    Id = s.Id, Code = s.StructureCode, Version = s.Version, Name = s.Name, StipendType = s.StipendType,
                    RateText = RateText(s.CalculationMethod, s.MonthlyAmount, s.DailyRate, s.HourlyRate), PaymentFrequency = s.PaymentFrequency,
                    EffectiveFrom = s.EffectiveFrom, EffectiveTo = s.EffectiveTo, Basis = p.Basis, GrossFullMonth = p.GrossFullMonth,
                    ProratedNote = p.ProratedNote, ProratedExample = p.ProratedExample
                };
            }).ToList();
        }

        private async Task<bool> HasRegularSalaryAsync(string tenantId, string employeeId)
            => await _db.SalaryStructures.AsNoTracking().AnyAsync(s => s.TenantId == tenantId && s.EmployeeId == employeeId && s.EffectiveFrom <= DateTime.Today);

        // ---------------------------------------------------------------- create
        public async Task<StipendAssignmentSaveResult> CreateAsync(string tenantId, string? userId, StipendAssignmentDto d, bool canOverride)
        {
            var emp = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == d.EmployeeId && e.TenantId == tenantId)
                ?? throw new InvalidOperationException("Select a valid employee.");
            var st = await LoadApprovedStructureAsync(tenantId, d.StructureId);
            await ValidateCommonAsync(tenantId, emp, st, d.EffectiveFrom, d.EffectiveTo, d.PaymentMethod, d.BankAccountId, null);

            var overrides = new List<string>();
            if (!emp.IsActive) throw new InvalidOperationException("This employee is inactive.");
            if (!Eligible.Contains(emp.EmploymentType)) overrides.Add($"employment type '{emp.EmploymentType}' is not intern / trainee / apprentice");
            if (await HasRegularSalaryAsync(tenantId, emp.Id)) overrides.Add("the employee has a regular salary structure");
            if (await OverlapsAsync(tenantId, emp.Id, d.EffectiveFrom, d.EffectiveTo, null)) overrides.Add("an existing stipend assignment overlaps these dates");
            ApplyOverrideRule(overrides, d.OverrideRules, d.OverrideReason, canOverride);

            var bank = await ResolveBankAsync(tenantId, emp.Id, d.PaymentMethod, d.BankAccountId);
            var e = new StipendSalaryAssignment
            {
                Id = IDManager.GetNewId(new StipendSalaryAssignment()), TenantId = tenantId, EmployeeId = emp.Id, CompanyId = emp.CompanyId,
                StructureId = st.Id, StructureCode = st.StructureCode, StructureVersion = st.Version,
                CalculationMethod = st.CalculationMethod, Amount = ConfiguredAmount(st), PaymentFrequency = st.PaymentFrequency,
                EffectiveFrom = d.EffectiveFrom.Date, EffectiveTo = d.EffectiveTo?.Date,
                PaymentMethod = d.PaymentMethod, BankAccountId = bank.id, BankAccountReference = bank.reference,
                Remarks = Clean(d.Remarks), Status = StipendAssignmentStatus.Active,
                OverrideReason = overrides.Count > 0 ? d.OverrideReason!.Trim() : null, OverrideBy = overrides.Count > 0 ? userId : null,
                CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            };
            _db.StipendSalaryAssignments.Add(e);
            AddEvent(e, "Created", null, userId, overrides.Count > 0 ? "Override: " + e.OverrideReason : null);
            await _db.SaveChangesAsync();
            return new StipendAssignmentSaveResult { Id = e.Id, Message = $"Stipend assigned to {emp.EmployeeCode} ({st.StructureCode})." };
        }

        // ---------------------------------------------------------------- revise
        public async Task<StipendAssignmentSaveResult> ReviseAsync(string tenantId, string? userId, string id, StipendReviseRequest r, bool canOverride)
        {
            var src = await _db.StipendSalaryAssignments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
                ?? throw new InvalidOperationException("Stipend assignment not found.");
            if (src.Status != StipendAssignmentStatus.Active) throw new InvalidOperationException("A cancelled assignment cannot be revised.");
            var from = r.EffectiveFrom.Date;
            if (from <= src.EffectiveFrom.Date) throw new InvalidOperationException("The revision must start after the current assignment's start date (" + src.EffectiveFrom.ToString("dd-MMM-yyyy") + ").");
            if (src.EffectiveTo.HasValue && from > src.EffectiveTo.Value.Date) throw new InvalidOperationException("The revision starts after this assignment has already ended. Create a new assignment instead.");
            if (string.IsNullOrWhiteSpace(r.Reason)) throw new InvalidOperationException("A reason for the revision is required.");
            await EnsureNotProcessedAsync(tenantId, src.EmployeeId, from);

            var emp = await _db.Employees.AsNoTracking().FirstAsync(x => x.Id == src.EmployeeId);
            var st = await LoadApprovedStructureAsync(tenantId, r.StructureId);
            var newTo = r.EffectiveTo?.Date ?? src.EffectiveTo?.Date;
            await ValidateCommonAsync(tenantId, emp, st, from, newTo, src.PaymentMethod, src.BankAccountId, src.Id);

            var overrides = new List<string>();
            if (await OverlapsAsync(tenantId, emp.Id, from, newTo, src.Id)) overrides.Add("another stipend assignment overlaps these dates");
            ApplyOverrideRule(overrides, r.OverrideRules, r.OverrideReason, canOverride);

            var amount = ConfiguredAmount(st);
            var n = new StipendSalaryAssignment
            {
                Id = IDManager.GetNewId(new StipendSalaryAssignment()), TenantId = tenantId, EmployeeId = src.EmployeeId, CompanyId = src.CompanyId,
                StructureId = st.Id, StructureCode = st.StructureCode, StructureVersion = st.Version,
                CalculationMethod = st.CalculationMethod, Amount = amount, PaymentFrequency = st.PaymentFrequency,
                EffectiveFrom = from, EffectiveTo = newTo, PaymentMethod = src.PaymentMethod, BankAccountId = src.BankAccountId,
                BankAccountReference = src.BankAccountReference, Remarks = Clean(r.Reason), RevisionOfId = src.Id, Status = StipendAssignmentStatus.Active,
                OverrideReason = overrides.Count > 0 ? r.OverrideReason!.Trim() : null, OverrideBy = overrides.Count > 0 ? userId : null,
                CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            };
            // close the previous assignment the day before; its amount / structure / start date are untouched
            src.EffectiveTo = from.AddDays(-1); src.ModifiedBy = userId; src.ModifiedOn = DateTime.UtcNow;

            _db.StipendSalaryAssignments.Add(n);
            _db.StipendSalaryRevisions.Add(new StipendSalaryRevision
            {
                Id = IDManager.GetNewId(new StipendSalaryRevision()), TenantId = tenantId, EmployeeId = src.EmployeeId,
                OldAssignmentId = src.Id, NewAssignmentId = n.Id, OldStructureCode = src.StructureCode, NewStructureCode = st.StructureCode,
                OldAmount = src.Amount, NewAmount = amount, EffectiveFrom = from, Reason = r.Reason!.Trim(),
                RevisedBy = userId, RevisedOn = DateTime.UtcNow, CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            });
            AddEvent(src, "Closed by revision", null, userId, $"Ended {src.EffectiveTo:dd-MMM-yyyy}; replaced from {from:dd-MMM-yyyy}");
            AddEvent(n, "Revised", null, userId, r.Reason);
            await _db.SaveChangesAsync();
            return new StipendAssignmentSaveResult { Id = n.Id, Message = $"Stipend revised from {from:dd-MMM-yyyy}. The previous assignment now ends {src.EffectiveTo:dd-MMM-yyyy} and is kept in history." };
        }

        // --------------------------------------------------------- limited edits
        public async Task UpdateDetailsAsync(string tenantId, string? userId, string id, StipendDetailsUpdate u)
        {
            var e = await _db.StipendSalaryAssignments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
                ?? throw new InvalidOperationException("Stipend assignment not found.");
            if (e.Status != StipendAssignmentStatus.Active) throw new InvalidOperationException("A cancelled assignment cannot be edited.");
            if (!PaymentMethods.Contains(u.PaymentMethod)) throw new InvalidOperationException("Payment method is invalid.");
            var bank = await ResolveBankAsync(tenantId, e.EmployeeId, u.PaymentMethod, u.BankAccountId);
            e.PaymentMethod = u.PaymentMethod; e.BankAccountId = bank.id; e.BankAccountReference = bank.reference;
            e.Remarks = Clean(u.Remarks); e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddEvent(e, "Details updated", null, userId, null);
            await _db.SaveChangesAsync();
        }

        public async Task EndAsync(string tenantId, string? userId, string id, StipendEndRequest r)
        {
            var e = await _db.StipendSalaryAssignments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
                ?? throw new InvalidOperationException("Stipend assignment not found.");
            if (e.Status != StipendAssignmentStatus.Active) throw new InvalidOperationException("A cancelled assignment cannot be ended.");
            var end = r.EndDate.Date;
            if (end < e.EffectiveFrom.Date) throw new InvalidOperationException("The end date cannot be before the start date.");
            if (e.EffectiveTo.HasValue && end > e.EffectiveTo.Value.Date) throw new InvalidOperationException("The end date cannot extend the assignment. Create a revision instead.");
            e.EffectiveTo = end; e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddEvent(e, "Ended", null, userId, $"End date {end:dd-MMM-yyyy}. {r.Remarks}".Trim());
            await _db.SaveChangesAsync();
        }

        public async Task CancelAsync(string tenantId, string? userId, string id, string? remarks)
        {
            var e = await _db.StipendSalaryAssignments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
                ?? throw new InvalidOperationException("Stipend assignment not found.");
            if (e.Status != StipendAssignmentStatus.Active) throw new InvalidOperationException("This assignment is already cancelled.");
            if (e.EffectiveFrom.Date <= DateTime.Today) throw new InvalidOperationException("Only an assignment that has not started yet can be cancelled. End it instead to keep the history.");
            if (string.IsNullOrWhiteSpace(remarks)) throw new InvalidOperationException("Remarks are required to cancel an assignment.");
            await EnsureNotProcessedAsync(tenantId, e.EmployeeId, e.EffectiveFrom.Date);
            // A cancelled revision gives the previous assignment back the end date it had before the revision.
            if (!string.IsNullOrEmpty(e.RevisionOfId))
            {
                var prev0 = await _db.StipendSalaryAssignments.FirstOrDefaultAsync(x => x.Id == e.RevisionOfId && x.TenantId == tenantId);
                if (prev0 != null && prev0.Status == StipendAssignmentStatus.Active)
                {
                    prev0.EffectiveTo = e.EffectiveTo; prev0.ModifiedBy = userId; prev0.ModifiedOn = DateTime.UtcNow;
                    AddEvent(prev0, "Reopened", null, userId, "Revision cancelled");
                }
            }
            e.Status = StipendAssignmentStatus.Cancelled; e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddEvent(e, "Cancelled", StipendAssignmentStatus.Active, userId, remarks);
            await _db.SaveChangesAsync();
        }

        // --------------------------------------------------------------- helpers
        private async Task<StipendSalaryStructure> LoadApprovedStructureAsync(string tenantId, string structureId)
        {
            var st = await _db.StipendSalaryStructures.AsNoTracking().FirstOrDefaultAsync(s => s.Id == structureId && s.TenantId == tenantId)
                ?? throw new InvalidOperationException("Select a stipend structure.");
            if (st.Status != StipendStructureStatus.Approved) throw new InvalidOperationException("Only an approved stipend structure can be assigned.");
            return st;
        }

        private async Task ValidateCommonAsync(string tenantId, Employee emp, StipendSalaryStructure st, DateTime from, DateTime? to,
            string paymentMethod, string? bankId, string? ignoreId)
        {
            from = from.Date;
            if (from.Year < 2000 || from.Year > 2100) throw new InvalidOperationException("Effective From date is invalid.");
            if (to.HasValue && to.Value.Date < from) throw new InvalidOperationException("Effective To cannot be before Effective From.");
            if (from < st.EffectiveFrom.Date) throw new InvalidOperationException($"The structure is effective only from {st.EffectiveFrom:dd-MMM-yyyy}.");
            if (st.EffectiveTo.HasValue && from > st.EffectiveTo.Value.Date) throw new InvalidOperationException($"The structure ended on {st.EffectiveTo:dd-MMM-yyyy}.");
            if (st.EffectiveTo.HasValue && to.HasValue && to.Value.Date > st.EffectiveTo.Value.Date) throw new InvalidOperationException($"The assignment cannot run beyond the structure's end date ({st.EffectiveTo:dd-MMM-yyyy}).");
            if (from < emp.JoiningDate.Date) throw new InvalidOperationException($"The stipend cannot start before the employee's joining date ({emp.JoiningDate:dd-MMM-yyyy}).");
            if (!PaymentMethods.Contains(paymentMethod)) throw new InvalidOperationException("Payment method is invalid.");
            await Task.CompletedTask;
        }

        private async Task<bool> OverlapsAsync(string tenantId, string employeeId, DateTime from, DateTime? to, string? ignoreId)
        {
            var f = from.Date; var t = to?.Date;
            return await _db.StipendSalaryAssignments.AsNoTracking().AnyAsync(x => x.TenantId == tenantId && x.EmployeeId == employeeId
                && x.Status == StipendAssignmentStatus.Active && (ignoreId == null || x.Id != ignoreId)
                && x.EffectiveFrom <= (t ?? DateTime.MaxValue) && (x.EffectiveTo == null || x.EffectiveTo >= f));
        }

        private static void ApplyOverrideRule(List<string> violations, bool requested, string? reason, bool canOverride)
        {
            if (violations.Count == 0) return;
            string list = string.Join("; ", violations);
            if (!requested)
                throw new InvalidOperationException($"Not allowed: {list}. A user with approval authority may override this with a reason.");
            if (!canOverride)
                throw new InvalidOperationException($"Not allowed: {list}. You do not have the authority to override this rule.");
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("An override reason is required.");
        }

        private async Task<(string? id, string? reference)> ResolveBankAsync(string tenantId, string employeeId, string method, string? bankId)
        {
            if (method != "BankTransfer") return (null, null);
            var banks = await _db.Set<EmployeeBankDetail>().AsNoTracking().Where(b => b.EmployeeId == employeeId && b.TenantId == tenantId).ToListAsync();
            if (banks.Count == 0) throw new InvalidOperationException("This employee has no bank account on record. Add one first or choose another payment method.");
            var b = string.IsNullOrWhiteSpace(bankId) ? (banks.FirstOrDefault(x => x.IsPrimary) ?? banks[0]) : banks.FirstOrDefault(x => x.Id == bankId)
                ?? throw new InvalidOperationException("The selected bank account does not belong to this employee.");
            return (b.Id, MaskBank(b.BankName, b.AccountNumber));
        }

        private static string MaskBank(string? bank, string? account)
        {
            var a = (account ?? "").Trim();
            var last = a.Length >= 4 ? a[^4..] : a;
            return $"{bank} XXXX{last}".Trim();
        }

        private static decimal ConfiguredAmount(StipendSalaryStructure st)
            => st.CalculationMethod == StipendCalcMethod.DailyRate ? st.DailyRate : st.CalculationMethod == StipendCalcMethod.HourlyRate ? st.HourlyRate : st.MonthlyAmount;

        private static string Money(decimal v) => v.ToString("#,##0.00", new System.Globalization.CultureInfo("en-IN"));
        private static string RateText(int method, decimal monthly, decimal daily, decimal hourly)
            => method == StipendCalcMethod.DailyRate ? "₹ " + Money(daily) + " / day" : method == StipendCalcMethod.HourlyRate ? "₹ " + Money(hourly) + " / hr" : "₹ " + Money(monthly);
        private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private void AddEvent(StipendSalaryAssignment e, string action, int? prev, string? userId, string? remarks)
            => _db.StipendApprovalHistories.Add(new StipendApprovalHistory
            {
                Id = IDManager.GetNewId(new StipendApprovalHistory()), TenantId = e.TenantId, EntityType = "Assignment", EntityId = e.Id, Version = e.StructureVersion,
                Action = action, PreviousStatus = prev, NewStatus = e.Status, Remarks = Clean(remarks), ActionBy = userId, ActionOn = DateTime.UtcNow,
                CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            });

        private static StipendAssignmentDto ToDto(StipendSalaryAssignment e, Dictionary<string, string> names)
        {
            var today = DateTime.Today;
            string display = e.Status == StipendAssignmentStatus.Cancelled ? "Cancelled"
                : e.EffectiveFrom > today ? "Upcoming" : (e.EffectiveTo.HasValue && e.EffectiveTo.Value < today ? "Ended" : "Active");
            var emp = e.Employee;
            return new StipendAssignmentDto
            {
                Id = e.Id, EmployeeId = e.EmployeeId, StructureId = e.StructureId, EffectiveFrom = e.EffectiveFrom, EffectiveTo = e.EffectiveTo,
                PaymentMethod = e.PaymentMethod, BankAccountId = e.BankAccountId, Remarks = e.Remarks,
                EmployeeCode = emp?.EmployeeCode, EmployeeName = emp == null ? null : $"{emp.FirstName} {emp.LastName}".Trim(),
                Department = emp?.Department?.Name, Designation = emp?.Designation?.Name, Branch = emp?.Branch?.Name,
                JoiningDate = emp?.JoiningDate, EmploymentType = emp?.EmploymentType.ToString(),
                StructureCode = e.StructureCode, StructureVersion = e.StructureVersion, StructureName = e.Structure?.Name, StipendType = e.Structure?.StipendType,
                CalculationMethod = e.CalculationMethod, Amount = e.Amount,
                RateText = RateText(e.CalculationMethod, e.Amount, e.Amount, e.Amount), PaymentFrequency = e.PaymentFrequency,
                BankAccountReference = e.BankAccountReference, Status = e.Status, DisplayStatus = display, RevisionOfId = e.RevisionOfId,
                OverrideReason = e.OverrideReason, OverrideBy = Nm(names, e.OverrideBy), CreatedOn = e.CreatedOn, CreatedByName = Nm(names, e.CreatedBy)
            };
        }

        /// <summary>Blocks changes that would rewrite months already approved / processed / paid in a stipend run.</summary>
        private async Task EnsureNotProcessedAsync(string tenantId, string employeeId, DateTime from)
        {
            int key = from.Year * 12 + from.Month;
            bool used = await _db.StipendProcessingDetails.AnyAsync(d => d.TenantId == tenantId && d.EmployeeId == employeeId && d.Counted
                && d.PeriodYear * 12 + d.PeriodMonth >= key
                && (d.Processing!.Status == StipendProcessingStatus.Approved || d.Processing.Status == StipendProcessingStatus.Processed || d.Processing.Status == StipendProcessingStatus.Paid));
            if (used) throw new InvalidOperationException("This employee already has an approved, processed or paid stipend run from " + from.ToString("MMMM yyyy") + " onwards. Reverse that run before changing the assignment.");
        }

        private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string?> ids)
        {
            var set = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct().ToList();
            var map = new Dictionary<string, string>();
            if (set.Count == 0) return map;
            var users = await _db.Users.Where(u => set.Contains(u.Id))
                .Select(u => new { u.Id, u.Username, First = u.Employee != null ? u.Employee.FirstName : null, Last = u.Employee != null ? u.Employee.LastName : null }).ToListAsync();
            foreach (var u in users)
            {
                var full = $"{u.First} {u.Last}".Trim();
                map[u.Id] = string.IsNullOrEmpty(full) ? (u.Username ?? u.Id) : full;
            }
            return map;
        }
        private static string? Nm(Dictionary<string, string> map, string? id) => string.IsNullOrEmpty(id) ? null : (map.TryGetValue(id, out var n) ? n : id);
    }
}
