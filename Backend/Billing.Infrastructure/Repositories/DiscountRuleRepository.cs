using Billing.Application.Interfaces;
using Billing.Domain.Entities;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class DiscountRuleRepository : IDiscountRuleRepository
{
    private readonly BillingDbContext _context;

    public DiscountRuleRepository(BillingDbContext context)
    {
        _context = context;
    }

    public async Task<DiscountRule?> GetByIdAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        var rule = await _context.DiscountRules
            .FirstOrDefaultAsync(r => r.Id == id && r.TenantId == tenantId, cancellationToken);
        if (rule != null && DeactivateIfExpired(rule, DateTime.UtcNow))
            await _context.SaveChangesAsync(cancellationToken);
        return rule;
    }

    public async Task<DiscountRule?> GetByCodeAsync(string code, int tenantId, CancellationToken cancellationToken = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var rule = await _context.DiscountRules
            .FirstOrDefaultAsync(r => r.Code == normalized && r.TenantId == tenantId, cancellationToken);
        if (rule != null && DeactivateIfExpired(rule, DateTime.UtcNow))
            await _context.SaveChangesAsync(cancellationToken);
        return rule;
    }

    public async Task<(List<DiscountRule> Items, int TotalCount)> GetPagedAsync(
        int tenantId,
        int page,
        int pageSize,
        bool? activeOnly,
        CancellationToken cancellationToken = default)
    {
        await DeactivateExpiredRulesAsync(tenantId, cancellationToken);
        var query = _context.DiscountRules
            .Where(r => r.TenantId == tenantId);

        if (activeOnly.HasValue)
        {
            query = activeOnly.Value
                ? query.Where(r => r.Status == "Active")
                : query.Where(r => r.Status != "Active");
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    private async Task DeactivateExpiredRulesAsync(int tenantId, CancellationToken cancellationToken)
    {
        var todayUtc = DateTime.UtcNow.Date;
        var expiredRules = await _context.DiscountRules
            .Where(r => r.TenantId == tenantId && r.Status == "Active" && r.EndDateUtc.HasValue && r.EndDateUtc.Value < todayUtc)
            .ToListAsync(cancellationToken);
        if (expiredRules.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var rule in expiredRules)
            MarkInactive(rule, now);
        await _context.SaveChangesAsync(cancellationToken);
    }

    private static bool DeactivateIfExpired(DiscountRule rule, DateTime now)
    {
        if (!IsExpired(rule, now.Date)) return false;
        MarkInactive(rule, now);
        return true;
    }

    private static bool IsExpired(DiscountRule rule, DateTime todayUtc) =>
        string.Equals(rule.Status, "Active", StringComparison.OrdinalIgnoreCase)
        && rule.EndDateUtc.HasValue
        && rule.EndDateUtc.Value.Date < todayUtc.Date;

    private static void MarkInactive(DiscountRule rule, DateTime now)
    {
        rule.Status = "Inactive";
        rule.UpdatedAtUtc = now;
        rule.RowVersion = now;
    }

    public async Task<DiscountRule> AddAsync(DiscountRule rule, CancellationToken cancellationToken = default)
    {
        await _context.DiscountRules.AddAsync(rule, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return rule;
    }

    public async Task UpdateAsync(DiscountRule rule, CancellationToken cancellationToken = default)
    {
        _context.DiscountRules.Update(rule);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(DiscountRule rule, CancellationToken cancellationToken = default)
    {
        _context.DiscountRules.Remove(rule);
        await _context.SaveChangesAsync(cancellationToken);
    }
}
