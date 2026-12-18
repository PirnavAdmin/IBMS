namespace Billing.Domain.Entities;

public class SubscriptionTriggerEvent
{
    public long Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public string EventId { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Unique per-tenant idempotency key preventing duplicate event generation on retries or repeated scheduler runs.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// Event types: PaymentReceived, ReadyForActivation, SubscriptionActivated,
    /// SubscriptionExpiryReminder, SubscriptionExpired, SubscriptionRenewed,
    /// SubscriptionSuspended, SubscriptionCancelled.
    /// </summary>
    public string EventType { get; set; } = string.Empty;

    public int SubscriptionId { get; set; }
    public SoftwareSubscription? Subscription { get; set; }

    public int CustomerId { get; set; }
    public int ProductId { get; set; }
    public int? InvoiceId { get; set; }

    public string SoftwareProductName { get; set; } = string.Empty;
    public string SubscriptionStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;

    public DateTime EventDateUtc { get; set; } = DateTime.UtcNow;
    public DateTime SubscriptionExpiryDateUtc { get; set; }

    public int? ReminderDaysBeforeExpiry { get; set; }

    public string PayloadJson { get; set; } = "{}";

    /// <summary>
    /// Overall event delivery status: Pending, Delivered, Failed, Skipped.
    /// </summary>
    public string DeliveryStatus { get; set; } = "Pending";

    /// <summary>
    /// Email delivery status: Pending, Sent, Failed, Skipped.
    /// </summary>
    public string EmailDeliveryStatus { get; set; } = "Skipped";

    public int RetryCount { get; set; } = 0;
    public DateTime? NextRetryAtUtc { get; set; }
    public string? LockedByInstance { get; set; }
    public DateTime? LockedUntilUtc { get; set; }
    public string? LastError { get; set; }
    public long? OutboxMessageId { get; set; }

    public DateTime? DeliveredAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
