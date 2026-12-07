namespace Billing.Domain.Entities;

/// <summary>
/// Stores independent per-tenant template selections for Invoices and Quotations.
/// Keeps the original protected system default invoice template untouched until the tenant
/// explicitly chooses a different template, and allows reverting back to default anytime.
/// </summary>
public class TenantDocumentPreference
{
    public int Id { get; set; }

    public int TenantId { get; set; }
    public Tenant? Tenant { get; set; }

    public int? InvoiceTemplateId { get; set; }

    /// <summary>
    /// When true (the initial state for all tenants), official invoices continue using the
    /// tenant's protected default invoice template with its original preserved appearance.
    /// </summary>
    public bool InvoiceUseProtectedDefault { get; set; } = true;

    public int? QuotationTemplateId { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public string? UpdatedBy { get; set; }
}
