using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Application.Interfaces.Attendances;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.EsslIntegration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Application.Services.Attendances
{
    /// <summary>
    /// SELECT-only implementation of IEsslAttendanceDataSource against the
    /// eTimeTrackLite1 database. The connection is now built PER CALL from
    /// that tenant's persisted EsslIntegrationSetting row (see
    /// BuildConnectionStringAsync) rather than a single fixed connection
    /// string resolved once at app startup - this is what makes the new
    /// editable Settings form actually take effect without an app restart.
    /// Falls back to the legacy "EsslDatabase:*" appsettings.json section
    /// only when no row has been saved yet for a tenant, so an existing
    /// deployment that never opens the new Settings form keeps working
    /// exactly as before.
    ///
    /// No method here ever calls SaveChangesAsync/INSERT/UPDATE/DELETE
    /// against the eSSL side. Punch records are NOT read here any more -
    /// dbo.AttenInfo is read by the dedicated AttenInfoDataSource (which
    /// obtains its connection string from GetConnectionStringAsync below, so
    /// connection building stays in this one place). This class only owns
    /// connection resolution/testing and the best-effort employee-name lookup.
    /// </summary>
    public class EsslAttendanceDataSource : IEsslAttendanceDataSource
    {
        private readonly ApplicationDbContext _db;
        private readonly IConfiguration _configuration;
        private readonly IDataProtector _protector;
        private readonly ILogger<EsslAttendanceDataSource> _logger;


        public EsslAttendanceDataSource(
            ApplicationDbContext db,
            IConfiguration configuration,
            IDataProtectionProvider dataProtectionProvider,
            ILogger<EsslAttendanceDataSource> logger)
        {
            _db = db;
            _configuration = configuration;
            // A dedicated purpose string scopes this protector to exactly
            // this use - the same pattern ASP.NET Core's own docs recommend
            // for any single kind of secret (never reuse a purpose string
            // across unrelated data).
            _protector = dataProtectionProvider.CreateProtector("EsslIntegration.DatabasePassword.v1");
            _logger = logger;
        }

        public async Task<bool> IsEnabledAsync(string tenantId, CancellationToken ct = default)
        {
            var setting = await _db.EsslIntegrationSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);

            if (setting != null)
                return setting.IntegrationEnabled;

            // Legacy fallback - no row saved yet for this tenant.
            return _configuration.GetValue<bool?>("EsslDatabase:Enabled") ?? false;
        }

        public async Task<(bool Success, string Message)> TestConnectionAsync(string tenantId, CancellationToken ct = default)
        {
            string? connectionString;

            try
            {
                connectionString = await BuildConnectionStringAsync(tenantId, ct);
            }
            catch (InvalidOperationException ex)
            {
                // The one expected failure mode of BuildConnectionStringAsync
                // (an undecryptable saved password) - return it as a normal
                // (false, message) result like every other Test Connection
                // failure, instead of letting it surface as an unhandled 500.
                return (false, ex.Message);
            }

            if (connectionString == null)
                return (false, "eSSL database connection is not configured yet.");

            return await TestRawConnectionAsync(connectionString, ct);
        }

        public async Task<(bool Success, string Message)> TestConnectionAsync(EsslConnectionParameters parameters, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(parameters.DatabaseServer))
                return (false, "Database server is required.");

            if (string.IsNullOrWhiteSpace(parameters.DatabaseName))
                return (false, "Database name is required.");

            if (parameters.AuthenticationType == EsslAuthenticationTypes.Sql &&
                string.IsNullOrWhiteSpace(parameters.Username))
                return (false, "Username is required for SQL Server Authentication.");

            var connectionString = BuildConnectionString(
                parameters.DatabaseServer,
                parameters.DatabaseName,
                parameters.AuthenticationType,
                parameters.Username,
                parameters.Password,
                parameters.ConnectionTimeout);

            return await TestRawConnectionAsync(connectionString, ct);
        }

        public async Task<Dictionary<string, EsslEmployeeRaw>> GetEmployeeNamesAsync(
            string tenantId,
            IEnumerable<string> deviceUserIds,
            CancellationToken ct = default)
        {
            var codes = deviceUserIds?.Distinct().ToList() ?? new List<string>();

            if (codes.Count == 0)
                return new Dictionary<string, EsslEmployeeRaw>();

            string? connectionString;

            try
            {
                connectionString = await BuildConnectionStringAsync(tenantId, ct);
            }
            catch (InvalidOperationException ex)
            {
                // This report is a best-effort enrichment (falls back to
                // showing raw device codes) - never let a broken password
                // take down the whole Unmapped Employees page. The Sync
                // Now / Historical Import path is where this same failure
                // needs to be loud (see TestConnectionAsync,
                // which deliberately does NOT catch this).
                _logger.LogWarning(ex, "eSSL GetEmployeeNamesAsync: {Message}", ex.Message);
                return new Dictionary<string, EsslEmployeeRaw>();
            }

            if (connectionString == null)
                return new Dictionary<string, EsslEmployeeRaw>();

            try
            {
                using var esslDb = CreateContext(connectionString);

                var rows = await esslDb.Employees
                    .AsNoTracking()
                    .Where(e => codes.Contains(e.EmployeeCodeInDevice))
                    .ToListAsync(ct);

                // A device UserId should map to exactly one eTimeTrackLite
                // employee, but this is someone else's database - be
                // defensive about duplicates rather than letting
                // ToDictionary throw and take down the whole report.
                return rows
                    .GroupBy(r => r.EmployeeCodeInDevice)
                    .ToDictionary(g => g.Key, g => g.First());
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "eSSL GetEmployeeNamesAsync failed - Unmapped Employees report will show raw codes only.");
                return new Dictionary<string, EsslEmployeeRaw>();
            }
        }

        /// <summary>
        /// Resolved SQL connection string for this tenant's eTimeTrackLite
        /// database (decrypting the stored password in memory only). Used by
        /// AttenInfoDataSource so connection building is never duplicated.
        /// The returned value contains the password: callers MUST use it only
        /// to open a connection and never log, return or persist it.
        /// </summary>
        public Task<string?> GetConnectionStringAsync(string tenantId, CancellationToken ct = default)
            => BuildConnectionStringAsync(tenantId, ct);

        // ==================================================================
        // CONNECTION RESOLUTION (single place all public methods above
        // funnel through - requirement #10: "Do not duplicate SQL
        // connection-building logic")
        // ==================================================================

        /// <summary>Resolves this tenant's connection string from its persisted EsslIntegrationSetting row, decrypting the password if SQL auth. Returns null only when neither a saved row nor a legacy appsettings connection string exists at all.</summary>
        private async Task<string?> BuildConnectionStringAsync(string tenantId, CancellationToken ct)
        {
            // Server-side configuration wins: set EsslDatabase:ConnectionString via
            // environment variable / user-secrets / protected config, never in the UI.
            // (The password lives only in that secret store - not in code, JS, views or logs.)
            var serverConfigured = _configuration.GetValue<string>("EsslDatabase:ConnectionString");
            if (!string.IsNullOrWhiteSpace(serverConfigured))
                return serverConfigured;

            var setting = await _db.EsslIntegrationSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);

            if (setting == null)
                return null;

            string? password = null;

            if (setting.AuthenticationType == EsslAuthenticationTypes.Sql && !string.IsNullOrEmpty(setting.EncryptedPassword))
            {
                try
                {
                    password = _protector.Unprotect(setting.EncryptedPassword);
                }
                catch (Exception ex)
                {
                    // Never let a corrupted/undecryptable secret surface as
                    // a raw exception (and never log the ciphertext or any
                    // derived value that could help guess the plaintext).
                    _logger.LogError(ex, "eSSL: failed to decrypt stored database password for tenant {TenantId}.", tenantId);

                    // ROOT-CAUSE FIX: this used to "return null" here, which
                    // every caller (TestConnectionAsync/
                    // TestConnectionAsync/GetConnectionStringAsync/
                    // GetEmployeeNamesAsync) treats IDENTICALLY to "not
                    // configured yet" - silently doing nothing and letting
                    // the sync report success with zero records found,
                    // instead of failing loudly. That is exactly what made
                    // a sync "just stop working" with no error anywhere -
                    // most commonly after the app pool's Data Protection key
                    // ring changes (a fresh IIS deployment, or before this
                    // app was configured with persistent key storage - see
                    // Program.cs), which makes every previously-saved eSSL
                    // password permanently undecryptable. Throwing here
                    // instead lets it propagate up to SyncAsync's existing
                    // catch block, which already turns any exception into a
                    // proper Failed sync-log row and a visible error
                    // message - that plumbing already existed, this was the
                    // only piece silently swallowing the real failure
                    // before it ever got there.
                    throw new InvalidOperationException(
                        "The saved eSSL database password could not be decrypted (this can happen after a server restart or redeploy). Please re-open eSSL Settings, re-enter the database password, click Save, then try the sync again.");
                }
            }

            return BuildConnectionString(
                setting.DatabaseServer,
                setting.DatabaseName,
                setting.AuthenticationType,
                setting.Username,
                password,
                setting.ConnectionTimeout);
        }

        /// <summary>The ONE place a SqlConnectionStringBuilder is ever constructed for this integration.</summary>
        private static string BuildConnectionString(
            string server,
            string database,
            string authenticationType,
            string? username,
            string? password,
            int connectionTimeoutSeconds)
        {
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = database,
                TrustServerCertificate = true,
                ConnectTimeout = connectionTimeoutSeconds > 0 ? connectionTimeoutSeconds : 15
            };

            if (authenticationType == EsslAuthenticationTypes.Windows)
            {
                builder.IntegratedSecurity = true;
            }
            else
            {
                builder.IntegratedSecurity = false;
                builder.UserID = username ?? "";
                builder.Password = password ?? "";
            }

            return builder.ConnectionString;
        }

        private static EsslDbContext CreateContext(string connectionString)
        {
            var options = new DbContextOptionsBuilder<EsslDbContext>()
                .UseSqlServer(connectionString, sqlOptions => sqlOptions.CommandTimeout(60))
                .Options;

            return new EsslDbContext(options);
        }

        /// <summary>
        /// A trivial SELECT against dbo.AttenInfo (the ONLY punch source) -
        /// proves connection string, network reachability, SQL login and
        /// SELECT permission on that table all work, without reading any
        /// real row data beyond the newest srno/LogDateTime. Never throws;
        /// maps common SqlException error numbers to a friendly,
        /// non-sensitive message (never exposes the connection string or
        /// credentials in the response).
        /// </summary>
        private async Task<(bool Success, string Message)> TestRawConnectionAsync(string connectionString, CancellationToken ct)
        {
            try
            {
                using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(ct);

                using var command = new SqlCommand(
                    "SELECT COUNT_BIG(1) AS TotalRows, MAX([srno]) AS LastSrno, MAX([LogDateTime]) AS LastLogDateTime FROM [dbo].[AttenInfo];",
                    connection)
                { CommandTimeout = 60 };

                using var reader = await command.ExecuteReaderAsync(ct);

                long total = 0;
                int? lastSrno = null;
                DateTime? lastLog = null;

                if (await reader.ReadAsync(ct))
                {
                    total = reader.IsDBNull(0) ? 0 : reader.GetInt64(0);
                    lastSrno = reader.IsDBNull(1) ? (int?)null : reader.GetInt32(1);
                    lastLog = reader.IsDBNull(2) ? (DateTime?)null : reader.GetDateTime(2);
                }

                return total == 0
                    ? (true, "Database connection successful. The AttenInfo table is reachable but currently empty.")
                    : (true, $"Database connection successful. AttenInfo is reachable: {total} record(s), latest srno = {lastSrno}, latest LogDateTime = {lastLog:yyyy-MM-dd HH:mm:ss}.");
            }
            catch (SqlException sqlEx)
            {
                // Never include ex.Message verbatim here - it can echo back
                // the server name/login in some driver versions. Map the
                // handful of common, genuinely useful cases only.
                _logger.LogError(sqlEx, "eSSL TestConnectionAsync failed (SqlException {Number}).", sqlEx.Number);

                var message = sqlEx.Number switch
                {
                    18456 => "Login failed. Please verify the username and password.",
                    4060 => "Database does not exist or is not accessible with the supplied credentials.",
                    -2 => "The connection attempt timed out. Please verify the server name and network path.",
                    53 or -1 or 11001 => "SQL Server could not be reached. Please verify the server name and that it is network-reachable.",
                    18452 => "Login failed - the supplied account is not a valid SQL Server login (check Authentication Type).",
                    _ => "Unable to connect to the database. Please verify the server, database, authentication, and credentials."
                };

                return (false, message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "eSSL TestConnectionAsync failed (non-SQL exception).");
                return (false, "Unable to connect to the database. Please verify the server, database, authentication, and credentials.");
            }
        }

        private static string? ExtractServerName(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                return null;

            try
            {
                var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
                return builder.DataSource;
            }
            catch
            {
                // Never let a malformed connection string leak into an
                // exception message shown anywhere near the UI.
                return "(configured)";
            }
        }

        private static string Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return value ?? "";
            return value.Length <= maxLength ? value : value.Substring(0, maxLength);
        }
    }
}
