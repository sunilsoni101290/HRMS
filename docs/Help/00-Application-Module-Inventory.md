# PROSAEC Total HRMS - Application & Module Inventory

Status: **discovery baseline**, generated from the seeded menu (`DbSeeder` AppFeatures) and `docs/Help/module-map.json`.

Every row below exists **in code**. None is marked *Verified* yet: a screen becomes *Verified* only after someone opens it in the running application, walks the workflow and captures real screenshots. Guides are written only for Verified screens.

| Status | Meaning |
|---|---|
| Found in code | Menu entry and controller exist; behaviour not yet checked in the running app |
| Verified | Walked through in the running app; guide may be written |
| Partial / Planned | Only if a walkthrough shows missing parts; never documented as working |

Menu entries found: **98**.


## (unmapped)

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Asset Management | `ASSET_MANAGEMENT` | / | Found in code | - |
| Communication | `COMMUNICATION` | / | Found in code | - |
| Help & Support | `HELP_SUPPORT` | / | Found in code | - |
| House Property | `HOUSE_PROPERTY` | HouseProperty/AppFeatureConstants.HOUSE_PROPERTY_ACTION | Found in code | - |
| Income Tax | `INCOME_TAX` | IncomeTax/AppFeatureConstants.INCOME_TAX_ACTION | Found in code | - |
| Investment Declaration | `INVESTMENT_DECLARATION` | InvestmentDeclaration/AppFeatureConstants.INVESTMENT_DECLARATION_ACTION | Found in code | - |
| Loan & Advance | `LOAN_ADVANCE_MANAGEMENT` | / | Found in code | - |
| Onboarding | `ONBOARDING_MANAGEMENT` | / | Found in code | - |
| Other Income | `OTHER_INCOME` | OtherIncome/AppFeatureConstants.OTHER_INCOME_ACTION | Found in code | - |
| Overtime (OT) | `OVERTIME_MANAGEMENT` | / | Found in code | - |
| Payroll | `PAYROLL` | / | Found in code | - |
| Probation & Confirmation | `PROBATION_CONFIRMATION_MANAGEMENT` | / | Found in code | - |
| Recruitment | `RECRUITMENT` | / | Found in code | - |
| Roles & Permissions | `ROLE` | / | Found in code | - |
| TDS Projection | `TDS_PROJECTION` | TDSProjection/AppFeatureConstants.TDS_PROJECTION_ACTION | Found in code | - |
| Tax Regime | `TAX_REGIME` | TaxRegime/AppFeatureConstants.TAX_REGIME_ACTION | Found in code | - |
| Taxation | `TAXATION` | / | Found in code | - |

## Asset Management

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Asset | `ASSET` | Asset/AppFeatureConstants.ASSET_ACTION | Found in code | - |
| Asset Allocation | `ASSET_ALLOCATION` | AssetAllocation/AppFeatureConstants.ASSET_ALLOCATION_ACTION | Found in code | - |
| Asset Category | `ASSET_CATEGORY` | AssetCategory/AppFeatureConstants.ASSET_CATEGORY_ACTION | Found in code | - |

## Attendance Management

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Attendance Calendar | `ATTENDANCE_CALENDAR` | Attendance/Calendar | Found in code | - |
| Attendance Correction | `ATTENDANCE_REGULARIZATION` | AttendanceRegularization/AppFeatureConstants.ATTENDANCE_REGULARIZATION_ACTION | Found in code | - |
| Attendance Policy | `ATTENDANCE_POLICY` | AttendancePolicy/AppFeatureConstants.ATTENDANCE_POLICY_ACTION | Found in code | - |
| Attendance Summary | `ATTENDANCE_SUMMARY` | AttendanceSummary/AppFeatureConstants.ATTENDANCE_SUMMARY_ACTION | Found in code | - |
| Biometric Devices | `BIOMETRIC_DEVICE` | BiometricDevice/AppFeatureConstants.BIOMETRIC_DEVICE_ACTION | Found in code | - |
| Device Health | `BIOMETRIC_DEVICE_HEALTH` | BiometricDevice/Health | Found in code | - |
| Employee Biometric Mapping | `EMPLOYEE_BIOMETRIC_MAPPING` | EmployeeBiometricMapping/AppFeatureConstants.EMPLOYEE_BIOMETRIC_MAPPING_ACTION | Found in code | - |
| On Duty Request | `ON_DUTY_REQUEST` | OnDutyRequest/AppFeatureConstants.ON_DUTY_REQUEST_ACTION | Found in code | - |
| Short Leave Request | `SHORT_LEAVE_REQUEST` | ShortLeaveRequest/AppFeatureConstants.SHORT_LEAVE_REQUEST_ACTION | Found in code | - |
| Team Attendance | `TEAM_ATTENDANCE` | TeamAttendance/AppFeatureConstants.TEAM_ATTENDANCE_ACTION | Found in code | - |
| Work From Home Request | `WFH_REQUEST` | WfhRequest/AppFeatureConstants.WFH_REQUEST_ACTION | Found in code | - |
| eSSL SQL Integration | `ESSL_INTEGRATION` | EsslAttendance/AppFeatureConstants.ESSL_INTEGRATION_ACTION | Found in code | - |
| eSSL Sync | `ESSL_SYNC` | EsslSync/AppFeatureConstants.ESSL_SYNC_ACTION | Found in code | - |

## Employee Management

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Employee Bank Details | `EMPLOYEE_BANK` | EmployeeBank/AppFeatureConstants.EMPLOYEE_BANK_ACTION | Found in code | - |
| Employee Feedback | `EMPLOYEE_FEEDBACK` | EmployeeFeedback/AppFeatureConstants.EMPLOYEE_FEEDBACK_ACTION | Found in code | - |
| Employee Transfer | `EMPLOYEE_TRANSFER` | EmployeeTransfer/AppFeatureConstants.EMPLOYEE_TRANSFER_ACTION | Found in code | - |
| Onboarding Checklist Templates | `ONBOARDING_TEMPLATE` | OnboardingTemplate/AppFeatureConstants.ONBOARDING_TEMPLATE_ACTION | Found in code | - |
| Onboarding Tracker | `ONBOARDING` | Onboarding/AppFeatureConstants.ONBOARDING_ACTION | Found in code | - |
| PIP | `PIP` | Pip/AppFeatureConstants.PIP_ACTION | Found in code | - |
| Probation Confirmation | `PROBATION_CONFIRMATION` | ProbationConfirmation/AppFeatureConstants.PROBATION_CONFIRMATION_ACTION | Found in code | - |
| Rejoining | `REJOINING` | Rejoining/AppFeatureConstants.REJOINING_ACTION | Found in code | - |
| Statutory Register | `EMPLOYEE_STATUTORY` | EmployeeStatutory/AppFeatureConstants.EMPLOYEE_STATUTORY_ACTION | Found in code | - |
| Tasks | `EMPLOYEE_TASK` | EmployeeTask/AppFeatureConstants.EMPLOYEE_TASK_ACTION | Found in code | - |

## Getting Started

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Announcements | `ANNOUNCEMENT` | Announcement/AppFeatureConstants.ANNOUNCEMENT_ACTION | Found in code | - |
| Attendance Dashboard | `ATTENDANCE_DASHBOARD` | AttendanceDashboard/AppFeatureConstants.ATTENDANCE_DASHBOARD_ACTION | Found in code | - |
| Events | `EVENT` | Event/AppFeatureConstants.EVENT_ACTION | Found in code | - |
| My Dashboard | `EMPLOYEE_DASHBOARD` | EmployeeDashboard/AppFeatureConstants.EMPLOYEE_DASHBOARD_ACTION | Found in code | - |
| Notifications | `NOTIFICATION` | Notification/AppFeatureConstants.NOTIFICATION_ACTION | Found in code | - |

## Help & Support

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| FAQ / Knowledge Base | `FAQ` | Faq/AppFeatureConstants.FAQ_ACTION | Found in code | - |
| Help Center | `HELP_CENTER` | Help/AppFeatureConstants.HELP_CENTER_ACTION | Found in code | - |
| Manage Documentation | `HELP_MANAGE` | HelpAdmin/AppFeatureConstants.HELP_MANAGE_ACTION | Found in code | - |
| Support Tickets | `SUPPORT_TICKET` | SupportTicket/AppFeatureConstants.SUPPORT_TICKET_ACTION | Found in code | - |
| User Manuals | `HELP_MANUALS` | Help/Manuals | Found in code | - |
| Workflow Guides | `HELP_WORKFLOWS` | Help/Workflows | Found in code | - |

## Leave Management

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Comp Off | `COMP_OFF` | CompOff/AppFeatureConstants.COMP_OFF_ACTION | Found in code | - |
| Leave Calendar | `LEAVE_CALENDAR` | LeaveApplication/Calendar | Found in code | - |

## Loans & Advances

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Advance Types | `ADVANCE_TYPE` | AdvanceType/AppFeatureConstants.ADVANCE_TYPE_ACTION | Found in code | - |
| Employee Advances | `EMPLOYEE_ADVANCE` | EmployeeAdvance/AppFeatureConstants.EMPLOYEE_ADVANCE_ACTION | Found in code | - |
| Employee Loans | `EMPLOYEE_LOAN` | EmployeeLoan/AppFeatureConstants.EMPLOYEE_LOAN_ACTION | Found in code | - |
| Loan & Advance Audit Log | `LOAN_ADVANCE_AUDIT_LOG` | LoanAdvanceAuditLog/AppFeatureConstants.LOAN_ADVANCE_AUDIT_LOG_ACTION | Found in code | - |
| Loan & Advance Dashboard | `LOAN_ADVANCE_DASHBOARD` | LoanAdvanceDashboard/AppFeatureConstants.LOAN_ADVANCE_DASHBOARD_ACTION | Found in code | - |
| Loan & Advance Reports | `LOAN_ADVANCE_REPORT` | LoanAdvanceReport/AppFeatureConstants.LOAN_ADVANCE_REPORT_ACTION | Found in code | - |
| Loan Policies | `LOAN_POLICY` | LoanPolicy/AppFeatureConstants.LOAN_POLICY_ACTION | Found in code | - |
| Loan Types | `LOAN_TYPE` | LoanType/AppFeatureConstants.LOAN_TYPE_ACTION | Found in code | - |

## Overtime Management

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| OT Apply Request | `OVERTIME_REQUEST` | OvertimeRequest/AppFeatureConstants.OVERTIME_REQUEST_ACTION | Found in code | - |
| OT Approval | `OVERTIME_APPROVAL` | OvertimeRequest/PendingApprovals | Found in code | - |
| OT Policy | `OVERTIME_POLICY` | OvertimePolicy/AppFeatureConstants.OVERTIME_POLICY_ACTION | Found in code | - |
| OT Reports | `OVERTIME_REPORT` | OvertimeReport/AppFeatureConstants.OVERTIME_REPORT_ACTION | Found in code | - |
| Weekly Working Hours | `WEEKLY_WORKING_HOURS` | WeeklyWorkingHours/AppFeatureConstants.WEEKLY_WORKING_HOURS_ACTION | Found in code | - |

## Payroll & Salary

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| CTC Salary Policies | `CTC_POLICY` | CtcSalary/Policies | Found in code | - |
| Payroll Dashboard | `PAYROLL_DASHBOARD` | Payroll/Dashboard | Found in code | - |
| Payroll Processing | `PAYROLL_PROCESS` | Payroll/AppFeatureConstants.PAYROLL_PROCESS_ACTION | Found in code | - |
| Payroll Register | `PAYROLL_REGISTER` | Payroll/Report | Found in code | - |
| Payslip | `PAYSLIP` | Payroll/Payslip | Found in code | - |
| Salary Assignments | `SALARY_STRUCTURE` | SalaryStructure/AppFeatureConstants.SALARY_STRUCTURE_ACTION | Found in code | - |
| Salary Component | `SALARY_COMPONENT` | SalaryComponent/AppFeatureConstants.SALARY_COMPONENT_ACTION | Found in code | - |
| Salary Structure | `SALARY_TEMPLATE` | SalaryTemplate/AppFeatureConstants.SALARY_TEMPLATE_ACTION | Found in code | - |
| Tax Computation | `TAX_COMPUTATION` | TaxComputation/AppFeatureConstants.TAX_COMPUTATION_ACTION | Found in code | - |
| Tax Declaration | `TAX_DECLARATION` | TaxDeclaration/AppFeatureConstants.TAX_DECLARATION_ACTION | Found in code | - |
| Tax Slabs | `TAX_SLAB` | TaxSlab/AppFeatureConstants.TAX_SLAB_ACTION | Found in code | - |

## Recruitment

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Applications | `CANDIDATE_APPLICATION` | CandidateApplication/AppFeatureConstants.CANDIDATE_APPLICATION_ACTION | Found in code | - |
| Candidates | `CANDIDATE` | Candidate/AppFeatureConstants.CANDIDATE_ACTION | Found in code | - |
| Interviews | `INTERVIEW` | InterviewSchedule/AppFeatureConstants.INTERVIEW_ACTION | Found in code | - |
| Job Openings | `JOB_OPENING` | JobOpening/AppFeatureConstants.JOB_OPENING_ACTION | Found in code | - |
| Recruitment Dashboard | `RECRUITMENT_DASHBOARD` | RecruitmentDashboard/AppFeatureConstants.RECRUITMENT_DASHBOARD_ACTION | Found in code | - |

## Security & Administration

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Approval Delegation | `APPROVAL_DELEGATION` | ApprovalDelegation/AppFeatureConstants.APPROVAL_DELEGATION_ACTION | Found in code | - |
| Database Management | `DATABASE_MANAGEMENT` | DatabaseManagement/AppFeatureConstants.DATABASE_MANAGEMENT_ACTION | Found in code | - |
| Error Log | `ERROR_LOG` | ErrorLog/AppFeatureConstants.ERROR_LOG_ACTION | Found in code | - |
| Feature Maintenance | `APP_FEATURE` | AppFeatures/AppFeatureConstants.APP_FEATURE_ACTION | Found in code | - |
| Permission Management | `PERMISSION` | Permission/AppFeatureConstants.PERMISSION_ACTION | Found in code | - |
| RBAC Console | `RBAC` | Rbac/AppFeatureConstants.RBAC_ACTION | Found in code | - |
| Role List | `ROLE_LIST` | Role/AppFeatureConstants.ROLE_ACTION | Found in code | - |
| Role Permissions | `ROLE_PERMISSION_ASSIGN` | Rbac/AppFeatureConstants.RBAC_ACTION | Found in code | - |
| User Roles | `USER_ROLE_ASSIGN` | Rbac/AppFeatureConstants.RBAC_ACTION | Found in code | - |

## Stipend Management

| Menu item | Feature code | Controller / Action | Status | Guide |
|---|---|---|---|---|
| Stipend Assignment | `STIPEND_ASSIGNMENT` | StipendAssignment/AppFeatureConstants.STIPEND_ASSIGNMENT_ACTION | Found in code | - |
| Stipend Payslip | `STIPEND_PAYSLIP` | StipendPayslip/AppFeatureConstants.STIPEND_PAYSLIP_ACTION | Found in code | - |
| Stipend Processing | `STIPEND_PROCESSING` | StipendProcessing/AppFeatureConstants.STIPEND_PROCESSING_ACTION | Found in code | - |
| Stipend Salary Structure | `STIPEND_STRUCTURE` | StipendStructure/AppFeatureConstants.STIPEND_STRUCTURE_ACTION | Found in code | - |

## Controllers not in the menu

Run `tools/Check-HelpImpact.ps1` or list `APP/Controllers` to find controllers that have no menu entry and are not in `module-map.json`; map them or confirm they are internal.

## Priority order for verified guides (proposed)

1. Getting Started (login, dashboard, profile, navigation)
2. Employee Management and Documents
3. Attendance, Leave, Overtime
4. Payroll & Salary (CTC, structures, payslips) and Stipend
5. Loans & Advances, Recruitment, Assets
6. Security & Administration, Help & Support
