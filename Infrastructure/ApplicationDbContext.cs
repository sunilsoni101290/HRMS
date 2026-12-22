using Domain.Entities;
using Domain.Interfaces;
using Infrastructure.Data;
using Infrastructure.Interfaces;
using Infrastructure.SoftDelete;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace Infrastructure
{
    public class ApplicationDbContext : DbContext
    {
        private readonly ITenantService _tenantService;
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ITenantService tenantService) : base(options)
        {
            _tenantService = tenantService;
        }

        #region 📊 API LOGGING
        public DbSet<ApiRequestLog> ApiRequestLogs { get; set; }
        public DbSet<ApiResponseLog> ApiResponseLogs { get; set; }
        public DbSet<ErrorLog> ErrorLogs { get; set; }
        #endregion

        #region 🔐 AUTH MODULE
        public DbSet<User> Users { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<RbacAuditLog> RbacAuditLogs { get; set; }
        public DbSet<RoleFeature> RoleFeatures { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<LoginHistory> LoginHistories { get; set; }
        #endregion

        #region 🏢 TENANT & SUBSCRIPTION
        public DbSet<Tenant> Tenants { get; set; }
        public DbSet<TenantFeature> TenantFeatures { get; set; }
        public DbSet<Subscription> Subscriptions { get; set; }

        #endregion

        #region 🏢 ORGANIZATION
        public DbSet<Company> Companies { get; set; }
        public DbSet<Branch> Branches { get; set; }
        public DbSet<Location> Locations { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Designation> Designations { get; set; }
        #endregion

        #region 🌍 LOCATION
        public DbSet<Country> Countries { get; set; }
        public DbSet<State> States { get; set; }
        public DbSet<City> Cities { get; set; }
        #endregion

        #region 👤 EMPLOYEE
        public DbSet<Employee> Employees { get; set; }
        public DbSet<EmployeeDocument> EmployeeDocuments { get; set; }
        public DbSet<EmployeeBankDetail> EmployeeBankDetails { get; set; }
        public DbSet<EmployeePFDetail> EmployeePFDetails { get; set; }
        public DbSet<EmployeeESICDetail> EmployeeESICDetails { get; set; }
        public DbSet<EmployeeEducationDetail> EmployeeEducationDetails { get; set; }
        public DbSet<EmployeeShiftMapping> EmployeeShiftMappings { get; set; }
        #endregion

        #region ⏱️ ATTENDANCE
        public DbSet<Attendance> Attendances { get; set; }
        public DbSet<AttendanceLog> AttendanceLogs { get; set; }
        public DbSet<Shift> Shifts { get; set; }
        public DbSet<BiometricDevice> BiometricDevices { get; set; }
        public DbSet<BiometricAttendanceLog> BiometricAttendanceLogs { get; set; }
        public DbSet<EmployeeBiometricMapping> EmployeeBiometricMappings { get; set; }
        public DbSet<BiometricAgent> BiometricAgents { get; set; }
        public DbSet<BiometricDeviceTestRequest> BiometricDeviceTestRequests { get; set; }
        public DbSet<BiometricSyncLog> BiometricSyncLogs { get; set; }

        // eSSL eTimeTrackLite1 direct-SQL attendance integration - the
        // per-tenant sync cursor/lock. History for this feature reuses
        // BiometricSyncLogs above (SyncType = "EsslDbPull") rather than a
        // second history table. See Domain/Entities/EsslAttendanceSyncState.cs.
        public DbSet<EsslAttendanceSyncState> EsslAttendanceSyncStates { get; set; }

        // Editable connection/sync configuration for the eSSL integration -
        // one row per tenant. See Domain/Entities/EsslIntegrationSetting.cs.
        public DbSet<EsslIntegrationSetting> EsslIntegrationSettings { get; set; }
        #endregion

        #region 🛠️ DATABASE MANAGEMENT MODULE (Phase A)
        // One settings row per tenant. See Domain/Entities/DatabaseManagementSettings.cs.
        public DbSet<DatabaseManagementSettings> DatabaseManagementSettings { get; set; }

        // Schema only in Phase A - no writer yet; later phases (Execute/Restore/Swap) insert here.
        public DbSet<DatabaseOperationHistory> DatabaseOperationHistories { get; set; }

        // Schema only in Phase A - no writer yet; later phases (Backup) insert here.
        public DbSet<DatabaseBackupHistory> DatabaseBackupHistories { get; set; }

        // Standalone Historical Attendance Sync feature - COMPLETELY
        // SEPARATE from EsslAttendanceSyncState above (its own lock/audit
        // row per run, never reused by or reusing the eSSL pipeline). See
        // Domain/Entities/HistoricalAttendanceSyncJob.cs and the root-level
        // "Create HistoricalAttendanceSyncJob table and
        // ProcessHistoricalBiometricAttendance SP.sql" script (run that
        // script once - EF migrations are not used for this table, matching
        // this codebase's existing convention for BiometricAttendanceLogs-
        // adjacent tables/indexes, see EsslBulkStaging.sql).
        public DbSet<HistoricalAttendanceSyncJob> HistoricalAttendanceSyncJobs { get; set; }


        public DbSet<AttendanceRegularization> AttendanceRegularizations { get; set; }
        public DbSet<AttendanceRegularizationApprovalHistory> AttendanceRegularizationApprovalHistories { get; set; }
        public DbSet<AttendanceRegularizationAudit> AttendanceRegularizationAudits { get; set; }

        // Company-wide attendance rules (separate from Shift's per-shift
        // timing) - see Domain/Entities/AttendancePolicy.cs.
        public DbSet<AttendancePolicy> AttendancePolicies { get; set; }

        // Work From Home requests (date-range, single-level approval) - see
        // Domain/Entities/WfhRequest.cs / WfhRequestService.
        public DbSet<WfhRequest> WfhRequests { get; set; }

        // On Duty requests (date-range, single-level approval) - near-exact
        // mirror of WfhRequests, no monthly limit - see
        // Domain/Entities/OnDutyRequest.cs / OnDutyRequestService.
        public DbSet<OnDutyRequest> OnDutyRequests { get; set; }

        // Short Leave requests (a few hours off during a working day,
        // single-level approval) - unlike WfhRequests/OnDutyRequests, does
        // NOT write back to Attendance; deducts a fractional day from a
        // chosen LeaveType's balance instead - see
        // Domain/Entities/ShortLeaveRequest.cs / ShortLeaveRequestService.
        public DbSet<ShortLeaveRequest> ShortLeaveRequests { get; set; }

        // Overtime (OT) management - see Domain/Entities/OvertimeRequest.cs.
        public DbSet<OvertimePolicy> OvertimePolicies { get; set; }
        public DbSet<OvertimeRequest> OvertimeRequests { get; set; }
        public DbSet<OvertimeApprovalHistory> OvertimeApprovalHistories { get; set; }
        public DbSet<OvertimeWeeklySummary> OvertimeWeeklySummaries { get; set; }

        // Training & Development (Phase 1: masters + trainee registration) - see Domain/Entities/TrainingMasters.cs, Trainee.cs.
        public DbSet<TrainingCategory> TrainingCategories { get; set; }
        public DbSet<TrainingType> TrainingTypes { get; set; }
        public DbSet<TrainingSkill> TrainingSkills { get; set; }
        public DbSet<TrainingLocation> TrainingLocations { get; set; }
        public DbSet<TrainingTrainer> TrainingTrainers { get; set; }
        public DbSet<TrainingAuditLog> TrainingAuditLogs { get; set; }
        public DbSet<Trainee> Trainees { get; set; }
        public DbSet<TraineeEducation> TraineeEducations { get; set; }
        public DbSet<TraineeDocument> TraineeDocuments { get; set; }
        public DbSet<TraineeStatusHistory> TraineeStatusHistories { get; set; }
        public DbSet<TraineeUserMapping> TraineeUserMappings { get; set; }
        public DbSet<TraineeEnrollmentRequest> TraineeEnrollmentRequests { get; set; }
        public DbSet<TraineeAttendanceCorrection> TraineeAttendanceCorrections { get; set; }
        public DbSet<TrainingAssignment> TrainingAssignments { get; set; }
        public DbSet<TrainingAssignmentSubmission> TrainingAssignmentSubmissions { get; set; }
        public DbSet<OnlineExamConfig> OnlineExamConfigs { get; set; }
        public DbSet<OnlineExamQuestion> OnlineExamQuestions { get; set; }
        public DbSet<OnlineExamAttempt> OnlineExamAttempts { get; set; }
        public DbSet<OnlineExamAnswer> OnlineExamAnswers { get; set; }
        public DbSet<TraineeNotification> TraineeNotifications { get; set; }
        public DbSet<TrainingCompletion> TrainingCompletions { get; set; }
        public DbSet<TrainingCertificate> TrainingCertificates { get; set; }
        public DbSet<TrainingConversion> TrainingConversions { get; set; }
        public DbSet<EmployeeProfileChangeRequest> EmployeeProfileChangeRequests { get; set; }
        public DbSet<EmployeeProfileChangeItem> EmployeeProfileChangeItems { get; set; }
        public DbSet<PerfGoal> PerfGoals { get; set; }
        public DbSet<PerfGoalUpdate> PerfGoalUpdates { get; set; }
        public DbSet<AppraisalCycle> AppraisalCycles { get; set; }
        public DbSet<PerfAppraisal> PerfAppraisals { get; set; }
        public DbSet<PerfSkill> PerfSkills { get; set; }
        public DbSet<PerfEmployeeSkill> PerfEmployeeSkills { get; set; }
        public DbSet<PerfFeedback360> PerfFeedback360s { get; set; }
        public DbSet<TrainingNomination> TrainingNominations { get; set; }
        // Training Phase 2: planning
        public DbSet<TrainingProgram> TrainingPrograms { get; set; }
        public DbSet<TrainingProgramSkill> TrainingProgramSkills { get; set; }
        public DbSet<TrainingBatch> TrainingBatches { get; set; }
        public DbSet<TrainingBatchTrainee> TrainingBatchTrainees { get; set; }
        public DbSet<TrainingSession> TrainingSessions { get; set; }

        // Training Phase 3: operations
        public DbSet<TrainingAttendance> TrainingAttendances { get; set; }
        public DbSet<TrainingMaterial> TrainingMaterials { get; set; }
        public DbSet<TrainingAssessment> TrainingAssessments { get; set; }
        public DbSet<TrainingAssessmentResult> TrainingAssessmentResults { get; set; }
        public DbSet<TrainingFeedback> TrainingFeedbacks { get; set; }

        // Training Phase 4: trainee stipend
        public DbSet<TraineeStipendAssignment> TraineeStipendAssignments { get; set; }
        public DbSet<TraineeStipendRun> TraineeStipendRuns { get; set; }
        public DbSet<TraineeStipendRunLine> TraineeStipendRunLines { get; set; }

        // Comp Off candidates ("System-detected, HR-approved") - created only
        // by CompOffDetectionService, reviewed (Approve/Reject) by HR - see
        // Domain/Entities/CompOffCandidate.cs / CompOffService.
        public DbSet<CompOffCandidate> CompOffCandidates { get; set; }

        #endregion

        #region 🧾 PROBATION & CONFIRMATION (Maker-Checker)
        // Foundational Maker-Checker (segregation-of-duties) workflow - see
        // Domain/Entities/ProbationConfirmation.cs / ProbationConfirmationService.
        public DbSet<ProbationConfirmation> ProbationConfirmations { get; set; }
        #endregion

        #region 🧾 PIP (Performance Improvement Plan) (Maker-Checker)
        // Phase 2 of Probation & Confirmation - see
        // Domain/Entities/PipRecord.cs / PipService. Maker-checker applies
        // to the final outcome resolution, not creation.
        public DbSet<PipRecord> PipRecords { get; set; }
        #endregion

        #region 🧾 EMPLOYEE TRANSFER (Maker-Checker)
        // Phase 3 of Probation & Confirmation (Employee Lifecycle) - see
        // Domain/Entities/EmployeeTransfer.cs / EmployeeTransferService.
        public DbSet<EmployeeTransfer> EmployeeTransfers { get; set; }
        #endregion

        #region 🧾 EMPLOYEE FEEDBACK
        // Phase 4 of Probation & Confirmation (Employee Lifecycle) - plain
        // CRUD, no maker-checker - see Domain/Entities/EmployeeFeedback.cs /
        // EmployeeFeedbackService.
        public DbSet<EmployeeFeedback> EmployeeFeedbacks { get; set; }
        #endregion

        #region 🧾 REJOINING
        // Phase 5 (final) of Probation & Confirmation (Employee Lifecycle) -
        // simple, single-step, HR-permission-gated rehire action, no
        // maker-checker - see Domain/Entities/RejoiningHistory.cs /
        // RejoiningService.
        public DbSet<RejoiningHistory> RejoiningHistories { get; set; }
        #endregion

        #region  📅 LEAVE
        public DbSet<LeaveType> LeaveTypes { get; set; }
        public DbSet<LeaveBalance> LeaveBalances { get; set; }
        public DbSet<LeaveBalanceTransaction> LeaveBalanceTransactions { get; set; }
        public DbSet<LeaveApplication> LeaveApplications { get; set; }
        public DbSet<LeaveApprovalHistory> LeaveApprovalHistories { get; set; }
        public DbSet<ApprovalDelegation> ApprovalDelegations { get; set; }
        #endregion

        #region 💰 PAYROLL
        public DbSet<Payroll> Payrolls { get; set; }
        public DbSet<PayrollDetail> PayrollDetails { get; set; }
        public DbSet<PayrollAuditLog> PayrollAuditLogs { get; set; }
        public DbSet<Payslip> Payslips { get; set; }
        public DbSet<SalaryComponent> SalaryComponents { get; set; }
        public DbSet<SalaryStructure> SalaryStructures { get; set; }
        public DbSet<SalaryDetail> SalaryDetails { get; set; }
        public DbSet<SoftDeleteAuditLog> SoftDeleteAuditLogs { get; set; }
        public DbSet<CtcSalaryPolicy> CtcSalaryPolicies { get; set; }
        public DbSet<StipendSalaryStructure> StipendSalaryStructures { get; set; }
        public DbSet<StipendApprovalHistory> StipendApprovalHistories { get; set; }
        public DbSet<StipendSalaryAssignment> StipendSalaryAssignments { get; set; }
        public DbSet<StipendSalaryRevision> StipendSalaryRevisions { get; set; }
        public DbSet<StipendProcessing> StipendProcessings { get; set; }
        public DbSet<StipendProcessingDetail> StipendProcessingDetails { get; set; }
        public DbSet<StipendDeduction> StipendDeductions { get; set; }
        public DbSet<StipendPaymentHistory> StipendPaymentHistories { get; set; }
        public DbSet<StipendPayslip> StipendPayslips { get; set; }
        public DbSet<CtcSalaryPolicyEvent> CtcSalaryPolicyEvents { get; set; }
        public DbSet<CtcProfessionalTaxRule> CtcProfessionalTaxRules { get; set; }
        public DbSet<CtcStatutoryConfig> CtcStatutoryConfigs { get; set; }
        public DbSet<ProfessionalTaxStateRule> ProfessionalTaxStateRules { get; set; }
        public DbSet<ProfessionalTaxSlab> ProfessionalTaxSlabs { get; set; }
        public DbSet<ProfessionalTaxRegistration> ProfessionalTaxRegistrations { get; set; }
        public DbSet<ProfessionalTaxCalculationAudit> ProfessionalTaxCalculationAudits { get; set; }
        public DbSet<CtcSalaryStructure> CtcSalaryStructures { get; set; }
        public DbSet<SalaryTemplate> SalaryTemplates { get; set; }
        public DbSet<SalaryTemplateDetail> SalaryTemplateDetails { get; set; }
        public DbSet<SalaryTemplateVersion> SalaryTemplateVersions { get; set; }
        public DbSet<SalaryTemplateAuditLog> SalaryTemplateAuditLogs { get; set; }

        // Employee statutory identification (UAN / PF Member ID / ESIC IP) - encrypted at rest.
        public DbSet<EmployeeStatutoryDetail> EmployeeStatutoryDetails { get; set; }
        public DbSet<EmployeePFMembership> EmployeePFMemberships { get; set; }
        public DbSet<EmployeeStatutoryAuditLog> EmployeeStatutoryAuditLogs { get; set; }
        public DbSet<EmployeeDocumentAuditLog> EmployeeDocumentAuditLogs { get; set; }
        public DbSet<EmployeeProfileExtra> EmployeeProfileExtras { get; set; }
        public DbSet<EmployeeProfileAuditLog> EmployeeProfileAuditLogs { get; set; }

        // Payslip Request approval workflow (Employee -> Reporting Manager
        // -> Finance) - see Domain/Entities/PayslipRequest.cs.
        public DbSet<PayslipRequest> PayslipRequests { get; set; }
        public DbSet<PayslipRequestAudit> PayslipRequestAudits { get; set; }
        #endregion

        #region 🧾 TAXATION (Income Tax / TDS - India)
        // Enterprise Taxation Module - see Domain/Entities/TaxSlab.cs,
        // TaxDeclaration.cs, EmployeeTaxComputation.cs and
        // Application/Services/Taxation/*.
        public DbSet<TaxSlab> TaxSlabs { get; set; }
        public DbSet<TaxDeclaration> TaxDeclarations { get; set; }
        public DbSet<EmployeeTaxComputation> EmployeeTaxComputations { get; set; }
        public DbSet<TaxSetting> TaxSettings { get; set; }
        #endregion

        #region 💼 ASSET
        public DbSet<Asset> Assets { get; set; }
        public DbSet<AssetCategory> AssetCategories { get; set; }
        public DbSet<AssetAllocation> AssetAllocations { get; set; }
        public DbSet<AssetHistory> AssetHistories { get; set; }
        #endregion

        #region ✅ TASKS
        public DbSet<EmployeeTask> EmployeeTasks { get; set; }
        #endregion

        #region 🎯 RECRUITMENT
        public DbSet<Candidate> Candidates { get; set; }
        public DbSet<JobOpening> JobOpenings { get; set; }
        public DbSet<CandidateApplication> CandidateApplications { get; set; }
        public DbSet<InterviewSchedule> InterviewSchedules { get; set; }
        #endregion

        #region 🧑‍💼 ONBOARDING
        public DbSet<OnboardingCase> OnboardingCases { get; set; }
        public DbSet<OnboardingChecklistItem> OnboardingChecklistItems { get; set; }
        public DbSet<OnboardingChecklistTemplateItem> OnboardingChecklistTemplateItems { get; set; }
        #endregion

        #region 📢 NOTIFICATION
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<NotificationGroup> NotificationGroups { get; set; }
        public DbSet<NotificationGroupAccess> NotificationGroupAccesses { get; set; }
        public DbSet<NotificationGroupUser> NotificationGroupUsers { get; set; }
        public DbSet<NotificationRecipient> NotificationRecipients { get; set; }
        #endregion

        #region ⚙️ MASTER TABLES
        public DbSet<AppFeature> AppFeatures { get; set; }
        // Menu Bar redesign - per-user pinned Favorites / Quick Access
        // (Domain/Entities/UserFavoriteMenu.cs). Sits in this region since
        // it is menu-adjacent master data, not a transactional table.
        public DbSet<UserFavoriteMenu> UserFavoriteMenus { get; set; }
        public DbSet<FinancialYear> FinancialYears { get; set; }
        public DbSet<HolidayGroup> HolidayGroups { get; set; }
        public DbSet<HolidayGroupDetail> HolidayGroupDetails { get; set; }
        public DbSet<WeekOff> WeekOffs { get; set; }
        // Additive - child rows for WeekOff.PatternType ==
        // NthWeekdayOfMonth (e.g. "2nd and 4th Saturday"). See
        // Domain/Entities/WeekOff.cs and Domain/Helper/WeekOffCalculator.cs.
        public DbSet<WeekOffOccurrence> WeekOffOccurrences { get; set; }
        public DbSet<SequenceMaster> SequenceMasters { get; set; }
        #endregion

        #region 📢 ANNOUNCEMENT & EVENTS
        public DbSet<Announcement> Announcements { get; set; }
        public DbSet<Event> Events { get; set; }
        public DbSet<EventParticipant> EventParticipants { get; set; }

        #endregion

        #region 🎫 HELP & SUPPORT
        public DbSet<SupportTicket> SupportTickets { get; set; }
        public DbSet<SupportTicketReply> SupportTicketReplies { get; set; }
        public DbSet<FaqItem> FaqItems { get; set; }
        public DbSet<HelpCategory> HelpCategories { get; set; }
        public DbSet<HelpArticle> HelpArticles { get; set; }
        public DbSet<HelpArticleVersion> HelpArticleVersions { get; set; }
        public DbSet<HelpArticleModuleMapping> HelpArticleModuleMappings { get; set; }
        public DbSet<HelpModuleChange> HelpModuleChanges { get; set; }
        public DbSet<HelpArticleAudit> HelpArticleAudits { get; set; }
        public DbSet<HelpFeedback> HelpFeedbacks { get; set; }
        public DbSet<HelpSearchLog> HelpSearchLogs { get; set; }

        #endregion

        #region 💰 LOAN & ADVANCE
        // Masters - see Domain/Entities/LoanType.cs / AdvanceType.cs.
        public DbSet<LoanType> LoanTypes { get; set; }
        public DbSet<AdvanceType> AdvanceTypes { get; set; }

        // Policy (versioned) + its configurable N-level approval matrix -
        // see Domain/Entities/LoanPolicy.cs / LoanPolicyApprovalLevel.cs.
        public DbSet<LoanPolicy> LoanPolicies { get; set; }
        public DbSet<LoanPolicyApprovalLevel> LoanPolicyApprovalLevels { get; set; }

        // Loan request/account (Maker-Checker, N-level) + its EMI schedule
        // and payment ledger - see Domain/Entities/EmployeeLoan.cs.
        public DbSet<EmployeeLoan> EmployeeLoans { get; set; }
        public DbSet<LoanApprovalHistory> LoanApprovalHistories { get; set; }
        public DbSet<LoanEmiSchedule> LoanEmiSchedules { get; set; }
        public DbSet<LoanPaymentHistory> LoanPaymentHistories { get; set; }

        // Advance request/account - near-mirror of EmployeeLoan, no
        // interest amortization - see Domain/Entities/EmployeeAdvance.cs.
        public DbSet<EmployeeAdvance> EmployeeAdvances { get; set; }
        public DbSet<AdvanceApprovalHistory> AdvanceApprovalHistories { get; set; }
        public DbSet<AdvanceInstallment> AdvanceInstallments { get; set; }
        public DbSet<AdvancePaymentHistory> AdvancePaymentHistories { get; set; }

        // Shared/polymorphic - see Domain/Entities/LoanAdvanceAttachment.cs
        // / LoanAdvanceAuditLog.cs.
        public DbSet<LoanAdvanceAttachment> LoanAdvanceAttachments { get; set; }
        public DbSet<LoanAdvanceAuditLog> LoanAdvanceAuditLogs { get; set; }
        #endregion

        #region 🔥 MODEL CONFIGURATION
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // =====================================================
            // 🔐 UNIQUE INDEXES
            // =====================================================
            modelBuilder.Entity<ApiResponseLog>(entity =>
            {
                entity.ToTable("ApiResponseLogs");

                entity.HasKey(e => e.Id);

                // 🔹 Identity / Codes
                entity.Property(e => e.Id)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(e => e.RequestId)
                    .HasMaxLength(50);

                entity.Property(e => e.CorrelationId)
                    .HasMaxLength(100);

                // 🔹 API Info
                entity.Property(e => e.Endpoint)
                    .HasMaxLength(500);

                entity.Property(e => e.Controller)
                    .HasMaxLength(100);

                entity.Property(e => e.Action)
                    .HasMaxLength(100);

                entity.Property(e => e.Method)
                    .HasMaxLength(10);

                // 🔹 Response
                entity.Property(e => e.ResponseBody)
                    .HasColumnType("nvarchar(max)");

                entity.Property(e => e.StatusCode);

                entity.Property(e => e.IsSuccess);

                // 🔹 Performance
                entity.Property(e => e.ExecutionTimeMs);

                // 🔹 User
                entity.Property(e => e.UserId)
                    .HasMaxLength(50);

                entity.Property(e => e.UserName)
                    .HasMaxLength(150);

                // 🔹 Multi-Tenant
                entity.Property(e => e.CompanyId)
                    .HasMaxLength(50);

                entity.Property(e => e.BranchId)
                    .HasMaxLength(50);

                // 🔹 Client
                entity.Property(e => e.IPAddress)
                    .HasMaxLength(50);

                entity.Property(e => e.UserAgent)
                    .HasMaxLength(500);

                // 🔹 Time
                entity.Property(e => e.ResponseTime)
                    .IsRequired();

                // 🔹 Extra
                entity.Property(e => e.Remarks)
                    .HasMaxLength(500);

                // 🔹 Indexes (IMPORTANT)
                entity.HasIndex(e => e.Id).IsUnique();
                entity.HasIndex(e => e.RequestId);
                entity.HasIndex(e => e.CorrelationId);
                entity.HasIndex(e => e.UserId);
                entity.HasIndex(e => e.CompanyId);
                entity.HasIndex(e => e.ResponseTime);
            });

            modelBuilder.Entity<ErrorLog>(entity =>
            {
                entity.ToTable("ErrorLogs");

                entity.HasKey(e => e.Id);

                // 🔹 Identity
                entity.Property(e => e.Id)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(e => e.RequestId)
                    .HasMaxLength(50);

                entity.Property(e => e.CorrelationId)
                    .HasMaxLength(100);

                // 🔹 Error Info
                entity.Property(e => e.ErrorMessage)
                    .HasColumnType("nvarchar(max)");

                entity.Property(e => e.ExceptionType)
                    .HasMaxLength(200);

                entity.Property(e => e.StackTrace)
                    .HasColumnType("nvarchar(max)");

                entity.Property(e => e.InnerException)
                    .HasColumnType("nvarchar(max)");

                // 🔹 API Context
                entity.Property(e => e.Endpoint)
                    .HasMaxLength(500);

                entity.Property(e => e.Controller)
                    .HasMaxLength(100);

                entity.Property(e => e.Action)
                    .HasMaxLength(100);

                entity.Property(e => e.Method)
                    .HasMaxLength(10);

                // 🔹 Categorization (System Configurator Error Log screen)
                entity.Property(e => e.ModuleName)
                    .HasMaxLength(150);

                entity.Property(e => e.FeatureName)
                    .HasMaxLength(150);

                entity.HasIndex(e => e.ModuleName);
                entity.HasIndex(e => e.IsResolved);
                entity.HasIndex(e => e.ErrorTime);

                // 🔹 Request Snapshot
                entity.Property(e => e.RequestBody)
                    .HasColumnType("nvarchar(max)");

                entity.Property(e => e.QueryParams)
                    .HasColumnType("nvarchar(max)");

                // 🔹 User
                entity.Property(e => e.UserId)
                    .HasMaxLength(50);

                entity.Property(e => e.UserName)
                    .HasMaxLength(150);

                // 🔹 Multi-Tenant
                entity.Property(e => e.CompanyId)
                    .HasMaxLength(50);

                // 🔹 Client
                entity.Property(e => e.IPAddress)
                    .HasMaxLength(50);

                entity.Property(e => e.UserAgent)
                    .HasMaxLength(500);

                // 🔹 Severity
                entity.Property(e => e.LogLevel)
                    .HasMaxLength(20);

                // 🔹 Time
                entity.Property(e => e.ErrorTime)
                    .IsRequired();

                // 🔹 Resolution
                entity.Property(e => e.IsResolved);

                entity.Property(e => e.ResolvedBy)
                    .HasMaxLength(100);

                entity.Property(e => e.ResolvedOn);

                // 🔹 Extra
                entity.Property(e => e.Remarks)
                    .HasMaxLength(500);

                // 🔹 Indexes (CRITICAL for debugging)
                entity.HasIndex(e => e.Id).IsUnique();
                entity.HasIndex(e => e.RequestId);
                entity.HasIndex(e => e.CorrelationId);
                entity.HasIndex(e => e.UserId);
                entity.HasIndex(e => e.CompanyId);
                entity.HasIndex(e => e.ErrorTime);
                entity.HasIndex(e => e.LogLevel);
            });

            modelBuilder.Entity<User>()
                .HasIndex(x => x.Username)
                .IsUnique();

            modelBuilder.Entity<User>()
                .HasIndex(x => x.Email)
                .IsUnique();

            modelBuilder.Entity<Employee>()
                .HasIndex(x => x.EmployeeCode)
                .IsUnique();

            modelBuilder.Entity<Asset>()
                .HasIndex(x => x.AssetCode)
                .IsUnique();

            modelBuilder.Entity<Attendance>()
                .HasIndex(x => new { x.EmployeeId, x.Date });

            // AttendanceService's Punch*/Break*CoreAsync "does an
            // Attendance row already exist for this Employee+Shift+Date"
            // lookup filters on all three columns - the (EmployeeId, Date)
            // index above still requires a scan
            // across every Shift the employee has ever had. See
            // "add attendance processing performance indexes.sql".
            modelBuilder.Entity<Attendance>()
                .HasIndex(x => new { x.EmployeeId, x.ShiftId, x.Date })
                .HasDatabaseName("IX_Attendances_Employee_Shift_Date");

            // EmployeeShiftMapping had no explicit indexes before this
            // feature - AttendanceService's shift-resolution query
            // (EmployeeShiftMapping active-as-of a date) runs this same
            // "latest EffectiveFrom for this Employee" lookup on every
            // punch.
            modelBuilder.Entity<EmployeeShiftMapping>()
                .HasIndex(x => new { x.EmployeeId, x.EffectiveFrom })
                .HasDatabaseName("IX_EmployeeShiftMappings_Employee_EffectiveFrom");

            // AttendanceLog had no explicit indexes before this feature -
            // AttendanceId/EmployeeId are the two lookup paths used by
            // AttendanceService (Include(x => x.Logs)) and
            // AttendanceProcessorService's tag-back query; PunchTime backs
            // the "find the log for this exact punch" lookup used there too.
            modelBuilder.Entity<AttendanceLog>()
                .HasIndex(x => x.AttendanceId);

            modelBuilder.Entity<AttendanceLog>()
                .HasIndex(x => new { x.EmployeeId, x.PunchTime });

            // DB-level idempotency backstop: the same raw biometric punch
            // can never be linked to more than one AttendanceLog. Filtered
            // so manual/web punches (BiometricAttendanceLogId = NULL) are
            // never constrained by this.
            modelBuilder.Entity<AttendanceLog>()
                .HasIndex(x => x.BiometricAttendanceLogId)
                .IsUnique()
                .HasFilter("[BiometricAttendanceLogId] IS NOT NULL")
                .HasDatabaseName("IX_AttendanceLogs_BiometricAttendanceLogId");

            // Direct-source idempotency (AttenInfo -> AttendanceLogs): the same source
            // punch (SourceSystem + SourceRecordId) can never produce two live logs.
            // Filtered so manual/web punches (SourceRecordId NULL) are unconstrained.
            modelBuilder.Entity<AttendanceLog>()
                .HasIndex(x => new { x.TenantId, x.SourceSystem, x.SourceRecordId })
                .IsUnique()
                .HasFilter("[SourceRecordId] IS NOT NULL AND [IsDeleted] = 0")
                .HasDatabaseName("UX_AttendanceLogs_Source");

            modelBuilder.Entity<AttendanceRegularization>()
                .HasIndex(x => new { x.EmployeeId, x.Date });

            modelBuilder.Entity<AttendanceRegularization>()
                .HasIndex(x => x.RequestNumber)
                .IsUnique()
                .HasFilter("[RequestNumber] IS NOT NULL")
                .HasDatabaseName("IX_AttendanceRegularizations_RequestNumber");

            modelBuilder.Entity<AttendanceRegularization>()
                .HasIndex(x => new { x.TenantId, x.Status });

            modelBuilder.Entity<AttendanceRegularizationAudit>()
                .HasIndex(x => x.AttendanceRegularizationId);

            modelBuilder.Entity<AttendanceRegularizationAudit>()
                .HasIndex(x => new { x.EmployeeId, x.AttendanceDate });

            modelBuilder.Entity<AttendanceRegularizationAudit>()
                .Property(x => x.OriginalWorkingHours).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<AttendanceRegularizationAudit>()
                .Property(x => x.CorrectedWorkingHours).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<AttendanceRegularizationAudit>()
                .HasOne(x => x.AttendanceRegularization)
                .WithMany()
                .HasForeignKey(x => x.AttendanceRegularizationId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AttendanceRegularizationAudit>()
                .HasOne(x => x.Attendance)
                .WithMany()
                .HasForeignKey(x => x.AttendanceId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AttendancePolicy>()
                .HasIndex(x => x.TenantId);

            modelBuilder.Entity<AttendancePolicy>()
                .HasIndex(x => new { x.TenantId, x.CompanyId, x.IsActive, x.EffectiveFrom });

            // Menu Bar redesign - Favorites / Quick Access. A user can pin
            // the same AppFeature only once (filtered so a soft-deleted
            // un-pin does not permanently block re-pinning the same item).
            modelBuilder.Entity<UserFavoriteMenu>()
                .HasIndex(x => new { x.UserId, x.AppFeatureId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_UserFavoriteMenus_UserId_AppFeatureId");

            modelBuilder.Entity<UserFavoriteMenu>()
                .HasIndex(x => x.UserId);

            // Work From Home requests - EmployeeId for "my requests"/
            // approver-scoped lookups, (TenantId, Status) for admin/HR
            // list + pending-count queries.
            modelBuilder.Entity<WfhRequest>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<WfhRequest>()
                .HasIndex(x => new { x.TenantId, x.Status });

            // On Duty requests - same indexing rationale as WfhRequest
            // above: EmployeeId for "my requests"/approver-scoped lookups,
            // (TenantId, Status) for admin/HR list + pending-count queries.
            modelBuilder.Entity<OnDutyRequest>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<OnDutyRequest>()
                .HasIndex(x => new { x.TenantId, x.Status });

            // Short Leave requests - same indexing rationale as
            // WfhRequest/OnDutyRequest above: EmployeeId for "my requests"/
            // approver-scoped lookups, (TenantId, Status) for admin/HR
            // list + pending-count queries.
            modelBuilder.Entity<ShortLeaveRequest>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<ShortLeaveRequest>()
                .HasIndex(x => new { x.TenantId, x.Status });

            // Overtime (OT). RequestNo unique per tenant; (EmployeeId, OtDate)
            // drives overlap/duplicate checks; weekly summary is unique per
            // employee + week so recalculation is idempotent. Hour columns
            // use decimal(9,2) (payroll precision, no float drift).
            modelBuilder.Entity<OvertimeRequest>().HasIndex(x => new { x.TenantId, x.RequestNo }).IsUnique();
            modelBuilder.Entity<OvertimeRequest>().HasIndex(x => new { x.EmployeeId, x.OtDate });
            modelBuilder.Entity<OvertimeRequest>().HasIndex(x => new { x.TenantId, x.Status });
            modelBuilder.Entity<OvertimeRequest>().Property(x => x.RequestedHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeRequest>().Property(x => x.ApprovedHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeRequest>().Property(x => x.ActualOtHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeRequest>().Property(x => x.PayableHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeRequest>().Property(x => x.UnapprovedExcessHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeRequest>().Property(x => x.AppliedMultiplier).HasPrecision(6, 3);
            modelBuilder.Entity<OvertimeApprovalHistory>().HasIndex(x => x.OvertimeRequestId);
            modelBuilder.Entity<OvertimeApprovalHistory>().Property(x => x.HoursBefore).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeApprovalHistory>().Property(x => x.HoursAfter).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().HasIndex(x => new { x.EmployeeId, x.WeekStartDate }).IsUnique();
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.ScheduledWorkingHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.ActualWorkedHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.WeeklyStandardHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.WeeklyOtExcess).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.DailyOtCandidate).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.RequestedOt).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.ApprovedOt).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.ActualOt).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.PayableOt).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimeWeeklySummary>().Property(x => x.PendingOt).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimePolicy>().Property(x => x.WeeklyStandardHours).HasPrecision(9, 2);
            modelBuilder.Entity<OvertimePolicy>().Property(x => x.WorkingDayMultiplier).HasPrecision(6, 3);
            modelBuilder.Entity<OvertimePolicy>().Property(x => x.WeekOffMultiplier).HasPrecision(6, 3);
            modelBuilder.Entity<OvertimePolicy>().Property(x => x.HolidayMultiplier).HasPrecision(6, 3);

            // Comp Off candidates - EmployeeId for "my history"/employee-scoped
            // lookups, (TenantId, Status) for the HR pending-review list, and
            // a UNIQUE (EmployeeId, AttendanceId) index as a DB-level backstop
            // against CompOffDetectionService creating duplicate candidates
            // for the same Attendance row on re-runs (the job also checks
            // this explicitly before inserting - see
            // CompOffDetectionService.RunCycleAsync - this index is the
            // belt-and-braces safety net).
            modelBuilder.Entity<CompOffCandidate>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<CompOffCandidate>()
                .HasIndex(x => new { x.TenantId, x.Status });

            modelBuilder.Entity<CompOffCandidate>()
                .HasIndex(x => new { x.EmployeeId, x.AttendanceId })
                .IsUnique();

            // Probation Confirmations (Maker-Checker) - EmployeeId for
            // "does this employee already have a PendingChecker record
            // open" checks and history lookups, (TenantId, Status) for the
            // HR pending-review / status-filtered list.
            modelBuilder.Entity<ProbationConfirmation>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<ProbationConfirmation>()
                .HasIndex(x => new { x.TenantId, x.Status });

            // PipRecord - EmployeeId for "does this employee already have
            // an active PIP" lookups, (TenantId, FinalOutcome) for the HR
            // "active PIPs" tracking view / outcome-filtered list.
            modelBuilder.Entity<PipRecord>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<PipRecord>()
                .HasIndex(x => new { x.TenantId, x.FinalOutcome });

            // EmployeeTransfer - EmployeeId for "does this employee already
            // have a PendingChecker transfer open" checks and transfer-
            // history lookups, (TenantId, Status) for the HR pending-
            // review / status-filtered list.
            modelBuilder.Entity<EmployeeTransfer>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<EmployeeTransfer>()
                .HasIndex(x => new { x.TenantId, x.Status });

            // EmployeeFeedback - (TenantId, EmployeeId) for the primary
            // "all feedback about this employee" listing (self-service "my
            // feedback" view and HR/manager "feedback about employee X"
            // view both go through GetForEmployeeAsync).
            modelBuilder.Entity<EmployeeFeedback>()
                .HasIndex(x => new { x.TenantId, x.EmployeeId });

            // RejoiningHistory - EmployeeId for "all rejoin history for this
            // employee" lookups (an employee may rejoin more than once over
            // their lifetime), mirroring the other Phase 1-4 entities' index
            // on EmployeeId.
            modelBuilder.Entity<RejoiningHistory>()
                .HasIndex(x => x.EmployeeId);

            // =====================================================
            // 🧾 TAXATION (Income Tax / TDS - India)
            // =====================================================
            // TaxSlab - (FinancialYearId, Regime) for the ComputeAsync
            // slab walk.
            modelBuilder.Entity<TaxSlab>()
                .HasOne(x => x.FinancialYear)
                .WithMany()
                .HasForeignKey(x => x.FinancialYearId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TaxSlab>()
                .HasIndex(x => new { x.FinancialYearId, x.Regime });

            // TaxSetting - configurable rates/limits per (tenant, FinancialYear, Regime).
            modelBuilder.Entity<TaxSetting>()
                .HasOne(x => x.FinancialYear)
                .WithMany()
                .HasForeignKey(x => x.FinancialYearId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TaxSetting>().HasIndex(x => new { x.TenantId, x.FinancialYearId, x.Regime });
            foreach (var pr in new[] { "StandardDeduction", "RebateIncomeLimit", "RebateMaxAmount", "Section80CCap", "Section80CCD1BCap", "Section80DCap", "Section24BCap" })
                modelBuilder.Entity<TaxSetting>().Property(pr).HasPrecision(18, 2);
            modelBuilder.Entity<TaxSetting>().Property(x => x.CessRatePercent).HasPrecision(9, 4);
            modelBuilder.Entity<EmployeeTaxComputation>().Property(x => x.Surcharge).HasPrecision(18, 2);

            // TaxDeclaration - one declaration per (EmployeeId,
            // FinancialYearId) - enforced in TaxDeclarationService as an
            // upsert, backed here by a unique index as the belt-and-
            // braces safety net (same pattern as
            // CompOffCandidate.(EmployeeId, AttendanceId)).
            modelBuilder.Entity<TaxDeclaration>()
                .HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TaxDeclaration>()
                .HasOne(x => x.FinancialYear)
                .WithMany()
                .HasForeignKey(x => x.FinancialYearId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TaxDeclaration>()
                .HasIndex(x => new { x.EmployeeId, x.FinancialYearId })
                .IsUnique();

            modelBuilder.Entity<TaxDeclaration>()
                .HasIndex(x => new { x.TenantId, x.Status });

            // EmployeeTaxComputation - one computed row per (EmployeeId,
            // FinancialYearId), same uniqueness shape as TaxDeclaration
            // above.
            modelBuilder.Entity<EmployeeTaxComputation>()
                .HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EmployeeTaxComputation>()
                .HasOne(x => x.FinancialYear)
                .WithMany()
                .HasForeignKey(x => x.FinancialYearId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EmployeeTaxComputation>()
                .HasOne(x => x.TaxDeclaration)
                .WithMany()
                .HasForeignKey(x => x.TaxDeclarationId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EmployeeTaxComputation>()
                .HasIndex(x => new { x.EmployeeId, x.FinancialYearId })
                .IsUnique();

            modelBuilder.Entity<Payroll>()
                .HasIndex(x => new { x.EmployeeId, x.SalaryMonth });

            // =====================================================
            // 💰 PAYROLL AUDIT LOG (Salary Processing revision)
            // =====================================================
            modelBuilder.Entity<PayrollAuditLog>()
                .HasOne(x => x.Payroll)
                .WithMany()
                .HasForeignKey(x => x.PayrollId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PayrollAuditLog>()
                .HasIndex(x => x.PayrollId);

            // =====================================================
            // 💰 SALARY STRUCTURE
            // =====================================================
            modelBuilder.Entity<SalaryStructure>()
                .HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SalaryStructure>()
                .HasMany(x => x.SalaryDetails)
                .WithOne(x => x.EmployeeSalaryStructure)
                .HasForeignKey(x => x.SalaryStructureId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<SalaryDetail>()
                .HasOne(x => x.SalaryComponent)
                .WithMany()
                .HasForeignKey(x => x.SalaryComponentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SalaryStructure>()
                .HasIndex(x => new { x.EmployeeId, x.EffectiveFrom });

            // CTC calculator (snapshot + policy). No cascade: history is never deleted.
            modelBuilder.Entity<CtcSalaryStructure>()
                .HasOne(x => x.SalaryStructure).WithMany().HasForeignKey(x => x.SalaryStructureId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<CtcSalaryStructure>()
                .HasIndex(x => new { x.TenantId, x.EmployeeId });
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.BasicPercent).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.BasicFixedMonthly).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.HraPercent).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.HraFixedMonthly).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.TransportMonthly).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.MedicalMonthly).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.SpecialMonthly).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.PfBasicCeiling).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.EmployeePfRate).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.EmployerPfRate).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.EmployeePfMax).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.EmployerPfMax).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.EmployeeEsiRate).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.EmployerEsiRate).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.EsiGrossLimit).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.GratuityRate).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.OtherEmployerBenefitsMonthly).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.RoundingTolerance).HasPrecision(18, 4);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.AnnualCtc).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.MonthlyCtc).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.MonthlyGross).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.MonthlyEmployeeDeductions).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.MonthlyNet).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.MonthlyEmployerBenefits).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.ProfessionalTaxMonthly).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryStructure>().Property(x => x.TdsMonthly).HasPrecision(18, 2);
            modelBuilder.Entity<CtcProfessionalTaxRule>().Property(x => x.MonthlyAmount).HasPrecision(18, 2);
            foreach (var prop in typeof(CtcStatutoryConfig).GetProperties().Where(p => p.PropertyType == typeof(decimal)))
                modelBuilder.Entity<CtcStatutoryConfig>().Property(prop.Name).HasPrecision(18, prop.Name.EndsWith("Rate") ? 6 : 4);
            modelBuilder.Entity<CtcStatutoryConfig>().Property(x => x.ProfessionalTaxMonthly).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryPolicy>()
                .HasIndex(x => new { x.TenantId, x.PolicyStatus, x.EffectiveFrom });
            modelBuilder.Entity<CtcSalaryPolicyEvent>()
                .HasIndex(x => new { x.TenantId, x.PolicyId, x.CreatedOn });

            // Stipend Salary Management (separate from regular payroll)
            modelBuilder.Entity<StipendSalaryStructure>().Property(x => x.MonthlyAmount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryStructure>().Property(x => x.DailyRate).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryStructure>().Property(x => x.HourlyRate).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryStructure>().Property(x => x.MinAmount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryStructure>().Property(x => x.MaxAmount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryStructure>()
                .HasIndex(x => new { x.TenantId, x.StructureCode, x.Version }).IsUnique();
            modelBuilder.Entity<StipendSalaryStructure>()
                .HasIndex(x => new { x.TenantId, x.Status, x.EffectiveFrom });
            modelBuilder.Entity<StipendApprovalHistory>()
                .HasIndex(x => new { x.TenantId, x.EntityType, x.EntityId, x.ActionOn });

            // Stipend assignments: history is never cascaded away; employee / structure rows cannot be deleted under them.
            modelBuilder.Entity<StipendSalaryAssignment>().Property(x => x.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryAssignment>()
                .HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<StipendSalaryAssignment>()
                .HasOne(x => x.Structure).WithMany().HasForeignKey(x => x.StructureId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<StipendSalaryAssignment>()
                .HasIndex(x => new { x.TenantId, x.EmployeeId, x.EffectiveFrom });
            modelBuilder.Entity<StipendSalaryAssignment>()
                .HasIndex(x => new { x.TenantId, x.StructureId });
            modelBuilder.Entity<StipendSalaryRevision>().Property(x => x.OldAmount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryRevision>().Property(x => x.NewAmount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendSalaryRevision>()
                .HasIndex(x => new { x.TenantId, x.EmployeeId, x.EffectiveFrom });

            // Stipend processing: one live line per employee per month (guard also enforced in the service).
            modelBuilder.Entity<StipendProcessing>().Property(x => x.TotalGross).HasPrecision(18, 2);
            modelBuilder.Entity<StipendProcessing>().Property(x => x.TotalDeductions).HasPrecision(18, 2);
            modelBuilder.Entity<StipendProcessing>().Property(x => x.TotalNet).HasPrecision(18, 2);
            modelBuilder.Entity<StipendProcessing>().HasIndex(x => new { x.TenantId, x.PeriodYear, x.PeriodMonth });
            modelBuilder.Entity<StipendProcessing>().HasIndex(x => new { x.TenantId, x.RunNumber });
            foreach (var pn in new[] { "Rate", "PeriodDays", "PayableDays", "AbsentDays", "Hours", "GrossAmount", "TotalDeductions", "NetAmount" })
                modelBuilder.Entity<StipendProcessingDetail>().Property(pn).HasPrecision(18, 2);
            modelBuilder.Entity<StipendProcessingDetail>()
                .HasOne(x => x.Processing).WithMany(x => x.Details).HasForeignKey(x => x.ProcessingId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<StipendProcessingDetail>()
                .HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<StipendProcessingDetail>()
                .HasIndex(x => new { x.TenantId, x.EmployeeId, x.PeriodYear, x.PeriodMonth })
                .IsUnique().HasFilter("[Counted] = 1 AND [IsDeleted] = 0");
            modelBuilder.Entity<StipendProcessingDetail>().HasIndex(x => new { x.TenantId, x.AssignmentId });
            modelBuilder.Entity<StipendDeduction>().Property(x => x.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendDeduction>()
                .HasOne(x => x.Detail).WithMany(x => x.Deductions).HasForeignKey(x => x.DetailId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<StipendPaymentHistory>().Property(x => x.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendPaymentHistory>().HasIndex(x => new { x.TenantId, x.ProcessingId });
            modelBuilder.Entity<StipendPayslip>().Property(x => x.NetAmount).HasPrecision(18, 2);
            modelBuilder.Entity<StipendPayslip>().HasIndex(x => new { x.TenantId, x.DetailId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<StipendPayslip>().HasIndex(x => new { x.TenantId, x.EmployeeId, x.PeriodYear, x.PeriodMonth });

            modelBuilder.Entity<SoftDeleteAuditLog>()
                .HasIndex(x => new { x.TenantId, x.EntityType, x.EntityId });
            modelBuilder.Entity<CtcProfessionalTaxRule>()
                .HasIndex(x => new { x.TenantId, x.StateId, x.EffectiveFrom });

            // State-wise Professional Tax master (slab based, effective dated)
            modelBuilder.Entity<ProfessionalTaxSlab>().Property(x => x.MinimumSalary).HasPrecision(18, 2);
            modelBuilder.Entity<ProfessionalTaxSlab>().Property(x => x.MaximumSalary).HasPrecision(18, 2);
            modelBuilder.Entity<ProfessionalTaxSlab>().Property(x => x.TaxAmount).HasPrecision(18, 2);
            modelBuilder.Entity<ProfessionalTaxSlab>().Property(x => x.SpecialMonthAmount).HasPrecision(18, 2);
            modelBuilder.Entity<ProfessionalTaxSlab>()
                .HasOne(x => x.Rule).WithMany(r => r.Slabs).HasForeignKey(x => x.RuleId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ProfessionalTaxCalculationAudit>().Property(x => x.ApplicableSalary).HasPrecision(18, 2);
            modelBuilder.Entity<ProfessionalTaxCalculationAudit>().Property(x => x.CalculatedMonthlyPt).HasPrecision(18, 2);
            modelBuilder.Entity<ProfessionalTaxCalculationAudit>().Property(x => x.CalculatedAnnualPt).HasPrecision(18, 2);
            modelBuilder.Entity<CtcSalaryPolicy>().Property(x => x.FixedPtMonthly).HasPrecision(18, 2);

            // Traceability link only (see SalaryStructure.SourceTemplateId's
            // remarks) - SetNull so deleting a template never cascades into
            // deleting/blocking existing employee assignments or the
            // Payroll already generated from them.
            modelBuilder.Entity<SalaryStructure>()
                .HasOne(x => x.SourceTemplate)
                .WithMany()
                .HasForeignKey(x => x.SourceTemplateId)
                .OnDelete(DeleteBehavior.SetNull);

            // =====================================================
            // 💰 SALARY TEMPLATE (reusable master - see SalaryTemplate.cs)
            // =====================================================
            modelBuilder.Entity<SalaryTemplate>()
                .HasIndex(x => x.Name);

            // Multiple structures: Code is the only unique business key
            // (enforced per tenant in SalaryTemplateService and, where the
            // TenantId column allows an index key, by
            // UX_SalaryTemplates_Tenant_Code in 07-SalaryStructure-
            // MultiStructure.sql). Status/IsActive is deliberately NOT
            // unique - any number of structures may be Active together.
            modelBuilder.Entity<SalaryTemplate>()
                .HasIndex(x => x.Code).HasDatabaseName("IX_SalaryTemplates_Code");
            modelBuilder.Entity<SalaryTemplate>()
                .HasIndex(x => new { x.Status, x.SalaryType }).HasDatabaseName("IX_SalaryTemplates_Status_SalaryType");
            modelBuilder.Entity<SalaryTemplate>()
                .HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<SalaryTemplate>()
                .HasOne(x => x.CtcSalaryPolicy).WithMany().HasForeignKey(x => x.CtcSalaryPolicyId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<SalaryStructure>()
                .HasIndex(x => x.SourceTemplateId).HasDatabaseName("IX_SalaryStructures_SourceTemplateId");
            modelBuilder.Entity<SalaryTemplateVersion>()
                .HasIndex(x => new { x.SalaryTemplateId, x.Version }).HasDatabaseName("IX_SalaryTemplateVersions_Template_Version");
            modelBuilder.Entity<SalaryTemplateAuditLog>()
                .HasIndex(x => x.SalaryTemplateId).HasDatabaseName("IX_SalaryTemplateAuditLogs_Template");

            // ---- Employee statutory details (UAN / PF Member ID / ESIC IP) ----
            // TenantId is capped at 450 so it can be an index key (nvarchar(max) cannot). Uniqueness is on the keyed
            // HASH of each identifier (the stored value is non-deterministic ciphertext), live rows only.
            modelBuilder.Entity<EmployeeStatutoryDetail>(b =>
            {
                b.Property(x => x.TenantId).HasMaxLength(450);
                b.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
                b.HasIndex(x => x.EmployeeId).IsUnique().HasFilter("[IsDeleted] = 0").HasDatabaseName("UX_EmpStatutory_Employee");
                b.HasIndex(x => new { x.TenantId, x.UANHash }).IsUnique()
                    .HasFilter("[IsDeleted] = 0 AND [UANHash] IS NOT NULL").HasDatabaseName("UX_EmpStatutory_Tenant_UAN");
                b.HasIndex(x => new { x.TenantId, x.ESICIPHash }).IsUnique()
                    .HasFilter("[IsDeleted] = 0 AND [ESICIPHash] IS NOT NULL").HasDatabaseName("UX_EmpStatutory_Tenant_ESIC");
                b.HasIndex(x => new { x.TenantId, x.PFMemberIdHash }).IsUnique()
                    .HasFilter("[IsDeleted] = 0 AND [PFMemberIdHash] IS NOT NULL").HasDatabaseName("UX_EmpStatutory_Tenant_PFMember");
            });
            modelBuilder.Entity<EmployeePFMembership>(b =>
            {
                b.Property(x => x.TenantId).HasMaxLength(450);
                b.HasOne(x => x.StatutoryDetail).WithMany(x => x.PFMemberships).HasForeignKey(x => x.StatutoryDetailId)
                    .OnDelete(DeleteBehavior.Restrict);
                b.HasIndex(x => new { x.EmployeeId, x.EffectiveFrom }).HasDatabaseName("IX_EmpPFMembership_Employee_From");
                // One open membership per Member ID per tenant: two employees can never hold the same current PF Member ID.
                b.HasIndex(x => new { x.TenantId, x.PFMemberIdHash }).IsUnique()
                    .HasFilter("[IsDeleted] = 0 AND [EffectiveTo] IS NULL AND [PFMemberIdHash] IS NOT NULL")
                    .HasDatabaseName("UX_EmpPFMembership_Tenant_OpenMember");
            });
            modelBuilder.Entity<EmployeeStatutoryAuditLog>(b =>
            {
                b.Property(x => x.TenantId).HasMaxLength(450);
                b.HasIndex(x => x.EmployeeId).HasDatabaseName("IX_EmpStatutoryAudit_Employee");
            });

            // ---- Employee documents: search / expiry / bulk indexes. TenantId of the existing table is left alone (nvarchar(max)),
            // so the indexes are on the columns the list, summary and expiry queries actually filter by. ----
            modelBuilder.Entity<EmployeeDocument>(b =>
            {
                b.HasIndex(x => new { x.EmployeeId, x.DocumentType }).HasDatabaseName("IX_EmployeeDocuments_Employee_Type");
                b.HasIndex(x => x.ExpiryDate).HasDatabaseName("IX_EmployeeDocuments_ExpiryDate");
                b.HasIndex(x => new { x.DocumentStatus, x.VerificationStatus }).HasDatabaseName("IX_EmployeeDocuments_Status");
            });
            modelBuilder.Entity<EmployeeDocumentAuditLog>(b =>
            {
                b.Property(x => x.TenantId).HasMaxLength(450);
                b.HasIndex(x => x.DocumentId).HasDatabaseName("IX_EmpDocAudit_Document");
                b.HasIndex(x => x.EmployeeId).HasDatabaseName("IX_EmpDocAudit_Employee");
            });

            modelBuilder.Entity<EmployeeProfileExtra>(b =>
            {
                b.Property(x => x.TenantId).HasMaxLength(450);
                b.HasIndex(x => x.EmployeeId).IsUnique().HasFilter("[IsDeleted] = 0").HasDatabaseName("UX_EmployeeProfileExtras_Employee");
            });
            modelBuilder.Entity<EmployeeProfileAuditLog>(b =>
            {
                b.Property(x => x.TenantId).HasMaxLength(450);
                b.HasIndex(x => x.EmployeeId).HasDatabaseName("IX_EmpProfileAudit_Employee");
            });

            modelBuilder.Entity<SalaryTemplate>()
                .HasMany(x => x.Details)
                .WithOne(x => x.SalaryTemplate)
                .HasForeignKey(x => x.SalaryTemplateId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<SalaryTemplateDetail>()
                .HasOne(x => x.SalaryComponent)
                .WithMany()
                .HasForeignKey(x => x.SalaryComponentId)
                .OnDelete(DeleteBehavior.Restrict);

            // =====================================================
            // ✅ TASKS
            // =====================================================
            modelBuilder.Entity<EmployeeTask>()
                .HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EmployeeTask>()
                .HasIndex(x => new { x.EmployeeId, x.Status });

            // =====================================================
            // 🧑‍💼 ONBOARDING
            // =====================================================
            modelBuilder.Entity<OnboardingCase>()
                .HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OnboardingCase>()
                .HasOne(x => x.Candidate)
                .WithMany()
                .HasForeignKey(x => x.CandidateId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OnboardingCase>()
                .HasIndex(x => x.EmployeeId);

            modelBuilder.Entity<OnboardingCase>()
                .HasIndex(x => x.TenantId);

            modelBuilder.Entity<OnboardingChecklistItem>()
                .HasOne(x => x.OnboardingCase)
                .WithMany(x => x.ChecklistItems)
                .HasForeignKey(x => x.OnboardingCaseId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<OnboardingChecklistItem>()
                .HasIndex(x => new { x.OnboardingCaseId, x.StageType });

            modelBuilder.Entity<OnboardingChecklistTemplateItem>()
                .HasIndex(x => new { x.TenantId, x.StageType });

            // =====================================================
            // 🔗 USER / ROLE / PERMISSION
            // =====================================================
            modelBuilder.Entity<UserRole>()
                .HasOne(x => x.User)
                .WithMany(x => x.UserRoles)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserRole>()
                .HasOne(x => x.Role)
                .WithMany(x => x.UserRoles)
                .HasForeignKey(x => x.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<RolePermission>()
                .HasOne(x => x.Role)
                .WithMany(x => x.RolePermissions)
                .HasForeignKey(x => x.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<RolePermission>()
                .HasOne(x => x.Permission)
                .WithMany(x => x.RolePermissions)
                .HasForeignKey(x => x.PermissionId)
                .OnDelete(DeleteBehavior.Restrict);

            // RBAC integrity + lookup indexes. Mirrors "RBAC_Integrity.sql"
            // at the repo root (which dedupes existing rows first and only
            // then creates these, so a database with legacy duplicates
            // doesn't fail). Filtered on IsDeleted so a soft-deleted row
            // never blocks re-creating the same mapping.
            modelBuilder.Entity<UserRole>()
                .HasIndex(x => new { x.UserId, x.RoleId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("UX_UserRoles_User_Role");

            modelBuilder.Entity<RolePermission>()
                .HasIndex(x => new { x.RoleId, x.PermissionId })
                .IncludeProperties(x => x.IsAllowed)
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("UX_RolePermissions_Role_Permission");

            modelBuilder.Entity<Permission>()
                .HasIndex(x => new { x.FeatureId, x.Action })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("UX_Permissions_Feature_Action");

            modelBuilder.Entity<RbacAuditLog>()
                .HasIndex(x => x.CreatedOn)
                .HasDatabaseName("IX_RbacAuditLogs_CreatedOn");

            // =====================================================
            // 🏢 TENANT / COMPANY / BRANCH (CRITICAL 🔥)
            // =====================================================
            modelBuilder.Entity<Company>()
                .HasOne(x => x.Tenant)
                .WithMany(t => t.Companies)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Branch>()
                .HasOne(x => x.Company)
                .WithMany(c => c.Branches)
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Branch>()
                .HasOne(x => x.Tenant)
                .WithMany()
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<User>()
                .HasOne(x => x.Tenant)
                .WithMany()
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Employee>()
                .HasOne(x => x.Tenant)
                .WithMany()
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Tenant>()
            .HasOne(t => t.Country)
            .WithMany()
            .HasForeignKey(t => t.CountryId)
            .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Tenant>()
                .HasOne(t => t.State)
                .WithMany()
                .HasForeignKey(t => t.StateId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Tenant>()
                .HasOne(t => t.City)
                .WithMany()
                .HasForeignKey(t => t.CityId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Company>()
            .HasOne(c => c.Country)
            .WithMany()
            .HasForeignKey(c => c.CountryId)
            .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Company>()
                .HasOne(c => c.State)
                .WithMany()
                .HasForeignKey(c => c.StateId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Company>()
                .HasOne(c => c.City)
                .WithMany()
                .HasForeignKey(c => c.CityId)
                .OnDelete(DeleteBehavior.Restrict);

            // =====================================================
            // 👤 SELF REFERENCES
            // =====================================================
            modelBuilder.Entity<Department>()
                .HasOne(d => d.ParentDepartment)
                .WithMany(d => d.ChildDepartments)
                .HasForeignKey(d => d.ParentDepartmentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Designation>()
                .HasOne(d => d.ParentDesignation)
                .WithMany(d => d.ChildDesignations)
                .HasForeignKey(d => d.ParentDesignationId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Employee>()
                .HasOne(e => e.ReportingManager)
                .WithMany()
                .HasForeignKey(e => e.ReportingManagerId)
                .OnDelete(DeleteBehavior.Restrict);

            // =====================================================
            // 🔁 APPROVAL DELEGATION (two distinct FKs to Employee - must be
            // configured explicitly or EF can't disambiguate them)
            // =====================================================
            modelBuilder.Entity<ApprovalDelegation>()
                .HasOne(x => x.DelegatorEmployee)
                .WithMany()
                .HasForeignKey(x => x.DelegatorEmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ApprovalDelegation>()
                .HasOne(x => x.DelegateEmployee)
                .WithMany()
                .HasForeignKey(x => x.DelegateEmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ApprovalDelegation>()
                .HasIndex(x => new { x.DelegatorEmployeeId, x.StartDate, x.EndDate });

            // =====================================================
            // 🌍 LOCATION (NO CASCADE)
            // =====================================================
            modelBuilder.Entity<State>()
                .HasOne(s => s.Country)
                .WithMany(c => c.States)
                .HasForeignKey(s => s.CountryId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<City>()
                .HasOne(c => c.State)
                .WithMany(s => s.Cities)
                .HasForeignKey(c => c.StateId)
                .OnDelete(DeleteBehavior.Restrict);

            // =====================================================
            // 📢 ANNOUNCEMENT
            // =====================================================
            modelBuilder.Entity<Announcement>(entity =>
            {
                entity.Property(x => x.Title)
                    .IsRequired()
                    .HasMaxLength(200);

                entity.Property(x => x.Message)
                    .HasMaxLength(1000);

                entity.HasIndex(x => new { x.PublishDate, x.ExpiryDate });
            });

            // =====================================================
            // 🎉 EVENT
            // =====================================================
            modelBuilder.Entity<Event>(entity =>
            {
                entity.Property(x => x.Title)
                    .IsRequired()
                    .HasMaxLength(200);

                entity.Property(x => x.Location)
                    .HasMaxLength(200);

                entity.HasIndex(x => new { x.StartDate, x.EndDate });
            });

            modelBuilder.Entity<EventParticipant>(entity =>
            {
                entity.HasOne(x => x.Event)
                    .WithMany(x => x.Participants)
                    .HasForeignKey(x => x.EventId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.Employee)
                    .WithMany()
                    .HasForeignKey(x => x.EmployeeId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(x => new { x.EventId, x.EmployeeId })
                    .IsUnique();
            });

            // =====================================================
            // 💰 LOAN & ADVANCE
            // =====================================================
            // Filtered unique indexes match Phase 4 SQL script's
            // UX_LoanTypes_Tenant_Code / UX_AdvanceTypes_Tenant_Code -
            // scoped by IsDeleted so a soft-deleted Code can be reused.
            modelBuilder.Entity<LoanType>(entity =>
            {
                entity.HasIndex(e => new { e.TenantId, e.Code })
                    .IsUnique()
                    .HasFilter("[IsDeleted] = 0")
                    .HasDatabaseName("UX_LoanTypes_Tenant_Code");
            });

            modelBuilder.Entity<AdvanceType>(entity =>
            {
                entity.HasIndex(e => new { e.TenantId, e.Code })
                    .IsUnique()
                    .HasFilter("[IsDeleted] = 0")
                    .HasDatabaseName("UX_AdvanceTypes_Tenant_Code");
            });

            modelBuilder.Entity<LoanPolicyApprovalLevel>(entity =>
            {
                entity.HasIndex(e => new { e.LoanPolicyId, e.LevelNumber })
                    .IsUnique()
                    .HasDatabaseName("UX_LoanPolicyApprovalLevels");
            });

            modelBuilder.Entity<EmployeeLoan>(entity =>
            {
                entity.HasIndex(e => new { e.EmployeeId, e.Status })
                    .HasDatabaseName("IX_EmployeeLoans_Employee_Status");
            });

            modelBuilder.Entity<LoanEmiSchedule>(entity =>
            {
                entity.HasIndex(e => new { e.EmployeeLoanId, e.InstallmentNumber })
                    .IsUnique()
                    .HasDatabaseName("UX_LoanEmiSchedules");

                entity.HasIndex(e => new { e.Status, e.DueDate })
                    .HasDatabaseName("IX_LoanEmiSchedules_DueTracking");
            });

            modelBuilder.Entity<EmployeeAdvance>(entity =>
            {
                entity.HasIndex(e => new { e.EmployeeId, e.Status })
                    .HasDatabaseName("IX_EmployeeAdvances_Employee_Status");
            });

            modelBuilder.Entity<AdvanceInstallment>(entity =>
            {
                entity.HasIndex(e => new { e.EmployeeAdvanceId, e.InstallmentNumber })
                    .IsUnique()
                    .HasDatabaseName("UX_AdvanceInstallments");

                entity.HasIndex(e => new { e.Status, e.DueDate })
                    .HasDatabaseName("IX_AdvanceInstallments_DueTracking");
            });

            modelBuilder.Entity<LoanAdvanceAttachment>(entity =>
            {
                entity.HasIndex(e => new { e.EntityType, e.EntityId })
                    .HasDatabaseName("IX_LoanAdvanceAttachments_Entity");
            });

            modelBuilder.Entity<LoanAdvanceAuditLog>(entity =>
            {
                entity.HasIndex(e => new { e.EntityType, e.EntityId, e.PerformedOn })
                    .HasDatabaseName("IX_LoanAdvanceAuditLogs_Entity");

                entity.Property(e => e.OldValuesJson).HasColumnType("nvarchar(max)");
                entity.Property(e => e.NewValuesJson).HasColumnType("nvarchar(max)");
            });

            // =====================================================
            // PHASE 18 - PERFORMANCE: additional indexes discovered once
            // real query patterns existed (Phase 14 reports, Phase 15
            // reminders, Phase 16 audit) - the original Phase 3/4 indexes
            // above covered per-employee lookups (EmployeeId+Status) but not
            // the tenant-wide aggregate scans GetDashboardAsync/
            // GetOutstandingBalanceReportAsync run, nor the payment-history
            // date-range filter, nor the reminder sweep's per-day dedup
            // check against Notifications.
            // =====================================================
            modelBuilder.Entity<EmployeeLoan>(entity =>
            {
                // Dashboard/report aggregates filter by TenantId first, then
                // Status - EmployeeId+Status (above) doesn't help those scans.
                entity.HasIndex(e => new { e.TenantId, e.Status })
                    .HasDatabaseName("IX_EmployeeLoans_Tenant_Status");

                // Was specified in the original Phase 4 SQL design script
                // (docs/LoanAdvanceModule/04-SQL-Scripts.sql) but never made
                // it into this Fluent config - added here on Phase 18 review.
                entity.HasIndex(e => new { e.TenantId, e.CompanyId, e.BranchId })
                    .HasDatabaseName("IX_EmployeeLoans_Tenant_Company_Branch");
            });

            modelBuilder.Entity<EmployeeAdvance>(entity =>
            {
                entity.HasIndex(e => new { e.TenantId, e.Status })
                    .HasDatabaseName("IX_EmployeeAdvances_Tenant_Status");

                entity.HasIndex(e => new { e.TenantId, e.CompanyId, e.BranchId })
                    .HasDatabaseName("IX_EmployeeAdvances_Tenant_Company_Branch");
            });

            modelBuilder.Entity<LoanPaymentHistory>(entity =>
            {
                // Per-loan statement view (EmployeeLoanId, PaymentDate) was
                // in the original Phase 4 script but missing here; the
                // standalone PaymentDate index is new for Phase 14's
                // tenant-wide GetPaymentHistoryReportAsync date-range scan,
                // which never filters by EmployeeLoanId so the composite
                // above wouldn't help it.
                entity.HasIndex(e => new { e.EmployeeLoanId, e.PaymentDate })
                    .HasDatabaseName("IX_LoanPaymentHistories_Loan_Date");

                entity.HasIndex(e => e.PaymentDate)
                    .HasDatabaseName("IX_LoanPaymentHistories_PaymentDate");
            });

            modelBuilder.Entity<AdvancePaymentHistory>(entity =>
            {
                entity.HasIndex(e => new { e.EmployeeAdvanceId, e.PaymentDate })
                    .HasDatabaseName("IX_AdvancePaymentHistories_Advance_Date");

                entity.HasIndex(e => e.PaymentDate)
                    .HasDatabaseName("IX_AdvancePaymentHistories_PaymentDate");
            });

            modelBuilder.Entity<LoanApprovalHistory>(entity =>
            {
                // Composite FK+LevelNumber index from the Phase 4 script -
                // EF only auto-indexes the bare FK column, not this composite.
                entity.HasIndex(e => new { e.EmployeeLoanId, e.LevelNumber })
                    .HasDatabaseName("IX_LoanApprovalHistories_Loan");
            });

            modelBuilder.Entity<AdvanceApprovalHistory>(entity =>
            {
                entity.HasIndex(e => new { e.EmployeeAdvanceId, e.LevelNumber })
                    .HasDatabaseName("IX_AdvanceApprovalHistories_Advance");
            });

            modelBuilder.Entity<Notification>(entity =>
            {
                // LoanAdvanceReminderService.AlreadyNotifiedTodayAsync
                // (Phase 15) filters "ReferenceId IN (...) AND CreatedOn >=
                // todayStart" on every sweep - without this, that becomes a
                // full table scan of a table that grows every single day.
                entity.HasIndex(e => new { e.ReferenceId, e.CreatedOn })
                    .HasDatabaseName("IX_Notifications_Reference_CreatedOn");
            });

            // =====================================================
            // 🖐️ BIOMETRIC DEVICE + AGENT INTEGRATION
            // =====================================================
            modelBuilder.Entity<BiometricAgent>(entity =>
            {
                // AgentCode is only guaranteed unique within a tenant (two
                // different clients could both pick "AGENT-01").
                entity.HasIndex(e => new { e.TenantId, e.AgentCode })
                    .IsUnique()
                    .HasFilter("[IsDeleted] = 0")   // soft-deleted rows keep their code; a new row may reuse it
                    .HasDatabaseName("IX_BiometricAgents_Tenant_AgentCode");

                // Purely informational (which branch this agent's machine
                // sits at) - optional, no cascade behavior beyond the
                // global DeleteBehavior.Restrict fix below.
                entity.HasOne(e => e.Branch)
                    .WithMany()
                    .HasForeignKey(e => e.BranchId)
                    .IsRequired(false);
            });

            modelBuilder.Entity<BiometricDevice>(entity =>
            {
                entity.HasIndex(e => new { e.TenantId, e.DeviceCode })
                    .IsUnique()
                    .HasFilter("[IsDeleted] = 0")   // soft-deleted rows keep their code; a new row may reuse it
                    .HasDatabaseName("IX_BiometricDevices_Tenant_DeviceCode");

                // A device is optionally assigned to one agent; deleting an
                // agent must not silently delete its devices (see the global
                // DeleteBehavior.Restrict fix below) - the admin has to
                // reassign/unassign devices first.
                entity.HasOne(d => d.Agent)
                    .WithMany(a => a.Devices)
                    .HasForeignKey(d => d.AgentId)
                    .IsRequired(false);
            });

            modelBuilder.Entity<BiometricDeviceTestRequest>(entity =>
            {
                // The agent polls "give me MY pending test requests" every
                // cycle - this is the hot query, so index exactly what it
                // filters on (AgentId + Status = Pending).
                entity.HasIndex(e => new { e.AgentId, e.Status })
                    .HasDatabaseName("IX_BiometricDeviceTestRequests_Agent_Status");

                // The UI polls "is MY request done yet" by Id (PK, already
                // indexed) but also lists recent attempts per device for
                // troubleshooting.
                entity.HasIndex(e => new { e.DeviceId, e.RequestedOn })
                    .HasDatabaseName("IX_BiometricDeviceTestRequests_Device_RequestedOn");

                entity.HasOne(e => e.Device)
                    .WithMany()
                    .HasForeignKey(e => e.DeviceId)
                    .IsRequired(true);
            });

            modelBuilder.Entity<BiometricAttendanceLog>(entity =>
            {
                // Primary idempotency guard: the same device can never report
                // the same employee punching at the same instant twice. This
                // is the DB-level backstop behind the application-level
                // duplicate check in BiometricSyncService.IngestPunchesAsync
                // (belt-and-braces - a unique index survives races between
                // concurrent ingest calls that the app-level check alone does not).
                entity.HasIndex(e => new { e.TenantId, e.DeviceId, e.EmployeeCode, e.PunchTime })
                    .IsUnique()
                    .HasDatabaseName("IX_BiometricAttendanceLogs_Tenant_Device_Employee_PunchTime");

                // Stronger idempotency guard when the device supplies its own
                // transaction id - filtered so it only applies to rows that
                // actually have one (older/other drivers may leave it null).
                entity.HasIndex(e => new { e.DeviceId, e.DeviceTransactionId })
                    .IsUnique()
                    .HasFilter("[DeviceTransactionId] IS NOT NULL")
                    .HasDatabaseName("IX_BiometricAttendanceLogs_Device_TransactionId");

                // AttendanceProcessorService's main query is
                // "Where(x => !x.IsProcessed).OrderBy(x => x.PunchTime)"
                // across the whole table - PunchTime is included here (not
                // just TenantId+IsProcessed) so that ORDER BY is satisfied
                // by the index itself instead of a separate sort once the
                // table grows past a trivial size. Applied to the live
                // database via "add attendance processing performance
                // indexes.sql" (same DROP+CREATE-if-different-definition
                // pattern as this project's other standalone index scripts)
                // rather than a new EF migration, since the schema was just
                // consolidated into a single InitialMigration.
                entity.HasIndex(e => new { e.TenantId, e.IsProcessed, e.PunchTime })
                    .HasDatabaseName("IX_BiometricAttendanceLogs_Tenant_IsProcessed");
            });

            modelBuilder.Entity<EmployeeBiometricMapping>(entity =>
            {
                // AttendanceProcessorService and EsslAttendanceSyncService
                // both preload "every active mapping" once per run
                // (WHERE IsActive = 1) rather than querying per punch - this
                // index makes that preload itself, and any future
                // by-BiometricEmployeeCode lookup, index-seek instead of a
                // full scan. See "add attendance processing performance
                // indexes.sql".
                entity.HasIndex(e => new { e.BiometricEmployeeCode, e.IsActive })
                    .HasDatabaseName("IX_EmployeeBiometricMappings_Code_IsActive");
            });

            modelBuilder.Entity<BiometricSyncLog>(entity =>
            {
                entity.HasIndex(e => new { e.DeviceId, e.StartTime })
                    .HasDatabaseName("IX_BiometricSyncLogs_Device_StartTime");

                entity.HasOne(e => e.Device)
                    .WithMany()
                    .HasForeignKey(e => e.DeviceId)
                    .IsRequired(false);

                // Query pattern for the eSSL Sync Logs admin screen: latest
                // "EsslDbPull" runs first.
                entity.HasIndex(e => new { e.TenantId, e.SyncType, e.StartTime })
                    .HasDatabaseName("IX_BiometricSyncLogs_Tenant_SyncType_StartTime");
            });

            modelBuilder.Entity<EsslAttendanceSyncState>(entity =>
            {
                // One cursor/lock row per tenant - upserted, never duplicated.
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasDatabaseName("IX_EsslAttendanceSyncStates_Tenant");
            });

            modelBuilder.Entity<EsslIntegrationSetting>(entity =>
            {
                // One configuration row per tenant - upserted, never duplicated.
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasDatabaseName("IX_EsslIntegrationSettings_Tenant");
            });

            // ---------------- DATABASE MANAGEMENT MODULE (Phase A) ----------------
            modelBuilder.Entity<DatabaseManagementSettings>(entity =>
            {
                // One settings row per tenant - upserted, never duplicated
                // (same convention as EsslIntegrationSetting above).
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasDatabaseName("IX_DatabaseManagementSettings_Tenant");
            });

            modelBuilder.Entity<DatabaseOperationHistory>(entity =>
            {
                entity.HasIndex(e => new { e.TenantId, e.StartedAt })
                    .HasDatabaseName("IX_DatabaseOperationHistories_Tenant_StartedAt");

                entity.HasIndex(e => new { e.TenantId, e.Status })
                    .HasDatabaseName("IX_DatabaseOperationHistories_Tenant_Status");
            });

            modelBuilder.Entity<DatabaseBackupHistory>(entity =>
            {
                entity.HasIndex(e => new { e.TenantId, e.Status, e.CompletedAt })
                    .HasDatabaseName("IX_DatabaseBackupHistories_Tenant_Status_CompletedAt");
            });


            // =====================================================
            // TRAINING & DEVELOPMENT (Phase 1)
            // Codes are unique per tenant among non-deleted rows; money / percentages have explicit precision.
            // =====================================================
            modelBuilder.Entity<TrainingCategory>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingType>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingSkill>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingLocation>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingTrainer>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingTrainer>().HasIndex(x => x.EmployeeId);
            modelBuilder.Entity<TrainingTrainer>().Property(x => x.ExperienceYears).HasPrecision(5, 2);
            modelBuilder.Entity<TrainingTrainer>().Property(x => x.HourlyRate).HasPrecision(18, 2);
            modelBuilder.Entity<TrainingAuditLog>().HasIndex(x => new { x.TenantId, x.EntityType, x.EntityId, x.ActionOn });

            modelBuilder.Entity<Trainee>().HasIndex(x => new { x.TenantId, x.TraineeCode }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TraineeUserMapping>().HasIndex(x => x.UserId).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TraineeUserMapping>().HasIndex(x => new { x.TenantId, x.TraineeId });
            modelBuilder.Entity<TraineeEnrollmentRequest>().HasIndex(x => new { x.TenantId, x.TraineeId, x.TrainingBatchId });
            modelBuilder.Entity<TraineeEnrollmentRequest>().HasIndex(x => new { x.TenantId, x.Status });
            modelBuilder.Entity<TraineeAttendanceCorrection>().HasIndex(x => new { x.TenantId, x.TraineeId, x.TrainingSessionId });
            modelBuilder.Entity<TraineeAttendanceCorrection>().HasIndex(x => new { x.TenantId, x.Status });
            modelBuilder.Entity<TrainingAssignment>().HasIndex(x => new { x.TenantId, x.TrainingBatchId, x.Status });
            modelBuilder.Entity<TrainingAssignmentSubmission>().HasIndex(x => new { x.TenantId, x.TrainingAssignmentId, x.TraineeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingAssignmentSubmission>().Property(x => x.Marks).HasPrecision(18, 2);
            modelBuilder.Entity<TrainingAssignment>().Property(x => x.MaxMarks).HasPrecision(18, 2);
            modelBuilder.Entity<OnlineExamConfig>().HasIndex(x => new { x.TenantId, x.TrainingAssessmentId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<OnlineExamQuestion>().HasIndex(x => new { x.TenantId, x.TrainingAssessmentId, x.SortOrder });
            modelBuilder.Entity<OnlineExamQuestion>().Property(x => x.Marks).HasPrecision(18, 2);
            modelBuilder.Entity<OnlineExamAttempt>().HasIndex(x => new { x.TenantId, x.TrainingAssessmentId, x.TraineeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<OnlineExamAttempt>().Property(x => x.Score).HasPrecision(18, 2);
            modelBuilder.Entity<TraineeNotification>().HasIndex(x => new { x.TenantId, x.TraineeId, x.SourceKey }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TraineeNotification>().HasIndex(x => new { x.TenantId, x.TraineeId, x.IsRead });
            modelBuilder.Entity<OnlineExamAnswer>().HasIndex(x => new { x.OnlineExamAttemptId, x.OnlineExamQuestionId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<Trainee>().HasIndex(x => new { x.TenantId, x.Status });
            modelBuilder.Entity<Trainee>().HasIndex(x => new { x.TenantId, x.BranchId, x.Status });
            modelBuilder.Entity<Trainee>().HasIndex(x => x.TrainingCategoryId);
            modelBuilder.Entity<Trainee>().HasIndex(x => x.AssignedTrainerId);
            modelBuilder.Entity<TraineeEducation>().Property(x => x.Percentage).HasPrecision(5, 2);
            modelBuilder.Entity<TraineeEducation>().HasIndex(x => x.TraineeId);
            modelBuilder.Entity<TraineeDocument>().HasIndex(x => x.TraineeId);
            modelBuilder.Entity<TraineeStatusHistory>().HasIndex(x => new { x.TraineeId, x.ChangedOn });


            // ---- Training Phase 2: planning
            modelBuilder.Entity<TrainingProgram>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingProgram>().HasIndex(x => x.TrainingCategoryId);
            modelBuilder.Entity<TrainingProgram>().Property(x => x.TotalHours).HasPrecision(9, 2);
            modelBuilder.Entity<TrainingProgram>().Property(x => x.PassPercentage).HasPrecision(5, 2);
            modelBuilder.Entity<TrainingProgram>().Property(x => x.MinAttendancePercentage).HasPrecision(5, 2);
            modelBuilder.Entity<TrainingProgramSkill>().HasIndex(x => new { x.TrainingProgramId, x.TrainingSkillId });
            modelBuilder.Entity<TrainingBatch>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingBatch>().HasIndex(x => new { x.TenantId, x.BranchId, x.Status });
            modelBuilder.Entity<TrainingBatch>().HasIndex(x => x.TrainingProgramId);
            modelBuilder.Entity<TrainingBatchTrainee>().HasIndex(x => new { x.TrainingBatchId, x.TraineeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingBatchTrainee>().HasIndex(x => x.TraineeId);
            modelBuilder.Entity<TrainingSession>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingSession>().HasIndex(x => new { x.TenantId, x.SessionDate });
            modelBuilder.Entity<TrainingSession>().HasIndex(x => new { x.TrainerId, x.SessionDate });
            modelBuilder.Entity<TrainingSession>().HasIndex(x => new { x.TrainingLocationId, x.SessionDate });

            // ---- Training Phase 3: operations
            modelBuilder.Entity<TrainingAttendance>().HasIndex(x => new { x.TrainingSessionId, x.TraineeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingAttendance>().HasIndex(x => x.TraineeId);
            modelBuilder.Entity<TrainingMaterial>().HasIndex(x => new { x.TenantId, x.TrainingProgramId });
            modelBuilder.Entity<TrainingMaterial>().HasIndex(x => x.TrainingBatchId);
            modelBuilder.Entity<TrainingAssessment>().HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingAssessment>().HasIndex(x => new { x.TrainingBatchId, x.AssessmentDate });
            modelBuilder.Entity<TrainingAssessment>().Property(x => x.MaxMarks).HasPrecision(9, 2);
            modelBuilder.Entity<TrainingAssessment>().Property(x => x.PassMarks).HasPrecision(9, 2);
            modelBuilder.Entity<TrainingAssessmentResult>().HasIndex(x => new { x.TrainingAssessmentId, x.TraineeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingAssessmentResult>().HasIndex(x => x.TraineeId);
            modelBuilder.Entity<TrainingAssessmentResult>().Property(x => x.MarksObtained).HasPrecision(9, 2);
            modelBuilder.Entity<TrainingFeedback>().HasIndex(x => new { x.TrainingBatchId, x.TraineeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingFeedback>().HasIndex(x => x.TraineeId);

            // ---- Training Phase 4: trainee stipend
            modelBuilder.Entity<TraineeStipendAssignment>().HasIndex(x => new { x.TenantId, x.TraineeId, x.EffectiveFrom });
            modelBuilder.Entity<TraineeStipendAssignment>().Property(x => x.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<TraineeStipendRun>().HasIndex(x => new { x.TenantId, x.RunNumber }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TraineeStipendRun>().HasIndex(x => new { x.TenantId, x.PeriodYear, x.PeriodMonth });
            foreach (var p in new[] { "TotalGross", "TotalDeductions", "TotalNet" }) modelBuilder.Entity<TraineeStipendRun>().Property(p).HasPrecision(18, 2);

            // Training Phase 5 - completion / certificates / conversion
            modelBuilder.Entity<TrainingCompletion>().HasIndex(x => new { x.TenantId, x.TrainingBatchId, x.TraineeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingCompletion>().Property(x => x.AttendancePercentage).HasPrecision(5, 2);
            modelBuilder.Entity<TrainingCompletion>().HasOne(x => x.Trainee).WithMany().HasForeignKey(x => x.TraineeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingCompletion>().HasOne(x => x.TrainingBatch).WithMany().HasForeignKey(x => x.TrainingBatchId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingCertificate>().HasIndex(x => new { x.TenantId, x.CertificateNumber }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingCertificate>().HasIndex(x => x.VerificationCode).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<TrainingCertificate>().HasOne(x => x.Trainee).WithMany().HasForeignKey(x => x.TraineeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingCertificate>().HasOne(x => x.TrainingCompletion).WithMany().HasForeignKey(x => x.TrainingCompletionId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<EmployeeProfileChangeRequest>().HasIndex(x => new { x.TenantId, x.RequestNo }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<EmployeeProfileChangeRequest>().HasIndex(x => new { x.EmployeeId, x.Status });
            modelBuilder.Entity<EmployeeProfileChangeRequest>().HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<EmployeeProfileChangeItem>().HasOne(x => x.Request).WithMany(x => x.Items).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);

            // ---- ESS performance: goals/KRA, appraisal, skills, 360, training nominations ----
            modelBuilder.Entity<PerfGoal>().HasIndex(x => new { x.EmployeeId, x.Status });
            modelBuilder.Entity<PerfGoal>().HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PerfGoal>().Property(x => x.Weightage).HasPrecision(5, 2);
            modelBuilder.Entity<PerfGoalUpdate>().HasOne(x => x.Goal).WithMany(x => x.Updates).HasForeignKey(x => x.GoalId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<AppraisalCycle>().HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<PerfAppraisal>().HasIndex(x => new { x.CycleId, x.EmployeeId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<PerfAppraisal>().HasIndex(x => new { x.ManagerEmployeeId, x.Status });
            modelBuilder.Entity<PerfAppraisal>().HasOne(x => x.Cycle).WithMany().HasForeignKey(x => x.CycleId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PerfAppraisal>().HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PerfSkill>().HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<PerfEmployeeSkill>().HasIndex(x => new { x.EmployeeId, x.SkillId }).IsUnique().HasFilter("[IsDeleted] = 0");
            modelBuilder.Entity<PerfEmployeeSkill>().HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PerfEmployeeSkill>().HasOne(x => x.Skill).WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PerfFeedback360>().HasIndex(x => new { x.ReviewerEmployeeId, x.IsSubmitted });
            modelBuilder.Entity<PerfFeedback360>().HasIndex(x => new { x.SubjectEmployeeId, x.IsSubmitted });
            modelBuilder.Entity<PerfFeedback360>().HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectEmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PerfFeedback360>().HasOne(x => x.Reviewer).WithMany().HasForeignKey(x => x.ReviewerEmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingNomination>().HasIndex(x => new { x.TrainingBatchId, x.EmployeeId, x.Status });
            modelBuilder.Entity<TrainingNomination>().HasOne(x => x.TrainingBatch).WithMany().HasForeignKey(x => x.TrainingBatchId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingNomination>().HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingConversion>().HasIndex(x => x.TraineeId);
            modelBuilder.Entity<TrainingConversion>().HasIndex(x => x.EmployeeId).IsUnique().HasFilter("[IsDeleted] = 0 AND [EmployeeId] IS NOT NULL AND [Status] = 'Converted'");
            modelBuilder.Entity<TrainingConversion>().HasOne(x => x.Trainee).WithMany().HasForeignKey(x => x.TraineeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingConversion>().HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingConversion>().HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingConversion>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TrainingConversion>().HasOne(x => x.Designation).WithMany().HasForeignKey(x => x.DesignationId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TraineeStipendRunLine>().HasIndex(x => new { x.TenantId, x.TraineeId, x.PeriodYear, x.PeriodMonth }).IsUnique().HasFilter("[IsDeleted] = 0 AND [Counted] = 1");
            modelBuilder.Entity<TraineeStipendRunLine>().HasIndex(x => x.RunId);
            modelBuilder.Entity<TraineeStipendRunLine>().HasIndex(x => x.AssignmentId);
            foreach (var p in new[] { "Rate", "GrossAmount", "DeductionAmount", "NetAmount" }) modelBuilder.Entity<TraineeStipendRunLine>().Property(p).HasPrecision(18, 2);
            foreach (var p in new[] { "PeriodDays", "PayableDays", "AbsentDays", "Hours" }) modelBuilder.Entity<TraineeStipendRunLine>().Property(p).HasPrecision(9, 2);

            // =====================================================
            // 🔥 GLOBAL FIX (VERY IMPORTANT)
            // =====================================================
            foreach (var fk in modelBuilder.Model.GetEntityTypes()
                .SelectMany(e => e.GetForeignKeys()))
            {
                fk.DeleteBehavior = DeleteBehavior.Restrict;
            }

            // =====================================================
            // 🗑️ SOFT DELETE FILTER
            // =====================================================
            ApplySoftDeleteFilter(modelBuilder);
        }
        #endregion

        #region 🔥 GLOBAL SOFT DELETE
        private void ApplySoftDeleteFilter(ModelBuilder modelBuilder)
        {
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                if (typeof(BaseEntity).IsAssignableFrom(entityType.ClrType))
                {
                    var methodInfo = typeof(ApplicationDbContext)
                        .GetMethod(nameof(SetSoftDeleteFilter), BindingFlags.NonPublic | BindingFlags.Static);

                    if (methodInfo == null) continue;

                    var genericMethod = methodInfo.MakeGenericMethod(entityType.ClrType);
                    genericMethod.Invoke(null, new object[] { modelBuilder });
                }
            }
        }
        #endregion

        private static void SetSoftDeleteFilter<TEntity>(ModelBuilder builder)
        where TEntity : BaseEntity
        {
            builder.Entity<TEntity>().HasQueryFilter(e => !e.IsDeleted);
        }

        // ==============================
        // 🔥 AUDIT HANDLING
        // ==============================
        private string? CurrentUserId() => (_tenantService as ICurrentUserProvider)?.GetUserId();

        public override int SaveChanges()
        {
            // central soft delete: Remove() -> IsDeleted/DeletedOn/DeletedBy (+ audit row)
            SoftDeleteProcessor.Process(this, CurrentUserId());
            ApplyAudit();
            return base.SaveChanges();
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            // central soft delete: Remove() -> IsDeleted/DeletedOn/DeletedBy (+ audit row)
            await SoftDeleteProcessor.ProcessAsync(this, CurrentUserId(), cancellationToken);
            ApplyAudit();

            foreach (var entry in ChangeTracker.Entries<IEntity>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (string.IsNullOrEmpty(entry.Entity.Id))
                    {
                        entry.Entity.Id = entry.Entity.GetNewId(); // 🔥 IDManager use
                    }
                }
            }

            return await base.SaveChangesAsync(cancellationToken);
        }
        private void ApplyAudit()
        {
            var entries = ChangeTracker.Entries<BaseEntity>();

            foreach (var entry in entries)
            {
                if (entry.State == EntityState.Added)
                    entry.Entity.CreatedOn = DateTime.UtcNow;

                if (entry.State == EntityState.Modified)
                    entry.Entity.ModifiedOn = DateTime.UtcNow;
            }
        }
    }
}
