/* ============================================================================
   Data fix - Attendance Regularization approval chain
   Based on the check results of 25-Nov-2026.

   ASSUMPTIONS (change below if wrong):
     * Tekla-NonUs:  Team Leader = Level 3, Tekla Sr. Modeler = Level 5
     * Yogesh (26014, Team Leader) reports to Sandeep (001)
     * Keerthi (26015), Swapnil (26013), Rutuja (26012) report to Yogesh
     * Designation "Default" (placeholder) gets Level 50
     NOT touched (need your decision): SAURABH KUMAR (26016) - no department /
     designation / manager; SUNIL SONI (SYSCONFIG) - system account.

   SAFE BY DEFAULT: the script ends with ROLLBACK. Run it once, read the
   "AFTER" results, then change the last line to COMMIT and run again.
   TAKE A BACKUP FIRST. Not executed by the author.
   ============================================================================ */

USE [mpros6f7_ProsaecTotalDB];
GO
SET XACT_ABORT ON;
SET NOCOUNT ON;

DECLARE @who nvarchar(50) = 'DATAFIX-REG';

BEGIN TRAN;

/* ---------- BEFORE ---------- */
SELECT 'BEFORE' AS Stage, dep.Name AS Department, d.Name AS Designation, d.Level
FROM dbo.Designations d JOIN dbo.Departments dep ON dep.Id = d.DepartmentId
WHERE d.IsDeleted = 0 AND dep.Name IN ('Tekla-NonUs','Default') ORDER BY dep.Name, d.Level;

SELECT 'BEFORE' AS Stage, e.EmployeeCode, e.FirstName, m.EmployeeCode AS ManagerCode
FROM dbo.Employees e LEFT JOIN dbo.Employees m ON m.Id = e.ReportingManagerId
WHERE e.IsDeleted = 0 AND e.EmployeeCode IN ('001','26012','26013','26014','26015');

/* ---------- 1. Designation levels ---------- */
DECLARE @n int;

UPDATE d SET Level = 3, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = @who
FROM dbo.Designations d JOIN dbo.Departments dep ON dep.Id = d.DepartmentId
WHERE d.IsDeleted = 0 AND dep.Name = 'Tekla-NonUs' AND LTRIM(RTRIM(d.Name)) = 'Team Leader';
SET @n = @@ROWCOUNT;
IF @n <> 1 THROW 50001, 'Expected exactly 1 "Team Leader" designation in Tekla-NonUs.', 1;

UPDATE d SET Level = 5, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = @who
FROM dbo.Designations d JOIN dbo.Departments dep ON dep.Id = d.DepartmentId
WHERE d.IsDeleted = 0 AND dep.Name = 'Tekla-NonUs' AND LTRIM(RTRIM(d.Name)) = 'Tekla Sr. Modeler';
SET @n = @@ROWCOUNT;
IF @n <> 1 THROW 50002, 'Expected exactly 1 "Tekla Sr. Modeler" designation in Tekla-NonUs.', 1;

UPDATE d SET Level = 50, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = @who
FROM dbo.Designations d JOIN dbo.Departments dep ON dep.Id = d.DepartmentId
WHERE d.IsDeleted = 0 AND dep.Name = 'Default' AND LTRIM(RTRIM(d.Name)) = 'Default';
-- (0 rows is fine if this placeholder designation does not exist)

/* ---------- 2. Reporting managers ---------- */
DECLARE @sandeep nvarchar(450) = (SELECT Id FROM dbo.Employees WHERE EmployeeCode = '001'   AND IsDeleted = 0);
DECLARE @yogesh  nvarchar(450) = (SELECT Id FROM dbo.Employees WHERE EmployeeCode = '26014' AND IsDeleted = 0);
IF @sandeep IS NULL OR @yogesh IS NULL THROW 50003, 'Employee 001 or 26014 not found.', 1;

UPDATE dbo.Employees SET ReportingManagerId = @sandeep, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = @who
WHERE EmployeeCode = '26014' AND IsDeleted = 0;

UPDATE dbo.Employees SET ReportingManagerId = @yogesh, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = @who
WHERE EmployeeCode IN ('26015','26013','26012') AND IsDeleted = 0;
SET @n = @@ROWCOUNT;
IF @n <> 3 THROW 50004, 'Expected 3 employees (26015, 26013, 26012) to be updated.', 1;

/* ---------- AFTER ---------- */
SELECT 'AFTER' AS Stage, dep.Name AS Department, d.Name AS Designation, d.Level
FROM dbo.Designations d JOIN dbo.Departments dep ON dep.Id = d.DepartmentId
WHERE d.IsDeleted = 0 AND dep.Name IN ('Tekla-NonUs','Default') ORDER BY dep.Name, d.Level;

SELECT 'AFTER' AS Stage, e.EmployeeCode, e.FirstName, m.EmployeeCode AS ManagerCode
FROM dbo.Employees e LEFT JOIN dbo.Employees m ON m.Id = e.ReportingManagerId
WHERE e.IsDeleted = 0 AND e.EmployeeCode IN ('001','26012','26013','26014','26015');

-- Expected: in Tekla-NonUs the lowest Level is now Team Leader (Yogesh) = Department Head.

ROLLBACK TRAN;      -- <<< change to COMMIT TRAN after you have checked the AFTER results
-- COMMIT TRAN;
GO
