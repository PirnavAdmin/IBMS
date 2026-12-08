namespace Billing.Domain.Entities;

public class ServicePricingPlan
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public int ServiceId { get; set; }
    public Product? Service { get; set; }

    public string BillingCycle { get; set; } = string.Empty;

    public decimal Price { get; set; } = 0.00m;

    public string CurrencyCode { get; set; } = "INR";

    public int? TaxRateId { get; set; }
    public TaxRate? TaxRate { get; set; }

    public string? TaxCategory { get; set; }

    public string Status { get; set; } = "Active";

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }
}
