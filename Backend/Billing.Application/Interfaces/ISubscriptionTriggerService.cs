using Billing.Domain.Entities;

namespace Billing.Application.Interfaces;

public interface ISubscriptionTriggerService
{
    Task<SubscriptionTriggerEvent> EmitEventAsync(
        SoftwareSubscription subscription,
        string eventType,
        string idempotencyKey,
        int? invoiceId = null,
        int? reminderDaysBeforeExpiry = null,
        bool sendCustomerEmail = false,
        bool publishWebhook = true,
        SubscriptionReminderSetting? reminderSetting = null,
        CancellationToken ct = default);

    Task<SubscriptionTriggerEvent?> RetryTriggerEventAsync(long triggerEventId, int tenantId, CancellationToken ct = default);
    Task<int> ProcessFailedRetriesAsync(CancellationToken ct = default);
}
