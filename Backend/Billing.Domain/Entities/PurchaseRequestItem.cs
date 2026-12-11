namespace Billing.Domain.Entities;

public class PurchaseRequestItem
{
    public int Id { get; set; }

    public int PurchaseRequestId { get; set; }
    public PurchaseRequest? PurchaseRequest { get; set; }

    public int TenantId { get; set; } = 1;

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public string ItemNameSnapshot { get; set; } = string.Empty;

    public string ItemType { get; set; } = "Product";

    public string? ProductCodeSnapshot { get; set; }

    public string? UnitSnapshot { get; set; }

    public string? HsnSacSnapshot { get; set; }

    public string? TaxCategorySnapshot { get; set; }

    public decimal Quantity { get; set; } = 1m;

    public int? ServicePlanId { get; set; }

    public string? BillingPlan { get; set; }

    public decimal RequestedUnitPriceSnapshot { get; set; }

    public string CurrencyCode { get; set; } = "INR";

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
