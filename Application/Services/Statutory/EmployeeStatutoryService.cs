using Application.DTOs.Statutory;
using Application.Interfaces.Statutory;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Statutory
{
    /// <summary>
    /// Employee statutory identification (UAN / PF Member ID / ESIC IP): validation, encrypted storage, PF Member ID history,
    /// masked registers and the payroll / compliance reference. Deliberately separate from payroll calculation - nothing here
    /// computes a contribution, and no applicability is ever inferred from an identifier.
    /// </summary>
    public class EmployeeStatutoryService : IEmployeeStatutoryService
    {
        private readonly ApplicationDbContext _context;
        private readonly IStatutoryDataProtector _protector;

        public EmployeeStatutoryService(ApplicationDbContext context, IStatutoryDataProtector protector)
        {
            _context = context;
            _protector = protector;
        }

        #region Helpers

        private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        private static string Applicability(bool? v) => v == true ? "Applicable" : v == false ? "Not applicable" : "Not determined";

        private IQueryable<EmployeeStatutoryDetail> Scope(string? tenantId) =>
            string.IsNullOrEmpty(tenantId)
                ? _context.EmployeeStatutoryDetails
                : _context.EmployeeStatutoryDetails.Where(x => x.TenantId == tenantId);

        private static string FriendlyDbError(Exception ex)
        {
            var msg = ex.InnerException?.Message ?? ex.Message;
            if (msg.Contains("UX_EmpStatutory_Tenant_UAN", StringComparison.OrdinalIgnoreCase))
                return "This UAN is already assigned to another employee.";
            if (msg.Contains("UX_EmpStatutory_Tenant_ESIC", StringComparison.OrdinalIgnoreCase))
                return "This ESIC IP Number is already assigned to another employee.";
            if (msg.Contains("UX_EmpStatutory_Tenant_PFMember", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("UX_EmpPFMembership_Tenant_OpenMember", StringComparison.OrdinalIgnoreCase))
                return "This PF Member ID is already assigned to another employee.";
            if (msg.Contains("UX_EmpStatutory_Employee", StringComparison.OrdinalIgnoreCase))
                return "A statutory record already exists for this employee.";
            if (msg.Contains("Invalid object name", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("Invalid column name", StringComparison.OrdinalIgnoreCase))
                return "The database has not been upgraded yet. Run docs/EmployeeStatutory/01-EmployeeStatutory.sql first.";
            return msg;
        }

        private void AddAudit(string employeeId, string? tenantId, string action, string details, string? userId)
        {
            _context.EmployeeStatutoryAuditLogs.Add(new EmployeeStatutoryAuditLog
            {
                Id = IDManager.GetNewId(new EmployeeStatutoryAuditLog()),
                TenantId = tenantId,
                EmployeeId = employeeId,
                Action = action,
                Details = details.Length > 1000 ? details[..1000] : details,
                PerformedBy = userId,
                PerformedOn = DateTime.UtcNow,
                CreatedBy = userId ?? "system"
            });
        }

        private async Task<string?> EmployeeCodeAsync(string employeeId) =>
            await _context.Employees.AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.EmployeeCode).FirstOrDefaultAsync();

        #endregion

        #region Read

        private EmployeeStatutoryDto ToDto(string employeeId, EmployeeStatutoryDetail? h, DateTime? pfMemberSince, bool reveal)
        {
            if (h == null)
            {
                return new EmployeeStatutoryDto
                {
                    Exists = false,
                    EmployeeId = employeeId,
                    PendingItems = StatutoryRules.PendingItems(false, false, false, null, null)
                };
            }

            var hasUan = h.UANHash != null;
            var hasPf = h.PFMemberIdHash != null;
            var hasEsic = h.ESICIPHash != null;

            return new EmployeeStatutoryDto
            {
                Exists = true,
                EmployeeId = employeeId,
                UANMasked = h.UANMasked,
                PFMemberIdMasked = h.PFMemberIdMasked,
                ESICIPMasked = h.ESICIPMasked,
                UANNumber = reveal ? _protector.Unprotect(h.UANEncrypted) : null,
                PFMemberId = reveal ? _protector.Unprotect(h.PFMemberIdEncrypted) : null,
                ESICIPNumber = reveal ? _protector.Unprotect(h.ESICIPEncrypted) : null,
                IsPFApplicable = h.IsPFApplicable,
                PFEffectiveFrom = h.PFEffectiveFrom,
                PFEffectiveTo = h.PFEffectiveTo,
                IsESICApplicable = h.IsESICApplicable,
                ESICEffectiveFrom = h.ESICEffectiveFrom,
                ESICEffectiveTo = h.ESICEffectiveTo,
                PFEstablishmentCode = h.PFEstablishmentCode,
                PFEstablishmentName = h.PFEstablishmentName,
                PFMemberIdEffectiveFrom = pfMemberSince,
                UANVerificationStatus = h.UANVerificationStatus,
                UANVerifiedOn = h.UANVerifiedOn,
                ESICVerificationStatus = h.ESICVerificationStatus,
                ESICVerifiedOn = h.ESICVerifiedOn,
                Remarks = h.Remarks,
                CreatedOn = h.CreatedOn,
                CreatedBy = h.CreatedBy,
                ModifiedOn = h.ModifiedOn,
                ModifiedBy = h.ModifiedBy,
                PendingItems = StatutoryRules.PendingItems(hasUan, hasPf, hasEsic, h.IsPFApplicable, h.IsESICApplicable)
            };
        }

        public async Task<EmployeeStatutoryDto> GetAsync(string employeeId, bool reveal)
        {
            var h = await _context.EmployeeStatutoryDetails.AsNoTracking().FirstOrDefaultAsync(x => x.EmployeeId == employeeId);
            DateTime? since = null;
            if (h != null)
                since = await _context.EmployeePFMemberships.AsNoTracking()
                    .Where(x => x.EmployeeId == employeeId && x.EffectiveTo == null)
                    .Select(x => (DateTime?)x.EffectiveFrom).FirstOrDefaultAsync();
            return ToDto(employeeId, h, since, reveal);
        }

        public async Task<List<PFMembershipDto>> GetPFHistoryAsync(string employeeId, bool reveal)
        {
            var rows = await _context.EmployeePFMemberships.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId)
                .OrderByDescending(x => x.EffectiveFrom)
                .ToListAsync();

            return rows.Select(x => new PFMembershipDto
            {
                Id = x.Id,
                PFMemberIdMasked = x.PFMemberIdMasked,
                PFMemberId = reveal ? _protector.Unprotect(x.PFMemberIdEncrypted) : null,
                EstablishmentCode = x.EstablishmentCode,
                EstablishmentName = x.EstablishmentName,
                EffectiveFrom = x.EffectiveFrom,
                EffectiveTo = x.EffectiveTo,
                ChangeReason = x.ChangeReason,
                Remarks = x.Remarks
            }).ToList();
        }

        public async Task<List<EmployeeStatutoryAuditDto>> GetAuditAsync(string employeeId) =>
            await _context.EmployeeStatutoryAuditLogs.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId)
                .OrderByDescending(x => x.PerformedOn)
                .Select(x => new EmployeeStatutoryAuditDto
                {
                    Action = x.Action,
                    Details = x.Details,
                    PerformedBy = x.PerformedBy,
                    PerformedOn = x.PerformedOn
                })
                .ToListAsync();

        public async Task LogRevealAsync(string employeeId, string? tenantId, string? userId)
        {
            AddAudit(employeeId, tenantId, "Revealed", "Plain statutory identifiers were viewed", userId);
            await _context.SaveChangesAsync();
        }

        #endregion

        #region Validate

        public async Task<List<string>> ValidateAsync(string? employeeId, string? tenantId, EmployeeStatutoryInputDto input, bool canVerify)
        {
            var errors = StatutoryRules.ValidateInput(input, canVerify);
            var eid = employeeId ?? string.Empty;

            var uan = StatutoryRules.NormalizeDigits(input.UANNumber);
            if (uan != null && StatutoryRules.ValidateUan(uan) == null)
            {
                var h = _protector.Hash(tenantId, StatutoryRules.KindUAN, uan);
                var other = await Scope(tenantId).AsNoTracking()
                    .Where(x => x.UANHash == h && x.EmployeeId != eid).Select(x => x.EmployeeId).FirstOrDefaultAsync();
                if (other != null)
                    errors.Add($"This UAN is already assigned to another employee ({await EmployeeCodeAsync(other)}).");
            }

            var esic = StatutoryRules.NormalizeDigits(input.ESICIPNumber);
            if (esic != null && StatutoryRules.ValidateEsic(esic) == null)
            {
                var h = _protector.Hash(tenantId, StatutoryRules.KindESIC, esic);
                var other = await Scope(tenantId).AsNoTracking()
                    .Where(x => x.ESICIPHash == h && x.EmployeeId != eid).Select(x => x.EmployeeId).FirstOrDefaultAsync();
                if (other != null)
                    errors.Add($"This ESIC IP Number is already assigned to another employee ({await EmployeeCodeAsync(other)}).");
            }

            var pf = StatutoryRules.NormalizePfMemberId(input.PFMemberId);
            if (pf != null && StatutoryRules.ValidatePfMemberId(pf) == null)
            {
                var h = _protector.Hash(tenantId, StatutoryRules.KindPF, pf);
                var other = await Scope(tenantId).AsNoTracking()
                    .Where(x => x.PFMemberIdHash == h && x.EmployeeId != eid).Select(x => x.EmployeeId).FirstOrDefaultAsync();
                if (other != null)
                    errors.Add($"This PF Member ID is already assigned to another employee ({await EmployeeCodeAsync(other)}).");
            }

            return errors;
        }

        #endregion

        #region Save

        public async Task<EmployeeStatutoryDto> SaveAsync(
            string employeeId, string? tenantId, string userId, EmployeeStatutoryInputDto input, bool canVerify)
        {
            var employee = await _context.Employees.AsNoTracking()
                .Where(e => e.Id == employeeId)
                .Select(e => new { e.Id, e.TenantId, e.JoiningDate })
                .FirstOrDefaultAsync();
            if (employee == null)
                throw new InvalidOperationException("Employee not found.");

            tenantId ??= employee.TenantId;

            var errors = await ValidateAsync(employeeId, tenantId, input, canVerify);
            if (errors.Count > 0)
                throw new InvalidOperationException(string.Join(" ", errors));

            try
            {
                var strategy = _context.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _context.Database.BeginTransactionAsync();
                    await ApplyAsync(employeeId, tenantId, userId, input, canVerify, employee.JoiningDate);
                    await tx.CommitAsync();
                });
            }
            catch (DbUpdateException ex)
            {
                _context.ChangeTracker.Clear();
                throw new InvalidOperationException(FriendlyDbError(ex));
            }
            catch (InvalidOperationException)
            {
                _context.ChangeTracker.Clear();   // nothing from a rejected save may leak into a later SaveChanges
                throw;
            }

            return await GetAsync(employeeId, reveal: false);
        }

        private async Task ApplyAsync(string employeeId, string? tenantId, string userId,
            EmployeeStatutoryInputDto input, bool canVerify, DateTime joiningDate)
        {
            var now = DateTime.UtcNow;
            var changes = new List<string>();

            var h = await _context.EmployeeStatutoryDetails.FirstOrDefaultAsync(x => x.EmployeeId == employeeId);
            var isNew = h == null;
            if (h == null)
            {
                h = new EmployeeStatutoryDetail
                {
                    Id = IDManager.GetNewId(new EmployeeStatutoryDetail()),
                    TenantId = tenantId,
                    EmployeeId = employeeId,
                    CreatedBy = userId,
                    CreatedOn = now
                };
                _context.EmployeeStatutoryDetails.Add(h);
                changes.Add("Statutory record created");
            }

            // ---- UAN ----
            var uan = StatutoryRules.NormalizeDigits(input.UANNumber);
            var uanHash = uan == null ? null : _protector.Hash(tenantId, StatutoryRules.KindUAN, uan);
            if (uanHash != h.UANHash)
            {
                h.UANEncrypted = uan == null ? null : _protector.Protect(uan);
                h.UANHash = uanHash;
                h.UANMasked = StatutoryRules.Mask(uan);
                h.UANVerificationStatus = StatutoryVerificationStatuses.Pending;   // a new number is unverified until someone verifies it
                h.UANVerifiedOn = null; h.UANVerifiedBy = null;
                if (!isNew || uan != null) changes.Add(uan == null ? "UAN removed" : $"UAN set/changed ({h.UANMasked})");
            }
            if (canVerify && uan != null && !string.IsNullOrWhiteSpace(input.UANVerificationStatus)
                && input.UANVerificationStatus != h.UANVerificationStatus)
            {
                changes.Add($"UAN verification: {h.UANVerificationStatus} -> {input.UANVerificationStatus}");
                h.UANVerificationStatus = input.UANVerificationStatus;
                var verified = h.UANVerificationStatus == StatutoryVerificationStatuses.Verified;
                h.UANVerifiedOn = verified ? now : null;
                h.UANVerifiedBy = verified ? userId : null;
            }

            // ---- ESIC ----
            var esic = StatutoryRules.NormalizeDigits(input.ESICIPNumber);
            var esicHash = esic == null ? null : _protector.Hash(tenantId, StatutoryRules.KindESIC, esic);
            if (esicHash != h.ESICIPHash)
            {
                h.ESICIPEncrypted = esic == null ? null : _protector.Protect(esic);
                h.ESICIPHash = esicHash;
                h.ESICIPMasked = StatutoryRules.Mask(esic);
                h.ESICVerificationStatus = StatutoryVerificationStatuses.Pending;
                h.ESICVerifiedOn = null; h.ESICVerifiedBy = null;
                if (!isNew || esic != null) changes.Add(esic == null ? "ESIC IP removed" : $"ESIC IP set/changed ({h.ESICIPMasked})");
            }
            if (canVerify && esic != null && !string.IsNullOrWhiteSpace(input.ESICVerificationStatus)
                && input.ESICVerificationStatus != h.ESICVerificationStatus)
            {
                changes.Add($"ESIC verification: {h.ESICVerificationStatus} -> {input.ESICVerificationStatus}");
                h.ESICVerificationStatus = input.ESICVerificationStatus;
                var verified = h.ESICVerificationStatus == StatutoryVerificationStatuses.Verified;
                h.ESICVerifiedOn = verified ? now : null;
                h.ESICVerifiedBy = verified ? userId : null;
            }

            // ---- Applicability (explicit only - never derived from the identifiers) ----
            if (h.IsPFApplicable != input.IsPFApplicable)
                changes.Add($"PF applicability: {Applicability(h.IsPFApplicable)} -> {Applicability(input.IsPFApplicable)}");
            if (h.IsESICApplicable != input.IsESICApplicable)
                changes.Add($"ESIC applicability: {Applicability(h.IsESICApplicable)} -> {Applicability(input.IsESICApplicable)}");
            if (h.PFEffectiveFrom != input.PFEffectiveFrom?.Date || h.PFEffectiveTo != input.PFEffectiveTo?.Date)
                changes.Add("PF effective dates changed");
            if (h.ESICEffectiveFrom != input.ESICEffectiveFrom?.Date || h.ESICEffectiveTo != input.ESICEffectiveTo?.Date)
                changes.Add("ESIC effective dates changed");

            h.IsPFApplicable = input.IsPFApplicable;
            h.PFEffectiveFrom = input.PFEffectiveFrom?.Date;
            h.PFEffectiveTo = input.PFEffectiveTo?.Date;
            h.IsESICApplicable = input.IsESICApplicable;
            h.ESICEffectiveFrom = input.ESICEffectiveFrom?.Date;
            h.ESICEffectiveTo = input.ESICEffectiveTo?.Date;
            h.Remarks = Clean(input.Remarks);

            // ---- PF Member ID (+ history) ----
            var pf = StatutoryRules.NormalizePfMemberId(input.PFMemberId);
            var pfHash = pf == null ? null : _protector.Hash(tenantId, StatutoryRules.KindPF, pf);
            var estCode = Clean(input.PFEstablishmentCode);
            var estName = Clean(input.PFEstablishmentName);
            var pfChanged = pfHash != h.PFMemberIdHash || estCode != h.PFEstablishmentCode || estName != h.PFEstablishmentName;

            // Save header first so the membership rows have a parent and so the old open row is closed
            // BEFORE a new one is inserted (the open-membership unique index would otherwise race).
            h.ModifiedOn = isNew ? null : now;
            h.ModifiedBy = isNew ? null : userId;
            await _context.SaveChangesAsync();

            if (pfChanged)
            {
                var open = await _context.EmployeePFMemberships
                    .Where(x => x.EmployeeId == employeeId && x.EffectiveTo == null)
                    .FirstOrDefaultAsync();

                var reason = Clean(input.PFChangeReason) ?? (open == null ? PFChangeReasons.Initial : PFChangeReasons.EmploymentChange);
                var effFrom = (input.PFMemberIdEffectiveFrom ?? input.PFEffectiveFrom ?? joiningDate).Date;

                if (reason == PFChangeReasons.Correction && open != null && pf != null)
                {
                    // a correction fixes the current membership in place - it is not a new employment/establishment
                    open.PFMemberIdEncrypted = _protector.Protect(pf);
                    open.PFMemberIdHash = pfHash;
                    open.PFMemberIdMasked = StatutoryRules.Mask(pf);
                    open.EstablishmentCode = estCode;
                    open.EstablishmentName = estName;
                    open.ChangeReason = reason;
                    open.ModifiedOn = now; open.ModifiedBy = userId;
                    await _context.SaveChangesAsync();
                    changes.Add($"PF Member ID corrected ({StatutoryRules.Mask(pf)})");
                }
                else
                {
                    if (open != null)
                    {
                        var closeOn = effFrom.AddDays(-1);
                        if (closeOn < open.EffectiveFrom.Date)
                            throw new InvalidOperationException(
                                $"The new PF effective date must be after the current membership start ({open.EffectiveFrom:dd-MMM-yyyy}).");
                        open.EffectiveTo = closeOn;
                        open.ModifiedOn = now; open.ModifiedBy = userId;
                        await _context.SaveChangesAsync();
                    }

                    if (pf != null)
                    {
                        _context.EmployeePFMemberships.Add(new EmployeePFMembership
                        {
                            Id = IDManager.GetNewId(new EmployeePFMembership()),
                            TenantId = tenantId,
                            StatutoryDetailId = h.Id,
                            EmployeeId = employeeId,
                            PFMemberIdEncrypted = _protector.Protect(pf),
                            PFMemberIdHash = pfHash,
                            PFMemberIdMasked = StatutoryRules.Mask(pf),
                            EstablishmentCode = estCode,
                            EstablishmentName = estName,
                            EffectiveFrom = effFrom,
                            ChangeReason = reason,
                            CreatedBy = userId,
                            CreatedOn = now
                        });
                        await _context.SaveChangesAsync();
                        changes.Add($"PF Member ID {(open == null ? "added" : "changed")} ({StatutoryRules.Mask(pf)}) - {reason}, from {effFrom:dd-MMM-yyyy}");
                    }
                    else if (open != null)
                    {
                        changes.Add("PF Member ID removed");
                    }
                }

                h.PFMemberIdEncrypted = pf == null ? null : _protector.Protect(pf);
                h.PFMemberIdHash = pfHash;
                h.PFMemberIdMasked = StatutoryRules.Mask(pf);
                h.PFEstablishmentCode = estCode;
                h.PFEstablishmentName = estName;
                h.ModifiedOn = now; h.ModifiedBy = userId;
            }

            if (changes.Count > 0)
                AddAudit(employeeId, tenantId, isNew ? "Created" : "Updated", string.Join("; ", changes), userId);

            await _context.SaveChangesAsync();
        }

        #endregion

        #region Register / summary

        private async Task<List<EmployeeStatutoryListDto>> BuildListAsync(string? tenantId)
        {
            var employees = await _context.Employees.AsNoTracking()
                .Where(e => e.IsActive && (string.IsNullOrEmpty(tenantId) || e.TenantId == tenantId))
                .Select(e => new
                {
                    e.Id, e.EmployeeCode, e.FirstName, e.LastName, e.JoiningDate, e.DepartmentId,
                    DepartmentName = e.Department != null ? e.Department.Name : null,
                    DesignationName = e.Designation != null ? e.Designation.Name : null
                })
                .OrderBy(e => e.EmployeeCode)
                .ToListAsync();

            var headers = (await Scope(tenantId).AsNoTracking().ToListAsync()).ToDictionary(x => x.EmployeeId);

            return employees.Select(e =>
            {
                headers.TryGetValue(e.Id, out var h);
                return new EmployeeStatutoryListDto
                {
                    EmployeeId = e.Id,
                    EmployeeCode = e.EmployeeCode,
                    EmployeeName = $"{e.FirstName} {e.LastName}".Trim(),
                    DepartmentName = e.DepartmentName,
                    DesignationName = e.DesignationName,
                    JoiningDate = e.JoiningDate,
                    HasRecord = h != null,
                    UANMasked = h?.UANMasked,
                    PFMemberIdMasked = h?.PFMemberIdMasked,
                    ESICIPMasked = h?.ESICIPMasked,
                    IsPFApplicable = h?.IsPFApplicable,
                    IsESICApplicable = h?.IsESICApplicable,
                    PFEffectiveFrom = h?.PFEffectiveFrom,
                    ESICEffectiveFrom = h?.ESICEffectiveFrom,
                    UANVerificationStatus = h?.UANVerificationStatus ?? StatutoryVerificationStatuses.Pending,
                    ESICVerificationStatus = h?.ESICVerificationStatus ?? StatutoryVerificationStatuses.Pending,
                    PendingItems = StatutoryRules.PendingItems(
                        h?.UANHash != null, h?.PFMemberIdHash != null, h?.ESICIPHash != null,
                        h?.IsPFApplicable, h?.IsESICApplicable)
                };
            }).ToList();
        }

        public async Task<List<EmployeeStatutoryListDto>> SearchAsync(string? tenantId, EmployeeStatutoryFilterDto filter)
        {
            var list = await BuildListAsync(tenantId);

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim();
                list = list.Where(x => x.EmployeeCode.Contains(s, StringComparison.OrdinalIgnoreCase)
                                    || x.EmployeeName.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (!string.IsNullOrWhiteSpace(filter.DepartmentId))
            {
                var deptNames = await _context.Employees.AsNoTracking()
                    .Where(e => e.DepartmentId == filter.DepartmentId).Select(e => e.Id).ToListAsync();
                var set = deptNames.ToHashSet();
                list = list.Where(x => set.Contains(x.EmployeeId)).ToList();
            }

            bool Match(bool? v, string? f) => f switch
            {
                "Applicable" => v == true,
                "NotApplicable" => v == false,
                "Undetermined" => v == null,
                _ => true
            };
            list = list.Where(x => Match(x.IsPFApplicable, filter.PFApplicability) && Match(x.IsESICApplicable, filter.ESICApplicability)).ToList();

            if (!string.IsNullOrWhiteSpace(filter.Pending))
            {
                list = filter.Pending switch
                {
                    "UAN" => list.Where(x => x.PendingItems.Contains("UAN")).ToList(),
                    "PF" => list.Where(x => x.PendingItems.Contains("PF Member ID") || x.PendingItems.Contains("PF applicability")).ToList(),
                    "ESIC" => list.Where(x => x.PendingItems.Contains("ESIC IP Number") || x.PendingItems.Contains("ESIC applicability")).ToList(),
                    "Any" => list.Where(x => x.PendingItems.Count > 0).ToList(),
                    _ => list
                };
            }

            if (!string.IsNullOrWhiteSpace(filter.Verification))
                list = list.Where(x => x.UANVerificationStatus == filter.Verification || x.ESICVerificationStatus == filter.Verification).ToList();

            return list;
        }

        public async Task<EmployeeStatutorySummaryDto> GetSummaryAsync(string? tenantId)
        {
            var list = await BuildListAsync(tenantId);
            return new EmployeeStatutorySummaryDto
            {
                TotalEmployees = list.Count,
                WithRecord = list.Count(x => x.HasRecord),
                PFApplicable = list.Count(x => x.IsPFApplicable == true),
                ESICApplicable = list.Count(x => x.IsESICApplicable == true),
                Undetermined = list.Count(x => x.IsPFApplicable == null || x.IsESICApplicable == null),
                UANPending = list.Count(x => x.PendingItems.Contains("UAN")),
                PFMemberPending = list.Count(x => x.PendingItems.Contains("PF Member ID")),
                ESICPending = list.Count(x => x.PendingItems.Contains("ESIC IP Number"))
            };
        }

        #endregion

        #region Payroll / compliance reference

        public async Task<Dictionary<string, StatutoryPayrollReferenceDto>> GetPayrollReferencesAsync(
            IEnumerable<string> employeeIds, DateTime asOf, bool includePlainIdentifiers = false)
        {
            var ids = employeeIds.Distinct().ToList();
            var headers = (await _context.EmployeeStatutoryDetails.AsNoTracking()
                .Where(x => ids.Contains(x.EmployeeId)).ToListAsync()).ToDictionary(x => x.EmployeeId);

            // PF Member ID "as at" the period: a payslip for an old month must show the Member ID that applied then, not today's.
            Dictionary<string, List<EmployeePFMembership>> memberships = new();
            if (includePlainIdentifiers)
            {
                memberships = (await _context.EmployeePFMemberships.AsNoTracking()
                        .Where(x => ids.Contains(x.EmployeeId)).ToListAsync())
                    .GroupBy(x => x.EmployeeId).ToDictionary(g => g.Key, g => g.ToList());
            }

            var result = new Dictionary<string, StatutoryPayrollReferenceDto>();
            foreach (var id in ids)
            {
                headers.TryGetValue(id, out var h);
                var r = new StatutoryPayrollReferenceDto { EmployeeId = id, AsOf = asOf.Date, HasRecord = h != null };

                if (h == null)
                {
                    r.Warnings.Add("No statutory record - PF / ESIC applicability not determined.");
                    result[id] = r;
                    continue;
                }

                r.PFDetermined = h.IsPFApplicable.HasValue;
                r.ESICDetermined = h.IsESICApplicable.HasValue;
                r.PFApplicable = StatutoryRules.IsEffective(h.IsPFApplicable, h.PFEffectiveFrom, h.PFEffectiveTo, asOf);
                r.ESICApplicable = StatutoryRules.IsEffective(h.IsESICApplicable, h.ESICEffectiveFrom, h.ESICEffectiveTo, asOf);
                r.UANAvailable = h.UANHash != null;
                r.PFMemberIdAvailable = h.PFMemberIdHash != null;
                r.ESICIPAvailable = h.ESICIPHash != null;
                r.UANVerificationStatus = h.UANVerificationStatus;
                r.ESICVerificationStatus = h.ESICVerificationStatus;
                r.UANMasked = h.UANMasked;
                r.PFMemberIdMasked = h.PFMemberIdMasked;
                r.ESICIPMasked = h.ESICIPMasked;

                if (includePlainIdentifiers)
                {
                    r.UAN = _protector.Unprotect(h.UANEncrypted);
                    r.ESICIPNumber = _protector.Unprotect(h.ESICIPEncrypted);

                    var d = asOf.Date;
                    var asOfRow = memberships.TryGetValue(id, out var ms)
                        ? ms.Where(x => x.EffectiveFrom.Date <= d && (x.EffectiveTo == null || x.EffectiveTo.Value.Date >= d))
                            .OrderByDescending(x => x.EffectiveFrom).FirstOrDefault()
                        : null;
                    r.PFMemberId = _protector.Unprotect(asOfRow?.PFMemberIdEncrypted ?? h.PFMemberIdEncrypted);
                }

                if (!r.PFDetermined) r.Warnings.Add("PF applicability not determined.");
                if (!r.ESICDetermined) r.Warnings.Add("ESIC applicability not determined.");
                if (r.PFApplicable && !r.UANAvailable) r.Warnings.Add("PF applicable but UAN is pending.");
                if (r.PFApplicable && !r.PFMemberIdAvailable) r.Warnings.Add("PF applicable but PF Member ID is pending.");
                if (r.PFApplicable && r.UANAvailable && h.UANVerificationStatus != StatutoryVerificationStatuses.Verified)
                    r.Warnings.Add("UAN is not verified.");
                if (r.ESICApplicable && !r.ESICIPAvailable) r.Warnings.Add("ESIC applicable but ESIC IP Number is pending.");
                if (r.ESICApplicable && r.ESICIPAvailable && h.ESICVerificationStatus != StatutoryVerificationStatuses.Verified)
                    r.Warnings.Add("ESIC IP Number is not verified.");

                result[id] = r;
            }

            return result;
        }

        #endregion

        #region Legacy backfill

        public async Task<StatutoryBackfillResultDto> BackfillFromLegacyAsync(string? tenantId, string userId, bool commit)
        {
            var result = new StatutoryBackfillResultDto { Committed = commit };

            var existing = (await Scope(tenantId).AsNoTracking().Select(x => x.EmployeeId).ToListAsync()).ToHashSet();

            var pfRows = await _context.EmployeePFDetails.AsNoTracking()
                .Where(x => string.IsNullOrEmpty(tenantId) || x.TenantId == tenantId).ToListAsync();
            var esicRows = await _context.EmployeeESICDetails.AsNoTracking()
                .Where(x => string.IsNullOrEmpty(tenantId) || x.TenantId == tenantId).ToListAsync();

            var pfByEmp = pfRows.GroupBy(x => x.EmployeeId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.PFJoiningDate).First());
            var esicByEmp = esicRows.GroupBy(x => x.EmployeeId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.RegistrationDate).First());
            var empIds = pfByEmp.Keys.Union(esicByEmp.Keys).ToList();
            result.EmployeesScanned = empIds.Count;

            var codes = await _context.Employees.AsNoTracking().Where(e => empIds.Contains(e.Id))
                .Select(e => new { e.Id, e.EmployeeCode, e.JoiningDate, e.TenantId }).ToDictionaryAsync(e => e.Id);

            var seenUan = new HashSet<string>(); var seenEsic = new HashSet<string>(); var seenPf = new HashSet<string>();
            var now = DateTime.UtcNow;

            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _context.Database.BeginTransactionAsync();

                foreach (var empId in empIds)
                {
                    if (existing.Contains(empId)) { result.SkippedExisting++; continue; }
                    if (!codes.TryGetValue(empId, out var emp)) continue;

                    var tid = tenantId ?? emp.TenantId;
                    pfByEmp.TryGetValue(empId, out var pfRow);
                    esicByEmp.TryGetValue(empId, out var esicRow);

                    var uan = StatutoryRules.NormalizeDigits(pfRow?.UANNumber);
                    var pf = StatutoryRules.NormalizePfMemberId(pfRow?.PFNumber);
                    var esic = StatutoryRules.NormalizeDigits(esicRow?.ESICNumber);

                    if (uan != null && StatutoryRules.ValidateUan(uan) != null) { result.Messages.Add($"{emp.EmployeeCode}: legacy UAN is not 12 digits - skipped."); uan = null; }
                    if (pf != null && StatutoryRules.ValidatePfMemberId(pf) != null) { result.Messages.Add($"{emp.EmployeeCode}: legacy PF number format invalid - skipped."); pf = null; }
                    if (esic != null && StatutoryRules.ValidateEsic(esic) != null) { result.Messages.Add($"{emp.EmployeeCode}: legacy ESIC number is not 17 digits - skipped."); esic = null; }

                    if (uan == null && pf == null && esic == null) { result.SkippedInvalid++; continue; }

                    var uh = uan == null ? null : _protector.Hash(tid, StatutoryRules.KindUAN, uan);
                    var eh = esic == null ? null : _protector.Hash(tid, StatutoryRules.KindESIC, esic);
                    var ph = pf == null ? null : _protector.Hash(tid, StatutoryRules.KindPF, pf);

                    if ((uh != null && !seenUan.Add(uh)) || (eh != null && !seenEsic.Add(eh)) || (ph != null && !seenPf.Add(ph))
                        || (uh != null && await Scope(tid).AnyAsync(x => x.UANHash == uh))
                        || (eh != null && await Scope(tid).AnyAsync(x => x.ESICIPHash == eh))
                        || (ph != null && await Scope(tid).AnyAsync(x => x.PFMemberIdHash == ph)))
                    {
                        result.SkippedDuplicate++;
                        result.Messages.Add($"{emp.EmployeeCode}: an identifier already belongs to another employee - skipped.");
                        continue;
                    }

                    var h = new EmployeeStatutoryDetail
                    {
                        Id = IDManager.GetNewId(new EmployeeStatutoryDetail()),
                        TenantId = tid,
                        EmployeeId = empId,
                        CreatedBy = userId,
                        CreatedOn = now,
                        // Applicability is NOT assumed from the presence of a number - HR must decide it.
                        IsPFApplicable = null,
                        IsESICApplicable = null,
                        Remarks = "Imported from legacy PF/ESIC details; applicability to be confirmed.",
                        UANEncrypted = uan == null ? null : _protector.Protect(uan), UANHash = uh, UANMasked = StatutoryRules.Mask(uan),
                        ESICIPEncrypted = esic == null ? null : _protector.Protect(esic), ESICIPHash = eh, ESICIPMasked = StatutoryRules.Mask(esic),
                        PFMemberIdEncrypted = pf == null ? null : _protector.Protect(pf), PFMemberIdHash = ph, PFMemberIdMasked = StatutoryRules.Mask(pf),
                        PFEstablishmentName = Clean(pfRow?.PFOffice)
                    };
                    _context.EmployeeStatutoryDetails.Add(h);

                    if (pf != null)
                    {
                        _context.EmployeePFMemberships.Add(new EmployeePFMembership
                        {
                            Id = IDManager.GetNewId(new EmployeePFMembership()),
                            TenantId = tid,
                            StatutoryDetailId = h.Id,
                            EmployeeId = empId,
                            PFMemberIdEncrypted = h.PFMemberIdEncrypted, PFMemberIdHash = ph, PFMemberIdMasked = h.PFMemberIdMasked,
                            EstablishmentName = h.PFEstablishmentName,
                            EffectiveFrom = (pfRow?.PFJoiningDate ?? emp.JoiningDate).Date,
                            ChangeReason = PFChangeReasons.Initial,
                            Remarks = "Imported from legacy PF details",
                            CreatedBy = userId, CreatedOn = now
                        });
                    }

                    AddAudit(empId, tid, "Imported", "Created from legacy PF/ESIC details (applicability not assumed)", userId);
                    result.Created++;
                }

                await _context.SaveChangesAsync();
                if (commit) await tx.CommitAsync(); else await tx.RollbackAsync();
            });

            if (!commit) _context.ChangeTracker.Clear();
            return result;
        }

        #endregion
    }
}
