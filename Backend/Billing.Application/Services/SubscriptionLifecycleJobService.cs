using System.Diagnostics;
using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Contracts.BackgroundJobs;
using Billing.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Services;

public class SubscriptionLifecycleJobService : ISubscriptionLifecycleJobService
{
    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly ISubscriptionTriggerService _triggerService;
    private readonly ILogger<SubscriptionLifecycleJobService> _logger;

    public SubscriptionLifecycleJobService(
        ISubscriptionRepository subscriptionRepository,
        ITenantRepository tenantRepository,
        ISubscriptionTriggerService triggerService,
        ILogger<SubscriptionLifecycleJobService> logger)
    {
        _subscriptionRepository = subscriptionRepository;
        _tenantRepository = tenantRepository;
        _triggerService = triggerService;
        _logger = logger;
    }

    public async Task<JobExecutionResultDto> ProcessSubscriptionLifecycleAsync(int? tenantId = null, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        int remindersTriggered = 0;
        int expiredCount = 0;
        int retriedCount = 0;
        var nowUtc = DateTime.UtcNow;
        var todayUtc = nowUtc.Date;

        try
        {
            var tenantIds = new List<int>();
            if (tenantId.HasValue)
            {
                tenantIds.Add(tenantId.Value);
            }
            else
            {
                var tenants = await _tenantRepository.GetAllAsync();
                tenantIds = tenants.Select(t => t.Id).ToList();
                if (tenantIds.Count == 0)
                {
                    tenantIds.Add(1);
                }
            }

            foreach (var tId in tenantIds)
            {
                if (cancellationToken.IsCancellationRequested) break;
                using (AmbientTenantContext.SetTenantId(tId))
                {
                    var setting = await _subscriptionRepository.GetReminderSettingAsync(tId, cancellationToken)
                                  ?? new SubscriptionReminderSetting
                                  {
                                      TenantId = tId,
                                      RemindersEnabled = true,
                                      ReminderDaysCsv = "3,2,1",
                                      EmailDeliveryEnabled = true,
                                      WebhookDeliveryEnabled = true
                                  };

                    var reminderDays = setting.GetReminderDays();
                    var candidates = await _subscriptionRepository.GetActiveOrReadyForLifecycleAsync(tId, cancellationToken);

                    foreach (var sub in candidates)
                    {
                        if (cancellationToken.IsCancellationRequested) break;

                        // 1. Check UTC expiry boundary atomically to prevent duplicate history/events across concurrent workers
                        if (sub.ExpiryDateUtc <= nowUtc)
                        {
                            var previous = sub.SubscriptionStatus;
                            var transitioned = await _subscriptionRepository.TryMarkExpiredIfActiveAsync(sub.Id, tId, nowUtc, cancellationToken);
                            if (!transitioned)
                            {
                                continue;
                            }

                            sub.SubscriptionStatus = "Expired";
                            sub.ExpiredAtUtc = nowUtc;

                            await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
                            {
                                TenantId = tId,
                                SubscriptionId = sub.Id,
                                InvoiceId = sub.LatestInvoiceId ?? sub.InvoiceId,
                                Action = "Expired",
                                PreviousStatus = previous,
                                NewStatus = "Expired",
                                PreviousExpiryDateUtc = sub.ExpiryDateUtc,
                                NewExpiryDateUtc = sub.ExpiryDateUtc,
                                Notes = $"Subscription expired at UTC boundary ({sub.ExpiryDateUtc:yyyy-MM-dd HH:mm:ss} UTC).",
                                PerformedBy = "SystemWorker",
                                CreatedAtUtc = nowUtc
                            }, cancellationToken);

                            await _triggerService.EmitEventAsync(
                                sub,
                                "SubscriptionExpired",
                                $"sub:{sub.Id}:exp:{sub.ExpiryDateUtc:yyyyMMdd}:expired",
                                sub.LatestInvoiceId ?? sub.InvoiceId,
                                sendCustomerEmail: setting.EmailDeliveryEnabled,
                                publishWebhook: setting.WebhookDeliveryEnabled,
                                reminderSetting: setting,
                                ct: cancellationToken);

                            expiredCount++;
                            continue;
                        }

                        // 2. Check configurable reminder days (e.g., 3, 2, 1 or 7, 5, 3, 1)
                        if (!setting.RemindersEnabled || !string.Equals(sub.SubscriptionStatus, "Active", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var daysUntilExpiry = (int)(sub.ExpiryDateUtc.Date - todayUtc).TotalDays;
                        if (daysUntilExpiry > 0 && reminderDays.Contains(daysUntilExpiry))
                        {
                            var idempotencyKey = $"sub:{sub.Id}:exp:{sub.ExpiryDateUtc:yyyyMMdd}:rem:{daysUntilExpiry}";
                            var existing = await _subscriptionRepository.GetTriggerByIdempotencyKeyAsync(tId, idempotencyKey, cancellationToken);
                            if (existing == null)
                            {
                                await _triggerService.EmitEventAsync(
                                    sub,
                                    "SubscriptionExpiryReminder",
                                    idempotencyKey,
                                    sub.LatestInvoiceId ?? sub.InvoiceId,
                                    reminderDaysBeforeExpiry: daysUntilExpiry,
                                    sendCustomerEmail: setting.EmailDeliveryEnabled,
                                    publishWebhook: setting.WebhookDeliveryEnabled,
                                    reminderSetting: setting,
                                    ct: cancellationToken);
                                remindersTriggered++;
                            }
                        }
                    }
                }
            }

            // 3. Retry failed trigger deliveries
            retriedCount = await _triggerService.ProcessFailedRetriesAsync(cancellationToken);

            sw.Stop();
            return new JobExecutionResultDto
            {
                JobName = "SubscriptionLifecycleJob",
                Success = true,
                ProcessedCount = remindersTriggered + expiredCount + retriedCount,
                Duration = sw.Elapsed,
                Message = $"Processed {remindersTriggered} expiry reminders, {expiredCount} expirations, {retriedCount} retries."
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "Fatal error occurred during SubscriptionLifecycleJob execution.");
            return new JobExecutionResultDto
            {
                JobName = "SubscriptionLifecycleJob",
                Success = false,
                ProcessedCount = remindersTriggered + expiredCount + retriedCount,
                Duration = sw.Elapsed,
                Message = $"Failed to execute SubscriptionLifecycleJob: {ex.Message}"
            };
        }
    }
}
