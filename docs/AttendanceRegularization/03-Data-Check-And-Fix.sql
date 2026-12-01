/* ============================================================================
   Attendance Regularization - data check for Department / Designation / Employee
   PART 1 is READ-ONLY (safe to run anywhere). Review the results first.
   PART 2 holds UPDATE templates: fill in the real values, run on a backup/test
   copy first, and only then in production.
   Not executed by the author - review before use.
   ============================================================================ */

/* ---------------- PART 1 : CHECKS (read-only) ---------------- */

-- 1. Designations with Level 0 / out of range (Level must be 1..100; 0 would be treated as MOST senior)
SELECT 'Designation level invalid' AS Problem, d.Id, d.Name, d.Code, d.Level, dep.Name AS Department
FROM dbo.Designations d
LEFT JOIN dbo.Departments dep ON dep.Id = d.DepartmentId
WHERE d.IsDeleted = 0 AND (d.Level < 1 OR d.Level > 100);

-- 2. Employees with no Department or no Designation (cannot become Department Head / get L2 chain)
SELECT 'Employee missing department/designation' AS Problem, e.Id, e.EmployeeCode,
       e.FirstName, e.LastName, e.DepartmentId, e.DesignationId
FROM dbo.Employees e
WHERE e.IsDeleted = 0 AND (e.DepartmentId IS NULL OR e.DesignationId IS NULL);

-- 3. Employee whose Designation belongs to a different Department than the employee
SELECT 'Designation/department mismatch' AS Problem, e.EmployeeCode, e.FirstName,
       empDep.Name AS EmployeeDepartment, desDep.Name AS DesignationDepartment, d.Name AS Designation
FROM dbo.Employees e
JOIN dbo.Designations d ON d.Id = e.DesignationId
LEFT JOIN dbo.Departments empDep ON empDep.Id = e.DepartmentId
LEFT JOIN dbo.Departments desDep ON desDep.Id = d.DepartmentId
WHERE e.IsDeleted = 0 AND e.DepartmentId <> d.DepartmentId;

-- 4. Reporting manager problems: self, missing/deleted manager
SELECT 'Reporting manager invalid' AS Problem, e.EmployeeCode, e.FirstName, e.ReportingManagerId
FROM dbo.Employees e
LEFT JOIN dbo.Employees m ON m.Id = e.ReportingManagerId AND m.IsDeleted = 0
WHERE e.IsDeleted = 0 AND e.ReportingManagerId IS NOT NULL
  AND (e.ReportingManagerId = e.Id OR m.Id IS NULL);

-- 5. Employees with no Reporting Manager (chain then starts at Department Head / HR)
SELECT 'No reporting manager' AS Problem, e.EmployeeCode, e.FirstName, dep.Name AS Department
FROM dbo.Employees e
LEFT JOIN dbo.Departments dep ON dep.Id = e.DepartmentId
WHERE e.IsDeleted = 0 AND e.ReportingManagerId IS NULL;

-- 6. Who the system will treat as Department Head per department (lowest Level wins)
SELECT dep.Name AS Department, e.EmployeeCode, e.FirstName, d.Name AS Designation, d.Level,
       COUNT(*) OVER (PARTITION BY e.DepartmentId, d.Level) AS PeopleAtSameLevel
FROM dbo.Employees e
JOIN dbo.Designations d ON d.Id = e.DesignationId
JOIN dbo.Departments dep ON dep.Id = e.DepartmentId
WHERE e.IsDeleted = 0
  AND d.Level = (SELECT MIN(d2.Level) FROM dbo.Employees e2
                 JOIN dbo.Designations d2 ON d2.Id = e2.DesignationId
                 WHERE e2.IsDeleted = 0 AND e2.DepartmentId = e.DepartmentId)
ORDER BY dep.Name;

-- 7. Duplicate designation levels inside a department (head becomes ambiguous)
SELECT dep.Name AS Department, d.Level, COUNT(*) AS Designations, STRING_AGG(d.Name, ', ') AS Names
FROM dbo.Designations d
JOIN dbo.Departments dep ON dep.Id = d.DepartmentId
WHERE d.IsDeleted = 0
GROUP BY dep.Name, d.Level HAVING COUNT(*) > 1;

-- 8. Users linked to an employee? (needed for self-service requests)
SELECT 'Active user not linked to employee' AS Problem, u.Username
FROM dbo.Users u
WHERE u.IsDeleted = 0 AND u.EmployeeId IS NULL;

/* ---------------- PART 2 : FIX TEMPLATES (edit values, then run) ---------------- */
/*
BEGIN TRAN;

-- A. Set a proper Level on a designation (use the senior-low-number scheme: 1 = top)
UPDATE dbo.Designations SET Level = 3, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = 'DATAFIX'
WHERE Code = 'SH' AND IsDeleted = 0;

-- B. Give an employee a department/designation
UPDATE dbo.Employees SET DepartmentId = '<DEPT_ID>', DesignationId = '<DESIGNATION_ID>',
       ModifiedOn = SYSUTCDATETIME(), ModifiedBy = 'DATAFIX'
WHERE EmployeeCode = 'E003';

-- C. Set / fix a reporting manager
UPDATE e SET ReportingManagerId = m.Id, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = 'DATAFIX'
FROM dbo.Employees e JOIN dbo.Employees m ON m.EmployeeCode = 'E002'
WHERE e.EmployeeCode = 'E003';

-- D. Clear a self-referencing reporting manager
UPDATE dbo.Employees SET ReportingManagerId = NULL, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = 'DATAFIX'
WHERE ReportingManagerId = Id;

-- Verify with PART 1, then:
-- COMMIT TRAN;   -- or ROLLBACK TRAN;
*/
