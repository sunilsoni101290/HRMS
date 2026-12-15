# CTC Salary to Payslip: end-to-end test workflow

Companion to `04-Test-Process-Flow.md` (policy-engine cases). This file follows ONE employee from statutory setup to a paid payslip.
Test employee: pick an active employee with attendance for the test month and a branch in Haryana (seed config is Haryana, PT = 0).

## 0. Prerequisites
| # | Step | Check |
|---|---|---|
| 0.1 | Run the SQL scripts in `docs/CtcSalary` in order (`02`, `05`, `06-ProfessionalTax`, `08`, `10`), then Help SQL if needed | Tables exist; no SQL errors |
| 0.2 | Run `09-CtcStatutoryConfig-Seed-Haryana.sql` with your `@TenantId`, `@Commit = 1` | One DRAFT row "Haryana 2026 (workbook draft)" |
| 0.3 | Start API, then APP; login as admin / System Configurator | Dashboard loads |
| 0.4 | Role has permissions for CTC_POLICY, SALARY_COMPONENT, SALARY_TEMPLATE (View/Create/Edit/Assign/Approve) | No redirect to Login (403 shows as "session expired") |
| 0.5 | Employee has attendance synced for the month you will process | Attendance Summary shows days |

## 1. Statutory configuration  (`/CtcStatutory`)
1. Open the Haryana draft, review values: Basic 50% of CTC, HRA 40% of Basic, Conveyance 10% of Basic, PF ceiling 25,000, EE/ER PF 12%, ESI ceiling 21,000 (0.75 / 3.25), divisor 31.
2. Click **Preview** with CTC 3,00,000 and 6,00,000.
3. Click **Approve**.

Expected: status becomes Approved; Preview shows employee deductions, employer contributions and a rounding line; Gross + Employer cost = CTC.

## 2. Component master  (`/ComponentMaster`)
1. Confirm components exist: Basic, HRA, Conveyance, Medical, Special Allowance (earnings); PF, ESI, PT, TDS (deductions).
2. If missing, use **Ensure Components** on the CTC Builder screen (step 3).
3. Optional: use **Test Formula** on one component.

## 3. CTC Builder  (`/CtcBuilder`)
1. Select the employee, effective date (first day of test month or earlier), CTC e.g. 6,00,000.
2. **Calculate**. Record every line (monthly CTC, Basic, HRA, Conveyance, Medical, Special, Gross, EE PF, EE ESI, PT, Net, ER PF/ESI/EDLI/admin, Gratuity, rounding).
3. **Save & Apply** (needs Assign permission). Optionally **Save as Template** first.
4. Open **History** for the employee.

Expected:
- Gross = sum of earnings; Net = Gross - EE deductions.
- Employer contributions are NOT in take-home.
- History shows the new structure as current.
- Saving again with the same employee and effective date is rejected; a later date with higher CTC creates a new version.

## 4. Verify what payroll will read (SQL)
```sql
SELECT TOP 3 * FROM CtcSalaryStructures ORDER BY CreatedOn DESC;
SELECT c.Name, c.ComponentType, d.Amount
FROM SalaryDetails d JOIN SalaryComponents c ON c.Id = d.SalaryComponentId
WHERE d.SalaryStructureId = '<structure id from CtcSalaryStructures>';
```
Check: sum(Earning) = Gross, sum(Deduction) = EE deductions, no employer-benefit rows.

## 5. Generate payroll  (`/Payroll/Generate`, admin only)
1. Choose year, month, company/branch.
2. **Load Attendance** (preview only, saves nothing). Row for your employee shows Present, Paid Leave, Payable Days, Gross, Deductions, Net.
3. Select the employee and **Process Salary**.

Expected: "Processed 1 payroll(s), skipped 0".

## 6. Payroll status flow  (`/Payroll`)
| Action | Expected status |
|---|---|
| Process Salary | Draft |
| Open **Details** | Components match step 3 (prorated) |
| **Recalculate** (Draft) | Allowed freely |
| **Process** | Processed; Recalculate now requires remarks |
| **Mark Paid** | Paid; Recalculate refused |

## 7. Payslip  (`/Payroll/Payslip/{id}`, `/Payroll/MyPayslips` as the employee)
Expected:
- Gross, deductions and net equal the payroll Details page.
- Employer PF/ESI/Gratuity do not appear as deductions or in Net.
- "Scan to Verify" QR opens the verification page.
- **Email Payslip** works (use a test mailbox).
- The employee, logged in themselves, sees only their own payslip.

## 8. Proration and edge cases
Prorated earning = monthly amount x (31 - LOP days) / 31. Deductions stay flat (existing payroll behaviour).

| # | Case | Expected |
|---|---|---|
| 1 | Full month, no LOP | Payslip gross = structure gross |
| 2 | 3 LOP days | Earnings x 28/31; PF/ESI/PT unchanged |
| 3 | CTC 3,00,000 | Basic 12,500; EE PF 1,500 (verify against Preview) |
| 4 | Gross above ESI ceiling | ESI = 0 |
| 5 | Policy/config not approved | Save blocked |
| 6 | Same employee + effective date twice | Rejected as duplicate |
| 7 | Revision mid-month (new structure from the 15th) | Record which structure payroll used; confirm it matches the business rule |
| 8 | Employee with no structure | Skipped with a message, not a crash |
| 9 | Re-process an already generated month | Skipped (no duplicate payroll) |
| 10 | Non-admin opens `/Payroll/Generate` | Redirected to My Payslips |

## 9. Excel path (optional)  (`/CtcExcel/Import`)
1. Download the import template, fill 2 employees, upload with **Dry run** on. Expected: error report, nothing saved.
2. Upload without dry run. Expected: structures created; **Export Structures** lists them.
3. Repeat steps 5 to 7 for one imported employee.

## 10. Sign-off checklist
- [ ] Builder numbers equal Preview numbers equal SalaryDetails equal Payroll Details equal Payslip
- [ ] Net = Gross - deductions on every screen
- [ ] No employer contribution in take-home
- [ ] Status flow Draft > Processed > Paid works; Paid cannot be recalculated
- [ ] Employee self-service shows only own payslip
- [ ] Errors recorded for any case above that failed
