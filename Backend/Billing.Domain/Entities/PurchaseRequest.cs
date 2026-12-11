using Billing.Domain.Enums;

namespace Billing.Domain.Entities;

public class PurchaseRequest
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public string RequestNumber { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int RequestedByUserId { get; set; }
    public User? RequestedByUser { get; set; }

    public PurchaseRequestStatus Status { get; set; } = PurchaseRequestStatus.Pending;

    public string? CustomerMessage { get; set; }

    public string? TenantResponseReason { get; set; }

    public int? QuotationId { get; set; }
    public Quotation? Quotation { get; set; }

    public string? QuotationNumberSnapshot { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    public DateTime? ReviewedAtUtc { get; set; }

    public DateTime? QuotedAtUtc { get; set; }

    public DateTime RowVersion { get; set; } = DateTime.UtcNow;

    public ICollection<PurchaseRequestItem> Items { get; set; } = new List<PurchaseRequestItem>();
}
