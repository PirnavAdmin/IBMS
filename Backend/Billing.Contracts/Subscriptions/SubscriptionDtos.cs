using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts.Subscriptions;

public class SoftwareSubscriptionDto
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string SubscriptionCode { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerEmail { get; set; }
    public int ProductId { get; set; }
    public string SoftwareProductName { get; set; } = string.Empty;
    public string? ProductCode { get; set; }
    public int? InvoiceId { get; set; }
    public string? InvoiceNumber { get; set; }
    public int? LatestInvoiceId { get; set; }
    public string? LatestInvoiceNumber { get; set; }
    public int? LastPaymentId { get; set; }
    public DateTime StartDateUtc { get; set; }
    public DateTime ExpiryDateUtc { get; set; }
    public string SubscriptionStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string AccessStatus { get; set; } = "Inactive";
    public int? ExternalApplicationId { get; set; }
    public string? ExternalReference { get; set; }
    public DateTime? AccessConfirmedAtUtc { get; set; }
    public DateTime? DeactivatedAtUtc { get; set; }
    public string? AccessNotes { get; set; }
    public string BillingCycle { get; set; } = string.Empty;
    public int? DurationDays { get; set; }
    public bool AutoActivateOnPayment { get; set; }
    public bool AutoRenew { get; set; }
    public string? Notes { get; set; }
    public int DaysRemaining { get; set; }
    public bool IsExpiringSoon { get; set; }
    public DateTime? ActivatedAtUtc { get; set; }
    public DateTime? RenewedAtUtc { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public DateTime? ExpiredAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
}

public class SoftwareSubscriptionDetailDto : SoftwareSubscriptionDto
{
    public List<SubscriptionHistoryDto> History { get; set; } = new();
    public List<SubscriptionTriggerEventDto> TriggerEvents { get; set; } = new();
}

public class SubscriptionHistoryDto
{
    public int Id { get; set; }
    public int SubscriptionId { get; set; }
    public int? InvoiceId { get; set; }
    public int? PaymentId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? PreviousStatus { get; set; }
    public string NewStatus { get; set; } = string.Empty;
    public DateTime? PeriodStartUtc { get; set; }
    public DateTime? PeriodEndUtc { get; set; }
    public DateTime? PreviousExpiryDateUtc { get; set; }
    public DateTime? NewExpiryDateUtc { get; set; }
    public string? Notes { get; set; }
    public string? PerformedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public class SubscriptionTriggerEventDto
{
    public long Id { get; set; }
    public string EventId { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public int SubscriptionId { get; set; }
    public string? SubscriptionCode { get; set; }
    public int CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public int ProductId { get; set; }
    public int? InvoiceId { get; set; }
    public string SoftwareProductName { get; set; } = string.Empty;
    public string SubscriptionStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public DateTime EventDateUtc { get; set; }
    public DateTime SubscriptionExpiryDateUtc { get; set; }
    public int? ReminderDaysBeforeExpiry { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string DeliveryStatus { get; set; } = string.Empty;
    public string EmailDeliveryStatus { get; set; } = string.Empty;
    public int RetryCount { get; set; }
    public DateTime? NextRetryAtUtc { get; set; }
    public string? LastError { get; set; }
    public long? OutboxMessageId { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public class CreateSubscriptionRequest
{
    [Required]
    public int CustomerId { get; set; }

    [Required]
    public int ProductId { get; set; }

    [Required]
    [MaxLength(40)]
    public string BillingCycle { get; set; } = "Monthly";

    public int? DurationDays { get; set; }

    public DateTime? StartDateUtc { get; set; }

    /// <summary>
    /// Optional existing invoice id. When null and CreateInvoice is true, a new invoice is generated automatically.
    /// </summary>
    public int? InvoiceId { get; set; }

    public bool CreateInvoice { get; set; } = true;

    public bool SendInvoice { get; set; } = false;

    public decimal? UnitPriceOverride { get; set; }

    public bool AutoActivateOnPayment { get; set; } = false;

    public bool AutoRenew { get; set; } = false;

    public int? ExternalApplicationId { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }
}

public class RenewSubscriptionRequest
{
    [MaxLength(40)]
    public string? BillingCycle { get; set; }

    public int? DurationDays { get; set; }

    public int? InvoiceId { get; set; }

    public bool CreateInvoice { get; set; } = true;

    public bool SendInvoice { get; set; } = false;

    public decimal? UnitPriceOverride { get; set; }

    public bool RequireActivationConfirmation { get; set; } = false;

    [MaxLength(1000)]
    public string? Notes { get; set; }
}

public class SubscriptionActionRequest
{
    [MaxLength(1000)]
    public string? Reason { get; set; }
}

public class SubscriptionReminderSettingDto
{
    public int TenantId { get; set; }
    public bool RemindersEnabled { get; set; } = true;
    public List<int> ReminderDays { get; set; } = new() { 3, 2, 1 };
    public bool EmailDeliveryEnabled { get; set; } = true;
    public bool WebhookDeliveryEnabled { get; set; } = true;
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? RenewalInstructions { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }
}

public class UpdateSubscriptionReminderSettingRequest
{
    public bool RemindersEnabled { get; set; } = true;

    [Required]
    public List<int> ReminderDays { get; set; } = new() { 3, 2, 1 };

    public bool EmailDeliveryEnabled { get; set; } = true;

    public bool WebhookDeliveryEnabled { get; set; } = true;

    [MaxLength(255)]
    public string? ContactEmail { get; set; }

    [MaxLength(50)]
    public string? ContactPhone { get; set; }

    [MaxLength(2000)]
    public string? RenewalInstructions { get; set; }
}

public class SubscriptionQueryParameters
{
    public string? Search { get; set; }
    public string? Status { get; set; }
    public string? AccessStatus { get; set; }
    public bool ExpiringSoonOnly { get; set; }
    public int ExpiringWithinDays { get; set; } = 7;
    public int? CustomerId { get; set; }
    public int? ProductId { get; set; }
    public int? ExternalApplicationId { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public class SubscriptionTriggerQueryParameters
{
    public int? SubscriptionId { get; set; }
    public string? EventType { get; set; }
    public string? DeliveryStatus { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class SubscriptionSummaryDto
{
    public int TotalCount { get; set; }
    public int ActiveCount { get; set; }
    public int ReadyForActivationCount { get; set; }
    public int PendingPaymentCount { get; set; }
    public int ExpiringSoonCount { get; set; }
    public int ExpiredCount { get; set; }
    public int SuspendedCount { get; set; }
    public int CancelledCount { get; set; }
    public int ActivationPendingCount { get; set; }
    public int DeactivationPendingCount { get; set; }
}

public class ExternalAccessConfirmationRequest
{
    public bool Success { get; set; } = true;

    [MaxLength(128)]
    public string? ExternalReference { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }
}

public class SubscriptionRenewalPlanOptionDto
{
    public int? ServicePlanId { get; set; }
    public string BillingCycle { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Currency { get; set; } = "INR";
    public int DurationDays { get; set; }
}

public class SubscriptionRenewalLinkDto
{
    public int SubscriptionId { get; set; }
    public string SubscriptionCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string SoftwareProductName { get; set; } = string.Empty;
    public string PreviousBillingCycle { get; set; } = string.Empty;
    public string SubscriptionStatus { get; set; } = string.Empty;
    public string AccessStatus { get; set; } = string.Empty;
    public DateTime ExpiryDateUtc { get; set; }
    public string Currency { get; set; } = "INR";
    public string? RenewalInstructions { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public List<SubscriptionRenewalPlanOptionDto> AvailablePlans { get; set; } = new();
}

public class SelfServiceRenewSubscriptionRequest
{
    [Required]
    [MaxLength(40)]
    public string BillingCycle { get; set; } = "Monthly";

    public int? DurationDays { get; set; }
    public int? ServicePlanId { get; set; }
}

public class SelfServiceRenewSubscriptionResponse
{
    public int SubscriptionId { get; set; }
    public int InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public string Currency { get; set; } = "INR";
    public string PaymentPath { get; set; } = string.Empty;
}
