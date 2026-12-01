using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Billing.API.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/settings/email")]
[Consumes("application/json")]
[Produces("application/json")]
public class EmailSettingsController : ControllerBase
{
    private readonly ITenantEmailSettingService _emailSettingService;

    public EmailSettingsController(ITenantEmailSettingService emailSettingService)
    {
        _emailSettingService = emailSettingService;
    }

    /// <summary>
    /// Retrieves the authenticated tenant's SMTP email configuration.
    /// Secrets and passwords are encrypted at rest and strictly omitted from all responses.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<TenantEmailSettingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetEmailSetting(CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue || tenantId.Value <= 0) return Forbid();

        var result = await _emailSettingService.GetSettingAsync(tenantId.Value, cancellationToken);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Saves or updates the tenant's SMTP credentials and outgoing email identity.
    /// Accessible only to authorized tenant administrators.
    /// </summary>
    [HttpPut]
    [HttpPost]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    [ProducesResponseType(typeof(ApiResponse<TenantEmailSettingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> SaveEmailSetting(
        [FromBody] SaveTenantEmailSettingRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue || tenantId.Value <= 0) return Forbid();

        if (request == null)
            return BadRequest(ApiResponse<TenantEmailSettingDto>.Fail("Request body cannot be null."));

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid input value." : e.ErrorMessage)
                .ToList();
            var firstError = errors.FirstOrDefault() ?? "Validation failed. Please review the supplied fields.";
            return BadRequest(ApiResponse<TenantEmailSettingDto>.Fail(firstError, errors, "VALIDATION_ERROR"));
        }

        var result = await _emailSettingService.SaveSettingAsync(
            tenantId.Value,
            request,
            User?.Identity?.Name,
            cancellationToken,
            ResolveCallerEmail());

        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Sends a 6-digit OTP to verify ownership when configuring a custom sender email address.
    /// Skips OTP if the email matches the workspace's registered email or an already-verified sender.
    /// </summary>
    [HttpPost("send-otp")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    [ProducesResponseType(typeof(ApiResponse<SendEmailSenderOtpResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> SendEmailSenderOtp(
        [FromBody] SendEmailSenderOtpRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue || tenantId.Value <= 0) return Forbid();

        if (request == null || !ModelState.IsValid)
        {
            var errors = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid input value." : e.ErrorMessage)
                .ToList();
            return BadRequest(ApiResponse<SendEmailSenderOtpResultDto>.Fail(
                errors.FirstOrDefault() ?? "Please enter a valid sender email address.", errors, "VALIDATION_ERROR"));
        }

        var result = await _emailSettingService.SendSenderOtpAsync(
            tenantId.Value,
            request,
            ResolveCallerEmail(),
            User?.Identity?.Name,
            cancellationToken);

        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Verifies the OTP code and saves the tenant's verified custom sender email identity.
    /// </summary>
    [HttpPost("verify-otp")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    [ProducesResponseType(typeof(ApiResponse<TenantEmailSettingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> VerifyEmailSenderOtp(
        [FromBody] VerifyEmailSenderOtpRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue || tenantId.Value <= 0) return Forbid();

        if (request == null || !ModelState.IsValid)
        {
            var errors = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid input value." : e.ErrorMessage)
                .ToList();
            return BadRequest(ApiResponse<TenantEmailSettingDto>.Fail(
                errors.FirstOrDefault() ?? "Please enter valid verification details.", errors, "VALIDATION_ERROR"));
        }

        var result = await _emailSettingService.VerifySenderOtpAsync(
            tenantId.Value,
            request,
            User?.Identity?.Name,
            cancellationToken);

        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Tests the SMTP connection by authenticating and dispatching a test email to the specified recipient.
    /// </summary>
    [HttpPost("test")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    [ProducesResponseType(typeof(ApiResponse<TestEmailResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> TestEmailSetting(
        [FromBody] TestEmailSettingRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue || tenantId.Value <= 0) return Forbid();

        if (request == null || string.IsNullOrWhiteSpace(request.RecipientEmail))
            return BadRequest(ApiResponse<TestEmailResultDto>.Fail("Recipient email is required for the test."));

        var result = await _emailSettingService.TestSmtpConnectionAsync(
            tenantId.Value,
            request,
            User?.Identity?.Name,
            cancellationToken);

        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Enables or disables outgoing email sending for the authenticated tenant.
    /// </summary>
    [HttpPatch("status")]
    [HttpPut("status")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    [ProducesResponseType(typeof(ApiResponse<TenantEmailSettingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> UpdateEmailSettingStatus(
        [FromBody] UpdateEmailSettingStatusRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue || tenantId.Value <= 0) return Forbid();

        if (request == null)
            return BadRequest(ApiResponse<TenantEmailSettingDto>.Fail("Request body cannot be null."));

        var result = await _emailSettingService.SetStatusAsync(
            tenantId.Value,
            request.IsEnabled,
            User?.Identity?.Name,
            cancellationToken,
            request.UseRegisteredEmail);

        return result.Success ? Ok(result) : BadRequest(result);
    }

    private string? ResolveCallerEmail()
        => User?.FindFirst(ClaimTypes.Email)?.Value
           ?? User?.FindFirst("email")?.Value;

    /// <summary>
    /// Returns the high-level configuration and verification status of the tenant's email configuration.
    /// </summary>
    [HttpGet("status")]
    [ProducesResponseType(typeof(ApiResponse<EmailSettingStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetEmailSettingStatus(CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue || tenantId.Value <= 0) return Forbid();

        var result = await _emailSettingService.GetStatusAsync(tenantId.Value, cancellationToken);
        return result.Success ? Ok(result) : BadRequest(result);
    }
}
