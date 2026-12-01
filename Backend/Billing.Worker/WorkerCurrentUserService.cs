using Billing.Application.Common;
using Billing.Application.Interfaces;

namespace Billing.Worker;

public class WorkerCurrentUserService : ICurrentUserService
{
    public string? UserId => "system-worker";
    public int? TenantId => AmbientTenantContext.CurrentTenantId ?? 1;
    public string? UserName => "SystemWorker";
    public string? Role => "System";
    public string? CorrelationId => Guid.NewGuid().ToString("N");
}
