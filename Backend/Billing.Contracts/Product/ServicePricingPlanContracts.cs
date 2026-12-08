namespace Billing.Contracts;

public class ServicePricingPlanDto
{
    public int Id { get; set; }
    public int ServiceId { get; set; }
    public string BillingCycle { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string CurrencyCode { get; set; } = "INR";
    public int? TaxRateId { get; set; }
    public string? TaxCategory { get; set; }
    public string Status { get; set; } = "Active";
}

public class ServicePricingPlanRequest
{
    public string BillingCycle { get; set; } = string.Empty;
    public decimal? Price { get; set; }
    public string? CurrencyCode { get; set; }
    public int? TaxRateId { get; set; }
    public string? TaxCategory { get; set; }
    public string? Status { get; set; }
}
