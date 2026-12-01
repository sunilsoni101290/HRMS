# Soft delete - test plan

## Automated (`dotnet test Tests/SoftDelete.Tests`, EF InMemory)
Remove -> soft delete with DeletedBy/DeletedOn, hidden from queries, audit row, RemoveRange, manual `IsDeleted = true` stamped,
bypass scope deletes physically, restore (+audit), restore rejected for active record / other tenant, recycle-bin listing, entity catalogue.
**Not covered by InMemory:** the parent/child guard (raw SQL) - test it manually below.

## Manual (SQL Server, after running 01 and 02 scripts)
| # | Steps | Expected |
|---|---|---|
| 1 | Delete a Department that has no employees/children (Department list -> Delete) | Dialog says "moved to the Recycle Bin"; row disappears from the list |
| 2 | Same department in every dropdown (Employee form, filters, reports) | Not offered |
| 3 | `SELECT IsDeleted, DeletedOn, DeletedBy FROM Departments WHERE Id='<id>'` | 1, UTC time, your UserId; row still exists |
| 4 | `SELECT TOP 5 * FROM SoftDeleteAuditLogs ORDER BY PerformedOn DESC` | Action = Deleted, EntityType = Department |
| 5 | Delete a Department that still has active employees | Refused (delete fails), row unchanged |
| 6 | Delete a Branch with active departments / a Shift mapped to employees | Refused the same way |
| 7 | /RecycleBin -> Department | Deleted department listed with date and user |
| 8 | Restore it | Back in the list and dropdowns; DeletedOn/DeletedBy NULL; audit has a "Restored" row |
| 9 | Delete a parent (e.g. Designation), then try restoring a deleted child that uses it | "Related ... is deleted. Restore that record first." |
| 10 | Restore a record whose unique code is now used by an active row | "active record with the same unique value already exists" |
| 11 | Employee delete (manual soft delete module) | DeletedOn / DeletedBy now filled; audit row written |
| 12 | Delete a Biometric Device, then add a new one with the same DeviceCode | Allowed (filtered unique index) |
| 13 | Edit a salary structure / role permissions / user roles (child lines replaced) | Works as before; old lines exist as IsDeleted = 1 |
| 14 | Biometric simulator -> clear test data, run scenario again | Works (physical delete, no unique-index collision) |
| 15 | Log in as a normal employee, open /RecycleBin or call `api/recycle-bin/entities` | 403 / forbidden |
| 16 | Attendance regularization / payroll / leave screens after deleting a referenced master | Deleted master not selectable in new transactions |

## Verification SQL
```sql
-- nothing physically deleted: counts of soft-deleted rows per table
SELECT 'Departments' t, COUNT(*) c FROM Departments WHERE IsDeleted = 1;
-- deleted rows missing the new stamp (should only be legacy rows deleted before this change)
SELECT 'Employees' t, COUNT(*) c FROM Employees WHERE IsDeleted = 1 AND DeletedOn IS NULL;
-- delete / restore trail
SELECT EntityType, Action, COUNT(*) FROM SoftDeleteAuditLogs GROUP BY EntityType, Action;
```
