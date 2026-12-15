using Application.DTOs.Payroll;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Pure decimal engine reproducing Prosaec_Salary_Structure_2026.xlsx (Solver + Salary Structure sheets) with
    /// every rate/limit read from <see cref="CtcStatutorySettings"/> (effective-dated data), nothing hardcoded.
    /// Employer contributions and provisions are INSIDE CTC; Special Allowance is the balance of the solved gross.
    /// The circular "gross = CTC - employer cost" is solved by the same fixed-point iteration as the workbook (15 steps,
    /// no circular reference) for the four ESI/Bonus flag scenarios; the first self-consistent scenario wins.
    /// LOP uses the CALENDAR days of the payroll month (input PayrollYear/PayrollMonth): LOP deduction = monthly / calendar days x LOP days (see PayrollPolicy).
    /// Only when no payroll month is supplied does it fall back to the configured divisor.
    /// </summary>
    public static class CtcStatutoryEngine
    {
        static decimal R(decimal v, int d = 2) => Math.Round(v, d, MidpointRounding.AwayFromZero);
        static decimal RoundUp0(decimal v) => Math.Ceiling(R(v, 4));           // Excel ROUNDUP(ROUND(x,4),0)

        public static decimal MinWage(CtcStatutorySettings s, CtcSkill k) => k switch
        {
            CtcSkill.SemiSkilled => s.MinWageSemiSkilled,
            CtcSkill.Skilled => s.MinWageSkilled,
            CtcSkill.HighlySkilled => s.MinWageHighlySkilled,
            _ => s.MinWageUnskilled
        };

        static decimal Wages(CtcStatutorySettings s, decimal basic, decimal gross)
            => s.CodeWages ? Math.Max(basic, gross - (s.HraPctOfBasic + s.ConveyancePctOfBasic) * basic) : basic;

        static decimal PfBase(CtcStatutorySettings s, CtcStatutoryInput i, decimal wages)
        {
            if (PfApplicable(s, i, wages) == 0) return 0m;
            return i.PfPolicy == PfWagePolicy.Actual ? wages : Math.Min(wages, s.PfWageCeiling);
        }
        static int PfApplicable(CtcStatutorySettings s, CtcStatutoryInput i, decimal wages)
            => i.PfPolicy == PfWagePolicy.NotApplicable && wages > s.PfWageCeiling ? 0 : 1;

        /// <summary>Employer cost for a (gross, wages, flags) combination - the Solver "Cost" column.</summary>
        static decimal Cost(CtcStatutorySettings s, CtcStatutoryInput i, decimal minWage, decimal gross, decimal wages, int esi, int bonus)
        {
            int pf = PfApplicable(s, i, wages);
            decimal b = PfBase(s, i, wages);
            decimal c = b * s.EmployerPfRate;
            if (s.IncludeEdliAdminInCtc) c += pf * Math.Min(wages, s.PfWageCeiling) * s.EdliRate + b * s.PfAdminRate;
            c += esi * wages * s.EmployerEsiRate;
            if (s.LwfApplicable) c += Math.Min(gross * s.LwfEmployeeRate, s.LwfEmployeeCap) * s.LwfEmployerMultiple;
            if (s.IncludeGratuityInCtc) c += wages * s.GratuityDays / s.GratuityDivisor / 12m;
            if (s.IncludeBonusInCtc) c += bonus * Math.Min(wages, Math.Max(s.BonusCalcFloor, minWage)) * s.BonusRate;
            return c;
        }

        public static CtcStatutoryResult Calculate(CtcStatutorySettings s, CtcStatutoryInput i)
        {
            // Divisor = calendar days of the payroll month (28-31). The configured FixedDivisor is only the fallback when no month is supplied.
            int divisor = i.PayrollYear is > 0 && i.PayrollMonth is >= 1 and <= 12
                ? DateTime.DaysInMonth(i.PayrollYear.Value, i.PayrollMonth.Value)
                : s.FixedDivisor;
            var res = new CtcStatutoryResult { CtcEntered = i.MonthlyCtc, ConfigName = s.ConfigName, ConfigEffectiveFrom = s.ConfigEffectiveFrom, ConfigState = s.ConfigState, FixedDivisor = divisor };
            if (i.MonthlyCtc <= 0) res.Errors.Add("CTC must be greater than zero.");
            if (s.FixedDivisor <= 0) res.Errors.Add("Fixed salary divisor must be greater than zero.");
            if (s.BasicPctOfCtc < 0.5m) res.Errors.Add("Basic must be at least 50% of CTC (wage definition).");
            if (i.LopDays < 0 || i.LopDays > divisor) res.Errors.Add("LOP days must be between 0 and the divisor.");
            decimal minWage = MinWage(s, i.Skill);
            if (minWage <= 0) res.Errors.Add("Minimum wage is not configured for the selected skill category.");
            if (res.Errors.Count > 0) return res;

            decimal esiCeil = i.Disabled ? s.EsiWageCeilingDisabled : s.EsiWageCeiling;
            int esiMin = (minWage <= esiCeil || i.AlreadyEsiCovered) ? 1 : 0;
            int bonMin = minWage <= s.BonusEligibilityLimit ? 1 : 0;

            // lowest lawful CTC = min wage + employer cost when wages = gross = min wage (rounded up to the rupee)
            decimal lowest = Math.Ceiling(minWage + Cost(s, i, minWage, minWage, minWage, esiMin, bonMin));
            decimal ctc = Math.Max(i.MonthlyCtc, lowest);
            decimal basic = R(Math.Max(ctc * s.BasicPctOfCtc, minWage));

            // four scenarios S1..S4 = (ESI,Bonus) = (1,1) (1,0) (0,1) (0,0)
            var scen = new (int esi, int bon)[] { (1, 1), (1, 0), (0, 1), (0, 0) };
            decimal solved = 0m; int chosen = 3;
            var grosses = new decimal[4];
            for (int k = 0; k < 4; k++)
            {
                decimal g = ctc;
                for (int it = 0; it < 15; it++)
                {
                    decimal w = Wages(s, basic, g);
                    g = ctc - Cost(s, i, minWage, g, w, scen[k].esi, scen[k].bon);
                }
                grosses[k] = g;
            }
            for (int k = 0; k < 4; k++)
            {
                decimal w = Wages(s, basic, grosses[k]);
                int eExp = (w <= esiCeil || i.AlreadyEsiCovered) ? 1 : 0;
                int bExp = w <= s.BonusEligibilityLimit ? 1 : 0;
                if (scen[k].esi == eExp && scen[k].bon == bExp) { chosen = k; break; }
            }
            solved = grosses[chosen];
            int esiFlag = scen[chosen].esi, bonFlag = scen[chosen].bon;

            // components
            decimal hra = R(Math.Min(s.HraPctOfBasic * basic, Math.Max(0, solved - basic)));
            decimal conv = R(Math.Min(s.ConveyancePctOfBasic * basic, Math.Max(0, solved - basic - hra)));
            decimal medCap = ctc < s.MedicalCtcThreshold ? s.MedicalBelowThreshold : s.MedicalOtherwise;
            decimal med = R(Math.Min(medCap, Math.Max(0, solved - basic - hra - conv)));
            decimal special = R(Math.Max(0, solved - basic - hra - med - conv));
            decimal gross = basic + hra + med + conv + special;
            decimal wages = s.CodeWages ? basic + med + special : basic;

            int pf = PfApplicable(s, i, wages);
            decimal pfB = PfBase(s, i, wages);
            decimal eeLwf = s.LwfApplicable ? R(Math.Min(gross * s.LwfEmployeeRate, s.LwfEmployeeCap)) : 0m;
            decimal pt = gross == 0 ? 0m : (i.PtMonthlyOverride ?? s.ProfessionalTaxMonthly);

            decimal eePf = R(pfB * s.EmployeePfRate, 0);
            decimal eeEsi = RoundUp0(esiFlag * wages * s.EmployeeEsiRate);
            decimal eps = i.EpsMember ? R(pf * Math.Min(wages, s.PfWageCeiling) * s.EpsRate, 0) : 0m;
            decimal erEpf = R(pfB * s.EmployerPfRate, 0) - eps;
            decimal edli = s.IncludeEdliAdminInCtc ? R(pf * Math.Min(wages, s.PfWageCeiling) * s.EdliRate) : 0m;
            decimal admin = s.IncludeEdliAdminInCtc ? R(pfB * s.PfAdminRate) : 0m;
            decimal erEsi = RoundUp0(esiFlag * wages * s.EmployerEsiRate);
            decimal erLwf = R(eeLwf * s.LwfEmployerMultiple);
            decimal grat = s.IncludeGratuityInCtc ? R(wages * s.GratuityDays / s.GratuityDivisor / 12m) : 0m;
            decimal bonus = s.IncludeBonusInCtc ? R(bonFlag * Math.Min(wages, Math.Max(s.BonusCalcFloor, minWage)) * s.BonusRate) : 0m;
            decimal employer = erEpf + eps + edli + admin + erEsi + erLwf + grat + bonus;

            // earned this month (calendar days of the payroll month)
            decimal ratio = (divisor - i.LopDays) / divisor;
            decimal Earn(decimal m) => R(m * ratio);
            decimal earnedGross = Earn(basic) + Earn(hra) + Earn(med) + Earn(conv) + Earn(special);
            decimal earnedWages = wages * ratio;
            decimal ePfBase = pf == 0 ? 0 : i.PfPolicy == PfWagePolicy.Actual ? earnedWages : Math.Min(earnedWages, s.PfWageCeiling);
            decimal eePfE = R(ePfBase * s.EmployeePfRate, 0);
            decimal eeEsiE = RoundUp0(esiFlag * earnedWages * s.EmployeeEsiRate);
            decimal eeLwfE = s.LwfApplicable ? R(Math.Min(earnedGross * s.LwfEmployeeRate, s.LwfEmployeeCap)) : 0m;
            decimal ptE = earnedGross == 0 ? 0m : pt;

            void L(string code, string name, string grp, decimal m, decimal e, string f)
                => res.Lines.Add(new CtcStatLine { Code = code, Name = name, Group = grp, Monthly = m, Earned = e, Formula = f });
            L("BASIC", "Basic Pay", "Earning", basic, Earn(basic), $"max({s.BasicPctOfCtc:P0} of CTC, minimum wage)");
            L("HRA", "House Rent Allowance", "Earning", hra, Earn(hra), $"min({s.HraPctOfBasic:P0} of Basic, balance)");
            L("CONV", "Conveyance Allowance", "Earning", conv, Earn(conv), $"min({s.ConveyancePctOfBasic:P0} of Basic, balance)");
            L("MEDICAL", "Medical Allowance", "Earning", med, Earn(med), $"min({medCap:0.##}, balance)");
            L("SPECIAL", "Special / Other Allowance", "Earning", special, Earn(special), "Balancing (solved gross - other earnings)");
            L("EPF_EE", "Employee PF", "EmployeeDeduction", eePf, eePfE, $"{s.EmployeePfRate:P2} of PF wages");
            L("ESI_EE", "Employee ESI", "EmployeeDeduction", eeEsi, eeEsiE, $"{s.EmployeeEsiRate:P2} of wages, rounded up");
            L("LWF_EE", "Employee LWF", "EmployeeDeduction", eeLwf, eeLwfE, $"{s.LwfEmployeeRate:P2} of gross, cap {s.LwfEmployeeCap:0.##}");
            L("PT", "Professional Tax", "EmployeeDeduction", pt, ptE, i.PtMonthlyOverride.HasValue ? "State Professional Tax slab (PT master)" : "State configuration");
            decimal tds = i.TdsMonthly > 0 ? R(i.TdsMonthly) : 0m;
            if (tds > 0) L("TDS", "Income Tax (TDS)", "EmployeeDeduction", tds, tds, "Monthly TDS from tax computation");
            L("EPF_ER", "Employer EPF share", "EmployerContribution", erEpf, erEpf, "Employer PF - EPS");
            L("EPS_ER", "Employer EPS", "EmployerContribution", eps, eps, $"{s.EpsRate:P2} of wages up to ceiling");
            L("EDLI_ER", "EDLI", "EmployerContribution", edli, edli, $"{s.EdliRate:P2} of wages up to ceiling");
            L("PFADM_ER", "EPF admin charges", "EmployerContribution", admin, admin, $"{s.PfAdminRate:P2} of PF wages");
            L("ESI_ER", "Employer ESI", "EmployerContribution", erEsi, erEsi, $"{s.EmployerEsiRate:P2} of wages, rounded up");
            L("LWF_ER", "Employer LWF", "EmployerContribution", erLwf, erLwf, $"{s.LwfEmployerMultiple:0.##} x employee share");
            L("GRATUITY", "Gratuity accrual", "EmployerContribution", grat, grat, $"wages x {s.GratuityDays:0.##}/{s.GratuityDivisor:0.##}/12");
            L("BONUS", "Statutory bonus accrual", "EmployerContribution", bonus, bonus, $"min(wages, max(floor, min wage)) x {s.BonusRate:P2}");

            res.MinimumWage = minWage; res.LowestLawfulCtc = lowest; res.CtcUsed = ctc;
            res.Gross = gross; res.EmployerCost = employer;
            res.RoundingAdjustment = ctc - gross - employer;
            res.AnnualCtc = (gross + employer + res.RoundingAdjustment) * 12m;
            res.StatutoryWages = wages;
            res.EmployeeDeductions = eePf + eeEsi + eeLwf + pt + tds;
            res.NetMonthly = gross - res.EmployeeDeductions - i.OtherDeductions;
            res.EsiApplied = esiFlag == 1; res.BonusApplied = bonFlag == 1; res.PfApplied = pf == 1;

            decimal fullGross = gross;
            res.LopDeduction = R(fullGross / divisor * i.LopDays);
            decimal otRate = s.OvertimeMultiplier * wages / s.OvertimeHoursPerMonth;
            res.OvertimeAmount = R(otRate * i.OvertimeHours);
            res.NetThisMonth = earnedGross - (eePfE + eeEsiE + eeLwfE + ptE) - tds - i.OtherDeductions + res.OvertimeAmount;

            if (i.MonthlyCtc < lowest) res.Warnings.Add($"CTC raised from {i.MonthlyCtc:N2} to {lowest:N2}: the minimum lawful CTC for this skill category.");
            if (Math.Abs(res.RoundingAdjustment) > 5m) res.Warnings.Add("Rounding adjustment is large; check the statutory configuration.");
            if (basic + 0.005m < minWage) res.Errors.Add("Basic is below the minimum wage.");
            if (wages < 0.5m * (gross + erEpf + eps + bonus) - 0.5m) res.Errors.Add("Wages are below 50% of total remuneration.");
            if (special == 0 && solved - basic - hra - med - conv < 0) res.Warnings.Add("Special allowance floored at 0; CTC is tight for the configured components.");
            if (special == 0 && !res.Warnings.Any(w => w.Contains("floored"))) res.Warnings.Add("Special allowance is 0 for this CTC.");
            return res;
        }
    }
}
