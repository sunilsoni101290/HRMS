using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Application.Interfaces.Attendances;
using Infrastructure.EsslIntegration;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Application.Services.Attendances
{
    /// <summary>
    /// Reads attendance punches from dbo.AttenInfo (eTimeTrackLite). The
    /// connection string comes from IEsslAttendanceDataSource (the tenant's
    /// persisted, encrypted EsslIntegrationSetting) - no credentials live in
    /// code, appsettings, scripts or logs. SELECT only.
    /// </summary>
    public class AttenInfoDataSource : IAttenInfoDataSource
    {
        /// <summary>SourceTable value stamped on every row read from here (also part of the dedupe key).</summary>
        public const string SourceName = "AttenInfo";

        private readonly IEsslAttendanceDataSource _connectionSource;
        private readonly ILogger<AttenInfoDataSource> _logger;

        public AttenInfoDataSource(IEsslAttendanceDataSource connectionSource, ILogger<AttenInfoDataSource> logger)
        {
            _connectionSource = connectionSource;
            _logger = logger;
        }

        public async Task<List<EsslDeviceLogRaw>> GetPunchesAsync(
            string tenantId,
            int afterSrno,
            DateTime? fromDateInclusive,
            DateTime? toDateExclusive,
            int batchSize,
            CancellationToken ct = default)
        {
            var results = new List<EsslDeviceLogRaw>();

            if (batchSize < 1) batchSize = 500;

            var connectionString = await _connectionSource.GetConnectionStringAsync(tenantId, ct);
            if (connectionString == null)
                return results;

            // Fixed, literal SQL - the table/column names are not caller input.
            const string sql =
                "SELECT TOP (@BatchSize) [srno], CONVERT(nvarchar(50), [EmployeeCode]) AS [EmployeeCode], [LogDateTime], CONVERT(nvarchar(50), [Direction]) AS [Direction] " +
                "FROM [dbo].[AttenInfo] " +
                "WHERE [srno] > @AfterSrno " +
                "AND [EmployeeCode] IS NOT NULL AND LTRIM(RTRIM([EmployeeCode])) <> N'' " +
                "AND [LogDateTime] IS NOT NULL " +
                "AND (@FromDate IS NULL OR [LogDateTime] >= @FromDate) " +
                "AND (@ToDate IS NULL OR [LogDateTime] < @ToDate) " +
                "ORDER BY [srno] ASC;";

            try
            {
                using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(ct);

                using var command = new SqlCommand(sql, connection) { CommandTimeout = 60 };
                command.Parameters.Add("@BatchSize", System.Data.SqlDbType.Int).Value = batchSize;
                command.Parameters.Add("@AfterSrno", System.Data.SqlDbType.Int).Value = afterSrno;
                command.Parameters.Add("@FromDate", System.Data.SqlDbType.DateTime).Value = (object?)fromDateInclusive ?? DBNull.Value;
                command.Parameters.Add("@ToDate", System.Data.SqlDbType.DateTime).Value = (object?)toDateExclusive ?? DBNull.Value;

                using var reader = await command.ExecuteReaderAsync(ct);

                while (await reader.ReadAsync(ct))
                {
                    results.Add(new EsslDeviceLogRaw
                    {
                        DeviceLogId = reader.GetInt32(0),                    // srno
                        DeviceId = 0,                                        // AttenInfo has no device column
                        UserId = reader.GetString(1).Trim(),                 // EmployeeCode
                        LogDate = reader.GetDateTime(2),                     // LogDateTime
                        Direction = reader.IsDBNull(3) ? null : reader.GetString(3),
                        SourceTable = SourceName
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "AttenInfo read failed for tenant {TenantId} (afterSrno={AfterSrno}).", tenantId, afterSrno);
                throw;
            }

            return results;
        }

        public async Task<List<AttenInfoCodeSummary>> GetEmployeeCodeSummaryAsync(string tenantId, CancellationToken ct = default)
        {
            var results = new List<AttenInfoCodeSummary>();

            var connectionString = await _connectionSource.GetConnectionStringAsync(tenantId, ct);
            if (connectionString == null)
                return results;

            // One grouped, read-only query: which employee codes exist in the source, how many
            // punches each has and when. Used by the Unmapped Employees screen so it reflects the
            // real source instead of a staging table.
            const string sql =
                "SELECT CONVERT(nvarchar(50), [EmployeeCode]) AS [EmployeeCode], COUNT_BIG(*) AS [PunchCount], MIN([LogDateTime]) AS [FirstSeen], MAX([LogDateTime]) AS [LastSeen] " +
                "FROM [dbo].[AttenInfo] " +
                "WHERE [EmployeeCode] IS NOT NULL AND LTRIM(RTRIM([EmployeeCode])) <> N'' AND [LogDateTime] IS NOT NULL " +
                "GROUP BY CONVERT(nvarchar(50), [EmployeeCode]);";

            try
            {
                using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(ct);

                using var command = new SqlCommand(sql, connection) { CommandTimeout = 60 };
                using var reader = await command.ExecuteReaderAsync(ct);

                while (await reader.ReadAsync(ct))
                {
                    results.Add(new AttenInfoCodeSummary
                    {
                        Code = reader.GetString(0).Trim(),
                        PunchCount = (int)Math.Min(reader.GetInt64(1), int.MaxValue),
                        FirstSeen = reader.GetDateTime(2),
                        LastSeen = reader.GetDateTime(3)
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AttenInfo employee-code summary failed for tenant {TenantId}.", tenantId);
                throw;
            }

            return results;
        }
    }
}
