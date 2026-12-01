using Application.DTOs.Rbac;
using Application.Interfaces.Rbac;
using Domain.Entities;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Rbac
{
    public class RbacAuditService : IRbacAuditService
    {
        private readonly ApplicationDbContext _context;
        private readonly IHttpContextAccessor _http;

        public RbacAuditService(ApplicationDbContext context, IHttpContextAccessor http)
        {
            _context = context;
            _http = http;
        }

        public async Task LogAsync(string entityType, string? entityId, string action,
                                   string? oldValue, string? newValue,
                                   string? actingUserId, string? tenantId = null)
        {
            try
            {
                var ctx = _http.HttpContext;
                var ua = ctx?.Request?.Headers["User-Agent"].ToString();

                await _context.RbacAuditLogs.AddAsync(new RbacAuditLog
                {
                    EntityType = entityType,
                    EntityId = entityId,
                    Action = action,
                    OldValue = oldValue,
                    NewValue = newValue,
                    PerformedBy = actingUserId,
                    IpAddress = ctx?.Connection?.RemoteIpAddress?.ToString(),
                    UserAgent = string.IsNullOrEmpty(ua) ? null : (ua.Length > 300 ? ua.Substring(0, 300) : ua),
                    TenantId = tenantId,
                    CreatedBy = actingUserId ?? "System"
                });
                await _context.SaveChangesAsync();
            }
            catch (Exception)
            {
                // Audit must never break the operation being audited.
            }
        }

        public async Task<List<RbacAuditLogDto>> GetRecentAsync(int take = 100)
        {
            take = Math.Clamp(take, 1, 500);

            var rows = await _context.RbacAuditLogs.AsNoTracking()
                .OrderByDescending(x => x.CreatedOn)
                .Take(take)
                .ToListAsync();

            var userIds = rows.Select(r => r.PerformedBy).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var names = await _context.Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .Select(u => new { u.Id, u.Username })
                .ToDictionaryAsync(u => u.Id, u => u.Username);

            return rows.Select(r => new RbacAuditLogDto
            {
                Id = r.Id,
                EntityType = r.EntityType,
                EntityId = r.EntityId,
                Action = r.Action,
                OldValue = r.OldValue,
                NewValue = r.NewValue,
                PerformedBy = r.PerformedBy,
                PerformedByName = r.PerformedBy != null && names.TryGetValue(r.PerformedBy, out var n) ? n : r.PerformedBy,
                IpAddress = r.IpAddress,
                PerformedOn = r.CreatedOn
            }).ToList();
        }
    }
}
