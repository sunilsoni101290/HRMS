using Application.DTOs.StatutoryReports;

namespace Application.Interfaces.StatutoryReports
{
    public interface IStatutoryReportService
    {
        IReadOnlyList<StatutoryReportInfo> GetCatalog();
        /// <param name="export">true = return every row (Excel/PDF/print), ignoring paging.</param>
        Task<ReportTable> RunAsync(string reportKey, StatutoryReportFilter filter, string tenantId, bool export = false);
        Task<StatutoryDashboardDto> GetDashboardAsync(StatutoryReportFilter filter, string tenantId);
    }
}
