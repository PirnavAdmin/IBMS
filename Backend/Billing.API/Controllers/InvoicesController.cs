using Billing.API.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]
[ApiController]
[Route("api/v1/invoices")]
[Consumes("application/json")]
public class InvoicesController : ControllerBase
{
    private readonly IInvoiceService _invoiceService;
    private readonly IInvoiceRepository _invoiceRepository;
    private readonly IInvoiceCommunicationRepository _communicationRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ICustomerRepository? _customerRepository;
    private readonly ITenantRepository? _tenantRepository;

    public InvoicesController(
        IInvoiceService invoiceService,
        IInvoiceRepository invoiceRepository,
        IInvoiceCommunicationRepository communicationRepository,
        IAuditLogRepository auditLogRepository,
        ICustomerRepository? customerRepository = null,
        ITenantRepository? tenantRepository = null)
    {
        _invoiceService = invoiceService;
        _invoiceRepository = invoiceRepository;
        _communicationRepository = communicationRepository;
        _auditLogRepository = auditLogRepository;
        _customerRepository = customerRepository;
        _tenantRepository = tenantRepository;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<Invoice>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInvoices([FromQuery] InvoiceFilterRequest filter)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        filter ??= new InvoiceFilterRequest();
        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0) return Forbid();
            filter.CustomerId = restrictedCustomerId.Value;
            filter.HideDrafts = true;
        }

        var result = await _invoiceRepository.GetPagedAsync(tenantId.Value, filter);
        return Ok(result);
    }

    [HttpGet("export")]
    public async Task<IActionResult> ExportInvoices(
        [FromQuery] InvoiceFilterRequest filter,
        [FromQuery] string format = "csv",
        [FromQuery] string? dateFormat = null)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue && restrictedCustomerId.Value <= 0) return Forbid();

        var exportFilter = new InvoiceFilterRequest
        {
            SearchTerm = filter?.SearchTerm,
            CustomerId = restrictedCustomerId ?? filter?.CustomerId,
            HideDrafts = restrictedCustomerId.HasValue,
            Status = filter?.Status,
            StartDate = filter?.StartDate,
            EndDate = filter?.EndDate,
            Currency = filter?.Currency,
            PaymentState = filter?.PaymentState,
            MinOutstandingAmount = filter?.MinOutstandingAmount,
            MaxOutstandingAmount = filter?.MaxOutstandingAmount,
            MinTotalAmount = filter?.MinTotalAmount,
            MaxTotalAmount = filter?.MaxTotalAmount,
            SortBy = filter?.SortBy,
            SortOrder = filter?.SortOrder,
            Page = 1,
            PageSize = 10000
        };

        var paged = await _invoiceRepository.GetPagedAsync(tenantId.Value, exportFilter);

        if (Response?.Headers != null)
        {
            Response.Headers["X-Total-Count"] = paged.TotalCount.ToString();
            Response.Headers["X-Exported-Count"] = paged.Items.Count.ToString();
            Response.Headers["X-Export-Truncated"] = (paged.TotalCount > 10000).ToString().ToLowerInvariant();
            Response.Headers["Access-Control-Expose-Headers"] = "X-Total-Count, X-Exported-Count, X-Export-Truncated";
        }

        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            return Ok(ApiResponse<List<Invoice>>.Ok(paged.Items, "Export data generated."));
        }

        var pattern = ResolveDatePattern(dateFormat);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("InvoiceNumber,Date,DueDate,Customer,Status,Currency,Subtotal,DiscountAmount,TaxAmount,ChargesAmount,TotalAmount,PaidAmount,BalanceAmount");
        foreach (var inv in paged.Items)
        {
            var invNumber = Billing.Application.Common.CsvSanitizer.EscapeQuotedContent(inv.InvoiceNumber);
            var custName = Billing.Application.Common.CsvSanitizer.EscapeQuotedContent(inv.Customer?.Name);
            var status = Billing.Application.Common.CsvSanitizer.EscapeQuotedContent(inv.Status);
            var currency = Billing.Application.Common.CsvSanitizer.EscapeQuotedContent(inv.Currency);
            var dateStr = inv.InvoiceDate.ToString(pattern, System.Globalization.CultureInfo.InvariantCulture);
            var dueDateStr = inv.DueDate.HasValue
                ? inv.DueDate.Value.ToString(pattern, System.Globalization.CultureInfo.InvariantCulture)
                : "";

            var formattedDate = $"=\"{dateStr}\"";
            var formattedDueDate = string.IsNullOrEmpty(dueDateStr) ? "\"\"" : $"=\"{dueDateStr}\"";

            sb.AppendLine($"\"{invNumber}\",{formattedDate},{formattedDueDate},\"{custName}\",\"{status}\",\"{currency}\",{inv.Subtotal},{inv.DiscountAmount},{inv.TaxAmount},{inv.ChargesAmount},{inv.TotalAmount},{inv.PaidAmount},{inv.BalanceAmount}");
        }

        var csvBytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        var fileBytes = System.Text.Encoding.UTF8.GetPreamble().Concat(csvBytes).ToArray();
        return File(fileBytes, "text/csv; charset=utf-8", $"invoices_export_{DateTime.UtcNow:yyyyMMddHHmmss}.csv");
    }

    private static string ResolveDatePattern(string? dateFormat)
    {
        if (string.IsNullOrWhiteSpace(dateFormat))
            return "dd/MM/yyyy";

        var normalized = dateFormat.Trim().ToUpperInvariant();
        return normalized switch
        {
            "DD/MM/YYYY" or "DD-MM-YYYY" => "dd/MM/yyyy",
            "MM/DD/YYYY" or "MM-DD-YYYY" => "MM/dd/yyyy",
            "YYYY-MM-DD" or "YYYY/MM/DD" => "yyyy-MM-dd",
            _ => "dd/MM/yyyy"
        };
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(InvoiceSummaryDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSummary()
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue && restrictedCustomerId.Value <= 0) return Forbid();

        var summary = await _invoiceRepository.GetSummaryAsync(tenantId.Value, restrictedCustomerId);
        return Ok(summary);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<Invoice>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetInvoice(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var invoice = await _invoiceRepository.GetByIdAsync(id, tenantId.Value);
        if (invoice == null)
            return NotFound(ApiResponse<Invoice>.Fail("Invoice not found."));

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0 || invoice.CustomerId != restrictedCustomerId.Value ||
                string.Equals(invoice.Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }
        }

        if (_tenantRepository != null)
        {
            var tenant = await _tenantRepository.GetByIdAsync(tenantId.Value);
            if (tenant != null)
            {
                invoice.CompanyName = tenant.Name;
                invoice.CompanyGstin = string.IsNullOrWhiteSpace(tenant.TaxId) ? null : tenant.TaxId.Trim().ToUpperInvariant();
            }
        }

        return Ok(ApiResponse<Invoice>.Ok(invoice));
    }

    [HttpGet("{id:int}/currency-details")]
    public async Task<IActionResult> GetInvoiceCurrencyDetails(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0) return Forbid();
            var invoiceCheck = await _invoiceRepository.GetByIdAsync(id, tenantId.Value);
            if (invoiceCheck == null) return NotFound(ApiResponse<object>.Fail("Invoice not found."));
            if (invoiceCheck.CustomerId != restrictedCustomerId.Value) return Forbid();
        }

        var result = await _invoiceService.GetCurrencyDetailsAsync(id, tenantId.Value);
        return result.Success ? Ok(result) : NotFound(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<Invoice>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDraft([FromBody] Invoice request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        if (request == null)
            return BadRequest(ApiResponse<Invoice>.Fail("Request cannot be null."));

        request.TenantId = tenantId.Value;

        var result = await _invoiceService.CreateDraftAsync(request, tenantId.Value, User.Identity?.Name);
        if (!result.Success)
            return BadRequest(result);

        return CreatedAtAction(nameof(GetInvoice), new { id = result.Data!.Id }, result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<Invoice>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateDraft(int id, [FromBody] Invoice request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        if (request == null)
            return BadRequest(ApiResponse<Invoice>.Fail("Request cannot be null."));

        request.TenantId = tenantId.Value;

        var result = await _invoiceService.UpdateDraftAsync(id, request, tenantId.Value, User.Identity?.Name);
        
        if (!result.Success && result.Message != null && result.Message.Contains("Concurrency error"))
            return Conflict(result);

        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/issue")]
    [ProducesResponseType(typeof(ApiResponse<Invoice>), StatusCodes.Status200OK)]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    public async Task<IActionResult> IssueInvoice(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _invoiceService.IssueInvoiceAsync(id, tenantId.Value, User.Identity?.Name);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/send")]
    [HttpPost("{id:int}/resend")]
    [HttpPost("{id:int}/deliver")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    public async Task<IActionResult> SendInvoice(int id, [FromBody] Billing.Contracts.SendInvoiceRequest? request = null)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var includePayOnline = request?.IncludePayOnlineButton ?? true;
        var result = await _invoiceService.DeliverInvoiceAsync(
            id,
            tenantId.Value,
            User.Identity?.Name,
            includePayOnline ? request?.AllowPartialPayments : null,
            includePayOnline,
            request?.MinimumPaymentAmount,
            request?.MinimumPaymentPercentage);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("{id:int}/communications")]
    [ProducesResponseType(typeof(ApiResponse<List<InvoiceCommunication>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCommunications(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0) return Forbid();
            var invoiceCheck = await _invoiceRepository.GetByIdAsync(id, tenantId.Value);
            if (invoiceCheck == null || invoiceCheck.CustomerId != restrictedCustomerId.Value) return Forbid();
        }

        var comms = await _communicationRepository.GetByInvoiceIdAsync(id, tenantId.Value);
        return Ok(ApiResponse<List<InvoiceCommunication>>.Ok(comms, "Invoice communications retrieved."));
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer")]
    [HttpGet("{id:int}/audit")]
    [ProducesResponseType(typeof(ApiResponse<List<AuditLog>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInvoiceAudit(int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var logs = await _auditLogRepository.GetByEntityAsync(tenantId.Value, "Invoice", id.ToString());
        return Ok(ApiResponse<List<AuditLog>>.Ok(logs, "Invoice audit logs retrieved."));
    }

    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<Invoice>), StatusCodes.Status200OK)]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    public async Task<IActionResult> CancelInvoice(int id, [FromBody] ReasonRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _invoiceService.CancelInvoiceAsync(id, tenantId.Value, request.Reason, User.Identity?.Name);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/void")]
    [ProducesResponseType(typeof(ApiResponse<Invoice>), StatusCodes.Status200OK)]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    public async Task<IActionResult> VoidInvoice(int id, [FromBody] ReasonRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _invoiceService.VoidInvoiceAsync(id, tenantId.Value, request.Reason, User.Identity?.Name);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    private int? GetTenantId() => this.ResolveTenantId();
}
