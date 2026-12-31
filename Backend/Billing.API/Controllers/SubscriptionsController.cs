using System.Security.Claims;
using Billing.Application.Interfaces;
using Billing.Contracts.Subscriptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
[ApiController]
[Route("api/v1/subscriptions")]
[Produces("application/json")]
public class SubscriptionsController : ControllerBase
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly ISubscriptionLifecycleJobService _lifecycleJobService;

    public SubscriptionsController(
        ISubscriptionService subscriptionService,
        ISubscriptionLifecycleJobService lifecycleJobService)
    {
        _subscriptionService = subscriptionService;
        _lifecycleJobService = lifecycleJobService;
    }

    [HttpGet]
    public async Task<IActionResult> GetSubscriptions([FromQuery] SubscriptionQueryParameters parameters, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.GetSubscriptionsAsync(tenantId.Value, parameters, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary([FromQuery] int expiringWithinDays = 7, CancellationToken ct = default)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.GetSummaryAsync(tenantId.Value, expiringWithinDays, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.GetByIdAsync(id, tenantId.Value, ct);
        return result.Success ? Ok(result) : NotFound(result);
    }

    [HttpPost]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> CreateSubscription([FromBody] CreateSubscriptionRequest request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.CreateSubscriptionAsync(
            tenantId.Value,
            request,
            GetActor(),
            GetRoles(),
            GetPermissions(),
            ct);

        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/renew")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> RenewSubscription(int id, [FromBody] RenewSubscriptionRequest request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.RenewSubscriptionAsync(
            id,
            tenantId.Value,
            request,
            GetActor(),
            GetRoles(),
            GetPermissions(),
            ct);

        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/activate")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> ActivateSubscription(int id, [FromBody] SubscriptionActionRequest? request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.ActivateSubscriptionAsync(id, tenantId.Value, GetActor(), request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/suspend")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> SuspendSubscription(int id, [FromBody] SubscriptionActionRequest? request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.SuspendSubscriptionAsync(id, tenantId.Value, GetActor(), request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> CancelSubscription(int id, [FromBody] SubscriptionActionRequest? request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.CancelSubscriptionAsync(id, tenantId.Value, GetActor(), request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/confirm-activation")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> ConfirmActivation(int id, [FromBody] ExternalAccessConfirmationRequest? request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.ConfirmAccessActivationAsync(id, tenantId.Value, null, GetActor(), request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/confirm-deactivation")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> ConfirmDeactivation(int id, [FromBody] ExternalAccessConfirmationRequest? request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.ConfirmAccessDeactivationAsync(id, tenantId.Value, null, GetActor(), request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("renew-token/{token}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetRenewalDetailsByToken([FromRoute] string token, CancellationToken ct)
    {
        var result = await _subscriptionService.GetRenewalDetailsByTokenAsync(token, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("renew-token/{token}")]
    [AllowAnonymous]
    public async Task<IActionResult> CreateRenewalInvoiceByToken([FromRoute] string token, [FromBody] SelfServiceRenewSubscriptionRequest request, CancellationToken ct)
    {
        var result = await _subscriptionService.CreateRenewalInvoiceByTokenAsync(token, request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("reminder-settings")]
    public async Task<IActionResult> GetReminderSettings(CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.GetReminderSettingsAsync(tenantId.Value, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("reminder-settings")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> UpdateReminderSettings([FromBody] UpdateSubscriptionReminderSettingRequest request, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.UpdateReminderSettingsAsync(tenantId.Value, request, GetActor(), ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("triggers")]
    public async Task<IActionResult> GetTriggerEvents([FromQuery] SubscriptionTriggerQueryParameters parameters, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.GetTriggerEventsAsync(tenantId.Value, parameters, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("triggers/{triggerEventId:long}/retry")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager")]
    public async Task<IActionResult> RetryTriggerEvent(long triggerEventId, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _subscriptionService.RetryTriggerEventAsync(triggerEventId, tenantId.Value, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("run-lifecycle")]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin")]
    public async Task<IActionResult> RunLifecycleNow(CancellationToken ct)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _lifecycleJobService.ProcessSubscriptionLifecycleAsync(tenantId.Value, ct);
        return Ok(result);
    }

    private int? GetTenantId()
    {
        var claim = User.FindFirst("TenantId") ?? User.FindFirst("tenantId");
        return claim != null && int.TryParse(claim.Value, out var tid) && tid > 0 ? tid : null;
    }

    private string GetActor()
        => User.FindFirst(ClaimTypes.Email)?.Value
           ?? User.FindFirst(ClaimTypes.Name)?.Value
           ?? User.Identity?.Name
           ?? "Admin";

    private string[] GetRoles()
        => User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();

    private string[] GetPermissions()
        => User.FindAll("permission").Select(c => c.Value).ToArray();
}
