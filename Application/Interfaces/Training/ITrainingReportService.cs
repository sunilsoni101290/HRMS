using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    public interface ITrainingReportService
    {
        Task<TrainingDashboardDto> DashboardAsync(ClaimsPrincipal user, bool includeStipend, CancellationToken ct = default);
        Task<ReportLookups> LookupsAsync(ClaimsPrincipal user, bool includeStipend, CancellationToken ct = default);
        Task<ReportResult> RunAsync(ClaimsPrincipal user, ReportQuery q, bool includeStipend, CancellationToken ct = default);
    }
}
