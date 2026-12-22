/* Trainee Portal fix: BaseEntity needs DeletedOn / DeletedBy columns (error: Invalid column name 'DeletedBy'). Idempotent. */
IF OBJECT_ID(N'dbo.TraineeEnrollmentRequests',N'U') IS NOT NULL AND COL_LENGTH('dbo.TraineeEnrollmentRequests','DeletedOn') IS NULL
    ALTER TABLE dbo.TraineeEnrollmentRequests ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.TraineeEnrollmentRequests',N'U') IS NOT NULL AND COL_LENGTH('dbo.TraineeEnrollmentRequests','DeletedBy') IS NULL
    ALTER TABLE dbo.TraineeEnrollmentRequests ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.TraineeAttendanceCorrections',N'U') IS NOT NULL AND COL_LENGTH('dbo.TraineeAttendanceCorrections','DeletedOn') IS NULL
    ALTER TABLE dbo.TraineeAttendanceCorrections ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.TraineeAttendanceCorrections',N'U') IS NOT NULL AND COL_LENGTH('dbo.TraineeAttendanceCorrections','DeletedBy') IS NULL
    ALTER TABLE dbo.TraineeAttendanceCorrections ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.TrainingAssignments',N'U') IS NOT NULL AND COL_LENGTH('dbo.TrainingAssignments','DeletedOn') IS NULL
    ALTER TABLE dbo.TrainingAssignments ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.TrainingAssignments',N'U') IS NOT NULL AND COL_LENGTH('dbo.TrainingAssignments','DeletedBy') IS NULL
    ALTER TABLE dbo.TrainingAssignments ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.TrainingAssignmentSubmissions',N'U') IS NOT NULL AND COL_LENGTH('dbo.TrainingAssignmentSubmissions','DeletedOn') IS NULL
    ALTER TABLE dbo.TrainingAssignmentSubmissions ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.TrainingAssignmentSubmissions',N'U') IS NOT NULL AND COL_LENGTH('dbo.TrainingAssignmentSubmissions','DeletedBy') IS NULL
    ALTER TABLE dbo.TrainingAssignmentSubmissions ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.OnlineExamConfigs',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamConfigs','DeletedOn') IS NULL
    ALTER TABLE dbo.OnlineExamConfigs ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.OnlineExamConfigs',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamConfigs','DeletedBy') IS NULL
    ALTER TABLE dbo.OnlineExamConfigs ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.OnlineExamQuestions',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamQuestions','DeletedOn') IS NULL
    ALTER TABLE dbo.OnlineExamQuestions ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.OnlineExamQuestions',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamQuestions','DeletedBy') IS NULL
    ALTER TABLE dbo.OnlineExamQuestions ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.OnlineExamAttempts',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamAttempts','DeletedOn') IS NULL
    ALTER TABLE dbo.OnlineExamAttempts ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.OnlineExamAttempts',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamAttempts','DeletedBy') IS NULL
    ALTER TABLE dbo.OnlineExamAttempts ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.OnlineExamAnswers',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamAnswers','DeletedOn') IS NULL
    ALTER TABLE dbo.OnlineExamAnswers ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.OnlineExamAnswers',N'U') IS NOT NULL AND COL_LENGTH('dbo.OnlineExamAnswers','DeletedBy') IS NULL
    ALTER TABLE dbo.OnlineExamAnswers ADD DeletedBy NVARCHAR(450) NULL;
IF OBJECT_ID(N'dbo.TraineeNotifications',N'U') IS NOT NULL AND COL_LENGTH('dbo.TraineeNotifications','DeletedOn') IS NULL
    ALTER TABLE dbo.TraineeNotifications ADD DeletedOn DATETIME2 NULL;
IF OBJECT_ID(N'dbo.TraineeNotifications',N'U') IS NOT NULL AND COL_LENGTH('dbo.TraineeNotifications','DeletedBy') IS NULL
    ALTER TABLE dbo.TraineeNotifications ADD DeletedBy NVARCHAR(450) NULL;
GO
