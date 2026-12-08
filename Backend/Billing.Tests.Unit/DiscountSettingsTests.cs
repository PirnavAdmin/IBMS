using Billing.Application.Services;
using Billing.Contracts.Discount;
using Billing.Domain.Entities;
using Billing.Tests.Unit.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Billing.Tests.Unit;

public class DiscountSettingsTests
{
    private readonly FakeDiscountSettingRepository _settingRepository;
    private readonly FakeAuditLogRepository _auditLogRepository;
    private readonly DiscountSettingService _service;

    public DiscountSettingsTests()
    {
        _settingRepository = new FakeDiscountSettingRepository();
        _auditLogRepository = new FakeAuditLogRepository();
        _service = new DiscountSettingService(
            _settingRepository,
            NullLogger<DiscountSettingService>.Instance,
            _auditLogRepository);
    }

    [Fact]
    public async Task GetDiscountConfiguration_ReturnsDefaultConfig_WhenNotConfigured()
    {
        var result = await _service.GetDiscountConfigurationAsync(tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("Active", result.Data.Status);
        Assert.Equal("Percentage", result.Data.MaximumType);
        Assert.Equal(50.0m, result.Data.MaximumValue);
        Assert.Equal("Invoice Level", result.Data.ApplicationLevel);
        Assert.True(result.Data.AllowManualOverride);
        Assert.True(result.Data.RequireOverrideReason);
        Assert.Equal(10, result.Data.MinimumReasonLength);
        Assert.NotEmpty(result.Data.Roles);
        Assert.Contains(result.Data.Roles, r => r.Role == "Admin" && r.Maximum == 50.0m);
        Assert.Contains(result.Data.Roles, r => r.Role == "Manager" && r.Maximum == 30.0m);
        Assert.Contains(result.Data.Roles, r => r.Role == "Billing User" && r.Maximum == 10.0m);
        Assert.NotEmpty(result.Data.RowVersion);
    }

    [Fact]
    public async Task UpdateDiscountConfiguration_UpdatesOrgLevelSettingsAndAudits()
    {
        // First get default
        var initial = await _service.GetDiscountConfigurationAsync(tenantId: 1);

        var updateReq = new UpdateDiscountConfigurationRequest
        {
            Status = "Active",
            MaximumType = "Percentage",
            MaximumValue = 60.0m,
            DiscountType = "Percentage",
            ApplicationLevel = "Both",
            AllowLineLevel = true,
            AllowInvoiceLevel = true,
            EnforceMaximum = true,
            AllowManualOverride = true,
            RequireOverrideReason = true,
            MinimumReasonLength = 15,
            RowVersion = initial.Data!.RowVersion
        };

        var result = await _service.UpdateDiscountConfigurationAsync(updateReq, tenantId: 1, userName: "AdminUser");

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(60.0m, result.Data.MaximumValue);
        Assert.Equal("Both", result.Data.ApplicationLevel);
        Assert.Equal(15, result.Data.MinimumReasonLength);

        // Verify audit log
        var logs = await _auditLogRepository.GetByEntityAsync(1, "DiscountSetting", result.Data.Id.ToString());
        Assert.NotEmpty(logs);
        Assert.Contains("AdminUser", logs[0].UserName);
    }

    [Fact]
    public async Task UpdateDiscountConfiguration_MismatchedRowVersion_ReturnsConflict()
    {
        await _service.GetDiscountConfigurationAsync(tenantId: 1);

        var staleRowVersion = Convert.ToBase64String(BitConverter.GetBytes(DateTime.UtcNow.AddHours(-1).Ticks));
        var updateReq = new UpdateDiscountConfigurationRequest
        {
            MaximumValue = 40.0m,
            RowVersion = staleRowVersion
        };

        var result = await _service.UpdateDiscountConfigurationAsync(updateReq, tenantId: 1, userName: "AdminUser");

        Assert.False(result.Success);
        Assert.Equal("CONCURRENCY_CONFLICT", result.ErrorCode);
        Assert.Contains("concurrency conflict", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetRolePermissions_ReturnsRoleList()
    {
        var result = await _service.GetRolePermissionsAsync(tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.Count >= 4);
        var managerRole = result.Data.FirstOrDefault(r => r.Role == "Manager");
        Assert.NotNull(managerRole);
        Assert.Equal(30.0m, managerRole.Maximum);
        Assert.True(managerRole.CanApply);
        Assert.True(managerRole.CanOverride);
    }

    [Fact]
    public async Task UpdateRolePermissions_UpdatesRolesSuccessfully()
    {
        var initialRoles = await _service.GetRolePermissionsAsync(tenantId: 1);
        var rolesToUpdate = initialRoles.Data!;

        // Modify manager's max discount to 35%
        var manager = rolesToUpdate.First(r => r.Role == "Manager");
        manager.Maximum = 35.0m;

        var request = new UpdateDiscountRolePermissionsRequest
        {
            Roles = rolesToUpdate
        };

        var result = await _service.UpdateRolePermissionsAsync(request, tenantId: 1, userName: "AdminUser");

        Assert.True(result.Success);
        var updatedManager = result.Data!.First(r => r.Role == "Manager");
        Assert.Equal(35.0m, updatedManager.Maximum);
    }

    [Fact]
    public async Task ValidateMaxDiscount_WithinRoleLimits_ReturnsValid()
    {
        var request = new ValidateDiscountRequest
        {
            Role = "Manager",
            Value = 20.0m, // Within Manager 30% limit
            IsManualOverride = false
        };

        var result = await _service.ValidateMaxDiscountAsync(request, tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.IsValid);
        Assert.False(result.Data.ExceedsMaximum);
        Assert.False(result.Data.RequiresOverride);
    }

    [Fact]
    public async Task ValidateMaxDiscount_ExceedsRoleLimit_WithoutOverride_ReturnsExceedsMaximum()
    {
        var request = new ValidateDiscountRequest
        {
            Role = "Manager",
            Value = 35.0m, // Exceeds Manager 30% limit
            IsManualOverride = false
        };

        var result = await _service.ValidateMaxDiscountAsync(request, tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.IsValid);
        Assert.True(result.Data.ExceedsMaximum);
        Assert.True(result.Data.RequiresOverride);
        Assert.Contains("exceeds the maximum of 30", result.Data.Message);
    }

    [Fact]
    public async Task ValidateMaxDiscount_ExceedsRoleLimit_WithValidOverride_ReturnsValid()
    {
        var request = new ValidateDiscountRequest
        {
            Role = "Manager",
            Value = 40.0m,
            IsManualOverride = true,
            OverrideReason = "Special promotional campaign approved by director"
        };

        var result = await _service.ValidateMaxDiscountAsync(request, tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.IsValid);
        Assert.True(result.Data.ExceedsMaximum);
        Assert.True(result.Data.RequiresOverride);
        Assert.Contains("manual override is valid and accepted", result.Data.Message);
    }

    [Fact]
    public async Task ValidateMaxDiscount_ExceedsRoleLimit_OverrideMissingReason_ReturnsInvalid()
    {
        var request = new ValidateDiscountRequest
        {
            Role = "Manager",
            Value = 40.0m,
            IsManualOverride = true,
            OverrideReason = "short" // Less than 10 characters
        };

        var result = await _service.ValidateMaxDiscountAsync(request, tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.IsValid);
        Assert.Contains("requires an override reason of at least 10 characters", result.Data.Message);
    }

    [Fact]
    public async Task ValidateMaxDiscount_RoleCannotApplyDiscount_ReturnsInvalid()
    {
        var request = new ValidateDiscountRequest
        {
            Role = "Sales User",
            Value = 5.0m,
            IsManualOverride = false
        };

        var result = await _service.ValidateMaxDiscountAsync(request, tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.IsValid);
        Assert.Contains("does not have permission to apply discounts", result.Data.Message);
    }

    [Fact]
    public async Task ValidateMaxDiscount_FixedDiscountWithInvoiceAmount_ConvertsAndValidatesAgainstPercentLimit()
    {
        var exceedsRequest = new ValidateDiscountRequest
        {
            Role = "Manager",
            Value = 400.0m,
            DiscountType = "Fixed",
            InvoiceAmount = 1000.0m,
            IsManualOverride = false
        };

        var exceedsResult = await _service.ValidateMaxDiscountAsync(exceedsRequest, tenantId: 1);
        Assert.True(exceedsResult.Success);
        Assert.False(exceedsResult.Data!.IsValid);
        Assert.Contains("exceeds the maximum of 30%", exceedsResult.Data.Message);

        var allowedRequest = new ValidateDiscountRequest
        {
            Role = "Manager",
            Value = 250.0m,
            DiscountType = "Fixed",
            InvoiceAmount = 1000.0m,
            IsManualOverride = false
        };

        var allowedResult = await _service.ValidateMaxDiscountAsync(allowedRequest, tenantId: 1);
        Assert.True(allowedResult.Success);
        Assert.True(allowedResult.Data!.IsValid);
    }

    [Fact]
    public async Task ValidateMaxDiscount_JwtRoleAliasTenantAdmin_MapsToAdminPermission()
    {
        var request = new ValidateDiscountRequest
        {
            Role = "TenantAdmin",
            Value = 45.0m,
            IsManualOverride = false
        };

        var result = await _service.ValidateMaxDiscountAsync(request, tenantId: 1);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.IsValid);
        Assert.Equal(50.0m, result.Data.RoleMaximum);
    }

    [Fact]
    public async Task ValidateMaxDiscount_InactiveConfiguration_RejectsDiscount()
    {
        var initial = await _service.GetDiscountConfigurationAsync(tenantId: 1);

        await _service.UpdateDiscountConfigurationAsync(new UpdateDiscountConfigurationRequest
        {
            Status = "Inactive",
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
            RowVersion = initial.Data!.RowVersion
        }, tenantId: 1);

        var result = await _service.ValidateMaxDiscountAsync(new ValidateDiscountRequest
        {
            Role = "Admin",
            Value = 5.0m
        }, tenantId: 1);

        Assert.True(result.Success);
        Assert.False(result.Data!.IsValid);
    }

    [Fact]
    public async Task GetDiscountConfiguration_WithRoleRepository_ReturnsOnlyCreatedCustomRolesAndPreservesLimits()
    {
        var roleRepo = new FakeRoleRepository();
        await roleRepo.SeedDefaultRolesAndPermissionsAsync(); // System roles (Admin, TenantAdmin, BillingManager, User, etc.)
        await roleRepo.AddAsync(new Role { Name = "Store Cashier", Description = "Custom", IsSystemRole = false, TenantId = null });
        await roleRepo.AddAsync(new Role { Name = "Sales Lead", Description = "Custom", IsSystemRole = false, TenantId = 1 });
        await roleRepo.AddAsync(new Role { Name = "Other Tenant Role", Description = "Other", IsSystemRole = false, TenantId = 2 });

        var svc = new DiscountSettingService(
            new FakeDiscountSettingRepository(),
            NullLogger<DiscountSettingService>.Instance,
            _auditLogRepository,
            roleRepo);

        var config = await svc.GetDiscountConfigurationAsync(tenantId: 1);
        Assert.True(config.Success);
        Assert.Equal(2, config.Data!.Roles.Count);
        Assert.Contains(config.Data.Roles, r => r.Role == "Sales Lead");
        Assert.Contains(config.Data.Roles, r => r.Role == "Store Cashier");
        Assert.DoesNotContain(config.Data.Roles, r => r.Role == "Admin" || r.Role == "TenantAdmin" || r.Role == "Billing User" || r.Role == "Other Tenant Role");

        // Update custom role limit and add another custom role -> saved limits stay intact
        var lead = config.Data.Roles.First(r => r.Role == "Sales Lead");
        lead.Maximum = 25.0m;
        lead.CanOverride = true;
        await svc.UpdateRolePermissionsAsync(new UpdateDiscountRolePermissionsRequest { Roles = config.Data.Roles }, tenantId: 1);

        await roleRepo.AddAsync(new Role { Name = "Branch Clerk", Description = "Custom", IsSystemRole = false, TenantId = 1 });
        var refreshed = await svc.GetDiscountConfigurationAsync(tenantId: 1);
        Assert.Equal(3, refreshed.Data!.Roles.Count);
        Assert.Equal(25.0m, refreshed.Data.Roles.First(r => r.Role == "Sales Lead").Maximum);
        Assert.True(refreshed.Data.Roles.First(r => r.Role == "Sales Lead").CanOverride);

        // Created custom role limit is enforced; TenantAdmin is not blocked by custom role cap
        var clerkInvalid = await svc.ValidateMaxDiscountAsync(new ValidateDiscountRequest { Role = "Sales Lead", Value = 30.0m }, tenantId: 1);
        Assert.False(clerkInvalid.Data!.IsValid);
        var adminValid = await svc.ValidateMaxDiscountAsync(new ValidateDiscountRequest { Role = "TenantAdmin", Value = 40.0m }, tenantId: 1);
        Assert.True(adminValid.Data!.IsValid);
    }

    [Fact]
    public async Task UpdateDiscountConfiguration_ExceedsMaxFixedDiscountValue_IsRejected()
    {
        var svc = new DiscountSettingService(
            new FakeDiscountSettingRepository(),
            NullLogger<DiscountSettingService>.Instance,
            _auditLogRepository);

        var res = await svc.UpdateDiscountConfigurationAsync(
            new UpdateDiscountConfigurationRequest
            {
                Status = "Active",
                MaximumType = "Fixed Amount",
                MaximumValue = 21555554222m
            },
            tenantId: 1,
            userName: "admin@ibms.com");

        Assert.False(res.Success);
        Assert.Contains("999,999,999.99", res.Message);
    }
}
