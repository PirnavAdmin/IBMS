using Billing.API.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.PurchaseRequest;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/purchase-requests")]
[Consumes("application/json")]
public class PurchaseRequestsController : ControllerBase
{
    private readonly IPurchaseRequestService _purchaseRequestService;
    private readonly ICustomerRepository _customerRepository;

    public PurchaseRequestsController(
        IPurchaseRequestService purchaseRequestService,
        ICustomerRepository customerRepository)
    {
        _purchaseRequestService = purchaseRequestService;
        _customerRepository = customerRepository;
    }

    [Authorize(Roles = "Customer")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<PurchaseRequestDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateCustomerPurchaseRequest([FromBody] CreatePurchaseRequest request)
    {
        var tenantId = this.ResolveTenantId();
        var userId = User.ResolveUserId();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId);

        if (!tenantId.HasValue || !userId.HasValue || !customerId.HasValue || customerId.Value <= 0)
        {
            return Forbid();
        }

        var result = await _purchaseRequestService.CreateCustomerRequestAsync(
            request,
            tenantId.Value,
            customerId.Value,
            userId.Value);

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return CreatedAtAction(nameof(GetCustomerPurchaseRequestById), new { id = result.Data!.Id }, result);
    }

    [Authorize(Roles = "Customer")]
    [HttpGet("my")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<PurchaseRequestDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyPurchaseRequests([FromQuery] PurchaseRequestQueryParameters query)
    {
        var tenantId = this.ResolveTenantId();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId);
        if (!tenantId.HasValue || !customerId.HasValue || customerId.Value <= 0)
        {
            return Forbid();
        }

        var result = await _purchaseRequestService.GetCustomerRequestsAsync(query, tenantId.Value, customerId.Value);
        return Ok(result);
    }

    [Authorize(Roles = "Customer")]
    [HttpGet("my/{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<PurchaseRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomerPurchaseRequestById([FromRoute] int id)
    {
        var tenantId = this.ResolveTenantId();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId);
        if (!tenantId.HasValue || !customerId.HasValue || customerId.Value <= 0)
        {
            return Forbid();
        }

        var result = await _purchaseRequestService.GetCustomerRequestByIdAsync(id, tenantId.Value, customerId.Value);
        return result.Success ? Ok(result) : NotFound(result);
    }

    [Authorize(Roles = "Customer")]
    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<PurchaseRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CancelCustomerPurchaseRequest([FromRoute] int id)
    {
        var tenantId = this.ResolveTenantId();
        var userId = User.ResolveUserId();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId);
        if (!tenantId.HasValue || !userId.HasValue || !customerId.HasValue || customerId.Value <= 0)
        {
            return Forbid();
        }

        var result = await _purchaseRequestService.CancelCustomerRequestAsync(id, tenantId.Value, customerId.Value, userId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer")]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<PurchaseRequestDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTenantPurchaseRequests([FromQuery] PurchaseRequestQueryParameters query)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _purchaseRequestService.GetTenantRequestsAsync(query, tenantId.Value);
        return Ok(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer")]
    [HttpGet("pending-count")]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPendingCount()
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _purchaseRequestService.GetPendingCountAsync(tenantId.Value);
        return Ok(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer")]
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<PurchaseRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTenantPurchaseRequestById([FromRoute] int id)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _purchaseRequestService.GetTenantRequestByIdAsync(id, tenantId.Value);
        return result.Success ? Ok(result) : NotFound(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpPost("{id:int}/under-review")]
    [ProducesResponseType(typeof(ApiResponse<PurchaseRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkUnderReview([FromRoute] int id)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _purchaseRequestService.MarkUnderReviewAsync(id, tenantId.Value, User.Identity?.Name);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpPost("{id:int}/reject")]
    [ProducesResponseType(typeof(ApiResponse<PurchaseRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectPurchaseRequest([FromRoute] int id, [FromBody] RejectPurchaseRequestDto request)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _purchaseRequestService.RejectRequestAsync(id, tenantId.Value, request.Reason, User.Identity?.Name);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,User")]
    [HttpGet("{id:int}/quotation-prefill")]
    [ProducesResponseType(typeof(ApiResponse<PurchaseRequestQuotationPrefillDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQuotationPrefill([FromRoute] int id)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _purchaseRequestService.GetQuotationPrefillAsync(id, tenantId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }
}
