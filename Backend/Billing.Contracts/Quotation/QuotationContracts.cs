using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts.Quotation;

public class CreateQuotationItemRequest
{
    public int? ProductId { get; set; }

    [Required(ErrorMessage = "Item description is required.")]
    [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
    public string Description { get; set; } = string.Empty;

    [Range(0.0001, 1000000, ErrorMessage = "Quantity must be greater than zero.")]
    public decimal Quantity { get; set; } = 1m;

    [Range(0, 1000000000, ErrorMessage = "UnitPrice must be non-negative.")]
    public decimal UnitPrice { get; set; }

    public string? DiscountType { get; set; } // "Percentage" or "Fixed"

    [Range(0, 1000000000, ErrorMessage = "Discount rate must be non-negative.")]
    public decimal? DiscountRate { get; set; }

    public string? TaxType { get; set; }

    [Range(0, 100, ErrorMessage = "Tax rate percent must be between 0 and 100.")]
    public decimal? TaxRate { get; set; }

    public string? HSNSAC { get; set; }

    public string? BillingCycle { get; set; }

    public int? ServicePlanId { get; set; }

    [Range(1, 36500, ErrorMessage = "Custom duration in days must be between 1 and 36500.")]
    public int? CustomDurationDays { get; set; }
}

public class CreateQuotationRequest : IValidatableObject
{
    public string? QuoteNumber { get; set; }

    [Required(ErrorMessage = "CustomerId is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "Valid CustomerId is required.")]
    public int CustomerId { get; set; }

    public DateTime? QuotationDate { get; set; }

    [Required(ErrorMessage = "ValidUntil date is required.")]
    public DateTime ValidUntil { get; set; }

    [StringLength(128, ErrorMessage = "Reference cannot exceed 128 characters.")]
    public string? Reference { get; set; }

    [StringLength(2000, ErrorMessage = "Notes cannot exceed 2000 characters.")]
    public string? Notes { get; set; }

    [StringLength(4000, ErrorMessage = "Terms and conditions cannot exceed 4000 characters.")]
    public string? TermsAndConditions { get; set; }

    [Range(0, 1000000000, ErrorMessage = "ChargesAmount must be non-negative.")]
    public decimal? ChargesAmount { get; set; }

    [StringLength(10, ErrorMessage = "Currency code cannot exceed 10 characters.")]
    public string? CurrencyCode { get; set; }

    [StringLength(10, ErrorMessage = "Pricing currency code cannot exceed 10 characters.")]
    public string? PricingCurrencyCode { get; set; }

    public int? PurchaseRequestId { get; set; }

    [Required(ErrorMessage = "At least one item is required.")]
    [MinLength(1, ErrorMessage = "At least one item is required in the quotation.")]
    public List<CreateQuotationItemRequest> Items { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var quotationDate = (QuotationDate ?? DateTime.UtcNow).Date;
        if (ValidUntil.Date < quotationDate)
        {
            yield return new ValidationResult(
                "Valid Until date must be greater than or equal to the Quotation Date.",
                new[] { nameof(ValidUntil) });
        }
    }
}

public class UpdateQuotationRequest : IValidatableObject
{
    [Required(ErrorMessage = "CustomerId is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "Valid CustomerId is required.")]
    public int CustomerId { get; set; }

    [Required(ErrorMessage = "QuotationDate is required.")]
    public DateTime QuotationDate { get; set; }

    [Required(ErrorMessage = "ValidUntil date is required.")]
    public DateTime ValidUntil { get; set; }

    [StringLength(128, ErrorMessage = "Reference cannot exceed 128 characters.")]
    public string? Reference { get; set; }

    [StringLength(2000, ErrorMessage = "Notes cannot exceed 2000 characters.")]
    public string? Notes { get; set; }

    [StringLength(4000, ErrorMessage = "Terms and conditions cannot exceed 4000 characters.")]
    public string? TermsAndConditions { get; set; }

    [Range(0, 1000000000, ErrorMessage = "ChargesAmount must be non-negative.")]
    public decimal? ChargesAmount { get; set; }

    [StringLength(10, ErrorMessage = "Currency code cannot exceed 10 characters.")]
    public string? CurrencyCode { get; set; }

    [StringLength(10, ErrorMessage = "Pricing currency code cannot exceed 10 characters.")]
    public string? PricingCurrencyCode { get; set; }

    public int? PurchaseRequestId { get; set; }

    [Required(ErrorMessage = "At least one item is required.")]
    [MinLength(1, ErrorMessage = "At least one item is required in the quotation.")]
    public List<CreateQuotationItemRequest> Items { get; set; } = new();

    public string? RowVersion { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ValidUntil.Date < QuotationDate.Date)
        {
            yield return new ValidationResult(
                "Valid Until date must be greater than or equal to the Quotation Date.",
                new[] { nameof(ValidUntil) });
        }
    }
}

public class QuotationItemDto
{
    public int Id { get; set; }
    public int? ProductId { get; set; }
    public string? ProductCode { get; set; }
    public string? ProductName { get; set; }
    public string? ProductType { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string? DiscountType { get; set; }
    public decimal? DiscountRate { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? TaxType { get; set; }
    public decimal? TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal OriginalUnitPrice { get; set; }
    public decimal OriginalDiscountAmount { get; set; }
    public decimal OriginalTaxAmount { get; set; }
    public decimal OriginalTotalAmount { get; set; }
    public string? HSNSAC { get; set; }

    public string? BillingCycle { get; set; }

    public int? ServicePlanId { get; set; }

    [Range(1, 36500, ErrorMessage = "Custom duration in days must be between 1 and 36500.")]
    public int? CustomDurationDays { get; set; }
}

public class QuotationCommunicationDto
{
    public int Id { get; set; }
    public string CommunicationType { get; set; } = string.Empty;
    public string Recipient { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
    public string SentBy { get; set; } = string.Empty;
}

public class QuotationResponse
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string QuoteNumber { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerCode { get; set; }
    public DateTime QuotationDate { get; set; }
    public DateTime ValidUntil { get; set; }
    public string? Reference { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ChargesAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string BaseCurrencyCode { get; set; } = "INR";
    public string CurrencyCode { get; set; } = "INR";
    public string CurrencySymbol { get; set; } = "₹";
    public decimal ExchangeRate { get; set; } = 1m;
    public decimal OriginalSubtotal { get; set; }
    public decimal ConvertedSubtotal { get; set; }
    public decimal OriginalDiscountAmount { get; set; }
    public decimal ConvertedDiscountAmount { get; set; }
    public decimal OriginalTaxAmount { get; set; }
    public decimal ConvertedTaxAmount { get; set; }
    public decimal OriginalChargesAmount { get; set; }
    public decimal ConvertedChargesAmount { get; set; }
    public decimal OriginalTotalAmount { get; set; }
    public decimal ConvertedTotalAmount { get; set; }
    public string? ExchangeRateProvider { get; set; }
    public DateTime? ExchangeRateTimestamp { get; set; }
    public int? ConvertedInvoiceId { get; set; }
    public int? PurchaseRequestId { get; set; }
    public DateTime? CustomerRespondedAtUtc { get; set; }
    public string? CustomerDecision { get; set; }
    public string? CustomerDecisionReason { get; set; }
    public int ItemCount { get; set; }
    public string? RowVersion { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
}

public class QuotationDetailResponse : QuotationResponse
{
    public string? CustomerEmail { get; set; }
    public string? CustomerPhone { get; set; }
    public string? CustomerAddress { get; set; }
    public string? Notes { get; set; }
    public string? TermsAndConditions { get; set; }
    public int? TemplateId { get; set; }
    public int? TemplateVersionId { get; set; }
    public string? TemplateConfigJson { get; set; }
    public List<QuotationItemDto> Items { get; set; } = new();
    public List<QuotationCommunicationDto> Communications { get; set; } = new();
}

public class QuotationListFilterRequest
{
    public string? Search { get; set; }
    public string? Status { get; set; }
    public int? CustomerId { get; set; }
    public bool ExcludeDrafts { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public string? Validity { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string? SortBy { get; set; } = "QuotationDate";
    public string? SortOrder { get; set; } = "desc";
}

public class QuotationPublicDecisionResult
{
    public bool IsAlreadyRecorded { get; set; }
    public string? ExistingDecision { get; set; }
    public DateTime? RespondedAtUtc { get; set; }
    public string Decision { get; set; } = string.Empty; // "Approved" or "Declined"
    public string QuoteNumber { get; set; } = string.Empty;
    public DateTime? QuotationDate { get; set; }
    public DateTime? ValidUntil { get; set; }
    public string BaseCurrencyCode { get; set; } = "INR";
    public string Currency { get; set; } = "INR";
    public string CurrencySymbol { get; set; } = "₹";
    public decimal ExchangeRate { get; set; } = 1m;
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ChargesAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string? Message { get; set; }
    public List<QuotationItemDto> Items { get; set; } = new();
}

public class AuthenticatedCustomerDecisionRequest
{
    [Required(ErrorMessage = "Decision action is required.")]
    public string Action { get; set; } = string.Empty; // "Approve" or "Decline"

    [StringLength(1000, ErrorMessage = "Reason cannot exceed 1000 characters.")]
    public string? Reason { get; set; }
}
