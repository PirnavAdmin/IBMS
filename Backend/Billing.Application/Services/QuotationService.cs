using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Currency;
using Billing.Contracts.Numbering;
using Billing.Contracts.Quotation;
using Billing.Domain.Entities;
using Billing.Domain.Enums;

namespace Billing.Application.Services;

public class QuotationService : IQuotationService
{
    private readonly IQuotationRepository _quotationRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly INumberGenerationService _numberGenerationService;
    private readonly IAuditLogRepository? _auditLogRepository;
    private readonly ICurrencyService? _currencyService;
    private readonly IPurchaseRequestRepository? _purchaseRequestRepository;

    public QuotationService(
        IQuotationRepository quotationRepository,
        ICustomerRepository customerRepository,
        INumberGenerationService numberGenerationService,
        IAuditLogRepository? auditLogRepository = null,
        ICurrencyService? currencyService = null,
        IPurchaseRequestRepository? purchaseRequestRepository = null)
    {
        _quotationRepository = quotationRepository;
        _customerRepository = customerRepository;
        _numberGenerationService = numberGenerationService;
        _auditLogRepository = auditLogRepository;
        _currencyService = currencyService;
        _purchaseRequestRepository = purchaseRequestRepository;
    }

    public async Task<ApiResponse<PagedResult<QuotationResponse>>> GetPagedListAsync(QuotationListFilterRequest filter, int tenantId)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<PagedResult<QuotationResponse>>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");
        }

        var (items, totalCount) = await _quotationRepository.GetPagedListAsync(tenantId, filter);

        var dtos = items.Select(MapToResponse).ToList();
        var pagedResult = new PagedResult<QuotationResponse>(dtos, totalCount, filter.PageNumber, filter.PageSize);

        return ApiResponse<PagedResult<QuotationResponse>>.Ok(pagedResult);
    }

    public async Task<ApiResponse<QuotationDetailResponse>> GetByIdAsync(int id, int tenantId)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");
        }

        var quotation = await _quotationRepository.GetByIdAsync(id, tenantId);
        if (quotation == null)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Quotation not found", $"Quotation with ID {id} was not found.");
        }

        return ApiResponse<QuotationDetailResponse>.Ok(MapToDetailResponse(quotation));
    }

    public async Task<ApiResponse<DocumentCurrencyDetailsDto>> GetCurrencyDetailsAsync(int id, int tenantId)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<DocumentCurrencyDetailsDto>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");
        }

        var quotation = await _quotationRepository.GetByIdAsync(id, tenantId);
        if (quotation == null)
        {
            return ApiResponse<DocumentCurrencyDetailsDto>.Fail("Quotation not found", $"Quotation with ID {id} was not found.");
        }

        var currencyCode = ResolveQuotationCurrencyCode(quotation);
        var baseCode = string.IsNullOrWhiteSpace(quotation.BaseCurrencyCode) ? "INR" : quotation.BaseCurrencyCode.Trim().ToUpperInvariant();
        var rate = quotation.ExchangeRate > 0m ? quotation.ExchangeRate : 1m;

        return ApiResponse<DocumentCurrencyDetailsDto>.Ok(new DocumentCurrencyDetailsDto
        {
            DocumentId = quotation.Id,
            DocumentType = "Quotation",
            DocumentNumber = quotation.QuoteNumber,
            BaseCurrencyCode = baseCode,
            CurrencyCode = currencyCode,
            CurrencySymbol = CurrencyCatalog.GetSymbol(currencyCode),
            DecimalPlaces = CurrencyCatalog.GetDecimalPlaces(currencyCode),
            ExchangeRate = rate,
            OriginalSubtotal = quotation.OriginalSubtotal > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? quotation.OriginalSubtotal : quotation.Subtotal,
            ConvertedSubtotal = quotation.ConvertedSubtotal > 0m ? quotation.ConvertedSubtotal : quotation.Subtotal,
            OriginalDiscountAmount = quotation.OriginalDiscountAmount,
            ConvertedDiscountAmount = quotation.ConvertedDiscountAmount > 0m ? quotation.ConvertedDiscountAmount : quotation.DiscountAmount,
            OriginalTaxAmount = quotation.OriginalTaxAmount,
            ConvertedTaxAmount = quotation.ConvertedTaxAmount > 0m ? quotation.ConvertedTaxAmount : quotation.TaxAmount,
            OriginalChargesAmount = quotation.OriginalChargesAmount,
            ConvertedChargesAmount = quotation.ConvertedChargesAmount > 0m ? quotation.ConvertedChargesAmount : quotation.ChargesAmount,
            OriginalGrandTotal = quotation.OriginalTotalAmount > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? quotation.OriginalTotalAmount : quotation.TotalAmount,
            ConvertedGrandTotal = quotation.ConvertedTotalAmount > 0m ? quotation.ConvertedTotalAmount : quotation.TotalAmount,
            ExchangeRateProvider = quotation.ExchangeRateProvider,
            ExchangeRateTimestamp = quotation.ExchangeRateTimestamp,
            IsRateFrozen = quotation.Status != QuotationStatus.Draft
        });
    }

    public async Task<ApiResponse<QuotationDetailResponse>> CreateDraftAsync(CreateQuotationRequest request, int tenantId, string? userId = null)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");
        }

        if (request == null)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Invalid request", "Quotation request payload cannot be null.");
        }

        if (request.Items == null || !request.Items.Any())
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Validation error", "At least one line item is required in the quotation.");
        }

        var effectiveQuotationDate = (request.QuotationDate ?? DateTime.UtcNow).Date;
        if (request.ValidUntil.Date < effectiveQuotationDate)
        {
            return ApiResponse<QuotationDetailResponse>.Fail(
                "Validation error",
                "Valid Until date must be greater than or equal to the Quotation Date.",
                errorCode: "INVALID_VALID_UNTIL_DATE");
        }

        // Validate Customer
        var customer = await _customerRepository.GetByIdAsync(request.CustomerId, tenantId);
        if (customer == null)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Validation error", $"Customer with ID {request.CustomerId} was not found for current organization.");
        }

        PurchaseRequest? linkedPurchaseRequest = null;
        if (request.PurchaseRequestId.HasValue && request.PurchaseRequestId.Value > 0)
        {
            if (_purchaseRequestRepository == null)
            {
                return ApiResponse<QuotationDetailResponse>.Fail("Purchase request repository is not configured.");
            }

            linkedPurchaseRequest = await _purchaseRequestRepository.GetByIdForUpdateAsync(request.PurchaseRequestId.Value, tenantId);
            if (linkedPurchaseRequest == null)
            {
                return ApiResponse<QuotationDetailResponse>.Fail(
                    "Invalid purchase request",
                    $"Purchase request ID {request.PurchaseRequestId.Value} was not found for current organization.",
                    errorCode: "PURCHASE_REQUEST_NOT_FOUND");
            }

            if (linkedPurchaseRequest.CustomerId != request.CustomerId)
            {
                return ApiResponse<QuotationDetailResponse>.Fail(
                    "Customer mismatch",
                    "Quotation customer must match the customer who submitted the purchase request.",
                    errorCode: "PURCHASE_REQUEST_CUSTOMER_MISMATCH");
            }

            if (linkedPurchaseRequest.QuotationId.HasValue || linkedPurchaseRequest.Status == PurchaseRequestStatus.Quoted)
            {
                return ApiResponse<QuotationDetailResponse>.Fail(
                    "Duplicate quotation",
                    $"Purchase request {linkedPurchaseRequest.RequestNumber} has already been converted into quotation {linkedPurchaseRequest.QuotationNumberSnapshot ?? $"#{linkedPurchaseRequest.QuotationId}"}.",
                    errorCode: "DUPLICATE_QUOTATION_PREVENTED");
            }

            if (linkedPurchaseRequest.Status == PurchaseRequestStatus.Rejected || linkedPurchaseRequest.Status == PurchaseRequestStatus.Cancelled)
            {
                return ApiResponse<QuotationDetailResponse>.Fail(
                    "Ineligible purchase request",
                    $"Cannot generate a quotation for a {linkedPurchaseRequest.Status} purchase request.",
                    errorCode: "INELIGIBLE_PURCHASE_REQUEST");
            }
        }

        // Generate or Validate QuoteNumber
        string quoteNumber;
        if (!string.IsNullOrWhiteSpace(request.QuoteNumber))
        {
            quoteNumber = request.QuoteNumber.Trim().ToUpperInvariant();
            var exists = await _quotationRepository.ExistsQuoteNumberAsync(quoteNumber, tenantId);
            if (exists)
            {
                return ApiResponse<QuotationDetailResponse>.Fail($"A quotation with number '{quoteNumber}' already exists.", errorCode: "DUPLICATE_QUOTE_NUMBER");
            }
        }
        else
        {
            var numberGenResult = await _numberGenerationService.GenerateNextNumberAsync(
                new GenerateNumberRequest
                {
                    DocumentType = "Quotation",
                    TransactionDate = request.QuotationDate ?? DateTime.UtcNow
                },
                tenantId);

            if (numberGenResult != null && numberGenResult.Success && numberGenResult.Data != null && !string.IsNullOrWhiteSpace(numberGenResult.Data.GeneratedNumber))
            {
                quoteNumber = numberGenResult.Data.GeneratedNumber;
            }
            else
            {
                quoteNumber = $"QT-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            }
        }

        var quotation = new Quotation
        {
            TenantId = tenantId,
            QuoteNumber = quoteNumber,
            CustomerId = request.CustomerId,
            QuotationDate = request.QuotationDate ?? DateTime.UtcNow,
            ValidUntil = request.ValidUntil,
            Reference = request.Reference?.Trim(),
            Notes = request.Notes?.Trim(),
            TermsAndConditions = request.TermsAndConditions?.Trim(),
            PurchaseRequestId = linkedPurchaseRequest?.Id,
            Status = QuotationStatus.Draft,
            CreatedAtUtc = DateTime.UtcNow,
            RowVersion = DateTime.UtcNow
        };

        var calcError = await ApplyCurrencyAndTotalsAsync(
            quotation,
            customer,
            request.Items,
            request.ChargesAmount,
            request.CurrencyCode,
            request.PricingCurrencyCode,
            tenantId);

        if (calcError != null)
        {
            return ApiResponse<QuotationDetailResponse>.Fail(calcError.Message, calcError.Errors, calcError.ErrorCode);
        }

        await _quotationRepository.AddAsync(quotation);

        if (linkedPurchaseRequest != null && _purchaseRequestRepository != null)
        {
            linkedPurchaseRequest.QuotationId = quotation.Id;
            linkedPurchaseRequest.QuotationNumberSnapshot = quotation.QuoteNumber;
            linkedPurchaseRequest.Status = PurchaseRequestStatus.Quoted;
            linkedPurchaseRequest.QuotedAtUtc = DateTime.UtcNow;
            linkedPurchaseRequest.UpdatedAtUtc = DateTime.UtcNow;
            await _purchaseRequestRepository.UpdateAsync(linkedPurchaseRequest);
        }

        if (_auditLogRepository != null)
        {
            await _auditLogRepository.AddAsync(new AuditLog
            {
                TenantId = tenantId,
                CustomerId = quotation.CustomerId,
                EntityName = "Quotation",
                EntityId = quotation.Id.ToString(),
                Action = "Created",
                UserName = userId ?? "system",
                Changes = $"Quotation draft {quotation.QuoteNumber} created ({quotation.CurrencyCode}, FX rate {quotation.ExchangeRate:0.########} vs {quotation.BaseCurrencyCode}).",
                Timestamp = DateTime.UtcNow
            });

            if (quotation.DiscountAmount > 0)
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    CustomerId = quotation.CustomerId,
                    EntityName = "Quotation",
                    EntityId = quotation.Id.ToString(),
                    Action = "Discount Override",
                    UserName = userId ?? "system",
                    Changes = $"Discount applied: {quotation.DiscountAmount:F2} {quotation.CurrencyCode}",
                    Timestamp = DateTime.UtcNow
                });
            }
        }

        return ApiResponse<QuotationDetailResponse>.Ok(MapToDetailResponse(quotation, customer), "Quotation draft created successfully.");
    }

    public async Task<ApiResponse<QuotationDetailResponse>> UpdateDraftAsync(int id, UpdateQuotationRequest request, int tenantId, string? userId = null)
    {
        if (tenantId <= 0)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");
        }

        var quotation = await _quotationRepository.GetByIdForUpdateAsync(id, tenantId);
        if (quotation == null)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Not found", $"Quotation with ID {id} was not found.");
        }

        // Draft Immutability Guard: Only Draft quotations can be edited
        if (quotation.Status != QuotationStatus.Draft)
        {
            return ApiResponse<QuotationDetailResponse>.Fail(
                $"Only Draft quotations can be edited. Quotation {quotation.QuoteNumber} is in '{quotation.Status}' status and cannot be modified.",
                errorCode: "INVALID_STATUS");
        }

        // Concurrency Check
        if (!string.IsNullOrWhiteSpace(request.RowVersion))
        {
            var currentBase64 = Convert.ToBase64String(BitConverter.GetBytes(quotation.RowVersion.Ticks));
            var currentIso = quotation.RowVersion.ToString("o");

            if (!string.Equals(request.RowVersion.Trim(), currentBase64, StringComparison.Ordinal) &&
                !string.Equals(request.RowVersion.Trim(), currentIso, StringComparison.Ordinal))
            {
                return ApiResponse<QuotationDetailResponse>.Fail(
                    "A concurrency conflict occurred. The quotation was updated or locked concurrently. Please reload and retry the operation.",
                    errorCode: "CONCURRENCY_CONFLICT");
            }
        }

        // Reuse the Customer already tracked through GetByIdForUpdateAsync when
        // the customer has not changed. Loading the same row again as a separate
        // instance can later cause EF Core to see two Customer objects with the
        // same key while saving the edited quotation graph.
        var customer = quotation.CustomerId == request.CustomerId
            ? quotation.Customer
            : await _customerRepository.GetByIdAsync(request.CustomerId, tenantId);
        if (customer == null)
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Validation error", $"Customer with ID {request.CustomerId} was not found for current organization.");
        }

        if (request.Items == null || !request.Items.Any())
        {
            return ApiResponse<QuotationDetailResponse>.Fail("Validation error", "At least one line item is required in the quotation.");
        }

        if (request.ValidUntil.Date < request.QuotationDate.Date)
        {
            return ApiResponse<QuotationDetailResponse>.Fail(
                "Validation error",
                "Valid Until date must be greater than or equal to the Quotation Date.",
                errorCode: "INVALID_VALID_UNTIL_DATE");
        }

        // Update fields
        quotation.CustomerId = request.CustomerId;
        quotation.QuotationDate = request.QuotationDate;
        quotation.ValidUntil = request.ValidUntil;
        quotation.Reference = request.Reference?.Trim();
        quotation.Notes = request.Notes?.Trim();
        quotation.TermsAndConditions = request.TermsAndConditions?.Trim();

        // Clear and rebuild line items
        quotation.Items.Clear();

        var requestedCurrency = !string.IsNullOrWhiteSpace(request.CurrencyCode)
            ? request.CurrencyCode
            : (!string.IsNullOrWhiteSpace(quotation.CurrencyCode) ? quotation.CurrencyCode : null);

        var calcError = await ApplyCurrencyAndTotalsAsync(
            quotation,
            customer,
            request.Items,
            request.ChargesAmount,
            requestedCurrency,
            request.PricingCurrencyCode,
            tenantId);

        if (calcError != null)
        {
            return ApiResponse<QuotationDetailResponse>.Fail(calcError.Message, calcError.Errors, calcError.ErrorCode);
        }

        quotation.UpdatedAtUtc = DateTime.UtcNow;
        quotation.RowVersion = DateTime.UtcNow;

        await _quotationRepository.UpdateAsync(quotation);

        if (_auditLogRepository != null)
        {
            await _auditLogRepository.AddAsync(new AuditLog
            {
                TenantId = tenantId,
                CustomerId = quotation.CustomerId,
                EntityName = "Quotation",
                EntityId = quotation.Id.ToString(),
                Action = "Edited",
                UserName = userId ?? "system",
                Changes = $"Quotation draft {quotation.QuoteNumber} updated ({quotation.CurrencyCode}, FX rate {quotation.ExchangeRate:0.########} vs {quotation.BaseCurrencyCode}).",
                Timestamp = DateTime.UtcNow
            });

            if (quotation.DiscountAmount > 0)
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    CustomerId = quotation.CustomerId,
                    EntityName = "Quotation",
                    EntityId = quotation.Id.ToString(),
                    Action = "Discount Override",
                    UserName = userId ?? "system",
                    Changes = $"Discount applied: {quotation.DiscountAmount:F2} {quotation.CurrencyCode}",
                    Timestamp = DateTime.UtcNow
                });
            }
        }

        return ApiResponse<QuotationDetailResponse>.Ok(MapToDetailResponse(quotation, customer), "Quotation draft updated successfully.");
    }

    private async Task<ApiResponse<bool>?> ApplyCurrencyAndTotalsAsync(
        Quotation quotation,
        Customer customer,
        IEnumerable<CreateQuotationItemRequest> itemsRequest,
        decimal? requestedChargesAmount,
        string? requestedCurrencyCode,
        string? pricingCurrencyCode,
        int tenantId)
    {
        var baseCurrency = _currencyService != null
            ? await _currencyService.ResolveBaseCurrencyAsync(tenantId)
            : "INR";

        var targetCurrencyRaw = !string.IsNullOrWhiteSpace(requestedCurrencyCode)
            ? requestedCurrencyCode
            : (!string.IsNullOrWhiteSpace(customer.Currency) ? customer.Currency : baseCurrency);

        if (!CurrencyCatalog.IsSupported(targetCurrencyRaw))
        {
            return ApiResponse<bool>.Fail(
                "Invalid currency",
                $"Unsupported quotation currency code '{targetCurrencyRaw}'.",
                "INVALID_CURRENCY");
        }

        var targetCurrency = CurrencyCatalog.Normalize(targetCurrencyRaw, baseCurrency);
        var pricingCurrency = string.IsNullOrWhiteSpace(pricingCurrencyCode)
            ? baseCurrency
            : CurrencyCatalog.Normalize(pricingCurrencyCode, baseCurrency);

        if (!string.Equals(pricingCurrency, baseCurrency, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(pricingCurrency, targetCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<bool>.Fail(
                "Invalid pricing currency",
                $"PricingCurrencyCode '{pricingCurrency}' must match either base currency '{baseCurrency}' or quotation currency '{targetCurrency}'.",
                "INVALID_CURRENCY");
        }

        decimal exchangeRate = 1m;
        string provider = "Identity";
        DateTime rateTimestamp = DateTime.UtcNow;

        if (!string.Equals(baseCurrency, targetCurrency, StringComparison.OrdinalIgnoreCase))
        {
            if (_currencyService == null)
            {
                return ApiResponse<bool>.Fail(
                    "Currency service unavailable",
                    $"Cannot convert from {baseCurrency} to {targetCurrency} without exchange-rate service.",
                    "EXCHANGE_RATE_UNAVAILABLE");
            }

            var rateResult = await _currencyService.GetExchangeRateAsync(tenantId, baseCurrency, targetCurrency);
            if (!rateResult.Success || rateResult.Data == null || rateResult.Data.Rate <= 0m)
            {
                return ApiResponse<bool>.Fail(
                    rateResult.Message ?? "Exchange rate unavailable",
                    rateResult.Errors?.Count > 0 ? rateResult.Errors : new List<string> { $"Live exchange rate for {baseCurrency} -> {targetCurrency} is unavailable." },
                    rateResult.ErrorCode ?? "EXCHANGE_RATE_UNAVAILABLE");
            }

            exchangeRate = rateResult.Data.Rate;
            provider = rateResult.Data.Provider;
            rateTimestamp = rateResult.Data.LastUpdatedAtUtc;
        }

        var isSameCurrency = string.Equals(baseCurrency, targetCurrency, StringComparison.OrdinalIgnoreCase);
        var inputsAreAlreadyConverted = !isSameCurrency && string.Equals(pricingCurrency, targetCurrency, StringComparison.OrdinalIgnoreCase);

        decimal origSubtotal = 0m;
        decimal origDiscountTotal = 0m;
        decimal origTaxTotal = 0m;

        decimal convSubtotal = 0m;
        decimal convDiscountTotal = 0m;
        decimal convTaxTotal = 0m;

        foreach (var itemReq in itemsRequest)
        {
            string? normalizedBillingCycle = null;
            if (!string.IsNullOrWhiteSpace(itemReq.BillingCycle))
            {
                var rawCycle = itemReq.BillingCycle.Trim().Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
                normalizedBillingCycle = rawCycle.ToLowerInvariant() switch
                {
                    "weekly" => "Weekly",
                    "monthly" => "Monthly",
                    "quarterly" => "Quarterly",
                    "halfyearly" => "HalfYearly",
                    "yearly" => "Yearly",
                    "custom" => "Custom",
                    _ => null
                };
                if (normalizedBillingCycle == null)
                {
                    return ApiResponse<bool>.Fail("Validation error", $"Invalid billing cycle '{itemReq.BillingCycle}'.", "INVALID_BILLING_CYCLE");
                }
                if (string.Equals(normalizedBillingCycle, "Custom", StringComparison.OrdinalIgnoreCase)
                    && (!itemReq.CustomDurationDays.HasValue || itemReq.CustomDurationDays.Value <= 0))
                {
                    return ApiResponse<bool>.Fail("Validation error", "Custom service pricing requires a duration in days greater than zero.", "INVALID_CUSTOM_DURATION");
                }
            }

            decimal origUnitPrice;
            decimal origGross;
            decimal origDiscount;
            decimal origTaxable;
            decimal origTax;
            decimal origLineTotal;

            decimal convUnitPrice;
            decimal convGross;
            decimal convDiscount;
            decimal convTaxable;
            decimal convTax;
            decimal convLineTotal;

            if (isSameCurrency)
            {
                origUnitPrice = CurrencyCatalog.Round(itemReq.UnitPrice, baseCurrency);
                origGross = CurrencyCatalog.Round(itemReq.Quantity * origUnitPrice, baseCurrency);
                origDiscount = CalculateDiscountAmount(origGross, itemReq.DiscountType, itemReq.DiscountRate, baseCurrency);
                origTaxable = Math.Max(0m, origGross - origDiscount);
                origTax = itemReq.TaxRate.HasValue && itemReq.TaxRate.Value > 0m
                    ? CurrencyCatalog.Round(origTaxable * (itemReq.TaxRate.Value / 100m), baseCurrency)
                    : 0m;
                origLineTotal = origTaxable + origTax;

                convUnitPrice = origUnitPrice;
                convDiscount = origDiscount;
                convTax = origTax;
                convLineTotal = origLineTotal;
                convGross = origGross;
            }
            else if (!inputsAreAlreadyConverted)
            {
                // Standard path: item unit prices and fixed discounts come in company BaseCurrency (INR).
                // Tax is calculated ONCE in original base currency, then converted to target currency (no double taxation).
                origUnitPrice = CurrencyCatalog.Round(itemReq.UnitPrice, baseCurrency);
                origGross = CurrencyCatalog.Round(itemReq.Quantity * origUnitPrice, baseCurrency);
                origDiscount = CalculateDiscountAmount(origGross, itemReq.DiscountType, itemReq.DiscountRate, baseCurrency);
                origTaxable = Math.Max(0m, origGross - origDiscount);
                origTax = itemReq.TaxRate.HasValue && itemReq.TaxRate.Value > 0m
                    ? CurrencyCatalog.Round(origTaxable * (itemReq.TaxRate.Value / 100m), baseCurrency)
                    : 0m;
                origLineTotal = origTaxable + origTax;

                convUnitPrice = _currencyService!.ConvertDecimal(origUnitPrice, exchangeRate, targetCurrency);
                convGross = CurrencyCatalog.Round(itemReq.Quantity * convUnitPrice, targetCurrency);
                convDiscount = string.Equals(itemReq.DiscountType, "Percentage", StringComparison.OrdinalIgnoreCase)
                    ? CurrencyCatalog.Round(convGross * (Math.Min(100m, itemReq.DiscountRate ?? 0m) / 100m), targetCurrency)
                    : Math.Min(convGross, _currencyService.ConvertDecimal(origDiscount, exchangeRate, targetCurrency));
                convTaxable = Math.Max(0m, convGross - convDiscount);
                convTax = _currencyService.ConvertDecimal(origTax, exchangeRate, targetCurrency);
                convLineTotal = convTaxable + convTax;
            }
            else
            {
                // Pre-converted caller mode: item prices supplied in target customer currency.
                convUnitPrice = CurrencyCatalog.Round(itemReq.UnitPrice, targetCurrency);
                convGross = CurrencyCatalog.Round(itemReq.Quantity * convUnitPrice, targetCurrency);
                convDiscount = CalculateDiscountAmount(convGross, itemReq.DiscountType, itemReq.DiscountRate, targetCurrency);
                convTaxable = Math.Max(0m, convGross - convDiscount);
                convTax = itemReq.TaxRate.HasValue && itemReq.TaxRate.Value > 0m
                    ? CurrencyCatalog.Round(convTaxable * (itemReq.TaxRate.Value / 100m), targetCurrency)
                    : 0m;
                convLineTotal = convTaxable + convTax;

                origUnitPrice = _currencyService!.ReverseConvertDecimal(convUnitPrice, exchangeRate, baseCurrency);
                origGross = CurrencyCatalog.Round(itemReq.Quantity * origUnitPrice, baseCurrency);
                origDiscount = _currencyService.ReverseConvertDecimal(convDiscount, exchangeRate, baseCurrency);
                origTax = _currencyService.ReverseConvertDecimal(convTax, exchangeRate, baseCurrency);
                origLineTotal = Math.Max(0m, origGross - origDiscount) + origTax;
            }

            origSubtotal += origGross;
            origDiscountTotal += origDiscount;
            origTaxTotal += origTax;

            convSubtotal += convGross;
            convDiscountTotal += convDiscount;
            convTaxTotal += convTax;

            quotation.Items.Add(new QuotationItem
            {
                QuotationId = quotation.Id,
                ProductId = itemReq.ProductId,
                Description = itemReq.Description.Trim(),
                Quantity = itemReq.Quantity,
                UnitPrice = convUnitPrice,
                DiscountType = itemReq.DiscountType,
                DiscountRate = itemReq.DiscountRate,
                DiscountAmount = convDiscount,
                TaxType = itemReq.TaxType,
                TaxRate = itemReq.TaxRate,
                TaxAmount = convTax,
                TotalAmount = convLineTotal,
                OriginalUnitPrice = origUnitPrice,
                OriginalDiscountAmount = origDiscount,
                OriginalTaxAmount = origTax,
                OriginalTotalAmount = origLineTotal,
                HSNSAC = itemReq.HSNSAC?.Trim(),
                BillingCycle = normalizedBillingCycle,
                ServicePlanId = string.Equals(normalizedBillingCycle, "Custom", StringComparison.OrdinalIgnoreCase) ? null : itemReq.ServicePlanId,
                CustomDurationDays = string.Equals(normalizedBillingCycle, "Custom", StringComparison.OrdinalIgnoreCase) ? itemReq.CustomDurationDays : null
            });
        }

        decimal rawCharges = Math.Max(0m, requestedChargesAmount ?? 0m);
        decimal origCharges;
        decimal convCharges;

        if (isSameCurrency)
        {
            origCharges = CurrencyCatalog.Round(rawCharges, baseCurrency);
            convCharges = origCharges;
        }
        else if (!inputsAreAlreadyConverted)
        {
            origCharges = CurrencyCatalog.Round(rawCharges, baseCurrency);
            convCharges = _currencyService!.ConvertDecimal(origCharges, exchangeRate, targetCurrency);
        }
        else
        {
            convCharges = CurrencyCatalog.Round(rawCharges, targetCurrency);
            origCharges = _currencyService!.ReverseConvertDecimal(convCharges, exchangeRate, baseCurrency);
        }

        var origGrandTotal = CurrencyCatalog.Round(Math.Max(0m, origSubtotal - origDiscountTotal + origTaxTotal + origCharges), baseCurrency);
        var convGrandTotal = CurrencyCatalog.Round(Math.Max(0m, convSubtotal - convDiscountTotal + convTaxTotal + convCharges), targetCurrency);

        quotation.BaseCurrencyCode = baseCurrency;
        quotation.CurrencyCode = targetCurrency;
        quotation.ExchangeRate = exchangeRate;
        quotation.ExchangeRateProvider = provider;
        quotation.ExchangeRateTimestamp = rateTimestamp;

        quotation.OriginalSubtotal = CurrencyCatalog.Round(origSubtotal, baseCurrency);
        quotation.ConvertedSubtotal = CurrencyCatalog.Round(convSubtotal, targetCurrency);
        quotation.OriginalDiscountAmount = CurrencyCatalog.Round(origDiscountTotal, baseCurrency);
        quotation.ConvertedDiscountAmount = CurrencyCatalog.Round(convDiscountTotal, targetCurrency);
        quotation.OriginalTaxAmount = CurrencyCatalog.Round(origTaxTotal, baseCurrency);
        quotation.ConvertedTaxAmount = CurrencyCatalog.Round(convTaxTotal, targetCurrency);
        quotation.OriginalChargesAmount = origCharges;
        quotation.ConvertedChargesAmount = convCharges;
        quotation.OriginalTotalAmount = origGrandTotal;
        quotation.ConvertedTotalAmount = convGrandTotal;

        // Customer-facing primary columns mirror converted amounts cleanly
        quotation.Subtotal = quotation.ConvertedSubtotal;
        quotation.DiscountAmount = quotation.ConvertedDiscountAmount;
        quotation.TaxAmount = quotation.ConvertedTaxAmount;
        quotation.ChargesAmount = quotation.ConvertedChargesAmount;
        quotation.TotalAmount = quotation.ConvertedTotalAmount;

        return null;
    }

    private static decimal CalculateDiscountAmount(decimal gross, string? discountType, decimal? discountRate, string currencyCode)
    {
        if (!discountRate.HasValue || discountRate.Value <= 0m) return 0m;

        if (string.Equals(discountType, "Percentage", StringComparison.OrdinalIgnoreCase))
        {
            var rate = Math.Min(100m, discountRate.Value);
            return CurrencyCatalog.Round(gross * (rate / 100m), currencyCode);
        }

        return Math.Min(gross, CurrencyCatalog.Round(discountRate.Value, currencyCode));
    }

    private static string ResolveQuotationCurrencyCode(Quotation q)
    {
        if (!string.IsNullOrWhiteSpace(q.CurrencyCode)) return q.CurrencyCode.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(q.Customer?.Currency)) return q.Customer.Currency.Trim().ToUpperInvariant();
        return "INR";
    }

    private static QuotationResponse MapToResponse(Quotation q)
    {
        var currencyCode = ResolveQuotationCurrencyCode(q);
        var baseCode = string.IsNullOrWhiteSpace(q.BaseCurrencyCode) ? "INR" : q.BaseCurrencyCode.Trim().ToUpperInvariant();

        return new QuotationResponse
        {
            Id = q.Id,
            TenantId = q.TenantId,
            QuoteNumber = q.QuoteNumber,
            CustomerId = q.CustomerId,
            CustomerName = q.Customer?.Name ?? string.Empty,
            CustomerCode = q.Customer?.CustomerCode,
            QuotationDate = q.QuotationDate,
            ValidUntil = q.ValidUntil,
            Reference = q.Reference,
            Status = q.Status.ToString(),
            Subtotal = q.Subtotal,
            DiscountAmount = q.DiscountAmount,
            TaxAmount = q.TaxAmount,
            ChargesAmount = q.ChargesAmount,
            TotalAmount = q.TotalAmount,
            BaseCurrencyCode = baseCode,
            CurrencyCode = currencyCode,
            CurrencySymbol = CurrencyCatalog.GetSymbol(currencyCode),
            ExchangeRate = q.ExchangeRate > 0m ? q.ExchangeRate : 1m,
            OriginalSubtotal = q.OriginalSubtotal > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? q.OriginalSubtotal : q.Subtotal,
            ConvertedSubtotal = q.ConvertedSubtotal > 0m ? q.ConvertedSubtotal : q.Subtotal,
            OriginalDiscountAmount = q.OriginalDiscountAmount,
            ConvertedDiscountAmount = q.ConvertedDiscountAmount > 0m ? q.ConvertedDiscountAmount : q.DiscountAmount,
            OriginalTaxAmount = q.OriginalTaxAmount,
            ConvertedTaxAmount = q.ConvertedTaxAmount > 0m ? q.ConvertedTaxAmount : q.TaxAmount,
            OriginalChargesAmount = q.OriginalChargesAmount,
            ConvertedChargesAmount = q.ConvertedChargesAmount > 0m ? q.ConvertedChargesAmount : q.ChargesAmount,
            OriginalTotalAmount = q.OriginalTotalAmount > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? q.OriginalTotalAmount : q.TotalAmount,
            ConvertedTotalAmount = q.ConvertedTotalAmount > 0m ? q.ConvertedTotalAmount : q.TotalAmount,
            ExchangeRateProvider = q.ExchangeRateProvider,
            ExchangeRateTimestamp = q.ExchangeRateTimestamp,
            ConvertedInvoiceId = q.ConvertedInvoiceId,
            PurchaseRequestId = q.PurchaseRequestId,
            CustomerRespondedAtUtc = q.CustomerRespondedAtUtc,
            CustomerDecision = q.CustomerDecision,
            CustomerDecisionReason = q.CustomerDecisionReason,
            ItemCount = q.Items?.Count ?? 0,
            RowVersion = Convert.ToBase64String(BitConverter.GetBytes(q.RowVersion.Ticks)),
            CreatedAtUtc = q.CreatedAtUtc,
            UpdatedAtUtc = q.UpdatedAtUtc
        };
    }

    private static QuotationDetailResponse MapToDetailResponse(Quotation q, Customer? customerOverride = null)
    {
        var customer = customerOverride ?? q.Customer;
        var currencyCode = ResolveQuotationCurrencyCode(q);
        var baseCode = string.IsNullOrWhiteSpace(q.BaseCurrencyCode) ? "INR" : q.BaseCurrencyCode.Trim().ToUpperInvariant();

        var resp = new QuotationDetailResponse
        {
            Id = q.Id,
            TenantId = q.TenantId,
            QuoteNumber = q.QuoteNumber,
            CustomerId = q.CustomerId,
            CustomerName = customer?.Name ?? string.Empty,
            CustomerCode = customer?.CustomerCode,
            CustomerEmail = customer?.Email,
            CustomerPhone = customer?.Phone,
            CustomerAddress = customer?.Address,
            QuotationDate = q.QuotationDate,
            ValidUntil = q.ValidUntil,
            Reference = q.Reference,
            Status = q.Status.ToString(),
            Subtotal = q.Subtotal,
            DiscountAmount = q.DiscountAmount,
            TaxAmount = q.TaxAmount,
            ChargesAmount = q.ChargesAmount,
            TotalAmount = q.TotalAmount,
            BaseCurrencyCode = baseCode,
            CurrencyCode = currencyCode,
            CurrencySymbol = CurrencyCatalog.GetSymbol(currencyCode),
            ExchangeRate = q.ExchangeRate > 0m ? q.ExchangeRate : 1m,
            OriginalSubtotal = q.OriginalSubtotal > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? q.OriginalSubtotal : q.Subtotal,
            ConvertedSubtotal = q.ConvertedSubtotal > 0m ? q.ConvertedSubtotal : q.Subtotal,
            OriginalDiscountAmount = q.OriginalDiscountAmount,
            ConvertedDiscountAmount = q.ConvertedDiscountAmount > 0m ? q.ConvertedDiscountAmount : q.DiscountAmount,
            OriginalTaxAmount = q.OriginalTaxAmount,
            ConvertedTaxAmount = q.ConvertedTaxAmount > 0m ? q.ConvertedTaxAmount : q.TaxAmount,
            OriginalChargesAmount = q.OriginalChargesAmount,
            ConvertedChargesAmount = q.ConvertedChargesAmount > 0m ? q.ConvertedChargesAmount : q.ChargesAmount,
            OriginalTotalAmount = q.OriginalTotalAmount > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? q.OriginalTotalAmount : q.TotalAmount,
            ConvertedTotalAmount = q.ConvertedTotalAmount > 0m ? q.ConvertedTotalAmount : q.TotalAmount,
            ExchangeRateProvider = q.ExchangeRateProvider,
            ExchangeRateTimestamp = q.ExchangeRateTimestamp,
            ConvertedInvoiceId = q.ConvertedInvoiceId,
            PurchaseRequestId = q.PurchaseRequestId,
            CustomerRespondedAtUtc = q.CustomerRespondedAtUtc,
            CustomerDecision = q.CustomerDecision,
            CustomerDecisionReason = q.CustomerDecisionReason,
            Notes = q.Notes,
            TermsAndConditions = q.TermsAndConditions,
            TemplateId = q.TemplateId,
            TemplateVersionId = q.TemplateVersionId,
            TemplateConfigJson = q.TemplateConfigJson,
            ItemCount = q.Items?.Count ?? 0,
            RowVersion = Convert.ToBase64String(BitConverter.GetBytes(q.RowVersion.Ticks)),
            CreatedAtUtc = q.CreatedAtUtc,
            UpdatedAtUtc = q.UpdatedAtUtc,
            Items = q.Items?.Select(i => new QuotationItemDto
            {
                Id = i.Id,
                ProductId = i.ProductId,
                ProductCode = i.Product?.ProductCode,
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
                OriginalUnitPrice = i.OriginalUnitPrice > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? i.OriginalUnitPrice : i.UnitPrice,
                OriginalDiscountAmount = i.OriginalDiscountAmount,
                OriginalTaxAmount = i.OriginalTaxAmount,
                OriginalTotalAmount = i.OriginalTotalAmount > 0m || string.Equals(baseCode, currencyCode, StringComparison.OrdinalIgnoreCase) ? i.OriginalTotalAmount : i.TotalAmount,
                HSNSAC = i.HSNSAC,
                BillingCycle = i.BillingCycle,
                ServicePlanId = i.ServicePlanId,
                CustomDurationDays = i.CustomDurationDays
            }).ToList() ?? new List<QuotationItemDto>(),
            Communications = q.Communications?.Select(c => new QuotationCommunicationDto
            {
                Id = c.Id,
                CommunicationType = c.CommunicationType,
                Recipient = c.Recipient,
                Subject = c.Subject,
                Message = c.Message,
                Status = c.Status,
                SentAt = c.SentAt,
                SentBy = c.SentBy
            }).ToList() ?? new List<QuotationCommunicationDto>()
        };

        return resp;
    }
}
