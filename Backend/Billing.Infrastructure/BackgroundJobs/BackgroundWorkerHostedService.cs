using Billing.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Billing.Infrastructure.BackgroundJobs;

public class BackgroundWorkerHostedService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<BackgroundWorkerHostedService> _logger;
    private readonly bool _runInApiHost;
    private readonly bool _runSubscriptionLifecycleInApiHost;

    private DateTime _lastOverdueCheckUtc = DateTime.MinValue;
    private DateTime _lastReminderCheckUtc = DateTime.MinValue;
    private DateTime _lastPdfGenerationCheckUtc = DateTime.MinValue;
    private DateTime _lastCleanupCheckUtc = DateTime.MinValue;
    private DateTime _lastSubscriptionCheckUtc = DateTime.MinValue;

    public BackgroundWorkerHostedService(
        IServiceProvider serviceProvider,
        ILogger<BackgroundWorkerHostedService> logger,
        IConfiguration? configuration = null)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _runInApiHost = ParseBoolConfig(configuration?["BackgroundJobs:RunInApiHost"]) ?? true;
        _runSubscriptionLifecycleInApiHost = ParseBoolConfig(configuration?["BackgroundJobs:RunSubscriptionLifecycleInApiHost"]) ?? _runInApiHost;
    }

    private static bool? ParseBoolConfig(string? value)
        => bool.TryParse(value, out var parsed) ? parsed : null;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_runInApiHost)
        {
            _logger.LogInformation("BackgroundWorkerHostedService disabled via BackgroundJobs:RunInApiHost=false.");
            return;
        }

        _logger.LogInformation("Billing Background Worker Service started.");

        try
        {
            // Let Kestrel finish binding and serving requests before running heavy background jobs.
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;

            try
            {
                // 1. High-frequency: Webhook & Outbox processing (every cycle)
                await RunJobInIsolatedScopeAsync("WebhookDeliveryJob", stoppingToken);

                // 2. High-frequency: Export jobs (every cycle)
                await RunJobInIsolatedScopeAsync("ExportJob", stoppingToken);

                // 3. High-frequency: Email notification queue & retries (every cycle)
                await RunJobInIsolatedScopeAsync("EmailNotificationJob", stoppingToken);

                // 4. Medium-frequency: PDF pre-generation (every 5 minutes)
                if (now - _lastPdfGenerationCheckUtc > TimeSpan.FromMinutes(5))
                {
                    _lastPdfGenerationCheckUtc = now;
                    await RunJobInIsolatedScopeAsync("PdfGenerationJob", stoppingToken);
                }

                // 5. Hourly: Overdue invoice check
                if (now - _lastOverdueCheckUtc > TimeSpan.FromHours(1))
                {
                    _lastOverdueCheckUtc = now;
                    await RunJobInIsolatedScopeAsync("OverdueInvoiceJob", stoppingToken);
                }

                // 6. Hourly: Payment reminders
                // 6. Payment reminders scan (every 5 minutes; per-invoice timer enforced in ReminderJobService)
                if (now - _lastReminderCheckUtc > TimeSpan.FromMinutes(5))
                {
                    _lastReminderCheckUtc = now;
                    await RunJobInIsolatedScopeAsync("ReminderJob", stoppingToken);
                }

                // 7. Daily / 6-hourly: Operational cleanup
                if (now - _lastCleanupCheckUtc > TimeSpan.FromHours(6))
                {
                    _lastCleanupCheckUtc = now;
                    await RunJobInIsolatedScopeAsync("OperationalCleanupJob", stoppingToken);
                }

                // 8. Subscription expiry reminders, UTC expiration & trigger retries (every 15 minutes)
                if (_runSubscriptionLifecycleInApiHost && now - _lastSubscriptionCheckUtc > TimeSpan.FromMinutes(15))
                {
                    _lastSubscriptionCheckUtc = now;
                    await RunJobInIsolatedScopeAsync("SubscriptionLifecycleJob", stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during Billing Background Worker loop execution.");
            }

            try
            {
                // Wait 5 seconds between fast polling loops
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Billing Background Worker Service stopped.");
    }

    private async Task RunJobInIsolatedScopeAsync(string jobName, CancellationToken stoppingToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var coordinator = scope.ServiceProvider.GetRequiredService<IBackgroundJobCoordinator>();
        await coordinator.RunJobByNameAsync(jobName, cancellationToken: stoppingToken);
    }
}
