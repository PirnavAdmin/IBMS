namespace Billing.Domain.Entities;

public class SoftwareSubscription
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public string SubscriptionCode { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public int? LatestInvoiceId { get; set; }
    public Invoice? LatestInvoice { get; set; }

    public int? LastPaymentId { get; set; }

    public DateTime StartDateUtc { get; set; } = DateTime.UtcNow;

    public DateTime ExpiryDateUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Lifecycle status: PendingPayment, ReadyForActivation, Active, Expired, Suspended, Cancelled.
    /// </summary>
    public string SubscriptionStatus { get; set; } = "PendingPayment";

    /// <summary>
    /// Payment status: Pending, Paid, Failed, PartiallyPaid.
    /// </summary>
    public string PaymentStatus { get; set; } = "Pending";

    /// <summary>
    /// External software access status: Inactive, ActivationPending, Active, ActivationFailed, DeactivationPending, Deactivated.
    /// </summary>
    public string AccessStatus { get; set; } = "Inactive";

    public int? ExternalApplicationId { get; set; }
    public string? ExternalReference { get; set; }
    public DateTime? AccessConfirmedAtUtc { get; set; }
    public DateTime? DeactivatedAtUtc { get; set; }
    public string? AccessNotes { get; set; }

    /// <summary>
    /// Billing cycle / duration: Weekly, Monthly, Quarterly, Half-Yearly, Yearly, Custom.
    /// </summary>
    public string BillingCycle { get; set; } = "Monthly";

    public int? DurationDays { get; set; }

    public bool AutoActivateOnPayment { get; set; } = false;

    public bool AutoRenew { get; set; } = false;

    public string? Notes { get; set; }

    public DateTime? ActivatedAtUtc { get; set; }
    public DateTime? RenewedAtUtc { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public DateTime? ExpiredAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }

    public DateTime RowVersion { get; set; } = DateTime.UtcNow;

    public ICollection<SubscriptionHistory> History { get; set; } = new List<SubscriptionHistory>();
    public ICollection<SubscriptionTriggerEvent> TriggerEvents { get; set; } = new List<SubscriptionTriggerEvent>();
}
