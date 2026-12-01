# CTC Salary Policies module - implementation notes

Route: `/CtcSalary/Policies` (menu: Payroll > CTC Salary Policies, feature code `CTC_POLICY`, created by `DbSeeder.ReconcileModulesAsync`).

## Pages
| Page | Action | View |
|---|---|---|
| Index | `Policies` | `Policies.cshtml` (+ `_PolicyRowActions`, `_PolicyStatusBadge`) |
| Create / Edit | `CreatePolicy` / `EditPolicy` -> `SavePolicy` | `PolicyEditor.cshtml` (ONE view for both) |
| Details | `PolicyDetails` | `PolicyDetails.cshtml` (read-only) |
| PT rules | `PtRules` | `PtRules.cshtml` |

Shared partials: `_PolicyHeader`, `_PolicyComponentRules`, `_PolicyStatutory`, `_PolicyCalcSummary`, `_PolicyCalcTables`
(used by editor and details), `_PolicyApproval`, `_PolicyTimeline`, `_PolicyStatusBadge`.
Workflow actions (POST + anti-forgery): `SubmitForApproval`, `ApprovePolicy`, `RejectPolicy`, `DeactivatePolicy`, `DuplicatePolicy`.

## Lifecycle
Draft -> Pending (submitted) -> Approved -> Inactive (deactivated); Pending -> Rejected -> Draft (edit again).
"Active" is derived: Approved + EffectiveFrom <= today + (EffectiveTo empty or >= today).
* Draft / Rejected: edited in place.
* Pending: locked (cannot be edited until approved or rejected).
* Approved / Inactive: never overwritten. Saving creates a NEW Draft revision (same PolicyCode, Version + 1, RevisionOfId set).
* Approve: closes the previous approved policy (`EffectiveTo = new EffectiveFrom - 1 day`, values untouched); refuses a duplicate or earlier
  EffectiveFrom (no overlapping policies per tenant). The calculation resolver (`ResolvePolicyAsync`) now also honours `EffectiveTo`.
* Every step writes a row to `CtcSalaryPolicyEvents`; the Details audit timeline and approval history show recorded data only.

## Calculation
No formula in Razor/JS. `PreviewCalculation` (APP) -> `POST api/ctc-salary/policies/preview` -> `CtcSalaryService.PreviewPolicyAsync` ->
`CtcSalaryCalculationEngine.Calculate` (the engine used when saving employee structures). The only client-side helper is the PF-max
convenience fill (ceiling x rate); the server validates that relation again.

## Permissions (server-side on API and MVC)
View: list/details/preview/validate - Edit: save, submit - Create: create, duplicate - Approve: approve, reject - Delete: deactivate - Export: Excel.
Grant them to roles from Roles & Permissions (Admin gets the feature when the seeder runs).

## Deployment
1. Run `05-CtcPolicy-Module.sql` (dry run by default, set `@Commit = 1`). If your database was created from `Claude outputs/CtcSalary_Production.sql`, run it after that script too.
2. Deploy API + APP; restart so the seeder creates the menu row.
3. Grant `CTC Salary Policies` to the HR/Payroll roles.

## Known limits (by design / engine)
* Calculation methods offered are the ones the engine supports: Basic = fixed / % of gross / % of CTC, HRA = % of basic / % of gross / fixed,
  Transport/Medical/Special = fixed, Other = balancing. "% of another component" is not offered (engine change needed).
* PT is location based (per-state rules in `CtcProfessionalTaxRules`), not a field of the policy; TDS stays an input per structure (`TdsMethod` is informational).
* Export PDF uses the browser print dialog (no PDF library in the APP project). Index paging/filtering is client-side (DataTables), like all other Index pages.
* Version is shown as `v{N}.0`.
* Nothing was compiled or run in a browser here (no dotnet available); the editor JS was smoke-tested in jsdom.
