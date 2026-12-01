# ERP Index Page Standard

Master reference: **`APP/Views/Company/Index.cshtml`** (header, stat cards, filter bar, DataTable, row actions, status badge).

## Shared building blocks (single source of truth)
| Piece | File |
|---|---|
| Look (header, cards, table, badges, row actions, DataTables controls, responsive) | `APP/wwwroot/css/enterprise-index.css` (loaded in `_LayoutMain`) |
| Behaviour (DataTables defaults, page tagging, external-search binding) | `APP/wwwroot/js/enterprise-index.js` (loaded in `_LayoutMain`) |
| Page header + action buttons | `Views/Shared/_IndexHeader.cshtml` + `APP/Models/UI/IndexPageModels.cs` |
| Row actions (View / Edit / Soft-delete / overflow menu) | `Views/Shared/_IndexRowActions.cshtml` |
| Active/Inactive badge | `Views/Shared/_IndexStatusBadge.cshtml` |
| Conformance check | `docs/IndexStandard/check-index-pages.py` |

## How existing pages get the standard without being rewritten
`enterprise-index.js` also rebuilds the last (Actions) column of each table into the ⋮ menu - detected by an "Action" column header, or a cell made only of View/Edit/Delete icons - on init and on every redraw. It tags every panel that holds a `table.datatable-basic` as `.ei-page`, and the CSS normalises header, buttons, table (header style, row height 52 px, padding), `.label` badges, icon action buttons, DataTables search / page-size / info / pager. Pages keep their own columns, filters, buttons and scripts.
Project-wide DataTables defaults: page size 10 (10/25/50/100), "Search..." placeholder, same empty-state and pager labels. A page that sets its own option still wins.
Pages with `searching:false` + their own `#searchInput` now search **all** pages of the table (previously only rows on the current page).

## Rules for a new / migrated Index page
1. Header with `_IndexHeader` (title, subtitle, Add / Export / Import / Template buttons; hide with `Visible=false` per role).
2. Optional `ei-stats` cards (real counts only) and an `ei-filters` bar.
3. One `table.datatable-basic` (`#` first column, Actions last, centred). Sorting, search, paging and page size come from DataTables.
4. Status as `_IndexStatusBadge`; other tags as `.label` (rendered as pills).
5. Row actions: ONE three-dots (⋮) menu per row - View, Edit, module extras, then Delete (red, after a divider). New pages use `_IndexRowActions`; existing pages are converted automatically by `enterprise-index.js` (their original links, forms, `onclick` and SweetAlert confirmations are moved into the menu unchanged). Delete is always a soft delete behind a SweetAlert confirmation. The Actions column is never sortable.
6. Permission / role checks stay in the view (set `CanEdit`, `CanDelete`, `Visible`) - the partials do not decide permissions.

## Changes made in this pass
- Layout: `_LayoutMain` loads the shared CSS and JS once.
- Company Index rebuilt on the shared partials and DataTables (custom pager removed); company.css reduced to Company-only styles.
- `LeaveType` and `Tenant` delete links had no confirmation: now SweetAlert-confirmed.

## Known gaps (not changed on purpose / need a decision)
- Pages not using DataTables get the look only where they use `.panel-flat` tables: Role, Permission, Rbac, Payroll, OvertimeRequest, OvertimeReport, WeeklyWorkingHours, EsslSync, DatabaseManagement, RecycleBin, dashboards. They are purpose-built screens (matrices, reports, dashboards); converting them is a per-page decision.
- Some legacy pages have filter boxes that are not wired to anything (e.g. Department "All Companies / All Branches" are empty selects). Left as is because removing module filters was out of scope; they should be wired or removed per module.
- Pages whose header is not a `.panel-heading` (Attendance, Employee, LeaveApplication, HolidayGroup, AppFeatures, Auth, WeekOff) get table / badge / DataTables normalisation but keep their own header layout until moved to `_IndexHeader`.
- GET-style delete links (legacy controllers) still work; new code should use `DeleteAsPost = true` (default).
- Not run in a browser or compiled here. Check visually: Company, Department, Employee, Branch, Shift, LeaveType, Tenant, User at desktop / 768 px / 375 px.
