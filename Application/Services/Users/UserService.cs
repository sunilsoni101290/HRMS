using Application.DTOs.Auth;
using Application.DTOs.Users;
using Application.Interfaces.Users;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Application.Services.Permissions;
using Application.Interfaces.Rbac;

namespace Application.Services.Users
{
    public class UserService : IUserService
    {
        private readonly ApplicationDbContext _context;
        private readonly IRbacAuditService _audit;

        public UserService(ApplicationDbContext context, IRbacAuditService audit)
        {
            _context = context;
            _audit = audit;
        }

        #region Get All

        public async Task<List<UserListDto>> GetAllAsync(string actingUserId)
        {
            try
            {
                var actingIsSystemConfigurator = await IsSystemConfiguratorAsync(actingUserId);

                var query = _context.Users
                    .AsNoTracking()
                    .Include(x => x.Employee).ThenInclude(e => e.Designation)
                    .Include(x => x.UserRoles.Where(ur => !ur.IsDeleted)).ThenInclude(ur => ur.Role)
                    .Include(x => x.Company)
                    .Include(x => x.Branch)
                    .Include(x => x.Tenant)
                    .Where(x => !x.IsDeleted)
                    .AsQueryable();

                // System Configurator accounts are invisible to a
                // non-System-Configurator caller (requirement: filtered at
                // the query/database level, not after materializing -
                // translates to a SQL WHERE/NOT EXISTS, never an
                // in-memory .Where after ToListAsync).
                if (!actingIsSystemConfigurator)
                {
                    query = query.Where(x => !x.UserRoles.Any(ur =>
                        !ur.IsDeleted && ur.Role.Code == ConstantHelper.SYSTEM_CONFIGURATOR));
                }

                var users = await query
                    .OrderByDescending(x => x.CreatedOn)
                    .ToListAsync();

                // string.Join over a navigation collection can't translate
                // to SQL, so the role-name rollup happens client-side after
                // the query materializes.
                return users.Select(x => new UserListDto
                {
                    Id = x.Id,
                    Username = x.Username,
                    Email = x.Email,
                    PhoneNumber = x.PhoneNumber,

                    RoleId = x.UserRoles.Select(ur => ur.RoleId).FirstOrDefault(),
                    RoleName = string.Join(", ", x.UserRoles.Select(ur => ur.Role?.Name).Where(n => !string.IsNullOrEmpty(n))),

                    Designation = x.Employee != null && x.Employee.Designation != null
                        ? x.Employee.Designation.Name : "",

                    TenantId = x.TenantId,
                    TenantName = x.Tenant != null ? x.Tenant.Name : null,

                    CompanyId = x.CompanyId,
                    CompanyName = x.Company != null ? x.Company.Name : null,

                    BranchId = x.BranchId,
                    BranchName = x.Branch != null ? x.Branch.Name : null,

                    EmployeeId = x.EmployeeId,
                    EmployeeName = x.Employee != null
                        ? x.Employee.FirstName + " " + x.Employee.LastName : null,

                    EmailConfirmed = x.EmailConfirmed,
                    PhoneConfirmed = x.PhoneConfirmed,
                    IsLocked = x.IsLocked,
                    AccessFailedCount = x.AccessFailedCount,
                    LastLoginDate = x.LastLoginDate,
                    LastLoginIP = x.LastLoginIP,
                    PasswordChangedOn = x.PasswordChangedOn,
                    IsActive = x.IsActive,
                    CreatedDate = x.CreatedOn,
                    CreatedBy = x.CreatedBy
                }).ToList();
            }
            catch (Exception)
            {
                return new List<UserListDto>();
            }
        }

        #endregion

        #region Get By Id

        public async Task<UserDto> GetByIdAsync(string id, string actingUserId)
        {
            try
            {
                var user = await _context.Users
                    .AsNoTracking()
                    .Include(x => x.UserRoles)
                    .Include(x => x.Employee)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (user == null)
                    return null;

                // A non-System-Configurator caller must not be able to
                // fetch a System Configurator account directly by id -
                // treated identically to a genuinely missing id (null),
                // never a different error, so the caller can't tell the
                // two apart.
                if (!await CanSeeTargetAsync(actingUserId, id))
                    return null;

                return new UserDto
                {
                    Id = user.Id,
                    Username = user.Username,
                    Email = user.Email,
                    PhoneNumber = user.PhoneNumber,
                    RoleIds = user.UserRoles.Where(ur => !ur.IsDeleted).Select(ur => ur.RoleId).ToList(),
                    CompanyId = user.CompanyId,
                    BranchId = user.BranchId,
                    EmployeeId = user.EmployeeId,
                    EmployeeName = user.Employee != null
                        ? user.Employee.FirstName + " " + user.Employee.LastName : null,
                    IsActive = user.IsActive,
                    IsLocked = user.IsLocked,
                    TenantId = user.TenantId
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        #endregion

        #region Create

        public async Task<string> CreateAsync(UserDto dto)
        {
            try
            {
                var exists = await _context.Users
                    .AnyAsync(x => x.Username == dto.Username && !x.IsDeleted);

                if (exists)
                    return "Username already exists.";

                var user = new User
                {
                    Id = IDManager.GetNewId(new User()),
                    Username = dto.Username,
                    Email = dto.Email,
                    PhoneNumber = dto.PhoneNumber,
                    PasswordHash = PasswordHelper.HashPassword(
                        string.IsNullOrWhiteSpace(dto.Password) ? "Welcome@123" : dto.Password),
                    PasswordChangedOn = DateTime.UtcNow,
                    EmailConfirmed = true,
                    PhoneConfirmed = false,
                    IsLocked = false,
                    TenantId = dto.TenantId,
                    CompanyId = dto.CompanyId,
                    BranchId = dto.BranchId,
                    EmployeeId = dto.EmployeeId,
                    IsActive = dto.IsActive,
                    CreatedBy = dto.CreatedBy
                };

                await _context.Users.AddAsync(user);

                var roleIds = (dto.RoleIds ?? new List<string>()).Where(r => !string.IsNullOrEmpty(r)).Distinct().ToList();

                foreach (var roleId in roleIds)
                {
                    await _context.UserRoles.AddAsync(new UserRole
                    {
                        Id = IDManager.GetNewId(new UserRole()),
                        UserId = user.Id,
                        RoleId = roleId,
                        TenantId = dto.TenantId,
                        CreatedBy = dto.CreatedBy
                    });
                }

                await _context.SaveChangesAsync();
                return user.Id;
            }
            catch (Exception ex)
            {
                return ex.ToString();
            }
        }

        #endregion

        #region Update

        public async Task<string> UpdateAsync(string id, UserDto dto, string actingUserId)
        {
            try
            {
                var user = await _context.Users
                    .Include(x => x.UserRoles)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (user == null)
                    return "User Not Found";

                // Same "not found" treatment as GetByIdAsync above - a
                // non-System-Configurator caller cannot edit a System
                // Configurator account, and gets exactly the same result
                // string a genuinely missing id would produce.
                if (!await CanSeeTargetAsync(actingUserId, id))
                    return "User Not Found";

                user.Username = dto.Username;
                user.Email = dto.Email;
                user.PhoneNumber = dto.PhoneNumber;
                user.CompanyId = dto.CompanyId;
                user.BranchId = dto.BranchId;
                user.EmployeeId = dto.EmployeeId;
                user.IsActive = dto.IsActive;
                user.IsLocked = dto.IsLocked;
                user.TenantId = dto.TenantId;
                user.ModifiedBy = dto.ModifiedBy;
                user.ModifiedOn = DateTime.UtcNow;

                // Replace role assignment(s) wholesale with whatever was submitted.
                var roleIds = (dto.RoleIds ?? new List<string>()).Where(r => !string.IsNullOrEmpty(r)).Distinct().ToList();
                var previousRoleIds = user.UserRoles.Where(ur => !ur.IsDeleted).Select(ur => ur.RoleId).OrderBy(x => x).ToList();

                if (roleIds.Count > 0)
                {
                    _context.UserRoles.RemoveRange(user.UserRoles);

                    foreach (var roleId in roleIds)
                    {
                        await _context.UserRoles.AddAsync(new UserRole
                        {
                            Id = IDManager.GetNewId(new UserRole()),
                            UserId = user.Id,
                            RoleId = roleId,
                            TenantId = dto.TenantId,
                            CreatedBy = dto.ModifiedBy
                        });
                    }
                }

                _context.Users.Update(user);
                await _context.SaveChangesAsync();

                if (roleIds.Count > 0 && !previousRoleIds.SequenceEqual(roleIds.OrderBy(x => x)))
                {
                    PermissionCache.Reset();
                    await _audit.LogAsync("UserRole", user.Id, "Updated",
                        string.Join(",", previousRoleIds), string.Join(",", roleIds), dto.ModifiedBy, user.TenantId);
                }
                return user.Id;
            }
            catch (Exception ex)
            {
                return ex.ToString();
            }
        }

        #endregion

        #region Reset Password

        // Sets a new password for the user and returns it exactly once, in
        // memory, to the caller (which shows it to the admin one time and
        // never persists it in plaintext anywhere - only PasswordHash is
        // stored). If the admin supplied a specific password, it's
        // validated and used as-is; otherwise a random one is generated
        // server-side, same as before.
        public async Task<string> ResetPasswordAsync(string id, string? newPassword = null)
        {
            try
            {
                var user = await _context.Users
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (user == null)
                    return null;

                if (!string.IsNullOrWhiteSpace(newPassword))
                {
                    // Same minimum-length rule enforced for self-service
                    // password changes (AuthService.ChangePasswordAsync) -
                    // an admin-typed password shouldn't be held to a lower
                    // bar than one the user picks themselves.
                    if (newPassword.Length < 6)
                        throw new Exception("New password must be at least 6 characters.");
                }
                else
                {
                    newPassword = PasswordGenerator.GeneratePassword(10);
                }

                user.PasswordHash = PasswordHelper.HashPassword(newPassword);
                user.PasswordChangedOn = DateTime.UtcNow;
                user.ModifiedOn = DateTime.UtcNow;

                _context.Users.Update(user);
                await _context.SaveChangesAsync();
                return newPassword;
            }
            catch (Exception)
            {
                throw;
            }
        }

        #endregion

        #region Toggle Active / Lock

        public async Task<bool> ToggleActiveAsync(string id)
        {
            try
            {
                var user = await _context.Users
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (user == null) return false;

                user.IsActive = !user.IsActive;
                user.ModifiedOn = DateTime.UtcNow;

                _context.Users.Update(user);
                await _context.SaveChangesAsync();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async Task<bool> ToggleLockAsync(string id)
        {
            try
            {
                var user = await _context.Users
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (user == null) return false;

                user.IsLocked = !user.IsLocked;
                if (!user.IsLocked) user.AccessFailedCount = 0;
                user.ModifiedOn = DateTime.UtcNow;

                _context.Users.Update(user);
                await _context.SaveChangesAsync();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        #endregion

        #region Delete (Soft)

        public async Task<bool> DeleteAsync(string id, string actingUserId)
        {
            try
            {
                var user = await _context.Users
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (user == null) return false;

                // Same "not found" treatment as GetByIdAsync/UpdateAsync
                // above - a non-System-Configurator caller cannot delete a
                // System Configurator account.
                if (!await CanSeeTargetAsync(actingUserId, id))
                    return false;

                user.IsDeleted = true;
                user.IsActive = false;
                user.ModifiedOn = DateTime.UtcNow;

                _context.Users.Update(user);
                await _context.SaveChangesAsync();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        #endregion

        // ==================================================================
        // SYSTEM CONFIGURATOR VISIBILITY - a non-System-Configurator caller
        // must not be able to see or manage a System Configurator account
        // (list, details, edit, delete). A System Configurator caller sees/
        // manages everyone, including other System Configurator accounts
        // and their own, exactly as before this change.
        // ==================================================================

        private async Task<bool> IsSystemConfiguratorAsync(string? userId)
        {
            if (string.IsNullOrEmpty(userId))
                return false;

            return await (
                from ur in _context.UserRoles.AsNoTracking()
                join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where ur.UserId == userId && !ur.IsDeleted
                select r.Code
            ).AnyAsync(code => code == ConstantHelper.SYSTEM_CONFIGURATOR);
        }

        // True when actingUserId is allowed to see/act on targetUserId -
        // either actingUserId is itself System Configurator (sees
        // everyone), or targetUserId is not a System Configurator account.
        private async Task<bool> CanSeeTargetAsync(string? actingUserId, string targetUserId)
        {
            if (await IsSystemConfiguratorAsync(actingUserId))
                return true;

            return !await IsSystemConfiguratorAsync(targetUserId);
        }
    }
}
