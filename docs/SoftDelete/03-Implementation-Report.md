# Soft delete - implementation report

**Status: written, NOT compiled or run** (no dotnet / database in the authoring environment). Build, run
`dotnet test Tests/SoftDelete.Tests`, then the SQL scripts in this folder.

## 1. What the ERP already had
- `BaseEntity.IsDeleted` and a global EF query filter `!IsDeleted` on every BaseEntity (lists, dropdowns, search, reports that use EF).
- All FKs are `Restrict`. Some modules (Employee, ...) set `IsDeleted = true` by hand.
- **~30 services physically deleted rows** with `DbSet.Remove` (Department, Designation, Branch, Company, Location, Shift,
  LeaveType/Balance/Application, Holiday groups/details, WeekOff, State/City/Country, FinancialYear, AppFeature, Attendance,
  Biometric devices/agents/mappings, EmployeeShiftMapping, plus child-line replacement in Salary, Payroll, Templates, Roles, Users).
- No `DeletedOn` / `DeletedBy`, no delete audit, no restore. No raw SQL / `ExecuteDelete` / stored-procedure deletes exist in the code.

## 2. Central mechanism (one place, no per-module copies)
| Piece | File |
|---|---|
| `DeletedOn`, `DeletedBy` on every BaseEntity | `Domain/Entities/BaseEntity.cs` |
| Physical delete -> soft delete for ALL `Remove/RemoveRange/repository.Remove` | `Infrastructure/SoftDelete/SoftDeleteProcessor.cs`, called from `ApplicationDbContext.SaveChanges[Async]` |
| Current user for `DeletedBy` | `ICurrentUserProvider` implemented by existing `TenantService` (JWT claim `UserId`) |
| Stamping + audit for modules that already set `IsDeleted = true` by hand | same processor (`StampManualSoftDeletes`) |
| Audit trail (Deleted / Restored) | `SoftDeleteAuditLog` + table `SoftDeleteAuditLogs` |
| Restore / recycle bin / audit query | `Application/Services/SoftDelete/SoftDeleteService.cs`, `API/Controllers/RecycleBinController.cs` (`api/recycle-bin`) |
| Recycle bin screen | `APP/Controllers/RecycleBinController.cs`, `Views/RecycleBin/Index.cshtml` (route `/RecycleBin`) |
| Opt-out for technical data | `[HardDeleteAllowed]` attribute, `SoftDeleteBypass.Begin()` scope |

Services were **not** edited one by one: their existing `Remove()` calls now produce an UPDATE instead of a DELETE.

## 3. Rules enforced
- **Reads:** existing global filter hides deleted rows everywhere EF is used (lists, dropdowns, search, reports, transactions that look rows up).
  `IgnoreQueryFilters` is used only in 3 places, all reviewed: request-number generation (must see deleted numbers because of the unique index),
  Announcements (already filters `IsDeleted`), Overtime request numbers.
- **Parent / child:** a row still referenced by *active* child rows is refused (`SoftDeleteBlockedException`), exactly what the old FK `Restrict`
  did on a physical delete. Children deleted in the same save (header + lines) do not block. Not applied to modules that already soft-deleted
  by hand (so their behaviour does not change).
- **Restore:** only Admin / HR / System Configurator (API checks role claims; UI hides for others), tenant-scoped, blocked while a parent is
  still deleted, blocked on unique-value conflict, audited.
- **Audit:** every delete/restore writes who/when/what; rows are never removed.
- **Data stays in the DB** for audit and recovery; no purge feature was added.

## 4. UI
- Nearly all delete buttons (38 found) already used `confirmSweetDelete` / `confirmSweetDeleteForm` from `wwwroot/js/site.js`. That one helper now says the record
  goes to the Recycle Bin and can be restored. Two native `confirm()` deletes (Holiday, Notification) were switched to it; stale
  "cannot be undone" wording was changed in Employee, Permission and Salary Template screens.
- Not changed: Role screen delete text (`Views/Role/Index.cshtml` line ~605) keeps its "no users assigned" message.

## 5. Intentional hard deletes / known limits
1. **Biometric simulator "clear test data"** stays physical (wrapped in `SoftDeleteBypass`): simulated rows would otherwise collide with the unique raw-log index.
2. Technical log tables that are not `BaseEntity` (e.g. `ErrorLog`) are untouched.
3. **Unique indexes:** `BiometricAgents(TenantId, AgentCode)` and `BiometricDevices(TenantId, DeviceCode)` were made filtered (`IsDeleted = 0`) so codes can be reused
   (`02-Unique-Index-Review.sql`). Other unfiltered unique indexes (User name/email, EmployeeCode, AssetCode, ...) are only *listed* by that script: those tables already
   soft-deleted before this change, and reusing a deleted employee code is a business decision.
4. **Replace-the-lines patterns** (Salary details, Payroll details, template lines, role permissions, user roles, week-off occurrences) now keep the old lines as soft-deleted rows. They are hidden by the filter, so behaviour is unchanged; row counts grow.
5. **Delete failures show the generic message**: most services catch every exception and return `false`, so the specific "still used by N records" text is not shown on screen yet.
6. **Authorization:** per-module delete permission is whatever each controller already had (all 51 API controllers with delete actions carry `[Authorize]`). Restore uses the role-name convention
   because no `Permission` row for restore exists; add `RECYCLE_BIN` to the RBAC seed to make it permission-based.
7. The Recycle Bin has no menu entry (menu is DB-seeded): open `/RecycleBin`.
8. `LoanAdvanceAuditInterceptor` logs a converted delete as an update (it runs after conversion); the new `SoftDeleteAuditLogs` is the delete trail.
9. Client delete links are still GET requests (existing behaviour); not changed here.
10. Stored procedures / direct SQL: none in the repository; any external report SQL must add `WHERE IsDeleted = 0` itself.
11. `Tenants`, `Users`, etc. follow the same rule; deleting a Tenant or Company with active children is refused.

## 4b. Apply order
1. `01-SoftDelete-Schema.sql` (`@Commit = 1`) -> 2. `02-Unique-Index-Review.sql` -> 3. deploy API + APP -> 4. run tests / `04-Test-Plan.md`.
**Deploy the code only after step 1**: the new columns are mapped on every entity, queries fail without them.
