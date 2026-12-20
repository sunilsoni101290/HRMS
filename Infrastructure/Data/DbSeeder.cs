using Domain.Entities;
using Domain.Helper;
using Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using static Domain.Enums.EnumExtensions;

namespace Infrastructure.Data
{
    public class DbSeeder
    {
        public static async Task SeedAsync(ApplicationDbContext context)
        {
            if (context == null)
                return;

            // =====================================================
            // DATABASE CONNECTION VALIDATION
            // =====================================================

            try
            {
                // Direct SQL Server connection test
                await context.Database.OpenConnectionAsync();

                // Connection successful
                Console.WriteLine(
                    "PROSAEC HRMS: SQL Server connection successful.");

                await context.Database.CloseConnectionAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    "PROSAEC HRMS: SQL Server connection failed.");

                Console.WriteLine(ex.ToString());

                throw new InvalidOperationException(
                    "PROSAEC HRMS API startup failed. " +
                    "Unable to connect to SQL Server. " +
                    "Please verify SQL Server address, database name, " +
                    "credentials, firewall and SSL certificate configuration.",
                    ex);
            }

            // Apply pending migrations only.
            //await context.Database.MigrateAsync();

            // =========================
            // 1. COUNTRY
            // =========================
            if (!context.Countries.Any())
            {
                var country = new Country
                {
                    Id = IDManager.GetNewId(new Country()),
                    Name = "India",
                    Code = "IN",
                    PhoneCode = "+91",
                    IsActive = true,
                    CreatedBy = "System"
                };

                await context.Countries.AddAsync(country);
                await context.SaveChangesAsync();
            }

            // 2. Location IDs लो
            var countryId = await context.Countries
                .Where(x => x.Code == "IN")
                .Select(x => x.Id)
                .FirstOrDefaultAsync();

            if (string.IsNullOrEmpty(countryId))
            {
                throw new Exception("Country not found");
            }

            // =========================
            // 2. STATE
            // =========================
            if (!context.States.Any())
            {
                var states = new List<State>
                {
                    new State { Id ="BUILTIN_STATE_ANDHRA_PRADESH", Name = "ANDHRA PRADESH", Code = "AP", GSTStateCode = "37", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_ARUNACHAL_PRADESH", Name = "ARUNACHAL PRADESH", Code = "AR", GSTStateCode = "12", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_ASSAM", Name = "ASSAM", Code = "AS", GSTStateCode = "18", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_BIHAR", Name = "BIHAR", Code = "BR", GSTStateCode = "10", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_CHHATTISGARH", Name = "CHHATTISGARH", Code = "CG", GSTStateCode = "22", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_GOA", Name = "GOA", Code = "GA", GSTStateCode = "30", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_GUJARAT", Name = "GUJARAT", Code = "GJ", GSTStateCode = "24", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_HARYANA", Name = "HARYANA", Code = "HR", GSTStateCode = "06", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_HIMACHAL_PRADESH", Name = "HIMACHAL PRADESH", Code = "HP", GSTStateCode = "02", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_JHARKHAND", Name = "JHARKHAND", Code = "JH", GSTStateCode = "20", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_KARNATAKA", Name = "KARNATAKA", Code = "KA", GSTStateCode = "29", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_KERALA", Name = "KERALA", Code = "KL", GSTStateCode = "32", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_MADHYA_PRADESH", Name = "MADHYA PRADESH", Code = "MP", GSTStateCode = "23", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_MAHARASHTRA", Name = "MAHARASHTRA", Code = "MH", GSTStateCode = "27", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_MANIPUR", Name = "MANIPUR", Code = "MN", GSTStateCode = "14", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_MEGHALAYA", Name = "MEGHALAYA", Code = "ML", GSTStateCode = "17", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_MIZORAM", Name = "MIZORAM", Code = "MZ", GSTStateCode = "15", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_NAGALAND", Name = "NAGALAND", Code = "NL", GSTStateCode = "13", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_ODISHA", Name = "ODISHA", Code = "OD", GSTStateCode = "21", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_PUNJAB", Name = "PUNJAB", Code = "PB", GSTStateCode = "03", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_RAJASTHAN", Name = "RAJASTHAN", Code = "RJ", GSTStateCode = "08", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_SIKKIM", Name = "SIKKIM", Code = "SK", GSTStateCode = "11", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_TAMIL_NADU", Name = "TAMIL NADU", Code = "TN", GSTStateCode = "33", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_TELANGANA", Name = "TELANGANA", Code = "TS", GSTStateCode = "36", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_TRIPURA", Name = "TRIPURA", Code = "TR", GSTStateCode = "16", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_UTTAR_PRADESH", Name = "UTTAR PRADESH", Code = "UP", GSTStateCode = "09", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_UTTARAKHAND", Name = "UTTARAKHAND", Code = "UK", GSTStateCode = "05", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_WEST_BENGAL", Name = "WEST BENGAL", Code = "WB", GSTStateCode = "19", CountryId = countryId, IsActive = true, CreatedBy = "System" },

                    // 🔹 UNION TERRITORIES
                    new State { Id ="BUILTIN_STATE_ANDAMAN_AND_NICOBAR_ISLANDS", Name = "ANDAMAN AND NICOBAR ISLANDS", Code = "AN", GSTStateCode = "35", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_CHANDIGARH", Name = "CHANDIGARH", Code = "CH", GSTStateCode = "04", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_DADRA_AND_NAGAR_HAVELI_AND_DAMAN_AND_DIU", Name = "DADRA AND NAGAR HAVELI AND DAMAN AND DIU", Code = "DN", GSTStateCode = "26", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_DELHI", Name = "DELHI", Code = "DL", GSTStateCode = "07", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_JAMMU_AND_KASHMIR", Name = "JAMMU AND KASHMIR", Code = "JK", GSTStateCode = "01", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_LADAKH", Name = "LADAKH", Code = "LA", GSTStateCode = "38", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_LAKSHADWEEP", Name = "LAKSHADWEEP", Code = "LD", GSTStateCode = "31", CountryId = countryId, IsActive = true, CreatedBy = "System" },
                    new State { Id ="BUILTIN_STATE_PUDUCHERRY", Name = "PUDUCHERRY", Code = "PY", GSTStateCode = "34", CountryId = countryId, IsActive = true, CreatedBy = "System" }
                };

                // Insert
                await context.States.AddRangeAsync(states);
                await context.SaveChangesAsync();
            }

            var stateId = await context.States
                    .Where(x => x.Code == "MH")
                    .Select(x => x.Id)
                    .FirstOrDefaultAsync();

            if (string.IsNullOrEmpty(stateId))
            {
                throw new Exception("State not found");
            }
            
            // =========================
            // 3. CITY
            // =========================
            if (!context.Cities.Any())
            {
                var cities = new City
                {
                    Id = IDManager.GetNewId(new City()),
                    Name = "Mumbai",
                    StateId = stateId,
                    IsActive = true,
                    CreatedBy = "System"
                };

                await context.Cities.AddAsync(cities);
                await context.SaveChangesAsync();
            }

            var cityId = await context.Cities
                    .Select(x => x.Id)
                    .FirstOrDefaultAsync();

            if (string.IsNullOrEmpty(cityId))
                throw new Exception("City not found.");

            // =========================
            // 4. TENANT
            // =========================
            if (!context.Tenants.Any())
            {
                var tenant = new Tenant
                {

                    Id = IDManager.GetNewId(new Tenant()),
                    Name = "Default Tenant",
                    Code = "T001",

                    Domain = "localhost",
                    SubDomain = "default",

                    Email = "admin@default.com",
                    Phone = "9999999999",

                    Address = "Default Address",
                    Pincode = "400001",

                    CountryId = countryId,
                    StateId = stateId,
                    CityId = cityId,

                    SubscriptionStartDate = DateTime.UtcNow,
                    SubscriptionEndDate = DateTime.UtcNow.AddYears(1),

                    WebsiteUrl = "https://default.com",
                    CreatedBy = "System"
                };

                await context.Tenants.AddAsync(tenant);
                await context.SaveChangesAsync();
            }

            // 1. Tenant लो (mandatory)
            var tenantId = await context.Tenants
                .Select(x => x.Id)
                .FirstOrDefaultAsync();

            if (string.IsNullOrEmpty(tenantId))
            {
                throw new Exception("Tenant not found");
            }

            await AppFeatureSeeder.SeedAsync(context,tenantId);

            // Idempotent: adds new module menus + rectifies existing ones on every startup
            await AppFeatureSeeder.ReconcileModulesAsync(context, tenantId);
            //await AppFeatureSeeder.SeedTenantFeatureAsync(context);


            // =========================
            // 5. COMPANY
            // =========================
            if (!context.Companies.Any())
            {
                // 3. Company बनाओ
                var company = new Company
                {

                    Id = IDManager.GetNewId(new Company()),
                    Name = "Prosaec Total Pvt Ltd",
                    Code = "PROSAEC_TOTAL",

                    GSTNumber = "",
                    PANNumber = "",
                    CINNumber = "",

                    Email = "sales@prosaectotal.com",
                    Phone = "9000000000",
                    AlternatePhone = "",

                    Address = "Mumbai, Maharashtra",
                    Pincode = "400093",

                    OwnershipType = BusinessOwnershipType.PrivateLimited,
                    BusinessCategory = BusinessCategory.Engineering,

                    TenantId = tenantId,

                    CountryId = countryId,
                    StateId = stateId,
                    CityId = cityId,

                    IncorporationDate = new DateTime(2024, 01, 01),

                    WebsiteUrl = "https://www.prosaectotal.com/",
                    CreatedBy = "System"
                };

                await context.Companies.AddAsync(company);
                await context.SaveChangesAsync();
            }

            var companyId = context.Companies.First().Id;

            // =========================
            // 7. FINANCIAL YEAR
            // =========================
            if (!context.FinancialYears.Any())
            {
                var start = new DateTime(DateTime.UtcNow.Year, 4, 1);
                var end = start.AddYears(1).AddDays(-1);

                var fy = new FinancialYear
                {

                    Id = IDManager.GetNewId(new FinancialYear()),
                    Name = $"{start.Year}-{end.Year}",
                    Code = $"FY{start:yy}-{end:yy}",

                    StartDate = new DateTime(2025, 04, 01),
                    EndDate = new DateTime(2026, 03, 31),

                    Status = FinancialYearStatus.Open,
                    IsCurrent = true,

                    TenantId = tenantId,
                    CompanyId = companyId,
                    CreatedBy = "System"
                };

                await context.FinancialYears.AddAsync(fy);
                await context.SaveChangesAsync();
            }

            // =========================
            // 8. DEPARTMENTS
            // =========================
            if (!context.Departments.Any())
            {
                // Root Departments
                var hr = new Department
                {
                    Id = IDManager.GetNewId(new Department()),
                    Name = "Human Resource",
                    Code = "HR",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    CreatedBy = "System"
                };

                var it = new Department
                {
                    Id = IDManager.GetNewId(new Department()),
                    Name = "Information Technology",
                    Code = "IT",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    CreatedBy = "System"
                };

                // Child Department
                var recruitment = new Department
                {
                    Id = IDManager.GetNewId(new Department()),
                    Name = "Recruitment",
                    Code = "HR-REC",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    ParentDepartmentId = hr.Id,
                    CreatedBy = "System"
                };

                await context.Departments.AddRangeAsync(hr, it, recruitment);
                await context.SaveChangesAsync();
            }

            // =========================
            // 9. DESIGNATIONS
            // =========================
            if (!context.Designations.Any())
            {
                var hrDept = await context.Departments
                    .FirstOrDefaultAsync(x => x.Code == "HR");

                var itDept = await context.Departments
                    .FirstOrDefaultAsync(x => x.Code == "IT");

                if (hrDept == null || itDept == null)
                    throw new Exception("Departments not found");

                // Top Level
                var ceo = new Designation
                {
                    Id = IDManager.GetNewId(new Designation()),
                    Name = "CEO",
                    Code = "CEO",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    DepartmentId = hrDept.Id,
                    Level = 1,
                    MinSalary = 200000,
                    CreatedBy = "System"
                };

                // HR Hierarchy
                var hrManager = new Designation
                {
                    Id = IDManager.GetNewId(new Designation()),
                    Name = "HR Manager",
                    Code = "HR-MGR",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    DepartmentId = hrDept.Id,
                    ParentDesignationId = ceo.Id,
                    Level = 2,
                    MinSalary = 80000,
                    CreatedBy = "System"
                };

                var hrExecutive = new Designation
                {
                    Id = IDManager.GetNewId(new Designation()),
                    Name = "HR Executive",
                    Code = "HR-EXEC",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    DepartmentId = hrDept.Id,
                    ParentDesignationId = hrManager.Id,
                    Level = 3,
                    MinSalary = 30000,
                    CreatedBy = "System"
                };

                // IT Hierarchy
                var itManager = new Designation
                {
                    Id = IDManager.GetNewId(new Designation()),
                    Name = "IT Manager",
                    Code = "IT-MGR",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    DepartmentId = itDept.Id,
                    ParentDesignationId = ceo.Id,
                    Level = 2,
                    MinSalary = 90000,
                    CreatedBy = "System"
                };

                var developer = new Designation
                {
                    Id = IDManager.GetNewId(new Designation()),
                    Name = "Software Developer",
                    Code = "DEV",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    DepartmentId = itDept.Id,
                    ParentDesignationId = itManager.Id,
                    Level = 3,
                    MinSalary = 40000,
                    CreatedBy = "System"
                };

                // System Configurator sits alongside the CEO at the top of
                // the org - they own application/master-data configuration,
                // independent of the HR reporting hierarchy.
                var systemConfigurator = new Designation
                {
                    Id = IDManager.GetNewId(new Designation()),
                    Name = "System Configurator",
                    Code = "SYS-CFG",
                    TenantId = tenantId,
                    CompanyId = companyId,
                    DepartmentId = itDept.Id,
                    Level = 1,
                    MinSalary = 90000,
                    CreatedBy = "System"
                };

                await context.Designations.AddRangeAsync(
                    ceo, hrManager, hrExecutive, itManager, developer, systemConfigurator
                );

                await context.SaveChangesAsync();
            }

            // =========================
            // LEAVE TYPES (Leave Policy Engine foundation)
            // =========================
            // Seeds the two LeaveType rows the later Comp Off and Restricted
            // Holiday features depend on. Idempotent per-row (checked by
            // Name, matching the upsert-by-name convention already used for
            // other seed blocks in this method), and placed BEFORE the
            // Shifts early-return below so it also runs - and can still
            // insert any still-missing row - on every subsequent app
            // startup against an already-seeded database, not just on a
            // brand-new install.
            //
            // Later agents: look these rows up by Name ("Comp Off" /
            // "Restricted Holiday") via context.LeaveTypes, exactly like
            // this block does, e.g.:
            //   await context.LeaveTypes.FirstOrDefaultAsync(x => x.Name == "Comp Off");
            if (!await context.LeaveTypes.AnyAsync(x => x.Name == "Comp Off"))
            {
                var compOff = new LeaveType
                {
                    Id = IDManager.GetNewId(new LeaveType()),
                    Name = "Comp Off",

                    // 0 = no fixed annual cap since Comp Off is earned (via
                    // the Comp Off feature crediting it directly), not
                    // allocated up front like Casual/Sick/Earned Leave.
                    MaxDaysPerYear = 0,
                    IsPaid = true,

                    AllowCarryForward = false,
                    MaxCarryForwardDays = null,
                    AllowHalfDay = false,

                    MinServiceDaysRequired = 0,
                    AccrualFrequency = LeaveAccrualFrequency.None,
                    AccrualDaysPerCycle = 0,
                    IsEncashable = false,
                    MaxEncashableDays = null,
                    ApplicableGender = LeaveApplicableGender.All,
                    IsRestrictedHolidayType = false,

                    TenantId = tenantId,
                    CreatedBy = "System"
                };

                await context.LeaveTypes.AddAsync(compOff);
                await context.SaveChangesAsync();
            }

            if (!await context.LeaveTypes.AnyAsync(x => x.Name == "Restricted Holiday"))
            {
                var restrictedHoliday = new LeaveType
                {
                    Id = IDManager.GetNewId(new LeaveType()),
                    Name = "Restricted Holiday",

                    // Sensible default allowance - HR can edit it later via
                    // the LeaveType CRUD screen.
                    MaxDaysPerYear = 2,
                    IsPaid = true,

                    AllowCarryForward = false,
                    MaxCarryForwardDays = null,
                    AllowHalfDay = false,

                    MinServiceDaysRequired = 0,
                    AccrualFrequency = LeaveAccrualFrequency.None,
                    AccrualDaysPerCycle = 0,
                    IsEncashable = false,
                    MaxEncashableDays = null,
                    ApplicableGender = LeaveApplicableGender.All,
                    IsRestrictedHolidayType = true,

                    TenantId = tenantId,
                    CreatedBy = "System"
                };

                await context.LeaveTypes.AddAsync(restrictedHoliday);
                await context.SaveChangesAsync();
            }

            #region Shift

            if (await context.Shifts.AnyAsync())
                return;

            var shift = new Shift
            {
                // BaseEntity
                Id = IDManager.GetNewId(new Shift()),
                TenantId = tenantId,
                IsActive = true,
                IsDeleted = false,
                CreatedBy = "System",
                CreatedOn = DateTime.UtcNow,

                // Shift
                Name = "General Shift",
                StartTime = new TimeSpan(9, 0, 0),      // 09:00 AM
                EndTime = new TimeSpan(18, 0, 0),       // 06:00 PM

                GraceInMinutes = 15,
                GraceOutMinutes = 15,

                // Attendance Rules
                HalfDayMinutes = 240,                   // 4 Hours
                FullDayMinutes = 480,                   // 8 Hours

                MinimumWorkingMinutes = 480,            // 8 Hours
                MaximumWorkingMinutes = 600,            // 10 Hours

                IsNightShift = false,
                IsDefaultShift = true
            };

            await context.Shifts.AddAsync(shift);
            await context.SaveChangesAsync();

            #endregion

            
            // =========================
            // 13. ROLE
            // =========================
            if (!context.Roles.Any())
            {
                var roles = new List<Role>
                {
                    new Role
                    {
                        Id = IDManager.GetNewId(new Role()),
                        Name = "Admin",
                        Code = ConstantHelper.SUPER_ADMIN,
                        TenantId = tenantId,
                        Description = "Full system access",
                        CreatedBy="System"
                    },
                    // Manages application/master-data configuration (roles,
                    // app features, org structure, salary components, etc.)
                    // - granted every permission alongside Admin, see
                    // ReconcilePermissionsAsync below.
                    new Role
                    {
                        Id = IDManager.GetNewId(new Role()),
                        Name = "System Configurator",
                        Code = ConstantHelper.SYSTEM_CONFIGURATOR,
                        TenantId = tenantId,
                        Description = "Manages application configuration and master data",
                        CreatedBy="System"
                    },
                    new Role
                    {
                        Id = IDManager.GetNewId(new Role()),
                        Name = "HR Manager",
                        Code = ConstantHelper.HR_MANAGER,
                        TenantId = tenantId,
                        CreatedBy="System"
                    },
                    new Role
                    {
                        Id = IDManager.GetNewId(new Role()),
                        Name = "Employee",
                        Code = ConstantHelper.EMPLOYEE,
                        TenantId = tenantId,
                        CreatedBy="System"
                    },
                    new Role
                    {
                        Id = IDManager.GetNewId(new Role()),
                        Name = "Finance Manager",
                        Code = ConstantHelper.FINANCE_MANAGER,
                        TenantId = tenantId,
                        CreatedBy="System"
                    },
                    new Role
                    {
                        Id = IDManager.GetNewId(new Role()),
                        Name = "Manager",
                        Code = ConstantHelper.MANAGER,
                        TenantId = tenantId,
                        CreatedBy="System"
                    }
                };

                await context.Roles.AddRangeAsync(roles);
                await context.SaveChangesAsync();
            }

            //await AppFeatureSeeder.SeedRoleFeatureAsync(context);

            // =========================
            // 11. USERS (production defaults)
            // =========================
            // Exactly 2 login accounts are seeded, one per default
            // employee: Admin and System Configurator.
            //
            // ⚠️ DEPLOYMENT: change both default passwords immediately
            // after first login - these are placeholder credentials only.
            if (!context.Users.Any())
            {
                //var adminEmp = await context.Employees.FirstOrDefaultAsync(x => x.EmployeeCode == "EMP001");
                //var sysCfgEmp = await context.Employees.FirstOrDefaultAsync(x => x.EmployeeCode == "EMP002");

                //if (adminEmp == null || sysCfgEmp == null)
                //    throw new Exception("Default employees not found");

                var users = new List<User>
                {
                    new User
                    {
                        Id = IDManager.GetNewId(new User()),
                        Username = "admin",
                        Email = "admin@yourcompany.com",
                        PhoneNumber = "9000000001",

                        PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),

                        EmployeeId = null,

                        EmailConfirmed = true,
                        PhoneConfirmed = true,

                        TenantId = tenantId,
                        CompanyId = companyId,
                        BranchId = null,

                        IsLocked = false,
                        AccessFailedCount = 0,

                        LastLoginIP = "Unknown",

                        CreatedBy = "System"
                    },
                    new User
                    {
                        Id = IDManager.GetNewId(new User()),
                        Username = "sysconfig",
                        Email = "sysconfig@yourcompany.com",
                        PhoneNumber = "9000000002",

                        PasswordHash = BCrypt.Net.BCrypt.HashPassword("SysConfig@123"),

                        EmployeeId = null,

                        EmailConfirmed = true,
                        PhoneConfirmed = true,

                        TenantId = tenantId,
                        CompanyId = companyId,
                        BranchId = null,

                        IsLocked = false,
                        AccessFailedCount = 0,

                        LastLoginIP = "Unknown",

                        CreatedBy = "System"
                    }
                };

                await context.Users.AddRangeAsync(users);
                await context.SaveChangesAsync();
            }

            if (!context.UserRoles.Any())
            {
                var adminUser = await context.Users.FirstOrDefaultAsync(x => x.Username == "admin");
                var sysCfgUser = await context.Users.FirstOrDefaultAsync(x => x.Username == "sysconfig");

                var adminRole = await context.Roles.FirstOrDefaultAsync(x => x.Code == ConstantHelper.SUPER_ADMIN);
                var sysCfgRole = await context.Roles.FirstOrDefaultAsync(x => x.Code == ConstantHelper.SYSTEM_CONFIGURATOR);

                if (adminUser == null || sysCfgUser == null || adminRole == null || sysCfgRole == null)
                    throw new Exception("Default users or roles not found");

                var userRoles = new List<UserRole>
                {
                    new UserRole
                    {
                        Id = IDManager.GetNewId(new UserRole()),
                        UserId = adminUser.Id,
                        RoleId = adminRole.Id,
                        CreatedBy = "System"
                    },
                    new UserRole
                    {
                        Id = IDManager.GetNewId(new UserRole()),
                        UserId = sysCfgUser.Id,
                        RoleId = sysCfgRole.Id,
                        CreatedBy = "System"
                    }
                };

                await context.UserRoles.AddRangeAsync(userRoles);
                await context.SaveChangesAsync();
            }

        }

        public static string GetNextCodeSequence(ApplicationDbContext _context, string module)
        {
            string fyrCode = string.Empty;
            if (_context.FinancialYears.Any())
            {
                fyrCode = _context.FinancialYears.First().Name;
            }
             
            using var transaction = _context.Database.BeginTransaction();

            var sequence = _context.SequenceMasters
                .FirstOrDefault(x => x.Prefix == module);

            if (sequence == null)
            {
                sequence = new SequenceMaster
                {
                    
                    Prefix = module,
                    CurrentNumber = 0,
                    CreatedBy = "System",
                    CreatedOn = DateTime.UtcNow
                };
                _context.SequenceMasters.Add(sequence);
            }

            sequence.CurrentNumber += 1;

            _context.SaveChanges();
            transaction.Commit();

            return $"{module}{sequence.CurrentNumber:D5}";
        }
    }

    public static class AppFeatureSeeder
    {
        public static async Task SeedAsync(
            ApplicationDbContext context,
            string tenantId)
        {
            if (context.AppFeatures.Any())
                return;

            var features = new List<AppFeature>();

            // =====================================================
            // 🔧 COMMON HELPER
            // =====================================================

            AppFeature Add(
                string name,
                string code,
                string module,
                string controller,
                string action,
                string? parentId = null,
                string? icon = null,
                AppFeatureType? category = null,
                int order = 0,
                bool isMenu = true,
                bool isVisible = true,
                bool canView = true,
                bool canAdd = false,
                bool canEdit = false,
                bool canDelete = false,
                bool canApprove = false,
                bool canExport = false,
                bool canPrint = false)
            {
                var feature = new AppFeature
                {
                    Id = IDManager.GetNewId(new AppFeature()),

                    Name = name,
                    Code = code,
                    Module = module,

                    AppFeatureType = category,

                    ControllerName = controller,
                    ActionName = action,

                    ParentFeatureId = parentId,

                    Icon = icon,

                    DisplayOrder = order,

                    TenantId = tenantId,

                    IsMenu = isMenu,
                    IsVisible = isVisible,
                    IsActive = true,

                    CanView = canView,
                    CanAdd = canAdd,
                    CanEdit = canEdit,
                    CanDelete = canDelete,
                    CanApprove = canApprove,
                    CanExport = canExport,
                    CanPrint = canPrint,

                    CreatedBy = "System",
                    CreatedOn = DateTime.UtcNow
                };

                features.Add(feature);

                return feature;
            }

            // =====================================================
            // DASHBOARD
            // =====================================================

            Add(
                "Dashboard",
                AppFeatureConstants.DASHBOARD,
                AppFeatureConstants.HRMS,
                AppFeatureConstants.DASHBOARD_CONTROLLER,
                AppFeatureConstants.DASHBOARD_ACTION,
                icon: "bi bi-grid-fill",
                category: AppFeatureType.Dashboard,
                order: 1);

            // =====================================================
            // MASTER
            // =====================================================

            var master = Add(
                "Master",
                AppFeatureConstants.MASTER,
                AppFeatureConstants.HRMS,
                "",
                "",
                icon: "bi bi-database-fill",
                category: AppFeatureType.Master,
                order: 10);

            Add("Country", AppFeatureConstants.COUNTRY, AppFeatureConstants.HRMS,
                AppFeatureConstants.COUNTRY_CONTROLLER,
                AppFeatureConstants.COUNTRY_ACTION,
                master.Id,
                "bi bi-globe",
                AppFeatureType.Master,
                11, canAdd: true, canEdit: true, canDelete: true);

            Add("State", AppFeatureConstants.STATE, AppFeatureConstants.HRMS,
                AppFeatureConstants.STATE_CONTROLLER,
                AppFeatureConstants.STATE_ACTION,
                master.Id,
                "bi bi-map",
                AppFeatureType.Master,
                12, canAdd: true, canEdit: true, canDelete: true);

            Add("City", AppFeatureConstants.CITY, AppFeatureConstants.HRMS,
                AppFeatureConstants.CITY_CONTROLLER,
                AppFeatureConstants.CITY_ACTION,
                master.Id,
                "bi bi-building",
                AppFeatureType.Master,
                13, canAdd: true, canEdit: true, canDelete: true);

            Add("Holiday Group", AppFeatureConstants.HOLIDAY_GROUP, AppFeatureConstants.HRMS,
                AppFeatureConstants.HOLIDAY_GROUP_CONTROLLER,
                AppFeatureConstants.HOLIDAY_GROUP_ACTION,
                master.Id,
                "bi bi-calendar-week",
                AppFeatureType.Master,
                14, canAdd: true, canEdit: true);

            Add("Week Off", AppFeatureConstants.WEEKOFF, AppFeatureConstants.HRMS,
                AppFeatureConstants.WEEKOFF_CONTROLLER,
                AppFeatureConstants.WEEKOFF_ACTION,
                master.Id,
                "bi bi-calendar-event",
                AppFeatureType.Master,
                15, canAdd: true, canEdit: true);

            Add("Financial Year", AppFeatureConstants.FINANCIAL_YEAR, AppFeatureConstants.HRMS,
                AppFeatureConstants.FINANCIAL_YEAR_CONTROLLER,
                AppFeatureConstants.FINANCIAL_YEAR_ACTION,
                master.Id,
                "bi bi-calendar-range",
                AppFeatureType.Master,
                16, canAdd: true, canEdit: true);

            // =====================================================
            // SECURITY
            // =====================================================

            var security = Add(
                "Security",
                AppFeatureConstants.SECURITY,
                AppFeatureConstants.HRMS,
                "",
                "",
                icon: "bi bi-shield-lock-fill",
                category: AppFeatureType.Security,
                order: 20);

            Add("Role", AppFeatureConstants.ROLE, AppFeatureConstants.HRMS,
                AppFeatureConstants.ROLE_CONTROLLER,
                AppFeatureConstants.ROLE_ACTION,
                security.Id,
                "bi bi-person-gear",
                AppFeatureType.Security,
                21, canAdd: true, canEdit: true, canDelete: true);

            Add("User", AppFeatureConstants.USER, AppFeatureConstants.HRMS,
                AppFeatureConstants.USER_CONTROLLER,
                AppFeatureConstants.USER_ACTION,
                security.Id,
                "bi bi-people-fill",
                AppFeatureType.Security,
                22, canAdd: true, canEdit: true, canDelete: true);

            Add("Permission", AppFeatureConstants.PERMISSION, AppFeatureConstants.HRMS,
                AppFeatureConstants.PERMISSION_CONTROLLER,
                AppFeatureConstants.PERMISSION_ACTION,
                security.Id,
                "bi bi-key-fill",
                AppFeatureType.Security,
                23, canEdit: true);

            // RBAC console (summary, Role Permissions matrix, User Roles,
            // audit). System Configurator ONLY - see the carve-out list in
            // ReconcilePermissionsAsync below.
            Add("RBAC Console", AppFeatureConstants.RBAC, AppFeatureConstants.HRMS,
                AppFeatureConstants.RBAC_CONTROLLER,
                AppFeatureConstants.RBAC_ACTION,
                security.Id,
                "bi bi-shield-check",
                AppFeatureType.Security,
                24, canEdit: true);

            Add("Login History", AppFeatureConstants.LOGIN_HISTORY, AppFeatureConstants.HRMS,
                AppFeatureConstants.LOGIN_HISTORY_CONTROLLER,
                AppFeatureConstants.LOGIN_HISTORY_ACTION,
                security.Id,
                "bi bi-clock-history",
                AppFeatureType.Security,
                24);

            // =====================================================
            // ORGANIZATION
            // =====================================================

            var organization = Add(
                "Organization",
                AppFeatureConstants.ORGANIZATION,
                AppFeatureConstants.HRMS,
                "",
                "",
                icon: "bi bi-diagram-3-fill",
                category: AppFeatureType.Master,
                order: 30);

            Add("Company", AppFeatureConstants.COMPANY, AppFeatureConstants.HRMS,
                AppFeatureConstants.COMPANY_CONTROLLER,
                AppFeatureConstants.COMPANY_ACTION,
                organization.Id,
                "bi bi-building-fill",
                AppFeatureType.Master,
                31, canAdd: true, canEdit: true);

            Add("Department", AppFeatureConstants.DEPARTMENT, AppFeatureConstants.HRMS,
                AppFeatureConstants.DEPARTMENT_CONTROLLER,
                AppFeatureConstants.DEPARTMENT_ACTION,
                organization.Id,
                "bi bi-diagram-2-fill",
                AppFeatureType.Master,
                32, canAdd: true, canEdit: true, canDelete: true);

            Add("Designation", AppFeatureConstants.DESIGNATION, AppFeatureConstants.HRMS,
                AppFeatureConstants.DESIGNATION_CONTROLLER,
                AppFeatureConstants.DESIGNATION_ACTION,
                organization.Id,
                "bi bi-award-fill",
                AppFeatureType.Master,
                33, canAdd: true, canEdit: true, canDelete: true);

            Add("Branch", AppFeatureConstants.BRANCH, AppFeatureConstants.HRMS,
                AppFeatureConstants.BRANCH_CONTROLLER,
                AppFeatureConstants.BRANCH_ACTION,
                organization.Id,
                "bi bi-shop",
                AppFeatureType.Master,
                34, canAdd: true, canEdit: true);

            Add("Location", AppFeatureConstants.LOCATION, AppFeatureConstants.HRMS,
                AppFeatureConstants.LOCATION_CONTROLLER,
                AppFeatureConstants.LOCATION_ACTION,
                organization.Id,
                "bi bi-geo-alt-fill",
                AppFeatureType.Master,
                35, canAdd: true, canEdit: true);

            // =====================================================
            // EMPLOYEE MANAGEMENT
            // =====================================================

            var employee = Add(
                "Employee Management",
                AppFeatureConstants.EMPLOYEE_MANAGEMENT,
                AppFeatureConstants.HRMS,
                "",
                "",
                icon: "bi bi-people-fill",
                category: AppFeatureType.Transaction,
                order: 40);

            Add("Employee", AppFeatureConstants.EMPLOYEE, AppFeatureConstants.HRMS,
                AppFeatureConstants.EMPLOYEE_CONTROLLER,
                AppFeatureConstants.EMPLOYEE_ACTION,
                employee.Id,
                "bi bi-person-fill",
                AppFeatureType.Transaction,
                41, canAdd: true, canEdit: true, canDelete: true);

            Add("Employee Document", AppFeatureConstants.EMPLOYEE_DOCUMENT, AppFeatureConstants.HRMS,
                AppFeatureConstants.EMPLOYEE_DOCUMENT_CONTROLLER,
                AppFeatureConstants.EMPLOYEE_DOCUMENT_ACTION,
                employee.Id,
                "bi bi-file-earmark-text-fill",
                AppFeatureType.Transaction,
                42, canAdd: true, canEdit: true, canDelete: true, canApprove: true, canExport: true);

            Add("Employee Shift", AppFeatureConstants.EMPLOYEE_SHIFT, AppFeatureConstants.HRMS,
                AppFeatureConstants.EMPLOYEE_SHIFT_CONTROLLER,
                AppFeatureConstants.EMPLOYEE_SHIFT_ACTION,
                employee.Id,
                "bi bi-clock-fill",
                AppFeatureType.Transaction,
                43, canAdd: true, canEdit: true);

            // =====================================================
            // ATTENDANCE
            // =====================================================

            var attendance = Add(
                "Attendance Management",
                AppFeatureConstants.ATTENDANCE_MANAGEMENT,
                AppFeatureConstants.HRMS,
                "",
                "",
                icon: "bi bi-calendar-check-fill",
                category: AppFeatureType.Transaction,
                order: 50);

            Add("Attendance", AppFeatureConstants.ATTENDANCE, AppFeatureConstants.HRMS,
                AppFeatureConstants.ATTENDANCE_CONTROLLER,
                AppFeatureConstants.ATTENDANCE_ACTION,
                attendance.Id,
                "bi bi-calendar2-check-fill",
                AppFeatureType.Transaction,
                51, canAdd: true, canEdit: true, canExport: true);

            Add("Attendance Log", AppFeatureConstants.ATTENDANCE_LOG, AppFeatureConstants.HRMS,
                AppFeatureConstants.ATTENDANCE_LOG_CONTROLLER,
                AppFeatureConstants.ATTENDANCE_LOG_ACTION,
                attendance.Id,
                "bi bi-list-check",
                AppFeatureType.Transaction,
                52);

            Add("Shift", AppFeatureConstants.SHIFT, AppFeatureConstants.HRMS,
                AppFeatureConstants.SHIFT_CONTROLLER,
                AppFeatureConstants.SHIFT_ACTION,
                attendance.Id,
                "bi bi-clock-history",
                AppFeatureType.Transaction,
                53, canAdd: true, canEdit: true);

            // =====================================================
            // LEAVE MANAGEMENT
            // =====================================================

            var leave = Add(
                "Leave Management",
                AppFeatureConstants.LEAVE_MANAGEMENT,
                AppFeatureConstants.HRMS,
                "",
                "",
                icon: "bi bi-calendar-minus-fill",
                category: AppFeatureType.Transaction,
                order: 60);

            Add("Leave Type", AppFeatureConstants.LEAVE_TYPE, AppFeatureConstants.HRMS,
                AppFeatureConstants.LEAVE_TYPE_CONTROLLER,
                AppFeatureConstants.LEAVE_TYPE_ACTION,
                leave.Id,
                "bi bi-tags-fill",
                AppFeatureType.Transaction,
                61, canAdd: true, canEdit: true);

            Add("Leave Application", AppFeatureConstants.LEAVE_APPLICATION, AppFeatureConstants.HRMS,
                AppFeatureConstants.LEAVE_APPLICATION_CONTROLLER,
                AppFeatureConstants.LEAVE_APPLICATION_ACTION,
                leave.Id,
                "bi bi-send-fill",
                AppFeatureType.Transaction,
                62, canAdd: true, canEdit: true);

            Add("Leave Approval", AppFeatureConstants.LEAVE_APPROVAL, AppFeatureConstants.HRMS,
                AppFeatureConstants.LEAVE_APPROVAL_CONTROLLER,
                AppFeatureConstants.LEAVE_APPROVAL_ACTION,
                leave.Id,
                "bi bi-check-circle-fill",
                AppFeatureType.Transaction,
                63, canApprove: true);

            Add("Leave Balance", AppFeatureConstants.LEAVE_BALANCE, AppFeatureConstants.HRMS,
                AppFeatureConstants.LEAVE_BALANCE_CONTROLLER,
                AppFeatureConstants.LEAVE_BALANCE_ACTION,
                leave.Id,
                "bi bi-check-circle-fill",
                AppFeatureType.Transaction,
                64, canApprove: true);

            // =====================================================
            // PAYROLL
            // =====================================================

            var payroll = Add(
                "Payroll",
                AppFeatureConstants.PAYROLL,
                AppFeatureConstants.HRMS,
                "",
                "",
                icon: "bi bi-cash-stack",
                category: AppFeatureType.Transaction,
                order: 70);

            Add("Salary Structure", AppFeatureConstants.SALARY_STRUCTURE, AppFeatureConstants.HRMS,
                AppFeatureConstants.SALARY_STRUCTURE_CONTROLLER,
                AppFeatureConstants.SALARY_STRUCTURE_ACTION,
                payroll.Id,
                "bi bi-wallet-fill",
                AppFeatureType.Transaction,
                71, canAdd: true, canEdit: true);

            Add("Payroll Process", AppFeatureConstants.PAYROLL_PROCESS, AppFeatureConstants.HRMS,
                AppFeatureConstants.PAYROLL_PROCESS_CONTROLLER,
                AppFeatureConstants.PAYROLL_PROCESS_ACTION,
                payroll.Id,
                "bi bi-cpu-fill",
                AppFeatureType.Transaction,
                72, canAdd: true, canApprove: true);

            Add("Payslip", AppFeatureConstants.PAYSLIP, AppFeatureConstants.HRMS,
                AppFeatureConstants.PAYSLIP_CONTROLLER,
                AppFeatureConstants.PAYSLIP_ACTION,
                payroll.Id,
                "bi bi-receipt",
                AppFeatureType.Transaction,
                73, canPrint: true, canExport: true);

            // =====================================================
            // SAVE
            // =====================================================

            await context.AppFeatures.AddRangeAsync(features);

            await context.SaveChangesAsync();
        }

        // =====================================================
        // 🔁 IDEMPOTENT RECONCILE (safe to run on every startup)
        //    - adds new module menus (Assets, Recruitment, Communication)
        //    - extends Payroll (Salary Component, Dashboard, Register)
        //    - rectifies broken controllers (PayrollProcess/Payslip/Interview)
        //    Upserts by Code: inserts if missing, updates if present.
        // =====================================================
        public static async Task ReconcileModulesAsync(
            ApplicationDbContext context,
            string tenantId)
        {
            var desired = new List<AppFeature>();

            // NOTE: ParentFeatureId temporarily holds the parent CODE; resolved below.
            AppFeature Def(
                string name,
                string code,
                string controller,
                string action,
                string? parentCode = null,
                string? icon = null,
                AppFeatureType category = AppFeatureType.Transaction,
                int order = 0,
                bool isMenu = true,
                bool canView = true,
                bool canAdd = false,
                bool canEdit = false,
                bool canDelete = false,
                bool canApprove = false,
                bool canExport = false,
                bool canPrint = false,
                string? url = null)
            {
                var f = new AppFeature
                {
                    Id = IDManager.GetNewId(new AppFeature()),
                    Name = name,
                    Code = code,
                    Module = AppFeatureConstants.HRMS,
                    AppFeatureType = category,
                    ControllerName = controller,
                    ActionName = action,
                    Url = url,
                    ParentFeatureId = parentCode,
                    Icon = icon,
                    DisplayOrder = order,
                    TenantId = tenantId,
                    IsMenu = isMenu,
                    IsVisible = true,
                    IsActive = true,
                    CanView = canView,
                    CanAdd = canAdd,
                    CanEdit = canEdit,
                    CanDelete = canDelete,
                    CanApprove = canApprove,
                    CanExport = canExport,
                    CanPrint = canPrint,
                    CreatedBy = "System",
                    CreatedOn = DateTime.UtcNow
                };
                desired.Add(f);
                return f;
            }

            // ---------------- EMPLOYEE SELF-SERVICE ----------------
            Def("My Dashboard", AppFeatureConstants.EMPLOYEE_DASHBOARD,
                AppFeatureConstants.EMPLOYEE_DASHBOARD_CONTROLLER, AppFeatureConstants.EMPLOYEE_DASHBOARD_ACTION,
                null, "bi bi-speedometer2", AppFeatureType.Dashboard, 2);

            Def("Tasks", AppFeatureConstants.EMPLOYEE_TASK,
                AppFeatureConstants.EMPLOYEE_TASK_CONTROLLER, AppFeatureConstants.EMPLOYEE_TASK_ACTION,
                null, "bi bi-check2-square", AppFeatureType.Transaction, 3,
                canAdd: true, canEdit: true, canDelete: true);

            // ---------------- BIOMETRIC ATTENDANCE (children of the existing Attendance Management group) ----------------
            Def("Biometric Devices", AppFeatureConstants.BIOMETRIC_DEVICE,
                AppFeatureConstants.BIOMETRIC_DEVICE_CONTROLLER, AppFeatureConstants.BIOMETRIC_DEVICE_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-fingerprint", AppFeatureType.Master, 54,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Device Health", AppFeatureConstants.BIOMETRIC_DEVICE_HEALTH,
                AppFeatureConstants.BIOMETRIC_DEVICE_HEALTH_CONTROLLER, AppFeatureConstants.BIOMETRIC_DEVICE_HEALTH_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-heart-pulse-fill", AppFeatureType.Dashboard, 55);

            Def("Employee Biometric Mapping", AppFeatureConstants.EMPLOYEE_BIOMETRIC_MAPPING,
                AppFeatureConstants.EMPLOYEE_BIOMETRIC_MAPPING_CONTROLLER, AppFeatureConstants.EMPLOYEE_BIOMETRIC_MAPPING_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-person-vcard-fill", AppFeatureType.Master, 56,
                canAdd: true, canEdit: true, canDelete: true);

            // eSSL SQL Integration - Settings/Test Connection/Sync Now tab +
            // Sync Logs tab + Unmapped Employees tab, all one screen/feature
            // (View to see it, Edit to change settings and trigger syncs).
            Def("eSSL SQL Integration", AppFeatureConstants.ESSL_INTEGRATION,
                AppFeatureConstants.ESSL_INTEGRATION_CONTROLLER, AppFeatureConstants.ESSL_INTEGRATION_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-database-fill-gear", AppFeatureType.Master, 70,
                canEdit: true);

            // eSSL Sync - auto-synchronization status page (View / Sync /
            // Configure; Sync and Configure are added in
            // ReconcilePermissionsAsync as custom actions).
            Def("eSSL Sync", AppFeatureConstants.ESSL_SYNC,
                AppFeatureConstants.ESSL_SYNC_CONTROLLER, AppFeatureConstants.ESSL_SYNC_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-fingerprint", AppFeatureType.Master, 71);

            // Employee Bank Details - child of the existing Employee
            // Management group (same level as Employee Document/Employee
            // Shift), standalone top-level list rather than a tab on the
            // Employee Details/Edit page. PayrollBusinessService.GenerateAsync
            // reads Domain.Entities.EmployeeBankDetail directly (not through
            // this menu) to resolve the primary account for a payslip, so
            // this entry only wires up the CRUD screen.
            Def("Statutory Register", AppFeatureConstants.EMPLOYEE_STATUTORY,
                AppFeatureConstants.EMPLOYEE_STATUTORY_CONTROLLER, AppFeatureConstants.EMPLOYEE_STATUTORY_ACTION,
                AppFeatureConstants.EMPLOYEE_MANAGEMENT, "bi bi-shield-check", AppFeatureType.Transaction, 45,
                canAdd: true, canEdit: true, canApprove: true, canExport: true);

            Def("Employee Bank Details", AppFeatureConstants.EMPLOYEE_BANK,
                AppFeatureConstants.EMPLOYEE_BANK_CONTROLLER, AppFeatureConstants.EMPLOYEE_BANK_ACTION,
                AppFeatureConstants.EMPLOYEE_MANAGEMENT, "bi bi-bank2", AppFeatureType.Transaction, 44,
                canAdd: true, canEdit: true, canDelete: true);

            // Leave Calendar - month-grid view of approved leaves, scoped
            // org-wide for admin/HR and to "my department" for a
            // self-service employee. Deliberately not in
            // EssRestrictionAttribute's LeaveApplication deny-list, so it
            // stays reachable by everyone (the whole point is letting
            // employees plan around their teammates).
            Def("Leave Calendar", AppFeatureConstants.LEAVE_CALENDAR,
                AppFeatureConstants.LEAVE_CALENDAR_CONTROLLER, AppFeatureConstants.LEAVE_CALENDAR_ACTION,
                AppFeatureConstants.LEAVE_MANAGEMENT, "bi bi-calendar-week", AppFeatureType.Transaction, 65);

            // Approval Delegation (out-of-office proxy approver) - reachable
            // by any employee who might be an approver (Reporting Manager or
            // Department Head), not admin-gated - see
            // EssRestrictionAttribute, which deliberately does not list this
            // controller.
            Def("Approval Delegation", AppFeatureConstants.APPROVAL_DELEGATION,
                AppFeatureConstants.APPROVAL_DELEGATION_CONTROLLER, AppFeatureConstants.APPROVAL_DELEGATION_ACTION,
                AppFeatureConstants.LEAVE_MANAGEMENT, "bi bi-person-arms-up", AppFeatureType.Transaction, 66,
                canAdd: true, canDelete: true);

            // Attendance Regularization - employee-submitted correction of a
            // missing/wrong punch for a date, routed through the same
            // multi-level approval chain as Leave. Child of the existing
            // Attendance Management group.
            Def("Attendance Correction", AppFeatureConstants.ATTENDANCE_REGULARIZATION,
                AppFeatureConstants.ATTENDANCE_REGULARIZATION_CONTROLLER, AppFeatureConstants.ATTENDANCE_REGULARIZATION_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-calendar2-check", AppFeatureType.Transaction, 57,
                canAdd: true, canApprove: true);

            // Attendance Policy - company-wide attendance rules (grace/
            // regularization limits, late-mark penalty, minimum attendance %
            // for full salary, comp-off eligible extra hours), separate from
            // Shift's per-shift timing fields. Simple master-data CRUD,
            // child of the existing Attendance Management group (same level
            // as Shift/Attendance Correction).
            Def("Attendance Policy", AppFeatureConstants.ATTENDANCE_POLICY,
                AppFeatureConstants.ATTENDANCE_POLICY_CONTROLLER, AppFeatureConstants.ATTENDANCE_POLICY_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-shield-check", AppFeatureType.Master, 58,
                canAdd: true, canEdit: true, canDelete: true);

            // Attendance Calendar / Team Attendance / Attendance Summary /
            // Attendance Dashboard - the four remaining "screens" requested
            // alongside My Attendance (which reuses the existing Attendance
            // menu entry's MyAttendance action, no new menu item needed).
            // All read from AttendanceInsightsController; scoping (self vs
            // manager vs HR) is enforced server-side per request.
            Def("Attendance Calendar", AppFeatureConstants.ATTENDANCE_CALENDAR,
                AppFeatureConstants.ATTENDANCE_CALENDAR_CONTROLLER, AppFeatureConstants.ATTENDANCE_CALENDAR_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-calendar3", AppFeatureType.Dashboard, 59);

            Def("Team Attendance", AppFeatureConstants.TEAM_ATTENDANCE,
                AppFeatureConstants.TEAM_ATTENDANCE_CONTROLLER, AppFeatureConstants.TEAM_ATTENDANCE_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-people-fill", AppFeatureType.Dashboard, 60);

            Def("Attendance Summary", AppFeatureConstants.ATTENDANCE_SUMMARY,
                AppFeatureConstants.ATTENDANCE_SUMMARY_CONTROLLER, AppFeatureConstants.ATTENDANCE_SUMMARY_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-bar-chart-fill", AppFeatureType.Dashboard, 61,
                canExport: true);

            Def("Attendance Dashboard", AppFeatureConstants.ATTENDANCE_DASHBOARD,
                AppFeatureConstants.ATTENDANCE_DASHBOARD_CONTROLLER, AppFeatureConstants.ATTENDANCE_DASHBOARD_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-speedometer2", AppFeatureType.Dashboard, 62);

            // Work From Home Request - employee-submitted date-range
            // request, single-level approval (Reporting Manager or HR/Admin
            // override), child of the existing Attendance Management group
            // (same level as Attendance Correction/Attendance Policy).
            // Reachable by both HR Manager (approve/view-all override) and
            // plain Employee (create/view own + approve direct reports) -
            // see the role-permission grants below.
            Def("Work From Home Request", AppFeatureConstants.WFH_REQUEST,
                AppFeatureConstants.WFH_REQUEST_CONTROLLER, AppFeatureConstants.WFH_REQUEST_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-house-door", AppFeatureType.Transaction, 63,
                canAdd: true, canApprove: true);

            // On Duty Request - employee-submitted date-range request for
            // official work carried out away from the office, single-level
            // approval (Reporting Manager or HR/Admin override), child of
            // the existing Attendance Management group (same level as Work
            // From Home Request). Reachable by both HR Manager (approve/
            // view-all override) and plain Employee (create/view own +
            // approve direct reports) - see the role-permission grants
            // below.
            Def("On Duty Request", AppFeatureConstants.ON_DUTY_REQUEST,
                AppFeatureConstants.ON_DUTY_REQUEST_CONTROLLER, AppFeatureConstants.ON_DUTY_REQUEST_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-briefcase", AppFeatureType.Transaction, 64,
                canAdd: true, canApprove: true);

            // Short Leave Request - employee-submitted request for a few
            // hours off during a working day, single-level approval
            // (Reporting Manager or HR/Admin override), child of the
            // existing Attendance Management group (same level as Work From
            // Home Request/On Duty Request). Reachable by both HR Manager
            // (approve/view-all override) and plain Employee (create/view
            // own + approve direct reports) - see the role-permission
            // grants below.
            Def("Short Leave Request", AppFeatureConstants.SHORT_LEAVE_REQUEST,
                AppFeatureConstants.SHORT_LEAVE_REQUEST_CONTROLLER, AppFeatureConstants.SHORT_LEAVE_REQUEST_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-clock-history", AppFeatureType.Transaction, 65,
                canAdd: true, canApprove: true);

            // Comp Off ("System-detected, HR-approved") - unlike Work From
            // Home/On Duty/Short Leave Request above, there is no
            // canAdd/Create here: candidates are only ever system-created by
            // CompOffDetectionService, never submitted by an employee or
            // created via the API. Child of the existing Attendance
            // Management group (same level as the request features above).
            // Reachable by both HR Manager (view/approve - the only role
            // that can act on a candidate) and plain Employee (view own
            // history only) - see the role-permission grants below.
            Def("Comp Off", AppFeatureConstants.COMP_OFF,
                AppFeatureConstants.COMP_OFF_CONTROLLER, AppFeatureConstants.COMP_OFF_ACTION,
                AppFeatureConstants.ATTENDANCE_MANAGEMENT, "bi bi-calendar-plus", AppFeatureType.Transaction, 67,
                canApprove: true);

            // ---------------- OVERTIME (OT) ----------------
            // Top-level module between Attendance/Leave and Payroll. OT Apply
            // Request and OT Approval are dual-audience (Employee submits and
            // views own; Reporting Manager / HR approve) - grant them to the
            // Employee/HR roles from Roles & Permissions. Policy is HR-only.
            Def("Overtime (OT)", AppFeatureConstants.OVERTIME_MANAGEMENT, "", "",
                null, "bi bi-clock-history", AppFeatureType.Transaction, 68);

            Def("OT Apply Request", AppFeatureConstants.OVERTIME_REQUEST,
                AppFeatureConstants.OVERTIME_REQUEST_CONTROLLER, AppFeatureConstants.OVERTIME_REQUEST_ACTION,
                AppFeatureConstants.OVERTIME_MANAGEMENT, "bi bi-send-plus", AppFeatureType.Transaction, 681,
                canAdd: true, canExport: true);

            Def("OT Approval", AppFeatureConstants.OVERTIME_APPROVAL,
                AppFeatureConstants.OVERTIME_REQUEST_CONTROLLER, AppFeatureConstants.OVERTIME_APPROVAL_ACTION,
                AppFeatureConstants.OVERTIME_MANAGEMENT, "bi bi-check2-square", AppFeatureType.Transaction, 682,
                canApprove: true);

            Def("Weekly Working Hours", AppFeatureConstants.WEEKLY_WORKING_HOURS,
                AppFeatureConstants.WEEKLY_WORKING_HOURS_CONTROLLER, AppFeatureConstants.WEEKLY_WORKING_HOURS_ACTION,
                AppFeatureConstants.OVERTIME_MANAGEMENT, "bi bi-calendar-week", AppFeatureType.Dashboard, 683);

            Def("OT Reports", AppFeatureConstants.OVERTIME_REPORT,
                AppFeatureConstants.OVERTIME_REPORT_CONTROLLER, AppFeatureConstants.OVERTIME_REPORT_ACTION,
                AppFeatureConstants.OVERTIME_MANAGEMENT, "bi bi-file-earmark-bar-graph", AppFeatureType.Report, 684,
                canExport: true, canPrint: true);

            Def("OT Policy", AppFeatureConstants.OVERTIME_POLICY,
                AppFeatureConstants.OVERTIME_POLICY_CONTROLLER, AppFeatureConstants.OVERTIME_POLICY_ACTION,
                AppFeatureConstants.OVERTIME_MANAGEMENT, "bi bi-gear", AppFeatureType.Setting, 685,
                canEdit: true);

            // ---------------- PAYROLL (ensure parent + children + fixes) ----------------
            Def("Payroll", AppFeatureConstants.PAYROLL, "", "",
                null, "bi bi-cash-stack", AppFeatureType.Transaction, 70);

            Def("Salary Component", AppFeatureConstants.SALARY_COMPONENT,
                AppFeatureConstants.SALARY_COMPONENT_CONTROLLER, AppFeatureConstants.SALARY_COMPONENT_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-cash-coin", AppFeatureType.Master, 70,
                canAdd: true, canEdit: true, canDelete: true);

            // CTC Salary Policies - versioned rules behind the CTC -> salary
            // breakup. Approve = HR approval of a policy version. Role access
            // is granted from Roles & Permissions like every other feature.
            Def("CTC Salary Policies", AppFeatureConstants.CTC_POLICY,
                AppFeatureConstants.CTC_POLICY_CONTROLLER, AppFeatureConstants.CTC_POLICY_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-file-earmark-ruled", AppFeatureType.Master, 71,
                canAdd: true, canEdit: true, canDelete: true, canApprove: true, canExport: true);

            // CTC Builder (CTC -> salary breakup -> Save & Apply), Statutory
            // Configuration (effective-dated PF/ESI/PT/LWF rules) and
            // Component Master (formula-driven salary components).
            Def("CTC Builder", AppFeatureConstants.CTC_BUILDER,
                AppFeatureConstants.CTC_BUILDER_CONTROLLER, AppFeatureConstants.CTC_BUILDER_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-calculator-fill", AppFeatureType.Transaction, 71,
                canAdd: true, canEdit: true, canExport: true);

            Def("CTC Statutory Configuration", AppFeatureConstants.CTC_STATUTORY,
                AppFeatureConstants.CTC_STATUTORY_CONTROLLER, AppFeatureConstants.CTC_STATUTORY_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-bank2", AppFeatureType.Master, 71,
                canAdd: true, canEdit: true, canDelete: true, canApprove: true);

            Def("Reset Salary Configurations", AppFeatureConstants.SALARY_CONFIG_RESET,
                AppFeatureConstants.SALARY_CONFIG_RESET_CONTROLLER, AppFeatureConstants.SALARY_CONFIG_RESET_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-arrow-counterclockwise", AppFeatureType.Setting, 72,
                canDelete: true);

            // ---------------- STATUTORY & TAXATION REPORTS ----------------
            Def("Statutory & Taxation Reports", AppFeatureConstants.STATUTORY_REPORTS_MENU, "", "",
                null, "bi bi-journal-bookmark-fill", AppFeatureType.Report, 75);

            Def("Report Center", AppFeatureConstants.STATUTORY_REPORTS,
                AppFeatureConstants.STATUTORY_REPORTS_CONTROLLER, AppFeatureConstants.STATUTORY_REPORTS_ACTION,
                AppFeatureConstants.STATUTORY_REPORTS_MENU, "bi bi-file-earmark-bar-graph", AppFeatureType.Report, 75,
                canExport: true, canPrint: true);

            Def("Statutory Dashboard", AppFeatureConstants.STATUTORY_DASHBOARD,
                AppFeatureConstants.STATUTORY_DASHBOARD_CONTROLLER, AppFeatureConstants.STATUTORY_DASHBOARD_ACTION,
                AppFeatureConstants.STATUTORY_REPORTS_MENU, "bi bi-speedometer2", AppFeatureType.Dashboard, 76);

            Def("Component Master", AppFeatureConstants.COMPONENT_MASTER,
                AppFeatureConstants.COMPONENT_MASTER_CONTROLLER, AppFeatureConstants.COMPONENT_MASTER_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-puzzle-fill", AppFeatureType.Master, 71,
                canAdd: true, canEdit: true, canDelete: true);

            // Stipend Salary Management (interns / trainees / apprentices) - separate from regular payroll.
            // Phase 1: Stipend Salary Structure. Approve = HR/payroll approval of a structure version.
            Def("Stipend Salary Structure", AppFeatureConstants.STIPEND_STRUCTURE,
                AppFeatureConstants.STIPEND_STRUCTURE_CONTROLLER, AppFeatureConstants.STIPEND_STRUCTURE_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-mortarboard", AppFeatureType.Master, 72,
                canAdd: true, canEdit: true, canDelete: true, canApprove: true, canExport: true);

            // Stipend Assignment (Phase 2): assigns an approved stipend structure to an intern / trainee / apprentice.
            // Approve = authorise a rule override (overlap / eligibility) and cancel an assignment.
            Def("Stipend Assignment", AppFeatureConstants.STIPEND_ASSIGNMENT,
                AppFeatureConstants.STIPEND_ASSIGNMENT_CONTROLLER, AppFeatureConstants.STIPEND_ASSIGNMENT_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-person-badge", AppFeatureType.Transaction, 73,
                canAdd: true, canEdit: true, canDelete: true, canApprove: true, canExport: true);

            // Stipend Processing (Phase 3): monthly stipend runs, separate from regular payroll.
            // Approve = approve / reject / process / pay / reverse a run.
            Def("Stipend Processing", AppFeatureConstants.STIPEND_PROCESSING,
                AppFeatureConstants.STIPEND_PROCESSING_CONTROLLER, AppFeatureConstants.STIPEND_PROCESSING_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-calendar-check", AppFeatureType.Transaction, 74,
                canAdd: true, canEdit: true, canDelete: true, canApprove: true, canExport: true);

            // Stipend Payslip (Phase 4): View = view / print / PDF; Edit = email the payslip.
            Def("Stipend Payslip", AppFeatureConstants.STIPEND_PAYSLIP,
                AppFeatureConstants.STIPEND_PAYSLIP_CONTROLLER, AppFeatureConstants.STIPEND_PAYSLIP_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-file-earmark-text", AppFeatureType.Transaction, 75,
                canAdd: false, canEdit: true, canDelete: false, canApprove: false, canExport: true);

            // Relabeled from "Salary Structure" to "Salary Assignments" -
            // this is the per-employee assignment screen (Employee +
            // EffectiveFrom + component amounts), not the new reusable
            // template below. Code/controller/action are unchanged so
            // existing role permissions on this feature keep working.
            Def("Salary Assignments", AppFeatureConstants.SALARY_STRUCTURE,
                AppFeatureConstants.SALARY_STRUCTURE_CONTROLLER, AppFeatureConstants.SALARY_STRUCTURE_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-wallet-fill", AppFeatureType.Transaction, 71,
                canAdd: true, canEdit: true, canDelete: true);

            // Reusable salary "master" - create once (e.g. "Software
            // Developer"), apply in bulk to many employees; each apply
            // creates a Salary Assignment (above) per employee. See
            // Domain/Entities/SalaryTemplate.cs.
            Def("Salary Structure", AppFeatureConstants.SALARY_TEMPLATE,
                AppFeatureConstants.SALARY_TEMPLATE_CONTROLLER, AppFeatureConstants.SALARY_TEMPLATE_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-diagram-3-fill", AppFeatureType.Master, 71,
                canAdd: true, canEdit: true, canDelete: true, canApprove: true);

            Def("Payroll Processing", AppFeatureConstants.PAYROLL_PROCESS,
                AppFeatureConstants.PAYROLL_PROCESS_CONTROLLER, AppFeatureConstants.PAYROLL_PROCESS_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-cpu-fill", AppFeatureType.Transaction, 72,
                canAdd: true, canApprove: true);

            Def("Payroll Dashboard", AppFeatureConstants.PAYROLL_DASHBOARD,
                AppFeatureConstants.PAYROLL_DASHBOARD_CONTROLLER, AppFeatureConstants.PAYROLL_DASHBOARD_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-graph-up", AppFeatureType.Dashboard, 73);

            Def("Payroll Register", AppFeatureConstants.PAYROLL_REGISTER,
                AppFeatureConstants.PAYROLL_REGISTER_CONTROLLER, AppFeatureConstants.PAYROLL_REGISTER_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-file-earmark-spreadsheet", AppFeatureType.Report, 74,
                canExport: true, canPrint: true);

            // Employee-wise CTC & Salary Component Matrix (read-only report)
            Def("Employee Salary Component Matrix", AppFeatureConstants.PAYROLL_MATRIX,
                AppFeatureConstants.PAYROLL_MATRIX_CONTROLLER, AppFeatureConstants.PAYROLL_MATRIX_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-table", AppFeatureType.Report, 74,
                canExport: true, canPrint: true);

            // Retire the broken Payslip menu (opened per-payroll instead)
            Def("Payslip", AppFeatureConstants.PAYSLIP,
                AppFeatureConstants.PAYSLIP_CONTROLLER, AppFeatureConstants.PAYSLIP_ACTION,
                AppFeatureConstants.PAYROLL, "bi bi-receipt", AppFeatureType.Transaction, 75,
                isMenu: false, canPrint: true);

            // ---------------- TRAINING & DEVELOPMENT (Phase 1: masters + trainee registration) ----------------
            // Later phases add Planning, Operations, Assessment, Stipend (reuses the existing Stipend module), Completion and Reports.
            Def("Training & Development", AppFeatureConstants.TRAINING, "", "",
                null, "bi bi-mortarboard-fill", AppFeatureType.Transaction, 125);

            // Dashboard (Phase 6). Stipend figures on it are additionally gated by the Trainee Stipend Processing View permission.
            Def("Training Dashboard", AppFeatureConstants.TRAINING_DASHBOARD,
                AppFeatureConstants.TRAINING_DASHBOARD_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING, "bi bi-speedometer2", AppFeatureType.Transaction, 0);

            Def("Masters", AppFeatureConstants.TRAINING_MASTERS, "", "",
                AppFeatureConstants.TRAINING, "bi bi-database", AppFeatureType.Master, 1);
            Def("Training Category", AppFeatureConstants.TRAINING_CATEGORY,
                AppFeatureConstants.TRAINING_MASTERS_CONTROLLER, AppFeatureConstants.TRAINING_CATEGORY_ACTION,
                AppFeatureConstants.TRAINING_MASTERS, "bi bi-tags", AppFeatureType.Master, 1,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Training Type", AppFeatureConstants.TRAINING_TYPE,
                AppFeatureConstants.TRAINING_MASTERS_CONTROLLER, AppFeatureConstants.TRAINING_TYPE_ACTION,
                AppFeatureConstants.TRAINING_MASTERS, "bi bi-diagram-3", AppFeatureType.Master, 2,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Training Skills Master", AppFeatureConstants.TRAINING_SKILL,
                AppFeatureConstants.TRAINING_MASTERS_CONTROLLER, AppFeatureConstants.TRAINING_SKILL_ACTION,
                AppFeatureConstants.TRAINING_MASTERS, "bi bi-lightbulb", AppFeatureType.Master, 3,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Trainer Master", AppFeatureConstants.TRAINING_TRAINER,
                AppFeatureConstants.TRAINING_MASTERS_CONTROLLER, AppFeatureConstants.TRAINING_TRAINER_ACTION,
                AppFeatureConstants.TRAINING_MASTERS, "bi bi-person-video3", AppFeatureType.Master, 4,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Training Location", AppFeatureConstants.TRAINING_LOCATION,
                AppFeatureConstants.TRAINING_MASTERS_CONTROLLER, AppFeatureConstants.TRAINING_LOCATION_ACTION,
                AppFeatureConstants.TRAINING_MASTERS, "bi bi-geo-alt", AppFeatureType.Master, 5,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);

            Def("Trainee Management", AppFeatureConstants.TRAINEE_MANAGEMENT, "", "",
                AppFeatureConstants.TRAINING, "bi bi-people", AppFeatureType.Transaction, 2);
            // Create = register a trainee. Documents (upload / download / delete) have their own restricted permission.
            Def("Trainee Registration", AppFeatureConstants.TRAINEE_REGISTRATION,
                AppFeatureConstants.TRAINEE_CONTROLLER, AppFeatureConstants.TRAINEE_REGISTRATION_ACTION,
                AppFeatureConstants.TRAINEE_MANAGEMENT, "bi bi-person-plus", AppFeatureType.Transaction, 1,
                canAdd: true);
            // View = list + profile; Edit = edit profile; Delete = delete (Registered / Discontinued only); Export = Excel.
            Def("Trainee List", AppFeatureConstants.TRAINEE_LIST,
                AppFeatureConstants.TRAINEE_CONTROLLER, AppFeatureConstants.TRAINEE_LIST_ACTION,
                AppFeatureConstants.TRAINEE_MANAGEMENT, "bi bi-list-ul", AppFeatureType.Transaction, 2,
                canEdit: true, canDelete: true, canExport: true);
            // Edit = change a trainee's status (history is kept).
            Def("Trainee Status Management", AppFeatureConstants.TRAINEE_STATUS,
                AppFeatureConstants.TRAINEE_CONTROLLER, AppFeatureConstants.TRAINEE_STATUS_ACTION,
                AppFeatureConstants.TRAINEE_MANAGEMENT, "bi bi-arrow-repeat", AppFeatureType.Transaction, 3,
                canEdit: true);
            // Not a menu item - restricts access to sensitive trainee documents. View = download, Add = upload.
            Def("Trainee Documents", AppFeatureConstants.TRAINEE_DOCUMENTS,
                AppFeatureConstants.TRAINEE_CONTROLLER, AppFeatureConstants.TRAINEE_LIST_ACTION,
                AppFeatureConstants.TRAINEE_MANAGEMENT, "bi bi-folder2-open", AppFeatureType.Transaction, 4,
                isMenu: false, canAdd: true, canDelete: true);

            // Training Planning (Phase 2). Programs / Batches / Schedule each have their own feature so access is granted separately.
            Def("Training Planning", AppFeatureConstants.TRAINING_PLANNING, "", "",
                AppFeatureConstants.TRAINING, "bi bi-calendar-check", AppFeatureType.Transaction, 3);
            Def("Training Programs", AppFeatureConstants.TRAINING_PROGRAM,
                AppFeatureConstants.TRAINING_PROGRAM_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_PLANNING, "bi bi-journal-bookmark", AppFeatureType.Transaction, 1,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Training Batches", AppFeatureConstants.TRAINING_BATCH,
                AppFeatureConstants.TRAINING_BATCH_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_PLANNING, "bi bi-collection", AppFeatureType.Transaction, 2,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Training Schedule", AppFeatureConstants.TRAINING_SCHEDULE,
                AppFeatureConstants.TRAINING_SCHEDULE_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_PLANNING, "bi bi-calendar-week", AppFeatureType.Transaction, 3,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);

            // Training Operations + Assessment (Phase 3). Attendance marking is gated by Edit; each area has its own feature.
            Def("Training Operations", AppFeatureConstants.TRAINING_OPERATIONS, "", "",
                AppFeatureConstants.TRAINING, "bi bi-activity", AppFeatureType.Transaction, 4);
            Def("Attendance", AppFeatureConstants.TRAINING_ATTENDANCE,
                AppFeatureConstants.TRAINING_ATTENDANCE_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_OPERATIONS, "bi bi-calendar-check", AppFeatureType.Transaction, 1,
                canEdit: true, canExport: true);
            Def("Training Materials", AppFeatureConstants.TRAINING_MATERIAL,
                AppFeatureConstants.TRAINING_MATERIAL_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_OPERATIONS, "bi bi-folder2-open", AppFeatureType.Transaction, 2,
                canAdd: true, canEdit: true, canDelete: true);
            Def("Training Feedback", AppFeatureConstants.TRAINING_FEEDBACK,
                AppFeatureConstants.TRAINING_FEEDBACK_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_OPERATIONS, "bi bi-chat-square-heart", AppFeatureType.Transaction, 3,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Assessment & Evaluation", AppFeatureConstants.TRAINING_EVALUATION, "", "",
                AppFeatureConstants.TRAINING, "bi bi-clipboard-check", AppFeatureType.Transaction, 5);
            Def("Assessments", AppFeatureConstants.TRAINING_ASSESSMENT,
                AppFeatureConstants.TRAINING_ASSESSMENT_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_EVALUATION, "bi bi-clipboard2-data", AppFeatureType.Transaction, 1,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);

            // Trainee stipend (Phase 4). Approve = approve a run and mark it paid. Restrict these to HR / payroll roles.
            Def("Stipend Management", AppFeatureConstants.TRAINING_STIPEND, "", "",
                AppFeatureConstants.TRAINING, "bi bi-cash-coin", AppFeatureType.Transaction, 6);
            Def("Trainee Stipend Assignment", AppFeatureConstants.TRAINING_STIPEND_ASSIGNMENT,
                AppFeatureConstants.TRAINING_STIPEND_ASSIGNMENT_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_STIPEND, "bi bi-person-check", AppFeatureType.Transaction, 1,
                canAdd: true, canEdit: true, canDelete: true, canExport: true);
            Def("Trainee Stipend Processing", AppFeatureConstants.TRAINING_STIPEND_RUN,
                AppFeatureConstants.TRAINING_STIPEND_RUN_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_STIPEND, "bi bi-calculator", AppFeatureType.Transaction, 2,
                canAdd: true, canEdit: true, canApprove: true);

            // Completion & Certification (Phase 5). Approve = HR completion decision / certificate cancel+reissue / employee link.
            Def("Completion & Certification", AppFeatureConstants.TRAINING_COMPLETION_GROUP, "", "",
                AppFeatureConstants.TRAINING, "bi bi-award", AppFeatureType.Transaction, 7);
            Def("Training Completion", AppFeatureConstants.TRAINING_COMPLETION,
                AppFeatureConstants.TRAINING_COMPLETION_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_COMPLETION_GROUP, "bi bi-clipboard-check", AppFeatureType.Transaction, 1,
                canEdit: true, canApprove: true);
            Def("Certificate Generation", AppFeatureConstants.TRAINING_CERTIFICATE,
                AppFeatureConstants.TRAINING_CERTIFICATE_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_COMPLETION_GROUP, "bi bi-patch-check", AppFeatureType.Transaction, 2,
                canAdd: true, canApprove: true, canExport: true);
            Def("Certificate Verification", AppFeatureConstants.TRAINING_CERT_VERIFY,
                AppFeatureConstants.TRAINING_CERT_VERIFY_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_COMPLETION_GROUP, "bi bi-shield-check", AppFeatureType.Transaction, 3);
            Def("Employee Conversion", AppFeatureConstants.TRAINING_CONVERSION,
                AppFeatureConstants.TRAINING_CONVERSION_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_COMPLETION_GROUP, "bi bi-person-up", AppFeatureType.Transaction, 4,
                canAdd: true, canApprove: true);

            // Reports (Phase 6). Stipend / cost reports also need the Trainee Stipend Processing View permission.
            Def("Reports", AppFeatureConstants.TRAINING_REPORTS_GROUP, "", "",
                AppFeatureConstants.TRAINING, "bi bi-bar-chart-line", AppFeatureType.Transaction, 8);
            Def("Training Reports", AppFeatureConstants.TRAINING_REPORTS,
                AppFeatureConstants.TRAINING_REPORTS_CONTROLLER, "Index",
                AppFeatureConstants.TRAINING_REPORTS_GROUP, "bi bi-file-earmark-bar-graph", AppFeatureType.Transaction, 1,
                canExport: true);

            // ---------------- ESS: profile change requests (HR approval queue, under Employee Management) ----------------
            Def("Profile Change Requests", AppFeatureConstants.PROFILE_CHANGE_REQUESTS,
                AppFeatureConstants.PROFILE_CHANGE_REQUESTS_CONTROLLER, "Index",
                AppFeatureConstants.EMPLOYEE_MANAGEMENT, "bi bi-person-lines-fill", AppFeatureType.Transaction, 46,
                canApprove: true);

            // ---------------- ESS: performance administration (appraisal cycles, skills, 360), under Employee Management ----------------
            Def("Performance Admin", AppFeatureConstants.PERFORMANCE_ADMIN,
                AppFeatureConstants.PERFORMANCE_ADMIN_CONTROLLER, "Cycles",
                AppFeatureConstants.EMPLOYEE_MANAGEMENT, "bi bi-graph-up-arrow", AppFeatureType.Transaction, 47,
                canApprove: true);

            // ---------------- ASSET MANAGEMENT ----------------
            Def("Asset Management", AppFeatureConstants.ASSET_MANAGEMENT, "", "",
                null, "bi bi-box-seam-fill", AppFeatureType.Transaction, 80);

            Def("Asset Category", AppFeatureConstants.ASSET_CATEGORY,
                AppFeatureConstants.ASSET_CATEGORY_CONTROLLER, AppFeatureConstants.ASSET_CATEGORY_ACTION,
                AppFeatureConstants.ASSET_MANAGEMENT, "bi bi-grid-fill", AppFeatureType.Master, 81,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Asset", AppFeatureConstants.ASSET,
                AppFeatureConstants.ASSET_CONTROLLER, AppFeatureConstants.ASSET_ACTION,
                AppFeatureConstants.ASSET_MANAGEMENT, "bi bi-laptop", AppFeatureType.Transaction, 82,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Asset Allocation", AppFeatureConstants.ASSET_ALLOCATION,
                AppFeatureConstants.ASSET_ALLOCATION_CONTROLLER, AppFeatureConstants.ASSET_ALLOCATION_ACTION,
                AppFeatureConstants.ASSET_MANAGEMENT, "bi bi-arrow-left-right", AppFeatureType.Transaction, 83,
                canAdd: true, canEdit: true);

            // ---------------- RECRUITMENT ----------------
            Def("Recruitment", AppFeatureConstants.RECRUITMENT, "", "",
                null, "bi bi-person-badge-fill", AppFeatureType.Transaction, 90);

            Def("Job Openings", AppFeatureConstants.JOB_OPENING,
                AppFeatureConstants.JOB_OPENING_CONTROLLER, AppFeatureConstants.JOB_OPENING_ACTION,
                AppFeatureConstants.RECRUITMENT, "bi bi-briefcase-fill", AppFeatureType.Transaction, 91,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Candidates", AppFeatureConstants.CANDIDATE,
                AppFeatureConstants.CANDIDATE_CONTROLLER, AppFeatureConstants.CANDIDATE_ACTION,
                AppFeatureConstants.RECRUITMENT, "bi bi-people-fill", AppFeatureType.Transaction, 92,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Applications", AppFeatureConstants.CANDIDATE_APPLICATION,
                AppFeatureConstants.CANDIDATE_APPLICATION_CONTROLLER, AppFeatureConstants.CANDIDATE_APPLICATION_ACTION,
                AppFeatureConstants.RECRUITMENT, "bi bi-clipboard-check-fill", AppFeatureType.Transaction, 93,
                canAdd: true, canEdit: true);

            Def("Interviews", AppFeatureConstants.INTERVIEW,
                AppFeatureConstants.INTERVIEW_CONTROLLER, AppFeatureConstants.INTERVIEW_ACTION,
                AppFeatureConstants.RECRUITMENT, "bi bi-calendar-event-fill", AppFeatureType.Transaction, 94,
                canAdd: true, canEdit: true);

            Def("Recruitment Dashboard", AppFeatureConstants.RECRUITMENT_DASHBOARD,
                AppFeatureConstants.RECRUITMENT_DASHBOARD_CONTROLLER, AppFeatureConstants.RECRUITMENT_DASHBOARD_ACTION,
                AppFeatureConstants.RECRUITMENT, "bi bi-graph-up-arrow", AppFeatureType.Dashboard, 95);

            // ---------------- EMPLOYEE ONBOARDING ----------------
            // An Onboarding case is started either manually by HR for any
            // existing Employee, or automatically when a Recruitment
            // Candidate is converted into an Employee (see
            // Employee.CandidateId / EmployeeService.CreateAsync). Grouped
            // as its own top-level module rather than nested under
            // Recruitment, since HR starts most cases directly.
            Def("Onboarding", AppFeatureConstants.ONBOARDING_MANAGEMENT, "", "",
                null, "bi bi-person-check-fill", AppFeatureType.Transaction, 96);

            Def("Onboarding Tracker", AppFeatureConstants.ONBOARDING,
                AppFeatureConstants.ONBOARDING_CONTROLLER, AppFeatureConstants.ONBOARDING_ACTION,
                AppFeatureConstants.ONBOARDING_MANAGEMENT, "bi bi-list-check", AppFeatureType.Transaction, 97,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Onboarding Checklist Templates", AppFeatureConstants.ONBOARDING_TEMPLATE,
                AppFeatureConstants.ONBOARDING_TEMPLATE_CONTROLLER, AppFeatureConstants.ONBOARDING_TEMPLATE_ACTION,
                AppFeatureConstants.ONBOARDING_MANAGEMENT, "bi bi-card-checklist", AppFeatureType.Master, 98,
                canAdd: true, canEdit: true, canDelete: true);

            // ---------------- PROBATION & CONFIRMATION (Maker-Checker) ----------------
            // New top-level module (sibling of Onboarding/Asset
            // Management/Recruitment above), NOT nested under Attendance
            // Management or Employee Management - see the
            // PROBATION_CONFIRMATION_MANAGEMENT constant in
            // AppFeatureConstants.cs. This is the first feature in this
            // codebase using the Maker-Checker (segregation of duties)
            // pattern - HR-only (no Employee self-service grant below).
            // LATER AGENTS building PIP/Transfer: add your child features
            // here too (order 122/123+), nested under this same
            // PROBATION_CONFIRMATION_MANAGEMENT parent - do not create a
            // new parent group.
            Def("Probation & Confirmation", AppFeatureConstants.PROBATION_CONFIRMATION_MANAGEMENT, "", "",
                null, "bi bi-person-check", AppFeatureType.Transaction, 120);

            Def("Probation Confirmation", AppFeatureConstants.PROBATION_CONFIRMATION,
                AppFeatureConstants.PROBATION_CONFIRMATION_CONTROLLER, AppFeatureConstants.PROBATION_CONFIRMATION_ACTION,
                AppFeatureConstants.PROBATION_CONFIRMATION_MANAGEMENT, "bi bi-person-check-fill", AppFeatureType.Transaction, 121,
                canAdd: true, canApprove: true);

            // PIP (Performance Improvement Plan) - Phase 2, a SIBLING
            // child feature under the SAME PROBATION_CONFIRMATION_MANAGEMENT
            // parent above (not a new parent). Creation (hand-off from an
            // Approved Probation Confirmation with Recommendation ==
            // PlaceOnPIP) has no maker-checker gate; the gate applies to
            // the final outcome resolution (propose/approve/reject) - see
            // Domain/Entities/PipRecord.cs / PipService.
            Def("PIP", AppFeatureConstants.PIP,
                AppFeatureConstants.PIP_CONTROLLER, AppFeatureConstants.PIP_ACTION,
                AppFeatureConstants.PROBATION_CONFIRMATION_MANAGEMENT, "bi bi-graph-up-arrow", AppFeatureType.Transaction, 122,
                canAdd: true, canApprove: true);

            // Employee Transfer - Phase 3, a SIBLING child feature under
            // the SAME PROBATION_CONFIRMATION_MANAGEMENT parent above (not
            // a new parent). MAKER proposes new Company/Branch/Department/
            // Designation/ReportingManager values for an Employee; a
            // DIFFERENT person as CHECKER must Approve/Reject before the
            // change is applied to the live Employee record - see
            // Domain/Entities/EmployeeTransfer.cs / EmployeeTransferService.
            Def("Employee Transfer", AppFeatureConstants.EMPLOYEE_TRANSFER,
                AppFeatureConstants.EMPLOYEE_TRANSFER_CONTROLLER, AppFeatureConstants.EMPLOYEE_TRANSFER_ACTION,
                AppFeatureConstants.PROBATION_CONFIRMATION_MANAGEMENT, "bi bi-arrow-left-right", AppFeatureType.Transaction, 123,
                canAdd: true, canApprove: true);

            // Employee Feedback - Phase 4, a SIBLING child feature under the
            // SAME PROBATION_CONFIRMATION_MANAGEMENT parent above (not a new
            // parent). UNLIKE the three phases above, this feature has NO
            // maker-checker workflow - plain CRUD (View/Create/Edit/Delete),
            // and a BROADER audience: Reporting Managers and Employees
            // (self-view) interact with it directly, not just HR - see the
            // dual RolePermission grant blocks below (hrManagerRole gets
            // full CRUD, employeeRole gets View/Create since Reporting
            // Managers giving feedback are ordinary Employee-role users in
            // this codebase, not a separate role).
            Def("Employee Feedback", AppFeatureConstants.EMPLOYEE_FEEDBACK,
                AppFeatureConstants.EMPLOYEE_FEEDBACK_CONTROLLER, AppFeatureConstants.EMPLOYEE_FEEDBACK_ACTION,
                AppFeatureConstants.PROBATION_CONFIRMATION_MANAGEMENT, "bi bi-chat-square-text-fill", AppFeatureType.Transaction, 124,
                canAdd: true, canEdit: true, canDelete: true);

            // Rejoining - Phase 5 (final), a SIBLING child feature under the
            // SAME PROBATION_CONFIRMATION_MANAGEMENT parent above (not a
            // new parent). Like Employee Feedback above, NO maker-checker
            // workflow - a single-step, HR-only rehire action for a FORMER
            // employee. Only View/Create are needed (canAdd: true; no
            // canEdit/canDelete) - rejoining history is an append-only
            // audit log - see Domain/Entities/RejoiningHistory.cs /
            // RejoiningService.
            Def("Rejoining", AppFeatureConstants.REJOINING,
                AppFeatureConstants.REJOINING_CONTROLLER, AppFeatureConstants.REJOINING_ACTION,
                AppFeatureConstants.PROBATION_CONFIRMATION_MANAGEMENT, "bi bi-arrow-repeat", AppFeatureType.Transaction, 125,
                canAdd: true);

            // ---------------- COMMUNICATION ----------------
            Def("Communication", AppFeatureConstants.COMMUNICATION, "", "",
                null, "bi bi-megaphone-fill", AppFeatureType.Transaction, 100);

            Def("Announcements", AppFeatureConstants.ANNOUNCEMENT,
                AppFeatureConstants.ANNOUNCEMENT_CONTROLLER, AppFeatureConstants.ANNOUNCEMENT_ACTION,
                AppFeatureConstants.COMMUNICATION, "bi bi-bullhorn-fill", AppFeatureType.Transaction, 101,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Events", AppFeatureConstants.EVENT,
                AppFeatureConstants.EVENT_CONTROLLER, AppFeatureConstants.EVENT_ACTION,
                AppFeatureConstants.COMMUNICATION, "bi bi-calendar3", AppFeatureType.Transaction, 102,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Notifications", AppFeatureConstants.NOTIFICATION,
                AppFeatureConstants.NOTIFICATION_CONTROLLER, AppFeatureConstants.NOTIFICATION_ACTION,
                AppFeatureConstants.COMMUNICATION, "bi bi-bell-fill", AppFeatureType.Transaction, 103);

            // ---------------- HELP & SUPPORT ----------------
            Def("Help & Support", AppFeatureConstants.HELP_SUPPORT, "", "",
                null, "bi bi-life-preserver", AppFeatureType.Transaction, 110);

            // Points at the admin-only "manage all tickets" screen
            // (SupportTicket/Index) - self-service employees reach their
            // own tickets via the ESS sidebar (SupportTicket/MyTickets)
            // instead, since Index is blocked for them by EssRestriction.
            Def("Support Tickets", AppFeatureConstants.SUPPORT_TICKET,
                AppFeatureConstants.SUPPORT_TICKET_CONTROLLER, AppFeatureConstants.SUPPORT_TICKET_ACTION,
                AppFeatureConstants.HELP_SUPPORT, "bi bi-ticket-detailed-fill", AppFeatureType.Transaction, 111,
                canAdd: true, canDelete: false);

            // Points at the admin "manage FAQ" screen (Faq/Index) -
            // everyone (including self-service) reaches the public list via
            // the ESS sidebar / Faq/Browse instead.
            Def("FAQ / Knowledge Base", AppFeatureConstants.FAQ,
                AppFeatureConstants.FAQ_CONTROLLER, AppFeatureConstants.FAQ_ACTION,
                AppFeatureConstants.HELP_SUPPORT, "bi bi-question-circle-fill", AppFeatureType.Master, 112,
                canAdd: true, canEdit: true, canDelete: true);

            // Help Center: reading screens are visible to everyone with View; authoring/publishing lives in HelpAdmin (Manage Documentation).
            Def("Help Center", AppFeatureConstants.HELP_CENTER,
                AppFeatureConstants.HELP_CENTER_CONTROLLER, AppFeatureConstants.HELP_CENTER_ACTION,
                AppFeatureConstants.HELP_SUPPORT, "bi bi-book-fill", AppFeatureType.Dashboard, 105);

            Def("User Manuals", AppFeatureConstants.HELP_MANUALS,
                AppFeatureConstants.HELP_CENTER_CONTROLLER, AppFeatureConstants.HELP_MANUALS_ACTION,
                AppFeatureConstants.HELP_SUPPORT, "bi bi-journal-text", AppFeatureType.Report, 106);

            Def("Workflow Guides", AppFeatureConstants.HELP_WORKFLOWS,
                AppFeatureConstants.HELP_CENTER_CONTROLLER, AppFeatureConstants.HELP_WORKFLOWS_ACTION,
                AppFeatureConstants.HELP_SUPPORT, "bi bi-diagram-3-fill", AppFeatureType.Report, 107);

            Def("Manage Documentation", AppFeatureConstants.HELP_MANAGE,
                AppFeatureConstants.HELP_MANAGE_CONTROLLER, AppFeatureConstants.HELP_MANAGE_ACTION,
                AppFeatureConstants.HELP_SUPPORT, "bi bi-pencil-square", AppFeatureType.Master, 113,
                canAdd: true, canEdit: true, canDelete: true, canApprove: true);

            // Security / Role / Permission menu items already exist from the
            // initial one-time seed above (see the "SECURITY" region).
            // Permission Management: the UI where the Permission master is
            // created from AppFeatures + Actions (no seeded permissions).
            Def("Permission Management", AppFeatureConstants.PERMISSION,
                AppFeatureConstants.PERMISSION_CONTROLLER, AppFeatureConstants.PERMISSION_ACTION,
                AppFeatureConstants.SECURITY, "bi bi-key-fill", AppFeatureType.Security, 23,
                canAdd: true, canEdit: true, canDelete: true);

            // Role menu entry becomes "Roles & Permissions".
            // It is now a GROUP (no controller of its own) with three entries:
            // Role List (the Roles & Permissions editor), Role Permissions and
            // User Roles (the matching tabs of the RBAC console).
            Def("Roles & Permissions", AppFeatureConstants.ROLE,
                "", "",
                AppFeatureConstants.SECURITY, "bi bi-shield-lock-fill", AppFeatureType.Security, 21,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Role List", AppFeatureConstants.ROLE_LIST,
                AppFeatureConstants.ROLE_CONTROLLER, AppFeatureConstants.ROLE_ACTION,
                AppFeatureConstants.ROLE, "bi bi-card-list", AppFeatureType.Security, 1);

            Def("Role Permissions", AppFeatureConstants.ROLE_PERMISSION_ASSIGN,
                AppFeatureConstants.RBAC_CONTROLLER, AppFeatureConstants.RBAC_ACTION,
                AppFeatureConstants.ROLE, "bi bi-shield-check", AppFeatureType.Security, 2,
                url: "/Rbac/Index#tab-roleperms");

            Def("User Roles", AppFeatureConstants.USER_ROLE_ASSIGN,
                AppFeatureConstants.RBAC_CONTROLLER, AppFeatureConstants.RBAC_ACTION,
                AppFeatureConstants.ROLE, "bi bi-people-fill", AppFeatureType.Security, 3,
                url: "/Rbac/Index#tab-userroles");

            // Feature Maintenance (AppFeatures screen) never had a menu entry
            // of its own - the controller/views have existed for a while but
            // were only reachable by typing the URL directly. Added here
            // (rather than the one-time seed above) so it also backfills
            // onto databases that were already seeded before this existed.
            Def("Feature Maintenance", AppFeatureConstants.APP_FEATURE,
                AppFeatureConstants.APP_FEATURE_CONTROLLER, AppFeatureConstants.APP_FEATURE_ACTION,
                AppFeatureConstants.SECURITY, "bi bi-diagram-3", AppFeatureType.Security, 25,
                canAdd: true, canEdit: true, canDelete: true);

            // RBAC console (summary, Role Permissions matrix, User Roles,
            // audit). System Configurator ONLY - RBAC is in the
            // systemConfiguratorOnlyFeatureIds carve-out in
            // ReconcilePermissionsAsync. This is the entry that adds the
            // menu item + View/Edit permissions on EXISTING databases
            // (SeedAsync only runs on a brand-new one).
            Def("RBAC Console", AppFeatureConstants.RBAC,
                AppFeatureConstants.RBAC_CONTROLLER, AppFeatureConstants.RBAC_ACTION,
                AppFeatureConstants.SECURITY, "bi bi-shield-check", AppFeatureType.Security, 24,
                canEdit: true);

            // Centralized Error Log - System Configurator/Super Admin only,
            // see AppFeatureConstants.ERROR_LOG's remarks. CanEdit backs the
            // "Resolve" action (updates IsResolved/ResolvedBy/ResolvedOn/
            // Remarks on an existing record, never creates/deletes one -
            // same reasoning as other single-step state-change screens in
            // this codebase using CanEdit rather than CanApprove).
            Def("Error Log", AppFeatureConstants.ERROR_LOG,
                AppFeatureConstants.ERROR_LOG_CONTROLLER, AppFeatureConstants.ERROR_LOG_ACTION,
                AppFeatureConstants.SYSTEM_MANAGEMENT, "bi bi-bug-fill", AppFeatureType.Report, 26,
                canEdit: true);

            // Database Management (Phase A) - System Configurator ONLY, same
            // carve-out as Error Log above (see the DATABASE_MANAGEMENT
            // exclusion further down in ReconcilePermissionsAsync's
            // fullAccessRoles loop). A single leaf menu item - the module's
            // Update/Backup/Restore/Swap/Settings screens are all tabs
            // inside one view (DatabaseManagement/Index.cshtml), not
            // separate AppFeature rows, matching every other tabbed module
            // in this codebase. CanEdit backs the Settings tab's Save
            // action.
            Def("Database Management", AppFeatureConstants.DATABASE_MANAGEMENT,
                AppFeatureConstants.DATABASE_MANAGEMENT_CONTROLLER, AppFeatureConstants.DATABASE_MANAGEMENT_ACTION,
                AppFeatureConstants.SYSTEM_MANAGEMENT, "bi bi-hdd-network-fill", AppFeatureType.Setting, 27,
                canEdit: true);


            // =====================================================
            // TAXATION
            // =====================================================

            // Parent Menu
            Def("Taxation", AppFeatureConstants.TAXATION, "", "",
                null, "bi bi-cash-stack", AppFeatureType.Transaction, 70);

            // Tax Slabs - Admin-only master data, plain CRUD.
            Def("Tax Slabs", AppFeatureConstants.TAX_SLAB,
                AppFeatureConstants.TAX_SLAB_CONTROLLER, AppFeatureConstants.TAX_SLAB_ACTION,
                AppFeatureConstants.TAXATION, "bi bi-bar-chart-steps", AppFeatureType.Master, 127,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Tax Computation", AppFeatureConstants.TAX_COMPUTATION,
                AppFeatureConstants.TAX_COMPUTATION_CONTROLLER, AppFeatureConstants.TAX_COMPUTATION_ACTION,
                AppFeatureConstants.TAXATION, "bi bi-calculator", AppFeatureType.Transaction, 129);

            // Income Tax, Investment Declaration, House Property, Other Income, TDS Projection, Tax Regime and Form 16 had menu entries
            // but no screens (404). They are no longer seeded and are hidden by the retire step after the reconcile loop below.

            // Tax Declaration
            Def("Tax Declaration", AppFeatureConstants.TAX_DECLARATION,
                AppFeatureConstants.TAX_DECLARATION_CONTROLLER,
                AppFeatureConstants.TAX_DECLARATION_ACTION,
                AppFeatureConstants.TAXATION,
                "bi bi-wallet-fill",
                AppFeatureType.Transaction,
                72,
                canAdd: true,
                canEdit: true,
                canDelete: true,
                // Approve = HR verifies/rejects declarations AND is the gate
                // TaxComputationService uses for compute/view-all.
                canApprove: true);

            // ---------------- LOAN & ADVANCE (Phase 10) ----------------
            // New top-level module (sibling of Taxation/Communication
            // above) - see AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT.
            // Masters (Loan Type/Advance Type/Loan Policy) are HR/Admin-
            // only CRUD, same shape as Tax Slabs above. Employee Loan /
            // Employee Advance are dual-audience like Tax Declaration -
            // every Employee needs Create/View on their OWN request
            // (self-service submission via the EmployeeLoanController/
            // EmployeeAdvanceController "self or HR" authorization check),
            // while HR Manager additionally holds View/Create/Approve
            // tenant-wide for the Maker-Checker workflow - see the dual
            // RolePermission grant blocks further down in this method.
            Def("Loan & Advance", AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "", "",
                null, "bi bi-cash-coin", AppFeatureType.Transaction, 140);

            Def("Loan Types", AppFeatureConstants.LOAN_TYPE,
                AppFeatureConstants.LOAN_TYPE_CONTROLLER, AppFeatureConstants.LOAN_TYPE_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-tags-fill", AppFeatureType.Master, 141,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Advance Types", AppFeatureConstants.ADVANCE_TYPE,
                AppFeatureConstants.ADVANCE_TYPE_CONTROLLER, AppFeatureConstants.ADVANCE_TYPE_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-tag-fill", AppFeatureType.Master, 142,
                canAdd: true, canEdit: true, canDelete: true);

            Def("Loan Policies", AppFeatureConstants.LOAN_POLICY,
                AppFeatureConstants.LOAN_POLICY_CONTROLLER, AppFeatureConstants.LOAN_POLICY_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-journal-check", AppFeatureType.Master, 143,
                canAdd: true, canEdit: true, canDelete: true);

            // Disbursement/Pre-Closure/Settlement are Finance-only actions
            // on an already-Approved EmployeeLoan - gated by Approve
            // permission on this SAME feature (no separate feature
            // constant), consistent with the EMPLOYEE_ADVANCE comment in
            // AppFeatureConstants.cs.
            Def("Employee Loans", AppFeatureConstants.EMPLOYEE_LOAN,
                AppFeatureConstants.EMPLOYEE_LOAN_CONTROLLER, AppFeatureConstants.EMPLOYEE_LOAN_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-cash-stack", AppFeatureType.Transaction, 144,
                canAdd: true, canApprove: true);

            Def("Employee Advances", AppFeatureConstants.EMPLOYEE_ADVANCE,
                AppFeatureConstants.EMPLOYEE_ADVANCE_CONTROLLER, AppFeatureConstants.EMPLOYEE_ADVANCE_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-wallet2", AppFeatureType.Transaction, 145,
                canAdd: true, canApprove: true);

            Def("Loan & Advance Dashboard", AppFeatureConstants.LOAN_ADVANCE_DASHBOARD,
                AppFeatureConstants.LOAN_ADVANCE_DASHBOARD_CONTROLLER, AppFeatureConstants.LOAN_ADVANCE_DASHBOARD_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-speedometer2", AppFeatureType.Dashboard, 146);

            Def("Loan & Advance Reports", AppFeatureConstants.LOAN_ADVANCE_REPORT,
                AppFeatureConstants.LOAN_ADVANCE_REPORT_CONTROLLER, AppFeatureConstants.LOAN_ADVANCE_REPORT_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-file-earmark-bar-graph", AppFeatureType.Report, 147,
                canExport: true, canPrint: true);

            // Read-only, Auditor/Admin-gated - see Domain/Entities/LoanAdvanceAuditLog.cs.
            Def("Loan & Advance Audit Log", AppFeatureConstants.LOAN_ADVANCE_AUDIT_LOG,
                AppFeatureConstants.LOAN_ADVANCE_AUDIT_LOG_CONTROLLER, AppFeatureConstants.LOAN_ADVANCE_AUDIT_LOG_ACTION,
                AppFeatureConstants.LOAN_ADVANCE_MANAGEMENT, "bi bi-shield-lock-fill", AppFeatureType.Report, 148);

            // ---------------- RECONCILE (upsert by Code) ----------------
            var existing = await context.AppFeatures.ToListAsync();

            var existingByCode = existing
                .Where(f => !string.IsNullOrEmpty(f.Code))
                .GroupBy(f => f.Code)
                .ToDictionary(g => g.Key, g => g.First());

            string? FinalId(string? code)
            {
                if (string.IsNullOrEmpty(code)) return null;
                if (existingByCode.TryGetValue(code, out var e)) return e.Id;
                var d = desired.FirstOrDefault(x => x.Code == code);
                return d?.Id;
            }

            foreach (var d in desired)
            {
                var parentFinalId = FinalId(d.ParentFeatureId);

                if (existingByCode.TryGetValue(d.Code, out var current))
                {
                    current.Name = d.Name;
                    current.Module = d.Module;
                    current.ControllerName = d.ControllerName;
                    current.ActionName = d.ActionName;
                    // Only a Def that explicitly passes a url overrides it, so
                    // URLs edited in Feature Maintenance are never wiped.
                    if (d.Url != null) current.Url = d.Url;
                    current.ParentFeatureId = parentFinalId;
                    current.Icon = d.Icon;
                    current.DisplayOrder = d.DisplayOrder;
                    current.AppFeatureType = d.AppFeatureType;
                    current.IsMenu = d.IsMenu;
                    current.IsVisible = d.IsVisible;
                    current.IsActive = d.IsActive;
                    current.CanView = d.CanView;
                    current.CanAdd = d.CanAdd;
                    current.CanEdit = d.CanEdit;
                    current.CanDelete = d.CanDelete;
                    current.CanApprove = d.CanApprove;
                    current.CanExport = d.CanExport;
                    current.CanPrint = d.CanPrint;
                    current.ModifiedBy = "System";
                    current.ModifiedOn = DateTime.UtcNow;
                    context.AppFeatures.Update(current);
                }
                else
                {
                    d.ParentFeatureId = parentFinalId;
                    await context.AppFeatures.AddAsync(d);
                }
            }

            // Retire the legacy standalone "Taxation" menu row (an older seed used a different
            // Code for it). It duplicated the real Taxation module (TAXATION) in the sidebar.
            // Matched by name so it works whatever Code the old row carries; hidden, not deleted,
            // so any RolePermission rows pointing at it stay valid.
            var retiredCodes = new HashSet<string>
            {
                AppFeatureConstants.INCOME_TAX, AppFeatureConstants.INVESTMENT_DECLARATION, AppFeatureConstants.HOUSE_PROPERTY,
                AppFeatureConstants.OTHER_INCOME, AppFeatureConstants.TDS_PROJECTION, AppFeatureConstants.TAX_REGIME, AppFeatureConstants.FORM_16
            };
            foreach (var legacy in existing.Where(f =>
                         (string.Equals(f.Name, "Taxation", StringComparison.OrdinalIgnoreCase) && f.Code != AppFeatureConstants.TAXATION) ||
                         (f.Code != null && retiredCodes.Contains(f.Code))))
            {
                legacy.IsMenu = false;
                legacy.IsVisible = false;
                legacy.IsActive = false;
                legacy.ModifiedBy = "System";
                legacy.ModifiedOn = DateTime.UtcNow;
                context.AppFeatures.Update(legacy);
            }

            await context.SaveChangesAsync();
        }

    }
}
