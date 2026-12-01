using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace APP.Helpers
{
    public class EnumExtensions
    {
        public enum AppFeatureType
        {
            Dashboard = 0,
            Master = 1,
            Transaction = 2,
            Report = 3,
            Setting = 4,
            Security = 5
        }
        public enum Gender
        {
            Male = 1,
            Female = 2,
            Other = 3
        }
        public enum MaritalStatus
        {
            Married = 1,
            Unmarried = 2,
            Divorced = 3
        }
        public enum LoginStatus
        {
            Success = 1,
            Failed = 2,
            Locked = 3
        }

        public enum SalaryComponentType
        {
            Earning = 1,
            Deduction = 2
        }
        public enum HalfDayType
        {
            FirstHalf = 1,
            SecondHalf = 2
        }
        public enum PunchType
        {
            In = 1,
            Out = 2,
            BreakIn = 3,
            BreakOut = 4
        }

        public enum LeaveStatus
        {
            Pending = 1,
            Approved = 2,
            Rejected = 3,
            Cancelled = 4
        }
        public enum AnnouncementType
        {
            General = 1,
            Policy = 2,
            Holiday = 3,
            Urgent = 4,
            Achievement = 5,
            Important = 6,
        }
        public enum AnnouncementPriority
        {
            High = 1,
            Medium = 2,
        }
        public enum EventType
        {
            Meeting = 1,
            Holiday = 2,
            Training = 3,
            Celebration = 4
        }
        public enum EventParticipantStatus
        {
            Invited = 1,
            Accepted = 2,
            Declined = 3
        }

        public enum AllocationStatus
        {
            NotAllocated = 0,     // अभी assign नहीं हुआ

            Allocated = 1,        // successfully assign हो गया
            PartiallyAllocated = 2, // partially assign (multi-resource case)

            InProgress = 3,       // allocation use में है (active)

            Completed = 4,        // allocation पूरा हो गया
            Released = 5,         // allocation free कर दिया गया

            Transferred = 6,      // एक से दूसरे को transfer किया गया

            Cancelled = 7,        // allocation cancel
            Expired = 8           // time खत्म (contract / booking)
        }
        public enum CandidateStatus
        {
            Applied = 1,
            Shortlisted = 2,
            Interview = 3,
            Selected = 4,
            Rejected = 5
        }

        public enum InterviewScheduleStatus
        {

            None = 0,
            Scheduled = 1,
            Completed = 2,
            Cancelled = 3,
            Expired = 4,
        }

        public enum JobStatus
        {
            Open = 1,
            Closed = 2,
            OnHold = 3
        }

        public enum InterviewScheduleMode
        {
            Online = 1,
            Offline = 2
        }

        public enum ApprovalStatus
        {
            Draft = 0,        // अभी submit नहीं हुआ
            Pending = 1,      // approval के लिए pending

            Approved = 2,     // approve हो गया
            Rejected = 3,     // reject हो गया

            Cancelled = 4,    // user ने cancel किया
            OnHold = 5,       // temporarily hold पर

            PartiallyApproved = 6, // multi-level approval में partially approve
            ReSubmitted = 7,       // reject के बाद फिर से submit
            ReturnedToEmployee = 8 // an approver sent it back for correction - waiting on the employee, not an approver
        }

        // Mirrors Domain.Enums.EnumExtensions.RegularizationType (same numeric values).
        public enum RegularizationType
        {
            MissingIn = 1,
            MissingOut = 2,
            MissingInAndOut = 3,
            IncorrectIn = 4,
            IncorrectOut = 5,
            IncorrectInAndOut = 6,
            BiometricDeviceFailure = 7,
            AttendanceNotSynchronized = 8,
            OtherAuthorizedReason = 9
        }

        public enum EmploymentType
        {
            Unknown = 0,

            Permanent = 1,          // Full-time employee (regular)
            Contract = 2,           // Fixed अवधि का contract
            Temporary = 3,          // Short-term / temporary

            PartTime = 4,           // Part-time job
            Intern = 5,             // Internship

            Freelancer = 6,         // Project based / freelance
            Consultant = 7,         // Expert advisory role

            Trainee = 8,            // Training phase employee
            Apprentice = 9,         // सीखने के दौरान काम

            Probation = 10,         // Trial period employee

            Outsourced = 11,        // Third-party payroll
            DailyWage = 12          // Daily basis worker
        }

        public enum PaymentStatus
        {
            Pending = 1,        // Invoice created but no payment yet
            PartiallyPaid = 2,  // Some amount paid
            Paid = 3,           // Fully paid

            Failed = 4,         // Payment attempt failed (gateway/bank)
            Cancelled = 5,      // Payment cancelled by user/system

            Refunded = 6,       // Fully refunded
            PartiallyRefunded = 7, // Partial refund done

            Overdue = 8         // Payment date crossed without full payment
        }

        public enum AttendanceStatus
        {
            None = 0,

            Present = 1,
            Absent = 2,
            Leave = 3,
            Holiday = 4,
            WeekOff = 5,

            HalfDay = 6,
            Late = 7,
            EarlyExit = 8,

            WorkFromHome = 9,
            OnDuty = 10,          // Official work outside office
            MissPunch = 11,       // Forgot punch-in/out

            Overtime = 12,
            CompOff = 13,         // Compensatory Off

            PaidLeave = 14,
            UnpaidLeave = 15,

            SandwichLeave = 16,   // Leave between holidays/weekoffs

            Training = 17,
            BusinessTrip = 18
        }
        // Mirrors Domain's AttendancePolicy.LateMarkPenaltyType (int on the
        // wire in AttendancePolicyDto.LateMarkPenaltyType) - used to build
        // the dropdown on the Attendance Policy Create/Edit screens.
        public enum LateMarkPenaltyType
        {
            None = 1,
            WarningOnly = 2,
            HalfDayDeduction = 3,
            FullDayDeduction = 4
        }
        public enum FinancialYearStatus
        {
            Upcoming = 0,
            Open = 1,        // Active - transactions allowed
            Closed = 2,      // Locked - no changes allowed
            Archived = 3,    // Historical - read-only
            Frozen = 4       // Temporarily locked (audit/review)
        }
        public enum BusinessOwnershipType
        {
            Unknown = 0,

            Proprietorship = 1,        // एक व्यक्ति द्वारा चलाया गया व्यवसाय
            Partnership = 2,           // 2 या अधिक partners

            LLP = 3,                   // Limited Liability Partnership
            PrivateLimited = 4,        // Pvt Ltd Company
            PublicLimited = 5,         // Public Ltd Company

            OnePersonCompany = 6,      // OPC

            HUF = 7,                   // Hindu Undivided Family
            Cooperative = 8,           // Cooperative Society

            Trust = 9,                 // Trust
            NGO = 10,                  // Non-Profit Organization

            Government = 11            // Govt Organization
        }
        public enum BusinessCategory
        {
            Unknown = 0,

            Manufacturing = 1,     // उत्पादन करने वाली कंपनी
            Trading = 2,           // खरीद-बिक्री (Reseller / Wholesaler / Retailer)
            Service = 3,           // Service based company

            Retail = 4,            // Retail दुकान
            Wholesale = 5,         // थोक व्यापार

            Distributor = 6,       // Distributor
            Dealer = 7,            // Dealer / Channel Partner

            ECommerce = 8,         // Online business
            Exporter = 9,          // Export business
            Importer = 10,         // Import business

            Construction = 11,     // Construction / Builder
            Logistics = 12,        // Transport / Logistics

            Healthcare = 13,       // Hospital / Clinic
            Education = 14,        // School / College

            Finance = 15,          // Finance / NBFC
            ITSoftware = 16,       // IT / Software company

            Agriculture = 17,      // Farming / Agro business
            Hospitality = 18       // Hotel / Restaurant
        }
        public enum DocumentType
        {
            // Government ID Proofs

            [Display(Name = "Aadhaar Card")]
            AadhaarCard = 1,

            [Display(Name = "PAN Card")]
            PANCard = 2,

            [Display(Name = "Passport")]
            Passport = 3,

            [Display(Name = "Driving License")]
            DrivingLicense = 4,

            [Display(Name = "Voter ID")]
            VoterID = 5,


            // Employee Documents

            [Display(Name = "Resume")]
            Resume = 6,

            [Display(Name = "Offer Letter")]
            OfferLetter = 7,

            [Display(Name = "Appointment Letter")]
            AppointmentLetter = 8,

            [Display(Name = "Experience Letter")]
            ExperienceLetter = 9,

            [Display(Name = "Relieving Letter")]
            RelievingLetter = 10,

            [Display(Name = "Salary Slip")]
            SalarySlip = 11,


            // Education Documents

            [Display(Name = "Education Certificate")]
            EducationCertificate = 12,

            [Display(Name = "Degree Certificate")]
            DegreeCertificate = 13,

            [Display(Name = "10th Marksheet")]
            Marksheet10th = 14,

            [Display(Name = "12th Marksheet")]
            Marksheet12th = 15,

            [Display(Name = "Graduation Certificate")]
            GraduationCertificate = 16,

            [Display(Name = "Post Graduation Certificate")]
            PostGraduationCertificate = 17,


            // Bank Documents

            [Display(Name = "Bank Passbook")]
            BankPassbook = 18,

            [Display(Name = "Cancel Cheque")]
            CancelCheque = 19,

            [Display(Name = "Bank Statement")]
            BankStatement = 20,


            // HR & Compliance Documents

            [Display(Name = "PF Document")]
            PFDocument = 21,

            [Display(Name = "ESIC Document")]
            ESICDocument = 22,

            [Display(Name = "Medical Certificate")]
            MedicalCertificate = 23,

            [Display(Name = "Address Proof")]
            AddressProof = 24,

            [Display(Name = "Photo")]
            Photo = 25,

            [Display(Name = "Signature")]
            Signature = 26,


            // Other Documents

            [Display(Name = "Birth Certificate")]
            BirthCertificate = 27,

            [Display(Name = "Marriage Certificate")]
            MarriageCertificate = 28,

            [Display(Name = "Police Verification")]
            PoliceVerification = 29,

            [Display(Name = "Other")]
            Other = 30
        }

        public enum LeaveTransactionType
        {
            Allocate = 1,
            Credit = 2,
            Deduct = 3,
            CarryForward = 4
        }

        public enum Nationality
        {
            [Display(Name = "Indian")]
            Indian = 1,

            [Display(Name = "American")]
            American = 2,

            [Display(Name = "British")]
            British = 3,

            [Display(Name = "Canadian")]
            Canadian = 4,

            [Display(Name = "Australian")]
            Australian = 5,

            [Display(Name = "German")]
            German = 6,

            [Display(Name = "French")]
            French = 7,

            [Display(Name = "Japanese")]
            Japanese = 8,

            [Display(Name = "Chinese")]
            Chinese = 9,

            [Display(Name = "Singaporean")]
            Singaporean = 10,

            [Display(Name = "UAE")]
            UAE = 11,

            [Display(Name = "Saudi Arabian")]
            SaudiArabian = 12,

            [Display(Name = "Nepalese")]
            Nepalese = 13,

            [Display(Name = "Bangladeshi")]
            Bangladeshi = 14,

            [Display(Name = "Sri Lankan")]
            SriLankan = 15,

            [Display(Name = "Pakistani")]
            Pakistani = 16,

            [Display(Name = "Other")]
            Other = 99
        }

        public enum PassportStatus
        {
            [Display(Name = "Not Available")]
            NotAvailable = 0,

            [Display(Name = "Applied")]
            Applied = 1,

            [Display(Name = "Active")]
            Active = 2,

            [Display(Name = "Expired")]
            Expired = 3,

            [Display(Name = "Renewal in Progress")]
            RenewalInProgress = 4,

            [Display(Name = "Cancelled")]
            Cancelled = 5,

            [Display(Name = "Lost")]
            Lost = 6,

            [Display(Name = "Damaged")]
            Damaged = 7,

            [Display(Name = "Surrendered")]
            Surrendered = 8
        }
        public enum BankAccountType
        {
            Savings = 1,
            Current = 2,
            Salary = 3
        }
        public enum EmployeeDocumentType
        {
            Aadhaar = 1,
            PAN = 2,
            Passport = 3,
            DrivingLicense = 4,
            VoterId = 5,

            Resume = 6,
            ProfilePhoto = 7,
            Signature = 8,

            OfferLetter = 9,
            AppointmentLetter = 10,
            JoiningLetter = 11,
            RelievingLetter = 12,
            ExperienceLetter = 13,

            DegreeCertificate = 14,
            DiplomaCertificate = 15,
            Marksheet = 16,

            SalarySlip = 17,
            BankPassbook = 18,
            CancelledCheque = 19,

            BirthCertificate = 20,
            MarriageCertificate = 21,

            MedicalCertificate = 22,
            FitnessCertificate = 23,

            PoliceVerification = 24,
            BackgroundVerification = 25,

            PFDocument = 26,
            ESICDocument = 27,

            Other = 99
        }

        // Help & Support - ticket workflow.
        public enum TicketCategory
        {
            Technical = 1,
            HR = 2,
            Payroll = 3,
            Leave = 4,
            IT = 5,
            General = 6,
            Other = 7
        }

        public enum TicketPriority
        {
            Low = 1,
            Medium = 2,
            High = 3,
            Urgent = 4
        }

        public enum TicketStatus
        {
            Open = 1,
            InProgress = 2,
            Resolved = 3,
            Closed = 4
        }

        // Employee Onboarding - mirrors Domain.Enums.EnumExtensions exactly
        // (see Domain/Enums/EnumExtensions.cs) so the int values sent
        // to/received from the API line up on both sides.
        public enum OnboardingCaseStatus
        {
            NotStarted = 1,
            InProgress = 2,
            Completed = 3,
            OnHold = 4,
            Cancelled = 5
        }

        public enum OnboardingStageType
        {
            DocumentVerification = 1,
            WelcomeKit = 2,
            EmployeeCreation = 3,
            AssetAllocation = 4,
            JoiningChecklist = 5
        }

        public enum OnboardingChecklistItemStatus
        {
            Pending = 1,
            InProgress = 2,
            Completed = 3,
            NotApplicable = 4
        }

        // Work From Home request - mirrors Domain.Enums.EnumExtensions
        // exactly (see Domain/Enums/EnumExtensions.cs) so the int values
        // sent to/received from the API line up on both sides.
        public enum WfhRequestStatus
        {
            Pending = 1,
            Approved = 2,
            Rejected = 3,
            Cancelled = 4
        }

        // Payslip Request approval workflow - mirrors
        // Domain.Enums.EnumExtensions.PayslipRequestStatus exactly (see
        // Domain/Enums/EnumExtensions.cs) so the int values sent to/received
        // from the API line up on both sides.
        public enum PayslipRequestStatus
        {
            PendingManagerApproval = 1,
            RejectedByManager = 2,
            ApprovedByManager = 3,
            PendingFinanceAction = 4,
            PayslipGenerated = 5,
            Completed = 6,
            RejectedByFinance = 7
        }

        // On Duty request - mirrors Domain.Enums.EnumExtensions exactly (see
        // Domain/Enums/EnumExtensions.cs) so the int values sent to/received
        // from the API line up on both sides.
        public enum OnDutyRequestStatus
        {
            Pending = 1,
            Approved = 2,
            Rejected = 3,
            Cancelled = 4
        }

        // Short Leave request - mirrors Domain.Enums.EnumExtensions exactly
        // (see Domain/Enums/EnumExtensions.cs) so the int values sent
        // to/received from the API line up on both sides.
        public enum ShortLeaveRequestStatus
        {
            Pending = 1,
            Approved = 2,
            Rejected = 3,
            Cancelled = 4
        }

        // Comp Off candidate - mirrors Domain.Enums.EnumExtensions exactly
        // (see Domain/Enums/EnumExtensions.cs) so the int values sent
        // to/received from the API line up on both sides. Candidates are
        // system-created by a background job (never a user action); HR
        // reviews each one via CompOffController.
        public enum CompOffCandidateStatus
        {
            PendingReview = 1,
            Approved = 2,
            Rejected = 3
        }

        // Leave Policy Engine (foundational phase) - mirrors
        // Domain.Enums.EnumExtensions exactly (see
        // Domain/Enums/EnumExtensions.cs) so the int values sent to/received
        // from the API line up on both sides.
        public enum LeaveAccrualFrequency
        {
            None = 1,
            Monthly = 2,
            Quarterly = 3,
            Yearly = 4
        }

        // Leave Policy Engine (foundational phase) - restricts a LeaveType
        // to a specific gender ("All" being the common case). Mirrors
        // Domain.Enums.EnumExtensions exactly.
        public enum LeaveApplicableGender
        {
            All = 1,
            Male = 2,
            Female = 3
        }

        // Probation Confirmation (Maker-Checker) - Phase 1 of the
        // "Probation & Confirmation" module. Mirrors
        // Domain.Enums.EnumExtensions.ProbationConfirmationStatus exactly
        // (see Domain/Enums/EnumExtensions.cs) so the int values sent
        // to/received from the API line up on both sides.
        public enum ProbationConfirmationStatus
        {
            PendingChecker = 1,
            Approved = 2,
            Rejected = 3
        }

        // The Maker's proposed outcome for an employee's probation review -
        // mirrors Domain.Enums.EnumExtensions.ProbationRecommendation
        // exactly.
        public enum ProbationRecommendation
        {
            Confirm = 1,
            Extend = 2,
            PlaceOnPIP = 3,
            Terminate = 4
        }

        // Taxation Module - mirrors Domain.Enums.EnumExtensions.TaxRegime
        // exactly.
        public enum TaxRegime
        {
            Old = 1,
            New = 2
        }

        // Taxation Module - mirrors
        // Domain.Enums.EnumExtensions.TaxDeclarationStatus exactly.
        public enum TaxDeclarationStatus
        {
            Draft = 1,
            Submitted = 2,
            Verified = 3,
            Rejected = 4
        }

        // Performance Improvement Plan (PIP) - Phase 2 of the "Probation &
        // Confirmation" module. Mirrors
        // Domain.Enums.EnumExtensions.PipOutcomeStatus exactly. Applies to
        // the FINAL OUTCOME RESOLUTION maker-checker gate only (PIP
        // creation itself has no maker-checker gate).
        public enum PipOutcomeStatus
        {
            PendingChecker = 1,
            Approved = 2,
            Rejected = 3
        }

        // The PIP's live/proposed final outcome - mirrors
        // Domain.Enums.EnumExtensions.PipFinalOutcome exactly.
        public enum PipFinalOutcome
        {
            InProgress = 1,
            Successful = 2,
            Unsuccessful = 3
        }

        // Employee Transfer - Phase 3 of the "Probation & Confirmation"
        // (Employee Lifecycle) module. Mirrors Domain.Enums.EnumExtensions
        // exactly (see Domain/Enums/EnumExtensions.cs) so the int values
        // sent to/received from the API line up on both sides. Maker-Checker
        // workflow - identical shape to ProbationConfirmationStatus/
        // PipOutcomeStatus.
        public enum TransferStatus
        {
            PendingChecker = 1,
            Approved = 2,
            Rejected = 3
        }

        // Employee Feedback - Phase 4 of the "Probation & Confirmation"
        // (Employee Lifecycle) module. Mirrors Domain.Enums.EnumExtensions
        // exactly (see Domain/Enums/EnumExtensions.cs) so the int values
        // sent to/received from the API line up on both sides. NO
        // maker-checker workflow - plain CRUD.
        public enum FeedbackCategory
        {
            General = 1,
            Performance = 2,
            Behavioral = 3,
            Skill = 4,
            Attendance = 5,
            Other = 6
        }

        // ================= LOAN & ADVANCE (Phase 11) =================
        // Mirror Domain.Enums.EnumExtensions' equivalents exactly (see
        // Domain/Enums/EnumExtensions.cs) so the int values sent to/
        // received from the API line up on both sides.
        public enum LoanStatus
        {
            Draft = 1,
            Submitted = 2,
            PendingApproval = 3,
            Approved = 4,
            Rejected = 5,
            Disbursed = 6,
            Active = 7,
            PreClosureRequested = 8,
            SettlementPending = 9,
            Closed = 10,
            Foreclosed = 11,
            Cancelled = 12
        }

        public enum AdvanceStatus
        {
            Draft = 1,
            Submitted = 2,
            PendingApproval = 3,
            Approved = 4,
            Rejected = 5,
            Disbursed = 6,
            Recovered = 7,
            Settled = 8,
            Cancelled = 9
        }

        public enum LoanInterestMethod
        {
            Reducing = 1,
            Flat = 2
        }

        public enum LoanApprovalDecision
        {
            Approved = 1,
            Rejected = 2
        }

        public enum LoanDisbursementMode
        {
            BankTransfer = 1,
            Cheque = 2,
            PayrollCredit = 3
        }

        public enum LoanInstallmentStatus
        {
            Pending = 1,
            Recovered = 2,
            Skipped = 3,
            Waived = 4,
            Cancelled = 5
        }

        public enum LoanClosureReason
        {
            FullyRecovered = 1,
            PreClosed = 2,
            SettledOnExit = 3,
            WrittenOff = 4
        }

        public enum LoanApproverType
        {
            ReportingManager = 1,
            SpecificRole = 2,
            SpecificUser = 3
        }

        // NOTE: WeekOffPatternType intentionally does NOT live here.
        // WeekOffDto.PatternType is typed as Domain.Enums.EnumExtensions.WeekOffPatternType
        // (via `using static Domain.Enums.EnumExtensions;` in WeekOffDto.cs).
        // A duplicate enum of the same name was added here by mistake, which made
        // bare `EnumExtensions.WeekOffPatternType` in WeekOff/Index.cshtml and
        // WeekOff/Details.cshtml resolve to THIS class instead of Domain's, causing
        // CS0019 ("cannot be applied to operands of type ... and ...") when compared
        // against Model.PatternType. Do not re-add it here - reference
        // Domain.Enums.EnumExtensions.WeekOffPatternType (fully qualified, or via
        // `using static Domain.Enums.EnumExtensions;`) from views instead.
    }

    public static class EnumHelper
    {
        /// <summary>
        /// Get dropdown list for any enum
        /// </summary>
        public static List<SelectListItem> GetEnumList<TEnum>() where TEnum : Enum
        {
            return Enum.GetValues(typeof(TEnum))
                       .Cast<TEnum>()
                       .Select(x => new SelectListItem
                       {
                           Text = x.ToString(),
                           Value = Convert.ToInt32(x).ToString()
                       })
                       .ToList();
        }

        /// <summary>
        /// Get enum name by value
        /// </summary>
        public static string GetEnumName<TEnum>(int value) where TEnum : Enum
        {
            return Enum.IsDefined(typeof(TEnum), value)
                ? Enum.GetName(typeof(TEnum), value)
                : "Unknown";
        }

        /// <summary>
        /// Convert int/string to enum
        /// </summary>
        public static TEnum GetEnumValue<TEnum>(object value) where TEnum : struct, Enum
        {
            if (Enum.TryParse(value.ToString(), true, out TEnum result))
            {
                return result;
            }

            return default;
        }

        /// <summary>
        /// Check enum value exists
        /// </summary>
        public static bool IsValidEnum<TEnum>(object value) where TEnum : Enum
        {
            return Enum.TryParse(typeof(TEnum), value.ToString(), true, out _);
        }

        /// <summary>
        /// Get all enum values
        /// </summary>
        public static List<TEnum> GetEnumValues<TEnum>() where TEnum : Enum
        {
            return Enum.GetValues(typeof(TEnum))
                       .Cast<TEnum>()
                       .ToList();
        }

        /// <summary>
        /// Get dictionary of enum
        /// </summary>
        public static Dictionary<int, string> GetEnumDictionary<TEnum>() where TEnum : Enum
        {
            return Enum.GetValues(typeof(TEnum))
                       .Cast<TEnum>()
                       .ToDictionary(
                           x => Convert.ToInt32(x),
                           x => x.ToString()
                       );
        }
    }
}
