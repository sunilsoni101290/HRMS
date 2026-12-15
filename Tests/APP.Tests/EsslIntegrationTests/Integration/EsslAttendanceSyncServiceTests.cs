using Application.DTOs.Attendances;
using Application.Interfaces.Attendances;
using Application.Interfaces.ErrorLog;
using Application.Services.Attendances;
using APP.Tests.EsslIntegrationTests.TestFixtures;
using FluentAssertions;
using Infrastructure.EsslIntegration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APP.Tests.EsslIntegrationTests.Integration
{
    /// <summary>
    /// EsslAttendanceSyncService.SyncAsync exercised end-to-end against a
    /// REAL ApplicationDbContext (EF Core InMemory) - only
    /// IEsslAttendanceDataSource (the actual eTimeTrackLite1 SQL connection),
    /// IAttendanceProcessorService, and IErrorLogService are mocked. Covers
    /// requirements #5/#6 (mapped + unmapped employee import) and #6/#8
    /// (idempotent repeated sync).
    /// </summary>
    public class EsslAttendanceSyncServiceTests
    {
        private static IConfiguration BuildConfig() =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["EsslDatabase:Enabled"] = "true",
                    ["EsslDatabase:BatchSize"] = "500",
                    ["EsslDatabase:OverlapMinutes"] = "30"
                })
                .Build();

        private static EsslDeviceLogRaw Row(int deviceLogId, string userId, string direction, DateTime logDate, int deviceId = 1) =>
            new()
            {
                DeviceLogId = deviceLogId,
                DeviceId = deviceId,
                UserId = userId,
                LogDate = logDate,
                Direction = direction
            };

        // Real IDataProtectionProvider (ephemeral, in-memory keys) - the
        // service only uses this to Protect/Unprotect the saved database
        // password, so a real provider is simpler and safer here than mocking
        // IDataProtector's Protect(byte[])/Unprotect(byte[]) plumbing.
        private static IDataProtectionProvider BuildDataProtectionProvider() =>
            DataProtectionProvider.Create("APP.Tests.EsslIntegrationTests");

        private static (EsslAttendanceSyncService Service, Mock<IEsslAttendanceDataSource> DataSourceMock) BuildService(
            Infrastructure.ApplicationDbContext db,
            List<EsslDeviceLogRaw> rowsToReturn)
        {
            var dataSourceMock = new Mock<IEsslAttendanceDataSource>();
            dataSourceMock
                .Setup(x => x.IsEnabledAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            // dbo.AttenInfo is the ONLY punch source: the mock behaves like the real
            // data source (srno watermark + optional LogDateTime window + batch size).
            var attenInfoMock = new Mock<IAttenInfoDataSource>();
            attenInfoMock
                .Setup(x => x.GetPunchesAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(),
                    It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, int afterSrno, DateTime? from, DateTime? to, int batchSize, CancellationToken _) =>
                    rowsToReturn
                        .Where(r => r.DeviceLogId > afterSrno
                                    && (from == null || r.LogDate >= from)
                                    && (to == null || r.LogDate < to))
                        .OrderBy(r => r.DeviceLogId)
                        .Take(batchSize)
                        .ToList());

            // ROOT-CAUSE FIX: EsslAttendanceSyncService.SyncAsync calls
            // IAttendanceProcessorService.ProcessAttendanceWithResultAsync
            // (not the plain bool ProcessAttendanceAsync()) - this mock was
            // stale against an older interface shape and, being a loose
            // (non-Strict) Moq mock, silently returned a null Task for the
            // unconfigured method instead of failing the build/test. Left
            // uncorrected, `await` on that null Task throws a
            // NullReferenceException that SyncAsync's own try/catch around
            // the processing call swallows into an ErrorLog entry - so the
            // assertions below still passed, but for the wrong reason, and
            // "attendance processing after import" was silently never
            // exercised by this whole test class.
            var processorMock = new Mock<IAttendanceProcessorService>();
            processorMock
                .Setup(x => x.ProcessAttendanceWithResultAsync(It.IsAny<int>()))
                .ReturnsAsync(new AttendanceProcessingResultDto { Success = true });

            var errorLogMock = new Mock<IErrorLogService>();
            errorLogMock
                .Setup(x => x.LogAsync(
                    It.IsAny<Exception>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                    It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);

            // ROOT-CAUSE FIX: EsslAttendanceSyncService's constructor now
            // also takes IEsslBulkAttendanceLogWriter (the SQL-Server-only
            // bulk-staging fast path added after this test file was first
            // written) - this test project targets EF Core InMemory, which
            // that path cannot run against anyway, so the mock is set up to
            // THROW, exercising exactly the same "bulk staging unavailable -
            // fall back to the existing EF AddRange/SaveChangesAsync path"
            // branch production already falls back to when
            // EsslBulkStaging.sql's objects aren't deployed yet to an
            // environment.
            var bulkWriterMock = new Mock<IEsslBulkAttendanceLogWriter>();
            bulkWriterMock
                .Setup(x => x.StageAndMergeAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<EsslBulkStageRow>>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Bulk staging SQL objects not available in this test environment (EF InMemory) - by design, forces the EF fallback path."));

            var service = new EsslAttendanceSyncService(
                db,
                dataSourceMock.Object,
                attenInfoMock.Object,
                processorMock.Object,
                errorLogMock.Object,
                BuildConfig(),
                BuildDataProtectionProvider(),
                bulkWriterMock.Object,
                NullLogger<EsslAttendanceSyncService>.Instance);

            return (service, dataSourceMock);
        }

        [Fact]
        public async Task Sync_ImportsMappedPunch_AndFlagsUnmappedEmployee_WithoutDiscardingIt()
        {
            using var fixture = await EsslTestFixture.CreateAsync();

            var now = DateTime.Now;
            var rows = new List<EsslDeviceLogRaw>
            {
                Row(101, EsslTestFixture.MappedBiometricCode, "IN", now.AddMinutes(-30)),
                Row(102, EsslTestFixture.UnmappedBiometricCode, "OUT", now.AddMinutes(-20))
            };

            var (service, _) = BuildService(fixture.Context, rows);

            var result = await service.SyncAsync(new EsslSyncRequestDto(), EsslTestFixture.TenantId, "Test");

            result.Success.Should().BeTrue();
            result.RecordsFound.Should().Be(2);
            result.RecordsImported.Should().Be(2);
            result.UnknownEmployeeCount.Should().Be(1);
            result.ErrorCount.Should().Be(0);

            // Requirement #21 - the unmapped employee's punch must still be
            // preserved, never silently discarded.
            var savedRows = await fixture.Context.BiometricAttendanceLogs.ToListAsync();
            savedRows.Should().HaveCount(2);
            savedRows.Should().Contain(x => x.EmployeeCode == EsslTestFixture.UnmappedBiometricCode);
        }

        [Fact]
        public async Task Sync_IsIdempotent_SecondRunOverSameWindowImportsNothingNew()
        {
            using var fixture = await EsslTestFixture.CreateAsync();

            var now = DateTime.Now;
            var rows = new List<EsslDeviceLogRaw>
            {
                Row(201, EsslTestFixture.MappedBiometricCode, "IN", now.AddMinutes(-30)),
                Row(202, EsslTestFixture.MappedBiometricCode, "OUT", now.AddMinutes(-10))
            };

            var (service, _) = BuildService(fixture.Context, rows);

            var firstRun = await service.SyncAsync(new EsslSyncRequestDto(), EsslTestFixture.TenantId, "Test");
            firstRun.RecordsImported.Should().Be(2);

            // The same AttenInfo rows read again (a manual/historical re-run over the
            // same dates) - "Run 2 -> 0 duplicate punches" imported again.
            var secondRun = await service.SyncAsync(
                new EsslSyncRequestDto { FromDate = now.Date.AddDays(-1), ToDate = now.Date },
                EsslTestFixture.TenantId, "Test");

            secondRun.RecordsImported.Should().Be(0);
            secondRun.RecordsSkipped.Should().Be(2);
            secondRun.DuplicateCount.Should().Be(2);

            var savedRows = await fixture.Context.BiometricAttendanceLogs.ToListAsync();
            savedRows.Should().HaveCount(2, "the second run must not create duplicate rows");

            // An automatic incremental run now resumes after the srno watermark: nothing new to read.
            var thirdRun = await service.SyncAsync(new EsslSyncRequestDto(), EsslTestFixture.TenantId, "Test");
            thirdRun.RecordsFound.Should().Be(0);
        }

        [Fact]
        public async Task Sync_SameEmployeeSamePunchTime_InTwoSrnoRows_ImportsOnlyOnce()
        {
            // AttenInfo can hold two srno rows for one physical punch (same EmployeeCode + LogDateTime).
            using var fixture = await EsslTestFixture.CreateAsync();

            var t = DateTime.Now.AddMinutes(-15);
            var rows = new List<EsslDeviceLogRaw>
            {
                Row(301, EsslTestFixture.MappedBiometricCode, "in", t),
                Row(302, EsslTestFixture.MappedBiometricCode, "in", t)
            };

            var (service, _) = BuildService(fixture.Context, rows);

            var result = await service.SyncAsync(new EsslSyncRequestDto(), EsslTestFixture.TenantId, "Test");

            result.RecordsFound.Should().Be(2);
            result.RecordsImported.Should().Be(1);
            result.DuplicateCount.Should().Be(1);
            (await fixture.Context.BiometricAttendanceLogs.CountAsync()).Should().Be(1);
        }

        [Fact]
        public async Task Sync_MoreThanOneBatch_ImportsEveryRow()
        {
            using var fixture = await EsslTestFixture.CreateAsync();

            var start = DateTime.Now.AddHours(-10);
            var rows = Enumerable.Range(1, 1200)
                .Select(i => Row(1000 + i, EsslTestFixture.MappedBiometricCode, i % 2 == 0 ? "out" : "in", start.AddSeconds(i * 20)))
                .ToList();

            var (service, _) = BuildService(fixture.Context, rows);

            var result = await service.SyncAsync(new EsslSyncRequestDto(), EsslTestFixture.TenantId, "Test");

            result.RecordsFound.Should().Be(1200);
            result.RecordsImported.Should().Be(1200);
            (await fixture.Context.BiometricAttendanceLogs.CountAsync()).Should().Be(1200);
        }

        [Fact]
        public async Task Sync_WhenDisabled_ReturnsWithoutTouchingDatabase()
        {
            using var fixture = await EsslTestFixture.CreateAsync();

            var dataSourceMock = new Mock<IEsslAttendanceDataSource>();
            dataSourceMock
                .Setup(x => x.IsEnabledAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            var processorMock = new Mock<IAttendanceProcessorService>();
            var errorLogMock = new Mock<IErrorLogService>();
            var bulkWriterMock = new Mock<IEsslBulkAttendanceLogWriter>();

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["EsslDatabase:Enabled"] = "false" })
                .Build();

            var service = new EsslAttendanceSyncService(
                fixture.Context, dataSourceMock.Object, new Mock<IAttenInfoDataSource>().Object, processorMock.Object, errorLogMock.Object,
                config, BuildDataProtectionProvider(), bulkWriterMock.Object, NullLogger<EsslAttendanceSyncService>.Instance);

            var result = await service.SyncAsync(new EsslSyncRequestDto(), EsslTestFixture.TenantId, "Test");

            result.Success.Should().BeFalse();
            (await fixture.Context.BiometricAttendanceLogs.CountAsync()).Should().Be(0);
        }

        // ==================================================================
        // ATTENINFO SOURCE / SOURCE-QUALIFIED IDEMPOTENCY
        // ==================================================================

        [Fact]
        public async Task Sync_WhenAttenInfoIsEmpty_SucceedsWithZeroRecords()
        {
            using var fixture = await EsslTestFixture.CreateAsync();

            var (service, _) = BuildService(fixture.Context, new List<EsslDeviceLogRaw>());

            var result = await service.SyncAsync(new EsslSyncRequestDto(), EsslTestFixture.TenantId, "Test");

            result.Success.Should().BeTrue();
            result.RecordsFound.Should().Be(0);
            result.TablesScanned.Should().BeEquivalentTo(new[] { "AttenInfo" });
            (await fixture.Context.BiometricAttendanceLogs.CountAsync()).Should().Be(0);
        }

        [Fact]
        public void BuildDeviceTransactionId_UsesSourceNameAndSrno()
        {
            var raw = new EsslDeviceLogRaw { DeviceLogId = 1427, SourceTable = "AttenInfo" };

            EsslAttendanceSyncService.BuildDeviceTransactionId(raw).Should().Be("ESSL-AttenInfo-1427");
        }

        [Fact]
        public async Task Sync_UsesLogDate_NotDownloadDate_ForAttendanceProcessing()
        {
            // The exact scenario called out by the integration requirement:
            // DeviceLogId 91 / DeviceId 19 / UserId 2, LogDate 2026-08-04,
            // DownloadDate 2026-08-31 (downloaded 27 days after the actual
            // punch). The imported row's PunchTime must be the August 4th
            // LogDate, never the August 31st DownloadDate.
            using var fixture = await EsslTestFixture.CreateAsync();

            var logDate = new DateTime(2026, 8, 4, 16, 14, 9);
            var downloadDate = new DateTime(2026, 8, 31, 18, 30, 9);

            var rows = new List<EsslDeviceLogRaw>
            {
                new()
                {
                    DeviceLogId = 91,
                    DeviceId = 19,
                    UserId = EsslTestFixture.MappedBiometricCode,
                    LogDate = logDate,
                    DownloadDate = downloadDate,
                    Direction = "in",
                    SourceTable = "AttenInfo"
                }
            };

            var (service, _) = BuildService(fixture.Context, rows);

            var result = await service.SyncAsync(
                new EsslSyncRequestDto { FromDate = new DateTime(2026, 8, 1), ToDate = new DateTime(2026, 8, 31) },
                EsslTestFixture.TenantId,
                "Test");

            result.RecordsImported.Should().Be(1);

            var saved = (await fixture.Context.BiometricAttendanceLogs.ToListAsync()).Single();
            saved.PunchTime.Should().Be(logDate);
            saved.DownloadDate.Should().Be(downloadDate);
            saved.SourceTable.Should().Be("AttenInfo");
        }
    }
}
