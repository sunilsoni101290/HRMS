using System;
using System.Collections.Generic;

namespace Application.DTOs.Attendances
{
    /// <summary>
    /// One punch read directly from an external source table (today: eSSL
    /// dbo.AttenInfo) that is to be applied straight into AttendanceLogs /
    /// Attendances - no intermediate staging table. SourceSystem +
    /// SourceRecordId is the stable idempotency key stored on the resulting
    /// AttendanceLog.
    /// </summary>
    public class SourcePunch
    {
        /// <summary>e.g. "AttenInfo".</summary>
        public string SourceSystem { get; set; } = "";

        /// <summary>Source-unique record id (AttenInfo srno as text).</summary>
        public string SourceRecordId { get; set; } = "";

        /// <summary>Numeric source sequence (srno); used only for stable ordering.</summary>
        public long SourceSequence { get; set; }

        /// <summary>Biometric employee code exactly as the source stores it (mapped via EmployeeBiometricMapping).</summary>
        public string EmployeeCode { get; set; } = "";

        public DateTime PunchTime { get; set; }

        /// <summary>Device identifier when the source has one (informational).</summary>
        public string? DeviceId { get; set; }
    }

    public enum SourcePunchOutcome
    {
        /// <summary>A new AttendanceLog row was written (first-in / last-out changed).</summary>
        Inserted = 1,

        /// <summary>This source punch was already imported (source key or same employee+time) - nothing written.</summary>
        Duplicate = 2,

        /// <summary>Valid punch that falls inside the existing first/last window (or a manual entry was preserved): processed, no new log needed.</summary>
        NoChange = 3,

        /// <summary>No active employee mapping for the source code (or the mapped employee no longer exists).</summary>
        Unmapped = 4,

        /// <summary>Rejected by the attendance rules (for example no shift assigned); retried while still recent.</summary>
        Rejected = 5,

        /// <summary>Unexpected exception; always retried from the source.</summary>
        Failed = 6
    }

    public class SourcePunchOutcomeItem
    {
        public string SourceSystem { get; set; } = "";
        public string SourceRecordId { get; set; } = "";
        public long SourceSequence { get; set; }
        public SourcePunchOutcome Outcome { get; set; }
        public string? Reason { get; set; }
    }

    public class SourcePunchApplyResult
    {
        public List<SourcePunchOutcomeItem> Items { get; } = new();

        public int Inserted { get; set; }
        public int Duplicates { get; set; }
        public int NoChange { get; set; }
        public int Unmapped { get; set; }
        public int Rejected { get; set; }
        public int Failed { get; set; }

        /// <summary>Attendance rows created / updated by the inserted logs ("Attendance Records Processed" = created + updated).</summary>
        public int AttendanceCreated { get; set; }
        public int AttendanceUpdated { get; set; }
    }
}
