# Company Management UI redesign - implementation and test report

## Scope delivered
| Page | File |
|---|---|
| Index (cards, filters, table, row actions, paging) | `APP/Views/Company/Index.cshtml` |
| Create + Edit (5-step wizard, one shared form) | `Create.cshtml` + `_CompanyForm.cshtml` |
| Details (7 tabs) | `Details.cshtml` |
| Partials | `_CompanyForm`, `_CompanyStatusBadge`, `_CompanyKv` |
| CSS / JS | `wwwroot/css/company.css`, `wwwroot/js/company.js` |

## Backend changes (only what the UI needed; no schema change)
- `CompanyDto` (Application + APP): `IsActive`, `CreatedOn`, `BranchCount`, `EmployeeCount`; APP only: `RemoveLogo` (form flag).
- `CompanyService`: list/details return status, counts (real Branch/Employee relationships), country/state/city names, and the branch list; `SetStatusAsync`; `GetDeleteBlockReasonAsync`.
- `API CompanyController`: `PUT company/{id}/status?isActive=`; delete returns 400 + message when branches/employees exist.
- `APP CompanyController`: server-side validation (GST, PAN, CIN, phone, URL, future date, logo type/size/signature), GUID logo file names, redirect after save, status action, Excel export.

## Fixed existing defects
- Create returned the form after save (re-submit created duplicates) -> now redirects to Details.
- API failure (null result) was silently ignored -> error shown, form kept.
- Logo name was built from time parts (collisions) -> GUID; extension-only check -> type + 2 MB + file signature.
- Edit overwrote CreatedBy -> preserved.
- Delete of a company with branches/employees failed silently -> clear message.

## Not implemented (no backing data / schema change avoided)
ShortName, DisplayName, Effective Date, Nature of Business, Documents tab, Save as Draft, server-side paging (API returns the tenant's full list; paging/filtering is client-side), per-user audit names (only user IDs stored).
"Manage Branches" opens the Branch list (it has no company filter).

## Test plan
1. Index: cards match counts; each filter + Reset; page size 10/25/50; empty state.
2. Row actions: View, Edit, Manage Branches, Deactivate/Activate (badge + card change), Delete (SweetAlert; blocked with message if branches/employees; else appears in Recycle Bin).
3. Create: step validation blocks Next; bad GST/PAN/CIN/phone/URL; future date; logo >2 MB, .gif, renamed .txt; preview/remove/undo; Country->State->City cascade; review step; single click saves once -> Details.
4. Edit: values and cascade prefilled; keep/replace/remove logo (old file deleted); CreatedBy unchanged.
5. Details: all tabs, branches list, Print, Edit, status toggle.
6. Export opens in Excel with all rows.
7. Responsive check at ~375 px; direct-URL tampering (bad id -> 404).
Not compiled or run here (no dotnet/DB access): build first.
