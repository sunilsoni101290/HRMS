# CTC -> salary breakup: workbook analysis (from the real file)

Source: `ctc breakup after pf and esi.xlsx` - sheets **Sheet1** (reference, per the specification) and **NEW** (not used).

## Sheet1 verified (CTC 12,50,000)
| Item | Sheet1 | Finding |
|---|---|---|
| Basic E13 | 5,62,500 hardcoded | = **45 % of CTC** (562,500 / 1,250,000). Rule not written anywhere. |
| HRA E14 | 2,25,000 hardcoded | = **40 % of Basic**. |
| Transport / Medical / Special | 19,200 / 15,000 / 54,000 per year | = 1,600 / 1,250 / 4,500 per month, hardcoded. |
| Other all. E18 | `=347243.75-21600` | hardcoded balancing figure for this CTC only (result 3,25,643.75). |
| Gross E20 | 12,01,343.75 | sum. |
| EE PF I13 | `IF(F13<15000, F13*12%, 1800)` | ceiling on Basic. |
| EE ESI I14 | `IF(F20<21000, F20*0.75%, 0)` | on **gross**. |
| TDS I15 | blank | undefined. |
| PT I16 | 200 | Mumbai only (note D46). |
| ER PF / ESI / Gratuity | `=H13`, `H14/0.75*3.25`, `E13*0.0481` | ok. |
| CTC E28 | `E20+E27` = 12,50,000 | **reconciles** (gross + 48,656.25). PT is an employee deduction, not part of CTC. |

The engine reproduces these figures exactly (Basic, HRA, Other 27,136.98/month, gross 1,00,111.98/month,
gratuity 2,254.69/month, benefits 4,054.69/month) - see `Matches_workbook_sheet1_for_12_5_lakh`.

## The ten issues -> resolution
1. **Basic has no formula.** Inferred 45 % of CTC (workbook-consistent). Kept as a policy rule; **HR must confirm** before approving.
2. **HRA has no formula.** Inferred 40 % of Basic. Same treatment.
3. **Transport/Medical/Special are fixed samples.** Policy fixed monthly values (1,600 / 1,250 / 4,500 in the draft seed).
4. **Other allowance hardcoded.** Calculated as the balancing figure; negative is rejected with a clear message.
5. **PF ceiling is on Basic (15,000 -> max 1,800).** Implemented as in Sheet1. Policy is rejected if "PF max" is not ceiling x rate.
6. **ESI eligibility on gross < 21,000, boundary.** Four regimes solved in closed form (no circular formula); at an overlap, no-ESI wins unless `PreferEsiAtBoundary`.
7. **Gratuity 4.81 % of Basic.** Policy rate; policy version stored on every saved structure.
8. **PT is location based.** Per state of the employee's branch from `CtcProfessionalTaxRules`; none = 0.
9. **TDS undefined.** Input only, never calculated or hardcoded. (Workbook note: TDS is deducted per slab and is part of CTC.)
10. **CTC vs gross reconciliation.** Paise residue absorbed; difference checked against tolerance.

## Workbook problems found (not copied into the system)
- **NEW sheet contradicts Sheet1:** PF ceiling **25,000 / max 3,000** (Sheet1: 15,000 / 1,800); employer ESI on **Basic**
  (Sheet1: gross); **employer PT 200 counted inside CTC** (Sheet1: PT is an employee deduction only);
  employee ESI is triggered by the employer cell; "50% of gross" labels sit next to formulas that take 50 % of the **CTC cell** (C25),
  and "40% of gross" next to 40 % of Basic. Sample numbers are inconsistent (CTC 16,000 shown as 70,000 above). The NEW sheet is not used.
- Sheet1 note D45 refers to cells E50/E51, which do not exist.
- Sheet1 note D40 says PF is on "basic + DA"; the system has no DA component, so PF is on Basic.
- With the Sheet1 fixed allowances (7,350/month) and 45 % + 40 % rules, **CTC below about 3 lakh cannot be balanced** (Other Allowance would be negative); the engine rejects it instead of producing a negative value.
- With these rules ESI effectively never applies (gross is always above 21,000 whenever the CTC can be balanced). ESI logic is still implemented and tested with a different policy.

## Existing architecture reused
`SalaryStructure` + `SalaryDetail` stay what payroll reads (Earning prorated, Deduction flat). Payroll uses
`EmployeePFDetail` / `EmployeeESICDetail` only for payslip display, so no double deduction. Employer benefits are NOT saved as
detail lines (payroll would treat them as deductions); they are in `CtcSalaryStructures`.
