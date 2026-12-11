using System.Security.Claims;
using Billing.API.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.CreditNote;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[ApiController]
[Route("api/v1/credit-notes")]
[Authorize]
public class CreditNotesController : ControllerBase
{
    private readonly ICreditNoteService _creditNoteService;
    private readonly ICustomerRepository? _customerRepository;

    public CreditNotesController(ICreditNoteService creditNoteService, ICustomerRepository? customerRepository = null)
    {
        _creditNoteService = creditNoteService;
        _customerRepository = customerRepository;
    }

    private int? GetTenantId()
    {
        if (User.IsInRole("SuperAdmin"))
        {
            if (Request?.Headers != null && Request.Headers.TryGetValue("X-Tenant-Id", out var headerVal))
            {
                if (int.TryParse(headerVal.ToString(), out var headerTenantId) && headerTenantId > 0)
                {
                    return headerTenantId;
                }
            }
            return 1;
        }

        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        if (int.TryParse(claim, out var tenantId) && tenantId > 0)
        {
            return tenantId;
        }

        return null;
    }

    private string GetUserDisplayName()
    {
        return User.FindFirst("name")?.Value
            ?? User.FindFirst(ClaimTypes.Name)?.Value
            ?? User.FindFirst(ClaimTypes.Email)?.Value
            ?? User.Identity?.Name
            ?? "System";
    }

    private List<string> GetUserRoles()
    {
        var roles = new List<string>();
        foreach (var claim in User.FindAll(ClaimTypes.Role))
        {
            if (!string.IsNullOrWhiteSpace(claim.Value))
            {
                roles.AddRange(claim.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
        foreach (var claim in User.FindAll("role"))
        {
            if (!string.IsNullOrWhiteSpace(claim.Value))
            {
                roles.AddRange(claim.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
        foreach (var claim in User.FindAll("roles"))
        {
            if (!string.IsNullOrWhiteSpace(claim.Value))
            {
                roles.AddRange(claim.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }

        return roles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private List<string> GetUserPermissions()
    {
        var permissions = new List<string>();
        foreach (var claim in User.FindAll("permissions"))
        {
            if (!string.IsNullOrWhiteSpace(claim.Value))
            {
                permissions.AddRange(claim.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
        foreach (var claim in User.FindAll("permission"))
        {
            if (!string.IsNullOrWhiteSpace(claim.Value))
            {
                permissions.AddRange(claim.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
        return permissions.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private bool CanViewCustomerRequests()
    {
        var roles = GetUserRoles();
        if (roles.Any(role => string.Equals(role, "Customer", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var allowedRoles = new[] { "TenantAdmin", "SuperAdmin", "Admin", "BillingManager", "Accountant", "Finance", "FinanceAdmin", "Viewer" };
        var allowedPermissions = new[] { "all", "billing.admin", "creditnote.view", "creditnotes.view", "creditnote.manage", "creditnotes.manage", "creditnote.approve", "creditnotes.approve" };
        return roles.Any(role => allowedRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
            || GetUserPermissions().Any(permission => allowedPermissions.Contains(permission, StringComparer.OrdinalIgnoreCase));
    }

    private int? GetRestrictedCustomerId()
    {
        var roles = GetUserRoles();
        var isCustomerOnly = roles.Count > 0
            && roles.All(r => string.Equals(r, "Customer", StringComparison.OrdinalIgnoreCase));

        if (!isCustomerOnly)
        {
            return null;
        }

        var customerClaim = User.FindFirst("customer_id")?.Value ?? User.FindFirst("CustomerId")?.Value;
        if (int.TryParse(customerClaim, out var customerId) && customerId > 0)
        {
            return customerId;
        }

        return -1;
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> CreateCreditNote([FromBody] CreateCreditNoteRequest request)
    {
        if (request == null)
        {
            return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Request payload is required."));
        }

        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        if (string.IsNullOrWhiteSpace(request.IdempotencyKey) && Request?.Headers != null)
        {
            if (Request.Headers.TryGetValue("Idempotency-Key", out var idemHeader) && !string.IsNullOrWhiteSpace(idemHeader))
            {
                request.IdempotencyKey = idemHeader.ToString().Trim();
            }
            else if (Request.Headers.TryGetValue("X-Idempotency-Key", out var xIdemHeader) && !string.IsNullOrWhiteSpace(xIdemHeader))
            {
                request.IdempotencyKey = xIdemHeader.ToString().Trim();
            }
        }

        var result = await _creditNoteService.CreateCreditNoteAsync(
            tenantId.Value,
            request,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions(),
            GetRestrictedCustomerId());

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return StatusCode(201, result);
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<CreditNoteListItemDto>>>> GetCreditNotes([FromQuery] CreditNoteFilterRequest filter)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.GetPagedCreditNotesAsync(
            tenantId.Value,
            filter ?? new CreditNoteFilterRequest(),
            GetUserRoles(),
            GetRestrictedCustomerId());

        return Ok(result);
    }

    [HttpPost("customer-requests")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> CreateCustomerRequest([FromBody] CreateCreditNoteRequest request, CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (!customerId.HasValue || customerId.Value <= 0) return Forbid();
        var result = await _creditNoteService.CreateCustomerCreditNoteRequestAsync(tenantId.Value, request, GetUserDisplayName(), GetUserRoles(), customerId.Value, cancellationToken);
        return result.Success ? StatusCode(201, result) : BadRequest(result);
    }

    [HttpGet("customer-requests/my")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<ApiResponse<PagedResult<CreditNoteListItemDto>>>> GetMyCustomerRequests([FromQuery] CreditNoteFilterRequest filter, CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (!customerId.HasValue || customerId.Value <= 0) return Forbid();
        filter ??= new CreditNoteFilterRequest();
        filter.CustomerRequestsOnly = true;
        return Ok(await _creditNoteService.GetPagedCreditNotesAsync(tenantId.Value, filter, GetUserRoles(), customerId.Value, cancellationToken));
    }

    [HttpGet("customer-requests/my/{id:int}")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> GetMyCustomerRequest(int id, CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (!customerId.HasValue || customerId.Value <= 0) return Forbid();
        var response = await _creditNoteService.GetCreditNoteByIdAsync(tenantId.Value, id, GetUserRoles(), customerId.Value, cancellationToken);
        if (!response.Success || response.Data == null || !response.Data.IsCustomerRequest) return NotFound(response);
        return Ok(response);
    }

    [HttpPost("customer-requests/my/{id:int}/cancel")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> CancelMyCustomerRequest(int id, CancellationToken cancellationToken)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();
        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (!customerId.HasValue || customerId.Value <= 0) return Forbid();
        var response = await _creditNoteService.CancelCustomerCreditNoteRequestAsync(tenantId.Value, id, customerId.Value, GetUserDisplayName(), GetUserRoles(), cancellationToken);
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("customer-requests")]
    public async Task<ActionResult<ApiResponse<PagedResult<CreditNoteListItemDto>>>> GetCustomerRequests([FromQuery] CreditNoteFilterRequest filter, CancellationToken cancellationToken)
    {
        if (!CanViewCustomerRequests()) return Forbid();
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();
        filter ??= new CreditNoteFilterRequest();
        filter.CustomerRequestsOnly = true;
        return Ok(await _creditNoteService.GetPagedCreditNotesAsync(tenantId.Value, filter, GetUserRoles(), null, cancellationToken));
    }

    [HttpGet("customer-requests/{id:int}")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> GetCustomerRequest(int id, CancellationToken cancellationToken)
    {
        if (!CanViewCustomerRequests()) return Forbid();
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();
        var response = await _creditNoteService.GetCreditNoteByIdAsync(tenantId.Value, id, GetUserRoles(), null, cancellationToken);
        if (!response.Success || response.Data == null || !response.Data.IsCustomerRequest) return NotFound(response);
        return Ok(response);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> GetCreditNoteById(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.GetCreditNoteByIdAsync(
            tenantId.Value,
            id,
            GetUserRoles(),
            GetRestrictedCustomerId());

        if (!result.Success)
        {
            return NotFound(result);
        }

        return Ok(result);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> UpdateDraft(int id, [FromBody] UpdateCreditNoteRequest request)
    {
        if (request == null)
        {
            return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Request payload is required."));
        }

        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.UpdateCreditNoteDraftAsync(
            tenantId.Value,
            id,
            request,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions(),
            GetRestrictedCustomerId());

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("{id:int}/submit")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> SubmitForApproval(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.SubmitForApprovalAsync(
            tenantId.Value,
            id,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions());

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("{id:int}/approve")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> ApproveCreditNote(int id, [FromBody] CreditNoteDecisionRequest? request = null)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.ApproveCreditNoteAsync(
            tenantId.Value,
            id,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions(),
            approvalRemarks: request?.Remarks);

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("{id:int}/reject")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> RejectCreditNote(int id, [FromBody] RejectCreditNoteRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
        {
            return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Rejection reason is required."));
        }

        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.RejectCreditNoteAsync(
            tenantId.Value,
            id,
            request,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions());

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("{id:int}/issue")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> IssueCreditNote(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.IssueCreditNoteAsync(
            tenantId.Value,
            id,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions());

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> CancelCreditNote(int id, [FromBody] CancelCreditNoteRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
        {
            return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Cancellation reason is required."));
        }

        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.CancelCreditNoteAsync(
            tenantId.Value,
            id,
            request,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions());

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpPost("{id:int}/refund")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> ProcessRefund(int id, [FromBody] ProcessRefundRequest request)
    {
        if (request == null)
        {
            return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Refund request payload is required."));
        }

        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.ProcessRefundAsync(
            tenantId.Value,
            id,
            request,
            GetUserDisplayName(),
            GetUserRoles(),
            GetUserPermissions());

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpGet("invoices/{invoiceId:int}/creditable-summary")]
    public async Task<ActionResult<ApiResponse<InvoiceCreditableSummaryDto>>> GetInvoiceCreditableSummary(int invoiceId)
    {
        var tenantId = this.ResolveTenantId();
        if (!tenantId.HasValue) return Forbid();

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue && restrictedCustomerId.Value <= 0) return Forbid();

        var result = await _creditNoteService.GetInvoiceCreditableSummaryAsync(
            tenantId.Value,
            invoiceId,
            GetUserRoles(),
            restrictedCustomerId);

        if (!result.Success)
        {
            return NotFound(result);
        }

        return Ok(result);
    }
}
