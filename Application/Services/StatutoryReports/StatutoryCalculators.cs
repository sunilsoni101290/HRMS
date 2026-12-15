using Domain.Entities;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.StatutoryReports
{
    /// <summary>Salary-component code conventions used to pick statutory lines out of PayrollDetail (codes only - never rates).</summary>
    public static class StatutoryComponentCodes
    {
        public static readonly string[] EmployeePf = { "EPF", "PF", "EPF_EE", "EMPLOYEE_PF" };
        public static readonly string[] EmployeeEsi = { "ESI", "ESIC", "ESI_EE" };
        public static readonly string[] ProfessionalTax = { "PT" };
        public static readonly string[] Lwf = { "LWF", "LWF_EE" };
        public static readonly string[] Tds = { "TDS" };
        public static readonly string[] Basic = { "BASIC", "DA" };
    }

    public class ContributionResult
    {
        public decimal PfBase { get; set; }            // wages actually used as the PF base (capped or actual)
        public decimal CappedWages { get; set; }       // min(PF wages, ceiling)
        public decimal Ceiling { get; set; }
        public decimal ExpectedEmployeePf { get; set; }
        public decimal EmployerEpf { get; set; }
        public decimal EmployerEps { get; set; }
        public decimal Edli { get; set; }
        public decimal Admin { get; set; }
        public decimal TotalEmployerPf => EmployerEpf + EmployerEps + Edli + Admin;
        public decimal EsiCeiling { get; set; }
        public decimal ExpectedEmployeeEsi { get; set; }
        public decimal EmployerEsi { get; set; }
        public decimal EmployerLwf { get; set; }
        public bool HasConfig { get; set; }
    }

    /// <summary>
    /// Employer-side PF / ESI / LWF amounts from the effective-dated CtcStatutoryConfig (the same configuration and the same formulas as
    /// CtcStatutoryEngine, so reports reconcile with the CTC Builder). The employee side is NEVER recomputed: it is read from the processed payroll.
    /// </summary>
    public static class StatutoryContributionCalculator
    {
        static decimal R(decimal v, int d = 2) => Math.Round(v, d, MidpointRounding.AwayFromZero);

        /// <summary>Approved config in force for the payroll month (latest EffectiveFrom wins).</summary>
        public static CtcStatutoryConfig? Resolve(IReadOnlyList<CtcStatutoryConfig> configs, int year, int month)
        {
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1).AddDays(-1);
            return configs.Where(c => c.EffectiveFrom.Date <= end && (c.EffectiveTo == null || c.EffectiveTo.Value.Date >= start))
                          .OrderByDescending(c => c.EffectiveFrom).FirstOrDefault();
        }

        public static ContributionResult Compute(CtcStatutoryConfig? c, decimal pfWages, decimal esiWages, decimal grossWages,
                                                 decimal employeePfDeducted, decimal employeeEsiDeducted, decimal employeeLwfDeducted)
        {
            var r = new ContributionResult();
            if (c == null) return r;
            r.HasConfig = true;
            r.Ceiling = c.PfWageCeiling;
            r.CappedWages = c.PfWageCeiling > 0 ? Math.Min(pfWages, c.PfWageCeiling) : pfWages;

            if (employeePfDeducted > 0)
            {
                // The member contributes on actual wages (above ceiling) only when what payroll deducted exceeds the ceiling-based amount.
                var cappedEe = R(r.CappedWages * c.EmployeePfRate, 0);
                r.PfBase = employeePfDeducted > cappedEe + 1m ? pfWages : r.CappedWages;
                r.ExpectedEmployeePf = R(r.PfBase * c.EmployeePfRate, 0);
                r.EmployerEps = R(r.CappedWages * c.EpsRate, 0);
                r.EmployerEpf = R(r.PfBase * c.EmployerPfRate, 0) - r.EmployerEps;   // employer rate is the total (EPF + EPS) share
                r.Edli = R(r.CappedWages * c.EdliRate);
                r.Admin = R(r.PfBase * c.PfAdminRate);
            }

            r.EsiCeiling = c.EsiWageCeiling;
            if (employeeEsiDeducted > 0)
            {
                var w = esiWages > 0 ? esiWages : grossWages;
                r.ExpectedEmployeeEsi = Math.Ceiling(R(w * c.EmployeeEsiRate, 4));
                r.EmployerEsi = Math.Ceiling(R(w * c.EmployerEsiRate, 4));
            }
            if (c.LwfApplicable && employeeLwfDeducted > 0) r.EmployerLwf = R(employeeLwfDeducted * c.LwfEmployerMultiple);
            return r;
        }
    }

    // ------------------------------------------------------------------ Gratuity ------------------------------------------------------------------

    /// <summary>
    /// One effective-dated version of the gratuity eligibility rules. Versions are kept (never edited) so historical reports do not change when a
    /// new notification is added: append a new version with its EffectiveFrom. Wage divisor/days (26 / 15) still come from CtcStatutoryConfig.
    /// </summary>
    public sealed record GratuityRuleVersion(DateTime EffectiveFrom, decimal MinServiceYears, decimal FixedTermMinYears, decimal MaxAmount, string Source);

    public static class GratuityRules
    {
        public static readonly IReadOnlyList<GratuityRuleVersion> Versions = new List<GratuityRuleVersion>
        {
            new(new DateTime(1972, 9, 16), 5m, 5m, 350000m,  "Payment of Gratuity Act, 1972"),
            new(new DateTime(2010, 5, 24), 5m, 5m, 1000000m, "Payment of Gratuity (Amendment) Act, 2009 - ceiling Rs 10 lakh"),
            new(new DateTime(2018, 3, 29), 5m, 5m, 2000000m, "Payment of Gratuity (Amendment) Act, 2018 - ceiling Rs 20 lakh"),
            new(new DateTime(2025, 11, 21), 5m, 1m, 2000000m, "Code on Social Security, 2020 - fixed-term employees eligible after 1 year (pro rata); verify against the latest notification"),
        };

        public static GratuityRuleVersion Resolve(DateTime asOn)
            => Versions.Where(v => v.EffectiveFrom <= asOn).OrderByDescending(v => v.EffectiveFrom).FirstOrDefault() ?? Versions[0];
    }

    public class GratuityResult
    {
        public int CompletedYears { get; set; }
        public int ExtraMonths { get; set; }
        public decimal ServiceYears { get; set; }          // exact (decimal) for display
        public int CountedYears { get; set; }              // completed years, +1 when the extra period is more than 6 months
        public decimal Wage { get; set; }
        public decimal Amount { get; set; }                // formula result, capped
        public bool Capped { get; set; }
        public bool Eligible { get; set; }
        public string Status { get; set; } = "";
        public string Basis { get; set; } = "";
        public decimal Divisor { get; set; }
        public decimal Days { get; set; }
        public decimal MaxAmount { get; set; }
    }

    public static class GratuityCalculator
    {
        public static bool Covered(EmploymentType t)
            => t is not (EmploymentType.Intern or EmploymentType.Freelancer or EmploymentType.Consultant or EmploymentType.Apprentice or EmploymentType.Outsourced);

        public static bool FixedTerm(EmploymentType t) => t is EmploymentType.Contract or EmploymentType.Temporary;

        /// <param name="reason">Resignation | Retirement | Death | Disablement | Termination (null = Resignation)</param>
        public static GratuityResult Calculate(DateTime doj, DateTime calcDate, decimal monthlyWage, EmploymentType type, string? reason,
                                               decimal days, decimal divisor)
        {
            var rule = GratuityRules.Resolve(calcDate);
            var res = new GratuityResult { Wage = monthlyWage, Divisor = divisor <= 0 ? 26m : divisor, Days = days <= 0 ? 15m : days, MaxAmount = rule.MaxAmount };

            if (calcDate < doj) { res.Status = "Not Applicable"; res.Basis = "Calculation date is before the date of joining."; return res; }

            int months = (calcDate.Year - doj.Year) * 12 + (calcDate.Month - doj.Month) - (calcDate.Day < doj.Day ? 1 : 0);
            months = Math.Max(0, months);
            res.CompletedYears = months / 12;
            res.ExtraMonths = months % 12;
            var extraDays = (calcDate.Date - doj.Date.AddMonths(months)).Days;
            res.ServiceYears = Math.Round((decimal)(calcDate.Date - doj.Date).TotalDays / 365.25m, 2);
            bool roundUp = res.ExtraMonths > 6 || (res.ExtraMonths == 6 && extraDays > 0);   // "more than six months" counts as a full year
            res.CountedYears = res.CompletedYears + (roundUp ? 1 : 0);

            reason = string.IsNullOrWhiteSpace(reason) ? "Resignation" : reason.Trim();
            bool special = reason.Equals("Death", StringComparison.OrdinalIgnoreCase) || reason.Equals("Disablement", StringComparison.OrdinalIgnoreCase);

            if (!Covered(type))
            {
                res.Status = "Not Applicable";
                res.Basis = $"{type} is not an employee category covered for gratuity.";
                return res;
            }

            decimal minYears = FixedTerm(type) ? rule.FixedTermMinYears : rule.MinServiceYears;
            if (special) { res.Eligible = true; res.Basis = $"{reason}: no minimum service period applies."; }
            else if (res.ServiceYears >= minYears || res.CompletedYears >= minYears)
            { res.Eligible = true; res.Basis = FixedTerm(type) ? $"Fixed-term employee: eligible after {minYears:0.##} year(s) of service." : $"Completed {minYears:0.##} years of continuous service."; }
            else
            {
                res.Eligible = false;
                var remaining = Math.Max(0m, minYears - res.ServiceYears);
                res.Basis = $"Needs {minYears:0.##} years (fixed-term: {rule.FixedTermMinYears:0.##}); {remaining:0.##} year(s) to go.";
            }
            res.Status = res.Eligible ? "Eligible" : "Not Yet Eligible";

            var raw = Math.Round(monthlyWage / res.Divisor * res.Days * res.CountedYears, 2, MidpointRounding.AwayFromZero);
            res.Capped = rule.MaxAmount > 0 && raw > rule.MaxAmount;
            res.Amount = res.Capped ? rule.MaxAmount : raw;
            return res;
        }
    }
}
