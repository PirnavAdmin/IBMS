using System.Text.Json;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Discount;
using Billing.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Services;

public class DiscountSettingService : IDiscountSettingService
{
    private const decimal MaxFixedDiscountValue = 999_999_999.99m;
    private readonly IDiscountSettingRepository _repository;
    private readonly IAuditLogRepository? _auditLogRepository;
    private readonly IRoleRepository? _roleRepository;
    private readonly ILogger<DiscountSettingService> _logger;

    public DiscountSettingService(
        IDiscountSettingRepository repository,
        ILogger<DiscountSettingService> logger,
        IAuditLogRepository? auditLogRepository = null,
        IRoleRepository? roleRepository = null)
    {
        _repository = repository;
        _logger = logger;
        _auditLogRepository = auditLogRepository;
        _roleRepository = roleRepository;
    }

    public async Task<ApiResponse<DiscountConfigurationDto>> GetDiscountConfigurationAsync(int tenantId)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<DiscountConfigurationDto>.Fail("Invalid tenant identifier", "Tenant ID must be greater than zero.");
        }

        var setting = await _repository.GetByTenantIdAsync(tenantId);
        if (setting == null)
        {
            setting = CreateDefaultSetting(tenantId, useEmptyRoles: _roleRepository != null);
            await _repository.AddAsync(setting);
        }

        var dto = MapToDto(setting);
        dto.Roles = await BuildSynchronizedRolesAsync(tenantId, setting.RolesJson, setting.MaximumValue);
        return ApiResponse<DiscountConfigurationDto>.Ok(dto, "Discount configuration retrieved successfully.");
    }

    public async Task<ApiResponse<DiscountConfigurationDto>> UpdateDiscountConfigurationAsync(
        UpdateDiscountConfigurationRequest request,
        int tenantId,
        string? userName = null)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<DiscountConfigurationDto>.Fail("Invalid tenant identifier", "Tenant ID must be greater than zero.");
        }

        if (request == null)
        {
            return ApiResponse<DiscountConfigurationDto>.Fail("Validation failed", "Request body cannot be null.");
        }

        var setting = await _repository.GetByTenantIdForUpdateAsync(tenantId)
                      ?? await _repository.GetByTenantIdAsync(tenantId);

        if (setting == null)
        {
            setting = CreateDefaultSetting(tenantId);
            await _repository.AddAsync(setting);
        }

        // Concurrency check if RowVersion provided
        if (!string.IsNullOrWhiteSpace(request.RowVersion))
        {
            var currentBase64 = Convert.ToBase64String(BitConverter.GetBytes(setting.RowVersion.Ticks));
            if (!string.Equals(request.RowVersion.Trim(), currentBase64, StringComparison.Ordinal))
            {
                return ApiResponse<DiscountConfigurationDto>.Fail(
                    "A concurrency conflict occurred. The discount configuration was updated concurrently. Please reload and retry.",
                    errorCode: "CONCURRENCY_CONFLICT");
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var normalizedStatus = request.Status.Trim();
            if (!string.Equals(normalizedStatus, "Active", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(normalizedStatus, "Inactive", StringComparison.OrdinalIgnoreCase))
            {
                return ApiResponse<DiscountConfigurationDto>.Fail("Status must be either 'Active' or 'Inactive'.", errorCode: "VALIDATION_ERROR");
            }
            setting.Status = normalizedStatus;
        }

        if (!string.IsNullOrWhiteSpace(request.MaximumType))
            setting.MaximumType = request.MaximumType.Trim();

        if (request.MaximumValue.HasValue)
        {
            if (request.MaximumValue.Value < 0)
            {
                return ApiResponse<DiscountConfigurationDto>.Fail("Validation failed", "Maximum discount value must be non-negative.");
            }
            if (string.Equals(setting.MaximumType, "Percentage", StringComparison.OrdinalIgnoreCase) && request.MaximumValue.Value > 100)
            {
                return ApiResponse<DiscountConfigurationDto>.Fail("Validation failed", "Maximum discount percentage cannot exceed 100%.");
            }
            if (!string.Equals(setting.MaximumType, "Percentage", StringComparison.OrdinalIgnoreCase) && request.MaximumValue.Value > MaxFixedDiscountValue)
            {
                return ApiResponse<DiscountConfigurationDto>.Fail("Validation failed", "Maximum discount value cannot exceed 999,999,999.99.");
            }
            setting.MaximumValue = request.MaximumValue.Value;
        }

        if (!string.IsNullOrWhiteSpace(request.DiscountType))
            setting.DiscountType = request.DiscountType.Trim();

        if (!string.IsNullOrWhiteSpace(request.ApplicationLevel))
            setting.ApplicationLevel = request.ApplicationLevel.Trim();

        if (request.AllowLineLevel.HasValue)
            setting.AllowLineLevel = request.AllowLineLevel.Value;

        if (request.AllowInvoiceLevel.HasValue)
            setting.AllowInvoiceLevel = request.AllowInvoiceLevel.Value;

        if (request.EnforceMaximum.HasValue)
            setting.EnforceMaximum = request.EnforceMaximum.Value;

        if (request.AllowManualOverride.HasValue)
            setting.AllowManualOverride = request.AllowManualOverride.Value;

        if (request.RequireOverrideReason.HasValue)
            setting.RequireOverrideReason = request.RequireOverrideReason.Value;

        if (request.MinimumReasonLength.HasValue && request.MinimumReasonLength.Value > 0)
            setting.MinimumReasonLength = request.MinimumReasonLength.Value;

        if (request.Roles != null && request.Roles.Count > 0)
        {
            var isPercentage = string.Equals(setting.MaximumType, "Percentage", StringComparison.OrdinalIgnoreCase);
            foreach (var role in request.Roles)
            {
                if (role.Maximum < 0)
                {
                    return ApiResponse<DiscountConfigurationDto>.Fail("Validation failed", $"Maximum discount for role '{role.Role}' must be non-negative.");
                }
                if (isPercentage && role.CanApply && role.Maximum > 100)
                {
                    return ApiResponse<DiscountConfigurationDto>.Fail("Validation failed", $"Maximum discount percentage for role '{role.Role}' cannot exceed 100%.");
                }
                if (!isPercentage && role.CanApply && role.Maximum > MaxFixedDiscountValue)
                {
                    return ApiResponse<DiscountConfigurationDto>.Fail("Validation failed", $"Maximum discount value for role '{role.Role}' cannot exceed 999,999,999.99.");
                }
            }
            setting.RolesJson = JsonSerializer.Serialize(request.Roles);
        }

        setting.UpdatedAtUtc = DateTime.UtcNow;

        var updated = await _repository.UpdateAsync(setting);

        if (_auditLogRepository != null)
        {
            await _auditLogRepository.AddAsync(new AuditLog
            {
                TenantId = tenantId,
                EntityName = "DiscountSetting",
                EntityId = updated.Id.ToString(),
                Action = "UPDATE",
                UserName = userName ?? "System",
                Timestamp = DateTime.UtcNow,
                Changes = $"Updated discount configuration: Max={updated.MaximumValue} ({updated.MaximumType}), Status='{updated.Status}'."
            });
        }

        var dto = MapToDto(updated);
        dto.Roles = await BuildSynchronizedRolesAsync(tenantId, updated.RolesJson, updated.MaximumValue);
        return ApiResponse<DiscountConfigurationDto>.Ok(dto, "Discount configuration updated successfully.");
    }

    public async Task<ApiResponse<List<DiscountRolePermissionDto>>> GetRolePermissionsAsync(int tenantId)
    {
        var configResult = await GetDiscountConfigurationAsync(tenantId);
        if (!configResult.Success || configResult.Data == null)
        {
            return ApiResponse<List<DiscountRolePermissionDto>>.Fail(configResult.Message);
        }

        return ApiResponse<List<DiscountRolePermissionDto>>.Ok(configResult.Data.Roles, "Role permissions retrieved successfully.");
    }

    public async Task<ApiResponse<List<DiscountRolePermissionDto>>> UpdateRolePermissionsAsync(
        UpdateDiscountRolePermissionsRequest request,
        int tenantId,
        string? userName = null)
    {
        if (request?.Roles == null || request.Roles.Count == 0)
        {
            return ApiResponse<List<DiscountRolePermissionDto>>.Fail("Validation failed", "Roles list cannot be empty.");
        }

        var updateReq = new UpdateDiscountConfigurationRequest
        {
            Roles = request.Roles
        };

        var configResult = await UpdateDiscountConfigurationAsync(updateReq, tenantId, userName);
        if (!configResult.Success || configResult.Data == null)
        {
            return ApiResponse<List<DiscountRolePermissionDto>>.Fail(configResult.Message);
        }

        return ApiResponse<List<DiscountRolePermissionDto>>.Ok(configResult.Data.Roles, "Role permissions updated successfully.");
    }

    public async Task<ApiResponse<ValidateDiscountResultDto>> ValidateMaxDiscountAsync(
        ValidateDiscountRequest request,
        int tenantId,
        string? userRole = null)
    {
        if (request == null)
        {
            return ApiResponse<ValidateDiscountResultDto>.Fail("Validation failed", "Request cannot be null.");
        }

        var configRes = await GetDiscountConfigurationAsync(tenantId);
        var config = configRes.Data ?? MapToDto(CreateDefaultSetting(tenantId));

        if (request.Value < 0)
        {
            return ApiResponse<ValidateDiscountResultDto>.Ok(new ValidateDiscountResultDto
            {
                IsValid = false,
                ConfiguredMaximum = config.MaximumValue,
                Message = "Discount value cannot be negative."
            });
        }

        if (!string.Equals(config.Status, "Active", StringComparison.OrdinalIgnoreCase) && request.Value > 0)
        {
            return ApiResponse<ValidateDiscountResultDto>.Ok(new ValidateDiscountResultDto
            {
                IsValid = false,
                ExceedsMaximum = true,
                ConfiguredMaximum = config.MaximumValue,
                Message = "Discounts are currently disabled in organization settings."
            });
        }

        var roleName = !string.IsNullOrWhiteSpace(request.Role) ? request.Role.Trim() : (userRole ?? "Billing User");
        var matchedRole = ResolveRolePermission(config.Roles, roleName, config.MaximumValue);

        var result = new ValidateDiscountResultDto
        {
            ConfiguredMaximum = config.MaximumValue,
            RoleMaximum = matchedRole.Maximum
        };

        if ((!matchedRole.CanApply || !string.Equals(matchedRole.Status ?? "Active", "Active", StringComparison.OrdinalIgnoreCase)) && request.Value > 0)
        {
            result.IsValid = false;
            result.ExceedsMaximum = true;
            result.Message = $"Role '{matchedRole.Role}' does not have permission to apply discounts.";
            return ApiResponse<ValidateDiscountResultDto>.Ok(result);
        }

        bool configIsPercentage = !IsFixedType(config.MaximumType);
        bool requestIsFixed = IsFixedType(request.DiscountType);

        if (request.InvoiceAmount.HasValue && request.InvoiceAmount.Value <= 0 && request.Value > 0)
        {
            result.IsValid = false;
            result.ExceedsMaximum = true;
            result.Message = "Cannot apply a discount when the invoice subtotal is zero.";
            return ApiResponse<ValidateDiscountResultDto>.Ok(result);
        }

        decimal comparableValue = request.Value;
        decimal? computedFixedAmount = null;
        decimal? computedPercentage = null;

        if (configIsPercentage && requestIsFixed && request.InvoiceAmount.HasValue && request.InvoiceAmount.Value > 0)
        {
            computedPercentage = Math.Round((request.Value / request.InvoiceAmount.Value) * 100m, 4);
            comparableValue = computedPercentage.Value;
        }
        else if (!configIsPercentage && !requestIsFixed && request.InvoiceAmount.HasValue && request.InvoiceAmount.Value > 0)
        {
            computedFixedAmount = Math.Round((request.Value / 100m) * request.InvoiceAmount.Value, 2);
            comparableValue = computedFixedAmount.Value;
        }

        // Compare against role maximum and configured org maximum
        bool exceedsRole = comparableValue > matchedRole.Maximum;
        bool exceedsOrg = config.EnforceMaximum && comparableValue > config.MaximumValue;

        if (exceedsRole || exceedsOrg)
        {
            result.ExceedsMaximum = true;
            result.RequiresOverride = true;
            result.RequiresReason = config.RequireOverrideReason || matchedRole.RequiresReason;

            if (request.IsManualOverride)
            {
                if (!config.AllowManualOverride || !matchedRole.CanOverride)
                {
                    result.IsValid = false;
                    result.Message = $"Role '{matchedRole.Role}' is not permitted to override maximum discount limits.";
                    return ApiResponse<ValidateDiscountResultDto>.Ok(result);
                }

                if (result.RequiresReason)
                {
                    if (string.IsNullOrWhiteSpace(request.OverrideReason) || request.OverrideReason.Trim().Length < config.MinimumReasonLength)
                    {
                        result.IsValid = false;
                        result.Message = $"Manual override requires an override reason of at least {config.MinimumReasonLength} characters.";
                        return ApiResponse<ValidateDiscountResultDto>.Ok(result);
                    }
                }

                result.IsValid = true;
                result.Message = "Discount exceeds standard maximum but manual override is valid and accepted.";
                return ApiResponse<ValidateDiscountResultDto>.Ok(result);
            }

            result.IsValid = false;
            string requestedDisplay = FormatDiscountDisplay(request.Value, requestIsFixed, computedPercentage, computedFixedAmount);
            string roleLimitDisplay = configIsPercentage ? $"{matchedRole.Maximum}%" : $"₹{matchedRole.Maximum}";
            string orgLimitDisplay = configIsPercentage ? $"{config.MaximumValue}%" : $"₹{config.MaximumValue}";

            result.Message = exceedsRole
                ? $"Requested discount of {requestedDisplay} exceeds the maximum of {roleLimitDisplay} allowed for role '{matchedRole.Role}'."
                : $"Requested discount of {requestedDisplay} exceeds the organization maximum limit of {orgLimitDisplay}.";

            return ApiResponse<ValidateDiscountResultDto>.Ok(result);
        }

        result.IsValid = true;
        result.ExceedsMaximum = false;
        result.RequiresOverride = false;
        result.RequiresReason = false;
        result.Message = "Discount is within allowed limits.";

        return ApiResponse<ValidateDiscountResultDto>.Ok(result);
    }

    private async Task<List<DiscountRolePermissionDto>> BuildSynchronizedRolesAsync(
        int tenantId,
        string? rolesJson,
        decimal orgMaximum)
    {
        if (_roleRepository == null)
        {
            var raw = DeserializeRolesRaw(rolesJson);
            return raw.Count > 0 ? raw : GetDefaultRoles();
        }

        var dbRoles = await _roleRepository.GetAllAsync(tenantId);
        return SynchronizeCreatedRoles(dbRoles, tenantId, rolesJson, orgMaximum);
    }

    internal static List<DiscountRolePermissionDto> SynchronizeCreatedRoles(
        IEnumerable<Role> dbRoles,
        int tenantId,
        string? savedRolesJson,
        decimal orgMaximum)
    {
        var savedRoles = DeserializeRolesRaw(savedRolesJson);
        var defaultCap = orgMaximum > 0 ? Math.Min(orgMaximum, 10.0m) : 10.0m;

        var createdRoles = dbRoles
            .Where(r => !r.IsSystemRole && (r.TenantId == null || r.TenantId == tenantId))
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return createdRoles.Select(role =>
        {
            var roleIdStr = role.Id.ToString();
            var existing = savedRoles.FirstOrDefault(s =>
                string.Equals(s.Id, roleIdStr, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.Role, role.Name, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                return new DiscountRolePermissionDto
                {
                    Id = roleIdStr,
                    Role = role.Name,
                    CanApply = existing.CanApply,
                    Maximum = existing.Maximum,
                    CanOverride = existing.CanOverride,
                    RequiresReason = existing.RequiresReason,
                    Status = string.Equals(existing.Status, "Inactive", StringComparison.OrdinalIgnoreCase) ? "Inactive" : "Active"
                };
            }

            return new DiscountRolePermissionDto
            {
                Id = roleIdStr,
                Role = role.Name,
                CanApply = true,
                Maximum = defaultCap,
                CanOverride = false,
                RequiresReason = false,
                Status = "Active"
            };
        }).ToList();
    }

    internal static DiscountRolePermissionDto ResolveRolePermission(
        IEnumerable<DiscountRolePermissionDto>? roles,
        string? roleName,
        decimal fallbackOrgMaximum = 10.0m)
    {
        var roleList = roles?.ToList() ?? new List<DiscountRolePermissionDto>();
        var candidate = !string.IsNullOrWhiteSpace(roleName) ? roleName.Trim() : "Billing User";

        var direct = roleList.FirstOrDefault(r =>
            string.Equals(r.Role, candidate, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Id, candidate, StringComparison.OrdinalIgnoreCase));
        if (direct != null)
        {
            return direct;
        }

        bool isSystemAdmin = candidate.ToLowerInvariant() is "tenantadmin" or "superadmin" or "systemadmin" or "owner" or "admin";
        bool hasLegacyDefaults = roleList.Any(r =>
            string.Equals(r.Id, "admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Id, "manager", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Id, "billing", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Id, "sales", StringComparison.OrdinalIgnoreCase));

        if (isSystemAdmin)
        {
            var legacyAdmin = roleList.FirstOrDefault(r => string.Equals(r.Id, "admin", StringComparison.OrdinalIgnoreCase));
            if (legacyAdmin != null)
            {
                return legacyAdmin;
            }

            return new DiscountRolePermissionDto
            {
                Id = "system-admin",
                Role = candidate,
                CanApply = true,
                Maximum = fallbackOrgMaximum,
                CanOverride = true,
                RequiresReason = false,
                Status = "Active"
            };
        }

        if (hasLegacyDefaults)
        {
            var mappedId = candidate.ToLowerInvariant() switch
            {
                "billingmanager" or "storemanager" or "manager" => "manager",
                "sales" or "salesuser" or "sales user" or "salesrep" => "sales",
                "user" or "accountant" or "cashier" or "billinguser" or "billing user" or "customer" => "billing",
                _ => "billing"
            };

            return roleList.FirstOrDefault(r => string.Equals(r.Id, mappedId, StringComparison.OrdinalIgnoreCase))
                   ?? roleList.FirstOrDefault(r => string.Equals(r.Id, "billing", StringComparison.OrdinalIgnoreCase))
                   ?? new DiscountRolePermissionDto { Id = "billing", Role = candidate, Maximum = 10.0m, CanApply = true, Status = "Active" };
        }

        bool isReadOnlyRole = candidate.ToLowerInvariant() is "viewer" or "customer";
        return new DiscountRolePermissionDto
        {
            Id = candidate.ToLowerInvariant(),
            Role = candidate,
            CanApply = !isReadOnlyRole,
            Maximum = isReadOnlyRole ? 0.0m : fallbackOrgMaximum,
            CanOverride = false,
            RequiresReason = false,
            Status = "Active"
        };
    }

    private static List<DiscountRolePermissionDto> DeserializeRolesRaw(string? rolesJson)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(rolesJson)
                ? JsonSerializer.Deserialize<List<DiscountRolePermissionDto>>(rolesJson) ?? new List<DiscountRolePermissionDto>()
                : new List<DiscountRolePermissionDto>();
        }
        catch
        {
            return new List<DiscountRolePermissionDto>();
        }
    }

    internal static List<DiscountRolePermissionDto> DeserializeRoles(string? rolesJson)
    {
        var raw = DeserializeRolesRaw(rolesJson);
        return raw.Count > 0 ? raw : GetDefaultRoles();
    }

    private static bool IsFixedType(string? discountType) =>
        !string.IsNullOrWhiteSpace(discountType) &&
        (string.Equals(discountType, "Fixed", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(discountType, "Fixed Amount", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(discountType, "FixedAmount", StringComparison.OrdinalIgnoreCase));

    private static string FormatDiscountDisplay(
        decimal value,
        bool isFixedRequest,
        decimal? computedPercentage,
        decimal? computedFixedAmount)
    {
        if (isFixedRequest)
        {
            return computedPercentage.HasValue
                ? $"₹{value:0.##} ({computedPercentage.Value:0.##}%)"
                : $"₹{value:0.##}";
        }

        return computedFixedAmount.HasValue
            ? $"{value}% (₹{computedFixedAmount.Value:0.##})"
            : $"{value}%";
    }

    private static DiscountSetting CreateDefaultSetting(int tenantId, bool useEmptyRoles = false)
    {
        return new DiscountSetting
        {
            TenantId = tenantId,
            Status = "Active",
            MaximumType = "Percentage",
            MaximumValue = 50.0m,
            DiscountType = "Percentage",
            ApplicationLevel = "Invoice Level",
            AllowLineLevel = true,
            AllowInvoiceLevel = true,
            EnforceMaximum = true,
            AllowManualOverride = true,
            RequireOverrideReason = true,
            MinimumReasonLength = 10,
            RolesJson = useEmptyRoles ? "[]" : JsonSerializer.Serialize(GetDefaultRoles()),
            CreatedAtUtc = DateTime.UtcNow,
            RowVersion = DateTime.UtcNow
        };
    }

    private static List<DiscountRolePermissionDto> GetDefaultRoles() => new()
    {
        new DiscountRolePermissionDto { Id = "admin", Role = "Admin", CanApply = true, Maximum = 50.0m, CanOverride = true, RequiresReason = true, Status = "Active" },
        new DiscountRolePermissionDto { Id = "manager", Role = "Manager", CanApply = true, Maximum = 30.0m, CanOverride = true, RequiresReason = true, Status = "Active" },
        new DiscountRolePermissionDto { Id = "billing", Role = "Billing User", CanApply = true, Maximum = 10.0m, CanOverride = false, RequiresReason = false, Status = "Active" },
        new DiscountRolePermissionDto { Id = "sales", Role = "Sales User", CanApply = false, Maximum = 0.0m, CanOverride = false, RequiresReason = false, Status = "Active" }
    };

    private static DiscountConfigurationDto MapToDto(DiscountSetting s)
    {
        List<DiscountRolePermissionDto> roles;
        try
        {
            roles = !string.IsNullOrWhiteSpace(s.RolesJson)
                ? JsonSerializer.Deserialize<List<DiscountRolePermissionDto>>(s.RolesJson) ?? GetDefaultRoles()
                : GetDefaultRoles();
        }
        catch
        {
            roles = GetDefaultRoles();
        }

        return new DiscountConfigurationDto
        {
            Id = s.Id,
            TenantId = s.TenantId,
            Status = s.Status,
            MaximumType = s.MaximumType,
            MaximumValue = s.MaximumValue,
            DiscountType = s.DiscountType,
            ApplicationLevel = s.ApplicationLevel,
            AllowLineLevel = s.AllowLineLevel,
            AllowInvoiceLevel = s.AllowInvoiceLevel,
            EnforceMaximum = s.EnforceMaximum,
            AllowManualOverride = s.AllowManualOverride,
            RequireOverrideReason = s.RequireOverrideReason,
            MinimumReasonLength = s.MinimumReasonLength,
            Roles = roles,
            CreatedAtUtc = s.CreatedAtUtc,
            UpdatedAtUtc = s.UpdatedAtUtc,
            RowVersion = Convert.ToBase64String(BitConverter.GetBytes(s.RowVersion.Ticks))
        };
    }
}
