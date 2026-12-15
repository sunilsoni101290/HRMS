/* PROSAEC Total HRMS - Help Center (guides, workflows, manuals, version-aware documentation)
   Creates the 8 Help tables, adds ModuleKey/Keywords to FaqItems, seeds one category per module and the
   HELP_CENTER / HELP_MANAGE / HELP_MANUALS / HELP_WORKFLOWS permissions.
   Idempotent. Default is a dry run (ROLLBACK); set @Commit = 1 to apply.
   Order: 1) start the API once so DbSeeder creates the AppFeatures rows  2) run this script  3) restart the API (permission cache).
   @ManageRoleNames: roles that get ALL HELP_MANAGE actions (author, approve, publish). Everyone with any role gets Help Center / Manuals / Workflows View. */
DECLARE @Commit bit = 0;
DECLARE @ManageRoleNames nvarchar(max) = N'Admin,HR Admin';   -- adjust to your role names; Approve = can publish

SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.HelpCategories', N'U') IS NULL
CREATE TABLE dbo.HelpCategories (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpCategories PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpCategories_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpCategories_IsActive DEFAULT 1,
    Name nvarchar(150) NOT NULL, Description nvarchar(500) NULL, ParentCategoryId nvarchar(450) NULL,
    Icon nvarchar(60) NULL, DisplayOrder int NOT NULL CONSTRAINT DF_HelpCategories_Ord DEFAULT 0
);
IF OBJECT_ID(N'dbo.HelpArticles', N'U') IS NULL
CREATE TABLE dbo.HelpArticles (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpArticles PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpArticles_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpArticles_IsActive DEFAULT 1,
    Title nvarchar(250) NOT NULL, Slug nvarchar(200) NOT NULL, ShortDescription nvarchar(500) NULL, Content nvarchar(max) NOT NULL,
    CategoryId nvarchar(450) NULL, ArticleType nvarchar(30) NOT NULL CONSTRAINT DF_HelpArticles_Type DEFAULT 'Guide',
    TargetAudience nvarchar(30) NOT NULL CONSTRAINT DF_HelpArticles_Aud DEFAULT 'All',
    EstimatedReadingMinutes int NOT NULL CONSTRAINT DF_HelpArticles_Min DEFAULT 1, DisplayOrder int NOT NULL CONSTRAINT DF_HelpArticles_Ord DEFAULT 0,
    Status int NOT NULL CONSTRAINT DF_HelpArticles_Status DEFAULT 1, PublishedVersion int NULL, PublishedBy nvarchar(max) NULL, PublishedOn datetime2 NULL,
    LastReviewedOn datetime2 NULL, LastReviewedBy nvarchar(max) NULL, AppVersionDocumented nvarchar(50) NULL
);
IF OBJECT_ID(N'dbo.HelpArticleVersions', N'U') IS NULL
CREATE TABLE dbo.HelpArticleVersions (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpArticleVersions PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpArticleVersions_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpArticleVersions_IsActive DEFAULT 1,
    ArticleId nvarchar(450) NOT NULL, VersionNumber int NOT NULL, Title nvarchar(250) NOT NULL, Content nvarchar(max) NOT NULL,
    ChangeSummary nvarchar(500) NULL, ApprovedBy nvarchar(max) NULL, ApprovedOn datetime2 NULL
);
IF OBJECT_ID(N'dbo.HelpArticleModuleMappings', N'U') IS NULL
CREATE TABLE dbo.HelpArticleModuleMappings (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpArticleModuleMappings PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpArticleModuleMappings_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpArticleModuleMappings_IsActive DEFAULT 1,
    ArticleId nvarchar(450) NOT NULL, ModuleKey nvarchar(60) NOT NULL, PageRoute nvarchar(200) NULL, HelpContext nvarchar(200) NULL,
    ReviewedModuleVersion int NOT NULL CONSTRAINT DF_HelpMap_Rev DEFAULT 0
);
IF OBJECT_ID(N'dbo.HelpModuleChanges', N'U') IS NULL
CREATE TABLE dbo.HelpModuleChanges (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpModuleChanges PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpModuleChanges_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpModuleChanges_IsActive DEFAULT 1,
    ModuleKey nvarchar(60) NOT NULL, Version int NOT NULL, ChangeType nvarchar(20) NOT NULL CONSTRAINT DF_HelpChg_Type DEFAULT 'Both',
    Summary nvarchar(500) NOT NULL, AppVersion nvarchar(50) NULL, Source nvarchar(20) NOT NULL CONSTRAINT DF_HelpChg_Src DEFAULT 'Manual'
);
IF OBJECT_ID(N'dbo.HelpArticleAudits', N'U') IS NULL
CREATE TABLE dbo.HelpArticleAudits (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpArticleAudits PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpArticleAudits_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpArticleAudits_IsActive DEFAULT 1,
    ArticleId nvarchar(450) NOT NULL, Action nvarchar(40) NOT NULL, FromStatus nvarchar(20) NULL, ToStatus nvarchar(20) NULL,
    VersionNumber int NULL, Note nvarchar(500) NULL
);
IF OBJECT_ID(N'dbo.HelpFeedbacks', N'U') IS NULL
CREATE TABLE dbo.HelpFeedbacks (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpFeedbacks PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpFeedbacks_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpFeedbacks_IsActive DEFAULT 1,
    ArticleId nvarchar(450) NULL, FaqItemId nvarchar(450) NULL, UserId nvarchar(450) NULL, IsHelpful bit NOT NULL, Comment nvarchar(1000) NULL
);
IF OBJECT_ID(N'dbo.HelpSearchLogs', N'U') IS NULL
CREATE TABLE dbo.HelpSearchLogs (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_HelpSearchLogs PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_HelpSearchLogs_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_HelpSearchLogs_IsActive DEFAULT 1,
    SearchTerm nvarchar(200) NOT NULL, UserId nvarchar(450) NULL, ResultCount int NOT NULL
);
-- indexes
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_HelpArticles_Slug' AND object_id = OBJECT_ID('dbo.HelpArticles'))
    CREATE UNIQUE INDEX UX_HelpArticles_Slug ON dbo.HelpArticles (TenantId, Slug) WHERE IsDeleted = 0;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_HelpArticleVersions_Ver' AND object_id = OBJECT_ID('dbo.HelpArticleVersions'))
    CREATE UNIQUE INDEX UX_HelpArticleVersions_Ver ON dbo.HelpArticleVersions (ArticleId, VersionNumber) WHERE IsDeleted = 0;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HelpMap_Article' AND object_id = OBJECT_ID('dbo.HelpArticleModuleMappings'))
    CREATE INDEX IX_HelpMap_Article ON dbo.HelpArticleModuleMappings (ArticleId, ModuleKey);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_HelpChanges_Ver' AND object_id = OBJECT_ID('dbo.HelpModuleChanges'))
    CREATE UNIQUE INDEX UX_HelpChanges_Ver ON dbo.HelpModuleChanges (TenantId, ModuleKey, Version) WHERE IsDeleted = 0;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HelpAudit_Article' AND object_id = OBJECT_ID('dbo.HelpArticleAudits'))
    CREATE INDEX IX_HelpAudit_Article ON dbo.HelpArticleAudits (ArticleId, CreatedOn);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HelpFeedback_Article' AND object_id = OBJECT_ID('dbo.HelpFeedbacks'))
    CREATE INDEX IX_HelpFeedback_Article ON dbo.HelpFeedbacks (ArticleId, FaqItemId);

-- FaqItems: module link + keywords
IF COL_LENGTH('dbo.FaqItems', 'ModuleKey') IS NULL ALTER TABLE dbo.FaqItems ADD ModuleKey nvarchar(60) NULL;
IF COL_LENGTH('dbo.FaqItems', 'Keywords') IS NULL ALTER TABLE dbo.FaqItems ADD Keywords nvarchar(500) NULL;

-- one category per module, for every tenant that has the Help & Support menu
DECLARE @mods TABLE (ModuleKey nvarchar(60), Name nvarchar(150), Descr nvarchar(500), Ord int);
INSERT INTO @mods VALUES (N'GETTING_STARTED',N'Getting Started',N'Login, dashboard, profile and navigation',1),(N'EMPLOYEE',N'Employee Management',N'Employee master, profile, onboarding and lifecycle',2),(N'EMPLOYEE_DOCUMENT',N'Employee Documents',N'Document types, upload, verification, expiry',3),(N'ORGANIZATION',N'Organization Management',N'Company, branch, department, designation and masters',4),(N'ATTENDANCE',N'Attendance Management',N'Attendance, biometric, regularization, shifts, week-off, holidays',5),(N'LEAVE',N'Leave Management',N'Leave types, applications, approvals, balances',6),(N'OVERTIME',N'Overtime Management',N'OT policy, requests, approvals, reports',7),(N'PAYROLL',N'Payroll & Salary',N'Salary components, structures, CTC policy, payroll, payslips, tax',8),(N'STIPEND',N'Stipend Management',N'Stipend structure, assignment, processing, payslip',9),(N'LOAN_ADVANCE',N'Loans & Advances',N'Loan / advance types, policy, requests, recovery',10),(N'RECRUITMENT',N'Recruitment',N'Job openings, candidates, interviews',11),(N'ASSETS',N'Asset Management',N'Asset master, categories, allocation',12),(N'SECURITY',N'Security & Administration',N'Users, roles, permissions, delegation, audit and error logs',13),(N'HELP',N'Help & Support',N'Help Center, FAQ, support tickets',14);
INSERT INTO dbo.HelpCategories (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, Name, Description, DisplayOrder)
SELECT 'HLC' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), t.TenantId, 0, SYSUTCDATETIME(), N'system', 1, m.Name, m.Descr, m.Ord
FROM (SELECT DISTINCT TenantId FROM dbo.AppFeatures WHERE Code = 'HELP_SUPPORT' AND IsDeleted = 0) t
CROSS JOIN @mods m
WHERE NOT EXISTS (SELECT 1 FROM dbo.HelpCategories c WHERE c.TenantId = t.TenantId AND c.Name = m.Name AND c.IsDeleted = 0);

---------------------------------------------------------------------------------------------------
-- Permissions
---------------------------------------------------------------------------------------------------
DECLARE @perm TABLE (Feature nvarchar(50), Label nvarchar(60), Action nvarchar(50), Ord int);
INSERT INTO @perm VALUES
 ('HELP_CENTER',N'Help Center','View',1), ('HELP_MANUALS',N'User Manuals','View',1), ('HELP_WORKFLOWS',N'Workflow Guides','View',1),
 ('HELP_MANAGE',N'Manage Documentation','View',1),('HELP_MANAGE',N'Manage Documentation','Create',2),('HELP_MANAGE',N'Manage Documentation','Edit',3),
 ('HELP_MANAGE',N'Manage Documentation','Delete',4),('HELP_MANAGE',N'Manage Documentation','Approve',5);

IF NOT EXISTS (SELECT 1 FROM dbo.AppFeatures WHERE Code = 'HELP_CENTER' AND IsDeleted = 0)
    PRINT 'NOTE: AppFeatures has no HELP_CENTER row yet - start the API once (DbSeeder creates it) and re-run this script for the permission part.';
ELSE
BEGIN
    INSERT INTO dbo.Permissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, Name, Code, Module, FeatureId, Action, Description, DisplayOrder)
    SELECT 'P' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), f.TenantId, 0, SYSUTCDATETIME(), N'system', 1,
           p.Label + N' - ' + p.Action, UPPER(p.Feature + '_' + p.Action), f.Module, p.Feature, p.Action, NULL, 800 + p.Ord
    FROM @perm p
    CROSS APPLY (SELECT TOP 1 TenantId, Module FROM dbo.AppFeatures WHERE Code = p.Feature AND IsDeleted = 0) f
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions x WHERE x.IsDeleted = 0 AND x.FeatureId = p.Feature AND x.Action = p.Action)
      AND NOT EXISTS (SELECT 1 FROM dbo.Permissions x WHERE x.IsDeleted = 0 AND x.Code = UPPER(p.Feature + '_' + p.Action));

    -- every existing role may READ help (View on Help Center / Manuals / Workflows)
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, pp.Id, 1
    FROM dbo.Roles r
    JOIN dbo.Permissions pp ON pp.IsDeleted = 0 AND pp.Action = 'View' AND pp.FeatureId IN ('HELP_CENTER','HELP_MANUALS','HELP_WORKFLOWS')
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = pp.Id AND x.IsDeleted = 0);

    -- named roles manage documentation (author + approve + publish)
    IF LEN(@ManageRoleNames) > 0
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, pp.Id, 1
    FROM dbo.Roles r
    JOIN STRING_SPLIT(@ManageRoleNames, ',') s ON LTRIM(RTRIM(s.value)) = r.Name
    JOIN dbo.Permissions pp ON pp.FeatureId = 'HELP_MANAGE' AND pp.IsDeleted = 0
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = pp.Id AND x.IsDeleted = 0);
END

---------------------------------------------------------------------------------------------------
-- Report
---------------------------------------------------------------------------------------------------
SELECT t.name AS HelpTable FROM sys.tables t WHERE t.name LIKE 'Help%' ORDER BY t.name;
SELECT FeatureId, Action, COUNT(rp.Id) AS RolesGranted
FROM dbo.Permissions p LEFT JOIN dbo.RolePermissions rp ON rp.PermissionId = p.Id AND rp.IsAllowed = 1 AND rp.IsDeleted = 0
WHERE p.FeatureId LIKE 'HELP[_]%' AND p.IsDeleted = 0 GROUP BY FeatureId, Action ORDER BY FeatureId, Action;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
