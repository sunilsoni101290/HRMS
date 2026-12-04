using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Infrastructure.EsslIntegration;

namespace Application.Interfaces.Attendances
{
    /// <summary>
    /// The ONLY source of biometric punch records for the eSSL auto-sync:
    /// dbo.AttenInfo in the eTimeTrackLite database (columns: srno int NOT
    /// NULL, EmployeeCode nvarchar(50), LogDateTime datetime, Direction
    /// nvarchar(50); no primary key / index on the source table).
    ///
    /// SELECT-only by design (no write member exists). DeviceLogs /
    /// DeviceLogs_M_YYYY are never queried by anything behind this interface.
    /// </summary>
    public interface IAttenInfoDataSource
    {
        /// <summary>
        /// Reads one batch of punches with srno strictly greater than
        /// <paramref name="afterSrno"/>, ordered by srno ascending (srno is
        /// the monotonic record number, so it is the watermark / keyset
        /// cursor). Optional LogDateTime window for manual/historical runs
        /// (from inclusive, to exclusive). Rows with a NULL/blank
        /// EmployeeCode or NULL LogDateTime are not punches and are left
        /// untouched in the source. Each row comes back as an
        /// EsslDeviceLogRaw: DeviceLogId = srno, UserId = EmployeeCode,
        /// LogDate = LogDateTime, Direction = Direction, SourceTable =
        /// "AttenInfo". Fully parameterized.
        /// </summary>
        Task<List<EsslDeviceLogRaw>> GetPunchesAsync(
            string tenantId,
            int afterSrno,
            DateTime? fromDateInclusive,
            DateTime? toDateExclusive,
            int batchSize,
            CancellationToken ct = default);

        /// <summary>Distinct employee codes present in dbo.AttenInfo with punch counts and first/last punch time (read-only; feeds the Unmapped Employees screen).</summary>
        Task<List<AttenInfoCodeSummary>> GetEmployeeCodeSummaryAsync(string tenantId, CancellationToken ct = default);
    }

    public class AttenInfoCodeSummary
    {
        public string Code { get; set; } = "";
        public int PunchCount { get; set; }
        public DateTime FirstSeen { get; set; }
        public DateTime LastSeen { get; set; }
    }
}
