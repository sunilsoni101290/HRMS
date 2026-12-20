using Application.DTOs.Ess;
using Application.Interfaces.Ess;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Ess
{
    public class EssGrowthService : IEssGrowthService
    {
        private readonly ApplicationDbContext _db;
        private readonly IProfileChangeService _profile;
        public EssGrowthService(ApplicationDbContext db, IProfileChangeService profile) { _db = db; _profile = profile; }

        public async Task<EssGrowthDto> MyGrowthAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new EssGrowthDto();
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;

            // Only feedback the author marked as visible to the employee - same rule as the existing My Feedback screen.
            var fb = await _db.EmployeeFeedbacks.AsNoTracking()
                .Where(f => f.EmployeeId == empId && f.TenantId == tenantId && !f.IsDeleted && f.IsVisibleToEmployee)
                .OrderByDescending(f => f.FeedbackDate).Take(100).ToListAsync(ct);
            res.Feedback = fb.Select(f => new EssFeedbackItemDto
            {
                Date = f.FeedbackDate, Category = f.Category.ToString(), Rating = f.Rating,
                Strengths = f.Strengths, AreasOfImprovement = f.AreasOfImprovement, Comments = f.Comments
            }).ToList();
            var rated = fb.Where(f => f.Rating.HasValue).Select(f => f.Rating!.Value).ToList();
            if (rated.Count > 0) res.AverageRating = Math.Round((decimal)rated.Average(), 1);

            // Training history exists for trainees; the converted trainee -> employee mapping (TrainingConversion) is the only link.
            var traineeIds = await _db.TrainingConversions.AsNoTracking()
                .Where(c => c.EmployeeId == empId && c.Status == TrainingConversionStatus.Converted && !c.IsDeleted)
                .Select(c => c.TraineeId).ToListAsync(ct);
            if (traineeIds.Count == 0) return res;

            res.Training = await _db.TrainingCompletions.AsNoTracking()
                .Where(c => traineeIds.Contains(c.TraineeId) && !c.IsDeleted)
                .OrderByDescending(c => c.TrainingBatch!.StartDate)
                .Select(c => new EssTrainingItemDto
                {
                    Program = c.TrainingBatch!.TrainingProgram != null ? c.TrainingBatch.TrainingProgram.Name : "",
                    Batch = c.TrainingBatch.Name, From = c.TrainingBatch.StartDate, To = c.TrainingBatch.EndDate, BatchStatus = c.TrainingBatch.Status,
                    CompletionStatus = c.Status, AttendancePercentage = c.AttendancePercentage, AssessmentsPassed = c.AssessmentsPassed, AssessmentsTotal = c.AssessmentsTotal
                }).ToListAsync(ct);

            res.Certificates = await _db.TrainingCertificates.AsNoTracking()
                .Where(c => traineeIds.Contains(c.TraineeId) && !c.IsDeleted)
                .OrderByDescending(c => c.CompletionDate)
                .Select(c => new EssCertificateDto { Number = c.CertificateNumber, Program = c.ProgramName, CompletionDate = c.CompletionDate, Grade = c.Grade, Status = c.Status })
                .ToListAsync(ct);
            return res;
        }
    }
}
