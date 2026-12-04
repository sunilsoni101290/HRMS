using Application.DTOs.Attendances;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Interfaces.Attendances
{
    public interface IAttendanceProcessorService
    {
        Task<bool> ProcessAttendanceAsync();

        // Same processing as ProcessAttendanceAsync above (that method is
        // now a thin wrapper over this one - see AttendanceProcessorService),
        // returning the full reconciliation breakdown instead of a bare
        // bool: TotalRawRecords/PendingRecords/MappedRecords/
        // UnmappedRecords/AlreadyProcessed/Duplicates/AttendanceCreated/
        // AttendanceUpdated/AttendanceLogsCreated/Skipped/Failed/
        // SuccessfullyProcessed, plus a bounded per-row failure/skip detail
        // list with the exact reason for each. batchSize defaults to the
        // implementation's own default when 0/omitted.
        Task<AttendanceProcessingResultDto> ProcessAttendanceWithResultAsync(int batchSize = 0);

        // Re-checks EXISTING Attendance rows in [fromDate, toDate] against the raw
        // biometric punches (earliest = FirstIn, latest = LastOut, direction-
        // agnostic) and fixes any whose FirstIn/LastOut are missing or stale,
        // recalculating hours/status. Idempotent; never creates attendance rows
        // and never touches manual entries or the raw punch logs.
        Task<FirstInLastOutReconcileResultDto> ReconcileFirstInLastOutAsync(DateTime fromDate, DateTime toDate, string? employeeId = null, CancellationToken ct = default);

        Task<AttendanceProcessDto>CalculateAttendanceAsync(string employeeId,DateTime date);

        /// <summary>
        /// Direct source import (eSSL AttenInfo -> AttendanceLogs -> Attendances, no
        /// BiometricAttendanceLogs staging): resolves each punch's employee through
        /// EmployeeBiometricMapping, skips punches already imported (SourceSystem +
        /// SourceRecordId, or the same employee/time), applies it through the SAME
        /// attendance rules as every other punch path (ApplyBiometricPunchAsync) and
        /// stamps the resulting AttendanceLog with its source key. Returns one outcome
        /// per punch so the caller can advance its watermark only past punches that
        /// are fully written.
        /// </summary>
        Task<SourcePunchApplyResult> ApplySourcePunchesAsync(string tenantId, IReadOnlyList<SourcePunch> punches, string triggeredBy, CancellationToken ct = default);
    }
}
