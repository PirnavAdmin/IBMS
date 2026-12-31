using System.Net;
using System.Text.Json;
using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Contracts.Notification;
using Billing.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Services;

public class SubscriptionTriggerService : ISubscriptionTriggerService
{
    private static readonly TimeSpan ClaimLeaseDuration = TimeSpan.FromMinutes(2);

    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly IOutboxService? _outboxService;
    private readonly IEmailService? _emailService;
    private readonly IAuditLogRepository? _auditLogRepository;
    private readonly IInAppNotificationService? _inAppNotificationService;
    private readonly IUserRepository? _userRepository;
    private readonly ILogger<SubscriptionTriggerService> _logger;

    public SubscriptionTriggerService(
        ISubscriptionRepository subscriptionRepository,
        ILogger<SubscriptionTriggerService> logger,
        IOutboxService? outboxService = null,
        IEmailService? emailService = null,
        IAuditLogRepository? auditLogRepository = null,
        IInAppNotificationService? inAppNotificationService = null,
        IUserRepository? userRepository = null)
    {
        _subscriptionRepository = subscriptionRepository;
        _logger = logger;
        _outboxService = outboxService;
        _emailService = emailService;
        _auditLogRepository = auditLogRepository;
        _inAppNotificationService = inAppNotificationService;
        _userRepository = userRepository;
    }

    public async Task<SubscriptionTriggerEvent> EmitEventAsync(
        SoftwareSubscription subscription,
        string eventType,
        string idempotencyKey,
        int? invoiceId = null,
        int? reminderDaysBeforeExpiry = null,
        bool sendCustomerEmail = false,
        bool publishWebhook = true,
        SubscriptionReminderSetting? reminderSetting = null,
        CancellationToken ct = default)
    {
        var existing = await _subscriptionRepository.GetTriggerByIdempotencyKeyAsync(subscription.TenantId, idempotencyKey, ct);
        if (existing != null)
        {
            return existing;
        }

        var now = DateTime.UtcNow;
        var eventId = Guid.NewGuid().ToString("N");
        var productName = subscription.Product?.Name ?? $"Software #{subscription.ProductId}";
        var resolvedInvoiceId = invoiceId ?? subscription.LatestInvoiceId ?? subscription.InvoiceId;

        var payload = new
        {
            EventId = eventId,
            EventType = eventType,
            SubscriptionId = subscription.Id,
            SubscriptionCode = subscription.SubscriptionCode,
            CustomerId = subscription.CustomerId,
            CustomerName = subscription.Customer?.Name,
            CustomerEmail = subscription.Customer?.Email,
            ProductId = subscription.ProductId,
            ExternalApplicationId = subscription.ExternalApplicationId,
            InvoiceId = resolvedInvoiceId,
            SoftwareProductName = productName,
            BillingCycle = subscription.BillingCycle,
            SubscriptionStatus = subscription.SubscriptionStatus,
            PaymentStatus = subscription.PaymentStatus,
            AccessStatus = subscription.AccessStatus,
            EventDateUtc = now,
            SubscriptionExpiryDateUtc = subscription.ExpiryDateUtc,
            ReminderDaysBeforeExpiry = reminderDaysBeforeExpiry
        };

        var triggerEvent = new SubscriptionTriggerEvent
        {
            TenantId = subscription.TenantId,
            EventId = eventId,
            IdempotencyKey = idempotencyKey,
            EventType = eventType,
            SubscriptionId = subscription.Id,
            CustomerId = subscription.CustomerId,
            ProductId = subscription.ProductId,
            InvoiceId = resolvedInvoiceId,
            SoftwareProductName = productName,
            SubscriptionStatus = subscription.SubscriptionStatus,
            PaymentStatus = subscription.PaymentStatus,
            EventDateUtc = now,
            SubscriptionExpiryDateUtc = subscription.ExpiryDateUtc,
            ReminderDaysBeforeExpiry = reminderDaysBeforeExpiry,
            PayloadJson = JsonSerializer.Serialize(payload),
            DeliveryStatus = "Pending",
            EmailDeliveryStatus = sendCustomerEmail ? "Pending" : "Skipped",
            CreatedAtUtc = now
        };

        try
        {
            await _subscriptionRepository.AddTriggerEventAsync(triggerEvent, ct);
        }
        catch (Exception ex) when (IsDuplicateKeyException(ex))
        {
            var winner = await _subscriptionRepository.GetTriggerByIdempotencyKeyAsync(subscription.TenantId, idempotencyKey, ct);
            if (winner != null)
            {
                return winner;
            }
            throw;
        }

        await DispatchAsync(triggerEvent, subscription, sendCustomerEmail, publishWebhook, reminderSetting, ct);
        await DispatchInAppNotificationsAsync(triggerEvent, subscription, ct);
        await LogAuditAsync(triggerEvent, ct);

        return triggerEvent;
    }

    public async Task<SubscriptionTriggerEvent?> RetryTriggerEventAsync(long triggerEventId, int tenantId, CancellationToken ct = default)
    {
        var triggerEvent = await _subscriptionRepository.GetTriggerByIdAsync(triggerEventId, tenantId, ct);
        if (triggerEvent == null) return null;

        if (triggerEvent.LockedUntilUtc.HasValue && triggerEvent.LockedUntilUtc.Value > DateTime.UtcNow)
        {
            return triggerEvent;
        }

        var subscription = triggerEvent.Subscription ?? await _subscriptionRepository.GetByIdAsync(triggerEvent.SubscriptionId, tenantId, false, ct);
        if (subscription == null) return triggerEvent;

        var setting = await _subscriptionRepository.GetReminderSettingAsync(tenantId, ct);
        var shouldEmail = triggerEvent.EmailDeliveryStatus is "Failed" or "Pending";
        var shouldWebhook = triggerEvent.OutboxMessageId == null && (setting?.WebhookDeliveryEnabled ?? true);

        await DispatchAsync(triggerEvent, subscription, shouldEmail, shouldWebhook, setting, ct);
        return triggerEvent;
    }

    public async Task<int> ProcessFailedRetriesAsync(CancellationToken ct = default)
    {
        var instanceId = CreateInstanceClaimId();
        var failed = await _subscriptionRepository.ClaimFailedTriggersForRetryAsync(
            instanceId,
            ClaimLeaseDuration,
            DateTime.UtcNow,
            maxRetryCount: 5,
            batchSize: 50,
            ct: ct);

        int retried = 0;

        foreach (var trigger in failed)
        {
            if (ct.IsCancellationRequested) break;
            var subscription = trigger.Subscription ?? await _subscriptionRepository.GetByIdAsync(trigger.SubscriptionId, trigger.TenantId, false, ct);
            if (subscription == null)
            {
                trigger.LockedByInstance = null;
                trigger.LockedUntilUtc = null;
                await _subscriptionRepository.UpdateTriggerEventAsync(trigger, ct);
                continue;
            }

            var setting = await _subscriptionRepository.GetReminderSettingAsync(trigger.TenantId, ct);
            var shouldEmail = trigger.EmailDeliveryStatus is "Failed" or "Pending";
            var shouldWebhook = trigger.OutboxMessageId == null && (setting?.WebhookDeliveryEnabled ?? true);

            await DispatchAsync(trigger, subscription, shouldEmail, shouldWebhook, setting, ct);
            retried++;
        }

        return retried;
    }

    private async Task DispatchAsync(
        SubscriptionTriggerEvent triggerEvent,
        SoftwareSubscription subscription,
        bool sendCustomerEmail,
        bool publishWebhook,
        SubscriptionReminderSetting? reminderSetting,
        CancellationToken ct)
    {
        var errors = new List<string>();

        if (publishWebhook && _outboxService != null && triggerEvent.OutboxMessageId == null)
        {
            try
            {
                var outboxMsg = await _outboxService.PublishEventAsync(
                    triggerEvent.TenantId,
                    $"subscription.{ToSnakeCase(triggerEvent.EventType)}",
                    triggerEvent.PayloadJson,
                    triggerEvent.EventId);
                triggerEvent.OutboxMessageId = outboxMsg.Id;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to publish outbox message for subscription trigger {EventId}", triggerEvent.EventId);
                errors.Add($"Outbox: {ex.Message}");
            }
        }

        if (sendCustomerEmail && _emailService != null)
        {
            var recipient = subscription.Customer?.Email;
            if (string.IsNullOrWhiteSpace(recipient))
            {
                triggerEvent.EmailDeliveryStatus = "Skipped";
            }
            else
            {
                try
                {
                    var (subject, body) = BuildSubscriptionEmail(triggerEvent, subscription, reminderSetting);
                    await _emailService.SendEmailForTenantAsync(triggerEvent.TenantId, recipient, subject, body, cancellationToken: ct);
                    triggerEvent.EmailDeliveryStatus = "Sent";
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send subscription email for event {EventId} to {Email}", triggerEvent.EventId, recipient);
                    triggerEvent.EmailDeliveryStatus = "Failed";
                    errors.Add($"Email: {ex.Message}");
                }
            }
        }

        if (errors.Count == 0)
        {
            triggerEvent.DeliveryStatus = "Delivered";
            triggerEvent.DeliveredAtUtc = DateTime.UtcNow;
            triggerEvent.NextRetryAtUtc = null;
            triggerEvent.LastError = null;
        }
        else
        {
            triggerEvent.RetryCount++;
            triggerEvent.DeliveryStatus = triggerEvent.RetryCount >= 5 ? "DeadLetter" : "Failed";
            triggerEvent.LastError = string.Join(" | ", errors);
            if (triggerEvent.LastError.Length > 950)
                triggerEvent.LastError = triggerEvent.LastError[..950];
            triggerEvent.NextRetryAtUtc = triggerEvent.RetryCount >= 5
                ? null
                : DateTime.UtcNow.AddMinutes(Math.Pow(2, Math.Min(triggerEvent.RetryCount, 5)) * 5);
        }

        triggerEvent.LockedByInstance = null;
        triggerEvent.LockedUntilUtc = null;
        await _subscriptionRepository.UpdateTriggerEventAsync(triggerEvent, ct);
    }

    private static string CreateInstanceClaimId()
        => $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}"[..Math.Min(64, $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}".Length)];

    private static bool IsDuplicateKeyException(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            var msg = current.Message;
            if (msg.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private async Task LogAuditAsync(SubscriptionTriggerEvent triggerEvent, CancellationToken ct)
    {
        if (_auditLogRepository == null) return;
        try
        {
            await _auditLogRepository.AddAsync(new AuditLog
            {
                TenantId = triggerEvent.TenantId,
                CustomerId = triggerEvent.CustomerId,
                EntityName = "SoftwareSubscription",
                EntityId = triggerEvent.SubscriptionId.ToString(),
                Action = triggerEvent.EventType,
                UserName = "SubscriptionTriggerEngine",
                ResultStatus = triggerEvent.DeliveryStatus,
                Changes = $"Event {triggerEvent.EventType} ({triggerEvent.EventId}) for {triggerEvent.SoftwareProductName}. Status={triggerEvent.SubscriptionStatus}, Delivery={triggerEvent.DeliveryStatus}, Email={triggerEvent.EmailDeliveryStatus}.",
                Timestamp = DateTime.UtcNow
            }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write audit log for subscription trigger {EventId}", triggerEvent.EventId);
        }
    }

    private (string Subject, string Body) BuildSubscriptionEmail(
        SubscriptionTriggerEvent ev,
        SoftwareSubscription sub,
        SubscriptionReminderSetting? setting)
    {
        var customerName = WebUtility.HtmlEncode(sub.Customer?.Name ?? "Valued Customer");
        var softwareName = WebUtility.HtmlEncode(ev.SoftwareProductName);
        var expiryStr = sub.ExpiryDateUtc.ToString("dd MMM yyyy 'at' HH:mm 'UTC'");
        var instructions = WebUtility.HtmlEncode(
            string.IsNullOrWhiteSpace(setting?.RenewalInstructions)
                ? "Please log in to your customer portal or use the Continue Subscription link below to renew."
                : setting.RenewalInstructions);
        var contactLine = string.IsNullOrWhiteSpace(setting?.ContactEmail) && string.IsNullOrWhiteSpace(setting?.ContactPhone)
            ? string.Empty
            : $"<p><strong>Support Contact:</strong> {WebUtility.HtmlEncode(setting?.ContactEmail ?? "")} {WebUtility.HtmlEncode(setting?.ContactPhone ?? "")}</p>";

        var renewUrl = BuildRenewalUrl(sub);
        var renewButton = string.IsNullOrWhiteSpace(renewUrl)
            ? string.Empty
            : $@"<p style='margin: 20px 0;'>
                    <a href='{WebUtility.HtmlEncode(renewUrl)}'
                       style='display:inline-block;padding:12px 22px;background:#5A2508;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:700;'>
                        Continue Subscription
                    </a>
                </p>";

        if (ev.EventType == "SubscriptionExpiryReminder")
        {
            var days = ev.ReminderDaysBeforeExpiry ?? 0;
            var stageLabel = days == 1 ? "Final Reminder (1 day remaining)" : $"{days} days remaining";
            var subject = $"Subscription Expiry Reminder: {ev.SoftwareProductName} expires in {days} day(s)";
            var body = $@"
                <div style='font-family: Arial, sans-serif; color: #2b2118;'>
                    <h2>Subscription Expiry Reminder</h2>
                    <p>Dear {customerName},</p>
                    <p>Your subscription for <strong>{softwareName}</strong> ({WebUtility.HtmlEncode(sub.SubscriptionCode)}) is approaching expiration: <strong>{stageLabel}</strong>.</p>
                    <p><strong>Plan:</strong> {WebUtility.HtmlEncode(sub.BillingCycle)}<br/>
                       <strong>Expiry Date:</strong> {expiryStr}</p>
                    <p><strong>Renewal Instructions:</strong> {instructions}</p>
                    {renewButton}
                    {contactLine}
                </div>";
            return (subject, body);
        }

        if (ev.EventType == "SubscriptionExpired")
        {
            var subject = $"Subscription Expired: {ev.SoftwareProductName}";
            var body = $@"
                <div style='font-family: Arial, sans-serif; color: #2b2118;'>
                    <h2>Subscription Expired</h2>
                    <p>Dear {customerName},</p>
                    <p>Your subscription for <strong>{softwareName}</strong> ({WebUtility.HtmlEncode(sub.SubscriptionCode)}) expired on <strong>{expiryStr}</strong>.</p>
                    <p><strong>Previous Plan:</strong> {WebUtility.HtmlEncode(sub.BillingCycle)}</p>
                    <p><strong>Renewal Instructions:</strong> {instructions}</p>
                    {renewButton}
                    {contactLine}
                </div>";
            return (subject, body);
        }

        var genericSubject = $"Subscription Update ({ev.EventType}): {ev.SoftwareProductName}";
        var genericBody = $@"
            <div style='font-family: Arial, sans-serif; color: #2b2118;'>
                <h2>Subscription Update: {WebUtility.HtmlEncode(ev.EventType)}</h2>
                <p>Dear {customerName},</p>
                <p>Your subscription for <strong>{softwareName}</strong> ({WebUtility.HtmlEncode(sub.SubscriptionCode)}) is now <strong>{WebUtility.HtmlEncode(sub.SubscriptionStatus)}</strong>.</p>
                <p><strong>Expiry Date:</strong> {expiryStr}</p>
                {contactLine}
            </div>";
        return (genericSubject, genericBody);
    }

    private static string BuildRenewalUrl(SoftwareSubscription sub)
    {
        var baseUrl = AppUrlResolver.GetFrontendBaseUrl().TrimEnd('/');
        var token = SubscriptionRenewalTokenHelper.GenerateToken(sub.Id, sub.TenantId, sub.CustomerId);
        return $"{baseUrl}/renew-subscription/{Uri.EscapeDataString(token)}";
    }

    private async Task DispatchInAppNotificationsAsync(SubscriptionTriggerEvent triggerEvent, SoftwareSubscription subscription, CancellationToken ct)
    {
        if (_inAppNotificationService == null) return;
        if (triggerEvent.EventType is not ("SubscriptionExpiryReminder" or "SubscriptionExpired")) return;

        var isExpired = triggerEvent.EventType == "SubscriptionExpired";
        var title = isExpired
            ? $"Subscription Expired: {triggerEvent.SoftwareProductName}"
            : $"Subscription Expiring in {triggerEvent.ReminderDaysBeforeExpiry ?? 0} Day(s): {triggerEvent.SoftwareProductName}";
        var customerName = subscription.Customer?.Name ?? $"Customer #{subscription.CustomerId}";
        var adminMessage = isExpired
            ? $"{customerName}'s subscription {subscription.SubscriptionCode} for {triggerEvent.SoftwareProductName} expired on {subscription.ExpiryDateUtc:dd MMM yyyy}. External access is pending deactivation."
            : $"{customerName}'s subscription {subscription.SubscriptionCode} for {triggerEvent.SoftwareProductName} expires on {subscription.ExpiryDateUtc:dd MMM yyyy}.";
        var customerMessage = isExpired
            ? $"Your subscription {subscription.SubscriptionCode} for {triggerEvent.SoftwareProductName} expired on {subscription.ExpiryDateUtc:dd MMM yyyy}. Please renew to restore access."
            : $"Your subscription {subscription.SubscriptionCode} for {triggerEvent.SoftwareProductName} expires on {subscription.ExpiryDateUtc:dd MMM yyyy}.";

        try
        {
            await _inAppNotificationService.PublishTenantNotificationAsync(new PublishTenantNotificationCommand
            {
                TenantId = triggerEvent.TenantId,
                EventType = triggerEvent.EventType,
                EventDeduplicationId = $"{triggerEvent.EventId}:admin",
                Title = title,
                Message = adminMessage,
                ActionModule = "subscriptions",
                ActionEntityId = subscription.Id.ToString(),
                TargetRoles = new List<string> { "TenantAdmin", "Admin" }
            }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish admin in-app notification for subscription event {EventId}", triggerEvent.EventId);
        }

        if (_userRepository == null) return;
        try
        {
            var users = await _userRepository.GetActiveUsersByTenantAsync(triggerEvent.TenantId);
            var customerUsers = users.Where(u =>
                u.CustomerId == subscription.CustomerId ||
                (!string.IsNullOrWhiteSpace(subscription.Customer?.Email) &&
                 string.Equals(u.Email, subscription.Customer.Email, StringComparison.OrdinalIgnoreCase)));

            foreach (var cu in customerUsers)
            {
                await _inAppNotificationService.CreateInAppNotificationAsync(new CreateInAppNotificationCommand
                {
                    TenantId = triggerEvent.TenantId,
                    RecipientUserId = cu.Id,
                    EventType = triggerEvent.EventType,
                    EventDeduplicationId = $"{triggerEvent.EventId}:cust:{cu.Id}",
                    Title = title,
                    Message = customerMessage,
                    ActionModule = "quotations",
                    ActionEntityId = subscription.Id.ToString()
                }, ct);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish customer in-app notification for subscription event {EventId}", triggerEvent.EventId);
        }
    }

    private static string ToSnakeCase(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var chars = new List<char>(input.Length + 8);
        for (int i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (char.IsUpper(c) && i > 0)
            {
                chars.Add('_');
            }
            chars.Add(char.ToLowerInvariant(c));
        }
        return new string(chars.ToArray());
    }
}
