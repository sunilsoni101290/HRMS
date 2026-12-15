using System.Text.RegularExpressions;
using Application.DTOs.EmployeeProfile;
using Application.Interfaces.EmployeeInterface;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.EmployeeServices
{
    /// <summary>
    /// The Employee Profile dashboard: header summary, the profile fields the Employee record never carried, status change, masked KYC,
    /// attendance, payroll and a merged history. Every query is projected and scoped to one employee, so opening a tab never loads
    /// other employee-related tables wholesale. Core Employee fields (name, gender, DOB, ...) stay editable only through the existing
    /// Employee edit flow.
    /// </summary>
    public class EmployeeProfileService : IEmployeeProfileService
    {
        private readonly ApplicationDbContext _context;
        public EmployeeProfileService(ApplicationDbContext context) { _context = context; }

        private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        private static string? Cut(string? v, int n) => v == null ? null : v.Length > n ? v[..n] : v;

        private IQueryable<Employee> Emp(string? tenantId)
        {
            var q = _context.Employees.AsQueryable();
            return string.IsNullOrEmpty(tenantId) ? q : q.Where(e => e.TenantId == tenantId);
        }

        private void Audit(string employeeId, string? tenantId, string action, string? field, string? oldV, string? newV, string? userId)
            => _context.EmployeeProfileAuditLogs.Add(new EmployeeProfileAuditLog
            {
                Id = IDManager.GetNewId(new EmployeeProfileAuditLog()),
                EmployeeId = employeeId, TenantId = tenantId, Action = action, Field = field,
                OldValue = Cut(oldV, 500), NewValue = Cut(newV, 500),
                PerformedBy = userId, PerformedOn = DateTime.UtcNow, CreatedOn = DateTime.UtcNow, CreatedBy = userId ?? "system"
            });

        // ------------------------------------------------------------------ rules (public so they can be unit-tested)

        public static string TenureText(DateTime joining, DateTime? relieving, DateTime today)
        {
            var end = (relieving.HasValue && relieving.Value.Date < today.Date) ? relieving.Value.Date : today.Date;
            var start = joining.Date;
            if (end < start) return "Not started";
            int months = (end.Year - start.Year) * 12 + end.Month - start.Month;
            if (end.Day < start.Day) months--;
            if (months < 0) months = 0;
            return $"{months / 12} Y {months % 12} M";
        }

        public static string StatusOf(bool isActive, bool onHold, DateTime? relieving, DateTime today)
        {
            if (relieving.HasValue && relieving.Value.Date <= today.Date) return EmployeeProfileStatuses.Resigned;
            if (onHold) return EmployeeProfileStatuses.OnHold;
            return isActive ? EmployeeProfileStatuses.Active : EmployeeProfileStatuses.Inactive;
        }

        public static string MaskMobile(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return "";
            var d = Regex.Replace(v, @"\s", "");
            return d.Length <= 4 ? new string('X', d.Length) : new string('X', d.Length - 4) + d[^4..];
        }

        public static string MaskEmail(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return "";
            var at = v.IndexOf('@');
            if (at <= 1) return "***" + (at >= 0 ? v[at..] : "");
            return v[0] + new string('*', Math.Min(at - 1, 6)) + v[at..];
        }

        private static readonly Regex Mobile = new(@"^[+0-9][0-9 \-]{6,18}$", RegexOptions.Compiled);
        private static readonly Regex EmailRx = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
        private static readonly string[] BloodGroups = { "A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-" };

        // ------------------------------------------------------------------ header

        public async Task<ProfileSummaryDto?> GetSummaryAsync(string employeeId, string? tenantId, CancellationToken ct = default)
        {
            var e = await Emp(tenantId).AsNoTracking().Where(x => x.Id == employeeId)
                .Select(x => new
                {
                    x.Id, x.EmployeeCode, x.FirstName, x.LastName, x.IsActive, x.JoiningDate, x.RelievingDate, x.EmploymentType,
                    Designation = x.Designation != null ? x.Designation.Name : null,
                    Department = x.Department != null ? x.Department.Name : null,
                    Company = x.Company != null ? x.Company.Name : null,
                    Branch = x.Branch != null ? x.Branch.Name : null,
                    x.ReportingManagerId,
                    ManagerFirst = x.ReportingManager != null ? x.ReportingManager.FirstName : null,
                    ManagerLast = x.ReportingManager != null ? x.ReportingManager.LastName : null
                }).FirstOrDefaultAsync(ct);
            if (e == null) return null;

            var extra = await _context.EmployeeProfileExtras.AsNoTracking().Where(x => x.EmployeeId == employeeId)
                .Select(x => new { x.OnHold, x.HoldReason }).FirstOrDefaultAsync(ct);

            var today = DateTime.Today;
            var status = StatusOf(e.IsActive, extra?.OnHold == true, e.RelievingDate, today);
            return new ProfileSummaryDto
            {
                Id = e.Id, EmployeeCode = e.EmployeeCode,
                FullName = ((e.FirstName ?? "") + " " + (e.LastName ?? "")).Trim(),
                Status = status, StatusReason = status == EmployeeProfileStatuses.OnHold ? extra?.HoldReason : null,
                Designation = e.Designation, Department = e.Department, Company = e.Company, Location = e.Branch,
                ReportingManager = e.ReportingManagerId == null ? null : ((e.ManagerFirst ?? "") + " " + (e.ManagerLast ?? "")).Trim(),
                ReportingManagerId = e.ReportingManagerId,
                JoiningDate = e.JoiningDate, RelievingDate = e.RelievingDate,
                EmploymentType = e.EmploymentType == EmploymentType.Unknown ? null : e.EmploymentType.ToString(),
                Tenure = TenureText(e.JoiningDate, e.RelievingDate, today)
            };
        }

        // ------------------------------------------------------------------ extras (personal + contact)

        public async Task<ProfileExtrasDto?> GetExtrasAsync(string employeeId, string? tenantId, bool mask, CancellationToken ct = default)
        {
            if (!await Emp(tenantId).AnyAsync(x => x.Id == employeeId, ct)) return null;
            var x = await _context.EmployeeProfileExtras.AsNoTracking().FirstOrDefaultAsync(p => p.EmployeeId == employeeId, ct);
            return new ProfileExtrasDto
            {
                Personal = new ProfilePersonalDto
                {
                    FatherName = x?.FatherName, MotherName = x?.MotherName, Category = x?.Category,
                    BloodGroup = x?.BloodGroup, Religion = x?.Religion, Languages = x?.Languages
                },
                Contact = new ProfileContactDto
                {
                    AlternateMobile = mask ? Clean(MaskMobile(x?.AlternateMobile)) : x?.AlternateMobile,
                    PersonalEmail = mask ? Clean(MaskEmail(x?.PersonalEmail)) : x?.PersonalEmail,
                    CurrentAddress = x?.CurrentAddress, PermanentAddress = x?.PermanentAddress, City = x?.City, State = x?.State,
                    Masked = mask
                }
            };
        }

        private async Task<EmployeeProfileExtra> ExtraForWriteAsync(string employeeId, string? tenantId, string? userId, CancellationToken ct)
        {
            if (!await Emp(tenantId).AnyAsync(x => x.Id == employeeId, ct)) throw new InvalidOperationException("Employee not found.");
            var row = await _context.EmployeeProfileExtras.FirstOrDefaultAsync(p => p.EmployeeId == employeeId, ct);
            if (row != null) return row;
            row = new EmployeeProfileExtra
            {
                Id = IDManager.GetNewId(new EmployeeProfileExtra()), EmployeeId = employeeId, TenantId = tenantId,
                CreatedOn = DateTime.UtcNow, CreatedBy = userId ?? "system"
            };
            _context.EmployeeProfileExtras.Add(row);
            return row;
        }

        private void Set(EmployeeProfileExtra row, string field, string? oldV, string? newV, Action<string?> assign, string? userId)
        {
            if (string.Equals(oldV ?? "", newV ?? "", StringComparison.Ordinal)) return;
            assign(newV);
            Audit(row.EmployeeId, row.TenantId, "Updated", field, oldV, newV, userId);
        }

        public async Task SavePersonalAsync(string employeeId, ProfilePersonalDto d, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var bg = Clean(d.BloodGroup)?.ToUpperInvariant();
            if (bg != null && !BloodGroups.Contains(bg)) throw new InvalidOperationException("Blood group must be one of A+, A-, B+, B-, AB+, AB-, O+, O-.");
            foreach (var (label, v, max) in new[] { ("Father's name", d.FatherName, 100), ("Mother's name", d.MotherName, 100), ("Category", d.Category, 30),
                                                     ("Religion", d.Religion, 50), ("Languages", d.Languages, 200) })
                if ((v?.Trim().Length ?? 0) > max) throw new InvalidOperationException($"{label} is too long (max {max}).");

            var row = await ExtraForWriteAsync(employeeId, tenantId, userId, ct);
            row.ModifiedOn = DateTime.UtcNow; row.ModifiedBy = userId;
            Set(row, "Father's Name", row.FatherName, Clean(d.FatherName), v => row.FatherName = v, userId);
            Set(row, "Mother's Name", row.MotherName, Clean(d.MotherName), v => row.MotherName = v, userId);
            Set(row, "Category", row.Category, Clean(d.Category), v => row.Category = v, userId);
            Set(row, "Blood Group", row.BloodGroup, bg, v => row.BloodGroup = v, userId);
            Set(row, "Religion", row.Religion, Clean(d.Religion), v => row.Religion = v, userId);
            Set(row, "Languages", row.Languages, Clean(d.Languages), v => row.Languages = v, userId);
            await _context.SaveChangesAsync(ct);
        }

        public async Task SaveContactAsync(string employeeId, ProfileContactDto d, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var mob = Clean(d.AlternateMobile); var mail = Clean(d.PersonalEmail);
            if (mob != null && !Mobile.IsMatch(mob)) throw new InvalidOperationException("Alternate mobile number is not valid.");
            if (mail != null && !EmailRx.IsMatch(mail)) throw new InvalidOperationException("Personal e-mail is not valid.");
            foreach (var (label, v, max) in new[] { ("Current address", d.CurrentAddress, 500), ("Permanent address", d.PermanentAddress, 500), ("City", d.City, 100), ("State", d.State, 100) })
                if ((v?.Trim().Length ?? 0) > max) throw new InvalidOperationException($"{label} is too long (max {max}).");

            var row = await ExtraForWriteAsync(employeeId, tenantId, userId, ct);
            row.ModifiedOn = DateTime.UtcNow; row.ModifiedBy = userId;
            // the audit trail never stores the full mobile / e-mail, only that they changed
            if (!string.Equals(row.AlternateMobile ?? "", mob ?? "")) { Audit(employeeId, tenantId, "Updated", "Alternate Mobile", MaskMobile(row.AlternateMobile), MaskMobile(mob), userId); row.AlternateMobile = mob; }
            if (!string.Equals(row.PersonalEmail ?? "", mail ?? "")) { Audit(employeeId, tenantId, "Updated", "Personal Email", MaskEmail(row.PersonalEmail), MaskEmail(mail), userId); row.PersonalEmail = mail; }
            Set(row, "Current Address", row.CurrentAddress, Clean(d.CurrentAddress), v => row.CurrentAddress = v, userId);
            Set(row, "Permanent Address", row.PermanentAddress, Clean(d.PermanentAddress), v => row.PermanentAddress = v, userId);
            Set(row, "City", row.City, Clean(d.City), v => row.City = v, userId);
            Set(row, "State", row.State, Clean(d.State), v => row.State = v, userId);
            await _context.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ status

        public async Task ChangeStatusAsync(string employeeId, ChangeStatusRequest r, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var target = new[] { EmployeeProfileStatuses.Active, EmployeeProfileStatuses.Inactive, EmployeeProfileStatuses.OnHold }
                .FirstOrDefault(s => string.Equals(s, r.Status?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (target == null) throw new InvalidOperationException("Choose Active, Inactive or On Hold. Resignation / exit is processed through the exit and rejoining workflow.");

            var emp = await Emp(tenantId).FirstOrDefaultAsync(x => x.Id == employeeId, ct) ?? throw new InvalidOperationException("Employee not found.");
            if (emp.RelievingDate.HasValue && emp.RelievingDate.Value.Date <= DateTime.Today)
                throw new InvalidOperationException("This employee has resigned. Use the rejoining workflow to bring them back.");
            var reason = Clean(r.Reason);
            if (target != EmployeeProfileStatuses.Active && reason == null) throw new InvalidOperationException("Please enter a reason.");
            if (reason != null && reason.Length > 300) throw new InvalidOperationException("Reason is too long (max 300).");

            var extra = await ExtraForWriteAsync(employeeId, tenantId, userId, ct);
            var before = StatusOf(emp.IsActive, extra.OnHold, emp.RelievingDate, DateTime.Today);
            if (before == target) throw new InvalidOperationException($"The employee is already {target}.");

            emp.IsActive = target != EmployeeProfileStatuses.Inactive;
            extra.OnHold = target == EmployeeProfileStatuses.OnHold;
            extra.HoldReason = extra.OnHold ? reason : null;
            extra.HoldSince = extra.OnHold ? DateTime.UtcNow : null;
            emp.ModifiedOn = DateTime.UtcNow; emp.ModifiedBy = userId;
            Audit(employeeId, tenantId, "StatusChanged", "Status", before, target + (reason != null ? $" - {reason}" : ""), userId);
            await _context.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ KYC

        public async Task<List<KycItemDto>> GetKycAsync(string employeeId, string? tenantId, CancellationToken ct = default)
        {
            var e = await Emp(tenantId).AsNoTracking().Where(x => x.Id == employeeId).Select(x => new { x.AadharNumber, x.PANNumber }).FirstOrDefaultAsync(ct);
            if (e == null) return new();

            var docs = await _context.EmployeeDocuments.AsNoTracking()
                .Where(d => d.EmployeeId == employeeId && !d.IsDeleted && (d.DocumentType == EmployeeDocumentType.Aadhaar || d.DocumentType == EmployeeDocumentType.PAN))
                .Select(d => new { d.DocumentType, d.VerificationStatus }).ToListAsync(ct);

            string V(EmployeeDocumentType t)
            {
                var s = docs.Where(d => d.DocumentType == t).Select(d => d.VerificationStatus).ToList();
                return s.Count == 0 ? "No document" : s.Contains("Verified") ? "Verified" : s.Contains("Pending") ? "Pending" : "Rejected";
            }
            return new()
            {
                new KycItemDto { Key = "aadhaar", Label = "Aadhaar No.", Present = !string.IsNullOrWhiteSpace(e.AadharNumber),
                    Masked = EmployeeDocumentRules.Mask(e.AadharNumber, EmployeeDocumentType.Aadhaar), Verification = V(EmployeeDocumentType.Aadhaar) },
                new KycItemDto { Key = "pan", Label = "PAN", Present = !string.IsNullOrWhiteSpace(e.PANNumber),
                    Masked = EmployeeDocumentRules.Mask(e.PANNumber, EmployeeDocumentType.PAN), Verification = V(EmployeeDocumentType.PAN) }
            };
        }

        public async Task<string?> RevealKycAsync(string employeeId, string key, string? tenantId, string? userId, CancellationToken ct = default)
        {
            var e = await Emp(tenantId).AsNoTracking().Where(x => x.Id == employeeId).Select(x => new { x.AadharNumber, x.PANNumber }).FirstOrDefaultAsync(ct);
            if (e == null) return null;
            var k = (key ?? "").ToLowerInvariant();
            var value = k == "aadhaar" ? e.AadharNumber : k == "pan" ? e.PANNumber : null;
            if (string.IsNullOrWhiteSpace(value)) return null;
            Audit(employeeId, tenantId, "NumberRevealed", k == "aadhaar" ? "Aadhaar" : "PAN", null, null, userId);
            await _context.SaveChangesAsync(ct);
            return value;
        }

        // ------------------------------------------------------------------ attendance

        public async Task<AttendanceSummaryDto> GetAttendanceAsync(string employeeId, string? tenantId, int year, int month, CancellationToken ct = default)
        {
            if (month < 1 || month > 12 || year < 2000 || year > 2100) { year = DateTime.Today.Year; month = DateTime.Today.Month; }
            var res = new AttendanceSummaryDto { Year = year, Month = month };
            if (!await Emp(tenantId).AnyAsync(x => x.Id == employeeId, ct)) return res;

            var from = new DateTime(year, month, 1); var to = from.AddMonths(1);
            var month_ = _context.Attendances.AsNoTracking().Where(a => a.EmployeeId == employeeId && a.Date >= from && a.Date < to);

            var groups = await month_.GroupBy(a => a.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct);
            foreach (var g in groups) res.StatusCounts[g.Status.ToString()] = g.Count;

            var totals = await month_.GroupBy(a => 1).Select(g => new
            {
                Late = g.Count(a => a.IsLate), Hours = g.Sum(a => a.TotalWorkingHours), Ot = g.Sum(a => a.OvertimeHours)
            }).FirstOrDefaultAsync(ct);
            if (totals != null) { res.LateCount = totals.Late; res.TotalWorkingHours = totals.Hours; res.OvertimeHours = totals.Ot; }

            res.Recent = await _context.Attendances.AsNoTracking().Where(a => a.EmployeeId == employeeId)
                .OrderByDescending(a => a.Date).Take(10)
                .Select(a => new AttendanceRowDto { Date = a.Date, Status = a.Status.ToString(), FirstIn = a.FirstIn, LastOut = a.LastOut, Hours = a.TotalWorkingHours, IsLate = a.IsLate })
                .ToListAsync(ct);

            res.Leaves = await _context.LeaveApplications.AsNoTracking()
                .Where(l => l.EmployeeId == employeeId && l.Status == ApprovalStatus.Approved)
                .OrderByDescending(l => l.FromDate).Take(10)
                .Select(l => new LeaveRowDto { LeaveType = l.LeaveType.Name, FromDate = l.FromDate, ToDate = l.ToDate, Days = l.TotalDays, Reason = l.Reason })
                .ToListAsync(ct);
            return res;
        }

        // ------------------------------------------------------------------ payroll

        public async Task<PayrollSummaryDto> GetPayrollAsync(string employeeId, string? tenantId, CancellationToken ct = default)
        {
            var res = new PayrollSummaryDto();
            if (!await Emp(tenantId).AnyAsync(x => x.Id == employeeId, ct)) return res;
            var today = DateTime.Today;

            var structures = _context.SalaryStructures.AsNoTracking().Where(s => s.EmployeeId == employeeId);
            var current = await structures.Where(s => s.EffectiveFrom <= today && (s.EffectiveTo == null || s.EffectiveTo >= today))
                .OrderByDescending(s => s.EffectiveFrom)
                .Select(s => new { s.Id, s.EffectiveFrom, s.EffectiveTo, Template = s.SourceTemplate != null ? s.SourceTemplate.Name : null, s.SourceTemplateVersion })
                .FirstOrDefaultAsync(ct);

            if (current != null)
            {
                res.HasStructure = true; res.EffectiveFrom = current.EffectiveFrom; res.EffectiveTo = current.EffectiveTo;
                res.TemplateName = current.Template; res.TemplateVersion = current.SourceTemplateVersion;
                res.Components = await _context.SalaryDetails.AsNoTracking().Where(d => d.SalaryStructureId == current.Id)
                    .Select(d => new PayrollComponentDto { Name = d.SalaryComponent.Name, IsEarning = d.SalaryComponent.ComponentType == SalaryComponentType.Earning, Amount = d.Amount })
                    .OrderByDescending(c => c.IsEarning).ThenBy(c => c.Name).ToListAsync(ct);
                res.MonthlyEarnings = res.Components.Where(c => c.IsEarning).Sum(c => c.Amount);
                res.MonthlyDeductions = res.Components.Where(c => !c.IsEarning).Sum(c => c.Amount);
                res.AnnualGross = res.MonthlyEarnings * 12;
            }

            res.History = await structures.OrderByDescending(s => s.EffectiveFrom).Take(5)
                .Select(s => new PayrollStructureHistoryDto { EffectiveFrom = s.EffectiveFrom, EffectiveTo = s.EffectiveTo, Template = s.SourceTemplate != null ? s.SourceTemplate.Name : null, Remarks = s.AssignmentRemarks })
                .ToListAsync(ct);

            res.RecentPayrolls = await _context.Payrolls.AsNoTracking().Where(p => p.EmployeeId == employeeId)
                .OrderByDescending(p => p.SalaryYear).ThenByDescending(p => p.SalaryMonth).Take(3)
                .Select(p => new PayrollRunDto { Year = p.SalaryYear, Month = p.SalaryMonth, Gross = p.GrossSalary, Net = p.NetSalary, Status = p.Status })
                .ToListAsync(ct);
            return res;
        }

        // ------------------------------------------------------------------ history

        public async Task<List<ProfileHistoryItemDto>> GetHistoryAsync(string employeeId, string? tenantId, int take = 100, CancellationToken ct = default)
        {
            take = Math.Clamp(take, 1, 300);
            var emp = await Emp(tenantId).AsNoTracking().Where(x => x.Id == employeeId)
                .Select(x => new { x.JoiningDate, x.ConfirmationDate, x.RelievingDate, x.CreatedOn, x.CreatedBy }).FirstOrDefaultAsync(ct);
            var items = new List<ProfileHistoryItemDto>();
            if (emp == null) return items;

            items.Add(new() { Date = emp.JoiningDate, Category = "Employment", Action = "Joined" });
            if (emp.ConfirmationDate.HasValue) items.Add(new() { Date = emp.ConfirmationDate.Value, Category = "Employment", Action = "Confirmed" });
            if (emp.RelievingDate.HasValue) items.Add(new() { Date = emp.RelievingDate.Value, Category = "Employment", Action = "Relieved" });
            items.Add(new() { Date = emp.CreatedOn, Category = "Record", Action = "Employee record created", By = emp.CreatedBy });

            items.AddRange(await _context.EmployeeProfileAuditLogs.AsNoTracking().Where(a => a.EmployeeId == employeeId)
                .OrderByDescending(a => a.PerformedOn).Take(take)
                .Select(a => new ProfileHistoryItemDto { Date = a.PerformedOn, Category = "Profile", Action = a.Action + (a.Field != null ? " - " + a.Field : ""),
                    Details = a.OldValue == null && a.NewValue == null ? null : (a.OldValue ?? "-") + " → " + (a.NewValue ?? "-"), By = a.PerformedBy }).ToListAsync(ct));

            items.AddRange(await _context.EmployeeDocumentAuditLogs.AsNoTracking().Where(a => a.EmployeeId == employeeId && a.Action != "Viewed")
                .OrderByDescending(a => a.PerformedOn).Take(take)
                .Select(a => new ProfileHistoryItemDto { Date = a.PerformedOn, Category = "Documents", Action = a.Action, Details = a.Details ?? a.NewValue, By = a.PerformedBy }).ToListAsync(ct));

            items.AddRange(await _context.EmployeeStatutoryAuditLogs.AsNoTracking().Where(a => a.EmployeeId == employeeId)
                .OrderByDescending(a => a.PerformedOn).Take(take)
                .Select(a => new ProfileHistoryItemDto { Date = a.PerformedOn, Category = "Statutory", Action = a.Action, Details = a.Details, By = a.PerformedBy }).ToListAsync(ct));

            items.AddRange(await _context.EmployeeTransfers.AsNoTracking().Where(t => t.EmployeeId == employeeId)
                .OrderByDescending(t => t.EffectiveDate).Take(take)
                .Select(t => new ProfileHistoryItemDto { Date = t.EffectiveDate, Category = "Transfer", Action = "Transfer " + t.Status, Details = t.Reason, By = t.MakerId }).ToListAsync(ct));

            items.AddRange(await _context.ProbationConfirmations.AsNoTracking().Where(p => p.EmployeeId == employeeId)
                .OrderByDescending(p => p.MakerActionOn).Take(take)
                .Select(p => new ProfileHistoryItemDto { Date = p.MakerActionOn, Category = "Probation", Action = "Probation review " + p.Status, Details = p.MakerRemarks, By = p.MakerId }).ToListAsync(ct));

            items.AddRange(await _context.RejoiningHistories.AsNoTracking().Where(r => r.EmployeeId == employeeId)
                .OrderByDescending(r => r.ProcessedOn).Take(take)
                .Select(r => new ProfileHistoryItemDto { Date = r.ProcessedOn, Category = "Rejoining", Action = "Rejoined", Details = r.Reason, By = r.ProcessedByUserId }).ToListAsync(ct));

            // user ids -> user names (one small query for the distinct ids shown)
            var ids = items.Select(i => i.By).Where(b => !string.IsNullOrEmpty(b)).Distinct().Take(200).ToList();
            if (ids.Count > 0)
            {
                var names = await _context.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.Username }).ToListAsync(ct);
                var map = names.ToDictionary(n => n.Id, n => n.Username);
                foreach (var i in items) if (i.By != null && map.TryGetValue(i.By, out var n)) i.By = n;
            }
            return items.OrderByDescending(i => i.Date).Take(take).ToList();
        }
    }
}
