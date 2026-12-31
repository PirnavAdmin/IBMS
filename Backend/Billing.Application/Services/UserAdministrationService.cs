using Billing.Application.Interfaces;
using Billing.Contracts.Administration;
using Billing.Domain.Entities;
using System.Text.RegularExpressions;

namespace Billing.Application.Services;

public class UserAdministrationService : IUserAdministrationService
{
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IUserSessionRepository? _userSessionRepository;

    public UserAdministrationService(
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        IUserSessionRepository? userSessionRepository = null)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _userSessionRepository = userSessionRepository;
    }

    public async Task<(List<UserDto> Users, int TotalCount)> GetUsersAsync(UserQueryParameters query)
    {
        var (users, total) = await _userRepository.GetPagedUsersAsync(
            query.Search,
            query.Status,
            query.Role,
            query.TenantId,
            query.IdentityType,
            query.PageNumber,
            query.PageSize
        );

        return (users.Select(MapToUserDto).ToList(), total);
    }

    public async Task<UserDto?> GetUserByIdAsync(int id)
    {
        var user = await _userRepository.GetByIdAsync(id);
        return user != null ? MapToUserDto(user) : null;
    }

    public async Task<(bool Success, string Message, UserDto? User)> CreateUserAsync(CreateUserRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.ApplicationId) && !IsValidApplicationId(request.ApplicationId))
        {
            return (false, "Application ID can contain letters and numbers only.", null);
        }

        var nameValidation = ValidateFullName(request.Name);
        if (!nameValidation.IsValid)
        {
            return (false, nameValidation.ErrorMessage, null);
        }

        var emailValidation = ValidateEmailAddress(request.Email);
        if (!emailValidation.IsValid)
        {
            return (false, emailValidation.ErrorMessage, null);
        }

        var normalizedEmail = request.Email.Trim().ToLower();
        var existing = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (existing != null)
        {
            return (false, "A user with this email address is already registered.", null);
        }

        var isPlatform = !string.Equals(request.IdentityType, "Host", StringComparison.OrdinalIgnoreCase);
        string passwordHash;

        if (isPlatform)
        {
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            {
                return (false, "Password must be at least 8 characters long for platform-owned identity.", null);
            }
            passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
        }
        else
        {
            // For host-owned identity, password is not used directly
            passwordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString());
        }

        var roles = request.Roles != null && request.Roles.Any()
            ? request.Roles.Select(r => r.Trim()).Distinct().ToList()
            : new List<string> { "User" };

        List<string> permissions;
        if (request.Permissions != null)
        {
            permissions = request.Permissions.Select(p => p.Trim()).Distinct().ToList();
        }
        else
        {
            permissions = await ResolvePermissionsForRolesAsync(roles);
        }

        var user = new User
        {
            Name = request.Name.Trim(),
            Username = normalizedEmail,
            Email = normalizedEmail,
            PasswordHash = passwordHash,
            TenantId = request.TenantId ?? 1,
            ApplicationId = string.IsNullOrWhiteSpace(request.ApplicationId) ? "IBMS" : request.ApplicationId.Trim(),
            IdentityType = isPlatform ? "Platform" : "Host",
            ExternalProvider = request.ExternalProvider?.Trim(),
            ExternalSubjectId = request.ExternalSubjectId?.Trim(),
            ExternalScopes = request.ExternalScopes?.Trim(),
            Status = string.Equals(request.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ? "Inactive" : "Active",
            Roles = roles,
            Permissions = permissions,
            CreatedAtUtc = DateTime.UtcNow
        };

        await _userRepository.AddAsync(user);

        var created = await _userRepository.GetByIdAsync(user.Id);
        return (true, "User created successfully.", created != null ? MapToUserDto(created) : MapToUserDto(user));
    }

    public async Task<(bool Success, string Message, UserDto? User)> UpdateUserAsync(int id, UpdateUserRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.ApplicationId) && !IsValidApplicationId(request.ApplicationId))
        {
            return (false, "Application ID can contain letters and numbers only.", null);
        }

        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
        {
            return (false, "User not found.", null);
        }

        if (!string.IsNullOrWhiteSpace(request.IdentityType))
        {
            var identityType = request.IdentityType.Trim();
            if (!string.Equals(identityType, "Platform", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(identityType, "Host", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Identity type must be Platform or Host.", null);
            }

            if (string.Equals(identityType, "Host", StringComparison.OrdinalIgnoreCase))
            {
                var provider = request.ExternalProvider?.Trim();
                var subjectId = request.ExternalSubjectId?.Trim();

                if (!string.Equals(user.IdentityType, "Host", StringComparison.OrdinalIgnoreCase))
                {
                    user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString());
                }

                user.IdentityType = "Host";
                user.ExternalProvider = string.IsNullOrWhiteSpace(provider) ? null : provider;
                user.ExternalSubjectId = string.IsNullOrWhiteSpace(subjectId) ? null : subjectId;
                user.ExternalScopes = request.ExternalScopes?.Trim();
            }
            else
            {
                var switchingFromHost = string.Equals(user.IdentityType, "Host", StringComparison.OrdinalIgnoreCase);
                if (switchingFromHost && string.IsNullOrWhiteSpace(request.Password))
                {
                    return (false, "A new password is required when changing a Host identity to Platform.", null);
                }

                if (!string.IsNullOrWhiteSpace(request.Password) && request.Password.Length < 8)
                {
                    return (false, "Password must be at least 8 characters long.", null);
                }

                user.IdentityType = "Platform";
                user.ExternalProvider = null;
                user.ExternalSubjectId = null;
                user.ExternalScopes = null;
                if (!string.IsNullOrWhiteSpace(request.Password))
                {
                    user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Name))
        {
            var nameValidation = ValidateFullName(request.Name);
            if (!nameValidation.IsValid)
            {
                return (false, nameValidation.ErrorMessage, null);
            }
            user.Name = request.Name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var emailValidation = ValidateEmailAddress(request.Email);
            if (!emailValidation.IsValid)
            {
                return (false, emailValidation.ErrorMessage, null);
            }

            var normalizedEmail = request.Email.Trim().ToLower();
            if (!string.Equals(user.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase))
            {
                var duplicate = await _userRepository.GetByEmailAsync(normalizedEmail);
                if (duplicate != null && duplicate.Id != id)
                {
                    return (false, "Another user is already registered with this email address.", null);
                }
                user.Email = normalizedEmail;
                if (string.IsNullOrWhiteSpace(user.Username) ||
                    user.Username.Contains('@', StringComparison.Ordinal))
                {
                    user.Username = normalizedEmail;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Username))
        {
            var normalizedUsername = request.Username.Trim().ToLowerInvariant();
            if (!string.Equals(normalizedUsername, user.Email, StringComparison.OrdinalIgnoreCase))
            {
                var usernameValidation = ValidateUsername(normalizedUsername);
                if (!usernameValidation.IsValid)
                {
                    return (false, usernameValidation.ErrorMessage, null);
                }
            }

            var duplicateByUsername = await _userRepository.GetByUsernameAsync(normalizedUsername);
            if (duplicateByUsername != null && duplicateByUsername.Id != id)
            {
                return (false, "This username is already taken. Please choose another username.", null);
            }

            var duplicateByEmail = await _userRepository.GetByEmailAsync(normalizedUsername);
            if (duplicateByEmail != null && duplicateByEmail.Id != id)
            {
                return (false, "This username conflicts with another user's email address.", null);
            }

            user.Username = normalizedUsername;
        }

        if (request.TenantId.HasValue)
        {
            user.TenantId = request.TenantId.Value;
        }

        if (!string.IsNullOrWhiteSpace(request.ApplicationId))
        {
            user.ApplicationId = request.ApplicationId.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var newStatus = string.Equals(request.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ? "Inactive" : "Active";
            if (newStatus == "Inactive" && user.Roles.Contains("SuperAdmin") && !await IsAnotherActiveRoleHolderAvailableAsync(id, "SuperAdmin"))
            {
                return (false, "Cannot deactivate or remove the last active Super Admin account.", null);
            }
            user.Status = newStatus;
        }

        if (request.Roles != null && request.Roles.Any())
        {
            var cleanRoles = request.Roles.Select(r => r.Trim()).Distinct().ToList();
            if (user.Roles.Contains("SuperAdmin") && !cleanRoles.Contains("SuperAdmin") && !await IsAnotherActiveRoleHolderAvailableAsync(id, "SuperAdmin"))
            {
                return (false, "Cannot remove the SuperAdmin role from the last active Super Admin account.", null);
            }

            user.Roles = cleanRoles;
            if (request.Permissions == null)
            {
                user.Permissions = await ResolvePermissionsForRolesAsync(user.Roles);
            }
        }

        if (request.Permissions != null)
        {
            user.Permissions = request.Permissions.Select(p => p.Trim()).Distinct().ToList();
        }

        user.UpdatedAtUtc = DateTime.UtcNow;
        await _userRepository.UpdateAsync(user);

        var updated = await _userRepository.GetByIdAsync(id);
        return (true, "User updated successfully.", updated != null ? MapToUserDto(updated) : MapToUserDto(user));
    }

    public async Task<(bool Success, string Message)> UpdateUserStatusAsync(int id, string status, int? callerUserId = null)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
        {
            return (false, "User not found.");
        }

        var normalizedStatus = string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase) ? "Inactive" : "Active";

        if (normalizedStatus == "Inactive")
        {
            var guardError = await ValidateSelfOrLastAdminChangeAsync(user, "deactivate", callerUserId);
            if (guardError != null)
            {
                return (false, guardError);
            }
        }

        user.Status = normalizedStatus;
        user.UpdatedAtUtc = DateTime.UtcNow;

        await _userRepository.UpdateAsync(user);

        if (normalizedStatus == "Inactive" && _userSessionRepository != null)
        {
            await _userSessionRepository.RevokeAllUserSessionsAsync(id, "Account deactivated by administrator.");
        }

        return (true, $"User status changed to '{normalizedStatus}' successfully.");
    }

    public async Task<(bool Success, string Message, UserDto? User)> AssignUserRolesAsync(int id, List<string> roles)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
        {
            return (false, "User not found.", null);
        }

        var cleanRoles = roles != null && roles.Any()
            ? roles.Select(r => r.Trim()).Distinct().ToList()
            : new List<string> { "User" };

        if (user.Roles.Contains("SuperAdmin") && !cleanRoles.Contains("SuperAdmin"))
        {
            if (!await IsAnotherActiveRoleHolderAvailableAsync(id, "SuperAdmin"))
            {
                return (false, "Cannot remove the SuperAdmin role from the last active Super Admin account.", null);
            }
        }

        user.Roles = cleanRoles;
        user.Permissions = await ResolvePermissionsForRolesAsync(cleanRoles);
        user.UpdatedAtUtc = DateTime.UtcNow;

        await _userRepository.UpdateAsync(user);

        var updated = await _userRepository.GetByIdAsync(id);
        return (true, "Roles assigned and permissions synchronized successfully.", updated != null ? MapToUserDto(updated) : MapToUserDto(user));
    }

    public async Task<(bool Success, string Message, UserDto? User)> AssignTenantAndAppAsync(int id, int? tenantId, string applicationId)
    {
        if (!string.IsNullOrWhiteSpace(applicationId) && !IsValidApplicationId(applicationId))
        {
            return (false, "Application ID can contain letters and numbers only.", null);
        }

        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
        {
            return (false, "User not found.", null);
        }

        user.TenantId = tenantId;
        user.ApplicationId = string.IsNullOrWhiteSpace(applicationId) ? "IBMS" : applicationId.Trim();
        user.UpdatedAtUtc = DateTime.UtcNow;

        await _userRepository.UpdateAsync(user);

        var updated = await _userRepository.GetByIdAsync(id);
        return (true, "Tenant and Application assigned successfully.", updated != null ? MapToUserDto(updated) : MapToUserDto(user));
    }

    public async Task<(bool Success, string Message, UserDto? User)> MapHostIdentityAsync(HostIdentityMappingRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.ApplicationId) && !IsValidApplicationId(request.ApplicationId))
        {
            return (false, "Application ID can contain letters and numbers only.", null);
        }

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return (false, "Email is required for host identity mapping.", null);
        }

        var normalizedEmail = request.Email.Trim().ToLower();

        // 1. Check if user already mapped by external provider & subject id
        var provider = request.ExternalProvider?.Trim();
        var subjectId = request.ExternalSubjectId?.Trim();
        var user = !string.IsNullOrWhiteSpace(provider) && !string.IsNullOrWhiteSpace(subjectId)
            ? await _userRepository.GetByExternalSubjectAsync(provider, subjectId)
            : null;
        user ??= await _userRepository.GetByEmailAsync(normalizedEmail);

        var roles = request.Roles != null && request.Roles.Any()
            ? request.Roles.Select(r => r.Trim()).Distinct().ToList()
            : new List<string> { "User" };

        var permissions = request.Permissions != null
            ? request.Permissions.Select(permission => permission.Trim()).Distinct().ToList()
            : await ResolvePermissionsForRolesAsync(roles);

        if (user != null)
        {
            user.IdentityType = "Host";
            user.ExternalProvider = provider;
            user.ExternalSubjectId = subjectId;
            user.ExternalScopes = request.ExternalScopes?.Trim();
            if (request.TenantId.HasValue) user.TenantId = request.TenantId.Value;
            if (!string.IsNullOrWhiteSpace(request.ApplicationId)) user.ApplicationId = request.ApplicationId.Trim();
            user.Roles = roles;
            user.Permissions = permissions;
            user.UpdatedAtUtc = DateTime.UtcNow;

            await _userRepository.UpdateAsync(user);
            var updated = await _userRepository.GetByIdAsync(user.Id);
            return (true, "Host identity mapped and user permissions updated successfully.", updated != null ? MapToUserDto(updated) : MapToUserDto(user));
        }

        // Provision new Host Identity User
        var newUser = new User
        {
            Name = string.IsNullOrWhiteSpace(request.Name) ? normalizedEmail.Split('@')[0] : request.Name.Trim(),
            Username = normalizedEmail,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()),
            IdentityType = "Host",
            ExternalProvider = provider,
            ExternalSubjectId = subjectId,
            ExternalScopes = request.ExternalScopes?.Trim(),
            TenantId = request.TenantId ?? 1,
            ApplicationId = string.IsNullOrWhiteSpace(request.ApplicationId) ? "IBMS" : request.ApplicationId.Trim(),
            Status = "Active",
            Roles = roles,
            Permissions = permissions,
            CreatedAtUtc = DateTime.UtcNow
        };

        await _userRepository.AddAsync(newUser);
        var created = await _userRepository.GetByIdAsync(newUser.Id);
        return (true, "Host identity mapped and new user profile provisioned successfully.", created != null ? MapToUserDto(created) : MapToUserDto(newUser));
    }

    public async Task<(bool Success, string Message)> DeleteUserAsync(int id, int? callerUserId = null)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
        {
            return (false, "User not found.");
        }

        var guardError = await ValidateSelfOrLastAdminChangeAsync(user, "delete", callerUserId);
        if (guardError != null)
        {
            return (false, guardError);
        }

        await _userRepository.DeleteAsync(user);
        return (true, "User deleted successfully.");
    }

    private async Task<string?> ValidateSelfOrLastAdminChangeAsync(User user, string actionVerb, int? callerUserId)
    {
        if (callerUserId.HasValue && callerUserId.Value == user.Id)
        {
            return $"You cannot {actionVerb} your own active account.";
        }

        if (user.Roles.Contains("SuperAdmin", StringComparer.OrdinalIgnoreCase) &&
            !await IsAnotherActiveRoleHolderAvailableAsync(user.Id, "SuperAdmin"))
        {
            return actionVerb == "delete"
                ? "Cannot delete the last active Super Admin account."
                : "Cannot deactivate or remove the last active Super Admin account.";
        }

        if (user.Roles.Contains("TenantAdmin", StringComparer.OrdinalIgnoreCase) &&
            user.TenantId.HasValue &&
            !await IsAnotherActiveRoleHolderAvailableAsync(user.Id, "TenantAdmin", user.TenantId.Value))
        {
            return $"Cannot {actionVerb} the last active Tenant Admin account for this tenant.";
        }

        return null;
    }

    private async Task<bool> IsAnotherActiveRoleHolderAvailableAsync(int currentUserId, string roleName, int? tenantId = null)
    {
        var (matches, _) = await _userRepository.GetPagedUsersAsync(null, "Active", roleName, tenantId, null, 1, 20);
        return matches.Any(u => u.Id != currentUserId && u.Roles.Any(r => string.Equals(r, roleName, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task<List<string>> ResolvePermissionsForRolesAsync(List<string> roleNames)
    {
        await _roleRepository.SeedDefaultRolesAndPermissionsAsync();
        var resolvedPermissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Admins and TenantAdmins have full access across the system
        if (roleNames.Any(r => r.Equals("Admin", StringComparison.OrdinalIgnoreCase) ||
                               r.Equals("TenantAdmin", StringComparison.OrdinalIgnoreCase) ||
                               r.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase)))
        {
            var allSystemPerms = await _roleRepository.GetAllPermissionsAsync();
            return allSystemPerms.Select(p => p.Code).Distinct().ToList();
        }

        var allRoles = await _roleRepository.GetAllAsync();
        foreach (var roleName in roleNames)
        {
            var matchedRole = allRoles.FirstOrDefault(r => string.Equals(r.Name, roleName, StringComparison.OrdinalIgnoreCase));
            if (matchedRole != null)
            {
                foreach (var rp in matchedRole.RolePermissions)
                {
                    if (rp.Permission != null && !string.IsNullOrWhiteSpace(rp.Permission.Code))
                    {
                        resolvedPermissions.Add(rp.Permission.Code);
                    }
                }
            }
        }

        // Fallback default if no permissions resolved
        if (!resolvedPermissions.Any())
        {
            resolvedPermissions.Add("billing.view");
            resolvedPermissions.Add("invoices.view");
        }

        return resolvedPermissions.ToList();
    }

    private static bool IsValidApplicationId(string value) => Regex.IsMatch(value.Trim(), @"^[A-Za-z0-9]+$");

    private static UserDto MapToUserDto(User user)
    {
        return new UserDto
        {
            Id = user.Id,
            Name = user.Name,
            Username = user.Username,
            Email = user.Email,
            TenantId = user.TenantId,
            TenantCode = user.Tenant?.TenantCode,
            TenantName = user.Tenant?.Name,
            ApplicationId = user.ApplicationId,
            Status = user.Status,
            IsActive = user.IsActive,
            IdentityType = user.IdentityType,
            ExternalProvider = user.ExternalProvider,
            ExternalSubjectId = user.ExternalSubjectId,
            ExternalScopes = user.ExternalScopes,
            Roles = user.Roles,
            Permissions = user.Permissions,
            CreatedAtUtc = user.CreatedAtUtc,
            UpdatedAtUtc = user.UpdatedAtUtc
        };
    }
    private static (bool IsValid, string ErrorMessage) ValidateFullName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 2)
        {
            return (false, "Enter a name with at least 2 characters.");
        }

        var trimmed = name.Trim();
        if (trimmed.Length > 100)
        {
            return (false, "Full Name cannot exceed 100 characters.");
        }

        var hasDigits = trimmed.Any(char.IsDigit);
        var hasSpecialChars = Regex.IsMatch(trimmed, @"[^\p{L}\p{M}\d\s.'\u2019\u02bc\p{Pd}-]");
        var startsWithLetter = Regex.IsMatch(trimmed, @"^[\p{L}\p{M}]");

        if (hasDigits && (hasSpecialChars || (!startsWithLetter && Regex.IsMatch(trimmed, @"[\p{L}\p{M}]"))))
        {
            return (false, "Full Name should not contain numbers or special characters.");
        }

        if (hasDigits && hasSpecialChars)
        {
            return (false, "Full Name should not contain numbers or special characters.");
        }

        if (hasDigits)
        {
            return (false, "Full Name must not contain numbers.");
        }

        if (hasSpecialChars || !startsWithLetter)
        {
            return (false, "Full Name should not contain special characters.");
        }

        return (true, string.Empty);
    }

    public static (bool IsValid, string ErrorMessage) ValidateUsername(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return (false, "Username is required.");
        }

        var trimmed = username.Trim();
        if (trimmed.Length < 3 || trimmed.Length > 50)
        {
            return (false, "Username must be between 3 and 50 characters.");
        }

        if (!Regex.IsMatch(trimmed, @"^[a-zA-Z0-9][a-zA-Z0-9._-]{2,49}$"))
        {
            return (false, "Username can only contain letters, numbers, dots, underscores, and hyphens, and must start with a letter or number.");
        }

        return (true, string.Empty);
    }

    public static (bool IsValid, string ErrorMessage) ValidateEmailAddress(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return (false, "A valid email address is required.");
        }

        var trimmed = email.Trim();
        var atIndex = trimmed.IndexOf('@');
        if (atIndex <= 0 || atIndex != trimmed.LastIndexOf('@'))
        {
            return (false, "A valid email address is required.");
        }

        var localPart = trimmed.Substring(0, atIndex);

        if (Regex.IsMatch(localPart, @"[^a-zA-Z0-9._+-]"))
        {
            return (false, "Special characters are not allowed in the email address format.");
        }

        if (localPart.StartsWith('.') || localPart.EndsWith('.') || localPart.Contains(".."))
        {
            return (false, "Special characters are not allowed in the email address format.");
        }

        if (!Regex.IsMatch(trimmed, @"^[a-zA-Z0-9]+([._+-][a-zA-Z0-9]+)*@[a-zA-Z0-9]+([.-][a-zA-Z0-9]+)*\.[a-zA-Z]{2,}$"))
        {
            return (false, "A valid email address is required.");
        }

        return (true, string.Empty);
    }
}