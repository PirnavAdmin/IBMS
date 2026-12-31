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

    Task<ApiResponse<SoftwareSubscriptionDetailDto>> ConfirmAccessActivationAsync(int id, int tenantId, int? externalApplicationId, string actor, ExternalAccessConfirmationRequest? request = null, CancellationToken ct = default);
    Task<ApiResponse<SoftwareSubscriptionDetailDto>> ConfirmAccessDeactivationAsync(int id, int tenantId, int? externalApplicationId, string actor, ExternalAccessConfirmationRequest? request = null, CancellationToken ct = default);

    string GenerateRenewalToken(int subscriptionId, int tenantId, int customerId, DateTime? expiresAtUtc = null);
    Task<ApiResponse<SubscriptionRenewalLinkDto>> GetRenewalDetailsByTokenAsync(string token, CancellationToken ct = default);
    Task<ApiResponse<SelfServiceRenewSubscriptionResponse>> CreateRenewalInvoiceByTokenAsync(string token, SelfServiceRenewSubscriptionRequest request, CancellationToken ct = default);

    Task HandleInvoicePaymentOutcomeAsync(int tenantId, int invoiceId, int? paymentId, bool isPaidInFull, bool isPaymentFailed, string actor, CancellationToken ct = default);

    Task<ApiResponse<SubscriptionReminderSettingDto>> GetReminderSettingsAsync(int tenantId, CancellationToken ct = default);
    Task<ApiResponse<SubscriptionReminderSettingDto>> UpdateReminderSettingsAsync(int tenantId, UpdateSubscriptionReminderSettingRequest request, string actor, CancellationToken ct = default);

    Task<ApiResponse<PagedResult<SubscriptionTriggerEventDto>>> GetTriggerEventsAsync(int tenantId, SubscriptionTriggerQueryParameters parameters, CancellationToken ct = default);
    Task<ApiResponse<SubscriptionTriggerEventDto>> RetryTriggerEventAsync(long triggerEventId, int tenantId, CancellationToken ct = default);
}
