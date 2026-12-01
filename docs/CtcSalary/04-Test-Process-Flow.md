# CTC salary: test process flow

## A. Setup (once)
1. Build solution; `dotnet test Tests/CtcSalary.Tests` -> all green (engine incl. workbook parity).
2. SQL: `CtcSalary_Production.sql` (`@Commit = 1`). Optional: `CtcSalary_SeedDraftPolicy_Sheet1.sql` (set tenant/user, `@Commit = 1`).
3. Run API, then APP. Login as admin/HR.
4. **Salary Structures -> CTC Based Structure -> Salary Policy.**
   - Enter (or use the seeded draft): Basic 45 % of CTC, HRA 40 % of Basic, Transport 1600, Medical 1250, Special 4500,
     PF ceiling 15000 / 12 % / 12 % / max 1800 / 1800, ESI 0.75 / 3.25 / limit 21000, Gratuity 4.81.
   - Add PT rule: Maharashtra, 200, effective 01-04-2026.
   - Click **Approve** on the policy.

## B. Flow
Policy (Draft) -> HR approves -> Create CTC structure (employee, date, CTC) -> live preview (server calc) -> Save
-> `SalaryStructure` + `SalaryDetail` (earnings, PF/ESI/PT/TDS) + `CtcSalaryStructures` snapshot -> Payroll run -> Payslip.

## C. UI test cases
| # | Action | Expected |
|---|---|---|
| 1 | Open CTC screen, enter CTC 12,50,000 | Monthly CTC 1,04,166.67; Basic 46,875; HRA 18,750; Transport 1,600; Medical 1,250; Special 4,500; Other 27,136.98; Gross 1,00,111.98 |
| 2 | Same | EE PF 1,800; ESI 0; PT 200 (Maharashtra employee); Net 98,111.98 |
| 3 | Same | Employer: PF 1,800, ESI 0, Gratuity 2,254.69; "Reconciled" green, difference ~0 |
| 4 | CTC 3,00,000 | Basic 11,250 -> PF 1,350 (not 1,800); Other 8.88 |
| 5 | CTC 5L / 8L / 20L / 50L | PF capped 1,800; gross 38,964.79 / 63,423.67 / 1,61,259.17 / 4,05,847.92 |
| 6 | CTC 2,00,000 | Error: Other Allowance would be negative (not saved) |
| 7 | CTC 0 or empty | No calculation / error, Save blocked |
| 8 | Employee from a branch in a state without PT rule | PT 0 and warning |
| 9 | Edit TDS per month = 5,000 | TDS line 5,000; net reduces; CTC unchanged |
| 10 | Policy still Draft, click Save | Rejected: "policy is not approved" |
| 11 | Save valid structure | Redirect to Salary Structures; new row for employee |
| 12 | Save again, same employee + same date | Rejected: duplicate effective date |
| 13 | Save with later date and higher CTC | New structure; old one unchanged (history) |
| 14 | Edit browser JS to post other numbers | Ignored: server recalculates |
| 15 | Policy with PF ceiling 16000 and max 1800 | Rejected at Approve: PF max must equal ceiling x rate |
| 16 | Approved policy: try to edit via API | Rejected: create a new version |

## D. SQL verification after save
```sql
SELECT TOP 5 * FROM CtcSalaryStructures ORDER BY CreatedOn DESC;      -- snapshot + policy version
SELECT c.Name, c.ComponentType, d.Amount
FROM SalaryDetails d JOIN SalaryComponents c ON c.Id = d.SalaryComponentId
WHERE d.SalaryStructureId = '<id>';                                    -- earnings + deductions only (no ER lines)
```
Check: sum(Earning) = MonthlyGross; sum(Deduction) = MonthlyEmployeeDeductions; no employer-benefit row in `SalaryDetails`.

## E. Payroll integration
1. Run payroll for the employee for a full month.
2. Payslip Gross = MonthlyGross, Deductions = PF + ESI + PT + TDS, Net = Gross - Deductions.
3. Employer PF/ESI/Gratuity must NOT appear as deductions or in Net.
4. Existing employees with old structures: payroll unchanged.
5. Partial month: earnings prorate, deductions stay flat (existing payroll behaviour).

## F. Not covered by automated tests
DB service (`CtcSalaryService`), API/UI and payroll run are tested manually with the cases above.
