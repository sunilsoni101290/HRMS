/* Trainee Self Service Portal - Phase 5: online exams on top of existing TrainingAssessments. Idempotent. */
IF OBJECT_ID(N'dbo.OnlineExamConfigs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OnlineExamConfigs
    (
        Id NVARCHAR(450) NOT NULL PRIMARY KEY, TenantId NVARCHAR(450) NULL,
        TrainingAssessmentId NVARCHAR(450) NOT NULL,
        DurationMinutes INT NOT NULL DEFAULT 30, OpensOn DATETIME2 NULL, ClosesOn DATETIME2 NULL,
        IsPublished BIT NOT NULL DEFAULT 0, ShowAnswersAfterSubmit BIT NOT NULL DEFAULT 0,
        IsDeleted BIT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1,
        CreatedOn DATETIME2 NULL, CreatedBy NVARCHAR(450) NULL, ModifiedOn DATETIME2 NULL, ModifiedBy NVARCHAR(450) NULL,
        CONSTRAINT FK_OEC_Assessment FOREIGN KEY (TrainingAssessmentId) REFERENCES dbo.TrainingAssessments(Id)
    );
    CREATE UNIQUE INDEX UX_OEC_Assessment ON dbo.OnlineExamConfigs (TenantId, TrainingAssessmentId) WHERE IsDeleted = 0;
END

IF OBJECT_ID(N'dbo.OnlineExamQuestions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OnlineExamQuestions
    (
        Id NVARCHAR(450) NOT NULL PRIMARY KEY, TenantId NVARCHAR(450) NULL,
        TrainingAssessmentId NVARCHAR(450) NOT NULL, SortOrder INT NOT NULL DEFAULT 0,
        [Text] NVARCHAR(1000) NOT NULL, OptionA NVARCHAR(300) NOT NULL, OptionB NVARCHAR(300) NOT NULL, OptionC NVARCHAR(300) NULL, OptionD NVARCHAR(300) NULL,
        CorrectOption NVARCHAR(1) NOT NULL, Marks DECIMAL(18,2) NOT NULL DEFAULT 1, Explanation NVARCHAR(500) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1,
        CreatedOn DATETIME2 NULL, CreatedBy NVARCHAR(450) NULL, ModifiedOn DATETIME2 NULL, ModifiedBy NVARCHAR(450) NULL,
        CONSTRAINT FK_OEQ_Assessment FOREIGN KEY (TrainingAssessmentId) REFERENCES dbo.TrainingAssessments(Id)
    );
    CREATE INDEX IX_OEQ_Assessment ON dbo.OnlineExamQuestions (TenantId, TrainingAssessmentId, SortOrder);
END

IF OBJECT_ID(N'dbo.OnlineExamAttempts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OnlineExamAttempts
    (
        Id NVARCHAR(450) NOT NULL PRIMARY KEY, TenantId NVARCHAR(450) NULL,
        TrainingAssessmentId NVARCHAR(450) NOT NULL, TraineeId NVARCHAR(450) NOT NULL,
        StartedOn DATETIME2 NOT NULL, DeadlineOn DATETIME2 NOT NULL, SubmittedOn DATETIME2 NULL,
        [Status] NVARCHAR(20) NOT NULL, CorrectCount INT NOT NULL DEFAULT 0, QuestionCount INT NOT NULL DEFAULT 0, Score DECIMAL(18,2) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1,
        CreatedOn DATETIME2 NULL, CreatedBy NVARCHAR(450) NULL, ModifiedOn DATETIME2 NULL, ModifiedBy NVARCHAR(450) NULL,
        CONSTRAINT FK_OEA_Assessment FOREIGN KEY (TrainingAssessmentId) REFERENCES dbo.TrainingAssessments(Id),
        CONSTRAINT FK_OEA_Trainee FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees(Id)
    );
    CREATE UNIQUE INDEX UX_OEA_Assessment_Trainee ON dbo.OnlineExamAttempts (TenantId, TrainingAssessmentId, TraineeId) WHERE IsDeleted = 0;
END

IF OBJECT_ID(N'dbo.OnlineExamAnswers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OnlineExamAnswers
    (
        Id NVARCHAR(450) NOT NULL PRIMARY KEY, TenantId NVARCHAR(450) NULL,
        OnlineExamAttemptId NVARCHAR(450) NOT NULL, OnlineExamQuestionId NVARCHAR(450) NOT NULL,
        SelectedOption NVARCHAR(1) NOT NULL, IsCorrect BIT NULL,
        IsDeleted BIT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1,
        CreatedOn DATETIME2 NULL, CreatedBy NVARCHAR(450) NULL, ModifiedOn DATETIME2 NULL, ModifiedBy NVARCHAR(450) NULL,
        CONSTRAINT FK_OEN_Attempt FOREIGN KEY (OnlineExamAttemptId) REFERENCES dbo.OnlineExamAttempts(Id),
        CONSTRAINT FK_OEN_Question FOREIGN KEY (OnlineExamQuestionId) REFERENCES dbo.OnlineExamQuestions(Id)
    );
    CREATE UNIQUE INDEX UX_OEN_Attempt_Question ON dbo.OnlineExamAnswers (OnlineExamAttemptId, OnlineExamQuestionId) WHERE IsDeleted = 0;
END
