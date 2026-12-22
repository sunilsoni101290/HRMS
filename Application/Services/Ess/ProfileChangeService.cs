using System.Text.RegularExpressions;
using Application.DTOs.EmployeeProfile;
using Application.DTOs.Ess;
using Application.Interfaces.EmployeeInterface;
using Application.Interfaces.Ess;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Ess
{
    /// <summary>
    /// Employee Self Service - profile + profile change requests.
    /// Rules: the employee is always resolved from the signed-in user (never a parameter); nothing is written to the profile
    /// until HR approves; the approver can never be the requester; applying a change reuses the existing
    /// <see cref="IEmployeeProfileService"/> save methods so validation and the profile audit trail stay in one place.
    /// </summary>
    public class ProfileChangeService : IProfileChangeService
    {
        private static readonly Regex Mobile = new(@"^[+]?[0-9][0-9 \-]{7,14}$", RegexOptions.Compiled);
        private static readonly Regex Email = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
        private static readonly string[] BloodGroups = { "A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-" };

        // key -> (category, label, max length)
        private static readonly Dictionary<string, (string Cat, string Label, int Max)> Catalog = new(StringComparer.OrdinalIgnoreCase)
        {
            ["fatherName"] = (ProfileChangeCategory.Personal, "Father's Name", 100),
            ["motherName"] = (ProfileChangeCategory.Personal, "Mother's Name", 100),
            ["category"] = (ProfileChangeCategory.Personal, "Category", 30),
            ["bloodGroup"] = (ProfileChangeCategory.Personal, "Blood Group", 5),
            ["religion"] = (ProfileChangeCategory.Personal, "Religion", 50),
            ["languages"] = (ProfileChangeCategory.Personal, "Languages", 200),
            ["alternateMobile"] = (ProfileChangeCategory.Contact, "Alternate Mobile", 20),
            ["personalEmail"] = (ProfileChangeCategory.Contact, "Personal Email", 150),
            ["currentAddress"] = (ProfileChangeCategory.Contact, "Current Address", 500),
            ["permanentAddress"] = (ProfileChangeCategory.Contact, "Permanent Address", 500),
            ["city"] = (ProfileChangeCategory.Contact, "City", 100),
            ["state"] = (ProfileChangeCategory.Contact, "State", 100),
        };

        private readonly ApplicationDbContext _db;
        private readonly IEmployeeProfileService _profile;

        public ProfileChangeService(ApplicationDbContext db, IEmployeeProfileService profile) { _db = db; _profile = profile; }

        private static string? Clean(string? v) { v = v?.Trim(); return string.IsNullOrEmpty(v) ? null : v; }

        public async Task<string?> ResolveEmployeeIdAsync(string userId, CancellationToken ct = default)
            => await _db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.EmployeeId).FirstOrDefaultAsync(ct);

        private async Task<string> RequireEmployeeAsync(string userId, CancellationToken ct)
        {
            var id = await ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("Your login is not linked to an employee record. Please contact HR.");
            return id;
        }

        private static string? Get(ProfilePersonalDto p, ProfileContactDto c, string key) => key.ToLowerInvariant() switch
        {
            "fathername" => p.FatherName, "mothername" => p.MotherName, "category" => p.Category, "bloodgroup" => p.BloodGroup,
            "religion" => p.Religion, "languages" => p.Languages,
            "alternatemobile" => c.AlternateMobile, "personalemail" => c.PersonalEmail, "currentaddress" => c.CurrentAddress,
            "permanentaddress" => c.PermanentAddress, "city" => c.City, "state" => c.State, _ => null
        };

        // ---------------------------------------------------------------- employee side
        public async Task<EssProfileDto> MyProfileAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var empId = await ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return new EssProfileDto { HasEmployee = false };

            var dto = new EssProfileDto { HasEmployee = true, Summary = await _profile.GetSummaryAsync(empId, tenantId, ct) };
            if (dto.Summary == null) return new EssProfileDto { HasEmployee = false };
            var x = await _profile.GetExtrasAsync(empId, tenantId, false, ct);
            if (x != null) { dto.Personal = x.Personal; dto.Contact = x.Contact; }
            dto.Kyc = await _profile.GetKycAsync(empId, tenantId, ct);   // masked numbers only

            var pend = await _db.EmployeeProfileChangeRequests.AsNoTracking()
                .Where(r => r.EmployeeId == empId && r.Status == ProfileChangeStatus.Pending && !r.IsDeleted)
                .Select(r => r.Category).ToListAsync(ct);
            dto.PendingPersonal = pend.Contains(ProfileChangeCategory.Personal);
            dto.PendingContact = pend.Contains(ProfileChangeCategory.Contact);
            dto.PendingRequests = pend.Count;

            var today = DateTime.Today; var soon = today.AddDays(30);
            var docs = await _db.EmployeeDocuments.AsNoTracking().Where(d => d.EmployeeId == empId && !d.IsDeleted)
                .Select(d => d.ExpiryDate).ToListAsync(ct);
            dto.DocumentCount = docs.Count;
            dto.DocumentsExpiring = docs.Count(e => e.HasValue && e.Value.Date <= soon);
            return dto;
        }

        public async Task<EssResult> SubmitAsync(string userId, string tenantId, ProfileChangeSubmit req, CancellationToken ct = default)
        {
            var empId = await RequireEmployeeAsync(userId, ct);
            if (!ProfileChangeCategory.All.Contains(req.Category)) throw new InvalidOperationException("Unknown change category.");
            if (await _db.EmployeeProfileChangeRequests.AnyAsync(r => r.EmployeeId == empId && r.Category == req.Category
                    && r.Status == ProfileChangeStatus.Pending && !r.IsDeleted, ct))
                throw new InvalidOperationException($"You already have a pending {req.Category.ToLowerInvariant()} change request. Cancel it or wait for HR to review it.");

            var ex = await _profile.GetExtrasAsync(empId, tenantId, false, ct) ?? new ProfileExtrasDto();
            var items = new List<EmployeeProfileChangeItem>();
            foreach (var (key, raw) in req.Fields)
            {
                if (!Catalog.TryGetValue(key, out var meta)) throw new InvalidOperationException($"'{key}' cannot be changed from self service.");
                if (meta.Cat != req.Category) throw new InvalidOperationException($"'{meta.Label}' does not belong to the {req.Category} category.");
                var nv = Clean(raw); var old = Clean(Get(ex.Personal, ex.Contact, key));
                if (string.Equals(nv ?? "", old ?? "", StringComparison.Ordinal)) continue;     // unchanged field
                Validate(key, meta.Label, meta.Max, ref nv);
                items.Add(new EmployeeProfileChangeItem
                {
                    Id = IDManager.GetNewId(new EmployeeProfileChangeItem()), TenantId = tenantId, FieldKey = Canon(key),
                    FieldLabel = meta.Label, OldValue = old, NewValue = nv, CreatedOn = DateTime.UtcNow, CreatedBy = userId
                });
            }
            if (items.Count == 0) throw new InvalidOperationException("Nothing to submit - none of the values were changed.");

            var today = DateTime.UtcNow.Date;
            var seq = await _db.EmployeeProfileChangeRequests.IgnoreQueryFilters().CountAsync(r => r.TenantId == tenantId && r.SubmittedOn >= today, ct) + 1;
            var h = new EmployeeProfileChangeRequest
            {
                Id = IDManager.GetNewId(new EmployeeProfileChangeRequest()), TenantId = tenantId, EmployeeId = empId,
                RequestNo = $"EPC-{DateTime.UtcNow:yyyyMMdd}-{seq:0000}", Category = req.Category, Reason = Clean(req.Reason),
                Status = ProfileChangeStatus.Pending, SubmittedOn = DateTime.UtcNow, CreatedOn = DateTime.UtcNow, CreatedBy = userId
            };
            foreach (var i in items) { i.RequestId = h.Id; h.Items.Add(i); }
            _db.EmployeeProfileChangeRequests.Add(h);
            await _db.SaveChangesAsync(ct);
            return new EssResult { Id = h.Id, Message = $"Request {h.RequestNo} submitted to HR for approval." };
        }

        private static string Canon(string key) => Catalog.Keys.First(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));

        private static void Validate(string key, string label, int max, ref string? v)
        {
            if (v == null) return;
            if (v.Length > max) throw new InvalidOperationException($"{label} is too long (max {max}).");
            switch (key.ToLowerInvariant())
            {
                case "bloodgroup":
                    v = v.ToUpperInvariant();
                    if (!BloodGroups.Contains(v)) throw new InvalidOperationException("Blood group must be one of A+, A-, B+, B-, AB+, AB-, O+, O-.");
                    break;
                case "alternatemobile": if (!Mobile.IsMatch(v)) throw new InvalidOperationException("Alternate mobile number is not valid."); break;
                case "personalemail": if (!Email.IsMatch(v)) throw new InvalidOperationException("Personal e-mail is not valid."); break;
            }
        }

        public async Task<ProfileChangePage> MyRequestsAsync(string userId, string tenantId, ProfileChangeQuery q, CancellationToken ct = default)
        {
            var empId = await RequireEmployeeAsync(userId, ct);
            return await PageAsync(_db.EmployeeProfileChangeRequests.AsNoTracking().Where(r => r.EmployeeId == empId && !r.IsDeleted), q, ct);
        }

        public async Task<ProfileChangeDetailDto?> MyRequestAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            var empId = await RequireEmployeeAsync(userId, ct);
            var d = await DetailAsync(r => r.Id == id && r.EmployeeId == empId, ct);   // own record only - someone else's id simply returns null
            if (d != null) { d.IsOwn = true; d.CanReview = false; }
            return d;
        }

        public async Task<EssResult> CancelAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            var empId = await RequireEmployeeAsync(userId, ct);
            var r = await _db.EmployeeProfileChangeRequests.FirstOrDefaultAsync(x => x.Id == id && x.EmployeeId == empId && !x.IsDeleted, ct)
                ?? throw new InvalidOperationException("Request not found.");
            if (r.Status != ProfileChangeStatus.Pending) throw new InvalidOperationException("Only a pending request can be cancelled.");
            r.Status = ProfileChangeStatus.Cancelled; r.ModifiedOn = DateTime.UtcNow; r.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return new EssResult { Id = id, Message = $"Request {r.RequestNo} cancelled." };
        }

        // ---------------------------------------------------------------- HR side
        public Task<ProfileChangePage> ListAsync(string tenantId, ProfileChangeQuery q, CancellationToken ct = default)
            => PageAsync(_db.EmployeeProfileChangeRequests.AsNoTracking().Where(r => r.TenantId == tenantId && !r.IsDeleted), q, ct);

        public async Task<ProfileChangeDetailDto?> GetAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            var me = await ResolveEmployeeIdAsync(userId, ct);
            var d = await DetailAsync(r => r.Id == id && r.TenantId == tenantId, ct);
            if (d != null) { d.IsOwn = me != null && d.EmployeeId == me; d.CanReview = d.Status == ProfileChangeStatus.Pending && !d.IsOwn; }
            return d;
        }

        public async Task<EssResult> ReviewAsync(string userId, string tenantId, string id, ProfileChangeReview rv, CancellationToken ct = default)
        {
            var r = await _db.EmployeeProfileChangeRequests.Include(x => x.Items)
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && !x.IsDeleted, ct) ?? throw new InvalidOperationException("Request not found.");
            if (r.Status != ProfileChangeStatus.Pending) throw new InvalidOperationException($"This request is already {r.Status.ToLowerInvariant()}.");
            var me = await ResolveEmployeeIdAsync(userId, ct);
            if (me != null && me == r.EmployeeId) throw new InvalidOperationException("You cannot approve or reject your own change request.");
            var remarks = Clean(rv.Remarks);
            if (!rv.Approve && remarks == null) throw new InvalidOperationException("Please enter a reason for rejecting the request.");

            if (rv.Approve)
            {
                var ex = await _profile.GetExtrasAsync(r.EmployeeId, tenantId, false, ct) ?? new ProfileExtrasDto();
                var p = ex.Personal; var c = ex.Contact;
                foreach (var i in r.Items.Where(i => !i.IsDeleted))
                    switch (i.FieldKey.ToLowerInvariant())
                    {
                        case "fathername": p.FatherName = i.NewValue; break;
                        case "mothername": p.MotherName = i.NewValue; break;
                        case "category": p.Category = i.NewValue; break;
                        case "bloodgroup": p.BloodGroup = i.NewValue; break;
                        case "religion": p.Religion = i.NewValue; break;
                        case "languages": p.Languages = i.NewValue; break;
                        case "alternatemobile": c.AlternateMobile = i.NewValue; break;
                        case "personalemail": c.PersonalEmail = i.NewValue; break;
                        case "currentaddress": c.CurrentAddress = i.NewValue; break;
                        case "permanentaddress": c.PermanentAddress = i.NewValue; break;
                        case "city": c.City = i.NewValue; break;
                        case "state": c.State = i.NewValue; break;
                    }
                // existing save methods validate and write the profile audit trail
                if (r.Category == ProfileChangeCategory.Personal) await _profile.SavePersonalAsync(r.EmployeeId, p, tenantId, userId, ct);
                else await _profile.SaveContactAsync(r.EmployeeId, c, tenantId, userId, ct);
            }

            r.Status = rv.Approve ? ProfileChangeStatus.Approved : ProfileChangeStatus.Rejected;
            r.ReviewedByUserId = userId; r.ReviewedOn = DateTime.UtcNow; r.ReviewRemarks = remarks; r.ModifiedOn = DateTime.UtcNow; r.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return new EssResult { Id = id, Message = $"Request {r.RequestNo} {(rv.Approve ? "approved and applied to the profile" : "rejected")}." };
        }

        // ---------------------------------------------------------------- helpers
        private async Task<ProfileChangePage> PageAsync(IQueryable<EmployeeProfileChangeRequest> src, ProfileChangeQuery q, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(q.Status)) src = src.Where(r => r.Status == q.Status);
            if (!string.IsNullOrWhiteSpace(q.Category)) src = src.Where(r => r.Category == q.Category);
            if (!string.IsNullOrWhiteSpace(q.Search))
            {
                var s = q.Search.Trim();
                src = src.Where(r => r.RequestNo.Contains(s) || r.Employee!.EmployeeCode.Contains(s) || r.Employee.FirstName.Contains(s) || (r.Employee.LastName != null && r.Employee.LastName.Contains(s)));
            }
            var page = Math.Max(1, q.Page); var size = Math.Clamp(q.PageSize, 5, 100);
            var total = await src.CountAsync(ct);
            var rows = await src.OrderByDescending(r => r.SubmittedOn).Skip((page - 1) * size).Take(size)
                .Select(r => new ProfileChangeListItem
                {
                    Id = r.Id, RequestNo = r.RequestNo, EmployeeId = r.EmployeeId, EmployeeCode = r.Employee!.EmployeeCode,
                    EmployeeName = (r.Employee.FirstName + " " + (r.Employee.LastName ?? "")).Trim(),
                    Department = r.Employee.Department != null ? r.Employee.Department.Name : null,
                    Category = r.Category, Status = r.Status, FieldCount = r.Items.Count(i => !i.IsDeleted), SubmittedOn = r.SubmittedOn, ReviewedOn = r.ReviewedOn
                }).ToListAsync(ct);
            return new ProfileChangePage { Items = rows, Total = total, Page = page, PageSize = size };
        }

        private async Task<ProfileChangeDetailDto?> DetailAsync(System.Linq.Expressions.Expression<Func<EmployeeProfileChangeRequest, bool>> where, CancellationToken ct)
            => await _db.EmployeeProfileChangeRequests.AsNoTracking().Where(where).Where(r => !r.IsDeleted)
                .Select(r => new ProfileChangeDetailDto
                {
                    Id = r.Id, RequestNo = r.RequestNo, EmployeeId = r.EmployeeId, EmployeeCode = r.Employee!.EmployeeCode,
                    EmployeeName = (r.Employee.FirstName + " " + (r.Employee.LastName ?? "")).Trim(),
                    Department = r.Employee.Department != null ? r.Employee.Department.Name : null,
                    Category = r.Category, Status = r.Status, SubmittedOn = r.SubmittedOn, ReviewedOn = r.ReviewedOn,
                    Reason = r.Reason, ReviewRemarks = r.ReviewRemarks, FieldCount = r.Items.Count(i => !i.IsDeleted),
                    Items = r.Items.Where(i => !i.IsDeleted).OrderBy(i => i.CreatedOn)
                        .Select(i => new ProfileChangeItemDto { FieldKey = i.FieldKey, FieldLabel = i.FieldLabel, OldValue = i.OldValue, NewValue = i.NewValue }).ToList()
                }).FirstOrDefaultAsync(ct);
    }
}
