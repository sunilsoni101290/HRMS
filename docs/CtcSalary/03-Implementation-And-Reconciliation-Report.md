# CTC → salary breakup: implementation & reconciliation report

**Status: written but NOT compiled or run.** The environment had no `dotnet` and no database. The workbook was later supplied and
is analysed in `01-Workbook-Analysis.md`; the engine matches Sheet1 for CTC 12,50,000. Build, run `dotnet test Tests/CtcSalary.Tests`, then run
`02-CtcSalary-Schema.sql` (or add an EF migration).

## What was added
| Layer | Item |
|---|---|
| Domain | `CtcSalaryPolicy`, `CtcProfessionalTaxRule`, `CtcSalaryStructure` (+ DbSets, precision, indexes in `ApplicationDbContext`) |
| Application | `CtcSalaryCalculationEngine` (pure, decimal), `CtcSalaryService`, `ICtcSalaryService`, `CtcSalaryDto` |
| API | `api/ctc-salary`: `calculate`, `save`, `saved/{id}`, `policies`, `policies/{id}/approve`, `states`, `pt-rules` |
| APP | `CtcSalaryController`, `Views/CtcSalary/Create` (live preview, Reset/Preview/Save), `Policies`; button on Salary Structure list |
| Tests | `Tests/CtcSalary.Tests` (engine, added to `ERP.slnx`) |
| SQL | `02-CtcSalary-Schema.sql` |

## How the rules are covered
- Basic / HRA / allowances: policy-driven, **no defaults**; saving is blocked until HR approves a policy.
- PF on Basic with ceiling 15,000 and ₹1,800 max (employee and employer); ESI on gross < 21,000 (0.75 % / 3.25 %);
  gratuity 4.81 % of Basic; PT only from a state rule of the employee's branch; TDS is an input, not computed.
- Other Allowance is the balancing figure; negative is rejected.
- Reconciliation: Annual CTC = Annual Gross + Annual Employer Benefits, tolerance from policy (default ₹1).
- Save is server-recalculated, effective-dated (duplicate employee+date rejected), history never overwritten.
- Payroll: only Earning and Deduction lines go to `SalaryDetail`, so the existing payroll engine is unchanged and employer
  benefits are never double-counted. Employer benefits and the full calculation JSON live in `CtcSalaryStructures`.

## Known limits / decisions for HR
1. ESI boundary: where CTC fits both with and without ESI, the no-ESI result is used (`PreferEsiAtBoundary` flips it). ESI contribution-period continuity is not modelled.
2. PF is computed on Basic only (no special-allowance wage-base rules).
3. Payroll prorates Earning lines but treats PF/ESI/PT lines flat (existing behaviour, untouched).
4. Zero-amount lines are not stored as `SalaryDetail` rows.
5. A "Salary Policy" menu entry was not added to `DbSeeder`; reach it from the CTC screen.
6. The UI mock-up's sample numbers do not reconcile (see analysis doc) and were not used as expected values.
7. Tests cover the engine, not the DB service, payroll integration or UI. Of the 20 requested scenarios, the DB/payroll ones remain untested.

## Fixes after workbook review
- Engine verified against Sheet1 values; parity + band tests added.
- Policy validation: PF max must equal ceiling x rate (a 16000 ceiling with 1800 max is rejected).
- DTOs no longer use DataAnnotations (API returned ProblemDetails that APP's ApiService could not parse); validation is in the service and returns `{Message}`.
- APP proxy actions bind JSON via `JsonElement` and surface any API error as a message.
- Draft policy seed that reproduces Sheet1: `CtcSalary_SeedDraftPolicy_Sheet1.sql` (still needs HR approval).
- Test flow: `04-Test-Process-Flow.md`.
