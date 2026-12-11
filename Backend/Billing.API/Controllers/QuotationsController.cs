using System.Security.Claims;
using Billing.API.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Quotation;
using Billing.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.API.Controllers;

[Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer,Customer")]

[ApiController]
[Route("api/v1/quotations")]
[Consumes("application/json")]
public class QuotationsController : ControllerBase
{
    private readonly IQuotationService _quotationService;
    private readonly IQuotationActionService _actionService;
    private readonly IAuditLogRepository? _auditLogRepo;
    private readonly IQuotationPdfEngine? _quotationPdfEngine;
    private readonly IQuotationRepository? _quotationRepository;
    private readonly ITenantRepository? _tenantRepository;
    private readonly IInvoiceTemplateService? _invoiceTemplateService;
    private readonly ICustomerRepository? _customerRepository;
    private readonly ILogger<QuotationsController> _logger;

    public QuotationsController(
        IQuotationService quotationService,
        IQuotationActionService actionService,
        ILogger<QuotationsController> logger,
        IAuditLogRepository? auditLogRepo = null,
        IQuotationPdfEngine? quotationPdfEngine = null,
        IQuotationRepository? quotationRepository = null,
        ITenantRepository? tenantRepository = null,
        IInvoiceTemplateService? invoiceTemplateService = null,
        ICustomerRepository? customerRepository = null)
    {
        _quotationService = quotationService;
        _actionService = actionService;
        _logger = logger;
        _auditLogRepo = auditLogRepo;
        _quotationPdfEngine = quotationPdfEngine;
        _quotationRepository = quotationRepository;
        _tenantRepository = tenantRepository;
        _invoiceTemplateService = invoiceTemplateService;
        _customerRepository = customerRepository;
    }

    /// <summary>
    /// Retrieve paginated list of quotations with search, status, and date filters.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<QuotationResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQuotations([FromQuery] QuotationListFilterRequest filter)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        filter ??= new QuotationListFilterRequest();
        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0) return Forbid();
            filter.CustomerId = restrictedCustomerId.Value;
            filter.ExcludeDrafts = true;
        }

        var result = await _quotationService.GetPagedListAsync(filter, tenantId.Value);
        return Ok(result);
    }

    /// <summary>
    /// Retrieve complete quotation details by ID with line items and snapshot.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQuotationById([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _quotationService.GetByIdAsync(id, tenantId.Value);
        if (!result.Success || result.Data == null) return NotFound(result);

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0 || result.Data.CustomerId != restrictedCustomerId.Value ||
                string.Equals(result.Data.Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }
        }

        return Ok(result);
    }

    [HttpGet("{id:int}/currency-details")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQuotationCurrencyDetails([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0) return Forbid();
            var detailCheck = await _quotationService.GetByIdAsync(id, tenantId.Value);
            if (!detailCheck.Success || detailCheck.Data == null) return NotFound(detailCheck);
            if (detailCheck.Data.CustomerId != restrictedCustomerId.Value) return Forbid();
        }

        var result = await _quotationService.GetCurrencyDetailsAsync(id, tenantId.Value);
        if (!result.Success) return NotFound(result);

        return Ok(result);
    }

    /// <summary>
    /// Download or preview official Quotation PDF document.
    /// </summary>
    [HttpGet("{id:int}/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQuotationPdf([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        if (_quotationRepository == null || _quotationPdfEngine == null)
            return StatusCode(StatusCodes.Status501NotImplemented, "PDF generation engine is unavailable.");

        var quotation = await _quotationRepository.GetByIdAsync(id, tenantId.Value);
        if (quotation == null) return NotFound("Quotation not found.");

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue)
        {
            if (restrictedCustomerId.Value <= 0 || quotation.CustomerId != restrictedCustomerId.Value ||
                quotation.Status == Domain.Enums.QuotationStatus.Draft)
            {
                return Forbid();
            }
        }

        var tenant = quotation.Tenant ?? (_tenantRepository != null ? await _tenantRepository.GetByIdAsync(tenantId.Value) : null);
        byte[] pdfBytes;
        if (_invoiceTemplateService != null)
        {
            var freeze = quotation.Status != Domain.Enums.QuotationStatus.Draft;
            pdfBytes = await _invoiceTemplateService.GetQuotationPdfBytesAsync(quotation, tenantId.Value, freezeIfIssued: freeze, HttpContext.RequestAborted);
        }
        else
        {
            pdfBytes = _quotationPdfEngine.GenerateQuotationPdf(quotation, tenant);
        }

        return File(pdfBytes, "application/pdf", $"{quotation.QuoteNumber}.pdf");
    }

    /// <summary>
    /// Create a new draft quotation.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDraftQuotation([FromBody] CreateQuotationRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var userName = GetUserName();
        var result = await _quotationService.CreateDraftAsync(request, tenantId.Value, userName);

        if (!result.Success) return BadRequest(result);

        return CreatedAtAction(nameof(GetQuotationById), new { id = result.Data!.Id }, result);
    }

    /// <summary>
    /// Update an existing draft quotation with Draft status and RowVersion validation.
    /// </summary>
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<QuotationDetailResponse>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateDraftQuotation([FromRoute] int id, [FromBody] UpdateQuotationRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _quotationService.UpdateDraftAsync(id, request, tenantId.Value, GetUserName());

        if (!result.Success)
        {
            if (string.Equals(result.ErrorCode, "CONCURRENCY_CONFLICT", StringComparison.OrdinalIgnoreCase)) return Conflict(result);
            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase)) return NotFound(result);
            return BadRequest(result);
        }
        return Ok(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    [HttpPost("{id:int}/send")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendQuotation([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _actionService.SendQuotationAsync(id, tenantId.Value, GetUserName());
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/approve")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Manager")]
    public async Task<IActionResult> ApproveQuotation([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _actionService.ApproveQuotationAsync(id, tenantId.Value, GetUserName());
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("public/decision")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PublicProcessQuotationDecision(
        [FromQuery] string? token,
        [FromQuery] string? action,
        [FromQuery] int? tenantId)
    {
        SetNoCacheHeaders();
        var targetTenant = tenantId ?? GetTenantId() ?? 2;
        var safeToken = token ?? string.Empty;
        var safeAction = action ?? string.Empty;
        var result = await _actionService.ProcessCustomerDecisionAsync(safeToken, safeAction, targetTenant);
        return RenderDecisionHtmlPage(result);
    }

    [HttpGet("public/{id:int}/approve")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PublicApproveQuotation([FromRoute] int id, [FromQuery] int? tenantId)
    {
        SetNoCacheHeaders();
        var targetTenant = tenantId ?? GetTenantId() ?? 2;
        var result = await _actionService.ProcessCustomerDecisionAsync(id.ToString(), "approve", targetTenant);
        return RenderDecisionHtmlPage(result);
    }

    [HttpPost("public/decision")]
    [AllowAnonymous]
    [Consumes("application/x-www-form-urlencoded", "application/json")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PublicConfirmQuotationDecision(
        [FromQuery] string? token,
        [FromQuery] string? action,
        [FromQuery] int? tenantId)
    {
        SetNoCacheHeaders();
        var resolvedToken = token ?? string.Empty;
        var resolvedAction = action ?? string.Empty;
        var resolvedTenantId = tenantId;

        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            if (string.IsNullOrWhiteSpace(resolvedToken)) resolvedToken = form["token"].ToString();
            if (string.IsNullOrWhiteSpace(resolvedAction)) resolvedAction = form["action"].ToString();
            if (!resolvedTenantId.HasValue && int.TryParse(form["tenantId"].ToString(), out var formTenant) && formTenant > 0)
            {
                resolvedTenantId = formTenant;
            }
        }
        else if (Request.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
        {
            try
            {
                using var doc = await System.Text.Json.JsonDocument.ParseAsync(Request.Body);
                var root = doc.RootElement;
                if (string.IsNullOrWhiteSpace(resolvedToken) && root.TryGetProperty("token", out var tProp)) resolvedToken = tProp.GetString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(resolvedAction) && root.TryGetProperty("action", out var aProp)) resolvedAction = aProp.GetString() ?? string.Empty;
                if (!resolvedTenantId.HasValue && root.TryGetProperty("tenantId", out var tidProp))
                {
                    if (tidProp.ValueKind == System.Text.Json.JsonValueKind.Number && tidProp.TryGetInt32(out var numTid)) resolvedTenantId = numTid;
                    else if (int.TryParse(tidProp.GetString(), out var strTid)) resolvedTenantId = strTid;
                }
            }
            catch
            {
                // Keep empty values so validation returns the standard HTML notice
            }
        }

        var targetTenant = resolvedTenantId ?? GetTenantId() ?? 2;
        var result = await _actionService.ProcessCustomerDecisionAsync(resolvedToken, resolvedAction, targetTenant);
        return RenderDecisionHtmlPage(result);
    }

    private void SetNoCacheHeaders()
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Expires"] = "0";
    }

    private IActionResult RenderDecisionConfirmationHtmlPage(string token, string action, int tenantId, QuotationPublicDecisionResult data)
    {
        var normalizedAction = action.Trim().ToLowerInvariant();
        var isApprove = normalizedAction == "approve";
        var alternateAction = isApprove ? "decline" : "approve";
        var actionTitle = isApprove ? "Confirm Quotation Approval" : "Confirm Quotation Decline";
        var actionBtnLabel = isApprove ? "Confirm &amp; Approve Quotation" : "Confirm &amp; Decline Quotation";
        var altBtnLabel = isApprove ? "Decline Instead" : "Approve Instead";
        var accentBg = isApprove ? "#16a34a" : "#dc2626";
        var badgeBg = isApprove ? "#dcfce7" : "#fee2e2";
        var badgeColor = isApprove ? "#166534" : "#991b1b";
        var badgeText = isApprove ? "Ready to Approve" : "Ready to Decline";
        var encodedToken = System.Net.WebUtility.HtmlEncode(token);
        var encodedAction = System.Net.WebUtility.HtmlEncode(normalizedAction);
        var encodedAltAction = System.Net.WebUtility.HtmlEncode(alternateAction);

        var html = @"<!DOCTYPE html>
<html lang='en'>
<head>
  <meta charset='utf-8'>
  <meta name='viewport' content='width=device-width, initial-scale=1.0'>
  <title>" + actionTitle + @"</title>
</head>
<body style='margin:0;padding:40px 16px;background:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,sans-serif;color:#1e293b;display:flex;justify-content:center;align-items:flex-start;min-height:100vh;box-sizing:border-box;'>
  <div style='background:#ffffff;max-width:540px;width:100%;border-radius:16px;box-shadow:0 12px 35px rgba(0,0,0,0.06);border:1px solid #e2e8f0;overflow:hidden;'>
    <div style='background:linear-gradient(135deg,#1e293b 0%,#0f172a 100%);padding:22px 24px;color:#ffffff;display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:12px;'>
      <div>
        <div style='font-size:12px;text-transform:uppercase;letter-spacing:1.5px;color:#94a3b8;font-weight:600;'>" + System.Net.WebUtility.HtmlEncode(data.CompanyName) + @"</div>
        <div style='font-size:18px;font-weight:700;margin-top:2px;'>Quotation Confirmation</div>
      </div>
      <div><span style='background:" + badgeBg + ";color:" + badgeColor + @";padding:5px 12px;border-radius:20px;font-weight:700;font-size:12px;white-space:nowrap;'>" + badgeText + @"</span></div>
    </div>
    <div style='padding:32px;text-align:center;'>
      <h2 style='margin:0 0 10px;font-size:22px;font-weight:700;color:#0f172a;'>" + actionTitle + @"</h2>
      <p style='color:#64748b;font-size:14px;line-height:1.6;margin:0 0 22px;'>" + System.Net.WebUtility.HtmlEncode(data.Message) + @"</p>
      <div style='background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:18px 20px;text-align:left;margin-bottom:22px;'>
        <table style='width:100%;border-collapse:collapse;font-size:14px;'>
          <tr><td style='color:#64748b;padding:6px 0;'>Quote Number:</td><td style='font-weight:700;color:#0f172a;text-align:right;padding:6px 0;'>" + System.Net.WebUtility.HtmlEncode(data.QuoteNumber) + @"</td></tr>
          <tr><td style='color:#64748b;padding:6px 0;'>Customer:</td><td style='font-weight:600;color:#0f172a;text-align:right;padding:6px 0;'>" + System.Net.WebUtility.HtmlEncode(data.CustomerName) + @"</td></tr>" +
          (data.ValidUntil.HasValue ? $"<tr><td style='color:#64748b;padding:6px 0;'>Valid Until:</td><td style='font-weight:600;color:#0f172a;text-align:right;padding:6px 0;'>{data.ValidUntil.Value:dd MMM yyyy}</td></tr>" : string.Empty) +
          (!string.Equals(data.BaseCurrencyCode, data.Currency, StringComparison.OrdinalIgnoreCase) && data.ExchangeRate > 0m ? $"<tr><td style='color:#64748b;padding:6px 0;'>Exchange Rate:</td><td style='font-weight:600;color:#0f172a;text-align:right;padding:6px 0;'>1 {System.Net.WebUtility.HtmlEncode(data.BaseCurrencyCode)} = {data.ExchangeRate:0.######} {System.Net.WebUtility.HtmlEncode(data.Currency)}</td></tr>" : string.Empty) +
          (data.Subtotal > 0m ? $"<tr><td style='color:#64748b;padding:6px 0;'>Subtotal:</td><td style='color:#0f172a;text-align:right;padding:6px 0;'>{System.Net.WebUtility.HtmlEncode(data.CurrencySymbol)}{data.Subtotal:N2}</td></tr>" : string.Empty) +
          (data.DiscountAmount > 0m ? $"<tr><td style='color:#64748b;padding:6px 0;'>Discount:</td><td style='color:#dc2626;text-align:right;padding:6px 0;'>-{System.Net.WebUtility.HtmlEncode(data.CurrencySymbol)}{data.DiscountAmount:N2}</td></tr>" : string.Empty) +
          (data.TaxAmount > 0m ? $"<tr><td style='color:#64748b;padding:6px 0;'>Tax:</td><td style='color:#0f172a;text-align:right;padding:6px 0;'>{System.Net.WebUtility.HtmlEncode(data.CurrencySymbol)}{data.TaxAmount:N2}</td></tr>" : string.Empty) +
          (data.ChargesAmount > 0m ? $"<tr><td style='color:#64748b;padding:6px 0;'>Additional Charges:</td><td style='color:#0f172a;text-align:right;padding:6px 0;'>{System.Net.WebUtility.HtmlEncode(data.CurrencySymbol)}{data.ChargesAmount:N2}</td></tr>" : string.Empty) +
          @"<tr><td style='color:#0f172a;font-weight:700;padding:8px 0;border-top:1px solid #e2e8f0;'>Total Payable:</td><td style='font-weight:700;color:#0f172a;text-align:right;padding:8px 0;border-top:1px solid #e2e8f0;'>" + System.Net.WebUtility.HtmlEncode(data.CurrencySymbol) + data.TotalAmount.ToString("N2") + " " + System.Net.WebUtility.HtmlEncode(data.Currency) + @"</td></tr>
        </table>
      </div>
      <form id='decision-form' method='post' action='/api/v1/quotations/public/decision' style='margin:0;'>
        <input type='hidden' name='token' value='" + encodedToken + @"' />
        <input type='hidden' name='action' value='" + encodedAction + @"' />
        <input type='hidden' name='tenantId' value='" + tenantId + @"' />
        <button id='confirm-btn' type='submit' style='width:100%;background:" + accentBg + @";color:#ffffff;border:none;border-radius:10px;padding:13px 20px;font-size:15px;font-weight:700;cursor:pointer;'>" + actionBtnLabel + @"</button>
      </form>
      <form method='post' action='/api/v1/quotations/public/decision' style='margin:10px 0 0;'>
        <input type='hidden' name='token' value='" + encodedToken + @"' />
        <input type='hidden' name='action' value='" + encodedAltAction + @"' />
        <input type='hidden' name='tenantId' value='" + tenantId + @"' />
        <button type='submit' style='width:100%;background:#ffffff;color:#475569;border:1px solid #cbd5e1;border-radius:10px;padding:10px 18px;font-size:13px;font-weight:600;cursor:pointer;'>" + altBtnLabel + @"</button>
      </form>
      <div style='font-size:12px;color:#94a3b8;margin-top:16px;line-height:1.5;'>Once confirmed, your quotation response is saved permanently and single-use buttons are locked.</div>
    </div>
  </div>
  <script>
    (function () {
      var form = document.getElementById('decision-form');
      var btn = document.getElementById('confirm-btn');
      if (!form || !btn) return;
      form.addEventListener('submit', function () {
        btn.disabled = true;
        btn.textContent = 'Recording Decision...';
      });
    })();
  </script>
</body>
</html>";

        return Content(html, "text/html");
    }

    private IActionResult RenderDecisionHtmlPage(ApiResponse<QuotationPublicDecisionResult> result)
    {
        if (!result.Success || result.Data == null)
        {
            var errorHtml = @"<!DOCTYPE html>
<html lang='en'>
<head>
  <meta charset='utf-8'>
  <meta name='viewport' content='width=device-width, initial-scale=1.0'>
  <title>Quotation Decision - Notice</title>
</head>
<body style='margin:0;padding:48px 16px;background:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,sans-serif;color:#1e293b;display:flex;justify-content:center;align-items:flex-start;min-height:100vh;box-sizing:border-box;'>
  <div style='background:#ffffff;max-width:520px;width:100%;border-radius:16px;box-shadow:0 10px 30px rgba(0,0,0,0.06);border:1px solid #e2e8f0;overflow:hidden;text-align:center;'>
    <div style='background:#0f172a;padding:24px;color:#ffffff;'>
      <h3 style='margin:0;font-size:16px;font-weight:600;letter-spacing:1px;text-transform:uppercase;'>INVOICE &bull; BILLING</h3>
    </div>
    <div style='padding:36px 32px;'>
      <div style='width:64px;height:64px;background:#fef2f2;color:#dc2626;border-radius:50%;display:inline-flex;align-items:center;justify-content:center;font-size:30px;margin-bottom:20px;border:1px solid #fee2e2;'>&#9888;</div>
      <h2 style='margin:0 0 12px;font-size:22px;color:#0f172a;'>Notice</h2>
      <p style='color:#64748b;font-size:15px;line-height:1.6;margin:0 0 24px;'>" + System.Net.WebUtility.HtmlEncode(result.Message) + @"</p>
      <div style='background:#f8fafc;padding:14px;border-radius:8px;font-size:13px;color:#64748b;border:1px solid #e2e8f0;'>
        If you believe this is an error or need a refreshed quote, please contact our support team.
      </div>
    </div>
  </div>
</body>
</html>";
            return Content(errorHtml, "text/html");
        }

        var data = result.Data;
        var isApproved = string.Equals(data.Decision, "Approved", StringComparison.OrdinalIgnoreCase);
        var decisionColor = isApproved ? "#16a34a" : "#dc2626";
        var decisionBg = isApproved ? "#dcfce7" : "#fee2e2";

        string pageTitle;
        string headerIcon;
        string headerTitle;
        string headerDesc;
        string statusBadge;
        string noticeBox;

        if (data.IsAlreadyRecorded)
        {
            pageTitle = "Decision Already Recorded";
            headerIcon = "<div style='width:64px;height:64px;background:#f1f5f9;color:#475569;border-radius:50%;display:inline-flex;align-items:center;justify-content:center;font-size:30px;margin-bottom:18px;border:1px solid #cbd5e1;'>&#128274;</div>";
            headerTitle = "Decision Already Recorded";
            headerDesc = "Your decision for quotation <strong>" + System.Net.WebUtility.HtmlEncode(data.QuoteNumber) + "</strong> was already saved on <strong>" + (data.RespondedAtUtc.HasValue ? data.RespondedAtUtc.Value.ToString("dd MMM yyyy, hh:mm tt") : "") + " UTC</strong>.";
            statusBadge = "<span style='background:" + decisionBg + ";color:" + decisionColor + ";padding:4px 12px;border-radius:20px;font-weight:700;font-size:13px;'>" + data.Decision + "</span>";
            noticeBox = @"<div style='background:#fffbeb;border:1px solid #fef3c7;border-left:4px solid #f59e0b;padding:14px 16px;border-radius:8px;text-align:left;margin-top:20px;'>
              <div style='font-size:13px;font-weight:700;color:#92400e;margin-bottom:4px;'>&#128274; Buttons Permanently Inactive</div>
              <div style='font-size:12px;color:#78350f;line-height:1.5;'>
                For data integrity and security, quotation action buttons can only be used once. Since a response was already recorded, these buttons will not process any further changes.
              </div>
            </div>";
        }
        else if (isApproved)
        {
            pageTitle = "Quotation Approved";
            headerIcon = "<div style='width:64px;height:64px;background:#dcfce7;color:#16a34a;border-radius:50%;display:inline-flex;align-items:center;justify-content:center;font-size:32px;margin-bottom:18px;border:1px solid #bbf7d0;'>&#10003;</div>";
            headerTitle = "Quotation Approved!";
            headerDesc = "Thank you! Quotation <strong>" + System.Net.WebUtility.HtmlEncode(data.QuoteNumber) + "</strong> has been approved. Our billing team will finalize and issue your official tax invoice shortly.";
            statusBadge = "<span style='background:#dcfce7;color:#16a34a;padding:4px 12px;border-radius:20px;font-weight:700;font-size:13px;'>Approved</span>";
            noticeBox = @"<div style='background:#f0fdf4;border:1px solid #bbf7d0;border-left:4px solid #16a34a;padding:14px 16px;border-radius:8px;text-align:left;margin-top:20px;'>
              <div style='font-size:13px;font-weight:700;color:#166534;margin-bottom:4px;'>&#10003; Confirmation Finalized</div>
              <div style='font-size:12px;color:#14532d;line-height:1.5;'>
                Your decision has been updated in real time. The action buttons in your email are now permanently locked.
              </div>
            </div>";
        }
        else
        {
            pageTitle = "Quotation Declined";
            headerIcon = "<div style='width:64px;height:64px;background:#fee2e2;color:#dc2626;border-radius:50%;display:inline-flex;align-items:center;justify-content:center;font-size:30px;margin-bottom:18px;border:1px solid #fecaca;'>&#10006;</div>";
            headerTitle = "Quotation Declined";
            headerDesc = "Quotation <strong>" + System.Net.WebUtility.HtmlEncode(data.QuoteNumber) + "</strong> has been marked as declined. Our sales team has been notified.";
            statusBadge = "<span style='background:#fee2e2;color:#dc2626;padding:4px 12px;border-radius:20px;font-weight:700;font-size:13px;'>Declined</span>";
            noticeBox = @"<div style='background:#fef2f2;border:1px solid #fee2e2;border-left:4px solid #dc2626;padding:14px 16px;border-radius:8px;text-align:left;margin-top:20px;'>
              <div style='font-size:13px;font-weight:700;color:#991b1b;margin-bottom:4px;'>&#10006; Decision Recorded</div>
              <div style='font-size:12px;color:#7f1d1d;line-height:1.5;'>
                Your response is stored. The action buttons in your email are now permanently locked.
              </div>
            </div>";
        }

        var html = @"<!DOCTYPE html>
<html lang='en'>
<head>
  <meta charset='utf-8'>
  <meta name='viewport' content='width=device-width, initial-scale=1.0'>
  <title>" + pageTitle + @"</title>
</head>
<body style='margin:0;padding:40px 16px;background:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,sans-serif;color:#1e293b;display:flex;justify-content:center;align-items:flex-start;min-height:100vh;box-sizing:border-box;'>
  <div style='background:#ffffff;max-width:540px;width:100%;border-radius:16px;box-shadow:0 12px 35px rgba(0,0,0,0.06);border:1px solid #e2e8f0;overflow:hidden;'>
    <div style='background:linear-gradient(135deg,#1e293b 0%,#0f172a 100%);padding:22px 24px;color:#ffffff;display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:12px;'>
      <div>
        <div style='font-size:12px;text-transform:uppercase;letter-spacing:1.5px;color:#94a3b8;font-weight:600;'>" + System.Net.WebUtility.HtmlEncode(data.CompanyName) + @"</div>
        <div style='font-size:18px;font-weight:700;margin-top:2px;'>Customer Decision Portal</div>
      </div>
      <div>" + statusBadge + @"</div>
    </div>
    <div style='padding:36px 32px;text-align:center;'>
      " + headerIcon + @"
      <h2 style='margin:0 0 10px;font-size:24px;font-weight:700;color:#0f172a;'>" + headerTitle + @"</h2>
      <p style='color:#64748b;font-size:15px;line-height:1.6;margin:0 0 24px;'>" + headerDesc + @"</p>
      
      <div style='background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:20px;text-align:left;margin-bottom:8px;'>
        <div style='font-size:11px;text-transform:uppercase;letter-spacing:1px;color:#94a3b8;font-weight:700;margin-bottom:12px;'>Quotation Summary</div>
        <table style='width:100%;border-collapse:collapse;font-size:14px;'>
          <tr>
            <td style='color:#64748b;padding:6px 0;'>Quote Number:</td>
            <td style='font-weight:600;color:#0f172a;text-align:right;padding:6px 0;'>" + System.Net.WebUtility.HtmlEncode(data.QuoteNumber) + @"</td>
          </tr>
          <tr>
            <td style='color:#64748b;padding:6px 0;'>Customer:</td>
            <td style='font-weight:600;color:#0f172a;text-align:right;padding:6px 0;'>" + System.Net.WebUtility.HtmlEncode(data.CustomerName) + @"</td>
          </tr>
          <tr>
            <td style='color:#64748b;padding:6px 0;'>Total Amount:</td>
            <td style='font-weight:700;color:#0f172a;text-align:right;padding:6px 0;'>" + System.Net.WebUtility.HtmlEncode(data.Currency) + " " + data.TotalAmount.ToString("N2") + @"</td>
          </tr>
          <tr>
            <td style='color:#64748b;padding:6px 0;'>Decision:</td>
            <td style='font-weight:700;color:" + decisionColor + @";text-align:right;padding:6px 0;'>" + data.Decision + @"</td>
          </tr>
          <tr>
            <td style='color:#64748b;padding:6px 0;'>Timestamp:</td>
            <td style='font-weight:500;color:#475569;text-align:right;padding:6px 0;'>" + (data.RespondedAtUtc.HasValue ? data.RespondedAtUtc.Value.ToString("dd MMM yyyy, hh:mm tt") : "") + @" UTC</td>
          </tr>
        </table>
      </div>

      " + noticeBox + @"

      <div style='margin-top:28px;padding-top:20px;border-top:1px solid #e2e8f0;font-size:12px;color:#94a3b8;line-height:1.6;'>
        Have questions? Please reach out directly to your account representative or billing support.<br/>
        &copy; " + DateTime.UtcNow.Year + " " + System.Net.WebUtility.HtmlEncode(data.CompanyName) + @". All rights reserved.
      </div>
    </div>
  </div>
</body>
</html>";

        return Content(html, "text/html");
    }

    [Authorize(Roles = "Customer")]
    [HttpPost("{id:int}/customer-decision")]
    [ProducesResponseType(typeof(ApiResponse<QuotationPublicDecisionResult>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SubmitCustomerDecision([FromRoute] int id, [FromBody] AuthenticatedCustomerDecisionRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var customerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (!customerId.HasValue || customerId.Value <= 0) return Forbid();

        var result = await _actionService.CustomerDecisionAsync(
            id,
            tenantId.Value,
            customerId.Value,
            request?.Action ?? string.Empty,
            request?.Reason,
            GetUserName());

        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]

    public async Task<IActionResult> CancelQuotation([FromRoute] int id, [FromBody] CancelQuotationRequest request)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _actionService.CancelQuotationAsync(id, tenantId.Value, request?.Reason ?? string.Empty, GetUserName());
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User")]
    [HttpPost("{id:int}/convert")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConvertQuotation([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var result = await _actionService.ConvertToInvoiceAsync(id, tenantId.Value, GetUserName());
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("{id:int}/communication")]
    [ProducesResponseType(typeof(ApiResponse<List<QuotationCommunicationDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCommunicationHistory([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var detail = await _quotationService.GetByIdAsync(id, tenantId.Value);
        if (!detail.Success || detail.Data == null) return NotFound(detail);

        var restrictedCustomerId = await this.ResolveRestrictedCustomerIdAsync(_customerRepository, tenantId.Value);
        if (restrictedCustomerId.HasValue && (restrictedCustomerId.Value <= 0 || detail.Data.CustomerId != restrictedCustomerId.Value))
            return Forbid();

        return Ok(ApiResponse<List<QuotationCommunicationDto>>.Ok(detail.Data.Communications, "Communication history fetched"));
    }

    [Authorize(Roles = "TenantAdmin,SuperAdmin,Admin,BillingManager,Accountant,User,Viewer")]
    [HttpGet("{id:int}/audit")]
    [ProducesResponseType(typeof(ApiResponse<List<AuditLog>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAuditLogs([FromRoute] int id)
    {
        var tenantId = GetTenantId();
        if (!tenantId.HasValue) return Forbid();

        var logs = _auditLogRepo != null
            ? await _auditLogRepo.GetByEntityAsync(tenantId.Value, "Quotation", id.ToString())
            : new List<AuditLog>();
        return Ok(ApiResponse<List<AuditLog>>.Ok(logs ?? new List<AuditLog>(), "Audit logs fetched"));
    }

    private int? GetTenantId()
    {
        var tenantClaim = User.FindFirst("TenantId")?.Value ?? User.FindFirst("tenant_id")?.Value;
        if (int.TryParse(tenantClaim, out var tenantId) && tenantId > 0) return tenantId;

        if (User.IsInRole("SuperAdmin"))
        {
            if (Request.Headers.TryGetValue("X-Tenant-Id", out var headerVal) && int.TryParse(headerVal, out var headerTenantId) && headerTenantId > 0)
                return headerTenantId;

            if (Request.Query.TryGetValue("tenantId", out var queryVal) && int.TryParse(queryVal, out var queryTenantId) && queryTenantId > 0)
                return queryTenantId;

            return 1;
        }

        return null;
    }

    private string GetUserName()
    {
        // These service arguments are stored in audit UserName and communication SentBy.
        return User.FindFirst(ClaimTypes.Name)?.Value
            ?? User.FindFirst("name")?.Value
            ?? User.FindFirst(ClaimTypes.Email)?.Value
            ?? User.FindFirst("email")?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value
            ?? "system";
    }
}

public class CancelQuotationRequest
{
    public string? Reason { get; set; }
}

