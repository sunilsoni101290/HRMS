using Application.DTOs.Payroll;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Pure, deterministic CTC -> salary breakup calculation (decimal only, no
    /// database, no I/O). Rules come from <see cref="CtcPolicySettings"/>;
    /// nothing from the Excel sample (Basic %, HRA %, allowances) is hardcoded.
    ///
    /// Annual CTC = Annual Gross + Annual Employer Benefits (Sheet1, E28).
    /// Gross is solved backwards from CTC. Because ESI depends on gross and PF
    /// on basic (which depends on gross), the engine solves the four linear
    /// regimes (ESI on/off x PF capped/uncapped) and keeps the self-consistent
    /// one - no circular formula, no iteration on the statutory boundaries.
    /// </summary>
    public static class CtcSalaryCalculationEngine
    {
        public static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        public static List<string> ValidatePolicy(CtcPolicySettings p)
        {
            var e = new List<string>();

            if (p.BasicMethod == CtcBasicMethod.FixedMonthly)
            {
                if (p.BasicFixedMonthly is null or <= 0)
                    e.Add("Basic salary rule is not configured (fixed monthly amount missing).");
            }
            else if (p.BasicMethod == CtcBasicMethod.PercentOfGross || p.BasicMethod == CtcBasicMethod.PercentOfCtc)
            {
                if (p.BasicPercent is null or <= 0 or > 100)
                    e.Add("Basic salary rule is not configured (percentage missing or invalid).");
            }
            else e.Add("Basic salary calculation method is invalid.");

            if (p.HraMethod == CtcHraMethod.FixedMonthly)
            {
                if (p.HraFixedMonthly is null or < 0)
                    e.Add("HRA rule is not configured (fixed monthly amount missing).");
            }
            else if (p.HraMethod == CtcHraMethod.PercentOfBasic || p.HraMethod == CtcHraMethod.PercentOfGross)
            {
                if (p.HraPercent is null or < 0 or > 100)
                    e.Add("HRA rule is not configured (percentage missing or invalid).");
            }
            else e.Add("HRA calculation method is invalid.");

            if (p.TransportMonthly < 0 || p.MedicalMonthly < 0 || p.SpecialMonthly < 0)
                e.Add("Fixed allowances cannot be negative.");

            if (p.PfBasicCeiling < 0 || p.EmployeePfRate < 0 || p.EmployerPfRate < 0)
                e.Add("PF settings are invalid.");
            else if (p.PfEnabled && p.PfBasicCeiling > 0)
            {
                decimal eeExpected = R(p.PfBasicCeiling * p.EmployeePfRate / 100m);
                decimal erExpected = R(p.PfBasicCeiling * p.EmployerPfRate / 100m);
                if (Math.Abs(p.EmployeePfMax - eeExpected) > 0.01m)
                    e.Add($"Employee PF max ({p.EmployeePfMax:0.00}) must equal PF ceiling x rate ({eeExpected:0.##}); otherwise PF jumps above the cap just below the ceiling.");
                if (Math.Abs(p.EmployerPfMax - erExpected) > 0.01m)
                    e.Add($"Employer PF max ({p.EmployerPfMax:0.00}) must equal PF ceiling x rate ({erExpected:0.##}).");
            }

            if (p.EsiGrossLimit <= 0 || p.EmployeeEsiRate < 0 || p.EmployerEsiRate < 0)
                e.Add("ESI settings are invalid.");

            if (p.GratuityRate < 0) e.Add("Gratuity rate cannot be negative.");

            return e;
        }

        public static CtcCalculationResult Calculate(
            decimal annualCtc,
            CtcPolicySettings p,
            decimal professionalTaxMonthly = 0m,
            decimal tdsMonthly = 0m)
        {
            var res = new CtcCalculationResult
            {
                AnnualCtc = annualCtc,
                PolicyId = p.PolicyId,
                PolicyVersion = p.Version
            };

            if (annualCtc <= 0)
                res.Errors.Add("Annual CTC must be greater than zero.");

            res.Errors.AddRange(ValidatePolicy(p));
            if (professionalTaxMonthly < 0 || tdsMonthly < 0)
                res.Errors.Add("Professional Tax and TDS cannot be negative.");

            if (res.Errors.Count > 0)
                return res;

            decimal m = annualCtc / 12m;
            res.MonthlyCtc = R(m);

            // Basic = a * Gross + b
            decimal a = 0m, b = 0m;
            switch (p.BasicMethod)
            {
                case CtcBasicMethod.PercentOfGross: a = p.BasicPercent!.Value / 100m; break;
                case CtcBasicMethod.PercentOfCtc: b = m * p.BasicPercent!.Value / 100m; break;
                default: b = p.BasicFixedMonthly!.Value; break;
            }

            // Professional Tax borne inside CTC (employer share) - optional policy setting
            decimal ptEr = p.EmployerPtInCtc ? R(professionalTaxMonthly) : 0m;

            decimal g = p.GratuityRate / 100m;
            decimal rEr = p.EmployerPfRate / 100m;
            decimal eEr = p.EmployerEsiRate / 100m;

            // ---- solve gross over the four regimes ----
            var candidates = new List<(decimal gross, bool esi, bool capped)>();

            foreach (bool esiOn in p.EsiEnabled ? new[] { false, true } : new[] { false })
            {
                // PfBasicCeiling <= 0 means no cap: PF is always Basic x rate
                foreach (bool capped in p.PfEnabled && p.PfBasicCeiling > 0 ? new[] { false, true } : new[] { false })
                {
                    decimal coef = 1m + g * a
                                   + (p.PfEnabled && !capped ? rEr * a : 0m)
                                   + (esiOn ? eEr * a : 0m);

                    decimal rhs = m - p.OtherEmployerBenefitsMonthly - ptEr - g * b
                                  - (esiOn ? eEr * b : 0m)
                                  - (p.PfEnabled ? (capped ? p.EmployerPfMax : rEr * b) : 0m);

                    if (coef <= 0m) continue;

                    decimal gross = rhs / coef;
                    if (gross <= 0m) continue;

                    decimal basic = a * gross + b;

                    bool esiOk = !p.EsiEnabled || (esiOn == (basic < p.EsiGrossLimit));
                    bool pfOk = !p.PfEnabled || (capped == (p.PfBasicCeiling > 0 && basic >= p.PfBasicCeiling));

                    if (esiOk && pfOk)
                        candidates.Add((gross, esiOn, capped));
                }
            }

            if (candidates.Count == 0)
            {
                res.Errors.Add("CTC is too low for the configured fixed components, or the salary rules cannot be balanced.");
                return res;
            }

            var chosen = p.PreferEsiAtBoundary
                ? candidates.OrderByDescending(c => c.esi).First()
                : candidates.OrderBy(c => c.esi).First();

            if (candidates.Count > 1 && candidates.Select(c => c.esi).Distinct().Count() > 1)
                res.Warnings.Add(p.PreferEsiAtBoundary
                    ? "CTC lies at the ESI boundary; ESI-applicable Basic was chosen (policy)."
                    : "CTC lies at the ESI boundary; Basic above the ESI limit was chosen (policy).");

            decimal gross0 = R(chosen.gross);
            bool esiApplied = chosen.esi;
            if (!p.EsiEnabled)
                res.Warnings.Add("ESI is not applied: 'ESI applicable' is switched off in the policy.");
            else if (!esiApplied)
                res.Warnings.Add($"ESI is not applied: monthly Basic {R(a * gross0 + b):N2} is not below the ESI limit {p.EsiGrossLimit:N2}. ESI is calculated on Basic and applies automatically only when Basic is below the limit.");

            // ---- build components, then absorb rounding residue so CTC reconciles ----
            decimal basicAmt = 0, hra = 0, other = 0, grossAmt = gross0;
            decimal empPf = 0, empEsi = 0, erPf = 0, erEsi = 0, gratuity = 0, ebTotal = 0;

            // Pass 0 solves "Other Allowance" as the balancing figure. If that comes out negative (fixed components exceed the
            // gross available for this CTC) and negatives are not allowed, pass 1 sets Other Allowance to 0 and calculates every
            // component from the fixed ones; the CTC difference is then reported instead of failing the whole calculation.
            bool otherFloored = false;
            for (int pass = 0; pass < 2; pass++)
            {
            for (int i = 0; i < 4; i++)
            {
                basicAmt = R(a * grossAmt + b);

                hra = p.HraMethod switch
                {
                    CtcHraMethod.PercentOfBasic => R(basicAmt * p.HraPercent!.Value / 100m),
                    CtcHraMethod.PercentOfGross => R(grossAmt * p.HraPercent!.Value / 100m),
                    _ => R(p.HraFixedMonthly!.Value)
                };

                decimal fixedOther = basicAmt + hra + R(p.TransportMonthly) + R(p.MedicalMonthly) + R(p.SpecialMonthly);
                other = R(grossAmt - fixedOther);
                if (otherFloored) { other = 0m; grossAmt = fixedOther; esiApplied = p.EsiEnabled && basicAmt < p.EsiGrossLimit; }

                // PF on actual Basic (ceiling <= 0 = no cap); with a ceiling: IF(Basic < ceiling, Basic * rate, max)
                empPf = !p.PfEnabled ? 0m
                      : p.PfBasicCeiling <= 0 || basicAmt < p.PfBasicCeiling ? R(basicAmt * p.EmployeePfRate / 100m) : R(p.EmployeePfMax);
                erPf = !p.PfEnabled ? 0m
                      : p.PfBasicCeiling <= 0 || basicAmt < p.PfBasicCeiling ? R(basicAmt * p.EmployerPfRate / 100m) : R(p.EmployerPfMax);

                empEsi = esiApplied ? R(basicAmt * p.EmployeeEsiRate / 100m) : 0m;
                erEsi = esiApplied ? R(basicAmt * p.EmployerEsiRate / 100m) : 0m;
                gratuity = R(basicAmt * p.GratuityRate / 100m);

                ebTotal = erPf + erEsi + gratuity + R(p.OtherEmployerBenefitsMonthly) + ptEr;

                if (otherFloored) continue;
                decimal residual = R(m - (grossAmt + ebTotal));
                if (residual == 0m) break;
                grossAmt += residual;
            }
            if (!otherFloored && other < 0m && !p.AllowNegativeOtherAllowance) { otherFloored = true; continue; }
            break;
            }

            if (grossAmt <= 0m)
            {
                res.Errors.Add("Gross salary would be zero or negative for this CTC.");
                return res;
            }

            decimal pt = R(professionalTaxMonthly);
            decimal tds = R(tdsMonthly);
            decimal dedTotal = empPf + empEsi + pt + tds;
            decimal net = grossAmt - dedTotal;

            if (net < 0m)
                res.Errors.Add("Net salary would be negative for this CTC.");

            // ---- lines ----
            string basicRule = p.BasicMethod switch
            {
                CtcBasicMethod.PercentOfGross => $"{p.BasicPercent:0.00}% of Gross",
                CtcBasicMethod.PercentOfCtc => $"{p.BasicPercent:0.00}% of CTC",
                _ => "Fixed"
            };
            string hraRule = p.HraMethod switch
            {
                CtcHraMethod.PercentOfBasic => $"{p.HraPercent:0.00}% of Basic",
                CtcHraMethod.PercentOfGross => $"{p.HraPercent:0.00}% of Gross",
                _ => "Fixed"
            };

            void Add(List<CtcComponentLine> list, string code, string name, string group, string rule, decimal monthly)
                => list.Add(new CtcComponentLine
                {
                    Code = code, Name = name, Group = group, Rule = rule,
                    Monthly = monthly, Annual = monthly * 12m
                });

            Add(res.Earnings, "BASIC", "Basic Salary", "Earning", basicRule, basicAmt);
            Add(res.Earnings, "HRA", "HRA", "Earning", hraRule, hra);
            Add(res.Earnings, "TRANSPORT", "Transport Allowance", "Earning", "Fixed", R(p.TransportMonthly));
            Add(res.Earnings, "MEDICAL", "Medical Allowance", "Earning", "Fixed", R(p.MedicalMonthly));
            Add(res.Earnings, "SPECIAL", "Special Allowance", "Earning", "Fixed", R(p.SpecialMonthly));
            Add(res.Earnings, "OTHER", "Other Allowance", "Earning", "Balancing", other);

            Add(res.Deductions, "EPF", "Provident Fund (Employee)", "Deduction", p.PfBasicCeiling > 0 ? $"{p.EmployeePfRate:0.00}% of Basic (max {p.EmployeePfMax:0.00})" : $"{p.EmployeePfRate:0.00}% of Basic", empPf);
            Add(res.Deductions, "ESI", "ESI (Employee)", "Deduction", $"{p.EmployeeEsiRate:0.00}% of Basic (below {p.EsiGrossLimit:0.00})", empEsi);
            Add(res.Deductions, "PT", "Professional Tax", "Deduction", "State rule", pt);
            Add(res.Deductions, "TDS", "TDS", "Deduction", "Configured", tds);

            Add(res.EmployerBenefits, "EPF_ER", "Provident Fund (Employer)", "EmployerBenefit", p.PfBasicCeiling > 0 ? $"{p.EmployerPfRate:0.00}% of Basic (max {p.EmployerPfMax:0.00})" : $"{p.EmployerPfRate:0.00}% of Basic", erPf);
            Add(res.EmployerBenefits, "ESI_ER", "ESI (Employer)", "EmployerBenefit", $"{p.EmployerEsiRate:0.00}% of Basic (below {p.EsiGrossLimit:0.00})", erEsi);
            Add(res.EmployerBenefits, "GRATUITY", "Gratuity", "EmployerBenefit", $"{p.GratuityRate:0.00}% of Basic", gratuity);
            Add(res.EmployerBenefits, "OTHER_ER", "Other Benefits", "EmployerBenefit", "Configured", R(p.OtherEmployerBenefitsMonthly));
            if (p.EmployerPtInCtc)
                Add(res.EmployerBenefits, "PT_ER", "Professional Tax (Employer)", "EmployerBenefit", "Included in CTC", ptEr);

            res.MonthlyGross = grossAmt;
            res.AnnualGross = grossAmt * 12m;
            res.MonthlyEmployeeDeductions = dedTotal;
            res.AnnualEmployeeDeductions = dedTotal * 12m;
            res.MonthlyNet = net;
            res.AnnualNet = net * 12m;
            res.MonthlyEmployerBenefits = ebTotal;
            res.AnnualEmployerBenefits = ebTotal * 12m;

            res.CalculatedAnnualCtc = res.AnnualGross + res.AnnualEmployerBenefits;
            res.Difference = annualCtc - res.CalculatedAnnualCtc;
            res.Reconciled = Math.Abs(res.Difference) <= p.RoundingTolerance;

            res.EsiApplied = esiApplied;
            res.PfCapped = p.PfEnabled && p.PfBasicCeiling > 0 && basicAmt >= p.PfBasicCeiling;

            if (otherFloored)
                res.Warnings.Add($"Other Allowance would be negative, so it is set to 0. The fixed components (Basic, HRA, Transport, Medical, Special) plus employer benefits come to {res.CalculatedAnnualCtc:N2} a year, which is {Math.Abs(res.Difference):N2} {(res.Difference < 0 ? "above" : "below")} the entered CTC {annualCtc:N2}. Raise the CTC or reduce the fixed components; this structure cannot be saved while it does not reconcile.");
            else if (!res.Reconciled)
                res.Errors.Add($"Annual CTC does not reconcile (difference {res.Difference:0.00}).");

            if (professionalTaxMonthly == 0m)
                res.Warnings.Add("Professional Tax is 0 (no state rule applies or none configured).");

            res.IsValid = res.Errors.Count == 0;
            return res;
        }
    }
}
