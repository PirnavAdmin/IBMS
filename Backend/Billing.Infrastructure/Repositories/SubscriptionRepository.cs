using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Subscriptions;
using Billing.Domain.Entities;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class SubscriptionRepository : ISubscriptionRepository
{
    private readonly BillingDbContext _context;

    public SubscriptionRepository(BillingDbContext context)
    {
        _context = context;
    }

    public async Task<SoftwareSubscription?> GetByIdAsync(int id, int tenantId, bool includeHistory = false, CancellationToken ct = default)
    {
        var query = _context.SoftwareSubscriptions
            .Include(s => s.Customer)
            .Include(s => s.Product)
            .Include(s => s.Invoice)
            .Include(s => s.LatestInvoice)
            .AsQueryable();

        if (includeHistory)
        {
            query = query
                .Include(s => s.History)
                .Include(s => s.TriggerEvents);
        }

        return await query.FirstOrDefaultAsync(s => s.Id == id && s.TenantId == tenantId, ct);
    }

    public async Task<SoftwareSubscription?> GetByInvoiceIdAsync(int invoiceId, int tenantId, CancellationToken ct = default)
    {
        return await _context.SoftwareSubscriptions
            .Include(s => s.Customer)
            .Include(s => s.Product)
            .Include(s => s.Invoice)
            .Include(s => s.LatestInvoice)
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && (s.LatestInvoiceId == invoiceId || s.InvoiceId == invoiceId), ct);
    }

    public async Task<PagedResult<SoftwareSubscription>> QueryAsync(int tenantId, SubscriptionQueryParameters parameters, CancellationToken ct = default)
    {
        var query = _context.SoftwareSubscriptions
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Product)
            .Include(s => s.Invoice)
            .Include(s => s.LatestInvoice)
            .Where(s => s.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var term = parameters.Search.Trim().ToLowerInvariant();
            query = query.Where(s =>
                s.SubscriptionCode.ToLower().Contains(term) ||
                (s.Customer != null && (s.Customer.Name.ToLower().Contains(term) || (s.Customer.Email != null && s.Customer.Email.ToLower().Contains(term)))) ||
                (s.Product != null && s.Product.Name.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(parameters.Status) &&
            !string.Equals(parameters.Status, "All", StringComparison.OrdinalIgnoreCase))
        {
            var status = parameters.Status.Trim();
            query = query.Where(s => s.SubscriptionStatus == status);
        }

        if (!string.IsNullOrWhiteSpace(parameters.AccessStatus) &&
            !string.Equals(parameters.AccessStatus, "All", StringComparison.OrdinalIgnoreCase))
        {
            var accessStatus = parameters.AccessStatus.Trim();
            query = query.Where(s => s.AccessStatus == accessStatus);
        }

        if (parameters.ExpiringSoonOnly)
        {
            var now = DateTime.UtcNow;
            var horizon = now.AddDays(Math.Max(1, parameters.ExpiringWithinDays));
            query = query.Where(s => s.SubscriptionStatus == "Active" && s.ExpiryDateUtc >= now && s.ExpiryDateUtc <= horizon);
        }

        if (parameters.CustomerId.HasValue)
            query = query.Where(s => s.CustomerId == parameters.CustomerId.Value);

        if (parameters.ProductId.HasValue)
            query = query.Where(s => s.ProductId == parameters.ProductId.Value);

        if (parameters.ExternalApplicationId.HasValue)
            query = query.Where(s => s.ExternalApplicationId == parameters.ExternalApplicationId.Value);

        var page = Math.Max(1, parameters.PageNumber);
        var pageSize = Math.Clamp(parameters.PageSize, 1, 100);
        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(s => s.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<SoftwareSubscription>(items, totalCount, page, pageSize);
    }

    public async Task<List<SoftwareSubscription>> GetActiveOrReadyForLifecycleAsync(int tenantId, CancellationToken ct = default)
    {
        return await _context.SoftwareSubscriptions
            .Include(s => s.Customer)
            .Include(s => s.Product)
            .Include(s => s.Invoice)
            .Include(s => s.LatestInvoice)
            .Where(s => s.TenantId == tenantId &&
                        (s.SubscriptionStatus == "Active" || s.SubscriptionStatus == "ReadyForActivation"))
            .ToListAsync(ct);
    }

    public async Task<bool> TryMarkExpiredIfActiveAsync(int subscriptionId, int tenantId, DateTime expiredAtUtc, CancellationToken ct = default)
    {
        if (_context.Database.IsRelational())
        {
            var updated = await _context.SoftwareSubscriptions
                .Where(s => s.Id == subscriptionId &&
                            s.TenantId == tenantId &&
                            (s.SubscriptionStatus == "Active" || s.SubscriptionStatus == "ReadyForActivation") &&
                            s.ExpiryDateUtc <= expiredAtUtc)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.SubscriptionStatus, "Expired")
                    .SetProperty(s => s.AccessStatus, "DeactivationPending")
                    .SetProperty(s => s.ExpiredAtUtc, expiredAtUtc)
                    .SetProperty(s => s.UpdatedAtUtc, expiredAtUtc)
                    .SetProperty(s => s.RowVersion, expiredAtUtc),
                    ct);

            if (updated > 0)
            {
                var tracked = _context.SoftwareSubscriptions.Local.FirstOrDefault(s => s.Id == subscriptionId);
                if (tracked != null)
                {
                    tracked.SubscriptionStatus = "Expired";
                    tracked.AccessStatus = "DeactivationPending";
                    tracked.ExpiredAtUtc = expiredAtUtc;
                    tracked.UpdatedAtUtc = expiredAtUtc;
                    tracked.RowVersion = expiredAtUtc;
                }
            }

            return updated > 0;
        }

        var sub = await _context.SoftwareSubscriptions
            .FirstOrDefaultAsync(s => s.Id == subscriptionId &&
                                      s.TenantId == tenantId &&
                                      (s.SubscriptionStatus == "Active" || s.SubscriptionStatus == "ReadyForActivation") &&
                                      s.ExpiryDateUtc <= expiredAtUtc, ct);
        if (sub == null) return false;

        sub.SubscriptionStatus = "Expired";
        sub.AccessStatus = "DeactivationPending";
        sub.ExpiredAtUtc = expiredAtUtc;
        sub.UpdatedAtUtc = expiredAtUtc;
        sub.RowVersion = expiredAtUtc;
        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task<SubscriptionSummaryDto> GetSummaryAsync(int tenantId, int expiringWithinDays = 7, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var horizon = now.AddDays(Math.Max(1, expiringWithinDays));
        var rows = await _context.SoftwareSubscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => new { s.SubscriptionStatus, s.AccessStatus, s.ExpiryDateUtc })
            .ToListAsync(ct);

        return new SubscriptionSummaryDto
        {
            TotalCount = rows.Count,
            ActiveCount = rows.Count(r => r.SubscriptionStatus == "Active"),
            ReadyForActivationCount = rows.Count(r => r.SubscriptionStatus == "ReadyForActivation"),
            PendingPaymentCount = rows.Count(r => r.SubscriptionStatus == "PendingPayment"),
            ExpiringSoonCount = rows.Count(r => r.SubscriptionStatus == "Active" && r.ExpiryDateUtc >= now && r.ExpiryDateUtc <= horizon),
            ExpiredCount = rows.Count(r => r.SubscriptionStatus == "Expired"),
            SuspendedCount = rows.Count(r => r.SubscriptionStatus == "Suspended"),
            CancelledCount = rows.Count(r => r.SubscriptionStatus == "Cancelled"),
            ActivationPendingCount = rows.Count(r => r.AccessStatus == "ActivationPending"),
            DeactivationPendingCount = rows.Count(r => r.AccessStatus == "DeactivationPending")
        };
    }

    public async Task<string> GenerateNextSubscriptionCodeAsync(int tenantId, CancellationToken ct = default)
    {
        var count = await _context.SoftwareSubscriptions.CountAsync(s => s.TenantId == tenantId, ct);
        return $"SUB-{DateTime.UtcNow:yyyy}-{(count + 1):D4}";
    }

    public async Task<SoftwareSubscription> AddAsync(SoftwareSubscription subscription, CancellationToken ct = default)
    {
        _context.SoftwareSubscriptions.Add(subscription);
        await _context.SaveChangesAsync(ct);
        return subscription;
    }

    public async Task UpdateAsync(SoftwareSubscription subscription, CancellationToken ct = default)
    {
        subscription.UpdatedAtUtc = DateTime.UtcNow;
        subscription.RowVersion = DateTime.UtcNow;
        _context.SoftwareSubscriptions.Update(subscription);
        await _context.SaveChangesAsync(ct);
    }

    public async Task AddHistoryAsync(SubscriptionHistory history, CancellationToken ct = default)
    {
        _context.SubscriptionHistories.Add(history);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<List<SubscriptionHistory>> GetHistoryAsync(int subscriptionId, int tenantId, CancellationToken ct = default)
    {
        return await _context.SubscriptionHistories
            .AsNoTracking()
            .Where(h => h.SubscriptionId == subscriptionId && h.TenantId == tenantId)
            .OrderByDescending(h => h.CreatedAtUtc)
            .ToListAsync(ct);
    }

    public async Task<SubscriptionReminderSetting?> GetReminderSettingAsync(int tenantId, CancellationToken ct = default)
    {
        return await _context.SubscriptionReminderSettings
            .FirstOrDefaultAsync(r => r.TenantId == tenantId, ct);
    }

    public async Task<SubscriptionReminderSetting> UpsertReminderSettingAsync(SubscriptionReminderSetting setting, CancellationToken ct = default)
    {
        var existing = await _context.SubscriptionReminderSettings
            .FirstOrDefaultAsync(r => r.TenantId == setting.TenantId, ct);

        if (existing == null)
        {
            _context.SubscriptionReminderSettings.Add(setting);
            await _context.SaveChangesAsync(ct);
            return setting;
        }

        existing.RemindersEnabled = setting.RemindersEnabled;
        existing.ReminderDaysCsv = setting.ReminderDaysCsv;
        existing.EmailDeliveryEnabled = setting.EmailDeliveryEnabled;
        existing.WebhookDeliveryEnabled = setting.WebhookDeliveryEnabled;
        existing.ContactEmail = setting.ContactEmail;
        existing.ContactPhone = setting.ContactPhone;
        existing.RenewalInstructions = setting.RenewalInstructions;
        existing.UpdatedAtUtc = DateTime.UtcNow;
        existing.UpdatedBy = setting.UpdatedBy;
        await _context.SaveChangesAsync(ct);
        return existing;
    }

    public async Task<SubscriptionTriggerEvent?> GetTriggerByIdAsync(long id, int tenantId, CancellationToken ct = default)
    {
        return await _context.SubscriptionTriggerEvents
            .Include(t => t.Subscription)
            .ThenInclude(s => s!.Customer)
            .FirstOrDefaultAsync(t => t.Id == id && t.TenantId == tenantId, ct);
    }

    public async Task<SubscriptionTriggerEvent?> GetTriggerByIdempotencyKeyAsync(int tenantId, string idempotencyKey, CancellationToken ct = default)
    {
        return await _context.SubscriptionTriggerEvents
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.IdempotencyKey == idempotencyKey, ct);
    }

    public async Task<SubscriptionTriggerEvent> AddTriggerEventAsync(SubscriptionTriggerEvent triggerEvent, CancellationToken ct = default)
    {
        _context.SubscriptionTriggerEvents.Add(triggerEvent);
        await _context.SaveChangesAsync(ct);
        return triggerEvent;
    }

    public async Task UpdateTriggerEventAsync(SubscriptionTriggerEvent triggerEvent, CancellationToken ct = default)
    {
        _context.SubscriptionTriggerEvents.Update(triggerEvent);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<SubscriptionTriggerEvent>> QueryTriggerEventsAsync(int tenantId, SubscriptionTriggerQueryParameters parameters, CancellationToken ct = default)
    {
        var query = _context.SubscriptionTriggerEvents
            .AsNoTracking()
            .Include(t => t.Subscription)
            .ThenInclude(s => s!.Customer)
            .Where(t => t.TenantId == tenantId);

        if (parameters.SubscriptionId.HasValue)
            query = query.Where(t => t.SubscriptionId == parameters.SubscriptionId.Value);

        if (!string.IsNullOrWhiteSpace(parameters.EventType) &&
            !string.Equals(parameters.EventType, "All", StringComparison.OrdinalIgnoreCase))
        {
            var et = parameters.EventType.Trim();
            query = query.Where(t => t.EventType == et);
        }

        if (!string.IsNullOrWhiteSpace(parameters.DeliveryStatus) &&
            !string.Equals(parameters.DeliveryStatus, "All", StringComparison.OrdinalIgnoreCase))
        {
            var ds = parameters.DeliveryStatus.Trim();
            query = query.Where(t => t.DeliveryStatus == ds);
        }

        var page = Math.Max(1, parameters.PageNumber);
        var pageSize = Math.Clamp(parameters.PageSize, 1, 100);
        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(t => t.EventDateUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<SubscriptionTriggerEvent>(items, totalCount, page, pageSize);
    }

    public async Task<List<SubscriptionTriggerEvent>> GetFailedTriggersForRetryAsync(DateTime nowUtc, int maxRetryCount = 5, int batchSize = 50, CancellationToken ct = default)
    {
        return await _context.SubscriptionTriggerEvents
            .Include(t => t.Subscription)
            .ThenInclude(s => s!.Customer)
            .Where(t => (t.DeliveryStatus == "Failed" || t.EmailDeliveryStatus == "Failed") &&
                        t.RetryCount < maxRetryCount &&
                        (!t.NextRetryAtUtc.HasValue || t.NextRetryAtUtc.Value <= nowUtc) &&
                        (!t.LockedUntilUtc.HasValue || t.LockedUntilUtc.Value <= nowUtc))
            .OrderBy(t => t.NextRetryAtUtc ?? t.CreatedAtUtc)
            .Take(batchSize)
            .ToListAsync(ct);
    }

    public async Task<List<SubscriptionTriggerEvent>> ClaimFailedTriggersForRetryAsync(
        string instanceId,
        TimeSpan leaseDuration,
        DateTime nowUtc,
        int maxRetryCount = 5,
        int batchSize = 50,
        CancellationToken ct = default)
    {
        var leaseUntil = nowUtc.Add(leaseDuration);

        var candidateIds = await _context.SubscriptionTriggerEvents
            .Where(t => (t.DeliveryStatus == "Failed" || t.EmailDeliveryStatus == "Failed") &&
                        t.RetryCount < maxRetryCount &&
                        (!t.NextRetryAtUtc.HasValue || t.NextRetryAtUtc.Value <= nowUtc) &&
                        (!t.LockedUntilUtc.HasValue || t.LockedUntilUtc.Value <= nowUtc))
            .OrderBy(t => t.NextRetryAtUtc ?? t.CreatedAtUtc)
            .Take(batchSize)
            .Select(t => t.Id)
            .ToListAsync(ct);

        if (candidateIds.Count == 0)
        {
            return new List<SubscriptionTriggerEvent>();
        }

        if (_context.Database.IsRelational())
        {
            var claimedCount = await _context.SubscriptionTriggerEvents
                .Where(t => candidateIds.Contains(t.Id) &&
                            (t.DeliveryStatus == "Failed" || t.EmailDeliveryStatus == "Failed") &&
                            t.RetryCount < maxRetryCount &&
                            (!t.NextRetryAtUtc.HasValue || t.NextRetryAtUtc.Value <= nowUtc) &&
                            (!t.LockedUntilUtc.HasValue || t.LockedUntilUtc.Value <= nowUtc))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(t => t.LockedByInstance, instanceId)
                    .SetProperty(t => t.LockedUntilUtc, leaseUntil),
                    ct);

            if (claimedCount == 0)
            {
                return new List<SubscriptionTriggerEvent>();
            }

            return await _context.SubscriptionTriggerEvents
                .Include(t => t.Subscription)
                .ThenInclude(s => s!.Customer)
                .Where(t => candidateIds.Contains(t.Id) && t.LockedByInstance == instanceId)
                .OrderBy(t => t.NextRetryAtUtc ?? t.CreatedAtUtc)
                .ToListAsync(ct);
        }

        var candidates = await _context.SubscriptionTriggerEvents
            .Include(t => t.Subscription)
            .ThenInclude(s => s!.Customer)
            .Where(t => candidateIds.Contains(t.Id) &&
                        (!t.LockedUntilUtc.HasValue || t.LockedUntilUtc.Value <= nowUtc))
            .OrderBy(t => t.NextRetryAtUtc ?? t.CreatedAtUtc)
            .ToListAsync(ct);

        foreach (var item in candidates)
        {
            item.LockedByInstance = instanceId;
            item.LockedUntilUtc = leaseUntil;
        }

        if (candidates.Count > 0)
        {
            await _context.SaveChangesAsync(ct);
        }

        return candidates;
    }
}
