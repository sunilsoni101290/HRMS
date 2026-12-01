# PROSAEC Total HRMS - UI Redesign Checklist

Generated from `APP/Views`. Status legend: [ ] pending, [x] done. Phase order: 1 design system, 2 masters, 3 transactions, 4 details/related, 5 reports/dashboards, 6 testing.

Modules: 89 | View files (excluding Shared/Auth/Home): 299

| Module | Index | Create | Edit | Details | Other views | Status |
|---|---|---|---|---|---|---|
| AdvanceType | Y | Y | - | - | Import | [ ] |
| Announcement | Y | Y | - | Y |  | [ ] |
| AppFeatures | Y | Y | - | Y |  | [ ] |
| ApprovalDelegation | Y | Y | - | - |  | [ ] |
| Asset | Y | Y | - | Y |  | [ ] |
| AssetAllocation | Y | Y | - | Y |  | [ ] |
| AssetCategory | Y | Y | - | Y |  | [ ] |
| Attendance | Y | Y | - | Y | Calendar, MyAttendance | [ ] |
| AttendanceDashboard | Y | - | - | - |  | [ ] |
| AttendanceLog | Y | - | - | Y |  | [ ] |
| AttendancePolicy | Y | Y | Y | - |  | [ ] |
| AttendanceRegularization | Y | Y | - | Y | Resubmit, _ApproveModal, _CancelModal, _Filter, _RegularizationList, _RejectModal, _SendBackModal | [ ] |
| AttendanceSummary | Y | - | - | - |  | [ ] |
| BiometricAgent | Y | Y | - | Y |  | [ ] |
| BiometricDevice | Y | Y | - | Y | Health | [ ] |
| BiometricSimulator | Y | - | - | - |  | [ ] |
| Branch | Y | Y | - | Y | Import | [ ] |
| Candidate | Y | Y | - | Y |  | [ ] |
| CandidateApplication | Y | Y | - | Y |  | [ ] |
| City | Y | Y | - | Y | Import | [ ] |
| CompOff | - | - | - | Y | MyHistory, PendingReview, _RejectModal | [ ] |
| Company | Y | Y | - | Y |  | [ ] |
| Country | Y | Y | - | Y | Import | [ ] |
| Dashboard | Y | - | - | - |  | [ ] |
| DatabaseManagement | Y | - | - | - | _DatabaseInfo, _PlannedFeature | [ ] |
| Department | Y | Y | - | Y | Import | [ ] |
| Designation | Y | Y | - | Y | Import | [ ] |
| Employee | Y | Y | - | Y | Import | [ ] |
| EmployeeAdvance | Y | Y | - | Y | PendingOnMe | [ ] |
| EmployeeBank | Y | Y | Y | Y |  | [ ] |
| EmployeeBiometricMapping | Y | Y | - | - | Bulk, Import | [ ] |
| EmployeeDashboard | Y | - | - | - |  | [ ] |
| EmployeeDocument | Y | Y | Y | Y | _CreateEdit, _DocumentScripts | [ ] |
| EmployeeFeedback | Y | Y | Y | Y | GivenByMe | [ ] |
| EmployeeLoan | Y | Y | - | Y | PendingOnMe, SanctionLetter, Statement | [ ] |
| EmployeeShiftMapping | Y | Y | - | Y |  | [ ] |
| EmployeeTask | Y | Y | - | Y |  | [ ] |
| EmployeeTransfer | Y | Y | - | Y | History | [ ] |
| ErrorLog | Y | - | - | - | _Details | [ ] |
| EsslAttendance | Y | - | - | - | _SyncLogs, _UnmappedEmployees | [ ] |
| EsslSync | Y | - | - | - |  | [ ] |
| Event | Y | Y | - | Y |  | [ ] |
| Faq | Y | Y | - | - | Browse | [ ] |
| FinancialYear | Y | Y | - | Y |  | [ ] |
| HistoricalAttendanceSync | Y | - | - | - | _JobHistory | [ ] |
| HolidayGroup | Y | Y | - | Y | CreateHoliday, HolidayList, Import | [ ] |
| InterviewSchedule | Y | Y | - | Y |  | [ ] |
| JobOpening | Y | Y | - | Y | Import | [ ] |
| LeaveApplication | Y | Y | - | Y | Calendar, Resubmit, _ApproveModal, _CancelModal, _Filter, _FormPartial, _RejectModal, _SendBackModal | [ ] |
| LeaveApprovalHistory | Y | - | - | Y | ApprovalHistory | [ ] |
| LeaveBalance | Y | Y | - | Y | Ledger, Transactions, _AllocateLeaveModal, _CarryForwardModal, _CreditLeaveModal, _DeductLeaveModal | [ ] |
| LeaveType | Y | Y | - | Y | Import | [ ] |
| LoanAdvanceAuditLog | Y | - | - | - | ForEntity | [ ] |
| LoanAdvanceDashboard | Y | - | - | - |  | [ ] |
| LoanAdvanceReport | Y | - | - | - |  | [ ] |
| LoanPolicy | Y | Y | - | - |  | [ ] |
| LoanType | Y | Y | - | - | Import | [ ] |
| Location | Y | Y | - | Y | Import | [ ] |
| LoginHistory | Y | - | - | - |  | [ ] |
| MonthWiseBiometricSync | Y | - | - | - |  | [ ] |
| Notification | Y | Y | - | - | Manage | [ ] |
| OnDutyRequest | - | Y | - | Y | MyRequests, PendingApprovals, _CancelModal, _RejectModal | [ ] |
| Onboarding | Y | Y | - | Y |  | [ ] |
| OnboardingTemplate | Y | - | - | - |  | [ ] |
| Payroll | Y | - | - | Y | Dashboard, Generate, MyPayslips, Payslip, Report | [ ] |
| PayslipRequest | - | Y | - | Y | FinanceQueue, FinanceUpload, MyPayslips, MyRequests, PendingApprovals | [ ] |
| PayslipVerification | - | - | - | - | Verify | [ ] |
| Permission | Y | - | - | - |  | [ ] |
| Pip | Y | Y | - | Y | Active | [ ] |
| ProbationConfirmation | Y | Y | - | Y | DueForReview | [ ] |
| Rbac | Y | - | - | - |  | [ ] |
| RecruitmentDashboard | Y | - | - | - |  | [ ] |
| Rejoining | Y | Y | - | - | Eligible, History | [ ] |
| Role | Y | - | - | - |  | [ ] |
| SalaryComponent | Y | Y | - | Y | Import | [ ] |
| SalaryStructure | Y | Y | - | Y | Import | [ ] |
| SalaryTemplate | Y | Y | - | Y | Assign | [ ] |
| Shift | Y | Y | - | Y |  | [ ] |
| ShortLeaveRequest | - | Y | - | Y | MyRequests, PendingApprovals, _CancelModal, _RejectModal | [ ] |
| State | Y | Y | - | Y | Import | [ ] |
| SupportTicket | Y | Y | - | Y |  | [ ] |
| TaxComputation | Y | - | - | - |  | [ ] |
| TaxDeclaration | Y | - | - | Y | CreateOrEdit, MyDeclaration | [ ] |
| TaxSlab | Y | Y | Y | - |  | [ ] |
| TeamAttendance | Y | - | - | - |  | [ ] |
| Tenant | Y | Y | - | Y |  | [ ] |
| User | Y | Y | - | Y |  | [ ] |
| WeekOff | Y | Y | - | Y |  | [ ] |
| WfhRequest | - | Y | - | Y | MyRequests, PendingApprovals, _CancelModal, _RejectModal | [ ] |
