using API.BackgroundServices;
using API.Middleware;
using Application.DTOs.Attendances;
using Application.Interfaces;
using Application.Interfaces.Attendances;
using Application.Interfaces.Auth;
using Application.Interfaces.Company;
using Application.Interfaces.EmployeeInterface;
using Application.Interfaces.EmployeeLifecycle;
using Application.Interfaces.ErrorLog;
using Application.Interfaces.JWT_TOKEN;
using Application.Interfaces.Leaves;
using Application.Interfaces.Masters;
using Application.Services;
using Application.Services.Attendances;
using Application.Services.Auth;
using Application.Services.CompanyService;
using Application.Services.EmployeeLifecycle;
using Application.Services.EmployeeServices;
using Application.Services.ErrorLogs;
using Application.Services.JWT_Token;
using Application.Services.Leaves;
using Application.Services.Masters;
using FluentValidation;
using Infrastructure;
using Infrastructure.Data;
using Infrastructure.Interfaces;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// ======================================================
// DATABASE CONFIGURATION
// ======================================================

var connectionString = builder.Configuration
    .GetConnectionString("ERPConnection");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ERPConnection is missing. Please verify appsettings.Production.json and ASPNETCORE_ENVIRONMENT.");
}

try
{
    // SQL Server connection string validation
    var sqlConnectionBuilder =
        new SqlConnectionStringBuilder(connectionString);

    // Temporary hosting workaround:
    // Use this only if SQL Server certificate is not trusted
    // by the hosting server.
    sqlConnectionBuilder.Encrypt = true;
    sqlConnectionBuilder.TrustServerCertificate = true;

    connectionString = sqlConnectionBuilder.ConnectionString;

    // Safe diagnostic information - never log password
    Console.WriteLine("========== DATABASE CONFIGURATION ==========");
    Console.WriteLine($"Environment: {builder.Environment.EnvironmentName}");
    Console.WriteLine($"SQL Server: {sqlConnectionBuilder.DataSource}");
    Console.WriteLine($"Database: {sqlConnectionBuilder.InitialCatalog}");
    Console.WriteLine($"Encrypt: {sqlConnectionBuilder.Encrypt}");
    Console.WriteLine($"TrustServerCertificate: {sqlConnectionBuilder.TrustServerCertificate}");
    Console.WriteLine("=============================================");
}
catch (Exception ex)
{
    throw new InvalidOperationException(
        "Invalid ERPConnection configuration.", ex);
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(
        connectionString,
        sqlOptions =>
        {
            sqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(10),
                errorNumbersToAdd: null);

            sqlOptions.CommandTimeout(120);
        });

    // Existing Loan & Advance Audit Interceptor
    options.AddInterceptors(
        new Infrastructure.Interceptors.LoanAdvanceAuditInterceptor());
});

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(
        Path.Combine(builder.Environment.ContentRootPath, "App_Data", "Keys")))
    .SetApplicationName("HRMS-ERP-API");

/*
 // ======================================================
// CORS
// ======================================================
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngular", policy =>
    {
        policy.WithOrigins("http://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});
 */

// IIS deployment: the APP site's real origin is read from
// Cors:AllowedOrigins in appsettings (set to http://localhost:8080 in
// appsettings.Production.json to match the IIS "ERP" site) so this never
// silently points at a dev-only port again. Falls back to the original
// dev value if the key is absent, so local `dotnet run` behavior is
// unchanged.
var corsAllowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:8081" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowMVC", policy =>
    {
        policy.WithOrigins(corsAllowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// ======================================================
// CONTROLLERS
// ======================================================
builder.Services.AddControllers(options =>
    {
        // Phase 9 (Validation) - global FluentValidation pass, additive
        // for every controller (see API/Filters/FluentValidationActionFilter.cs).
        options.Filters.Add<API.Filters.FluentValidationActionFilter>();
        // Security: actingUserId/tenantId action arguments always come from the JWT, never from the caller.
        options.Filters.Add<API.Filters.JwtIdentityArgumentFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = null;
    });

// Phase 9 - scans the Application assembly for every AbstractValidator<T>
// (Application/Validators/LoanAdvance/*.cs) and registers each as
// IValidator<T> so FluentValidationActionFilter can resolve them.
builder.Services.AddValidatorsFromAssemblyContaining<Application.Validators.LoanAdvance.LoanSubmitDtoValidator>();

// ======================================================
// JWT AUTHENTICATION
// ======================================================
var jwtKey = builder.Configuration["Jwt:Key"];

if (string.IsNullOrEmpty(jwtKey))
    throw new Exception("JWT Key is missing in appsettings.json");

var key = Encoding.UTF8.GetBytes(jwtKey);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = false;

        options.SaveToken = true;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,

            IssuerSigningKey = new SymmetricSecurityKey(key),

            ValidateIssuer = true,

            ValidIssuer = builder.Configuration["Jwt:Issuer"],

            ValidateAudience = true,

            ValidAudience = builder.Configuration["Jwt:Audience"],

            ValidateLifetime = true,

            // Zero clock skew means the token is rejected the INSTANT it
            // hits its exp claim, with no tolerance at all for clock drift
            // between the API and APP servers or for the network latency
            // of the request itself. The APP proactively refreshes tokens
            // before sending them (see JwtTokenHelper.IsTokenExpired /
            // JwtAuthorizeAttribute), but that check runs a few
            // milliseconds-to-seconds before the request actually reaches
            // here - with zero tolerance, a request that lands right on
            // the boundary gets a hard 401 even though the APP thought the
            // token was still valid. That intermittent 401 is what made
            // users appear to get randomly logged out mid-session,
            // especially "after calling an API". A small grace window
            // fixes this without weakening security in any meaningful way.
            ClockSkew = TimeSpan.FromMinutes(2)
        };
    });

builder.Services.AddAuthorization();

// ======================================================
// DEPENDENCY INJECTION
// ======================================================
builder.Services.AddScoped<IErrorLogService, ErrorLogService>();
builder.Services.AddScoped<Application.Interfaces.DatabaseManagement.IDatabaseManagementService, Application.Services.DatabaseManagement.DatabaseManagementService>();
builder.Services.AddScoped<ISequenceService, SequenceService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IJwtService, JwtService>();
// TenantMiddleware removed (was hard-blocking every non-/api/auth request
// with "Tenant not provided" 400 whenever the JWT's TenantId claim was
// empty - see TenantService's remarks). TenantService now resolves TenantId
// itself, on demand, from the current HttpContext via IHttpContextAccessor -
// no middleware needed, and a request is never rejected outright just for
// not carrying a tenant.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantService, TenantService>();
builder.Services.AddScoped<ITenantBusinessService, TenantBusinessService>();
builder.Services.AddScoped<IAppFeatureService, AppFeatureService>();
builder.Services.AddScoped<IFinancialYearService, FinancialYearService>();
builder.Services.AddScoped<IEmployeeService, EmployeeService>();
builder.Services.AddScoped<IEmployeeImportExportService, EmployeeImportExportService>();
builder.Services.AddScoped<IEmployeeDocumentService, EmployeeDocumentService>();
builder.Services.AddScoped<Application.Interfaces.EmployeeInterface.IEmployeeProfileService, Application.Services.EmployeeServices.EmployeeProfileService>();
builder.Services.AddScoped<IEmployeeBankDetailService, EmployeeBankDetailService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<Application.Interfaces.Dashboard.IDashboardInsightsService, Application.Services.Dashboard.DashboardInsightsService>();
builder.Services.AddScoped<IAttendanceService, AttendanceService>();
builder.Services.AddScoped<IBiometricDeviceService, BiometricDeviceService>();
builder.Services.AddScoped<IBiometricSyncService,BiometricSyncService>();
builder.Services.AddScoped<IBiometricAgentService, BiometricAgentService>();
builder.Services.AddScoped<IAttendanceProcessorService,AttendanceProcessorService>();
builder.Services.AddScoped<IEmployeeBiometricMappingService, EmployeeBiometricMappingService>();
builder.Services.AddScoped<IEsslAttendanceDataSource, EsslAttendanceDataSource>();
// dbo.AttenInfo is the ONLY punch source of the eSSL auto-sync (DeviceLogs is never read).
builder.Services.AddScoped<Application.Interfaces.Attendances.IAttenInfoDataSource, Application.Services.Attendances.AttenInfoDataSource>();
// SQL Server stored-procedure-based bulk staging write path for
// BiometricAttendanceLogs - see EsslBulkAttendanceLogWriter.cs and
// EsslBulkStaging.sql (run that script once against this database before
// this path can succeed; EsslAttendanceSyncService falls back to its
// existing EF insert path automatically until then).
builder.Services.AddScoped<IEsslBulkAttendanceLogWriter, EsslBulkAttendanceLogWriter>();
builder.Services.AddScoped<IEsslAttendanceSyncService, EsslAttendanceSyncService>();
// Singleton in-process queue for manual eSSL sync requests (Sync Now /
// Historical Import / Retry Failed Sync) - consumed by the ALREADY-
// registered EsslAttendanceSyncBackgroundService below, instead of a
// detached Task.Run per request. See IEsslSyncJobQueue's remarks.
builder.Services.AddSingleton<IEsslSyncJobQueue, EsslSyncJobQueue>();
// eSSL Sync status page: passive in-memory view of the background service
// (singleton - the hosted service writes it, the status service reads it).
builder.Services.AddSingleton<Application.Interfaces.Attendances.IEsslSyncRuntimeState, Application.Services.Attendances.EsslSyncRuntimeState>();
builder.Services.AddScoped<Application.Interfaces.Attendances.IEsslSyncStatusService, Application.Services.Attendances.EsslSyncStatusService>();
// Singleton in-process queue for "drain the biometric attendance backlog
// now" requests from the LAN-agent path (BiometricSyncController), also
// consumed by EsslAttendanceSyncBackgroundService. See
// IAttendanceProcessingJobQueue's remarks.
builder.Services.AddSingleton<IAttendanceProcessingJobQueue, AttendanceProcessingJobQueue>();
// Standalone Historical Attendance Sync feature - its own service/queue,
// COMPLETELY SEPARATE from the eSSL registrations above (IEsslAttendanceSyncService/
// IEsslSyncJobQueue/IAttendanceProcessingJobQueue are all left exactly as
// they were - nothing here modifies or replaces them). See
// Application/Interfaces/Attendances/IHistoricalAttendanceSyncService.cs.
builder.Services.AddScoped<IHistoricalAttendanceSyncService, HistoricalAttendanceSyncService>();
builder.Services.AddSingleton<IHistoricalAttendanceSyncJobQueue, HistoricalAttendanceSyncJobQueue>();
// Standalone "Sync Biometric Attendance (Month Wise)" bulk-assign tool - a
// brand-new, COMPLETELY SEPARATE feature from both the eSSL Sync Now
// pipeline and Historical Attendance Sync above (neither is modified). A
// single bounded set-based/cursor-driven run over one tenant/company/shift/
// calendar-month, so it is only ever Scoped (called inline on the request),
// never a background job queue - see
// Application/Interfaces/Attendances/IMonthWiseBiometricSyncService.cs.
builder.Services.AddScoped<IMonthWiseBiometricSyncService, MonthWiseBiometricSyncService>();
builder.Services.AddScoped<IBiometricSimulatorService, BiometricSimulatorService>();
builder.Services.AddScoped<ILeaveTypeService, LeaveTypeService>();
builder.Services.AddScoped<ILeaveBalanceService, LeaveBalanceService>();
builder.Services.AddScoped<ILeaveApplicationService, LeaveApplicationService>();
builder.Services.AddScoped<Application.Interfaces.Leaves.IApprovalDelegationService, Application.Services.Leaves.ApprovalDelegationService>();
builder.Services.AddScoped<IAttendanceRegularizationService, AttendanceRegularizationService>();
builder.Services.AddScoped<IAttendancePolicyService, AttendancePolicyService>();
builder.Services.AddScoped<IWfhRequestService, WfhRequestService>();
builder.Services.AddScoped<IOnDutyRequestService, OnDutyRequestService>();
builder.Services.AddScoped<IShortLeaveRequestService, ShortLeaveRequestService>();

// Overtime (OT) management - policy, centralized calculation, request workflow.
builder.Services.AddScoped<Application.Interfaces.Overtime.IOvertimePolicyService, Application.Services.Overtime.OvertimePolicyService>();
builder.Services.AddScoped<Application.Interfaces.Overtime.IOvertimeCalculationService, Application.Services.Overtime.OvertimeCalculationService>();
builder.Services.AddScoped<Application.Interfaces.Overtime.IOvertimeRequestService, Application.Services.Overtime.OvertimeRequestService>();
builder.Services.AddScoped<ICompOffService, CompOffService>();
builder.Services.AddScoped<IProbationConfirmationService, ProbationConfirmationService>();
builder.Services.AddScoped<IPipService, PipService>();
builder.Services.AddScoped<IEmployeeTransferService, EmployeeTransferService>();
builder.Services.AddScoped<IEmployeeFeedbackService, EmployeeFeedbackService>();
builder.Services.AddScoped<IRejoiningService, RejoiningService>();
builder.Services.AddScoped<IHolidayGroupService, HolidayGroupService>();
builder.Services.AddScoped<ICompanyService, CompanyService>();
builder.Services.AddScoped<IBranchService, BranchService>();
builder.Services.AddScoped<ILocationService, LocationService>();
builder.Services.AddScoped<IDepartmentService, DepartmentService>();
builder.Services.AddScoped<IDesignationService, DesignationService>();
builder.Services.AddScoped<ICountryService, CountryService>();
builder.Services.AddScoped<IStateService, StateService>();
builder.Services.AddScoped<ICityService, CityService>();
builder.Services.AddScoped<IDropdownService,DropdownService>();
builder.Services.AddScoped<IDropdownSearchService, DropdownSearchService>();
builder.Services.AddScoped<Application.Interfaces.IBranchEmployeeService, Application.Services.BranchEmployeeService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IPayrollMatrixReportService, Application.Services.PayrollService.PayrollMatrixReportService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingMasterService, Application.Services.Training.TrainingMasterService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeService, Application.Services.Training.TraineeService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineePortalService, Application.Services.Training.TraineePortalService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeAccessService, Application.Services.Training.TraineeAccessService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeSelfService, Application.Services.Training.TraineeSelfService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeEnrollmentAdminService, Application.Services.Training.TraineeEnrollmentAdminService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeLearningService, Application.Services.Training.TraineeLearningService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeAttendanceCorrectionAdminService, Application.Services.Training.TraineeAttendanceCorrectionAdminService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeCourseworkService, Application.Services.Training.TraineeCourseworkService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingAssignmentAdminService, Application.Services.Training.TrainingAssignmentAdminService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeExamService, Application.Services.Training.TraineeExamService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingExamAdminService, Application.Services.Training.TrainingExamAdminService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeOutcomeService, Application.Services.Training.TraineeOutcomeService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeStipendService, Application.Services.Training.TraineeStipendService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITraineeNotificationService, Application.Services.Training.TraineeNotificationService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingPlanningService, Application.Services.Training.TrainingPlanningService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingOperationsService, Application.Services.Training.TrainingOperationsService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingStipendService, Application.Services.Training.TrainingStipendService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingCompletionService, Application.Services.Training.TrainingCompletionService>();
builder.Services.AddScoped<Application.Interfaces.Ess.IProfileChangeService, Application.Services.Ess.ProfileChangeService>();
builder.Services.AddScoped<Application.Interfaces.Ess.IEssAttendanceService, Application.Services.Ess.EssAttendanceService>();
builder.Services.AddScoped<Application.Interfaces.Ess.IEssLeaveService, Application.Services.Ess.EssLeaveService>();
builder.Services.AddScoped<Application.Interfaces.Ess.IEssFinanceService, Application.Services.Ess.EssFinanceService>();
builder.Services.AddScoped<Application.Interfaces.Ess.IEssGrowthService, Application.Services.Ess.EssGrowthService>();
builder.Services.AddScoped<Application.Interfaces.Ess.IEssRequestsService, Application.Services.Ess.EssRequestsService>();
builder.Services.AddScoped<Application.Interfaces.Performance.IPerformanceService, Application.Services.Performance.PerformanceService>();
builder.Services.AddScoped<Application.Interfaces.Training.ITrainingReportService, Application.Services.Training.TrainingReportService>();
builder.Services.AddScoped<IShiftService, ShiftService>();
builder.Services.AddScoped<IEmployeeShiftMappingService, EmployeeShiftMappingService>();
builder.Services.AddScoped<IHolidayGroupService, HolidayGroupService>();
builder.Services.AddScoped<IWeekOffService, WeekOffService>();

// ===================== Asset Module =====================
builder.Services.AddScoped<Application.Interfaces.Assets.IAssetCategoryService, Application.Services.Assets.AssetCategoryService>();
builder.Services.AddScoped<Application.Interfaces.Assets.IAssetService, Application.Services.Assets.AssetService>();
builder.Services.AddScoped<Application.Interfaces.Assets.IAssetAllocationService, Application.Services.Assets.AssetAllocationService>();

// ===================== Payroll Module =====================
builder.Services.AddScoped<Application.Interfaces.Payroll.ISalaryComponentService, Application.Services.PayrollService.SalaryComponentService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.ISalaryStructureService, Application.Services.PayrollService.SalaryStructureService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.ICtcSalaryService, Application.Services.PayrollService.CtcSalaryService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.ICtcStatutoryConfigService, Application.Services.PayrollService.CtcStatutoryConfigService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IComponentMasterService, Application.Services.PayrollService.ComponentMasterService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.ICtcBuilderService, Application.Services.PayrollService.CtcBuilderService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.ISalaryConfigResetService, Application.Services.PayrollService.SalaryConfigResetService>();
builder.Services.AddScoped<Application.Interfaces.StatutoryReports.IStatutoryReportService, Application.Services.StatutoryReports.StatutoryReportService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IStipendStructureService, Application.Services.PayrollService.StipendStructureService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IStipendAssignmentService, Application.Services.PayrollService.StipendAssignmentService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IStipendProcessingService, Application.Services.PayrollService.StipendProcessingService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IStipendPayslipService, Application.Services.PayrollService.StipendPayslipService>();
builder.Services.AddScoped<Application.Interfaces.SoftDelete.ISoftDeleteService, Application.Services.SoftDelete.SoftDeleteService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.ISalaryTemplateService, Application.Services.PayrollService.SalaryTemplateService>();
builder.Services.AddScoped<Application.Interfaces.Statutory.IStatutoryDataProtector, Application.Services.Statutory.StatutoryDataProtector>();
builder.Services.AddScoped<Application.Interfaces.Statutory.IEmployeeStatutoryService, Application.Services.Statutory.EmployeeStatutoryService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IPayrollBusinessService, Application.Services.PayrollService.PayrollBusinessService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.ISalaryCalculationService, Application.Services.PayrollService.SalaryCalculationService>();
builder.Services.AddScoped<Application.Interfaces.Payroll.IPayslipRequestService, Application.Services.PayrollService.PayslipRequestService>();

// ===================== Taxation Module =====================
// TaxComputationService is registered first since TaxDeclarationService
// takes an ITaxComputationService dependency (Verify triggers a
// recompute) - order doesn't matter to the DI container itself, but
// matches this codebase's habit of listing dependencies before
// dependents within a module block.
builder.Services.AddScoped<Application.Interfaces.Taxation.ITaxComputationService, Application.Services.Taxation.TaxComputationService>();
builder.Services.AddScoped<Application.Interfaces.Taxation.ITaxSlabService, Application.Services.Taxation.TaxSlabService>();
builder.Services.AddScoped<Application.Interfaces.Taxation.ITaxDeclarationService, Application.Services.Taxation.TaxDeclarationService>();

// ===================== Recruitment Module =====================
builder.Services.AddScoped<Application.Interfaces.Recruitment.IJobOpeningService, Application.Services.Recruitment.JobOpeningService>();
builder.Services.AddScoped<Application.Interfaces.Recruitment.ICandidateService, Application.Services.Recruitment.CandidateService>();
builder.Services.AddScoped<Application.Interfaces.Recruitment.ICandidateApplicationService, Application.Services.Recruitment.CandidateApplicationService>();
builder.Services.AddScoped<Application.Interfaces.Recruitment.IInterviewScheduleService, Application.Services.Recruitment.InterviewScheduleService>();
builder.Services.AddScoped<Application.Interfaces.Recruitment.IRecruitmentDashboardService, Application.Services.Recruitment.RecruitmentDashboardService>();

// ===================== Onboarding Module =====================
builder.Services.AddScoped<Application.Interfaces.Onboarding.IOnboardingService, Application.Services.Onboarding.OnboardingService>();

// ===================== Communication Module =====================
builder.Services.AddScoped<Application.Interfaces.Communication.IAnnouncementService, Application.Services.Communication.AnnouncementService>();
builder.Services.AddScoped<Application.Interfaces.Communication.IEventService, Application.Services.Communication.EventService>();
builder.Services.AddScoped<Application.Interfaces.Communication.INotificationService, Application.Services.Communication.NotificationService>();

// ===================== Email (best-effort, no-op if Smtp:Host is unset) =====================
builder.Services.AddScoped<Application.Interfaces.IEmailSender, Application.Services.EmailSender>();

// ===================== Tasks + Employee Dashboard =====================
builder.Services.AddScoped<Application.Interfaces.Tasks.IEmployeeTaskService, Application.Services.Tasks.EmployeeTaskService>();
builder.Services.AddScoped<Application.Interfaces.Dashboard.IEmployeeDashboardService, Application.Services.Dashboard.EmployeeDashboardService>();

// ===================== User Management =====================
builder.Services.AddScoped<Application.Interfaces.Users.IUserService, Application.Services.Users.UserService>();

// ===================== Help & Support =====================
builder.Services.AddScoped<Application.Interfaces.Support.ISupportTicketService, Application.Services.Support.SupportTicketService>();
builder.Services.AddScoped<Application.Interfaces.Support.IFaqService, Application.Services.Support.FaqService>();
builder.Services.AddScoped<Application.Interfaces.Help.IHelpService, Application.Services.Help.HelpService>();

// ===================== Security (Role / Permission) =====================
builder.Services.AddScoped<Application.Interfaces.Roles.IRoleService, Application.Services.Roles.RoleService>();
builder.Services.AddScoped<Application.Interfaces.Permissions.IPermissionService, Application.Services.Permissions.PermissionService>();
builder.Services.AddMemoryCache(); // per-user permission cache (PermissionService)
builder.Services.AddScoped<Application.Interfaces.Rbac.IRbacAuditService, Application.Services.Rbac.RbacAuditService>();
builder.Services.AddScoped<Application.Interfaces.Rbac.IRbacService, Application.Services.Rbac.RbacService>();
builder.Services.AddScoped<Application.Interfaces.LoginHistory.ILoginHistoryService, Application.Services.LoginHistory.LoginHistoryService>();

// ===================== Loan & Advance (Phase 6) =====================
// Generic Repository/UnitOfWork - scoped to this module only, see
// Infrastructure/Interfaces/IRepository.cs for why the rest of the app's
// services keep injecting ApplicationDbContext directly instead.
builder.Services.AddScoped<Infrastructure.Interfaces.IUnitOfWork, Infrastructure.Repositories.UnitOfWork>();

builder.Services.AddScoped<Application.Interfaces.LoanAdvance.ILoanTypeService, Application.Services.LoanAdvance.LoanTypeService>();
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.IAdvanceTypeService, Application.Services.LoanAdvance.AdvanceTypeService>();
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.ILoanPolicyService, Application.Services.LoanAdvance.LoanPolicyService>();
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.ILoanCalculationService, Application.Services.LoanAdvance.LoanCalculationService>();
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.IEmployeeLoanService, Application.Services.LoanAdvance.EmployeeLoanService>();
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.IEmployeeAdvanceService, Application.Services.LoanAdvance.EmployeeAdvanceService>();
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.ILoanAdvanceAttachmentService, Application.Services.LoanAdvance.LoanAdvanceAttachmentService>();
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.ILoanAdvanceAuditLogService, Application.Services.LoanAdvance.LoanAdvanceAuditLogService>();
// Phase 8 - payroll recovery batch engine; PayrollBusinessService.GenerateAsync
// (registered above) depends on this, so it must be registered too.
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.IPayrollLoanRecoveryService, Application.Services.LoanAdvance.PayrollLoanRecoveryService>();
// Phase 14 - read-only dashboard/report aggregation; depends on
// IEmployeeLoanService/IEmployeeAdvanceService for PendingOnMe resolution.
builder.Services.AddScoped<Application.Interfaces.LoanAdvance.ILoanReportService, Application.Services.LoanAdvance.LoanReportService>();


builder.Services.AddHttpClient();

// ======================================================
// BACKGROUND SERVICES
// ======================================================
// Stale-pending Leave Application reminders/escalation notices - see
// API/BackgroundServices/LeaveEscalationService.cs. First (and currently
// only) hosted service in this API, so there is no prior registration
// pattern to match here.
builder.Services.AddHostedService<LeaveEscalationService>();

// Leave Policy Engine - automatic leave accrual (per LeaveType.
// AccrualFrequency) and January 1st year-end carry-forward - see
// API/BackgroundServices/LeaveAccrualService.cs.
builder.Services.AddHostedService<LeaveAccrualService>();

// Comp Off detection - "System-detected, HR-approved": scans recent
// Attendance rows for Holiday/WeekOff days worked beyond
// AttendancePolicy.CompOffEligibleExtraHours and creates a PendingReview
// CompOffCandidate for HR to Approve/Reject (see CompOffService) - never
// credits the balance itself. See
// API/BackgroundServices/CompOffDetectionService.cs.
builder.Services.AddHostedService<CompOffDetectionService>();

// Phase 15 - Loan & Advance reminders: stale pending-approval nudges plus
// upcoming/overdue EMI and installment reminders - see
// API/BackgroundServices/LoanAdvanceReminderService.cs.
builder.Services.AddHostedService<API.BackgroundServices.LoanAdvanceReminderService>();

// eSSL eTimeTrackLite1 direct-SQL attendance sync - see
// API/BackgroundServices/EsslAttendanceSyncBackgroundService.cs. No-ops
// every cycle unless EsslDatabase:Enabled = true, so it's always safe to
// leave registered even for a tenant that never configures eSSL.
builder.Services.AddHostedService<API.BackgroundServices.EsslAttendanceSyncBackgroundService>();

// Standalone Historical Attendance Sync - a NEW, SEPARATE BackgroundService
// from EsslAttendanceSyncBackgroundService above (that one is completely
// untouched). Consumes IHistoricalAttendanceSyncJobQueue only; never reads
// or writes EsslAttendanceSyncState and never fetches from eSSL/any device -
// see API/BackgroundServices/HistoricalAttendanceSyncBackgroundService.cs.
builder.Services.AddHostedService<API.BackgroundServices.HistoricalAttendanceSyncBackgroundService>();

// ======================================================
// SWAGGER
// ======================================================
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(c =>
{
    // Several DTOs share a short name across namespaces (PayslipDto, StipendAssignmentDto, AttendanceRowDto...). Full-name schema ids stop
    // Swagger failing with "Conflicting schemaIds"; the first action wins if two actions ever share a method + path.
    c.CustomSchemaIds(type => (type.FullName ?? type.Name).Replace("+", "."));
    c.ResolveConflictingActions(descriptions => descriptions.First());
});

var app = builder.Build();

// ======================================================
// MIDDLEWARE PIPELINE
// ======================================================

// Global Exception Middleware
app.UseGlobalExceptionMiddleware();

// Swagger - controlled by EnableSwagger (defaults to true, so local/dev
// behavior is unchanged unless a config sets it explicitly). Set to
// false in appsettings.Production.json so the IIS deployment doesn't
// expose the API surface/docs at the site root by default; flip it back
// to true there if you want Swagger reachable in production too.
var enableSwagger = builder.Configuration.GetValue<bool>("EnableSwagger", true);

if (enableSwagger)
{
    app.UseSwagger();

    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "ERP API V1");

        c.RoutePrefix = string.Empty;
    });
}

// HTTPS - the IIS site (see deployment guide) is bound to HTTP only
// (http://localhost:81), so forcing a redirect to HTTPS in Production
// would send every request to a binding that doesn't exist and break the
// API. Kept for Development, where the "https" launchSettings profile
// provides a real HTTPS endpoint to redirect to. If you later add an
// HTTPS binding in IIS, move this back outside the check.
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

// Routing
app.UseRouting();

// CORS
//app.UseCors("AllowAngular");

app.UseCors("AllowMVC");

// Authentication
app.UseAuthentication();

// REMOVED: app.UseMiddleware<TenantMiddleware>(). This used to hard-reject
// (HTTP 400 "Tenant not provided") EVERY request outside /api/auth whenever
// the caller's JWT had an empty "TenantId" claim (e.g. a user row whose
// TenantId was never seeded) - which broke every endpoint in the API, not
// just tenant-aware ones, and most of the API doesn't even read TenantId.
// TenantService now resolves TenantId lazily, per-request, straight from
// IHttpContextAccessor (X-Tenant-ID header first, then the JWT claim) and
// simply returns "" if neither is present - never blocks the pipeline. See
// Infrastructure/Services/TenantService.cs. TenantMiddleware.cs itself is
// left in API/Middleware/ but is no longer registered/used anywhere; delete
// it directly on disk if you want it gone entirely (this session couldn't
// remove the file itself - see chat).

// Authorization
app.UseAuthorization();

// Controllers
app.MapControllers();


// ======================================================
// DATABASE SEEDER - STARTUP
// ======================================================
try
{
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        app.Logger.LogInformation(
            "PROSAEC HRMS: Database seeding started.");

        await DbSeeder.SeedAsync(db);

        app.Logger.LogInformation(
            "PROSAEC HRMS: Database seeding completed successfully.");
    }
}
catch (Exception ex)
{
    app.Logger.LogCritical(
        ex,
        "PROSAEC HRMS API startup failed during database seeding.");

    throw;
}

// ======================================================
// eSSL SYNC LOCK RECOVERY (startup)
// ======================================================
// ROOT-CAUSE FIX: EsslAttendanceSyncService.IsSyncRunning is a persisted
// (DB-row) lock, cleared in a `finally` block when a sync run finishes
// normally - see EsslAttendanceSyncService.SyncAsync's remarks. That
// `finally` never gets a chance to run if the process hosting it dies
// mid-run instead of throwing a normal .NET exception: an IIS app pool
// recycle/stop (exactly what happens on every `dotnet publish` to this
// site), a server reboot, or the worker process being killed. The next
// person to click "Sync Now"/"Historical Import" then hits "A sync is
// already in progress for this tenant" - forever, since nothing is
// actually running to ever finish and clear it - until the UI's 30-minute
// stale-lock timer (EsslAttendanceSyncService.DefaultStaleLockMinutes)
// finally allows Reset Stuck Sync.
//
// This process just started. By definition, no eSSL sync from a PREVIOUS
// process instance can still be genuinely running - it died with that
// process. So any row still marked IsSyncRunning = true at this exact
// point is unconditionally stale, and it is always safe to clear it here
// rather than making an admin wait out the 30-minute timer (or use Reset
// Stuck Sync) after every redeploy/restart.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        var staleLocks = await db.EsslAttendanceSyncStates
            .Where(s => s.IsSyncRunning)
            .ToListAsync();

        if (staleLocks.Count > 0)
        {
            foreach (var state in staleLocks)
            {
                state.IsSyncRunning = false;
                state.LastSyncStatus = "Interrupted";
                state.LastError = "Sync was interrupted by an application restart (IIS recycle/redeploy/server restart) before it could finish or record a result. The lock has been automatically cleared - you can safely click Sync Now / Historical Import again.";
                state.LastSyncCompletedAt = DateTime.Now;
            }

            await db.SaveChangesAsync();

            logger.LogWarning(
                "eSSL startup recovery: cleared {Count} stale IsSyncRunning lock(s) left over from before this application instance started (tenant IDs: {TenantIds}).",
                staleLocks.Count,
                string.Join(", ", staleLocks.Select(s => s.TenantId)));
        }
    }
    catch (Exception ex)
    {
        // Never let this best-effort cleanup stop the app from starting -
        // worst case, an admin still has the existing 30-minute stale-lock
        // fallback/Reset Stuck Sync button available.
        logger.LogError(ex, "eSSL startup recovery: failed to clear stale IsSyncRunning locks (non-fatal - continuing startup).");
    }
}

app.Run();