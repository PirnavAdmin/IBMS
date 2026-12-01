using System;
using System.Threading;

namespace Billing.Application.Common;

/// <summary>
/// Provides an ambient (AsyncLocal) tenant context that flows down async call trees.
/// Used to supply tenant context in background workers, jobs, and cross-service operations
/// where HttpContext.User claims are not present.
/// </summary>
public static class AmbientTenantContext
{
    private static readonly AsyncLocal<int?> _currentTenantId = new();

    public static int? CurrentTenantId => _currentTenantId.Value;

    public static IDisposable SetTenantId(int tenantId)
    {
        var previous = _currentTenantId.Value;
        _currentTenantId.Value = tenantId;
        return new DisposableAction(() => _currentTenantId.Value = previous);
    }

    private sealed class DisposableAction : IDisposable
    {
        private readonly Action _action;
        public DisposableAction(Action action) => _action = action;
        public void Dispose() => _action();
    }
}
