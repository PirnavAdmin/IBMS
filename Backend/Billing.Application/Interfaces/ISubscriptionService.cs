using Billing.Contracts;
using Billing.Contracts.Subscriptions;

namespace Billing.Application.Interfaces;

public interface ISubscriptionService
{
    Task<ApiResponse<PagedResult<SoftwareSubscriptionDto>>> GetSubscriptionsAsync(int tenantId, SubscriptionQueryParameters parameters, CancellationToken ct = default);
    Task<ApiResponse<SubscriptionSummaryDto>> GetSummaryAsync(int tenantId, int expiringWithinDays = 7, CancellationToken ct = default);
    Task<ApiResponse<SoftwareSubscriptionDetailDto>> GetByIdAsync(int id, int tenantId, CancellationToken ct = default);
    Task<ApiResponse<SoftwareSubscriptionDetailDto>> CreateSubscriptionAsync(int tenantId, CreateSubscriptionRequest request, string actor, string[] roles, string[] permissions, CancellationToken ct = default);
    Task<ApiResponse<SoftwareSubscriptionDetailDto>> RenewSubscriptionAsync(int id, int tenantId, RenewSubscriptionRequest request, string actor, string[] roles, string[] permissions, CancellationToken ct = default);
    Task<ApiResponse<SoftwareSubscriptionDetailDto>> ActivateSubscriptionAsync(int id, int tenantId, string actor, SubscriptionActionRequest? request = null, CancellationToken ct = default);
    Task<ApiResponse<SoftwareSubscriptionDetailDto>> SuspendSubscriptionAsync(int id, int tenantId, string actor, SubscriptionActionRequest? request = null, CancellationToken ct = default);
    Task<ApiResponse<SoftwareSubscriptionDetailDto>> CancelSubscriptionAsync(int id, int tenantId, string actor, SubscriptionActionRequest? request = null, CancellationToken ct = default);

    Task HandleInvoicePaymentOutcomeAsync(int tenantId, int invoiceId, int? paymentId, bool isPaidInFull, bool isPaymentFailed, string actor, CancellationToken ct = default);

    Task<ApiResponse<SubscriptionReminderSettingDto>> GetReminderSettingsAsync(int tenantId, CancellationToken ct = default);
    Task<ApiResponse<SubscriptionReminderSettingDto>> UpdateReminderSettingsAsync(int tenantId, UpdateSubscriptionReminderSettingRequest request, string actor, CancellationToken ct = default);

    Task<ApiResponse<PagedResult<SubscriptionTriggerEventDto>>> GetTriggerEventsAsync(int tenantId, SubscriptionTriggerQueryParameters parameters, CancellationToken ct = default);
    Task<ApiResponse<SubscriptionTriggerEventDto>> RetryTriggerEventAsync(long triggerEventId, int tenantId, CancellationToken ct = default);
}
