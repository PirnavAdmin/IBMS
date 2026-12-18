using Billing.Contracts;
using Billing.Contracts.Subscriptions;
using Billing.Domain.Entities;

namespace Billing.Application.Interfaces;

public interface ISubscriptionRepository
{
    Task<SoftwareSubscription?> GetByIdAsync(int id, int tenantId, bool includeHistory = false, CancellationToken ct = default);
    Task<SoftwareSubscription?> GetByInvoiceIdAsync(int invoiceId, int tenantId, CancellationToken ct = default);
    Task<PagedResult<SoftwareSubscription>> QueryAsync(int tenantId, SubscriptionQueryParameters parameters, CancellationToken ct = default);
    Task<List<SoftwareSubscription>> GetActiveOrReadyForLifecycleAsync(int tenantId, CancellationToken ct = default);
    Task<bool> TryMarkExpiredIfActiveAsync(int subscriptionId, int tenantId, DateTime expiredAtUtc, CancellationToken ct = default);
    Task<SubscriptionSummaryDto> GetSummaryAsync(int tenantId, int expiringWithinDays = 7, CancellationToken ct = default);
    Task<string> GenerateNextSubscriptionCodeAsync(int tenantId, CancellationToken ct = default);
    Task<SoftwareSubscription> AddAsync(SoftwareSubscription subscription, CancellationToken ct = default);
    Task UpdateAsync(SoftwareSubscription subscription, CancellationToken ct = default);
    Task AddHistoryAsync(SubscriptionHistory history, CancellationToken ct = default);
    Task<List<SubscriptionHistory>> GetHistoryAsync(int subscriptionId, int tenantId, CancellationToken ct = default);

    Task<SubscriptionReminderSetting?> GetReminderSettingAsync(int tenantId, CancellationToken ct = default);
    Task<SubscriptionReminderSetting> UpsertReminderSettingAsync(SubscriptionReminderSetting setting, CancellationToken ct = default);

    Task<SubscriptionTriggerEvent?> GetTriggerByIdAsync(long id, int tenantId, CancellationToken ct = default);
    Task<SubscriptionTriggerEvent?> GetTriggerByIdempotencyKeyAsync(int tenantId, string idempotencyKey, CancellationToken ct = default);
    Task<SubscriptionTriggerEvent> AddTriggerEventAsync(SubscriptionTriggerEvent triggerEvent, CancellationToken ct = default);
    Task UpdateTriggerEventAsync(SubscriptionTriggerEvent triggerEvent, CancellationToken ct = default);
    Task<PagedResult<SubscriptionTriggerEvent>> QueryTriggerEventsAsync(int tenantId, SubscriptionTriggerQueryParameters parameters, CancellationToken ct = default);
    Task<List<SubscriptionTriggerEvent>> GetFailedTriggersForRetryAsync(DateTime nowUtc, int maxRetryCount = 5, int batchSize = 50, CancellationToken ct = default);
    Task<List<SubscriptionTriggerEvent>> ClaimFailedTriggersForRetryAsync(string instanceId, TimeSpan leaseDuration, DateTime nowUtc, int maxRetryCount = 5, int batchSize = 50, CancellationToken ct = default);
}
