using Application.DTOs.Overtime;
using Application.Interfaces.Overtime;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Overtime
{
    public class OvertimePolicyService : IOvertimePolicyService
    {
        private readonly ApplicationDbContext _context;
        public OvertimePolicyService(ApplicationDbContext context) { _context = context; }

        // Confirmed company OT policy - used when nothing is configured.
        public static OvertimePolicyDto Defaults() => new()
        {
            PolicyName = "Default Overtime Policy (built-in)",
            WeeklyStandardHours = 45m,
            WeekStartDay = (int)DayOfWeek.Monday,
            DailyOtRule = "After Scheduled Shift",
            RequirePreApproval = true,
            ExcludeUnpaidBreaks = true,
            WeeklyEligibilityMode = (int)OvertimeWeeklyEligibilityMode.CapAtWeeklyExcess,
            IsDefaultFallback = true
        };

        public async Task<OvertimePolicyDto> GetEffectiveAsync(string tenantId, string? companyId, DateTime? asOf = null)
        {
            var date = (asOf ?? DateTime.Today).Date;
            var candidates = await _context.OvertimePolicies.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.IsActive && !x.IsDeleted && x.EffectiveFrom <= date
                            && (x.CompanyId == null || x.CompanyId == companyId))
                .ToListAsync();

            var p = candidates.OrderByDescending(x => x.CompanyId == companyId && companyId != null)
                              .ThenByDescending(x => x.EffectiveFrom).FirstOrDefault();
            return p == null ? Defaults() : ToDto(p);
        }

        public async Task<OvertimePolicyDto> SaveAsync(OvertimePolicyDto dto, string tenantId, string actingUserId)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));
            if (!await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId))
                throw new UnauthorizedAccessException("Only HR/Admin can change the OT policy.");
            if (dto.WeeklyStandardHours <= 0 || dto.WeeklyStandardHours > 168)
                throw new Exception("Weekly standard hours must be between 0 and 168.");
            if (dto.WeekStartDay < 0 || dto.WeekStartDay > 6) throw new Exception("Invalid week start day.");
            foreach (var m in new[] { dto.WorkingDayMultiplier, dto.WeekOffMultiplier, dto.HolidayMultiplier })
                if (m.HasValue && m.Value < 0) throw new Exception("OT multipliers cannot be negative.");
            if (!dto.RequirePreApproval && !dto.AllowRetroactiveRequests)
                throw new Exception("Disabling pre-approval requires retroactive requests to be allowed so OT is never paid without an approval.");

            OvertimePolicy? entity = null;
            if (!string.IsNullOrEmpty(dto.Id))
                entity = await _context.OvertimePolicies.FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenantId);

            if (entity == null)
            {
                entity = new OvertimePolicy
                {
                    Id = IDManager.GetNewId(new OvertimePolicy()),
                    TenantId = tenantId,
                    CreatedBy = actingUserId,
                    CreatedOn = DateTime.UtcNow
                };
                _context.OvertimePolicies.Add(entity);
            }
            else { entity.ModifiedBy = actingUserId; entity.ModifiedOn = DateTime.UtcNow; }

            entity.CompanyId = string.IsNullOrWhiteSpace(dto.CompanyId) ? null : dto.CompanyId;
            entity.PolicyName = string.IsNullOrWhiteSpace(dto.PolicyName) ? "Overtime Policy" : dto.PolicyName.Trim();
            entity.EffectiveFrom = dto.EffectiveFrom == default ? DateTime.Today : dto.EffectiveFrom.Date;
            entity.WeeklyStandardHours = dto.WeeklyStandardHours;
            entity.WeekStartDay = (DayOfWeek)dto.WeekStartDay;
            entity.DailyOtRule = OvertimeDailyRule.AfterScheduledShift;
            entity.RequirePreApproval = dto.RequirePreApproval;
            entity.ExcludeUnpaidBreaks = dto.ExcludeUnpaidBreaks;
            entity.AllowPreShiftOt = dto.AllowPreShiftOt;
            entity.AllowOtOnWeekOff = dto.AllowOtOnWeekOff;
            entity.AllowOtOnHoliday = dto.AllowOtOnHoliday;
            entity.AllowSelfApproval = dto.AllowSelfApproval;
            entity.AllowRetroactiveRequests = dto.AllowRetroactiveRequests;
            entity.WeeklyEligibilityMode = (OvertimeWeeklyEligibilityMode)dto.WeeklyEligibilityMode;
            entity.WorkingDayMultiplier = dto.WorkingDayMultiplier;
            entity.WeekOffMultiplier = dto.WeekOffMultiplier;
            entity.HolidayMultiplier = dto.HolidayMultiplier;
            entity.Remarks = dto.Remarks?.Trim();
            entity.IsActive = true;

            await _context.SaveChangesAsync();
            return ToDto(entity);
        }

        private static OvertimePolicyDto ToDto(OvertimePolicy p) => new()
        {
            Id = p.Id, CompanyId = p.CompanyId, PolicyName = p.PolicyName, EffectiveFrom = p.EffectiveFrom,
            WeeklyStandardHours = p.WeeklyStandardHours, WeekStartDay = (int)p.WeekStartDay,
            DailyOtRule = "After Scheduled Shift", RequirePreApproval = p.RequirePreApproval,
            ExcludeUnpaidBreaks = p.ExcludeUnpaidBreaks, AllowPreShiftOt = p.AllowPreShiftOt,
            AllowOtOnWeekOff = p.AllowOtOnWeekOff, AllowOtOnHoliday = p.AllowOtOnHoliday,
            AllowSelfApproval = p.AllowSelfApproval, AllowRetroactiveRequests = p.AllowRetroactiveRequests,
            WeeklyEligibilityMode = (int)p.WeeklyEligibilityMode,
            WorkingDayMultiplier = p.WorkingDayMultiplier, WeekOffMultiplier = p.WeekOffMultiplier,
            HolidayMultiplier = p.HolidayMultiplier, Remarks = p.Remarks, IsDefaultFallback = false
        };
    }
}
