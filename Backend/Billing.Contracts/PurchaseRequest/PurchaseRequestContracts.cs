using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts.PurchaseRequest;

public class CreatePurchaseRequestItemInput
{
    [Required(ErrorMessage = "ProductId is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "ProductId must be greater than zero.")]
    public int ProductId { get; set; }

    [Range(0.01, 1000000, ErrorMessage = "Quantity must be greater than zero.")]
    public decimal Quantity { get; set; } = 1m;

    public int? ServicePlanId { get; set; }

    [StringLength(32, ErrorMessage = "Billing plan cannot exceed 32 characters.")]
    public string? BillingPlan { get; set; }
}

public class CreatePurchaseRequest
{
    public int? ProductId { get; set; }

    public decimal? Quantity { get; set; }

    public int? ServicePlanId { get; set; }

    [StringLength(32, ErrorMessage = "Billing plan cannot exceed 32 characters.")]
    public string? BillingPlan { get; set; }

    public List<CreatePurchaseRequestItemInput>? Items { get; set; }

    [StringLength(2000, ErrorMessage = "Message cannot exceed 2000 characters.")]
    public string? CustomerMessage { get; set; }
}

public class RejectPurchaseRequestDto
{
    [Required(ErrorMessage = "A rejection reason is required.")]
    [StringLength(1000, MinimumLength = 3, ErrorMessage = "Rejection reason must be between 3 and 1000 characters.")]
    public string Reason { get; set; } = string.Empty;
}

public class UpdatePurchaseRequestStatusDto
{
    [Required]
    public string Status { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Reason { get; set; }
}

public class PurchaseRequestItemDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string? ProductCode { get; set; }
    public string ItemNameSnapshot { get; set; } = string.Empty;
    public string ItemType { get; set; } = "Product";
    public string? UnitSnapshot { get; set; }
    public string? HsnSacSnapshot { get; set; }
    public string? TaxCategorySnapshot { get; set; }
    public decimal Quantity { get; set; }
    public int? ServicePlanId { get; set; }
    public string? BillingPlan { get; set; }
    public decimal RequestedUnitPriceSnapshot { get; set; }
    public string CurrencyCode { get; set; } = "INR";
    public string? ImageUrl { get; set; }
    public string? CurrentProductStatus { get; set; }
}

public class PurchaseRequestDto
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerCode { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerPhone { get; set; }
    public string? CustomerCurrency { get; set; }
    public int RequestedByUserId { get; set; }
    public string? RequestedByName { get; set; }
    public string Status { get; set; } = "Pending";
    public string? CustomerMessage { get; set; }
    public string? TenantResponseReason { get; set; }
    public int? QuotationId { get; set; }
    public string? QuotationNumber { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public DateTime? QuotedAtUtc { get; set; }
    public string PrimaryItemName { get; set; } = string.Empty;
    public string PrimaryItemType { get; set; } = "Product";
    public decimal PrimaryQuantity { get; set; }
    public string? PrimaryBillingPlan { get; set; }
    public List<PurchaseRequestItemDto> Items { get; set; } = new();
}

public class PurchaseRequestQueryParameters
{
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string? Search { get; set; }
    public string? Status { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public string? SortBy { get; set; } = "createdAt";
    public string? SortOrder { get; set; } = "desc";
}

public class PurchaseRequestQuotationPrefillItemDto
{
    public int ProductId { get; set; }
    public string? ProductCode { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductType { get; set; } = "Product";
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string PricingCurrencyCode { get; set; } = "INR";
    public string? TaxCategory { get; set; }
    public decimal? TaxRate { get; set; }
    public string? TaxType { get; set; }
    public string? HsnSac { get; set; }
    public bool DiscountAllowed { get; set; } = true;
    public decimal? DiscountPercent { get; set; }
    public int? ServicePlanId { get; set; }
    public string? BillingCycle { get; set; }
    public string? Unit { get; set; }
}

public class PurchaseRequestQuotationPrefillDto
{
    public int PurchaseRequestId { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerCode { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerPhone { get; set; }
    public string? CustomerAddress { get; set; }
    public string CustomerCurrencyCode { get; set; } = "INR";
    public string? CustomerMessage { get; set; }
    public List<PurchaseRequestQuotationPrefillItemDto> Items { get; set; } = new();
}
