# Advanced CTC Salary Policy & Structure - analysis and phased plan

## 1. What already exists (reused, not duplicated)
| Area | Existing | Reuse |
|---|---|---|
| Policy | `CtcSalaryPolicy` (+Events, versions, Draft/Pending/Approved/Rejected/Retired, effective-dated, no overlap), `/CtcSalary/Policies`, editor, approval workflow | Policy List/Create/Edit/Duplicate/Activate/Approve **already built**; extend, don't rebuild |
| Engine | `CtcSalaryCalculationEngine` (Basic/HRA/fixed allowances, PF on Basic, ESI, gratuity %, balancing "Other") | Kept for existing structures; new engine added beside it |
| Persistence | `CtcSalaryStructure` (snapshot + calc JSON), `SalaryStructure/SalaryDetail` (what payroll reads), `CtcProfessionalTaxRule`, `ProfessionalTax*` | Payroll integration stays: only Earning/Deduction lines go to `SalaryDetail` |
| Templates/assignment | `SalaryTemplate*` entities + service (`07-SalaryStructure-MultiStructure.sql`) | Template, assignment, revision reuse these |
| Payroll | `SalaryCalculationService` + `PayrollPolicy` (fixed divisor 31) | One payroll engine; CTC engine only produces the structure |

## 2. Gap vs the new spec
The workbook rules differ from the existing engine: wages = Basic+Medical+Special (code wages), Basic = max(50% CTC, minimum wage),
HRA/Conveyance/Medical caps with Special as balance, EPS/EDLI/admin split, LWF, bonus, gratuity 15/26, minimum-lawful-CTC,
ESI contribution-period/disability, and **all statutory values effective-dated data**. The old engine cannot express these.

## 3. Design
* **`CtcStatutoryConfig`** (new, only new table in phase 1): effective-dated statutory + structure rules per tenant/state.
* **`CtcStatutoryEngine`** (new, pure decimal): reproduces the workbook Solver (15-step fixed point, 4 ESI/Bonus scenarios, no circular ref).
* Fixed divisor lives in config (default 31) and drives LOP, same as `PayrollPolicy`.
* No JS calculations: Preview/Builder call the server engine. Employer contributions never reach take-home.

## 4. Calculation flow
CTC -> lowest lawful CTC (min wage + employer cost) -> Basic = max(50%, min wage) -> solve gross (4 scenarios) ->
HRA/Conv/Medical/Special -> statutory wages -> employee deductions / employer contributions -> rounding adjustment = CTC - gross - employer cost ->
earned = monthly x (divisor - LOP)/divisor; OT = 2 x wages/208 x hours (outside CTC).

## 5. Phases
| # | Scope | Status |
|---|---|---|
| 1 | `CtcStatutoryConfig` entity + SQL, `CtcStatutoryEngine`, DTOs, tests vs workbook (20k/30k/50k/70k/1L) | **Done (this commit)**, not compiled |
| 2 | Config service + API/APP CRUD + approval + seed from workbook; link policy -> config; Salary Component Master | next |
| 3 | Structure Builder screen (mockup), Calculation Preview, Save-as-template, Save & Apply | |
| 4 | Assignment (single/bulk), Revision/History, approval, payroll hand-off | |
| 5 | Excel import/export + error report, reports | |

## 6. Workbook vs system differences
* Workbook prorates with **calendar days**; system uses the **fixed divisor 31** (per payroll spec). Identical at LOP 0.
* Workbook rounding adjustment shown as a line (e.g. +0.17 at 20k, -1.05 at 30k); engine reports the same.
* Lowest-lawful-CTC formula (Solver B6) was truncated in the dump; engine assumes gross = wages = minimum wage there (check at CTC < ~19,800).
* Workbook law notes: rates researched 05-12-2026; EPF ceiling 25,000 from 17-09-2026 (September split period not modelled); consultant must confirm.
* TDS sheet not yet ported (TDS stays an input in phase 1); PT is config (0 for Haryana).

## 7. Unresolved business rules (need your decision)
1. Approve the workbook values as the initial Haryana config? 2. TDS: port new-regime slabs from the TDS sheet or keep manual?
3. Employer EDLI/admin inside CTC (workbook: Yes). 4. Bonus coverage (20+ employees) per company. 5. Multi-state: one config row per state.
