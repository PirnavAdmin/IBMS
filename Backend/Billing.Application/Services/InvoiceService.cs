using System.Text.RegularExpressions;
using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Currency;
using Billing.Contracts.Financial;
using Billing.Contracts.Numbering;
using Billing.Domain.Entities;

namespace Billing.Application.Services;

public class InvoiceService : IInvoiceService
{
    private readonly IInvoiceRepository _invoiceRepository;
    private readonly INumberGenerationService _numberGenerationService;
    private readonly IFinancialCalculationEngine _calculationEngine;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IEmailService _emailService;
    private readonly IInvoiceCommunicationRepository _communicationRepository;
    private readonly IInvoiceTemplateService _templateService;
    private readonly IOutboxService? _outboxService;
    private readonly INotificationLogRepository? _notificationLogRepository;
    private readonly INotificationService? _notificationService;
    private readonly IQuotationRepository? _quotationRepository;
    private readonly ICurrencyService? _currencyService;
    private readonly ICustomerRepository? _customerRepository;
    private readonly ISubscriptionRepository? _subscriptionRepository;
    private readonly ISubscriptionTriggerService? _subscriptionTriggerService;

    public InvoiceService(
        IInvoiceRepository invoiceRepository,
        INumberGenerationService numberGenerationService,
        IFinancialCalculationEngine calculationEngine,
        IUnitOfWork unitOfWork,
        IAuditLogRepository auditLogRepository,
        IEmailService emailService,
        IInvoiceCommunicationRepository communicationRepository,
        IInvoiceTemplateService templateService,
        IOutboxService? outboxService = null,
        INotificationLogRepository? notificationLogRepository = null,
        INotificationService? notificationService = null,
        IQuotationRepository? quotationRepository = null,
        ICurrencyService? currencyService = null,
        ICustomerRepository? customerRepository = null,
        ISubscriptionRepository? subscriptionRepository = null,
        ISubscriptionTriggerService? subscriptionTriggerService = null)
    {
        _invoiceRepository = invoiceRepository;
        _numberGenerationService = numberGenerationService;
        _calculationEngine = calculationEngine;
        _unitOfWork = unitOfWork;
        _auditLogRepository = auditLogRepository;
        _emailService = emailService;
        _communicationRepository = communicationRepository;
        _templateService = templateService;
        _outboxService = outboxService;
        _notificationLogRepository = notificationLogRepository;
        _notificationService = notificationService;
        _quotationRepository = quotationRepository;
        _currencyService = currencyService;
        _customerRepository = customerRepository;
        _subscriptionRepository = subscriptionRepository;
        _subscriptionTriggerService = subscriptionTriggerService;
    }

    public async Task<ApiResponse<DocumentCurrencyDetailsDto>> GetCurrencyDetailsAsync(int id, int tenantId)
    {
        if (tenantId <= 0)
            return ApiResponse<DocumentCurrencyDetailsDto>.Fail("Invalid tenant identifier.");

        var invoice = await _invoiceRepository.GetByIdAsync(id, tenantId);
        if (invoice == null)
            return ApiResponse<DocumentCurrencyDetailsDto>.Fail("Invoice not found.");

        var currency = invoice.GetCurrency();
        var baseCurrency = string.IsNullOrWhiteSpace(invoice.BaseCurrencyCode) ? "INR" : invoice.BaseCurrencyCode.Trim().ToUpperInvariant();
        var rate = invoice.ExchangeRate > 0m ? invoice.ExchangeRate : 1m;

        return ApiResponse<DocumentCurrencyDetailsDto>.Ok(new DocumentCurrencyDetailsDto
        {
            DocumentId = invoice.Id,
            DocumentType = "Invoice",
            DocumentNumber = invoice.InvoiceNumber,
            BaseCurrencyCode = baseCurrency,
            CurrencyCode = currency,
            CurrencySymbol = CurrencyCatalog.GetSymbol(currency),
            DecimalPlaces = CurrencyCatalog.GetDecimalPlaces(currency),
            ExchangeRate = rate,
            OriginalSubtotal = invoice.OriginalSubtotal > 0m || string.Equals(baseCurrency, currency, StringComparison.OrdinalIgnoreCase) ? invoice.OriginalSubtotal : invoice.Subtotal,
            ConvertedSubtotal = invoice.ConvertedSubtotal > 0m ? invoice.ConvertedSubtotal : invoice.Subtotal,
            OriginalDiscountAmount = invoice.OriginalDiscountAmount,
            ConvertedDiscountAmount = invoice.ConvertedDiscountAmount > 0m ? invoice.ConvertedDiscountAmount : invoice.DiscountAmount,
            OriginalTaxAmount = invoice.OriginalTaxAmount,
            ConvertedTaxAmount = invoice.ConvertedTaxAmount > 0m ? invoice.ConvertedTaxAmount : invoice.TaxAmount,
            OriginalChargesAmount = invoice.OriginalChargesAmount,
            ConvertedChargesAmount = invoice.ConvertedChargesAmount > 0m ? invoice.ConvertedChargesAmount : invoice.ChargesAmount,
            OriginalGrandTotal = invoice.OriginalTotalAmount > 0m || string.Equals(baseCurrency, currency, StringComparison.OrdinalIgnoreCase) ? invoice.OriginalTotalAmount : invoice.TotalAmount,
            ConvertedGrandTotal = invoice.ConvertedTotalAmount > 0m ? invoice.ConvertedTotalAmount : invoice.TotalAmount,
            ExchangeRateProvider = invoice.ExchangeRateProvider,
            ExchangeRateTimestamp = invoice.ExchangeRateTimestamp,
            IsRateFrozen = !string.Equals(invoice.Status, "Draft", StringComparison.OrdinalIgnoreCase) || invoice.QuotationId.HasValue
        });
    }

    private async Task RecalculateInvoiceTotalsAsync(Invoice invoice, int tenantId)
    {
        // Avoid double-applying line-level discounts if invoice.DiscountAmount already includes them from previous calculation
        decimal existingLineDiscounts = invoice.Items.Sum(i => i.DiscountAmount);
        decimal invoiceDiscountVal = invoice.DiscountAmount;
        if (existingLineDiscounts > 0 && invoiceDiscountVal >= existingLineDiscounts)
        {
            invoiceDiscountVal -= existingLineDiscounts;
        }

        var request = new FinancialCalculationRequest
        {
            Items = invoice.Items.Select(i => new FinancialLineItemRequest
            {
                Name = i.Description,
                ProductCode = i.Product?.ProductCode,
                UnitPrice = i.UnitPrice,
                Quantity = i.Quantity,
                LineDiscountType = !string.IsNullOrWhiteSpace(i.DiscountType) ? i.DiscountType : "Percentage",
                LineDiscountValue = i.DiscountRate ?? (string.Equals(i.DiscountType, "Fixed", StringComparison.OrdinalIgnoreCase) && i.DiscountAmount > 0m ? i.DiscountAmount : null),
                TaxRatePercent = i.TaxRate,
                IsTaxInclusive = string.Equals(i.TaxType, "Inclusive", StringComparison.OrdinalIgnoreCase)
            }).ToList(),
            InvoiceDiscount = invoiceDiscountVal > 0 ? new FinancialInvoiceDiscountRequest { DiscountType = "Fixed", Value = invoiceDiscountVal } : null,
            Charges = invoice.ChargesAmount > 0 ? new List<FinancialChargeRequest> { new FinancialChargeRequest { Name = "Other Charges", Amount = invoice.ChargesAmount, CalculationType = "Fixed" } } : null,
            TransactionDate = invoice.InvoiceDate,
            Currency = invoice.GetCurrency()
        };

        var calcResponse = await _calculationEngine.CalculateAsync(request, tenantId);
        if (calcResponse.Success && calcResponse.Data != null)
        {
            var calc = calcResponse.Data;
            var currencyCode = invoice.GetCurrency();
            var baseCurrency = string.IsNullOrWhiteSpace(invoice.BaseCurrencyCode) ? "INR" : invoice.BaseCurrencyCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(invoice.BaseCurrencyCode))
            {
                invoice.BaseCurrencyCode = _currencyService != null
                    ? await _currencyService.ResolveBaseCurrencyAsync(tenantId)
                    : "INR";
                baseCurrency = invoice.BaseCurrencyCode;
            }

            invoice.Subtotal = CurrencyCatalog.Round(calc.GrossSubtotal, currencyCode);
            invoice.DiscountAmount = CurrencyCatalog.Round(calc.TotalLineDiscounts + calc.InvoiceDiscountAmount, currencyCode);
            invoice.TaxAmount = CurrencyCatalog.Round(calc.TotalTaxes, currencyCode);
            invoice.ChargesAmount = CurrencyCatalog.Round(calc.ChargesTotal + calc.TaxOnChargesTotal, currencyCode);

            var exactTotal = CurrencyCatalog.Round(calc.GrandTotal, currencyCode);
            invoice.RoundingAmount = 0m;
            invoice.TotalAmount = exactTotal;

            invoice.ConvertedSubtotal = invoice.Subtotal;
            invoice.ConvertedDiscountAmount = invoice.DiscountAmount;
            invoice.ConvertedTaxAmount = invoice.TaxAmount;
            invoice.ConvertedChargesAmount = invoice.ChargesAmount;
            invoice.ConvertedTotalAmount = invoice.TotalAmount;

            if (invoice.ExchangeRate <= 0m) invoice.ExchangeRate = 1m;
            if (string.Equals(baseCurrency, currencyCode, StringComparison.OrdinalIgnoreCase))
            {
                invoice.ExchangeRate = 1m;
                invoice.ExchangeRateProvider ??= "Identity";
                invoice.ExchangeRateTimestamp ??= DateTime.UtcNow;
                invoice.OriginalSubtotal = invoice.Subtotal;
                invoice.OriginalDiscountAmount = invoice.DiscountAmount;
                invoice.OriginalTaxAmount = invoice.TaxAmount;
                invoice.OriginalChargesAmount = invoice.ChargesAmount;
                invoice.OriginalTotalAmount = invoice.TotalAmount;
            }
            else if (invoice.OriginalTotalAmount == 0m && invoice.ExchangeRate > 0m)
            {
                invoice.OriginalSubtotal = CurrencyCatalog.Round(invoice.Subtotal / invoice.ExchangeRate, baseCurrency);
                invoice.OriginalDiscountAmount = CurrencyCatalog.Round(invoice.DiscountAmount / invoice.ExchangeRate, baseCurrency);
                invoice.OriginalTaxAmount = CurrencyCatalog.Round(invoice.TaxAmount / invoice.ExchangeRate, baseCurrency);
                invoice.OriginalChargesAmount = CurrencyCatalog.Round(invoice.ChargesAmount / invoice.ExchangeRate, baseCurrency);
                invoice.OriginalTotalAmount = CurrencyCatalog.Round(invoice.TotalAmount / invoice.ExchangeRate, baseCurrency);
            }

            if (invoice.Status == "Draft")
            {
                invoice.BalanceAmount = invoice.TotalAmount;
            }

            for (int i = 0; i < invoice.Items.Count; i++)
            {
                var item = invoice.Items.ElementAt(i);
                if (i < calc.Items.Count)
                {
                    var calcItem = calc.Items[i];
                    item.DiscountAmount = CurrencyCatalog.Round(calcItem.DiscountAmount, currencyCode);
                    item.TaxAmount = CurrencyCatalog.Round(calcItem.TaxAmount, currencyCode);
                    item.TotalAmount = CurrencyCatalog.Round(calcItem.LineTotal, currencyCode);
                    if (string.Equals(baseCurrency, currencyCode, StringComparison.OrdinalIgnoreCase))
                    {
                        item.OriginalUnitPrice = item.UnitPrice;
                        item.OriginalDiscountAmount = item.DiscountAmount;
                        item.OriginalTaxAmount = item.TaxAmount;
                        item.OriginalTotalAmount = item.TotalAmount;
                    }
                    else if (item.OriginalTotalAmount == 0m && invoice.ExchangeRate > 0m)
                    {
                        item.OriginalUnitPrice = CurrencyCatalog.Round(item.UnitPrice / invoice.ExchangeRate, baseCurrency);
                        item.OriginalDiscountAmount = CurrencyCatalog.Round(item.DiscountAmount / invoice.ExchangeRate, baseCurrency);
                        item.OriginalTaxAmount = CurrencyCatalog.Round(item.TaxAmount / invoice.ExchangeRate, baseCurrency);
                        item.OriginalTotalAmount = CurrencyCatalog.Round(item.TotalAmount / invoice.ExchangeRate, baseCurrency);
                    }
                }
            }
        }
    }

    public async Task<ApiResponse<Invoice>> CreateDraftAsync(Invoice invoice, int tenantId, string? userName = null)
    {
        invoice.TenantId = tenantId;
        invoice.Status = "Draft";
        invoice.CreatedAtUtc = DateTime.UtcNow;
        invoice.RowVersion = DateTime.UtcNow;
        
        if (invoice.InvoiceDate == default)
        {
            invoice.InvoiceDate = DateTime.UtcNow.Date;
        }
        if (invoice.DueDate == default)
        {
            invoice.DueDate = invoice.InvoiceDate.AddDays(30);
        }

        if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber) || invoice.InvoiceNumber.StartsWith("DRAFT-", StringComparison.OrdinalIgnoreCase))
        {
            GenerateNumberResponseDto? numberData = null;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var numberRequest = new GenerateNumberRequest { DocumentType = "Invoice", TransactionDate = invoice.InvoiceDate };
                var numberResponse = await _numberGenerationService.GenerateNextNumberAsync(numberRequest, tenantId);

                if (!numberResponse.Success || numberResponse.Data == null)
                {
                    return ApiResponse<Invoice>.Fail("Failed to generate invoice number: " + numberResponse.Message);
                }

                var existingInvWithNum = await _invoiceRepository.GetByInvoiceNumberAsync(numberResponse.Data.GeneratedNumber, tenantId);
                if (existingInvWithNum == null || existingInvWithNum.Id == invoice.Id)
                {
                    numberData = numberResponse.Data;
                    break;
                }
            }

            if (numberData == null)
            {
                return ApiResponse<Invoice>.Fail("Failed to allocate a unique invoice number.");
            }

            invoice.InvoiceNumber = numberData.GeneratedNumber;
        }
        
        int order = 1;
        foreach (var item in invoice.Items)
        {
            if (!string.IsNullOrWhiteSpace(item.HSNSAC) && !Regex.IsMatch(item.HSNSAC.Trim(), @"^[0-9]{4,8}$"))
            {
                return ApiResponse<Invoice>.Fail("Validation failed", "HSN/SAC code must be between 4 and 8 digits.");
            }
            item.SortOrder = order++;
        }

        if (invoice.QuotationId.HasValue)
        {
            await HydrateInvoiceFromLinkedQuotationAsync(invoice, tenantId);
        }
        else if (string.IsNullOrWhiteSpace(invoice.Currency))
        {
            var baseCurrency = _currencyService != null
                ? await _currencyService.ResolveBaseCurrencyAsync(tenantId)
                : "INR";

            var customer = invoice.Customer ?? (_customerRepository != null && invoice.CustomerId > 0
                ? await _customerRepository.GetByIdAsync(invoice.CustomerId, tenantId)
                : null);

            invoice.Currency = !string.IsNullOrWhiteSpace(customer?.Currency)
                ? customer.Currency.Trim().ToUpperInvariant()
                : baseCurrency;
            invoice.BaseCurrencyCode = baseCurrency;
        }

        if (string.IsNullOrWhiteSpace(invoice.BaseCurrencyCode))
        {
            invoice.BaseCurrencyCode = _currencyService != null
                ? await _currencyService.ResolveBaseCurrencyAsync(tenantId)
                : "INR";
        }

        if (!string.Equals(invoice.BaseCurrencyCode, invoice.GetCurrency(), StringComparison.OrdinalIgnoreCase) &&
            (invoice.ExchangeRate <= 0m || invoice.ExchangeRate == 1m) &&
            !invoice.QuotationId.HasValue &&
            _currencyService != null)
        {
            var rateResult = await _currencyService.GetExchangeRateAsync(tenantId, invoice.BaseCurrencyCode, invoice.GetCurrency());
            if (!rateResult.Success || rateResult.Data == null || rateResult.Data.Rate <= 0m)
            {
                return ApiResponse<Invoice>.Fail(
                    rateResult.Message ?? "Exchange rate unavailable",
                    rateResult.Errors?.Count > 0 ? rateResult.Errors : new List<string> { $"Unable to resolve exchange rate for {invoice.BaseCurrencyCode} -> {invoice.GetCurrency()}." },
                    rateResult.ErrorCode ?? "EXCHANGE_RATE_UNAVAILABLE");
            }

            invoice.ExchangeRate = rateResult.Data.Rate;
            invoice.ExchangeRateProvider = rateResult.Data.Provider;
            invoice.ExchangeRateTimestamp = rateResult.Data.LastUpdatedAtUtc;
        }

        if (invoice.MinimumPaymentAmount.HasValue && invoice.MinimumPaymentAmount.Value < 0m)
            return ApiResponse<Invoice>.Fail("Minimum payment amount cannot be negative.");
        if (invoice.MinimumPaymentPercentage.HasValue && (invoice.MinimumPaymentPercentage.Value < 0m || invoice.MinimumPaymentPercentage.Value > 100m))
            return ApiResponse<Invoice>.Fail("Minimum payment percentage must be between 0 and 100.");
        if (!invoice.AllowPartialPayments)
        {
            invoice.MinimumPaymentAmount = null;
            invoice.MinimumPaymentPercentage = null;
        }

        if (!invoice.QuotationId.HasValue || invoice.ConvertedTotalAmount == 0m)
        {
            await RecalculateInvoiceTotalsAsync(invoice, tenantId);
        }

        var result = await _invoiceRepository.AddAsync(invoice);
        await _auditLogRepository.AddAsync(new AuditLog { TenantId = tenantId, EntityName = "Invoice", EntityId = result.Id.ToString(), Action = "Created", UserName = userName ?? "System", Changes = "Draft invoice created.", Timestamp = DateTime.UtcNow });

        return ApiResponse<Invoice>.Ok(result, "Draft invoice created successfully.");
    }

    public async Task<ApiResponse<Invoice>> UpdateDraftAsync(int id, Invoice updatedInvoice, int tenantId, string? userName = null)
    {
        var existing = await _invoiceRepository.GetByIdAsync(id, tenantId);
        if (existing == null)
            return ApiResponse<Invoice>.Fail("Invoice not found.");

        if (existing.Status != "Draft")
            return ApiResponse<Invoice>.Fail("Only Draft invoices can be edited.");

        if (existing.RowVersion != updatedInvoice.RowVersion)
            return ApiResponse<Invoice>.Fail("Concurrency error: The invoice was modified by another user.");

        if (updatedInvoice.MinimumPaymentAmount.HasValue && updatedInvoice.MinimumPaymentAmount.Value < 0m)
            return ApiResponse<Invoice>.Fail("Minimum payment amount cannot be negative.");
        if (updatedInvoice.MinimumPaymentPercentage.HasValue && (updatedInvoice.MinimumPaymentPercentage.Value < 0m || updatedInvoice.MinimumPaymentPercentage.Value > 100m))
            return ApiResponse<Invoice>.Fail("Minimum payment percentage must be between 0 and 100.");

        existing.CustomerId = updatedInvoice.CustomerId;
        existing.InvoiceDate = updatedInvoice.InvoiceDate;
        existing.DueDate = updatedInvoice.DueDate;
        existing.Reference = updatedInvoice.Reference;
        existing.Notes = updatedInvoice.Notes;
        existing.TermsAndConditions = updatedInvoice.TermsAndConditions;
        existing.IncludePayOnlineButton = updatedInvoice.IncludePayOnlineButton;
        existing.AllowPartialPayments = updatedInvoice.AllowPartialPayments;
        existing.MinimumPaymentAmount = existing.AllowPartialPayments ? updatedInvoice.MinimumPaymentAmount : null;
        existing.MinimumPaymentPercentage = existing.AllowPartialPayments ? updatedInvoice.MinimumPaymentPercentage : null;
        
        // Take charges/discounts from request before recalculating
        existing.DiscountAmount = updatedInvoice.DiscountAmount;
        existing.ChargesAmount = updatedInvoice.ChargesAmount;
        
        existing.Items.Clear();
        int order = 1;
        foreach (var item in updatedInvoice.Items)
        {
            if (!string.IsNullOrWhiteSpace(item.HSNSAC) && !Regex.IsMatch(item.HSNSAC.Trim(), @"^[0-9]{4,8}$"))
            {
                return ApiResponse<Invoice>.Fail("Validation failed", "HSN/SAC code must be between 4 and 8 digits.");
            }
            existing.Items.Add(new InvoiceItem
            {
                ProductId = item.ProductId,
                Description = item.Description,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                DiscountType = item.DiscountType,
                DiscountRate = item.DiscountRate,
                DiscountAmount = item.DiscountAmount,
                TaxType = item.TaxType,
                TaxRate = item.TaxRate,
                HSNSAC = item.HSNSAC,
                SortOrder = item.SortOrder > 0 ? item.SortOrder : order++
            });
        }

        await RecalculateInvoiceTotalsAsync(existing, tenantId);

        existing.UpdatedAtUtc = DateTime.UtcNow;
        existing.RowVersion = DateTime.UtcNow;

        await _invoiceRepository.UpdateAsync(existing);
        await _auditLogRepository.AddAsync(new AuditLog { TenantId = tenantId, EntityName = "Invoice", EntityId = existing.Id.ToString(), Action = "Updated", UserName = userName ?? "System", Changes = $"Draft invoice updated. Data: {System.Text.Json.JsonSerializer.Serialize(updatedInvoice)}", Timestamp = DateTime.UtcNow });

        return ApiResponse<Invoice>.Ok(existing, "Draft updated successfully.");
    }

    public async Task<ApiResponse<Invoice>> IssueInvoiceAsync(int id, int tenantId, string? userName = null)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var invoice = await _invoiceRepository.GetByIdForUpdateAsync(id, tenantId);
            if (invoice == null) 
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<Invoice>.Fail("Invoice not found.");
            }

            if (invoice.Status != "Draft")
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<Invoice>.Fail("Only Draft invoices can be issued.");
            }

            if (invoice.QuotationId.HasValue)
        {
            await HydrateInvoiceFromLinkedQuotationAsync(invoice, tenantId);
        }
        else if (string.IsNullOrWhiteSpace(invoice.Currency))
        {
            var baseCurrency = _currencyService != null
                ? await _currencyService.ResolveBaseCurrencyAsync(tenantId)
                : "INR";

            var customer = invoice.Customer ?? (_customerRepository != null && invoice.CustomerId > 0
                ? await _customerRepository.GetByIdAsync(invoice.CustomerId, tenantId)
                : null);

            invoice.Currency = !string.IsNullOrWhiteSpace(customer?.Currency)
                ? customer.Currency.Trim().ToUpperInvariant()
                : baseCurrency;
            invoice.BaseCurrencyCode = baseCurrency;
        }

        if (string.IsNullOrWhiteSpace(invoice.BaseCurrencyCode))
        {
            invoice.BaseCurrencyCode = _currencyService != null
                ? await _currencyService.ResolveBaseCurrencyAsync(tenantId)
                : "INR";
        }

        if (!string.Equals(invoice.BaseCurrencyCode, invoice.GetCurrency(), StringComparison.OrdinalIgnoreCase) &&
            (invoice.ExchangeRate <= 0m || invoice.ExchangeRate == 1m) &&
            !invoice.QuotationId.HasValue &&
            _currencyService != null)
        {
            var rateResult = await _currencyService.GetExchangeRateAsync(tenantId, invoice.BaseCurrencyCode, invoice.GetCurrency());
            if (!rateResult.Success || rateResult.Data == null || rateResult.Data.Rate <= 0m)
            {
                await _unitOfWork.RollbackTransactionAsync();
                return ApiResponse<Invoice>.Fail(
                    rateResult.Message ?? "Exchange rate unavailable",
                    rateResult.Errors?.Count > 0 ? rateResult.Errors : new List<string> { $"Unable to resolve exchange rate for {invoice.BaseCurrencyCode} -> {invoice.GetCurrency()}." },
                    rateResult.ErrorCode ?? "EXCHANGE_RATE_UNAVAILABLE");
            }

            invoice.ExchangeRate = rateResult.Data.Rate;
            invoice.ExchangeRateProvider = rateResult.Data.Provider;
            invoice.ExchangeRateTimestamp = rateResult.Data.LastUpdatedAtUtc;
        }

        if (invoice.MinimumPaymentAmount.HasValue && invoice.MinimumPaymentAmount.Value < 0m)
            return ApiResponse<Invoice>.Fail("Minimum payment amount cannot be negative.");
        if (invoice.MinimumPaymentPercentage.HasValue && (invoice.MinimumPaymentPercentage.Value < 0m || invoice.MinimumPaymentPercentage.Value > 100m))
            return ApiResponse<Invoice>.Fail("Minimum payment percentage must be between 0 and 100.");
        if (!invoice.AllowPartialPayments)
        {
            invoice.MinimumPaymentAmount = null;
            invoice.MinimumPaymentPercentage = null;
        }

        if (!invoice.QuotationId.HasValue || invoice.ConvertedTotalAmount == 0m)
        {
            await RecalculateInvoiceTotalsAsync(invoice, tenantId);
        }

            if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber) || invoice.InvoiceNumber.StartsWith("DRAFT-", StringComparison.OrdinalIgnoreCase))
            {
                GenerateNumberResponseDto? numberData = null;
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    var numberRequest = new GenerateNumberRequest { DocumentType = "Invoice", TransactionDate = invoice.InvoiceDate };
                    var numberResponse = await _numberGenerationService.GenerateNextNumberAsync(numberRequest, tenantId);

                    if (!numberResponse.Success || numberResponse.Data == null)
                    {
                        await _unitOfWork.RollbackTransactionAsync();
                        return ApiResponse<Invoice>.Fail("Failed to generate invoice number: " + numberResponse.Message);
                    }

                    var existingInvWithNum = await _invoiceRepository.GetByInvoiceNumberAsync(numberResponse.Data.GeneratedNumber, tenantId);
                    if (existingInvWithNum == null || existingInvWithNum.Id == invoice.Id)
                    {
                        numberData = numberResponse.Data;
                        break;
                    }
                }

                if (numberData == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return ApiResponse<Invoice>.Fail("Failed to allocate a unique invoice number.");
                }

                invoice.InvoiceNumber = numberData.GeneratedNumber;
            }
            invoice.Status = "Issued";
            invoice.UpdatedAtUtc = DateTime.UtcNow;
            invoice.RowVersion = DateTime.UtcNow;
            
            invoice.RecalculateBalanceAndStatus();

            await _invoiceRepository.UpdateAsync(invoice);
            await _auditLogRepository.AddAsync(new AuditLog { TenantId = tenantId, EntityName = "Invoice", EntityId = invoice.Id.ToString(), Action = "Issued", UserName = userName ?? "System", Changes = $"Invoice issued with number {invoice.InvoiceNumber}.", Timestamp = DateTime.UtcNow });

            if (_outboxService != null)
            {
                await _outboxService.PublishEventAsync(tenantId, "invoice.issued", new
                {
                    InvoiceId = invoice.Id,
                    InvoiceNumber = invoice.InvoiceNumber,
                    CustomerId = invoice.CustomerId,
                    CustomerName = invoice.Customer?.Name ?? invoice.Customer?.CompanyName,
                    TotalAmount = invoice.TotalAmount,
                    BalanceAmount = invoice.BalanceAmount,
                    Currency = invoice.GetCurrency(),
                    DueDate = invoice.DueDate,
                    Status = invoice.Status,
                    PaymentStatus = DeriveInvoicePaymentStatus(invoice),
                    IssuedAtUtc = DateTime.UtcNow
                });
            }
            
            await _unitOfWork.CommitTransactionAsync();

            if (_subscriptionRepository != null && _subscriptionTriggerService != null)
            {
                try
                {
                    var linkedSub = await _subscriptionRepository.GetByInvoiceIdAsync(invoice.Id, tenantId);
                    if (linkedSub != null && string.Equals(linkedSub.SubscriptionStatus, "PendingPayment", StringComparison.OrdinalIgnoreCase))
                    {
                        await _subscriptionTriggerService.EmitEventAsync(
                            linkedSub,
                            "SubscriptionCreated",
                            $"sub:{linkedSub.Id}:created",
                            invoice.Id,
                            sendCustomerEmail: false,
                            publishWebhook: true);
                    }
                }
                catch
                {
                    // Non-blocking: invoice issuance already committed
                }
            }

            // Customer emails are sent explicitly via SendInvoiceAsync rather than during issuance.
            return ApiResponse<Invoice>.Ok(invoice, "Invoice issued successfully.");
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    public async Task<ApiResponse<Invoice>> CancelInvoiceAsync(int id, int tenantId, string reason, string? userName = null)
    {
        var invoice = await _invoiceRepository.GetByIdAsync(id, tenantId);
        if (invoice == null) return ApiResponse<Invoice>.Fail("Invoice not found.");

        if (invoice.Status != "Issued" && invoice.Status != "Sent" && invoice.Status != "Overdue")
            return ApiResponse<Invoice>.Fail("Invoice cannot be cancelled in its current state.");

        if (invoice.PaymentAllocations != null && invoice.PaymentAllocations.Any(pa => !pa.IsReversed))
            return ApiResponse<Invoice>.Fail("Cannot cancel an invoice with active payments. Please unallocate or reverse payments first.");

        invoice.Status = "Cancelled";
        invoice.Notes = string.IsNullOrEmpty(invoice.Notes) ? $"Cancelled: {reason}" : $"{invoice.Notes}\nCancelled: {reason}";
        invoice.BalanceAmount = 0; 
        invoice.UpdatedAtUtc = DateTime.UtcNow;
        invoice.RowVersion = DateTime.UtcNow;

        await _invoiceRepository.UpdateAsync(invoice);
        await _auditLogRepository.AddAsync(new AuditLog { TenantId = tenantId, EntityName = "Invoice", EntityId = invoice.Id.ToString(), Action = "Cancelled", UserName = userName ?? "System", Changes = $"Invoice cancelled. Reason: {reason}", Timestamp = DateTime.UtcNow });

        if (_outboxService != null)
        {
            await _outboxService.PublishEventAsync(tenantId, "invoice.cancelled", new
            {
                InvoiceId = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                CustomerId = invoice.CustomerId,
                CustomerName = invoice.Customer?.Name ?? invoice.Customer?.CompanyName,
                TotalAmount = invoice.TotalAmount,
                Currency = invoice.GetCurrency(),
                Status = invoice.Status,
                PaymentStatus = DeriveInvoicePaymentStatus(invoice),
                Reason = reason,
                CancelledAtUtc = DateTime.UtcNow
            });
        }

        return ApiResponse<Invoice>.Ok(invoice, "Invoice cancelled successfully.");
    }

    public async Task<ApiResponse<Invoice>> VoidInvoiceAsync(int id, int tenantId, string reason, string? userName = null)
    {
        var invoice = await _invoiceRepository.GetByIdAsync(id, tenantId);
        if (invoice == null) return ApiResponse<Invoice>.Fail("Invoice not found.");

        if (invoice.Status != "Issued" && invoice.Status != "Sent" && invoice.Status != "Overdue")
            return ApiResponse<Invoice>.Fail("Invoice cannot be voided in its current state.");

        if (invoice.PaymentAllocations != null && invoice.PaymentAllocations.Any(pa => !pa.IsReversed))
            return ApiResponse<Invoice>.Fail("Cannot void an invoice with active payments. Please unallocate or reverse payments first.");

        invoice.Status = "Voided";
        invoice.Notes = string.IsNullOrEmpty(invoice.Notes) ? $"Voided: {reason}" : $"{invoice.Notes}\nVoided: {reason}";
        invoice.BalanceAmount = 0; 
        invoice.UpdatedAtUtc = DateTime.UtcNow;
        invoice.RowVersion = DateTime.UtcNow;

        await _invoiceRepository.UpdateAsync(invoice);
        await _auditLogRepository.AddAsync(new AuditLog { TenantId = tenantId, EntityName = "Invoice", EntityId = invoice.Id.ToString(), Action = "Voided", UserName = userName ?? "System", Changes = $"Invoice voided. Reason: {reason}", Timestamp = DateTime.UtcNow });

        if (_outboxService != null)
        {
            await _outboxService.PublishEventAsync(tenantId, "invoice.voided", new
            {
                InvoiceId = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                CustomerId = invoice.CustomerId,
                CustomerName = invoice.Customer?.Name ?? invoice.Customer?.CompanyName,
                TotalAmount = invoice.TotalAmount,
                Currency = invoice.GetCurrency(),
                Status = invoice.Status,
                PaymentStatus = DeriveInvoicePaymentStatus(invoice),
                Reason = reason,
                VoidedAtUtc = DateTime.UtcNow
            });
        }

        return ApiResponse<Invoice>.Ok(invoice, "Invoice voided successfully.");
    }

    public Task<ApiResponse<bool>> DeliverInvoiceAsync(int id, int tenantId, string? userName = null, bool? allowPartialPayments = null)
        => DeliverInvoiceAsync(id, tenantId, userName, allowPartialPayments, includePayOnlineButton: true);

    public Task<ApiResponse<bool>> DeliverInvoiceAsync(int id, int tenantId, string? userName, bool? allowPartialPayments, bool includePayOnlineButton)
        => DeliverInvoiceAsync(id, tenantId, userName, allowPartialPayments, includePayOnlineButton, minimumPaymentAmount: null, minimumPaymentPercentage: null);

    public async Task<ApiResponse<bool>> DeliverInvoiceAsync(
        int id,
        int tenantId,
        string? userName,
        bool? allowPartialPayments,
        bool includePayOnlineButton,
        decimal? minimumPaymentAmount,
        decimal? minimumPaymentPercentage)
    {
        if (minimumPaymentAmount.HasValue && minimumPaymentAmount.Value < 0m)
            return ApiResponse<bool>.Fail("Minimum payment amount cannot be negative.");
        if (minimumPaymentPercentage.HasValue && (minimumPaymentPercentage.Value < 0m || minimumPaymentPercentage.Value > 100m))
            return ApiResponse<bool>.Fail("Minimum payment percentage must be between 0 and 100.");

        var invoice = await _invoiceRepository.GetByIdAsync(id, tenantId);
        if (invoice == null) return ApiResponse<bool>.Fail("Invoice not found.");
        if (invoice.Status == "Draft" || invoice.Status == "Cancelled" || invoice.Status == "Voided") 
            return ApiResponse<bool>.Fail("Invoice cannot be delivered in its current state.");

        var hydratedFromQuotation = await HydrateInvoiceFromLinkedQuotationAsync(invoice, tenantId);
        var payOnlineChoiceChanged = invoice.IncludePayOnlineButton != includePayOnlineButton;
        var minSettingsProvided = minimumPaymentAmount.HasValue || minimumPaymentPercentage.HasValue;
        invoice.IncludePayOnlineButton = includePayOnlineButton;

        if ((includePayOnlineButton && (allowPartialPayments.HasValue || minSettingsProvided)) || payOnlineChoiceChanged || hydratedFromQuotation)
        {
            if (includePayOnlineButton && allowPartialPayments.HasValue)
            {
                invoice.AllowPartialPayments = allowPartialPayments.Value;
            }
            if (includePayOnlineButton && invoice.AllowPartialPayments)
            {
                if (minimumPaymentAmount.HasValue)
                    invoice.MinimumPaymentAmount = minimumPaymentAmount.Value > 0m ? Math.Round(minimumPaymentAmount.Value, 2, MidpointRounding.AwayFromZero) : null;
                if (minimumPaymentPercentage.HasValue)
                    invoice.MinimumPaymentPercentage = minimumPaymentPercentage.Value > 0m ? Math.Round(minimumPaymentPercentage.Value, 2, MidpointRounding.AwayFromZero) : null;
            }
            else if (!invoice.AllowPartialPayments || !includePayOnlineButton)
            {
                if (!invoice.AllowPartialPayments)
                {
                    invoice.MinimumPaymentAmount = null;
                    invoice.MinimumPaymentPercentage = null;
                }
            }
            invoice.UpdatedAtUtc = DateTime.UtcNow;
            await _invoiceRepository.UpdateAsync(invoice);
        }

        if (invoice.Customer == null || string.IsNullOrWhiteSpace(invoice.Customer.Email))
            return ApiResponse<bool>.Fail("Customer does not have a valid email address.");

        // Generate or get the PDF
        byte[] pdfBytes;
        string fileName = $"{invoice.InvoiceNumber}.pdf";
        try 
        {
            var pdfRequest = new Billing.Contracts.InvoiceTemplate.GenerateInvoicePdfRequest
            {
                InvoiceId = invoice.Id,
                ForceRegenerate = true,
                IncludePayOnlineLink = includePayOnlineButton
            };
            var pdfResponse = await _templateService.GenerateInvoicePdfAsync(pdfRequest, tenantId, userName ?? "System");
            var fileData = await _templateService.GetInvoicePdfAsync(pdfResponse.InvoiceId, tenantId);
            pdfBytes = fileData.FileBytes;
            fileName = fileData.FileName;
        }
        catch (Exception ex)
        {
            return ApiResponse<bool>.Fail($"Failed to generate invoice PDF: {ex.Message}");
        }

        string subject = $"Invoice {invoice.InvoiceNumber} from {invoice.Tenant?.Name ?? "Our Company"}";
        string body = $"Dear {invoice.Customer.Name},\n\nPlease find attached the invoice {invoice.InvoiceNumber} for the amount of {invoice.TotalAmount} {invoice.GetCurrency()}.\n\nThank you for your business!";

        if (_notificationService != null)
        {
            var notifResult = await _notificationService.SendInvoiceNotificationAsync(
                invoice.Id,
                tenantId,
                "InvoiceSent",
                userName,
                pdfBytes,
                fileName,
                includePayOnlineButton);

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
                    await _emailService.SendEmailAsync(invoice.Customer.Email, subject, body, pdfBytes, fileName);
                }

                if (_notificationLogRepository != null)
                {
                    try
                    {
                        await _notificationLogRepository.AddAsync(new NotificationLog
                        {
                            TenantId = tenantId,
                            EventType = "InvoiceSent",
                            EntityType = "Invoice",
                            EntityId = invoice.Id,
                            Channel = "Email",
                            Recipient = invoice.Customer?.Email ?? string.Empty,
                            Subject = subject,
                            Message = body,
                            Status = "Sent",
                            SentAtUtc = DateTime.UtcNow,
                            SentBy = userName ?? "System",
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
                            EventType = "InvoiceSent",
                            EntityType = "Invoice",
                            EntityId = invoice.Id,
                            Channel = "Email",
                            Recipient = invoice.Customer?.Email ?? string.Empty,
                            Subject = subject,
                            Message = body,
                            Status = "Failed",
                            FailureReason = ex.Message,
                            NextRetryAtUtc = DateTime.UtcNow.AddMinutes(5),
                            SentAtUtc = DateTime.UtcNow,
                            SentBy = userName ?? "System",
                            RetryCount = 0
                        });
                    }
                    catch
                    {
                    }
                }

                return ApiResponse<bool>.Fail($"Failed to send email: {ex.Message}");
            }
        }

        // Log Delivery History
        var communication = new Billing.Domain.Entities.InvoiceCommunication
        {
            TenantId = tenantId,
            InvoiceId = invoice.Id,
            CommunicationType = "Email",
            Recipient = invoice.Customer?.Email ?? string.Empty,
            Subject = subject,
            Message = body,
            Status = "Sent",
            SentAtUtc = DateTime.UtcNow,
            SentBy = userName ?? "System"
        };
        await _communicationRepository.AddAsync(communication);

        // Update Audit
        await _auditLogRepository.AddAsync(new Billing.Domain.Entities.AuditLog { TenantId = tenantId, EntityName = "Invoice", EntityId = invoice.Id.ToString(), Action = "Delivered", UserName = userName ?? "System", Changes = $"Invoice {invoice.InvoiceNumber} delivered to {invoice.Customer?.Email}.", Timestamp = DateTime.UtcNow });

        if (invoice.Status == "Issued")
        {
            invoice.Status = "Sent";
            await _invoiceRepository.UpdateAsync(invoice);
        }

        if (_outboxService != null)
        {
            await _outboxService.PublishEventAsync(tenantId, "invoice.sent", new
            {
                InvoiceId = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                CustomerId = invoice.CustomerId,
                CustomerName = invoice.Customer?.Name ?? invoice.Customer?.CompanyName,
                TotalAmount = invoice.TotalAmount,
                BalanceAmount = invoice.BalanceAmount,
                Currency = invoice.GetCurrency(),
                Status = invoice.Status,
                PaymentStatus = DeriveInvoicePaymentStatus(invoice),
                Recipient = invoice.Customer?.Email,
                SentAtUtc = DateTime.UtcNow
            });
        }

        return ApiResponse<bool>.Ok(true, "Invoice delivered successfully.");
    }

    private async Task<bool> HydrateInvoiceFromLinkedQuotationAsync(Invoice invoice, int tenantId)
    {
        if (!invoice.QuotationId.HasValue || _quotationRepository == null)
        {
            return false;
        }

        var quotation = await _quotationRepository.GetByIdAsync(invoice.QuotationId.Value, tenantId);
        if (quotation == null)
        {
            return false;
        }

        var changed = false;

        if (string.IsNullOrWhiteSpace(invoice.Reference) && !string.IsNullOrWhiteSpace(quotation.QuoteNumber))
        {
            invoice.Reference = quotation.QuoteNumber;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(invoice.Notes) && !string.IsNullOrWhiteSpace(quotation.Notes))
        {
            invoice.Notes = quotation.Notes;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(invoice.TermsAndConditions) && !string.IsNullOrWhiteSpace(quotation.TermsAndConditions))
        {
            invoice.TermsAndConditions = quotation.TermsAndConditions;
            changed = true;
        }

        var quotationCurrency = !string.IsNullOrWhiteSpace(quotation.CurrencyCode)
            ? quotation.CurrencyCode.Trim().ToUpperInvariant()
            : quotation.Customer?.Currency?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(invoice.Currency) && !string.IsNullOrWhiteSpace(quotationCurrency))
        {
            invoice.Currency = quotationCurrency;
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(quotation.BaseCurrencyCode) && invoice.BaseCurrencyCode != quotation.BaseCurrencyCode)
        {
            invoice.BaseCurrencyCode = quotation.BaseCurrencyCode;
            changed = true;
        }

        if (quotation.ExchangeRate > 0m && (invoice.ExchangeRate <= 0m || invoice.ExchangeRate == 1m))
        {
            invoice.ExchangeRate = quotation.ExchangeRate;
            invoice.ExchangeRateProvider = quotation.ExchangeRateProvider;
            invoice.ExchangeRateTimestamp = quotation.ExchangeRateTimestamp;
            changed = true;
        }

        if (invoice.Items.Count == 0 && quotation.Items.Count > 0)
        {
            var index = 1;
            foreach (var qItem in quotation.Items)
            {
                invoice.Items.Add(new InvoiceItem
                {
                    InvoiceId = invoice.Id,
                    ProductId = qItem.ProductId,
                    Description = qItem.Description,
                    Quantity = qItem.Quantity,
                    UnitPrice = qItem.UnitPrice,
                    DiscountType = qItem.DiscountType,
                    DiscountRate = qItem.DiscountRate,
                    DiscountAmount = qItem.DiscountAmount,
                    TaxType = qItem.TaxType,
                    TaxRate = qItem.TaxRate,
                    TaxAmount = qItem.TaxAmount,
                    TotalAmount = qItem.TotalAmount,
                    OriginalUnitPrice = qItem.OriginalUnitPrice,
                    OriginalDiscountAmount = qItem.OriginalDiscountAmount,
                    OriginalTaxAmount = qItem.OriginalTaxAmount,
                    OriginalTotalAmount = qItem.OriginalTotalAmount,
                    HSNSAC = qItem.HSNSAC,
                    BillingCycle = qItem.BillingCycle,
                    ServicePlanId = qItem.ServicePlanId,
                    CustomDurationDays = qItem.CustomDurationDays,
                    SortOrder = index++
                });
            }

            invoice.OriginalSubtotal = quotation.OriginalSubtotal;
            invoice.ConvertedSubtotal = quotation.ConvertedSubtotal > 0m ? quotation.ConvertedSubtotal : quotation.Subtotal;
            invoice.OriginalDiscountAmount = quotation.OriginalDiscountAmount;
            invoice.ConvertedDiscountAmount = quotation.ConvertedDiscountAmount > 0m ? quotation.ConvertedDiscountAmount : quotation.DiscountAmount;
            invoice.OriginalTaxAmount = quotation.OriginalTaxAmount;
            invoice.ConvertedTaxAmount = quotation.ConvertedTaxAmount > 0m ? quotation.ConvertedTaxAmount : quotation.TaxAmount;
            invoice.OriginalChargesAmount = quotation.OriginalChargesAmount;
            invoice.ConvertedChargesAmount = quotation.ConvertedChargesAmount > 0m ? quotation.ConvertedChargesAmount : quotation.ChargesAmount;
            invoice.OriginalTotalAmount = quotation.OriginalTotalAmount;
            invoice.ConvertedTotalAmount = quotation.ConvertedTotalAmount > 0m ? quotation.ConvertedTotalAmount : quotation.TotalAmount;

            invoice.Subtotal = quotation.Subtotal;
            invoice.DiscountAmount = quotation.DiscountAmount;
            invoice.TaxAmount = quotation.TaxAmount;
            invoice.ChargesAmount = quotation.ChargesAmount;
            invoice.TotalAmount = quotation.TotalAmount;
            invoice.BalanceAmount = Math.Max(0m, quotation.TotalAmount - invoice.PaidAmount);
            changed = true;
        }
        else if (invoice.Items.Count > 0 && quotation.Items.Count > 0)
        {
            var invItems = invoice.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).ToList();
            var qItems = quotation.Items.ToList();
            for (var i = 0; i < invItems.Count && i < qItems.Count; i++)
            {
                var invItem = invItems[i];
                var qItem = qItems[i];
                if (invItem.ProductId != qItem.ProductId && !string.Equals(invItem.Description, qItem.Description, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(invItem.HSNSAC) && !string.IsNullOrWhiteSpace(qItem.HSNSAC))
                {
                    invItem.HSNSAC = qItem.HSNSAC;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(invItem.DiscountType) && !string.IsNullOrWhiteSpace(qItem.DiscountType))
                {
                    invItem.DiscountType = qItem.DiscountType;
                    changed = true;
                }

                if (!invItem.DiscountRate.HasValue && qItem.DiscountRate.HasValue)
                {
                    invItem.DiscountRate = qItem.DiscountRate;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(invItem.TaxType) && !string.IsNullOrWhiteSpace(qItem.TaxType))
                {
                    invItem.TaxType = qItem.TaxType;
                    changed = true;
                }

                if (!invItem.TaxRate.HasValue && qItem.TaxRate.HasValue)
                {
                    invItem.TaxRate = qItem.TaxRate;
                    changed = true;
                }
            }
        }

        return changed;
    }

    private static string DeriveInvoicePaymentStatus(Invoice invoice)
    {
        if (string.Equals(invoice.Status, "Paid", StringComparison.OrdinalIgnoreCase))
            return "Paid";
        if (string.Equals(invoice.Status, "Cancelled", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(invoice.Status, "Voided", StringComparison.OrdinalIgnoreCase))
            return invoice.Status;
        if (invoice.BalanceAmount <= 0 && invoice.TotalAmount > 0)
            return "Paid";
        if (invoice.PaidAmount > 0 && invoice.BalanceAmount > 0)
            return "PartiallyPaid";
        if (string.Equals(invoice.Status, "Overdue", StringComparison.OrdinalIgnoreCase))
            return "Overdue";
        return "Unpaid";
    }
}



