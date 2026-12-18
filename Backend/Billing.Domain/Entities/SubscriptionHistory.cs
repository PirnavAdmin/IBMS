namespace Billing.Domain.Entities;

public class SubscriptionHistory
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public int SubscriptionId { get; set; }
    public SoftwareSubscription? Subscription { get; set; }

    public int? InvoiceId { get; set; }
    public int? PaymentId { get; set; }

    /// <summary>
    /// Action: Created, PaymentReceived, ReadyForActivation, Activated, Renewed, Expired, Suspended, Cancelled, PaymentFailed.
    /// </summary>
    public string Action { get; set; } = string.Empty;

    public string? PreviousStatus { get; set; }
    public string NewStatus { get; set; } = string.Empty;

    public DateTime? PeriodStartUtc { get; set; }
    public DateTime? PeriodEndUtc { get; set; }

    public DateTime? PreviousExpiryDateUtc { get; set; }
    public DateTime? NewExpiryDateUtc { get; set; }

    public string? Notes { get; set; }
    public string? PerformedBy { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
