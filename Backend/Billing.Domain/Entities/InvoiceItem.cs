namespace Billing.Domain.Entities;

public class InvoiceItem
{
    public int Id { get; set; }

    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public int? ProductId { get; set; }
    public Product? Product { get; set; }

    public string Description { get; set; } = string.Empty;

    public decimal Quantity { get; set; } = 1m;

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

    public int? CustomDurationDays { get; set; }

    public int SortOrder { get; set; }
}
