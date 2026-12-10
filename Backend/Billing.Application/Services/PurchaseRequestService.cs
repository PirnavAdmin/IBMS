using System.Text.RegularExpressions;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Notification;
using Billing.Contracts.PurchaseRequest;
using Billing.Domain.Entities;
using Billing.Domain.Enums;

namespace Billing.Application.Services;

public class PurchaseRequestService : IPurchaseRequestService
{
    private readonly IPurchaseRequestRepository _purchaseRequestRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly IProductRepository _productRepository;
    private readonly ITaxRepository? _taxRepository;
    private readonly IAuditLogRepository? _auditLogRepository;
    private readonly IInAppNotificationService? _inAppNotificationService;

    public PurchaseRequestService(
        IPurchaseRequestRepository purchaseRequestRepository,
        ICustomerRepository customerRepository,
        IProductRepository productRepository,
        ITaxRepository? taxRepository = null,
        IAuditLogRepository? auditLogRepository = null,
        IInAppNotificationService? inAppNotificationService = null)
    {
        _purchaseRequestRepository = purchaseRequestRepository;
        _customerRepository = customerRepository;
        _productRepository = productRepository;
        _taxRepository = taxRepository;
        _auditLogRepository = auditLogRepository;
        _inAppNotificationService = inAppNotificationService;
    }

    public async Task<ApiResponse<PurchaseRequestDto>> CreateCustomerRequestAsync(
        CreatePurchaseRequest request,
        int tenantId,
        int customerId,
        int userId)
    {
        if (tenantId <= 0)
            return ApiResponse<PurchaseRequestDto>.Fail("Invalid organization context.");

        if (customerId <= 0 || userId <= 0)
            return ApiResponse<PurchaseRequestDto>.Fail("Your account is not linked to an active customer profile for this organization.");

        if (request == null)
            return ApiResponse<PurchaseRequestDto>.Fail("Purchase request payload is required.");

        var customer = await _customerRepository.GetByIdAsync(customerId, tenantId);
        if (customer == null || !string.Equals(customer.Status, "Active", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<PurchaseRequestDto>.Fail("Customer profile is not active or does not belong to this organization.");

        var normalizedInputs = new List<CreatePurchaseRequestItemInput>();
        if (request.Items != null && request.Items.Count > 0)
        {
            normalizedInputs.AddRange(request.Items);
        }
        else if (request.ProductId.HasValue && request.ProductId.Value > 0)
        {
            normalizedInputs.Add(new CreatePurchaseRequestItemInput
            {
                ProductId = request.ProductId.Value,
                Quantity = request.Quantity ?? 1m,
                ServicePlanId = request.ServicePlanId,
                BillingPlan = request.BillingPlan
            });
        }

        if (normalizedInputs.Count == 0)
            return ApiResponse<PurchaseRequestDto>.Fail("Please select a product or service to request.");

        var itemEntities = new List<PurchaseRequestItem>();
        foreach (var itemInput in normalizedInputs)
        {
            if (itemInput.ProductId <= 0)
                return ApiResponse<PurchaseRequestDto>.Fail("Each item must specify a valid product or service.");

            if (itemInput.Quantity <= 0m)
                return ApiResponse<PurchaseRequestDto>.Fail("Quantity must be greater than zero.");

            var product = await _productRepository.GetByIdAsync(itemInput.ProductId, tenantId);
            if (product == null || product.TenantId != tenantId)
                return ApiResponse<PurchaseRequestDto>.Fail($"Selected product or service (ID {itemInput.ProductId}) was not found.");

            if (!product.IsActive || !product.IsVisibleToCustomers)
                return ApiResponse<PurchaseRequestDto>.Fail($"'{product.Name}' is currently not available for customer purchase requests.");

            decimal unitPriceSnapshot = product.Price;
            string currencySnapshot = string.IsNullOrWhiteSpace(product.Currency) ? "INR" : product.Currency.Trim().ToUpperInvariant();
            int? resolvedPlanId = null;
            string? resolvedBillingPlan = null;

            if (string.Equals(product.Type, "Service", StringComparison.OrdinalIgnoreCase))
            {
                var activePlans = (product.PricingPlans ?? Enumerable.Empty<ServicePricingPlan>())
                    .Where(p => string.Equals(p.Status, "Active", StringComparison.OrdinalIgnoreCase) && p.Price > 0m)
                    .ToList();

                if (activePlans.Count > 0)
                {
                    ServicePricingPlan? matchedPlan = null;
                    if (itemInput.ServicePlanId.HasValue && itemInput.ServicePlanId.Value > 0)
                    {
                        matchedPlan = activePlans.FirstOrDefault(p => p.Id == itemInput.ServicePlanId.Value);
                    }
                    else if (!string.IsNullOrWhiteSpace(itemInput.BillingPlan))
                    {
                        var normCycle = NormalizeBillingCycle(itemInput.BillingPlan);
                        matchedPlan = activePlans.FirstOrDefault(p =>
                            string.Equals(NormalizeBillingCycle(p.BillingCycle), normCycle, StringComparison.OrdinalIgnoreCase));
                    }

                    if (matchedPlan == null)
                        return ApiResponse<PurchaseRequestDto>.Fail($"Please select a valid active billing plan for service '{product.Name}'.");

                    resolvedPlanId = matchedPlan.Id;
                    resolvedBillingPlan = matchedPlan.BillingCycle;
                    unitPriceSnapshot = matchedPlan.Price;
                    currencySnapshot = string.IsNullOrWhiteSpace(matchedPlan.CurrencyCode)
                        ? currencySnapshot
                        : matchedPlan.CurrencyCode.Trim().ToUpperInvariant();
                }
                else
                {
                    resolvedBillingPlan = string.IsNullOrWhiteSpace(itemInput.BillingPlan) ? null : NormalizeBillingCycle(itemInput.BillingPlan);
                }
            }

            itemEntities.Add(new PurchaseRequestItem
            {
                TenantId = tenantId,
                ProductId = product.Id,
                ItemNameSnapshot = product.Name,
                ItemType = string.IsNullOrWhiteSpace(product.Type) ? "Product" : product.Type.Trim(),
                ProductCodeSnapshot = product.ProductCode,
                UnitSnapshot = product.Unit,
                HsnSacSnapshot = product.HsnSacCode,
                TaxCategorySnapshot = product.TaxCategory,
                Quantity = Math.Round(itemInput.Quantity, 4, MidpointRounding.AwayFromZero),
                ServicePlanId = resolvedPlanId,
                BillingPlan = resolvedBillingPlan,
                RequestedUnitPriceSnapshot = Math.Round(unitPriceSnapshot, 2, MidpointRounding.AwayFromZero),
                CurrencyCode = currencySnapshot,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        var requestNumber = await _purchaseRequestRepository.GetNextRequestNumberAsync(tenantId);
        var now = DateTime.UtcNow;

        var entity = new PurchaseRequest
        {
            TenantId = tenantId,
            RequestNumber = requestNumber,
            CustomerId = customer.Id,
            RequestedByUserId = userId,
            Status = PurchaseRequestStatus.Pending,
            CustomerMessage = string.IsNullOrWhiteSpace(request.CustomerMessage) ? null : request.CustomerMessage.Trim(),
            CreatedAtUtc = now,
            RowVersion = now,
            Items = itemEntities
        };

        var saved = await _purchaseRequestRepository.AddAsync(entity);
        var hydrated = await _purchaseRequestRepository.GetByIdAsync(saved.Id, tenantId) ?? saved;

        if (_auditLogRepository != null)
        {
            try
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    CustomerId = customer.Id,
                    EntityName = "PurchaseRequest",
                    EntityId = hydrated.Id.ToString(),
                    Action = "Created",
                    UserName = customer.Name,
                    Changes = $"Purchase request {hydrated.RequestNumber} submitted by {customer.Name} for {itemEntities.First().ItemNameSnapshot} (Qty: {itemEntities.First().Quantity:0.##}).",
                    Timestamp = now
                });
            }
            catch { }
        }

        if (_inAppNotificationService != null)
        {
            try
            {
                var firstItem = itemEntities.First();
                await _inAppNotificationService.PublishTenantNotificationAsync(new PublishTenantNotificationCommand
                {
                    TenantId = tenantId,
                    EventType = "PurchaseRequestSubmitted",
                    EventDeduplicationId = $"purchase-request-{hydrated.Id}-created",
                    Title = $"New Purchase Request {hydrated.RequestNumber}",
                    Message = $"{customer.Name} requested {firstItem.Quantity:0.##} x {firstItem.ItemNameSnapshot}.",
                    ActionModule = "products",
                    ActionEntityId = hydrated.Id.ToString()
                });
            }
            catch { }
        }

        return ApiResponse<PurchaseRequestDto>.Ok(MapToDto(hydrated), $"Purchase request {hydrated.RequestNumber} submitted successfully.");
    }

    public async Task<ApiResponse<PagedResult<PurchaseRequestDto>>> GetCustomerRequestsAsync(
        PurchaseRequestQueryParameters query,
        int tenantId,
        int customerId)
    {
        if (tenantId <= 0 || customerId <= 0)
            return ApiResponse<PagedResult<PurchaseRequestDto>>.Ok(new PagedResult<PurchaseRequestDto>(new List<PurchaseRequestDto>(), 0, 1, query?.PageSize ?? 10));

        query ??= new PurchaseRequestQueryParameters();
        var (items, totalCount) = await _purchaseRequestRepository.GetPagedListAsync(tenantId, query, customerId);
        var dtos = items.Select(MapToDto).ToList();
        return ApiResponse<PagedResult<PurchaseRequestDto>>.Ok(new PagedResult<PurchaseRequestDto>(dtos, totalCount, query.PageNumber, query.PageSize));
    }

    public async Task<ApiResponse<PurchaseRequestDto>> GetCustomerRequestByIdAsync(int id, int tenantId, int customerId)
    {
        if (tenantId <= 0 || customerId <= 0)
            return ApiResponse<PurchaseRequestDto>.Fail("Purchase request not found.");

        var pr = await _purchaseRequestRepository.GetByIdAsync(id, tenantId);
        if (pr == null || pr.CustomerId != customerId)
            return ApiResponse<PurchaseRequestDto>.Fail("Purchase request not found.");

        return ApiResponse<PurchaseRequestDto>.Ok(MapToDto(pr));
    }

    public async Task<ApiResponse<PurchaseRequestDto>> CancelCustomerRequestAsync(int id, int tenantId, int customerId, int userId)
    {
        if (tenantId <= 0 || customerId <= 0)
            return ApiResponse<PurchaseRequestDto>.Fail("Unauthorized purchase request operation.");

        var pr = await _purchaseRequestRepository.GetByIdForUpdateAsync(id, tenantId);
        if (pr == null || pr.CustomerId != customerId)
            return ApiResponse<PurchaseRequestDto>.Fail("Purchase request not found.");

        if (pr.QuotationId.HasValue || pr.Status == PurchaseRequestStatus.Quoted)
            return ApiResponse<PurchaseRequestDto>.Fail("Cannot cancel a request that has already been converted into a quotation.");

        if (pr.Status != PurchaseRequestStatus.Pending && pr.Status != PurchaseRequestStatus.UnderReview)
            return ApiResponse<PurchaseRequestDto>.Fail($"Purchase request in status '{pr.Status}' cannot be cancelled.");

        pr.Status = PurchaseRequestStatus.Cancelled;
        pr.UpdatedAtUtc = DateTime.UtcNow;
        await _purchaseRequestRepository.UpdateAsync(pr);

        if (_auditLogRepository != null)
        {
            try
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    CustomerId = customerId,
                    EntityName = "PurchaseRequest",
                    EntityId = pr.Id.ToString(),
                    Action = "Cancelled",
                    UserName = pr.Customer?.Name ?? $"User:{userId}",
                    Changes = $"Purchase request {pr.RequestNumber} was cancelled by customer.",
                    Timestamp = DateTime.UtcNow
                });
            }
            catch { }
        }

        var reloaded = await _purchaseRequestRepository.GetByIdAsync(pr.Id, tenantId) ?? pr;
        return ApiResponse<PurchaseRequestDto>.Ok(MapToDto(reloaded), "Purchase request cancelled successfully.");
    }

    public async Task<ApiResponse<PagedResult<PurchaseRequestDto>>> GetTenantRequestsAsync(
        PurchaseRequestQueryParameters query,
        int tenantId)
    {
        if (tenantId <= 0)
            return ApiResponse<PagedResult<PurchaseRequestDto>>.Fail("Invalid tenant identifier.");

        query ??= new PurchaseRequestQueryParameters();
        var (items, totalCount) = await _purchaseRequestRepository.GetPagedListAsync(tenantId, query);
        var dtos = items.Select(MapToDto).ToList();
        return ApiResponse<PagedResult<PurchaseRequestDto>>.Ok(new PagedResult<PurchaseRequestDto>(dtos, totalCount, query.PageNumber, query.PageSize));
    }

    public async Task<ApiResponse<PurchaseRequestDto>> GetTenantRequestByIdAsync(int id, int tenantId)
    {
        if (tenantId <= 0)
            return ApiResponse<PurchaseRequestDto>.Fail("Invalid tenant identifier.");

        var pr = await _purchaseRequestRepository.GetByIdAsync(id, tenantId);
        if (pr == null)
            return ApiResponse<PurchaseRequestDto>.Fail("Purchase request not found.");

        return ApiResponse<PurchaseRequestDto>.Ok(MapToDto(pr));
    }

    public async Task<ApiResponse<int>> GetPendingCountAsync(int tenantId)
    {
        if (tenantId <= 0)
            return ApiResponse<int>.Ok(0);

        var count = await _purchaseRequestRepository.GetPendingCountAsync(tenantId);
        return ApiResponse<int>.Ok(count);
    }

    public async Task<ApiResponse<PurchaseRequestDto>> MarkUnderReviewAsync(int id, int tenantId, string? userName = null)
    {
        var pr = await _purchaseRequestRepository.GetByIdForUpdateAsync(id, tenantId);
        if (pr == null)
            return ApiResponse<PurchaseRequestDto>.Fail("Purchase request not found.");

        if (pr.Status == PurchaseRequestStatus.Quoted || pr.Status == PurchaseRequestStatus.Rejected || pr.Status == PurchaseRequestStatus.Cancelled)
            return ApiResponse<PurchaseRequestDto>.Fail($"Purchase request in status '{pr.Status}' cannot be marked Under Review.");

        pr.Status = PurchaseRequestStatus.UnderReview;
        pr.ReviewedAtUtc ??= DateTime.UtcNow;
        pr.UpdatedAtUtc = DateTime.UtcNow;
        await _purchaseRequestRepository.UpdateAsync(pr);

        if (_auditLogRepository != null)
        {
            try
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    CustomerId = pr.CustomerId,
                    EntityName = "PurchaseRequest",
                    EntityId = pr.Id.ToString(),
                    Action = "UnderReview",
                    UserName = userName ?? "Tenant Staff",
                    Changes = $"Purchase request {pr.RequestNumber} marked Under Review.",
                    Timestamp = DateTime.UtcNow
                });
            }
            catch { }
        }

        var reloaded = await _purchaseRequestRepository.GetByIdAsync(pr.Id, tenantId) ?? pr;
        return ApiResponse<PurchaseRequestDto>.Ok(MapToDto(reloaded), "Purchase request marked Under Review.");
    }

    public async Task<ApiResponse<PurchaseRequestDto>> RejectRequestAsync(int id, int tenantId, string reason, string? userName = null)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3)
            return ApiResponse<PurchaseRequestDto>.Fail("A rejection reason of at least 3 characters is required.");

        var pr = await _purchaseRequestRepository.GetByIdForUpdateAsync(id, tenantId);
        if (pr == null)
            return ApiResponse<PurchaseRequestDto>.Fail("Purchase request not found.");

        if (pr.QuotationId.HasValue || pr.Status == PurchaseRequestStatus.Quoted)
            return ApiResponse<PurchaseRequestDto>.Fail("Cannot reject a request that already has a generated quotation.");

        if (pr.Status == PurchaseRequestStatus.Cancelled)
            return ApiResponse<PurchaseRequestDto>.Fail("Cannot reject a cancelled purchase request.");

        pr.Status = PurchaseRequestStatus.Rejected;
        pr.TenantResponseReason = reason.Trim();
        pr.ReviewedAtUtc = DateTime.UtcNow;
        pr.UpdatedAtUtc = DateTime.UtcNow;
        await _purchaseRequestRepository.UpdateAsync(pr);

        if (_auditLogRepository != null)
        {
            try
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    CustomerId = pr.CustomerId,
                    EntityName = "PurchaseRequest",
                    EntityId = pr.Id.ToString(),
                    Action = "Rejected",
                    UserName = userName ?? "Tenant Staff",
                    Changes = $"Purchase request {pr.RequestNumber} rejected. Reason: {pr.TenantResponseReason}",
                    Timestamp = DateTime.UtcNow
                });
            }
            catch { }
        }

        var reloaded = await _purchaseRequestRepository.GetByIdAsync(pr.Id, tenantId) ?? pr;
        return ApiResponse<PurchaseRequestDto>.Ok(MapToDto(reloaded), "Purchase request rejected.");
    }

    public async Task<ApiResponse<PurchaseRequestQuotationPrefillDto>> GetQuotationPrefillAsync(int id, int tenantId)
    {
        if (tenantId <= 0)
            return ApiResponse<PurchaseRequestQuotationPrefillDto>.Fail("Invalid tenant context.");

        var pr = await _purchaseRequestRepository.GetByIdAsync(id, tenantId);
        if (pr == null)
            return ApiResponse<PurchaseRequestQuotationPrefillDto>.Fail("Purchase request not found for current organization.");

        if (pr.QuotationId.HasValue || pr.Status == PurchaseRequestStatus.Quoted)
            return ApiResponse<PurchaseRequestQuotationPrefillDto>.Fail(
                $"Purchase request {pr.RequestNumber} has already been converted into quotation {pr.QuotationNumberSnapshot ?? $"#{pr.QuotationId}"}.",
                errorCode: "DUPLICATE_QUOTATION_PREVENTED");

        if (pr.Status == PurchaseRequestStatus.Rejected || pr.Status == PurchaseRequestStatus.Cancelled)
            return ApiResponse<PurchaseRequestQuotationPrefillDto>.Fail(
                $"Cannot create quotation from a purchase request with status '{pr.Status}'.",
                errorCode: "INELIGIBLE_PURCHASE_REQUEST");

        var customer = await _customerRepository.GetByIdAsync(pr.CustomerId, tenantId);
        if (customer == null)
            return ApiResponse<PurchaseRequestQuotationPrefillDto>.Fail("Customer belonging to this purchase request was not found.");

        var taxRates = _taxRepository != null ? await _taxRepository.GetRatesAsync(tenantId, status: "Active") : new List<TaxRate>();

        var prefillItems = new List<PurchaseRequestQuotationPrefillItemDto>();
        foreach (var item in pr.Items)
        {
            var product = await _productRepository.GetByIdAsync(item.ProductId, tenantId);
            if (product == null || product.TenantId != tenantId)
                return ApiResponse<PurchaseRequestQuotationPrefillDto>.Fail($"Product '{item.ItemNameSnapshot}' was not found in your catalog.");

            if (!product.IsActive)
                return ApiResponse<PurchaseRequestQuotationPrefillDto>.Fail($"Product '{product.Name}' is inactive and cannot be quoted.");

            decimal unitPrice = product.Price;
            string pricingCurrency = string.IsNullOrWhiteSpace(product.Currency) ? "INR" : product.Currency.Trim().ToUpperInvariant();
            string? billingCycle = item.BillingPlan;
            int? servicePlanId = item.ServicePlanId;
            string? taxCategory = product.TaxCategory ?? item.TaxCategorySnapshot;

            if (string.Equals(product.Type, "Service", StringComparison.OrdinalIgnoreCase))
            {
                var plans = product.PricingPlans?.Where(p => string.Equals(p.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToList()
                            ?? new List<ServicePricingPlan>();
                var plan = (servicePlanId.HasValue ? plans.FirstOrDefault(p => p.Id == servicePlanId.Value) : null)
                           ?? (!string.IsNullOrWhiteSpace(billingCycle)
                               ? plans.FirstOrDefault(p => string.Equals(NormalizeBillingCycle(p.BillingCycle), NormalizeBillingCycle(billingCycle), StringComparison.OrdinalIgnoreCase))
                               : null);

                if (plan != null)
                {
                    unitPrice = plan.Price;
                    pricingCurrency = string.IsNullOrWhiteSpace(plan.CurrencyCode) ? pricingCurrency : plan.CurrencyCode.Trim().ToUpperInvariant();
                    billingCycle = plan.BillingCycle;
                    servicePlanId = plan.Id;
                    taxCategory = plan.TaxCategory ?? taxCategory;
                }
            }

            var (resolvedTaxType, resolvedTaxRate) = ResolveTax(taxCategory, taxRates);

            prefillItems.Add(new PurchaseRequestQuotationPrefillItemDto
            {
                ProductId = product.Id,
                ProductCode = product.ProductCode,
                ProductName = product.Name,
                ProductType = product.Type,
                Description = !string.IsNullOrWhiteSpace(billingCycle)
                    ? $"{product.Name} ({FormatBillingCycle(billingCycle)} Plan)"
                    : (product.Description ?? product.Name),
                Quantity = item.Quantity,
                UnitPrice = unitPrice,
                PricingCurrencyCode = pricingCurrency,
                TaxCategory = taxCategory,
                TaxRate = resolvedTaxRate,
                TaxType = resolvedTaxType,
                HsnSac = product.HsnSacCode,
                DiscountAllowed = product.DiscountAllowed,
                DiscountPercent = product.DiscountAllowed ? (product.DiscountPercent ?? 0m) : 0m,
                ServicePlanId = servicePlanId,
                BillingCycle = billingCycle,
                Unit = product.Unit
            });
        }

        var address = string.Join(", ", new[]
        {
            customer.Address,
            customer.City,
            customer.State,
            customer.Country,
            customer.PostalCode
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

        return ApiResponse<PurchaseRequestQuotationPrefillDto>.Ok(new PurchaseRequestQuotationPrefillDto
        {
            PurchaseRequestId = pr.Id,
            RequestNumber = pr.RequestNumber,
            CustomerId = customer.Id,
            CustomerName = !string.IsNullOrWhiteSpace(customer.CompanyName) && !string.Equals(customer.CompanyName, customer.Name, StringComparison.OrdinalIgnoreCase)
                ? $"{customer.Name} ({customer.CompanyName})"
                : customer.Name,
            CustomerCode = customer.CustomerCode,
            CustomerEmail = customer.Email,
            CustomerPhone = customer.Phone,
            CustomerAddress = address,
            CustomerCurrencyCode = string.IsNullOrWhiteSpace(customer.Currency) ? "INR" : customer.Currency.Trim().ToUpperInvariant(),
            CustomerMessage = pr.CustomerMessage,
            Items = prefillItems
        });
    }

    private static PurchaseRequestDto MapToDto(PurchaseRequest pr)
    {
        var items = (pr.Items ?? Enumerable.Empty<PurchaseRequestItem>())
            .OrderBy(i => i.Id)
            .Select(i => new PurchaseRequestItemDto
            {
                Id = i.Id,
                ProductId = i.ProductId,
                ProductCode = i.ProductCodeSnapshot ?? i.Product?.ProductCode,
                ItemNameSnapshot = i.ItemNameSnapshot,
                ItemType = i.ItemType,
                UnitSnapshot = i.UnitSnapshot ?? i.Product?.Unit,
                HsnSacSnapshot = i.HsnSacSnapshot ?? i.Product?.HsnSacCode,
                TaxCategorySnapshot = i.TaxCategorySnapshot ?? i.Product?.TaxCategory,
                Quantity = i.Quantity,
                ServicePlanId = i.ServicePlanId,
                BillingPlan = i.BillingPlan,
                RequestedUnitPriceSnapshot = i.RequestedUnitPriceSnapshot,
                CurrencyCode = i.CurrencyCode,
                ImageUrl = i.Product?.ImageUrl,
                CurrentProductStatus = i.Product?.Status
            })
            .ToList();

        var primary = items.FirstOrDefault();

        return new PurchaseRequestDto
        {
            Id = pr.Id,
            TenantId = pr.TenantId,
            RequestNumber = pr.RequestNumber,
            CustomerId = pr.CustomerId,
            CustomerName = pr.Customer?.Name ?? "Customer",
            CustomerCode = pr.Customer?.CustomerCode,
            CustomerEmail = pr.Customer?.Email,
            CustomerPhone = pr.Customer?.Phone,
            CustomerCurrency = pr.Customer?.Currency,
            RequestedByUserId = pr.RequestedByUserId,
            RequestedByName = pr.RequestedByUser?.Name,
            Status = FormatStatusLabel(pr.Status),
            CustomerMessage = pr.CustomerMessage,
            TenantResponseReason = pr.TenantResponseReason,
            QuotationId = pr.QuotationId,
            QuotationNumber = pr.Quotation?.QuoteNumber ?? pr.QuotationNumberSnapshot,
            CreatedAtUtc = pr.CreatedAtUtc,
            UpdatedAtUtc = pr.UpdatedAtUtc,
            ReviewedAtUtc = pr.ReviewedAtUtc,
            QuotedAtUtc = pr.QuotedAtUtc,
            PrimaryItemName = primary?.ItemNameSnapshot ?? string.Empty,
            PrimaryItemType = primary?.ItemType ?? "Product",
            PrimaryQuantity = primary?.Quantity ?? 0m,
            PrimaryBillingPlan = primary?.BillingPlan,
            Items = items
        };
    }

    private static string FormatStatusLabel(PurchaseRequestStatus status) => status switch
    {
        PurchaseRequestStatus.UnderReview => "Under Review",
        _ => status.ToString()
    };

    private static string FormatBillingCycle(string? cycle) =>
        string.Equals(cycle, "HalfYearly", StringComparison.OrdinalIgnoreCase) ? "Half-Yearly" : (cycle ?? string.Empty);

    private static string? NormalizeBillingCycle(string? cycle)
    {
        if (string.IsNullOrWhiteSpace(cycle)) return null;
        var norm = cycle.Trim().Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();
        return norm switch
        {
            "weekly" => "Weekly",
            "monthly" => "Monthly",
            "quarterly" => "Quarterly",
            "halfyearly" => "HalfYearly",
            "yearly" => "Yearly",
            _ => null
        };
    }

    private static (string? TaxType, decimal? TaxRate) ResolveTax(string? taxCategory, List<TaxRate> rates)
    {
        if (string.IsNullOrWhiteSpace(taxCategory)) return (null, null);
        var trimmed = taxCategory.Trim();
        if (trimmed.Equals("Exempt", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("None", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("0%", StringComparison.OrdinalIgnoreCase))
        {
            return ("GST", 0m);
        }

        var exact = rates.FirstOrDefault(r => string.Equals(r.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                    ?? rates.FirstOrDefault(r => trimmed.Contains(r.Name, StringComparison.OrdinalIgnoreCase));

        if (exact != null)
        {
            return (exact.TaxType.ToString(), exact.Rate);
        }

        var match = Regex.Match(trimmed, @"(\d+(?:\.\d+)?)");
        if (match.Success && decimal.TryParse(match.Groups[1].Value, out var pct))
        {
            return ("GST", pct);
        }

        return (null, null);
    }
}
