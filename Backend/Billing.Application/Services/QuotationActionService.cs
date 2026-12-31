using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Financial;
using Billing.Contracts.Numbering;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using System.Text.Json;
using Billing.Contracts.Quotation;

namespace Billing.Application.Services;

public class QuotationActionService : IQuotationActionService
{
    private readonly IQuotationRepository _quotationRepository;
    private readonly IInvoiceRepository _invoiceRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IFinancialCalculationEngine _financialEngine;
    private readonly INumberGenerationService _numberGenerationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IOutboxService? _outboxService;
    private readonly IEmailService _emailService;
    private readonly IQuotationPdfEngine? _quotationPdfEngine;
    private readonly ITenantRepository? _tenantRepository;
    private readonly INotificationLogRepository? _notificationLogRepository;
    private readonly INotificationService? _notificationService;
    private readonly IInAppNotificationService? _inAppNotificationService;
    private readonly IInvoiceTemplateService? _invoiceTemplateService;
    private readonly IPurchaseRequestRepository? _purchaseRequestRepository;
    private readonly ISubscriptionService? _subscriptionService;
    private readonly IProductRepository? _productRepository;

    public QuotationActionService(
        IQuotationRepository quotationRepository,
        IInvoiceRepository invoiceRepository,
        IUnitOfWork unitOfWork,
        IFinancialCalculationEngine financialEngine,
        INumberGenerationService numberGenerationService,
        IAuditLogRepository auditLogRepository,
        IEmailService emailService,
        IOutboxService? outboxService = null,
        IQuotationPdfEngine? quotationPdfEngine = null,
        ITenantRepository? tenantRepository = null,
        INotificationLogRepository? notificationLogRepository = null,
        INotificationService? notificationService = null,
        IInAppNotificationService? inAppNotificationService = null,
        IInvoiceTemplateService? invoiceTemplateService = null,
        IPurchaseRequestRepository? purchaseRequestRepository = null,
        ISubscriptionService? subscriptionService = null,
        IProductRepository? productRepository = null)
    {
        _quotationRepository = quotationRepository;
        _invoiceRepository = invoiceRepository;
        _unitOfWork = unitOfWork;
        _financialEngine = financialEngine;
        _numberGenerationService = numberGenerationService;
        _auditLogRepository = auditLogRepository;
        _outboxService = outboxService;
        _emailService = emailService;
        _quotationPdfEngine = quotationPdfEngine;
        _tenantRepository = tenantRepository;
        _notificationLogRepository = notificationLogRepository;
        _notificationService = notificationService;
        _inAppNotificationService = inAppNotificationService;
        _invoiceTemplateService = invoiceTemplateService;
        _purchaseRequestRepository = purchaseRequestRepository;
        _subscriptionService = subscriptionService;
        _productRepository = productRepository;
    }

    public async Task<ApiResponse<bool>> CalculateAndFreezeSnapshotAsync(int quotationId, int tenantId)
    {
        var quotation = await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId) 
            ?? await _quotationRepository.GetByIdAsync(quotationId, tenantId);
        if (quotation == null)
            return ApiResponse<bool>.Fail("Quotation not found");

        if (quotation.Status != QuotationStatus.Draft)
            return ApiResponse<bool>.Fail("Only Draft quotations can be recalculated and frozen.");

        var request = new FinancialCalculationRequest
        {
            TransactionDate = quotation.QuotationDate,
            Items = quotation.Items.Select(i => new FinancialLineItemRequest
            {
                Name = i.Description,
                ProductCode = i.ProductId.ToString(),
                UnitPrice = i.UnitPrice,
                Quantity = i.Quantity,
                LineDiscountType = i.DiscountType,
                LineDiscountValue = i.DiscountRate,
                TaxCode = i.TaxType,
                TaxRatePercent = i.TaxRate
            }).ToList()
        };

        var calcResult = await _financialEngine.CalculateAsync(request, tenantId);
        if (!calcResult.Success || calcResult.Data == null)
            return ApiResponse<bool>.Fail("Calculation failed: " + calcResult.Message);

        var data = calcResult.Data;
        quotation.Subtotal = data.NetItemSubtotal;
        quotation.DiscountAmount = data.TotalLineDiscounts + data.InvoiceDiscountAmount;
        quotation.TaxAmount = data.TotalTaxes;
        quotation.ChargesAmount = data.ChargesTotal;
        quotation.TotalAmount = data.GrandTotal;

        for (int i = 0; i < quotation.Items.Count; i++)
        {
            var item = quotation.Items.ElementAt(i);
            var calcItem = data.Items[i];
            
            item.DiscountAmount = calcItem.DiscountAmount;
            item.TaxAmount = calcItem.TaxAmount;
            item.TotalAmount = calcItem.LineTotal;
        }

        await _quotationRepository.UpdateAsync(quotation);

        return ApiResponse<bool>.Ok(true, "Snapshot frozen successfully.");
    }

    public async Task<ApiResponse<string>> GenerateQuotationNumberAsync(int tenantId)
    {
        var request = new GenerateNumberRequest
        {
            DocumentType = "Quotation",
            TransactionDate = DateTime.UtcNow
        };

        var response = await _numberGenerationService.GenerateNextNumberAsync(request, tenantId);
        if (!response.Success || response.Data == null)
            return ApiResponse<string>.Fail(response.Message ?? "Number generation failed");

        return ApiResponse<string>.Ok(response.Data.GeneratedNumber, "Generated successfully");
    }

    public async Task<ApiResponse<bool>> SendQuotationAsync(int quotationId, int tenantId, string userId)
    {
        var quotation = await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId)
            ?? await _quotationRepository.GetByIdAsync(quotationId, tenantId);
        if (quotation == null) return ApiResponse<bool>.Fail("Not found");

        if (quotation.Status != QuotationStatus.Draft)
            return ApiResponse<bool>.Fail("Only Draft quotes can be sent.");

        if (quotation.CustomerId <= 0)
            return ApiResponse<bool>.Fail("Customer is required before sending.");

        if (quotation.Items == null || !quotation.Items.Any())
            return ApiResponse<bool>.Fail("Quotation must contain at least one line item before sending.", errorCode: "EMPTY_ITEMS");

        if (quotation.TotalAmount <= 0)
            return ApiResponse<bool>.Fail("Quotation total amount must be greater than zero before sending.", errorCode: "INVALID_TOTAL");

        if (quotation.ValidUntil.Date < DateTime.UtcNow.Date)
            return ApiResponse<bool>.Fail("Quotation validity has expired and cannot be sent.", errorCode: "EXPIRED_VALIDITY");

        var customer = quotation.Customer;
        var recipient = customer?.Email;
        if (customer == null || string.IsNullOrWhiteSpace(recipient))
            return ApiResponse<bool>.Fail("Customer does not have a valid email address.");

        var tenant = quotation.Tenant ?? (_tenantRepository != null ? await _tenantRepository.GetByIdAsync(tenantId) : null);
        var baseCurrency = tenant?.GetBaseCurrency() ?? (string.IsNullOrWhiteSpace(quotation.BaseCurrencyCode) ? "INR" : quotation.BaseCurrencyCode.Trim().ToUpperInvariant());
        var currency = !string.IsNullOrWhiteSpace(quotation.CurrencyCode)
            ? quotation.CurrencyCode.Trim().ToUpperInvariant()
            : (!string.IsNullOrWhiteSpace(customer.Currency) ? customer.Currency.Trim().ToUpperInvariant() : baseCurrency);

        if (string.IsNullOrWhiteSpace(quotation.CurrencyCode))
        {
            quotation.BaseCurrencyCode = baseCurrency;
            quotation.CurrencyCode = currency;
            if (quotation.ExchangeRate <= 0m) quotation.ExchangeRate = 1m;
            if (quotation.ConvertedTotalAmount == 0m && quotation.TotalAmount > 0m)
            {
                quotation.ConvertedSubtotal = quotation.Subtotal;
                quotation.ConvertedDiscountAmount = quotation.DiscountAmount;
                quotation.ConvertedTaxAmount = quotation.TaxAmount;
                quotation.ConvertedChargesAmount = quotation.ChargesAmount;
                quotation.ConvertedTotalAmount = quotation.TotalAmount;
            }
            if (quotation.ExchangeRateTimestamp == null)
            {
                quotation.ExchangeRateTimestamp = DateTime.UtcNow;
                quotation.ExchangeRateProvider ??= string.Equals(baseCurrency, currency, StringComparison.OrdinalIgnoreCase) ? "Identity" : "Snapshot";
            }
        }
        var subject = $"Quotation {quotation.QuoteNumber}";

        if (string.IsNullOrWhiteSpace(quotation.PublicActionToken))
        {
            quotation.PublicActionToken = Guid.NewGuid().ToString("N");
        }

        // 1. Generate Quotation PDF
        byte[]? pdfBytes = null;
        string pdfFileName = $"{quotation.QuoteNumber}.pdf";
        if (_invoiceTemplateService != null)
        {
            try
            {
                pdfBytes = await _invoiceTemplateService.GetQuotationPdfBytesAsync(quotation, tenantId, freezeIfIssued: true);
            }
            catch
            {
                // Fallback gracefully if template PDF generation encounters an issue
            }
        }
        if (pdfBytes == null && _quotationPdfEngine != null)
        {
            try
            {
                pdfBytes = _quotationPdfEngine.GenerateQuotationPdf(quotation, tenant);
            }
            catch
            {
                // Fallback gracefully if PDF generation encounters an issue
            }
        }

        // 2. Build Clean Minimal Email Body (Fallback)
        var body = BuildQuotationHtmlEmail(quotation, customer, tenant, currency, pdfBytes != null);

        if (_notificationService != null)
        {
            var notifResult = _notificationService is NotificationService concreteNotificationService
                ? await concreteNotificationService.SendQuotationNotificationAsync(
                    quotationId,
                    tenantId,
                    userId,
                    pdfBytes,
                    pdfBytes != null ? pdfFileName : null,
                    quotation.PublicActionToken)
                : await _notificationService.SendQuotationNotificationAsync(
                    quotationId,
                    tenantId,
                    userId,
                    pdfBytes,
                    pdfBytes != null ? pdfFileName : null);

            if (!notifResult.Success)
            {
                return ApiResponse<bool>.Fail(notifResult.Message);
            }

            if (notifResult.Data != null)
            {
                subject = notifResult.Data.Subject;
                body = notifResult.Data.Message;
            }
        }
        else
        {
            // Send Email fallback if notification service not provided
            try
            {
                using (tenantId > 0 ? AmbientTenantContext.SetTenantId(tenantId) : null)
                {
                    await _emailService.SendEmailAsync(recipient, subject, body, pdfBytes, pdfBytes != null ? pdfFileName : null);
                }

                if (_notificationLogRepository != null)
                {
                    try
                    {
                        await _notificationLogRepository.AddAsync(new NotificationLog
                        {
                            TenantId = tenantId,
                            EventType = "QuotationSent",
                            EntityType = "Quotation",
                            EntityId = quotationId,
                            Channel = "Email",
                            Recipient = recipient,
                            Subject = subject,
                            Message = body,
                            Status = "Sent",
                            SentAtUtc = DateTime.UtcNow,
                            SentBy = userId ?? "System",
                            RetryCount = 0
                        });
                    }
                    catch
                    {
                        // Non-blocking log persistence
                    }
                }
            }
            catch (Exception ex)
            {
                if (_notificationLogRepository != null)
                {
                    try
                    {
                        await _notificationLogRepository.AddAsync(new NotificationLog
                        {
                            TenantId = tenantId,
                            EventType = "QuotationSent",
                            EntityType = "Quotation",
                            EntityId = quotationId,
                            Channel = "Email",
                            Recipient = recipient,
                            Subject = subject,
                            Message = body,
                            Status = "Failed",
                            FailureReason = ex.Message,
                            NextRetryAtUtc = DateTime.UtcNow.AddMinutes(5),
                            SentAtUtc = DateTime.UtcNow,
                            SentBy = userId ?? "System",
                            RetryCount = 0
                        });
                    }
                    catch
                    {
                    }
                }

                return ApiResponse<bool>.Fail($"Failed to send quotation email: {ex.Message}");
            }
        }

        try
        {
            quotation.Status = QuotationStatus.Sent;
            quotation.Communications.Add(new QuotationCommunication
            {
                QuotationId = quotationId,
                CommunicationType = "Email",
                Recipient = recipient,
                Subject = subject,
                Message = $"Quotation {quotation.QuoteNumber} sent to {recipient}. Items: {quotation.Items.Count}, Total: {quotation.TotalAmount:0.00} {currency}. PDF attached: {(pdfBytes != null ? "Yes" : "No")}.",
                Status = "Sent",
                SentAt = DateTime.UtcNow,
                SentBy = userId ?? string.Empty
            });
            await _quotationRepository.UpdateAsync(quotation);
            
            var auditLog = new AuditLog
            {
                TenantId = tenantId,
                CustomerId = quotation.CustomerId,
                EntityName = "Quotation",
                EntityId = quotationId.ToString(),
                Action = "Sent",
                UserName = userId ?? string.Empty,
                Changes = $"Status changed to Sent. Quotation email with PDF sent to {recipient}.",
                Timestamp = DateTime.UtcNow
            };
            await _auditLogRepository.AddAsync(auditLog);

            if (_outboxService != null)
            {
                try
                {
                    await _outboxService.PublishEventAsync(tenantId, "quotation.sent", new
                    {
                        QuotationId = quotation.Id,
                        QuoteNumber = quotation.QuoteNumber,
                        CustomerId = quotation.CustomerId,
                        CustomerName = quotation.Customer?.Name,
                        TotalAmount = quotation.TotalAmount,
                        Currency = currency,
                        Recipient = recipient,
                        SentAtUtc = DateTime.UtcNow
                    });
                }
                catch
                {
                }
            }
            
            return ApiResponse<bool>.Ok(true, "Quotation sent.");
        }
        catch (Exception ex)
        {
            return ApiResponse<bool>.Fail($"Failed to record quotation status: {ex.Message}");
        }
    }

    private static string BuildQuotationHtmlEmail(Quotation quotation, Customer customer, Tenant? tenant, string currency, bool hasPdfAttachment)
    {
        var companyName = !string.IsNullOrWhiteSpace(tenant?.Name) ? tenant.Name : "Acme STORE";
        var companyAddress = !string.IsNullOrWhiteSpace(tenant?.Address) ? tenant.Address : "Hyderabad, Telangana";
        var companyPhone = !string.IsNullOrWhiteSpace(tenant?.Phone) ? tenant.Phone : "+91 9876543210";
        var companyEmail = !string.IsNullOrWhiteSpace(tenant?.CompanyEmail) ? tenant.CompanyEmail : "info@acmetech.com";
        var actionToken = !string.IsNullOrWhiteSpace(quotation.PublicActionToken) ? quotation.PublicActionToken : quotation.Id.ToString();
        var approveLink = $"{Billing.Application.Common.AppUrlResolver.GetApiBaseUrl()}/api/v1/quotations/public/decision?token={actionToken}&action=approve&tenantId={quotation.TenantId}";
        var declineLink = $"{Billing.Application.Common.AppUrlResolver.GetApiBaseUrl()}/api/v1/quotations/public/decision?token={actionToken}&action=decline&tenantId={quotation.TenantId}";

        var currencySymbol = CurrencyCatalog.GetSymbol(currency);
        var decFmt = $"N{CurrencyCatalog.GetDecimalPlaces(currency)}";
        var fxNoteHtml = !string.Equals(quotation.BaseCurrencyCode, currency, StringComparison.OrdinalIgnoreCase) && quotation.ExchangeRate > 0m
            ? $@"
          <tr>
            <td style=""padding:4px 0;color:#666666;"">Currency / Exchange Rate:</td>
            <td style=""padding:4px 0;text-align:right;font-weight:600;color:#222222;"">1 {System.Net.WebUtility.HtmlEncode(quotation.BaseCurrencyCode)} = {quotation.ExchangeRate:0.######} {System.Net.WebUtility.HtmlEncode(currency)}</td>
          </tr>"
            : string.Empty;

        var sb = new System.Text.StringBuilder();
        sb.Append(@"<!DOCTYPE html>
<html>
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
</head>
<body style=""margin:0;padding:24px 0;background-color:#F5EBE1;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#222222;"">
  <div style=""max-width:620px;margin:0 auto;background:#ffffff;border:1px solid #D8B9A8;border-radius:10px;overflow:hidden;box-shadow:0 4px 16px rgba(90,37,8,0.08);"">
    
    <!-- Top Header Strip -->
    <div style=""background:linear-gradient(135deg,#5A2508 0%,#8C3E14 60%,#C4693A 100%);padding:24px 28px;color:#ffffff;"">
      <table style=""width:100%;border-collapse:collapse;"">
        <tr>
          <td style=""vertical-align:middle;"">
            <div style=""font-size:22px;font-weight:700;letter-spacing:0.5px;color:#FFFFFF;"">").Append(System.Net.WebUtility.HtmlEncode(companyName)).Append(@"</div>
            <div style=""font-size:12px;color:#F3E7D7;margin-top:3px;letter-spacing:0.3px;"">Wholesale &bull; Retail &bull; Bulk Supply</div>
          </td>
          <td style=""text-align:right;vertical-align:middle;"">
            <span style=""background:rgba(255,255,255,0.18);border:1px solid rgba(255,255,255,0.35);padding:6px 14px;border-radius:20px;font-size:12px;font-weight:700;text-transform:uppercase;letter-spacing:0.5px;color:#FFFFFF;"">QUOTATION</span>
          </td>
        </tr>
      </table>
    </div>

    <!-- Main Content -->
    <div style=""padding:24px 28px;"">
      <p style=""margin:0 0 12px 0;font-size:15px;line-height:1.5;"">Dear <strong>").Append(System.Net.WebUtility.HtmlEncode(customer.Name)).Append(@"</strong>,</p>
      <p style=""margin:0 0 20px 0;font-size:14px;line-height:1.5;color:#444444;"">
        Thank you for choosing us! Please find below the formal quotation details for <strong>").Append(System.Net.WebUtility.HtmlEncode(quotation.QuoteNumber)).Append(@"</strong>.
      </p>

      <!-- Key Quotation Meta Card -->
      <div style=""background:#FBF7F2;border:1px solid #D8B9A8;border-radius:8px;padding:14px 18px;margin-bottom:22px;"">
        <table style=""width:100%;border-collapse:collapse;font-size:13px;"">
          <tr>
            <td style=""padding:4px 0;color:#666666;"">Quotation Number:</td>
            <td style=""padding:4px 0;text-align:right;font-weight:700;color:#5A2508;"">").Append(System.Net.WebUtility.HtmlEncode(quotation.QuoteNumber)).Append(@"</td>
          </tr>
          <tr>
            <td style=""padding:4px 0;color:#666666;"">Quotation Date:</td>
            <td style=""padding:4px 0;text-align:right;font-weight:600;color:#222222;"">").Append(quotation.QuotationDate.ToString("dd-MM-yyyy")).Append(@"</td>
          </tr>
          <tr>
            <td style=""padding:4px 0;color:#666666;"">Valid Until:</td>
            <td style=""padding:4px 0;text-align:right;font-weight:600;color:#C4693A;"">").Append(quotation.ValidUntil.ToString("dd-MM-yyyy")).Append(@"</td>
          </tr>").Append(fxNoteHtml).Append(@"
        </table>
      </div>

      <!-- Line Items Table -->
      <div style=""margin-bottom:20px;"">
        <div style=""font-size:13px;font-weight:700;text-transform:uppercase;color:#5A2508;margin-bottom:8px;letter-spacing:0.5px;"">Line Items</div>
        <table style=""width:100%;border-collapse:collapse;font-size:13px;border:1px solid #D8B9A8;border-radius:6px;overflow:hidden;"">
          <thead>
            <tr style=""background:#F3E7D7;color:#5A2508;"">
              <th style=""padding:8px 10px;text-align:left;border-bottom:1px solid #C4693A;"">Item</th>
              <th style=""padding:8px 10px;text-align:center;border-bottom:1px solid #C4693A;"">Qty</th>
              <th style=""padding:8px 10px;text-align:right;border-bottom:1px solid #C4693A;"">Unit Price</th>
              <th style=""padding:8px 10px;text-align:right;border-bottom:1px solid #C4693A;"">Total</th>
            </tr>
          </thead>
          <tbody>");

        int itemIdx = 0;
        foreach (var item in quotation.Items)
        {
            var rowBg = itemIdx % 2 == 1 ? "#FBF7F2" : "#FFFFFF";
            sb.Append($@"
            <tr style=""background:{rowBg};"">
              <td style=""padding:8px 10px;border-bottom:1px solid #E8DDD5;color:#222222;""><strong>{System.Net.WebUtility.HtmlEncode(item.Description)}</strong></td>
              <td style=""padding:8px 10px;text-align:center;border-bottom:1px solid #E8DDD5;color:#222222;"">{item.Quantity:0.####}</td>
              <td style=""padding:8px 10px;text-align:right;border-bottom:1px solid #E8DDD5;color:#222222;"">{currencySymbol}{item.UnitPrice.ToString(decFmt)}</td>
              <td style=""padding:8px 10px;text-align:right;border-bottom:1px solid #E8DDD5;font-weight:600;color:#222222;"">{currencySymbol}{item.TotalAmount.ToString(decFmt)} {currency}</td>
            </tr>");
            itemIdx++;
        }

        sb.Append(@"
          </tbody>
        </table>
      </div>

      <!-- Financial Totals Box -->
      <div style=""margin-bottom:22px;"">
        <table style=""width:100%;max-width:300px;margin-left:auto;border-collapse:collapse;font-size:13px;"">
          <tr>
            <td style=""padding:4px 8px;color:#666666;"">Subtotal:</td>
            <td style=""padding:4px 8px;text-align:right;font-weight:500;"">").Append(currencySymbol).Append(quotation.Subtotal.ToString(decFmt)).Append(" ").Append(currency).Append(@"</td>
          </tr>");

        if (quotation.DiscountAmount > 0)
        {
            sb.Append(@"
          <tr>
            <td style=""padding:4px 8px;color:#666666;"">Discount:</td>
            <td style=""padding:4px 8px;text-align:right;font-weight:500;color:#C0392B;"">-").Append(currencySymbol).Append(quotation.DiscountAmount.ToString(decFmt)).Append(" ").Append(currency).Append(@"</td>
          </tr>");
        }

        if (quotation.TaxAmount > 0)
        {
            sb.Append(@"
          <tr>
            <td style=""padding:4px 8px;color:#666666;"">Tax:</td>
            <td style=""padding:4px 8px;text-align:right;font-weight:500;"">").Append(currencySymbol).Append(quotation.TaxAmount.ToString(decFmt)).Append(" ").Append(currency).Append(@"</td>
          </tr>");
        }

        if (quotation.ChargesAmount > 0)
        {
            sb.Append(@"
          <tr>
            <td style=""padding:4px 8px;color:#666666;"">Charges:</td>
            <td style=""padding:4px 8px;text-align:right;font-weight:500;"">").Append(currencySymbol).Append(quotation.ChargesAmount.ToString(decFmt)).Append(" ").Append(currency).Append(@"</td>
          </tr>");
        }

        sb.Append(@"
          <tr style=""background:#F3E7D7;font-size:14px;font-weight:700;color:#5A2508;"">
            <td style=""padding:8px 10px;border-top:1.5px solid #C4693A;border-bottom:1.5px solid #C4693A;"">Total:</td>
            <td style=""padding:8px 10px;text-align:right;border-top:1.5px solid #C4693A;border-bottom:1.5px solid #C4693A;"">Total: ").Append(currencySymbol).Append(quotation.TotalAmount.ToString(decFmt)).Append(" ").Append(currency).Append(@"</td>
          </tr>
        </table>
      </div>");

        if (hasPdfAttachment)
        {
            sb.Append(@"
      <!-- PDF Attachment Notification Banner -->
      <div style=""background:#F3E7D7;border-left:4px solid #C4693A;padding:12px 16px;border-radius:4px;font-size:13px;color:#5A2508;margin-bottom:20px;"">
        <strong>PDF Quotation Attached:</strong> The official formal quotation document <strong>").Append(System.Net.WebUtility.HtmlEncode(quotation.QuoteNumber)).Append(@".pdf</strong> with store branding, itemization, and terms is attached to this email.
      </div>");
        }

        if (!string.IsNullOrWhiteSpace(quotation.Notes))
        {
            sb.Append(@"
      <div style=""margin-bottom:14px;font-size:13px;color:#555555;padding:10px 14px;background:#FAFAFA;border-radius:6px;"">
        <strong>Notes:</strong> ").Append(System.Net.WebUtility.HtmlEncode(quotation.Notes)).Append(@"
      </div>");
        }

        if (!string.IsNullOrWhiteSpace(quotation.TermsAndConditions))
        {
            sb.Append(@"
      <div style=""margin-bottom:14px;font-size:12px;color:#666666;padding:10px 14px;background:#FAFAFA;border-radius:6px;"">
        <strong>Terms and conditions:</strong> ").Append(System.Net.WebUtility.HtmlEncode(quotation.TermsAndConditions)).Append(@"
      </div>");
        }

        sb.Append(@"
      <!-- Action Decision Section -->
      <div style=""margin:20px 0;text-align:center;"">
        <p style=""font-size:13px;color:#64748b;margin:0 0 12px;"">Please select your response:</p>
        <div style=""display:inline-block;"">
          <a href=""").Append(approveLink).Append(@""" style=""background-color:#16a34a;color:#ffffff;padding:9px 20px;text-decoration:none;border-radius:6px;font-weight:600;font-size:13px;display:inline-block;margin:3px 6px;"">&#10003; Approve</a>
          <a href=""").Append(declineLink).Append(@""" style=""background-color:#ffffff;color:#dc2626;border:1px solid #fca5a5;padding:8px 18px;text-decoration:none;border-radius:6px;font-weight:600;font-size:13px;display:inline-block;margin:3px 6px;"">&#10006; Decline</a>
        </div>
        <div style=""font-size:11px;color:#94a3b8;margin-top:10px;"">
          * Single-use link. Once clicked, your response is saved.
        </div>
      </div>
      <div style=""margin-top:24px;padding-top:16px;border-top:1px solid #E8DDD5;font-size:13px;color:#555555;line-height:1.5;"">
        Best regards,<br>
        <strong style=""color:#222222;font-size:14px;"">").Append(System.Net.WebUtility.HtmlEncode(companyName)).Append(@"</strong><br>
        ").Append(System.Net.WebUtility.HtmlEncode(companyAddress)).Append(@"<br>
        Phone: ").Append(System.Net.WebUtility.HtmlEncode(companyPhone)).Append(@" | Email: ").Append(System.Net.WebUtility.HtmlEncode(companyEmail)).Append(@"
      </div>
    </div>

    <!-- Bottom Footer Strip -->
    <div style=""background:#F3E7D7;border-top:1px solid #D8B9A8;padding:10px 28px;font-size:11px;color:#666666;text-align:center;"">
      Quality Products &bull; Best Prices &bull; Trusted Always &bull; &copy; 2026 ").Append(System.Net.WebUtility.HtmlEncode(companyName)).Append(@"
    </div>
  </div>
</body>
</html>");

        return sb.ToString();
    }

    public async Task<ApiResponse<bool>> ApproveQuotationAsync(int quotationId, int tenantId, string approverId, string? approverRole = null)
    {
        if (!string.IsNullOrWhiteSpace(approverRole))
        {
            var allowedRoles = new[] { "TenantAdmin", "SuperAdmin", "Admin", "Manager" };
            var roles = approverRole.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!roles.Any(r => allowedRoles.Contains(r, StringComparer.OrdinalIgnoreCase)))
            {
                return ApiResponse<bool>.Fail("Only TenantAdmin, SuperAdmin, Admin, or Manager can approve quotations.", errorCode: "FORBIDDEN");
            }
        }

        var quotation = await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId)
            ?? await _quotationRepository.GetByIdAsync(quotationId, tenantId);
        if (quotation == null) return ApiResponse<bool>.Fail("Not found");

        if (quotation.Status != QuotationStatus.Sent)
            return ApiResponse<bool>.Fail("Only Sent quotes can be approved.");

        quotation.Status = QuotationStatus.Approved;
        await _quotationRepository.UpdateAsync(quotation);
        
        var auditLog = new AuditLog
        {
            TenantId = tenantId,
            CustomerId = quotation.CustomerId,
            EntityName = "Quotation",
            EntityId = quotationId.ToString(),
            Action = "Approved",
            UserName = approverId,
            Changes = "Status changed to Approved",
            Timestamp = DateTime.UtcNow
        };
        await _auditLogRepository.AddAsync(auditLog);

        if (_outboxService != null)
        {
            await _outboxService.PublishEventAsync(tenantId, "quotation.approved", new
            {
                QuotationId = quotation.Id,
                QuoteNumber = quotation.QuoteNumber,
                CustomerId = quotation.CustomerId,
                CustomerName = quotation.Customer?.Name ?? quotation.Customer?.CompanyName,
                TotalAmount = quotation.TotalAmount,
                Currency = !string.IsNullOrWhiteSpace(quotation.CurrencyCode) ? quotation.CurrencyCode.Trim().ToUpperInvariant() : (string.IsNullOrWhiteSpace(quotation.Customer?.Currency) ? "INR" : quotation.Customer.Currency.Trim().ToUpperInvariant()),
                ApprovedBy = approverId,
                ApprovedAtUtc = DateTime.UtcNow
            });
        }

        return ApiResponse<bool>.Ok(true, "Quotation approved.");
    }

    public async Task<ApiResponse<bool>> CancelQuotationAsync(int quotationId, int tenantId, string reason, string userId)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return ApiResponse<bool>.Fail("Cancellation reason is mandatory.");

        var quotation = await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId)
            ?? await _quotationRepository.GetByIdAsync(quotationId, tenantId);
        if (quotation == null) return ApiResponse<bool>.Fail("Not found");

        if (quotation.Status == QuotationStatus.Converted)
            return ApiResponse<bool>.Fail("Converted quotes cannot be cancelled.");

        if (quotation.Status == QuotationStatus.Declined)
            return ApiResponse<bool>.Fail("Declined quotations cannot be cancelled.", errorCode: "ALREADY_DECLINED");

        if (quotation.Status == QuotationStatus.Cancelled)
            return ApiResponse<bool>.Fail("Quotation is already cancelled.", errorCode: "ALREADY_CANCELLED");

        quotation.Status = QuotationStatus.Cancelled;
        quotation.Notes = string.IsNullOrEmpty(quotation.Notes) ? $"Cancelled: {reason}" : $"{quotation.Notes}\nCancelled: {reason}";

        await _quotationRepository.UpdateAsync(quotation);

        var auditLog = new AuditLog
        {
            TenantId = tenantId,
            CustomerId = quotation.CustomerId,
            EntityName = "Quotation",
            EntityId = quotationId.ToString(),
            Action = "Cancelled",
            UserName = userId,
            Changes = $"Status changed to Cancelled. Reason: {reason}",
            Timestamp = DateTime.UtcNow
        };
        await _auditLogRepository.AddAsync(auditLog);

        return ApiResponse<bool>.Ok(true, "Quotation cancelled.");
    }

    public async Task<ApiResponse<int>> ConvertToInvoiceAsync(int quotationId, int tenantId, string userId)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var quotation = await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId);

            if (quotation == null) 
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<int>.Fail("Not found");
            }

            if (quotation.Status == QuotationStatus.Declined ||
                string.Equals(quotation.CustomerDecision, "Declined", StringComparison.OrdinalIgnoreCase))
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<int>.Fail("Declined quotations cannot be converted to invoices.");
            }

            if (quotation.Status != QuotationStatus.Approved)
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<int>.Fail("Only Approved quotes can be converted.");
            }

            if (quotation.ConvertedInvoiceId.HasValue)
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<int>.Fail("Quote is already converted.");
            }

            // Generate Invoice Number
            var invReq = new GenerateNumberRequest { DocumentType = "Invoice", TransactionDate = DateTime.UtcNow };
            var numResp = await _numberGenerationService.GenerateNextNumberAsync(invReq, tenantId);
            if (!numResp.Success) 
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<int>.Fail("Failed to generate invoice number.");
            }

            var invoiceCurrency = !string.IsNullOrWhiteSpace(quotation.CurrencyCode)
                ? quotation.CurrencyCode.Trim().ToUpperInvariant()
                : (!string.IsNullOrWhiteSpace(quotation.Customer?.Currency)
                    ? quotation.Customer.Currency.Trim().ToUpperInvariant()
                    : "INR");

            var baseCurrency = !string.IsNullOrWhiteSpace(quotation.BaseCurrencyCode)
                ? quotation.BaseCurrencyCode.Trim().ToUpperInvariant()
                : "INR";

            var exchangeRate = quotation.ExchangeRate > 0m ? quotation.ExchangeRate : 1m;
            var convertedSubtotal = quotation.ConvertedSubtotal > 0m ? quotation.ConvertedSubtotal : quotation.Subtotal;
            var convertedDiscount = quotation.ConvertedDiscountAmount > 0m ? quotation.ConvertedDiscountAmount : quotation.DiscountAmount;
            var convertedTax = quotation.ConvertedTaxAmount > 0m ? quotation.ConvertedTaxAmount : quotation.TaxAmount;
            var convertedCharges = quotation.ConvertedChargesAmount > 0m ? quotation.ConvertedChargesAmount : quotation.ChargesAmount;
            var convertedTotal = quotation.ConvertedTotalAmount > 0m ? quotation.ConvertedTotalAmount : quotation.TotalAmount;

            var invoice = new Invoice
            {
                TenantId = tenantId,
                InvoiceNumber = numResp.Data!.GeneratedNumber,
                CustomerId = quotation.CustomerId,
                Currency = invoiceCurrency,
                BaseCurrencyCode = baseCurrency,
                ExchangeRate = exchangeRate,
                ExchangeRateProvider = quotation.ExchangeRateProvider,
                ExchangeRateTimestamp = quotation.ExchangeRateTimestamp,
                OriginalSubtotal = quotation.OriginalSubtotal > 0m || string.Equals(baseCurrency, invoiceCurrency, StringComparison.OrdinalIgnoreCase) ? quotation.OriginalSubtotal : quotation.Subtotal,
                ConvertedSubtotal = convertedSubtotal,
                OriginalDiscountAmount = quotation.OriginalDiscountAmount,
                ConvertedDiscountAmount = convertedDiscount,
                OriginalTaxAmount = quotation.OriginalTaxAmount,
                ConvertedTaxAmount = convertedTax,
                OriginalChargesAmount = quotation.OriginalChargesAmount,
                ConvertedChargesAmount = convertedCharges,
                OriginalTotalAmount = quotation.OriginalTotalAmount > 0m || string.Equals(baseCurrency, invoiceCurrency, StringComparison.OrdinalIgnoreCase) ? quotation.OriginalTotalAmount : quotation.TotalAmount,
                ConvertedTotalAmount = convertedTotal,
                InvoiceDate = DateTime.UtcNow,
                DueDate = quotation.ValidUntil > DateTime.UtcNow ? quotation.ValidUntil : DateTime.UtcNow.AddDays(30),
                Reference = quotation.QuoteNumber,
                QuotationId = quotation.Id,
                Subtotal = quotation.Subtotal,
                DiscountAmount = quotation.DiscountAmount,
                TaxAmount = quotation.TaxAmount,
                ChargesAmount = quotation.ChargesAmount,
                RoundingAmount = 0m,
                TotalAmount = quotation.TotalAmount,
                PaidAmount = 0m,
                BalanceAmount = quotation.TotalAmount,
                Notes = quotation.Notes,
                TermsAndConditions = quotation.TermsAndConditions,
                Status = "Draft",
                Items = quotation.Items.Select((i, index) => new InvoiceItem
                {
                    ProductId = i.ProductId,
                    Description = i.Description,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    DiscountType = i.DiscountType,
                    DiscountRate = i.DiscountRate,
                    DiscountAmount = i.DiscountAmount,
                    TaxType = i.TaxType,
                    TaxRate = i.TaxRate,
                    TaxAmount = i.TaxAmount,
                    TotalAmount = i.TotalAmount,
                    OriginalUnitPrice = i.OriginalUnitPrice > 0m || string.Equals(baseCurrency, invoiceCurrency, StringComparison.OrdinalIgnoreCase) ? i.OriginalUnitPrice : i.UnitPrice,
                    OriginalDiscountAmount = i.OriginalDiscountAmount,
                    OriginalTaxAmount = i.OriginalTaxAmount,
                    OriginalTotalAmount = i.OriginalTotalAmount > 0m || string.Equals(baseCurrency, invoiceCurrency, StringComparison.OrdinalIgnoreCase) ? i.OriginalTotalAmount : i.TotalAmount,
                    HSNSAC = i.HSNSAC,
                    BillingCycle = i.BillingCycle,
                    ServicePlanId = i.ServicePlanId,
                    CustomDurationDays = i.CustomDurationDays,
                    SortOrder = index + 1
                }).ToList()
            };

            var savedInvoice = await _invoiceRepository.AddAsync(invoice);

            quotation.Status = QuotationStatus.Converted;
            quotation.ConvertedInvoiceId = savedInvoice.Id;

            await _quotationRepository.UpdateAsync(quotation);

            var auditLog = new AuditLog
            {
                TenantId = tenantId,
                CustomerId = quotation.CustomerId,
                EntityName = "Quotation",
                EntityId = quotationId.ToString(),
                Action = "Converted",
                UserName = userId,
                Changes = $"Converted to Invoice {savedInvoice.Id}",
                Timestamp = DateTime.UtcNow
            };
            await _auditLogRepository.AddAsync(auditLog);

            if (_outboxService != null)
            {
                try
                {
                    await _outboxService.PublishEventAsync(tenantId, "quotation.converted", new
                    {
                        QuotationId = quotation.Id,
                        QuoteNumber = quotation.QuoteNumber,
                        InvoiceId = savedInvoice.Id,
                        InvoiceNumber = savedInvoice.InvoiceNumber,
                        CustomerId = quotation.CustomerId,
                        CustomerName = quotation.Customer?.Name ?? quotation.Customer?.CompanyName,
                        TotalAmount = quotation.TotalAmount,
                        Currency = savedInvoice.GetCurrency(),
                        ConvertedAtUtc = DateTime.UtcNow
                    });
                }
                catch
                {
                }
            }

            await _unitOfWork.CommitTransactionAsync();

            if (_subscriptionService != null && _productRepository != null)
            {
                try
                {
                    foreach (var item in quotation.Items)
                    {
                        if (!item.ProductId.HasValue || item.ProductId.Value <= 0) continue;
                        var prod = await _productRepository.GetByIdAsync(item.ProductId.Value, tenantId);
                        if (prod == null || !prod.IsSubscriptionEnabled) continue;

                        await _subscriptionService.CreateSubscriptionAsync(
                            tenantId,
                            new Billing.Contracts.Subscriptions.CreateSubscriptionRequest
                            {
                                CustomerId = quotation.CustomerId,
                                ProductId = prod.Id,
                                BillingCycle = string.IsNullOrWhiteSpace(item.BillingCycle) ? "Monthly" : item.BillingCycle,
                                DurationDays = item.CustomDurationDays,
                                InvoiceId = savedInvoice.Id,
                                CreateInvoice = false,
                                SendInvoice = false,
                                AutoActivateOnPayment = false,
                                Notes = $"Auto-created from Quotation {quotation.QuoteNumber} -> Invoice {savedInvoice.InvoiceNumber}."
                            },
                            userId,
                            Array.Empty<string>(),
                            Array.Empty<string>());
                    }
                }
                catch
                {
                    // Non-blocking: invoice conversion already committed
                }
            }

            return ApiResponse<int>.Ok(savedInvoice.Id, "Converted successfully.");
        }
        catch (Exception ex)
        {
            await _unitOfWork.RollbackTransactionAsync();
            return ApiResponse<int>.Fail("Conversion failed: " + ex.Message);
        }
    }

    public async Task<ApiResponse<QuotationPublicDecisionResult>> GetCustomerDecisionPreviewAsync(string token, string action, int tenantId)
    {
        var (error, quotation, isApproved, companyName, currency, alreadyRecorded) =
            await PrepareCustomerDecisionAsync(token, action, tenantId, readOnly: true);

        if (error != null) return error;
        if (alreadyRecorded != null) return alreadyRecorded;

        return ApiResponse<QuotationPublicDecisionResult>.Ok(BuildPublicDecisionDto(
            quotation!,
            companyName,
            currency,
            isApproved ? "Approve" : "Decline",
            isAlreadyRecorded: false,
            existingDecision: null,
            respondedAtUtc: null,
            message: isApproved
                ? $"Please confirm that you want to approve quotation {quotation!.QuoteNumber}."
                : $"Please confirm that you want to decline quotation {quotation!.QuoteNumber}."), "Confirmation required.");
    }

    public async Task<ApiResponse<QuotationPublicDecisionResult>> ProcessCustomerDecisionAsync(string token, string action, int tenantId)
    {
        var (error, quotationObj, isApproved, companyName, currency, alreadyRecorded) =
            await PrepareCustomerDecisionAsync(token, action, tenantId, readOnly: false);

        if (error != null) return error;
        if (alreadyRecorded != null) return alreadyRecorded;

        var quotation = quotationObj!;

        // 3. Apply Decision
        var now = DateTime.UtcNow;
        var decisionText = isApproved ? "Approved" : "Declined";
        quotation.CustomerDecision = decisionText;
        quotation.CustomerRespondedAtUtc = now;

        if (isApproved)
        {
            quotation.Status = QuotationStatus.Approved;
        }
        else
        {
            quotation.Status = QuotationStatus.Declined;
            quotation.Notes = string.IsNullOrWhiteSpace(quotation.Notes)
                ? $"Declined by customer via email link on {now:yyyy-MM-dd HH:mm:ss} UTC."
                : $"{quotation.Notes}\nDeclined by customer via email link on {now:yyyy-MM-dd HH:mm:ss} UTC.";
        }

        quotation.Communications.Add(new QuotationCommunication
        {
            QuotationId = quotation.Id,
            CommunicationType = "EmailAction",
            Recipient = quotation.Customer?.Email ?? "Customer",
            Subject = $"Quotation {decisionText} by Customer",
            Message = $"Customer recorded {decisionText} via secure email button at {now:yyyy-MM-dd HH:mm:ss} UTC.",
            Status = "Recorded",
            SentAt = now,
            SentBy = "Customer (via Email)"
        });

        await _quotationRepository.UpdateAsync(quotation);

        if (!isApproved && quotation.PurchaseRequestId.HasValue && _purchaseRequestRepository != null)
        {
            var pr = await _purchaseRequestRepository.GetByQuotationIdAsync(quotation.Id, tenantId)
                     ?? await _purchaseRequestRepository.GetByIdForUpdateAsync(quotation.PurchaseRequestId.Value, tenantId);
            if (pr != null)
            {
                pr.Status = PurchaseRequestStatus.Rejected;
                pr.TenantResponseReason = $"Customer declined quotation {quotation.QuoteNumber} via email.";
                pr.UpdatedAtUtc = now;
                await _purchaseRequestRepository.UpdateAsync(pr);
            }
        }

        // 4. Record Audit Log
        var auditLog = new AuditLog
        {
            TenantId = tenantId,
            CustomerId = quotation.CustomerId,
            EntityName = "Quotation",
            EntityId = quotation.Id.ToString(),
            Action = decisionText,
            UserName = "Customer (via Email)",
            Changes = $"Status changed to {quotation.Status}. Decision recorded by customer via email link.",
            Timestamp = now
        };
        await _auditLogRepository.AddAsync(auditLog);

        // 5. Publish Outbox Event
        if (_outboxService != null)
        {
            try
            {
                await _outboxService.PublishEventAsync(tenantId, isApproved ? "quotation.approved" : "quotation.declined", new
                {
                    QuotationId = quotation.Id,
                    QuoteNumber = quotation.QuoteNumber,
                    CustomerId = quotation.CustomerId,
                    CustomerName = quotation.Customer?.Name ?? quotation.Customer?.CompanyName,
                    TotalAmount = quotation.TotalAmount,
                    Currency = currency,
                    Decision = decisionText,
                    RespondedAtUtc = now
                });
            }
            catch {}
        }

        // 6. Push In-App Bell Notification to Admin / Billing Team
        if (_inAppNotificationService != null)
        {
            try
            {
                var notifTitle = isApproved
                    ? $"Quotation {quotation.QuoteNumber} Approved"
                    : $"Quotation {quotation.QuoteNumber} Declined";

                var notifMsg = isApproved
                    ? $"Customer {quotation.Customer?.Name} has approved quotation {quotation.QuoteNumber} ({currency} {quotation.TotalAmount:N2}) via email."
                    : $"Customer {quotation.Customer?.Name} has declined quotation {quotation.QuoteNumber} via email.";

                await _inAppNotificationService.PublishTenantNotificationAsync(new Billing.Contracts.Notification.PublishTenantNotificationCommand
                {
                    TenantId = tenantId,
                    EventType = isApproved ? "QuotationApproved" : "QuotationDeclined",
                    EventDeduplicationId = $"quotation-{quotation.Id}-{decisionText.ToLowerInvariant()}",
                    Title = notifTitle,
                    Message = notifMsg,
                    ActionModule = "quotations",
                    ActionEntityId = quotation.Id.ToString()
                });
            }
            catch {}
        }

        return ApiResponse<QuotationPublicDecisionResult>.Ok(BuildPublicDecisionDto(
            quotation,
            companyName,
            currency,
            decisionText,
            isAlreadyRecorded: false,
            existingDecision: null,
            respondedAtUtc: now,
            message: isApproved
                ? "Your quotation has been successfully approved! Our billing team has been notified and will proceed with your tax invoice."
                : "Your decision to decline this quotation has been recorded. Our team has been notified."), $"Quotation successfully {decisionText.ToLowerInvariant()}.");
    }

    public async Task<ApiResponse<QuotationPublicDecisionResult>> CustomerDecisionAsync(
        int quotationId,
        int tenantId,
        int customerId,
        string action,
        string? reason,
        string? actorName = null)
    {
        if (tenantId <= 0 || customerId <= 0)
            return ApiResponse<QuotationPublicDecisionResult>.Fail("Unauthorized quotation decision request.");

        var normalizedAction = (action ?? string.Empty).Trim().ToLowerInvariant();
        var isApproved = normalizedAction is "approve" or "approved";
        var isDecline = normalizedAction is "decline" or "declined" or "reject" or "rejected";
        if (!isApproved && !isDecline)
            return ApiResponse<QuotationPublicDecisionResult>.Fail("Invalid decision action. Use Approve or Decline.");

        if (isDecline && string.IsNullOrWhiteSpace(reason))
            return ApiResponse<QuotationPublicDecisionResult>.Fail("A reason is required when declining a quotation.", errorCode: "REASON_REQUIRED");

        var quotation = await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId);
        if (quotation == null || quotation.CustomerId != customerId)
            return ApiResponse<QuotationPublicDecisionResult>.Fail("Quotation not found.");

        if (quotation.Status == QuotationStatus.Draft)
            return ApiResponse<QuotationPublicDecisionResult>.Fail("Draft quotations cannot be approved or declined.");

        if (quotation.CustomerRespondedAtUtc.HasValue || quotation.Status != QuotationStatus.Sent)
            return ApiResponse<QuotationPublicDecisionResult>.Fail($"This quotation has already been processed with status '{quotation.Status}'.");

        if (isApproved && quotation.ValidUntil.Date < DateTime.UtcNow.Date)
            return ApiResponse<QuotationPublicDecisionResult>.Fail("This quotation has expired and can no longer be approved.", errorCode: "QUOTATION_EXPIRED");

        var now = DateTime.UtcNow;
        var decisionText = isApproved ? "Approved" : "Declined";
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        var customerDisplayName = !string.IsNullOrWhiteSpace(actorName) ? actorName.Trim() : (quotation.Customer?.Name ?? "Customer");

        quotation.CustomerDecision = decisionText;
        quotation.CustomerRespondedAtUtc = now;
        quotation.CustomerDecisionReason = trimmedReason;
        quotation.Status = isApproved ? QuotationStatus.Approved : QuotationStatus.Declined;
        quotation.UpdatedAtUtc = now;

        if (!isApproved && trimmedReason != null)
        {
            quotation.Notes = string.IsNullOrWhiteSpace(quotation.Notes)
                ? $"Customer decline reason: {trimmedReason}"
                : $"{quotation.Notes}\nCustomer decline reason: {trimmedReason}";
        }

        quotation.Communications.Add(new QuotationCommunication
        {
            QuotationId = quotation.Id,
            CommunicationType = "CustomerPortalDecision",
            Recipient = quotation.Customer?.Email ?? customerDisplayName,
            Subject = $"Quotation {decisionText} by Customer",
            Message = isApproved
                ? $"Customer approved quotation {quotation.QuoteNumber} in the Customer Portal."
                : $"Customer declined quotation {quotation.QuoteNumber} in the Customer Portal. Reason: {trimmedReason}",
            Status = "Recorded",
            SentAt = now,
            SentBy = customerDisplayName
        });

        await _quotationRepository.UpdateAsync(quotation);

        if (!isApproved && quotation.PurchaseRequestId.HasValue && _purchaseRequestRepository != null)
        {
            var pr = await _purchaseRequestRepository.GetByQuotationIdAsync(quotation.Id, tenantId)
                     ?? await _purchaseRequestRepository.GetByIdForUpdateAsync(quotation.PurchaseRequestId.Value, tenantId);
            if (pr != null)
            {
                pr.Status = PurchaseRequestStatus.Rejected;
                pr.TenantResponseReason = $"Customer declined quotation {quotation.QuoteNumber}: {trimmedReason}";
                pr.UpdatedAtUtc = now;
                await _purchaseRequestRepository.UpdateAsync(pr);
            }
        }

        await _auditLogRepository.AddAsync(new AuditLog
        {
            TenantId = tenantId,
            CustomerId = quotation.CustomerId,
            EntityName = "Quotation",
            EntityId = quotation.Id.ToString(),
            Action = decisionText,
            UserName = customerDisplayName,
            Changes = isApproved
                ? $"Quotation {quotation.QuoteNumber} approved by customer."
                : $"Quotation {quotation.QuoteNumber} declined by customer. Reason: {trimmedReason}",
            Timestamp = now
        });

        var tenant = quotation.Tenant ?? (_tenantRepository != null ? await _tenantRepository.GetByIdAsync(tenantId) : null);
        var companyName = tenant?.Name ?? "Billing Team";
        var currency = !string.IsNullOrWhiteSpace(quotation.CurrencyCode)
            ? quotation.CurrencyCode.Trim().ToUpperInvariant()
            : (string.IsNullOrWhiteSpace(quotation.Customer?.Currency) ? "INR" : quotation.Customer.Currency.Trim().ToUpperInvariant());

        if (_outboxService != null)
        {
            try
            {
                await _outboxService.PublishEventAsync(tenantId, isApproved ? "quotation.approved" : "quotation.declined", new
                {
                    QuotationId = quotation.Id,
                    QuoteNumber = quotation.QuoteNumber,
                    CustomerId = quotation.CustomerId,
                    CustomerName = quotation.Customer?.Name ?? quotation.Customer?.CompanyName,
                    TotalAmount = quotation.TotalAmount,
                    Currency = currency,
                    Decision = decisionText,
                    Reason = trimmedReason,
                    RespondedAtUtc = now
                });
            }
            catch { }
        }

        if (_inAppNotificationService != null)
        {
            try
            {
                await _inAppNotificationService.PublishTenantNotificationAsync(new Billing.Contracts.Notification.PublishTenantNotificationCommand
                {
                    TenantId = tenantId,
                    EventType = isApproved ? "QuotationApproved" : "QuotationDeclined",
                    EventDeduplicationId = $"quotation-{quotation.Id}-{decisionText.ToLowerInvariant()}-portal",
                    Title = isApproved ? $"Quotation {quotation.QuoteNumber} Approved" : $"Quotation {quotation.QuoteNumber} Declined",
                    Message = isApproved
                        ? $"Customer {quotation.Customer?.Name} approved quotation {quotation.QuoteNumber} ({currency} {quotation.TotalAmount:N2})."
                        : $"Customer {quotation.Customer?.Name} declined quotation {quotation.QuoteNumber}. Reason: {trimmedReason}",
                    ActionModule = "quotations",
                    ActionEntityId = quotation.Id.ToString()
                });
            }
            catch { }
        }

        return ApiResponse<QuotationPublicDecisionResult>.Ok(BuildPublicDecisionDto(
            quotation,
            companyName,
            currency,
            decisionText,
            isAlreadyRecorded: false,
            existingDecision: null,
            respondedAtUtc: now,
            message: isApproved
                ? "Quotation approved successfully. Our billing team can now prepare your invoice."
                : "Quotation declined. Your reason has been recorded."), $"Quotation {decisionText.ToLowerInvariant()} successfully.");
    }

    private async Task<(
        ApiResponse<QuotationPublicDecisionResult>? Error,
        Quotation? Quotation,
        bool IsApproved,
        string CompanyName,
        string Currency,
        ApiResponse<QuotationPublicDecisionResult>? AlreadyRecorded)> PrepareCustomerDecisionAsync(
        string token,
        string action,
        int tenantId,
        bool readOnly)
    {
        if (string.IsNullOrWhiteSpace(token))
            return (ApiResponse<QuotationPublicDecisionResult>.Fail("Action token is required.", errorCode: "INVALID_TOKEN"), null, false, "Billing Team", "INR", null);

        var normalizedAction = action?.Trim().ToLowerInvariant();
        var isApproved = normalizedAction == "approve";
        var isDecline = normalizedAction == "decline";

        if (!isApproved && !isDecline)
            return (ApiResponse<QuotationPublicDecisionResult>.Fail("Invalid action requested. Supported actions are approve or decline.", errorCode: "INVALID_ACTION"), null, false, "Billing Team", "INR", null);

        // 1. Look up quotation by PublicActionToken or numeric ID
        var quotation = await _quotationRepository.GetByPublicActionTokenAsync(token.Trim(), tenantId);
        if (quotation == null && int.TryParse(token.Trim(), out var quotationId))
        {
            quotation = readOnly
                ? await _quotationRepository.GetByIdAsync(quotationId, tenantId) ?? await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId)
                : await _quotationRepository.GetByIdForUpdateAsync(quotationId, tenantId) ?? await _quotationRepository.GetByIdAsync(quotationId, tenantId);
        }

        if (quotation == null)
            return (ApiResponse<QuotationPublicDecisionResult>.Fail("Quotation not found or the action link is invalid.", errorCode: "NOT_FOUND"), null, isApproved, "Billing Team", "INR", null);

        var tenant = quotation.Tenant ?? (_tenantRepository != null ? await _tenantRepository.GetByIdAsync(tenantId) : null);
        var companyName = tenant?.Name ?? "Billing Team";
        var currency = !string.IsNullOrWhiteSpace(quotation.CurrencyCode)
            ? quotation.CurrencyCode.Trim().ToUpperInvariant()
            : (string.IsNullOrWhiteSpace(quotation.Customer?.Currency) ? "INR" : quotation.Customer.Currency.Trim().ToUpperInvariant());

        // 2. Strict Single-Use / Invalidation Enforcement
        // If CustomerRespondedAtUtc is set or Status is no longer Sent, the links are locked!
        if (quotation.CustomerRespondedAtUtc.HasValue || quotation.Status != QuotationStatus.Sent)
        {
            var existingDecision = !string.IsNullOrWhiteSpace(quotation.CustomerDecision)
                ? quotation.CustomerDecision
                : (quotation.Status == QuotationStatus.Approved ? "Approved" : (quotation.Status == QuotationStatus.Declined || quotation.Status == QuotationStatus.Cancelled ? "Declined" : quotation.Status.ToString()));

            var respondedAt = quotation.CustomerRespondedAtUtc ?? quotation.UpdatedAtUtc ?? DateTime.UtcNow;

            var alreadyRecorded = ApiResponse<QuotationPublicDecisionResult>.Ok(BuildPublicDecisionDto(
                quotation,
                companyName,
                currency,
                existingDecision,
                isAlreadyRecorded: true,
                existingDecision: existingDecision,
                respondedAtUtc: respondedAt,
                message: $"Your decision ({existingDecision}) was already recorded on {respondedAt:dd MMM yyyy, hh:mm tt} UTC. These action buttons are single-use and permanently locked."), "Decision was already recorded.");

            return (null, quotation, isApproved, companyName, currency, alreadyRecorded);
        }

        return (null, quotation, isApproved, companyName, currency, null);
    }

    private static QuotationPublicDecisionResult BuildPublicDecisionDto(
        Quotation quotation,
        string companyName,
        string currency,
        string decision,
        bool isAlreadyRecorded,
        string? existingDecision,
        DateTime? respondedAtUtc,
        string message)
    {
        var baseCurrency = !string.IsNullOrWhiteSpace(quotation.BaseCurrencyCode) ? quotation.BaseCurrencyCode.Trim().ToUpperInvariant() : "INR";
        var rate = quotation.ExchangeRate > 0m ? quotation.ExchangeRate : 1m;
        return new QuotationPublicDecisionResult
        {
            IsAlreadyRecorded = isAlreadyRecorded,
            ExistingDecision = existingDecision,
            RespondedAtUtc = respondedAtUtc,
            Decision = decision,
            QuoteNumber = quotation.QuoteNumber,
            QuotationDate = quotation.QuotationDate,
            ValidUntil = quotation.ValidUntil,
            BaseCurrencyCode = baseCurrency,
            Currency = currency,
            CurrencySymbol = CurrencyCatalog.GetSymbol(currency),
            ExchangeRate = rate,
            Subtotal = quotation.Subtotal,
            DiscountAmount = quotation.DiscountAmount,
            TaxAmount = quotation.TaxAmount,
            ChargesAmount = quotation.ChargesAmount,
            TotalAmount = quotation.TotalAmount,
            CustomerName = quotation.Customer?.Name ?? "Valued Customer",
            CompanyName = companyName,
            Message = message,
            Items = quotation.Items?.Select(i => new QuotationItemDto
            {
                Id = i.Id,
                ProductId = i.ProductId,
                ProductName = i.Product?.Name,
                ProductType = i.Product?.Type,
                Description = i.Description,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                DiscountType = i.DiscountType,
                DiscountRate = i.DiscountRate,
                DiscountAmount = i.DiscountAmount,
                TaxType = i.TaxType,
                TaxRate = i.TaxRate,
                TaxAmount = i.TaxAmount,
                TotalAmount = i.TotalAmount,
                HSNSAC = i.HSNSAC,
                BillingCycle = i.BillingCycle,
                ServicePlanId = i.ServicePlanId,
                CustomDurationDays = i.CustomDurationDays
            }).ToList() ?? new List<QuotationItemDto>()
        };
    }
}