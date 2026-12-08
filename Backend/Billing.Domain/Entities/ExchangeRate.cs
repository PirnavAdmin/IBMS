namespace Billing.Domain.Entities;

public class ExchangeRate
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public string BaseCurrency { get; set; } = "INR";

    public string TargetCurrency { get; set; } = "INR";

    public decimal Rate { get; set; }

    public string Provider { get; set; } = string.Empty;

    public DateTime RetrievedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime LastUpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
