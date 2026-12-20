using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>
    /// Trainee Self Service Portal - Phase 2: My Profile, program catalog and enrollment requests.
    /// The trainee id is supplied by the controller from the login mapping, never from the browser; every query is tenant scoped.
    /// A request never enrols anybody - HR approval runs the normal batch enrolment rules.
    /// </summary>
    public class TraineeSelfService : ITraineeSelfService
    {
        private static readonly string[] EnrollableStatuses = { TraineeStatus.Registered, TraineeStatus.InTraining, TraineeStatus.Extended };
        private static readonly Regex PhoneRx = new(@"^\+?[0-9][0-9 \-]{7,18}$", RegexOptions.Compiled);
        private static readonly Regex EmailRx = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

        private readonly ApplicationDbContext _db;
        public TraineeSelfService(ApplicationDbContext db) { _db = db; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<Trainee> TraineeAsync(string traineeId, string tenantId, bool track, CancellationToken ct)
        {
            var q = track ? _db.Trainees : _db.Trainees.AsNoTracking();
            return await q.FirstOrDefaultAsync(x => x.Id == traineeId && x.TenantId == tenantId, ct) ?? throw Err("Trainee record not found.");
        }

        // ------------------------------------------------------------------ profile
        public async Task<TraineeProfileFullDto> ProfileAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            var t = await TraineeAsync(traineeId, tenantId, false, ct);
            var p = new TraineeProfileFullDto
            {
                TraineeCode = t.TraineeCode, FullName = t.FullName, Gender = t.Gender, DateOfBirth = t.DateOfBirth, Mobile = t.Mobile, Email = t.Email,
                Address = t.Address, EmergencyContactName = t.EmergencyContactName, EmergencyContactPhone = t.EmergencyContactPhone,
                EmergencyContactRelation = t.EmergencyContactRelation, LegalClassification = t.LegalClassification, JoiningDate = t.JoiningDate,
                TrainingStartDate = t.TrainingStartDate, ExpectedEndDate = t.ExpectedEndDate, Status = t.Status
            };
            p.Category = await _db.TrainingCategories.AsNoTracking().Where(x => x.Id == t.TrainingCategoryId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.TrainingTypeId != null) p.TrainingType = await _db.TrainingTypes.AsNoTracking().Where(x => x.Id == t.TrainingTypeId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.BranchId != null) p.Branch = await _db.Branches.AsNoTracking().Where(x => x.Id == t.BranchId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.DepartmentId != null) p.Department = await _db.Departments.AsNoTracking().Where(x => x.Id == t.DepartmentId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.DesignationId != null) p.Designation = await _db.Designations.AsNoTracking().Where(x => x.Id == t.DesignationId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.AssignedTrainerId != null) p.Trainer = await _db.TrainingTrainers.AsNoTracking().Where(x => x.Id == t.AssignedTrainerId).Select(x => x.Name).FirstOrDefaultAsync(ct);

            p.Education = await _db.TraineeEducations.AsNoTracking().Where(x => x.TenantId == tenantId && x.TraineeId == traineeId)
                .OrderByDescending(x => x.PassingYear)
                .Select(x => new TraineeProfileEducationDto { Qualification = x.Qualification, Institute = x.Institute, UniversityBoard = x.UniversityBoard, PassingYear = x.PassingYear, Percentage = x.Percentage, Specialization = x.Specialization })
                .ToListAsync(ct);
            // documents: names only - the stored path is never sent to the browser
            p.Documents = await _db.TraineeDocuments.AsNoTracking().Where(x => x.TenantId == tenantId && x.TraineeId == traineeId)
                .OrderByDescending(x => x.CreatedOn)
                .Select(x => new TraineeProfileDocumentDto { DocumentType = x.DocumentType, FileName = x.FileName, UploadedOn = x.CreatedOn })
                .ToListAsync(ct);
            return p;
        }

        public async Task UpdateProfileAsync(string traineeId, string tenantId, string userId, TraineeProfileUpdateRequest req, CancellationToken ct = default)
        {
            if (req == null) throw Err("Nothing to update.");
            string? Clean(string? s, int max, string label)
            {
                var v = string.IsNullOrWhiteSpace(s) ? null : s.Trim();
                if (v != null && v.Length > max) throw Err($"{label} is too long (maximum {max} characters).");
                return v;
            }
            var mobile = Clean(req.Mobile, 20, "Mobile");
            var email = Clean(req.Email, 150, "Email");
            var address = Clean(req.Address, 500, "Address");
            var ecName = Clean(req.EmergencyContactName, 150, "Emergency contact name");
            var ecPhone = Clean(req.EmergencyContactPhone, 20, "Emergency contact phone");
            var ecRel = Clean(req.EmergencyContactRelation, 50, "Emergency contact relation");
            if (mobile != null && !PhoneRx.IsMatch(mobile)) throw Err("Enter a valid mobile number.");
            if (ecPhone != null && !PhoneRx.IsMatch(ecPhone)) throw Err("Enter a valid emergency contact phone number.");
            if (email != null && !EmailRx.IsMatch(email)) throw Err("Enter a valid email address.");

            var t = await TraineeAsync(traineeId, tenantId, true, ct);
            var changed = new List<string>();
            void Set(string label, string? oldV, string? newV, Action<string?> apply) { if (!string.Equals(oldV ?? "", newV ?? "", StringComparison.Ordinal)) { apply(newV); changed.Add(label); } }
            Set("Mobile", t.Mobile, mobile, v => t.Mobile = v);
            Set("Email", t.Email, email, v => t.Email = v);
            Set("Address", t.Address, address, v => t.Address = v);
            Set("Emergency contact name", t.EmergencyContactName, ecName, v => t.EmergencyContactName = v);
            Set("Emergency contact phone", t.EmergencyContactPhone, ecPhone, v => t.EmergencyContactPhone = v);
            Set("Emergency contact relation", t.EmergencyContactRelation, ecRel, v => t.EmergencyContactRelation = v);
            if (changed.Count == 0) return;
            t.ModifiedBy = userId; t.ModifiedOn = DateTime.UtcNow;
            Audit(tenantId, userId, "Trainee", traineeId, "ProfileUpdated", "Trainee updated own contact details: " + string.Join(", ", changed));
            await _db.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ catalog
        public async Task<List<CatalogProgramDto>> CatalogAsync(string traineeId, string tenantId, string? search, CancellationToken ct = default)
        {
            var t = await TraineeAsync(traineeId, tenantId, false, ct);
            var today = DateTime.Today;

            var pq = _db.TrainingPrograms.AsNoTracking().Where(p => p.TenantId == tenantId && p.Status == TrainingProgramStatus.Active);
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); pq = pq.Where(p => p.Name.Contains(s) || p.Code.Contains(s)); }
            var programs = await pq.OrderBy(p => p.Name).Take(300).ToListAsync(ct);
            var programIds = programs.Select(p => p.Id).ToList();

            var bq = _db.TrainingBatches.AsNoTracking().Where(b => b.TenantId == tenantId && programIds.Contains(b.TrainingProgramId)
                && (b.Status == TrainingBatchStatus.Planned || b.Status == TrainingBatchStatus.Ongoing) && b.EndDate >= today);
            if (t.BranchId != null) { var br = t.BranchId; bq = bq.Where(b => b.BranchId == br); }
            var batches = await bq.OrderBy(b => b.StartDate).ToListAsync(ct);
            var batchIds = batches.Select(b => b.Id).ToList();

            var enrolledCounts = (await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenantId && batchIds.Contains(x.TrainingBatchId) && x.Status == "Enrolled")
                .GroupBy(x => x.TrainingBatchId).Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Id, x => x.N);

            // my own enrolments (any active batch, used for the date-clash rule) and my latest request per batch
            var mine = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenantId && x.TraineeId == traineeId && x.Status == "Enrolled"
                    && (x.TrainingBatch!.Status == TrainingBatchStatus.Planned || x.TrainingBatch.Status == TrainingBatchStatus.Ongoing))
                .Select(x => new { x.TrainingBatchId, x.TrainingBatch!.Code, x.TrainingBatch.StartDate, x.TrainingBatch.EndDate }).ToListAsync(ct);
            var myReqs = (await _db.TraineeEnrollmentRequests.AsNoTracking().Where(r => r.TenantId == tenantId && r.TraineeId == traineeId && batchIds.Contains(r.TrainingBatchId))
                .OrderByDescending(r => r.RequestedOn).Select(r => new { r.TrainingBatchId, r.Status }).ToListAsync(ct))
                .GroupBy(r => r.TrainingBatchId).ToDictionary(g => g.Key, g => g.First().Status);

            var trainerNames = await _db.TrainingTrainers.AsNoTracking().Where(x => x.TenantId == tenantId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var locNames = await _db.TrainingLocations.AsNoTracking().Where(x => x.TenantId == tenantId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var branchNames = await _db.Branches.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var catNames = await _db.TrainingCategories.AsNoTracking().Where(x => x.TenantId == tenantId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var typeNames = await _db.TrainingTypes.AsNoTracking().Where(x => x.TenantId == tenantId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var skills = (await _db.TrainingProgramSkills.AsNoTracking().Where(x => x.TenantId == tenantId && programIds.Contains(x.TrainingProgramId))
                    .Select(x => new { x.TrainingProgramId, Name = x.TrainingSkill!.Name }).ToListAsync(ct))
                .GroupBy(x => x.TrainingProgramId).ToDictionary(g => g.Key, g => g.Select(x => x.Name).OrderBy(x => x).ToList());

            bool statusOk = EnrollableStatuses.Contains(t.Status);
            var result = new List<CatalogProgramDto>();
            foreach (var p in programs)
            {
                var dto = new CatalogProgramDto
                {
                    ProgramId = p.Id, Code = p.Code, Name = p.Name, Description = p.Description, Objectives = p.Objectives, DurationDays = p.DurationDays,
                    TotalHours = p.TotalHours, PassPercentage = p.PassPercentage, MinAttendancePercentage = p.MinAttendancePercentage, RequirePractical = p.RequirePractical,
                    Category = catNames.GetValueOrDefault(p.TrainingCategoryId), TrainingType = p.TrainingTypeId == null ? null : typeNames.GetValueOrDefault(p.TrainingTypeId),
                    Skills = skills.GetValueOrDefault(p.Id) ?? new List<string>()
                };
                foreach (var b in batches.Where(x => x.TrainingProgramId == p.Id))
                {
                    int seats = Math.Max(0, b.Capacity - enrolledCounts.GetValueOrDefault(b.Id));
                    var bd = new CatalogBatchDto
                    {
                        BatchId = b.Id, Code = b.Code, Name = b.Name, StartDate = b.StartDate, EndDate = b.EndDate, Capacity = b.Capacity, SeatsLeft = seats, Status = b.Status,
                        Branch = branchNames.GetValueOrDefault(b.BranchId), Location = b.TrainingLocationId == null ? null : locNames.GetValueOrDefault(b.TrainingLocationId),
                        Trainer = b.TrainerId == null ? null : trainerNames.GetValueOrDefault(b.TrainerId)
                    };
                    if (mine.Any(m => m.TrainingBatchId == b.Id)) { bd.MyState = "Enrolled"; bd.BlockedReason = "You are enrolled in this batch."; }
                    else if (myReqs.GetValueOrDefault(b.Id) == EnrollmentRequestStatus.Pending) { bd.MyState = "Pending"; bd.BlockedReason = "Your request is waiting for HR approval."; }
                    else
                    {
                        if (myReqs.GetValueOrDefault(b.Id) == EnrollmentRequestStatus.Rejected) bd.MyState = "Rejected";
                        var clash = mine.FirstOrDefault(m => m.StartDate <= b.EndDate && m.EndDate >= b.StartDate);
                        if (!statusOk) bd.BlockedReason = $"Your status ({t.Status}) does not allow enrolment.";
                        else if (seats <= 0) bd.BlockedReason = "No seats left in this batch.";
                        else if (clash != null) bd.BlockedReason = $"Overlaps with your batch {clash.Code}.";
                        else bd.CanRequest = true;
                    }
                    dto.Batches.Add(bd);
                }
                result.Add(dto);
            }
            return result;
        }

        // ------------------------------------------------------------------ requests
        public async Task<string> RequestEnrollmentAsync(string traineeId, string tenantId, string userId, EnrollmentRequestCreate req, CancellationToken ct = default)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.BatchId)) throw Err("Select a batch.");
            var remarks = string.IsNullOrWhiteSpace(req.Remarks) ? null : req.Remarks.Trim();
            if (remarks != null && remarks.Length > 500) throw Err("Remarks are too long (maximum 500 characters).");

            var t = await TraineeAsync(traineeId, tenantId, false, ct);
            if (!EnrollableStatuses.Contains(t.Status)) throw Err($"Your status is '{t.Status}', so you cannot request enrolment.");
            var b = await _db.TrainingBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.BatchId && x.TenantId == tenantId, ct) ?? throw Err("Batch not found.");
            if ((b.Status != TrainingBatchStatus.Planned && b.Status != TrainingBatchStatus.Ongoing) || b.EndDate < DateTime.Today) throw Err("This batch is not open for enrolment.");
            if (t.BranchId != null && b.BranchId != t.BranchId) throw Err("This batch belongs to a different branch.");

            if (await _db.TrainingBatchTrainees.AnyAsync(x => x.TenantId == tenantId && x.TrainingBatchId == b.Id && x.TraineeId == traineeId && x.Status == "Enrolled", ct)) throw Err("You are already enrolled in this batch.");
            if (await _db.TraineeEnrollmentRequests.AnyAsync(x => x.TenantId == tenantId && x.TrainingBatchId == b.Id && x.TraineeId == traineeId && x.Status == EnrollmentRequestStatus.Pending, ct)) throw Err("You already have a pending request for this batch.");

            int enrolled = await _db.TrainingBatchTrainees.CountAsync(x => x.TenantId == tenantId && x.TrainingBatchId == b.Id && x.Status == "Enrolled", ct);
            if (enrolled >= b.Capacity) throw Err("No seats left in this batch.");

            var clash = await _db.TrainingBatchTrainees.Where(x => x.TenantId == tenantId && x.TraineeId == traineeId && x.Status == "Enrolled" && x.TrainingBatchId != b.Id
                    && (x.TrainingBatch!.Status == TrainingBatchStatus.Planned || x.TrainingBatch.Status == TrainingBatchStatus.Ongoing)
                    && x.TrainingBatch.StartDate <= b.EndDate && x.TrainingBatch.EndDate >= b.StartDate)
                .Select(x => x.TrainingBatch!.Code).FirstOrDefaultAsync(ct);
            if (clash != null) throw Err($"This batch overlaps with your batch {clash}.");

            var r = new TraineeEnrollmentRequest { Id = new TraineeEnrollmentRequest().GetNewId(), TenantId = tenantId, TraineeId = traineeId, TrainingBatchId = b.Id,
                RequestedOn = DateTime.UtcNow, Status = EnrollmentRequestStatus.Pending, Remarks = remarks, CreatedBy = userId, CreatedOn = DateTime.UtcNow };
            _db.TraineeEnrollmentRequests.Add(r);
            Audit(tenantId, userId, "EnrollmentRequest", r.Id, "Requested", $"{t.TraineeCode} requested enrolment into batch {b.Code}");
            await _db.SaveChangesAsync(ct);
            return r.Id;
        }

        public Task<List<EnrollmentRequestItem>> MyRequestsAsync(string traineeId, string tenantId, CancellationToken ct = default) =>
            EnrollmentRequestQueries.LoadAsync(_db, tenantId, traineeId, null, null, null, ct);

        public async Task CancelRequestAsync(string traineeId, string tenantId, string userId, string requestId, CancellationToken ct = default)
        {
            var r = await _db.TraineeEnrollmentRequests.FirstOrDefaultAsync(x => x.Id == requestId && x.TenantId == tenantId && x.TraineeId == traineeId, ct) ?? throw Err("Request not found.");
            if (r.Status != EnrollmentRequestStatus.Pending) throw Err($"Only a pending request can be cancelled (this one is {r.Status}).");
            r.Status = EnrollmentRequestStatus.Cancelled; r.DecidedOn = DateTime.UtcNow; r.DecidedBy = userId; r.ModifiedBy = userId; r.ModifiedOn = DateTime.UtcNow;
            Audit(tenantId, userId, "EnrollmentRequest", r.Id, "Cancelled", "Trainee cancelled the enrollment request");
            await _db.SaveChangesAsync(ct);
        }

        private void Audit(string tenant, string by, string entityType, string entityId, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            {
                Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = entityType, EntityId = entityId, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });
    }

    /// <summary>Shared read model of enrollment requests (trainee "My requests" and the HR review list).</summary>
    internal static class EnrollmentRequestQueries
    {
        internal static async Task<List<EnrollmentRequestItem>> LoadAsync(ApplicationDbContext db, string tenant, string? traineeId, string? status, string? search, List<string>? branchIds, CancellationToken ct, int take = 500)
        {
            var q = from r in db.TraineeEnrollmentRequests.AsNoTracking()
                    join t in db.Trainees.AsNoTracking() on r.TraineeId equals t.Id
                    join b in db.TrainingBatches.AsNoTracking() on r.TrainingBatchId equals b.Id
                    join p in db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                    where r.TenantId == tenant
                    select new { r, t.TraineeCode, t.FullName, TStatus = t.Status, t.BranchId, Program = p.Name, BCode = b.Code, BName = b.Name, b.StartDate, b.EndDate, b.Capacity };
            if (!string.IsNullOrEmpty(traineeId)) q = q.Where(x => x.r.TraineeId == traineeId);
            if (!string.IsNullOrWhiteSpace(status)) { var s = status.Trim(); q = q.Where(x => x.r.Status == s); }
            if (branchIds != null) q = q.Where(x => x.BranchId != null && branchIds.Contains(x.BranchId));
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); q = q.Where(x => x.TraineeCode.Contains(s) || x.FullName.Contains(s) || x.BCode.Contains(s) || x.Program.Contains(s)); }
            var rows = await q.OrderByDescending(x => x.r.RequestedOn).Take(take).ToListAsync(ct);

            var batchIds = rows.Select(x => x.r.TrainingBatchId).Distinct().ToList();
            var enrolled = (await db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && batchIds.Contains(x.TrainingBatchId) && x.Status == "Enrolled")
                .GroupBy(x => x.TrainingBatchId).Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Id, x => x.N);
            var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);

            return rows.Select(x => new EnrollmentRequestItem
            {
                Id = x.r.Id, TraineeId = x.r.TraineeId, TraineeCode = x.TraineeCode, TraineeName = x.FullName, TraineeStatus = x.TStatus,
                Branch = x.BranchId == null ? null : branchNames.GetValueOrDefault(x.BranchId), ProgramName = x.Program, BatchId = x.r.TrainingBatchId,
                BatchCode = x.BCode, BatchName = x.BName, StartDate = x.StartDate, EndDate = x.EndDate, SeatsLeft = Math.Max(0, x.Capacity - enrolled.GetValueOrDefault(x.r.TrainingBatchId)),
                RequestedOn = x.r.RequestedOn, Status = x.r.Status, Remarks = x.r.Remarks, DecidedOn = x.r.DecidedOn, DecisionRemarks = x.r.DecisionRemarks
            }).ToList();
        }
    }
}
