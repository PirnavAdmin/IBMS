using System.Security.Claims;
using Billing.API.Controllers;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace Billing.Tests.Unit;

public class EmailSettingsControllerTests
{
    [Fact]
    public void WriteEndpoints_RequireAdminOrBillingManagerRole()
    {
        var saveRoles = typeof(EmailSettingsController)
            .GetMethod(nameof(EmailSettingsController.SaveEmailSetting))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Single();

        var testRoles = typeof(EmailSettingsController)
            .GetMethod(nameof(EmailSettingsController.TestEmailSetting))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Single();

        var statusRoles = typeof(EmailSettingsController)
            .GetMethod(nameof(EmailSettingsController.UpdateEmailSettingStatus))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Single();

        Assert.Contains("TenantAdmin", saveRoles.Roles);
        Assert.Contains("BillingManager", saveRoles.Roles);
        Assert.Equal(saveRoles.Roles, testRoles.Roles);
        Assert.Equal(saveRoles.Roles, statusRoles.Roles);
    }

    [Fact]
    public async Task SaveEmailSetting_BindsNonSuperAdminToTokenTenant_IgnoringForgedHeader()
    {
        var serviceMock = new Mock<ITenantEmailSettingService>();
        var request = new SaveTenantEmailSettingRequest
        {
            Provider = "Gmail",
            SmtpHost = "smtp.gmail.com",
            SmtpPort = 587,
            Username = "acmetech@gmail.com",
            Password = "abcdefghijklmnop",
            FromEmail = "acmetech@gmail.com",
            FromName = "ACME Tech",
            EncryptionMode = "StartTls",
            IsEnabled = true
        };

        serviceMock.Setup(s => s.SaveSettingAsync(2, request, "AcmeAdmin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<TenantEmailSettingDto>.Ok(new TenantEmailSettingDto
            {
                Id = 2,
                TenantId = 2,
                Provider = "Gmail",
                SmtpHost = "smtp.gmail.com",
                SmtpPort = 587,
                FromName = "ACME Tech",
                FromEmail = "acmetech@gmail.com",
                HasPasswordConfigured = true
            }));

        var controller = CreateController(serviceMock.Object, tenantId: 2, role: "TenantAdmin", forgedHeaderTenantId: 1);

        var actionResult = await controller.SaveEmailSetting(request, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(actionResult);
        var response = Assert.IsType<ApiResponse<TenantEmailSettingDto>>(ok.Value);
        Assert.True(response.Success);
        Assert.Equal(2, response.Data!.TenantId);
        serviceMock.Verify(s => s.SaveSettingAsync(2, request, "AcmeAdmin", It.IsAny<CancellationToken>()), Times.Once);
        serviceMock.Verify(s => s.SaveSettingAsync(1, It.IsAny<SaveTenantEmailSettingRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveEmailSetting_ReturnsForbid_WhenTenantClaimMissing()
    {
        var serviceMock = new Mock<ITenantEmailSettingService>();
        var controller = CreateController(serviceMock.Object, tenantId: null, role: "TenantAdmin");

        var actionResult = await controller.SaveEmailSetting(new SaveTenantEmailSettingRequest(), CancellationToken.None);

        Assert.IsType<ForbidResult>(actionResult);
        serviceMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveEmailSetting_ReturnsDetailedValidationErrors_WhenModelStateInvalid()
    {
        var serviceMock = new Mock<ITenantEmailSettingService>();
        var controller = CreateController(serviceMock.Object, tenantId: 2, role: "TenantAdmin");
        controller.ModelState.AddModelError(nameof(SaveTenantEmailSettingRequest.SmtpPort), "SMTP Port must be between 1 and 65535.");

        var actionResult = await controller.SaveEmailSetting(new SaveTenantEmailSettingRequest(), CancellationToken.None);

        var bad = Assert.IsType<BadRequestObjectResult>(actionResult);
        var response = Assert.IsType<ApiResponse<TenantEmailSettingDto>>(bad.Value);
        Assert.False(response.Success);
        Assert.Contains("SMTP Port must be between 1 and 65535.", response.Message);
        Assert.NotNull(response.Errors);
        Assert.Contains("SMTP Port must be between 1 and 65535.", response.Errors);
    }

    private static EmailSettingsController CreateController(
        ITenantEmailSettingService service,
        int? tenantId,
        string role,
        int? forgedHeaderTenantId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "AcmeAdmin"),
            new(ClaimTypes.Role, role)
        };
        if (tenantId.HasValue)
        {
            claims.Add(new Claim("TenantId", tenantId.Value.ToString()));
        }

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };

        if (forgedHeaderTenantId.HasValue)
        {
            httpContext.Request.Headers["X-Tenant-Id"] = forgedHeaderTenantId.Value.ToString();
        }

        return new EmailSettingsController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            }
        };
    }
}
