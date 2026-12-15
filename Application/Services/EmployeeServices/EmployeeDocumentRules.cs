using System.Text.RegularExpressions;
using Domain.Entities;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.EmployeeServices
{
    /// <summary>Pure rules for employee documents (no I/O): masking, validity / display status, number formats and date checks.
    /// One definition of "expired" and "expiring" for the list, the dashboard counts, the badges and the reminders.</summary>
    public static class EmployeeDocumentRules
    {
        /// <summary>Document types whose number is shown masked in listings and exports (identity, statutory and bank documents).</summary>
        public static readonly HashSet<EmployeeDocumentType> SensitiveTypes = new()
        {
            EmployeeDocumentType.Aadhaar, EmployeeDocumentType.PAN, EmployeeDocumentType.Passport,
            EmployeeDocumentType.DrivingLicense, EmployeeDocumentType.VoterId,
            EmployeeDocumentType.BankPassbook, EmployeeDocumentType.CancelledCheque,
            EmployeeDocumentType.PFDocument, EmployeeDocumentType.ESICDocument
        };

        /// <summary>Personal identity numbers that cannot legitimately belong to two employees.</summary>
        public static readonly HashSet<EmployeeDocumentType> UniqueAcrossEmployees = new()
        {
            EmployeeDocumentType.Aadhaar, EmployeeDocumentType.PAN, EmployeeDocumentType.Passport
        };

        public static bool IsSensitive(EmployeeDocumentType type) => SensitiveTypes.Contains(type);

        /// <summary>The business "today". Server-local date, consistent with the rest of the application.</summary>
        public static DateTime Today() => DateTime.Today;

        public static string Normalize(string? number) =>
            Regex.Replace((number ?? "").Trim().ToUpperInvariant(), @"[\s\-/]", "");

        /// <summary>Aadhaar 4-4-4 style: XXXX-XXXX-1234; anything else: all but the last four characters replaced by X.</summary>
        public static string? Mask(string? number, EmployeeDocumentType type)
        {
            if (string.IsNullOrWhiteSpace(number)) return null;
            if (!IsSensitive(type)) return number.Trim();
            var n = Normalize(number);
            if (n.Length <= 4) return new string('X', n.Length);
            if (type == EmployeeDocumentType.Aadhaar && n.Length == 12 && n.All(char.IsDigit))
                return "XXXX-XXXX-" + n[^4..];
            return new string('X', n.Length - 4) + n[^4..];
        }

        // ---- validity / status -------------------------------------------------------------------------------------------

        public const string NoExpiry = "NoExpiry", Valid = "Valid", Expiring = "Expiring", Expired = "Expired";

        public static string ValidityOf(DateTime? expiry, DateTime today, int expiringDays = 30)
        {
            if (!expiry.HasValue) return NoExpiry;
            var d = expiry.Value.Date;
            if (d < today.Date) return Expired;
            if (d <= today.Date.AddDays(expiringDays)) return Expiring;
            return Valid;
        }

        /// <summary>The single badge shown in the grid. Archived / Inactive win, then Rejected, Expired, Expiring Soon, Pending Verification.</summary>
        public static string DisplayStatus(string documentStatus, string verificationStatus, DateTime? expiry, DateTime today, int expiringDays = 30)
        {
            if (documentStatus == EmployeeDocumentStatuses.Archived) return "Archived";
            if (documentStatus == EmployeeDocumentStatuses.Inactive) return "Inactive";
            if (verificationStatus == DocumentVerificationStatuses.Rejected) return "Rejected";
            var v = ValidityOf(expiry, today, expiringDays);
            if (v == Expired) return "Expired";
            if (v == Expiring) return "Expiring Soon";
            if (verificationStatus == DocumentVerificationStatuses.Pending) return "Pending Verification";
            return "Active";
        }

        // ---- validation ------------------------------------------------------------------------------------------------

        public static string? ValidateDates(DateTime? issue, DateTime? expiry)
        {
            if (issue.HasValue && expiry.HasValue && expiry.Value.Date < issue.Value.Date)
                return "Expiry Date cannot be earlier than Issue Date.";
            return null;
        }

        private static readonly Regex Pan = new(@"^[A-Z]{5}\d{4}[A-Z]$", RegexOptions.Compiled);

        /// <summary>Format check for the two numbers with a fixed national format; every other type is free text.</summary>
        public static string? ValidateNumber(EmployeeDocumentType type, string? number)
        {
            if (string.IsNullOrWhiteSpace(number)) return null;
            var n = Normalize(number);
            if (type == EmployeeDocumentType.Aadhaar && !(n.Length == 12 && n.All(char.IsDigit)))
                return "Aadhaar number must be 12 digits.";
            if (type == EmployeeDocumentType.PAN && !Pan.IsMatch(n))
                return "PAN must be in the format ABCDE1234F.";
            return null;
        }

        public static string NumberRule(EmployeeDocumentType type) => type switch
        {
            EmployeeDocumentType.Aadhaar => "12 digits, unique per employee",
            EmployeeDocumentType.PAN => "ABCDE1234F, unique per employee",
            EmployeeDocumentType.Passport => "Unique per employee",
            _ => "Free text"
        };

        public static string? ValidateStatus(string? status) =>
            string.IsNullOrWhiteSpace(status) || EmployeeDocumentStatuses.All.Contains(status) ? null : "Invalid document status.";

        public static string? ValidateVerification(string? status) =>
            string.IsNullOrWhiteSpace(status) || DocumentVerificationStatuses.All.Contains(status) ? null : "Invalid verification status.";

        public static string TypeText(EmployeeDocumentType t) => t switch
        {
            EmployeeDocumentType.Aadhaar => "Aadhaar Card",
            EmployeeDocumentType.PAN => "PAN Card",
            EmployeeDocumentType.DrivingLicense => "Driving Licence",
            EmployeeDocumentType.VoterId => "Voter ID",
            EmployeeDocumentType.PFDocument => "PF / UAN Document",
            EmployeeDocumentType.ESICDocument => "ESIC Document",
            _ => Regex.Replace(t.ToString(), "(?<=[a-z])(?=[A-Z])", " ")
        };

        /// <summary>Accepts the enum name, the friendly text or the number ("Aadhaar", "Aadhaar Card", "1"). Used by Excel import.</summary>
        public static bool TryParseType(string? text, out EmployeeDocumentType type)
        {
            type = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var key = Regex.Replace(text.Trim(), @"[\s_\-/]", "").ToLowerInvariant();
            foreach (EmployeeDocumentType t in Enum.GetValues(typeof(EmployeeDocumentType)))
            {
                if (Regex.Replace(t.ToString(), @"[\s_\-/]", "").ToLowerInvariant() == key
                    || Regex.Replace(TypeText(t), @"[\s_\-/]", "").ToLowerInvariant() == key)
                { type = t; return true; }
            }
            if (int.TryParse(text.Trim(), out var i) && Enum.IsDefined(typeof(EmployeeDocumentType), i))
            { type = (EmployeeDocumentType)i; return true; }
            return false;
        }

        /// <summary>A stored file name for a ZIP / download: no path parts, no characters illegal on Windows, never empty.</summary>
        public static string SafeFileName(string? name, string fallback = "document")
        {
            var n = Path.GetFileName((name ?? "").Replace('\\', '/'));
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            n = n.Trim().TrimEnd('.');
            return string.IsNullOrEmpty(n) ? fallback : n.Length > 150 ? n[..150] : n;
        }
    }
}
