using Billing.Contracts.BackgroundJobs;

namespace Billing.Application.Interfaces;

public interface ISubscriptionLifecycleJobService
{
    Task<JobExecutionResultDto> ProcessSubscriptionLifecycleAsync(int? tenantId = null, CancellationToken cancellationToken = default);
}
