using Billing.API.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Customer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[ApiController]
[Consumes("application/json")]
public class CustomerInvitationsController : ControllerBase
{
    private readonly ICustomerInvitationService _invitationService;

    public CustomerInvitationsController(ICustomerInvitationService invitationService)
    {
        _invitationService = invitationService;
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpGet("api/v1/customers/invitations")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<CustomerInvitationDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInvitations([FromQuery] CustomerInvitationQueryParameters query)
    {
        if (User.IsCustomerPortalUser())
        {
            return Forbid();
        }

        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue)
        {
            return Forbid();
        }

        var result = await _invitationService.GetInvitationsAsync(tenantId.Value, query);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpPost("api/v1/customers/invitations")]
    [ProducesResponseType(typeof(ApiResponse<CustomerInvitationDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateInvitation([FromBody] CreateCustomerInvitationRequest request)
    {
        if (User.IsCustomerPortalUser())
        {
            return Forbid();
        }

        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue)
        {
            return Forbid();
        }

        var userId = User.ResolveUserId();
        var result = await _invitationService.CreateInvitationAsync(request, tenantId.Value, userId);
        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Created($"api/v1/customers/invitations/{result.Data!.Id}", result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpPost("api/v1/customers/invitations/{id:int}/resend")]
    [ProducesResponseType(typeof(ApiResponse<CustomerInvitationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ResendInvitation(int id)
    {
        if (User.IsCustomerPortalUser())
        {
            return Forbid();
        }

        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue)
        {
            return Forbid();
        }

        var result = await _invitationService.ResendInvitationAsync(id, tenantId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpPost("api/v1/customers/invitations/{id:int}/revoke")]
    [ProducesResponseType(typeof(ApiResponse<CustomerInvitationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RevokeInvitation(int id)
    {
        if (User.IsCustomerPortalUser())
        {
            return Forbid();
        }

        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue)
        {
            return Forbid();
        }

        var result = await _invitationService.RevokeInvitationAsync(id, tenantId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [AllowAnonymous]
    [HttpGet("api/v1/customer-invitations/{token}")]
    [ProducesResponseType(typeof(ApiResponse<CustomerInvitationValidationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ValidateInvitation(string token)
    {
        var result = await _invitationService.ValidateInvitationAsync(token);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [AllowAnonymous]
    [HttpPost("api/v1/customer-invitations/{token}/accept")]
    [ProducesResponseType(typeof(ApiResponse<AcceptCustomerInvitationResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> AcceptInvitation(string token, [FromBody] AcceptCustomerInvitationRequest request)
    {
        var result = await _invitationService.AcceptInvitationAsync(token, request);
        return result.Success ? Ok(result) : BadRequest(result);
    }
}
