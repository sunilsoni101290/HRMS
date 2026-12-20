using Application.DTOs.Ess;
using Application.DTOs.Performance;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Performance
{
    public partial class PerformanceService
    {
        // ------------------------------------------------------------------ skills

        public async Task<List<SkillDto>> SkillMasterAsync(string tenantId, CancellationToken ct = default)
            => await _db.PerfSkills.AsNoTracking().Where(s => s.TenantId == tenantId && !s.IsDeleted && s.IsActive).OrderBy(s => s.Category).ThenBy(s => s.Name)
                .Select(s => new SkillDto { Id = s.Id, Name = s.Name, Category = s.Category }).ToListAsync(ct);

        public async Task<EssResult> SaveSkillAsync(string userId, string tenantId, string? id, string name, string? category, CancellationToken ct = default)
        {
            await RequireHr(userId);
            name = Clean(name, 120, "Skill name", true); category = Clean(category, 80, "Category");
            PerfSkill s;
            if (string.IsNullOrEmpty(id))
            {
                s = new PerfSkill { Id = IDManager.GetNewId(new PerfSkill()), TenantId = tenantId, CreatedOn = DateTime.UtcNow, CreatedBy = userId };
                _db.PerfSkills.Add(s);
            }
            else
            {
                s = await _db.PerfSkills.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && !x.IsDeleted, ct) ?? throw Err("Skill not found.");
                s.ModifiedOn = DateTime.UtcNow; s.ModifiedBy = userId;
            }
            if (await _db.PerfSkills.AnyAsync(x => x.TenantId == tenantId && x.Id != s.Id && x.Name == name && !x.IsDeleted, ct)) throw Err("This skill already exists.");
            s.Name = name; s.Category = category.Length == 0 ? null : category;
            await _db.SaveChangesAsync(ct);
            return Ok("Skill saved.", s.Id);
        }

        private async Task<List<EmpSkillDto>> SkillsOf(string employeeId, string tenantId, CancellationToken ct)
        {
            var master = await _db.PerfSkills.AsNoTracking().Where(s => s.TenantId == tenantId && !s.IsDeleted && s.IsActive).OrderBy(s => s.Category).ThenBy(s => s.Name).ToListAsync(ct);
            var rated = await _db.PerfEmployeeSkills.AsNoTracking().Where(r => r.EmployeeId == employeeId && !r.IsDeleted).ToListAsync(ct);
            return master.Select(s =>
            {
                var r = rated.Where(x => x.SkillId == s.Id).OrderByDescending(x => x.AssessedOn).FirstOrDefault();
                return new EmpSkillDto { SkillId = s.Id, Name = s.Name, Category = s.Category, Current = r?.CurrentLevel ?? 0, Target = r?.TargetLevel, Source = r?.Source ?? "" };
            }).ToList();
        }

        public async Task<MySkillsDto> MySkillsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new MySkillsDto();
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return res;
            res.HasEmployee = true;
            res.Skills = await SkillsOf(me, tenantId, ct);
            return res;
        }

        private async Task Upsert(string employeeId, string skillId, int current, int? target, string source, string userId, string tenantId, CancellationToken ct)
        {
            if (current < 1 || current > 5) throw Err("Level must be between 1 and 5.");
            if (target.HasValue && (target < 1 || target > 5)) throw Err("Target level must be between 1 and 5.");
            if (!await _db.PerfSkills.AnyAsync(s => s.Id == skillId && s.TenantId == tenantId && !s.IsDeleted, ct)) throw Err("Skill not found.");
            var r = await _db.PerfEmployeeSkills.FirstOrDefaultAsync(x => x.EmployeeId == employeeId && x.SkillId == skillId && !x.IsDeleted, ct);
            if (r == null)
            {
                r = new PerfEmployeeSkill { Id = IDManager.GetNewId(new PerfEmployeeSkill()), TenantId = tenantId, EmployeeId = employeeId, SkillId = skillId, CreatedOn = DateTime.UtcNow, CreatedBy = userId };
                _db.PerfEmployeeSkills.Add(r);
            }
            else { r.ModifiedOn = DateTime.UtcNow; r.ModifiedBy = userId; }
            r.CurrentLevel = current; r.TargetLevel = target; r.Source = source; r.AssessedByUserId = userId; r.AssessedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }

        public async Task<EssResult> SaveMySkillAsync(string userId, string tenantId, string skillId, int current, int? target, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            await Upsert(me, skillId, current, target, "Self", userId, tenantId, ct);
            return Ok("Skill level saved.");
        }

        public async Task<List<TeamSkillsDto>> TeamSkillsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return new List<TeamSkillsDto>();
            var team = await _db.Employees.AsNoTracking().Where(e => e.ReportingManagerId == me && !e.IsDeleted && e.IsActive).OrderBy(e => e.FirstName).Take(100).Select(e => e.Id).ToListAsync(ct);
            var names = await Names(team, ct);
            var res = new List<TeamSkillsDto>();
            foreach (var id in team) res.Add(new TeamSkillsDto { EmployeeId = id, EmployeeName = names.GetValueOrDefault(id, ""), Skills = await SkillsOf(id, tenantId, ct) });
            return res;
        }

        public async Task<EssResult> SaveTeamSkillAsync(string userId, string tenantId, string employeeId, string skillId, int current, int? target, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            if (employeeId == me) throw Err("Use My Skills to rate yourself.");
            if (!await IsManagerOf(me, employeeId, ct)) throw Err("You can rate only your direct reports.");
            await Upsert(employeeId, skillId, current, target, "Manager", userId, tenantId, ct);
            return Ok("Skill level saved.");
        }

        // ------------------------------------------------------------------ 360 feedback

        public async Task<EssResult> Create360Async(string userId, string tenantId, string subjectEmployeeId, List<string> reviewerIds, string relationship, CancellationToken ct = default)
        {
            await RequireHr(userId);
            if (relationship != FeedbackRelation.Peer && relationship != FeedbackRelation.Manager && relationship != FeedbackRelation.Subordinate) throw Err("Choose a valid relationship.");
            reviewerIds = (reviewerIds ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            if (reviewerIds.Count == 0) throw Err("Choose at least one reviewer.");
            if (reviewerIds.Contains(subjectEmployeeId)) throw Err("An employee cannot review themselves.");
            var valid = await _db.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted && (e.Id == subjectEmployeeId || reviewerIds.Contains(e.Id))).Select(e => e.Id).ToListAsync(ct);
            if (!valid.Contains(subjectEmployeeId) || reviewerIds.Any(r => !valid.Contains(r))) throw Err("Employee not found.");
            var already = (await _db.PerfFeedback360s.Where(f => f.SubjectEmployeeId == subjectEmployeeId && !f.IsSubmitted && !f.IsDeleted && reviewerIds.Contains(f.ReviewerEmployeeId))
                .Select(f => f.ReviewerEmployeeId).ToListAsync(ct)).ToHashSet();
            var n = 0;
            foreach (var r in reviewerIds.Where(r => !already.Contains(r)))
            {
                _db.PerfFeedback360s.Add(new PerfFeedback360 { Id = IDManager.GetNewId(new PerfFeedback360()), TenantId = tenantId, SubjectEmployeeId = subjectEmployeeId, ReviewerEmployeeId = r, Relationship = relationship, CreatedOn = DateTime.UtcNow, CreatedBy = userId });
                n++;
            }
            await _db.SaveChangesAsync(ct);
            return Ok($"{n} feedback request(s) sent.");
        }

        public async Task<List<Feedback360TaskDto>> Pending360Async(string userId, string tenantId, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return new();
            var rows = await _db.PerfFeedback360s.AsNoTracking().Where(f => f.ReviewerEmployeeId == me && !f.IsSubmitted && !f.IsDeleted).OrderBy(f => f.CreatedOn).Take(100).ToListAsync(ct);
            var names = await Names(rows.Select(r => r.SubjectEmployeeId), ct);
            return rows.Select(r => new Feedback360TaskDto { Id = r.Id, SubjectName = names.GetValueOrDefault(r.SubjectEmployeeId, ""), Relationship = r.Relationship }).ToList();
        }

        public async Task<EssResult> Submit360Async(string userId, string tenantId, string id, int rating, string? strengths, string? improvements, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            Rating(rating);
            var f = await _db.PerfFeedback360s.FirstOrDefaultAsync(x => x.Id == id && x.ReviewerEmployeeId == me && !x.IsDeleted, ct) ?? throw Err("Feedback request not found.");
            if (f.IsSubmitted) throw Err("You have already submitted this feedback.");
            f.Rating = rating; f.Strengths = Clean(strengths, 1500, "Strengths"); f.Improvements = Clean(improvements, 1500, "Areas to improve");
            f.IsSubmitted = true; f.SubmittedOn = DateTime.UtcNow; f.ModifiedOn = DateTime.UtcNow; f.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok("Thank you - your feedback was submitted.");
        }

        /// <summary>The subject sees only aggregates, and only once enough reviewers have answered. Reviewer identities are never returned.</summary>
        public async Task<Feedback360ResultDto> My360ResultAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new Feedback360ResultDto();
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return res;
            res.HasEmployee = true;
            var done = await _db.PerfFeedback360s.AsNoTracking().Where(f => f.SubjectEmployeeId == me && f.IsSubmitted && !f.IsDeleted).ToListAsync(ct);
            res.Submitted = done.Count;
            if (done.Count < res.MinResponses) return res;
            res.Enough = true;
            res.Average = Math.Round((decimal)done.Where(d => d.Rating.HasValue).Average(d => d.Rating!.Value), 1);
            res.ByRelationship = done.Where(d => d.Rating.HasValue).GroupBy(d => d.Relationship)
                .Select(g => new KeyValuePair<string, decimal>(g.Key, Math.Round((decimal)g.Average(d => d.Rating!.Value), 1))).ToList();
            res.Strengths = done.Where(d => !string.IsNullOrWhiteSpace(d.Strengths)).Select(d => d.Strengths!).OrderBy(_ => Guid.NewGuid()).ToList();
            res.Improvements = done.Where(d => !string.IsNullOrWhiteSpace(d.Improvements)).Select(d => d.Improvements!).OrderBy(_ => Guid.NewGuid()).ToList();
            return res;
        }

        public async Task<List<Feedback360AdminRowDto>> Admin360Async(string userId, string tenantId, CancellationToken ct = default)
        {
            await RequireHr(userId);
            var rows = await _db.PerfFeedback360s.AsNoTracking().Where(f => f.TenantId == tenantId && !f.IsDeleted).OrderByDescending(f => f.CreatedOn).Take(500).ToListAsync(ct);
            var names = await Names(rows.SelectMany(r => new[] { r.SubjectEmployeeId, r.ReviewerEmployeeId }), ct);
            // HR sees who has responded (to chase), not what each person wrote.
            return rows.Select(r => new Feedback360AdminRowDto
            {
                Id = r.Id, Subject = names.GetValueOrDefault(r.SubjectEmployeeId, ""), Reviewer = names.GetValueOrDefault(r.ReviewerEmployeeId, ""),
                Relationship = r.Relationship, IsSubmitted = r.IsSubmitted
            }).ToList();
        }

        // ------------------------------------------------------------------ training nominations

        private static readonly string[] OpenBatch = { TrainingBatchStatus.Planned, TrainingBatchStatus.Ongoing };

        private async Task<int> TakenSeats(string batchId, CancellationToken ct)
            => await _db.TrainingBatchTrainees.CountAsync(t => t.TrainingBatchId == batchId && !t.IsDeleted && t.Status == "Enrolled", ct)
             + await _db.TrainingNominations.CountAsync(n => n.TrainingBatchId == batchId && !n.IsDeleted && n.Status == NominationStatus.Approved, ct);

        public async Task<List<BatchOptionDto>> UpcomingBatchesAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            var today = DateTime.Today;
            var batches = await _db.TrainingBatches.AsNoTracking().Where(b => b.TenantId == tenantId && !b.IsDeleted && OpenBatch.Contains(b.Status) && b.EndDate >= today)
                .OrderBy(b => b.StartDate).Take(100)
                .Select(b => new BatchOptionDto { Id = b.Id, Code = b.Code, Name = b.Name, Program = b.TrainingProgram != null ? b.TrainingProgram.Name : "", StartDate = b.StartDate, EndDate = b.EndDate, Status = b.Status, Capacity = b.Capacity }).ToListAsync(ct);
            var ids = batches.Select(b => b.Id).ToList();
            var enrolled = await _db.TrainingBatchTrainees.AsNoTracking().Where(t => ids.Contains(t.TrainingBatchId) && !t.IsDeleted && t.Status == "Enrolled").GroupBy(t => t.TrainingBatchId).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            var approved = await _db.TrainingNominations.AsNoTracking().Where(n => ids.Contains(n.TrainingBatchId) && !n.IsDeleted && n.Status == NominationStatus.Approved).GroupBy(n => n.TrainingBatchId).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            var mine = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(me))
            {
                var m = await _db.TrainingNominations.AsNoTracking().Where(n => n.EmployeeId == me && ids.Contains(n.TrainingBatchId) && !n.IsDeleted && n.Status != NominationStatus.Cancelled && n.Status != NominationStatus.Rejected)
                    .Select(n => new { n.TrainingBatchId, n.Status }).ToListAsync(ct);
                foreach (var x in m) mine[x.TrainingBatchId] = x.Status;
            }
            foreach (var b in batches)
            {
                b.Taken = (enrolled.FirstOrDefault(x => x.Key == b.Id)?.C ?? 0) + (approved.FirstOrDefault(x => x.Key == b.Id)?.C ?? 0);
                b.MyStatus = mine.GetValueOrDefault(b.Id);
            }
            return batches;
        }

        public async Task<EssResult> NominateAsync(string userId, string tenantId, string batchId, string? employeeId, string? remarks, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            var rem = Clean(remarks, 500, "Remarks");
            var b = await _db.TrainingBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == batchId && x.TenantId == tenantId && !x.IsDeleted, ct) ?? throw Err("Training batch not found.");
            if (!OpenBatch.Contains(b.Status) || b.EndDate.Date < DateTime.Today) throw Err("This batch is not open for nominations.");

            var target = string.IsNullOrEmpty(employeeId) ? me : employeeId;
            var by = "Self"; var status = NominationStatus.Requested;
            if (target != me)
            {
                if (await IsHr(userId)) { by = "HR"; status = NominationStatus.Approved; }
                else if (await IsManagerOf(me, target, ct)) { by = "Manager"; status = NominationStatus.Approved; }
                else throw Err("You can nominate only your direct reports.");
            }
            if (!await _db.Employees.AnyAsync(e => e.Id == target && e.TenantId == tenantId && !e.IsDeleted && e.IsActive, ct)) throw Err("Employee not found.");
            if (await _db.TrainingNominations.AnyAsync(n => n.TrainingBatchId == batchId && n.EmployeeId == target && !n.IsDeleted && (n.Status == NominationStatus.Requested || n.Status == NominationStatus.Approved), ct))
                throw Err("This employee is already nominated for the batch.");
            if (status == NominationStatus.Approved && b.Capacity > 0 && await TakenSeats(batchId, ct) >= b.Capacity) throw Err("The batch is full.");

            var n = new TrainingNomination { Id = IDManager.GetNewId(new TrainingNomination()), TenantId = tenantId, TrainingBatchId = batchId, EmployeeId = target, Status = status, RaisedBy = by, Remarks = rem.Length == 0 ? null : rem, CreatedOn = DateTime.UtcNow, CreatedBy = userId };
            if (status == NominationStatus.Approved) { n.DecidedByUserId = userId; n.DecidedOn = DateTime.UtcNow; }
            _db.TrainingNominations.Add(n);
            await _db.SaveChangesAsync(ct);
            return Ok(status == NominationStatus.Approved ? "Nomination confirmed." : "Request sent to your manager for approval.", n.Id);
        }

        private async Task<List<NominationDto>> Map(List<TrainingNomination> rows, CancellationToken ct)
        {
            var names = await Names(rows.Select(r => r.EmployeeId), ct);
            var bids = rows.Select(r => r.TrainingBatchId).Distinct().ToList();
            var batches = await _db.TrainingBatches.AsNoTracking().Where(b => bids.Contains(b.Id)).Select(b => new { b.Id, b.Name, b.StartDate, b.EndDate }).ToDictionaryAsync(b => b.Id, ct);
            return rows.Select(r =>
            {
                var b = batches.GetValueOrDefault(r.TrainingBatchId);
                return new NominationDto { Id = r.Id, BatchId = r.TrainingBatchId, BatchName = b?.Name ?? "", StartDate = b?.StartDate ?? default, EndDate = b?.EndDate ?? default, EmployeeId = r.EmployeeId, EmployeeName = names.GetValueOrDefault(r.EmployeeId, ""), Status = r.Status, RaisedBy = r.RaisedBy, Remarks = r.Remarks, DecisionRemarks = r.DecisionRemarks };
            }).ToList();
        }

        public async Task<List<NominationDto>> MyNominationsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return new();
            var rows = await _db.TrainingNominations.AsNoTracking().Where(n => n.EmployeeId == me && !n.IsDeleted).OrderByDescending(n => n.CreatedOn).Take(100).ToListAsync(ct);
            return await Map(rows, ct);
        }

        public async Task<List<NominationDto>> PendingNominationsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            var hr = await IsHr(userId);
            var q = _db.TrainingNominations.AsNoTracking().Where(n => !n.IsDeleted && n.Status == NominationStatus.Requested);
            if (!string.IsNullOrEmpty(me)) q = q.Where(n => n.EmployeeId != me);
            if (hr) q = q.Where(n => n.TenantId == tenantId);
            else if (!string.IsNullOrEmpty(me)) q = q.Where(n => n.Employee!.ReportingManagerId == me);
            else return new();
            return await Map(await q.OrderBy(n => n.CreatedOn).Take(200).ToListAsync(ct), ct);
        }

        public async Task<EssResult> DecideNominationAsync(string userId, string tenantId, string id, bool approve, string? remarks, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            var n = await _db.TrainingNominations.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct) ?? throw Err("Nomination not found.");
            if (n.Status != NominationStatus.Requested) throw Err("This nomination is not waiting for a decision.");
            if (!string.IsNullOrEmpty(me) && n.EmployeeId == me) throw Err("You cannot decide on your own nomination.");
            if (!((!string.IsNullOrEmpty(me) && await IsManagerOf(me, n.EmployeeId, ct)) || await IsHr(userId))) throw Err("You are not authorised to decide on this nomination.");
            var rem = Clean(remarks, 500, "Remarks");
            if (!approve && rem.Length == 0) throw Err("Please give a reason for rejecting.");
            if (approve)
            {
                var b = await _db.TrainingBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == n.TrainingBatchId, ct);
                if (b == null || !OpenBatch.Contains(b.Status)) throw Err("This batch is no longer open.");
                if (b.Capacity > 0 && await TakenSeats(b.Id, ct) >= b.Capacity) throw Err("The batch is full.");
            }
            n.Status = approve ? NominationStatus.Approved : NominationStatus.Rejected; n.DecidedByUserId = userId; n.DecidedOn = DateTime.UtcNow;
            n.DecisionRemarks = rem.Length == 0 ? null : rem; n.ModifiedOn = DateTime.UtcNow; n.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok(approve ? "Nomination approved." : "Nomination rejected.", n.Id);
        }

        public async Task<EssResult> CancelNominationAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            var n = await _db.TrainingNominations.FirstOrDefaultAsync(x => x.Id == id && x.EmployeeId == me && !x.IsDeleted, ct) ?? throw Err("Nomination not found.");
            if (n.Status != NominationStatus.Requested && n.Status != NominationStatus.Approved) throw Err("This nomination can no longer be cancelled.");
            n.Status = NominationStatus.Cancelled; n.ModifiedOn = DateTime.UtcNow; n.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok("Nomination cancelled.", n.Id);
        }
    }
}
