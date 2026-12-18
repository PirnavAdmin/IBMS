using System.Security.Claims;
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

    public CreditNotesController(ICreditNoteService creditNoteService)
    {
        _creditNoteService = creditNoteService;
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

    private bool HasTenantCreditNoteAccess()
    {
        var roles = GetUserRoles();
        if (roles.Count == 0 || roles.All(r => string.Equals(r, "Customer", StringComparison.OrdinalIgnoreCase))) return false;
        var allowedRoles = new[] { "SuperAdmin", "TenantAdmin", "Admin", "BillingManager", "Finance", "FinanceAdmin", "Accountant", "Staff", "BillingStaff", "User" };
        var allowedPermissions = new[] { "all", "billing.admin", "creditnote.view", "creditnotes.view", "creditnote.manage", "creditnotes.manage", "creditnote.approve", "creditnotes.approve" };
        return roles.Any(role => allowedRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
            || GetUserPermissions().Any(permission => allowedPermissions.Contains(permission, StringComparer.OrdinalIgnoreCase));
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
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> ApproveCreditNote(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.ApproveCreditNoteAsync(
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
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _creditNoteService.GetInvoiceCreditableSummaryAsync(
            tenantId.Value,
            invoiceId,
            GetUserRoles(),
            GetRestrictedCustomerId());

        if (!result.Success)
        {
            return NotFound(result);
        }

        return Ok(result);
    }

    [HttpPost("customer-requests")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> CreateCustomerRequest([FromBody] CreateCustomerCreditNoteRequest request, CancellationToken cancellationToken)
    {
        if (request == null) return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Request payload is required."));
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();
        var customerId = GetRestrictedCustomerId();
        if (!customerId.HasValue || customerId.Value <= 0) return Forbid();
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey) && Request.Headers.TryGetValue("Idempotency-Key", out var key))
            request.IdempotencyKey = key.ToString().Trim();
        var result = await _creditNoteService.CreateCustomerCreditNoteRequestAsync(
            tenantId.Value, request, customerId.Value, GetUserDisplayName(), GetUserRoles(), GetUserPermissions(), cancellationToken);
        if (!result.Success) return BadRequest(result);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("customer-requests/my")]
    public async Task<ActionResult<ApiResponse<PagedResult<CreditNoteListItemDto>>>> GetMyCustomerRequests([FromQuery] CustomerCreditNoteRequestQuery query, CancellationToken cancellationToken)
    {
        var tenantId = GetTenantId();
        var customerId = GetRestrictedCustomerId();
        if (!tenantId.HasValue || !customerId.HasValue || customerId.Value <= 0) return Forbid();
        var filter = MapRequestQuery(query);
        filter.CustomerId = customerId.Value;
        filter.IsCustomerRequest = true;
        var result = await _creditNoteService.GetPagedCreditNotesAsync(tenantId.Value, filter, GetUserRoles(), customerId.Value, cancellationToken);
        return Ok(result);
    }

    [HttpGet("customer-requests/my/{id:int}")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> GetMyCustomerRequest(int id, CancellationToken cancellationToken)
    {
        var tenantId = GetTenantId();
        var customerId = GetRestrictedCustomerId();
        if (!tenantId.HasValue || !customerId.HasValue || customerId.Value <= 0) return Forbid();
        var result = await _creditNoteService.GetCustomerCreditNoteRequestAsync(tenantId.Value, id, GetUserRoles(), customerId.Value, cancellationToken);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    [HttpPost("customer-requests/my/{id:int}/cancel")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> CancelMyCustomerRequest(int id, [FromBody] CustomerCreditNoteRequestCancelRequest request, CancellationToken cancellationToken)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 3)
            return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Cancellation reason must contain at least 3 characters."));
        var tenantId = GetTenantId();
        var customerId = GetRestrictedCustomerId();
        if (!tenantId.HasValue || !customerId.HasValue || customerId.Value <= 0) return Forbid();
        var result = await _creditNoteService.CancelCreditNoteAsync(tenantId.Value, id,
            new CancelCreditNoteRequest { Reason = request.Reason.Trim() }, GetUserDisplayName(), GetUserRoles(), GetUserPermissions(),
            cancellationToken, customerId.Value, customerRequestOnly: true);
        if (!result.Success) return BadRequest(result);
        return Ok(result);
    }

    [HttpGet("customer-requests/summary")]
    public async Task<ActionResult<ApiResponse<CustomerCreditNoteRequestSummaryDto>>> GetCustomerRequestSummary(CancellationToken cancellationToken)
    {
        if (!HasTenantCreditNoteAccess()) return Forbid();
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();
        return Ok(await _creditNoteService.GetCustomerCreditNoteRequestSummaryAsync(tenantId.Value, cancellationToken: cancellationToken));
    }

    [HttpGet("customer-requests")]
    public async Task<ActionResult<ApiResponse<PagedResult<CreditNoteListItemDto>>>> GetTenantCustomerRequests([FromQuery] CustomerCreditNoteRequestQuery query, CancellationToken cancellationToken)
    {
        if (!HasTenantCreditNoteAccess()) return Forbid();
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();
        var filter = MapRequestQuery(query);
        filter.IsCustomerRequest = true;
        return Ok(await _creditNoteService.GetPagedCreditNotesAsync(tenantId.Value, filter, GetUserRoles(), cancellationToken: cancellationToken));
    }

    [HttpGet("customer-requests/{id:int}")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> GetTenantCustomerRequest(int id, CancellationToken cancellationToken)
    {
        if (!HasTenantCreditNoteAccess()) return Forbid();
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();
        var result = await _creditNoteService.GetCustomerCreditNoteRequestAsync(tenantId.Value, id, GetUserRoles(), cancellationToken: cancellationToken);
        if (!result.Success) return NotFound(result);
        return Ok(result);
    }

    [HttpPost("customer-requests/{id:int}/approve")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> ApproveCustomerRequest(int id, [FromBody] CustomerCreditNoteRequestApprovalRequest? request, CancellationToken cancellationToken)
    {
        if (!HasTenantCreditNoteAccess()) return Forbid();
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();
        var result = await _creditNoteService.ApproveCreditNoteAsync(tenantId.Value, id, GetUserDisplayName(), GetUserRoles(), GetUserPermissions(), cancellationToken, request?.ApprovalRemarks, customerRequestOnly: true);
        if (!result.Success) return BadRequest(result);
        return Ok(result);
    }

    [HttpPost("customer-requests/{id:int}/reject")]
    public async Task<ActionResult<ApiResponse<CreditNoteDetailDto>>> RejectCustomerRequest(int id, [FromBody] CustomerCreditNoteRequestRejectionRequest request, CancellationToken cancellationToken)
    {
        var reason = request?.RejectionReason?.Trim();
        if (!HasTenantCreditNoteAccess()) return Forbid();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length < 5 || reason.Length > 500 || !reason.Any(char.IsLetterOrDigit))
            return BadRequest(ApiResponse<CreditNoteDetailDto>.Fail("Rejection reason is required and must contain at least 5 meaningful characters."));
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();
        var result = await _creditNoteService.RejectCreditNoteAsync(tenantId.Value, id,
            new RejectCreditNoteRequest { Reason = reason, AdditionalRemarks = request?.AdditionalRemarks },
            GetUserDisplayName(), GetUserRoles(), GetUserPermissions(), cancellationToken, customerRequestOnly: true);
        if (!result.Success) return BadRequest(result);
        return Ok(result);
    }

    private static CreditNoteFilterRequest MapRequestQuery(CustomerCreditNoteRequestQuery query) => new()
    {
        Page = Math.Max(1, query.PageNumber),
        PageSize = Math.Clamp(query.PageSize, 1, 100),
        Search = query.Search,
        Status = query.Status,
        CustomerId = query.CustomerId,
        InvoiceNumber = query.InvoiceNumber,
        FromDate = query.StartDate,
        ToDate = query.EndDate,
        SortBy = query.SortBy,
        SortDescending = !string.Equals(query.SortOrder, "asc", StringComparison.OrdinalIgnoreCase)
    };
}
