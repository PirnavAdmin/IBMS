using Billing.Domain.Enums;

namespace Billing.Domain.Entities;

public class Quotation
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public string QuoteNumber { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public DateTime QuotationDate { get; set; } = DateTime.UtcNow;

    public DateTime ValidUntil { get; set; }

    public string? Reference { get; set; }

    public QuotationStatus Status { get; set; } = QuotationStatus.Draft;

    public decimal Subtotal { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal TaxAmount { get; set; }

    public decimal ChargesAmount { get; set; }

    public decimal TotalAmount { get; set; }

    public string BaseCurrencyCode { get; set; } = "INR";

    public string CurrencyCode { get; set; } = "INR";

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

    public string? Notes { get; set; }

    public string? TermsAndConditions { get; set; }

    public int? ConvertedInvoiceId { get; set; }

    public string? PublicActionToken { get; set; }

    public DateTime? CustomerRespondedAtUtc { get; set; }

    public string? CustomerDecision { get; set; }

    public string? CustomerDecisionReason { get; set; }

    public int? PurchaseRequestId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    public DateTime RowVersion { get; set; } = DateTime.UtcNow;

    public int? TemplateId { get; set; }

    public int? TemplateVersionId { get; set; }

    public string? TemplateConfigJson { get; set; }

    public ICollection<QuotationItem> Items { get; set; } = new List<QuotationItem>();

    public ICollection<QuotationCommunication> Communications { get; set; } = new List<QuotationCommunication>();
}
