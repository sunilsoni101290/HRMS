using System.Text.RegularExpressions;
using Application.DTOs.Statutory;
using Domain.Entities;

namespace Application.Services.Statutory
{
    /// <summary>Pure format and business rules for statutory identifiers (no database, unit-testable).</summary>
    public static class StatutoryRules
    {
        public const string KindUAN = "UAN";
        public const string KindESIC = "ESIC";
        public const string KindPF = "PF";

        private static readonly Regex Uan = new(@"^\d{12}$", RegexOptions.Compiled);
        // ESIC IP (Insurance) Number: 17 digits. Older 10-digit numbers were re-issued as 17-digit ones.
        private static readonly Regex Esic = new(@"^\d{17}$", RegexOptions.Compiled);
        // EPFO standard Member ID: 2-letter region + 3-letter office + 7-digit establishment + 3-digit extension + 7-digit account.
        private static readonly Regex PfStandard = new(@"^[A-Z]{5}\d{17}$", RegexOptions.Compiled);
        private static readonly Regex PfGeneral = new(@"^[A-Z0-9]{10,30}$", RegexOptions.Compiled);

        public static string? NormalizeDigits(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            return new string(v.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        }

        public static string? NormalizePfMemberId(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            return new string(v.Where(c => !char.IsWhiteSpace(c) && c != '/' && c != '-').ToArray()).ToUpperInvariant();
        }

        public static string? ValidateUan(string? normalized) =>
            normalized == null || Uan.IsMatch(normalized) ? null : "UAN must be exactly 12 digits.";

        public static string? ValidateEsic(string? normalized) =>
            normalized == null || Esic.IsMatch(normalized) ? null : "ESIC IP Number must be exactly 17 digits.";

        public static string? ValidatePfMemberId(string? normalized)
        {
            if (normalized == null) return null;
            if (PfStandard.IsMatch(normalized) || PfGeneral.IsMatch(normalized)) return null;
            return "PF Member ID must be 10-30 letters or digits (EPFO format example: MHBAN00123450000001234).";
        }

        /// <summary>Shows the last 4 characters only: ********1234.</summary>
        public static string? Mask(string? normalized, int visible = 4)
        {
            if (string.IsNullOrEmpty(normalized)) return null;
            if (normalized.Length <= visible) return new string('X', normalized.Length);
            return new string('X', normalized.Length - visible) + normalized[^visible..];
        }

        /// <summary>
        /// Rules that do not need the database. Format errors, verification values, effective-date logic.
        /// Applicability is never derived from the identifiers: a record with a number and IsPFApplicable = null is valid (pending).
        /// </summary>
        public static List<string> ValidateInput(EmployeeStatutoryInputDto i, bool canVerify)
        {
            var errors = new List<string>();

            var e = ValidateUan(NormalizeDigits(i.UANNumber)); if (e != null) errors.Add(e);
            e = ValidateEsic(NormalizeDigits(i.ESICIPNumber)); if (e != null) errors.Add(e);
            e = ValidatePfMemberId(NormalizePfMemberId(i.PFMemberId)); if (e != null) errors.Add(e);

            if (i.IsPFApplicable == true && !i.PFEffectiveFrom.HasValue)
                errors.Add("PF effective date is required when PF is marked Applicable.");
            if (i.PFEffectiveFrom.HasValue && i.PFEffectiveTo.HasValue && i.PFEffectiveTo < i.PFEffectiveFrom)
                errors.Add("PF effective-to date cannot be before the effective-from date.");

            if (i.IsESICApplicable == true && !i.ESICEffectiveFrom.HasValue)
                errors.Add("ESIC effective date is required when ESIC is marked Applicable.");
            if (i.ESICEffectiveFrom.HasValue && i.ESICEffectiveTo.HasValue && i.ESICEffectiveTo < i.ESICEffectiveFrom)
                errors.Add("ESIC effective-to date cannot be before the effective-from date.");

            if (!string.IsNullOrWhiteSpace(i.PFChangeReason) && !PFChangeReasons.All.Contains(i.PFChangeReason))
                errors.Add("PF change reason is not valid.");

            if (!string.IsNullOrWhiteSpace(i.PFEstablishmentCode) && i.PFEstablishmentCode.Trim().Length > 50)
                errors.Add("PF establishment code is too long (max 50).");
            if (!string.IsNullOrWhiteSpace(i.PFEstablishmentName) && i.PFEstablishmentName.Trim().Length > 150)
                errors.Add("PF establishment name is too long (max 150).");
            if (!string.IsNullOrWhiteSpace(i.Remarks) && i.Remarks.Trim().Length > 500)
                errors.Add("Remarks are too long (max 500).");

            if (canVerify)
            {
                if (!string.IsNullOrWhiteSpace(i.UANVerificationStatus) && !StatutoryVerificationStatuses.All.Contains(i.UANVerificationStatus))
                    errors.Add("UAN verification status is not valid.");
                if (!string.IsNullOrWhiteSpace(i.ESICVerificationStatus) && !StatutoryVerificationStatuses.All.Contains(i.ESICVerificationStatus))
                    errors.Add("ESIC verification status is not valid.");
                if (i.UANVerificationStatus == StatutoryVerificationStatuses.Verified && NormalizeDigits(i.UANNumber) == null)
                    errors.Add("UAN cannot be marked Verified without a UAN number.");
                if (i.ESICVerificationStatus == StatutoryVerificationStatuses.Verified && NormalizeDigits(i.ESICIPNumber) == null)
                    errors.Add("ESIC cannot be marked Verified without an ESIC IP number.");
            }

            return errors;
        }

        /// <summary>Is the flag an explicit true within its effective window on the given date? null / false / outside window = not applicable.</summary>
        public static bool IsEffective(bool? flag, DateTime? from, DateTime? to, DateTime asOf)
        {
            if (flag != true) return false;
            var d = asOf.Date;
            if (from.HasValue && d < from.Value.Date) return false;
            if (to.HasValue && d > to.Value.Date) return false;
            return true;
        }

        public static List<string> PendingItems(bool hasUan, bool hasPfId, bool hasEsic, bool? pfApplicable, bool? esicApplicable)
        {
            var p = new List<string>();
            if (!hasUan && pfApplicable != false) p.Add("UAN");
            if (!hasPfId && pfApplicable == true) p.Add("PF Member ID");
            if (!hasEsic && esicApplicable == true) p.Add("ESIC IP Number");
            if (pfApplicable == null) p.Add("PF applicability");
            if (esicApplicable == null) p.Add("ESIC applicability");
            return p;
        }
    }
}
