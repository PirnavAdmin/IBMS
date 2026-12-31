using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Subscriptions;
using Billing.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

/// <summary>
/// Authenticated external software integration API for viewing tenant subscriptions
/// and confirming software access activation/deactivation.
/// Authenticated via X-Client-Id and X-Client-Secret headers registered in Integrations.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/v1/integrations/subscriptions")]
[Produces("application/json")]
public class ExternalSubscriptionsController : ControllerBase
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IIntegrationApplicationRepository _integrationAppRepository;
    private readonly IWebhookSecurityService _webhookSecurityService;

    public ExternalSubscriptionsController(
        ISubscriptionService subscriptionService,
        IIntegrationApplicationRepository integrationAppRepository,
        IWebhookSecurityService webhookSecurityService)
    {
        _subscriptionService = subscriptionService;
        _integrationAppRepository = integrationAppRepository;
        _webhookSecurityService = webhookSecurityService;
    }

    [HttpGet]
    public async Task<IActionResult> GetSubscriptions([FromQuery] SubscriptionQueryParameters parameters, CancellationToken ct)
    {
        var (app, authError) = await AuthenticateApplicationAsync();
        if (authError != null || app == null) return authError!;

        // Isolate subscriptions strictly to the authenticated external application
        parameters.ExternalApplicationId = app.Id;
        var result = await _subscriptionService.GetSubscriptionsAsync(app.TenantId, parameters, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById([FromRoute] int id, CancellationToken ct)
    {
        var (app, authError) = await AuthenticateApplicationAsync();
        if (authError != null || app == null) return authError!;

        var result = await _subscriptionService.GetByIdAsync(id, app.TenantId, ct);
        if (!result.Success || result.Data == null || result.Data.ExternalApplicationId != app.Id)
            return NotFound(ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found for this integration application."));

        return Ok(result);
    }

    [HttpPost("{id:int}/confirm-activation")]
    public async Task<IActionResult> ConfirmActivation(
        [FromRoute] int id,
        [FromBody] ExternalAccessConfirmationRequest? request,
        CancellationToken ct)
    {
        var (app, authError) = await AuthenticateApplicationAsync();
        if (authError != null || app == null) return authError!;

        var existing = await _subscriptionService.GetByIdAsync(id, app.TenantId, ct);
        if (!existing.Success || existing.Data == null || existing.Data.ExternalApplicationId != app.Id)
            return NotFound(ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found for this integration application."));

        var actor = $"IntegrationApp:{app.Name} ({app.ClientId})";
        var result = await _subscriptionService.ConfirmAccessActivationAsync(id, app.TenantId, app.Id, actor, request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/confirm-deactivation")]
    public async Task<IActionResult> ConfirmDeactivation(
        [FromRoute] int id,
        [FromBody] ExternalAccessConfirmationRequest? request,
        CancellationToken ct)
    {
        var (app, authError) = await AuthenticateApplicationAsync();
        if (authError != null || app == null) return authError!;

        var existing = await _subscriptionService.GetByIdAsync(id, app.TenantId, ct);
        if (!existing.Success || existing.Data == null || existing.Data.ExternalApplicationId != app.Id)
            return NotFound(ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found for this integration application."));

        var actor = $"IntegrationApp:{app.Name} ({app.ClientId})";
        var result = await _subscriptionService.ConfirmAccessDeactivationAsync(id, app.TenantId, app.Id, actor, request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    private async Task<(IntegrationApplication? App, IActionResult? Error)> AuthenticateApplicationAsync()
    {
        if (!Request.Headers.TryGetValue("X-Client-Id", out var clientIdHeader) ||
            !Request.Headers.TryGetValue("X-Client-Secret", out var clientSecretHeader))
        {
            return (null, Unauthorized(ApiResponse<object>.Fail("Missing X-Client-Id or X-Client-Secret header.", errorCode: "MISSING_INTEGRATION_CREDENTIALS")));
        }

        var clientId = clientIdHeader.ToString().Trim();
        var clientSecret = clientSecretHeader.ToString().Trim();
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return (null, Unauthorized(ApiResponse<object>.Fail("Invalid integration credentials.", errorCode: "INVALID_INTEGRATION_CREDENTIALS")));
        }

        var app = await _integrationAppRepository.GetByClientIdAsync(clientId);
        if (app == null || !string.Equals(app.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return (null, Unauthorized(ApiResponse<object>.Fail("Integration application not found or inactive.", errorCode: "INVALID_INTEGRATION_APP")));
        }

        if (!_webhookSecurityService.VerifyHashedSecret(clientSecret, app.ClientSecretHash))
        {
            return (null, Unauthorized(ApiResponse<object>.Fail("Invalid client secret.", errorCode: "INVALID_INTEGRATION_SECRET")));
        }

        return (app, null);
    }
}
