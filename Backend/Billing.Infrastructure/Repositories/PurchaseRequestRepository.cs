using Billing.Application.Interfaces;
using Billing.Contracts.PurchaseRequest;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class PurchaseRequestRepository : IPurchaseRequestRepository
{
    private readonly BillingDbContext _context;

    public PurchaseRequestRepository(BillingDbContext context)
    {
        _context = context;
    }

    public async Task<PurchaseRequest?> GetByIdAsync(int id, int tenantId)
    {
        return await _context.PurchaseRequests
            .AsNoTracking()
            .Include(pr => pr.Customer)
            .Include(pr => pr.RequestedByUser)
            .Include(pr => pr.Quotation)
            .Include(pr => pr.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p!.PricingPlans)
            .FirstOrDefaultAsync(pr => pr.Id == id && pr.TenantId == tenantId);
    }

    public async Task<PurchaseRequest?> GetByIdForUpdateAsync(int id, int tenantId)
    {
        return await _context.PurchaseRequests
            .Include(pr => pr.Customer)
            .Include(pr => pr.RequestedByUser)
            .Include(pr => pr.Quotation)
            .Include(pr => pr.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p!.PricingPlans)
            .FirstOrDefaultAsync(pr => pr.Id == id && pr.TenantId == tenantId);
    }

    public async Task<PurchaseRequest?> GetByQuotationIdAsync(int quotationId, int tenantId)
    {
        return await _context.PurchaseRequests
            .Include(pr => pr.Items)
            .FirstOrDefaultAsync(pr => pr.TenantId == tenantId && pr.QuotationId == quotationId);
    }

    public async Task<string> GetNextRequestNumberAsync(int tenantId)
    {
        var prefix = $"PR-{DateTime.UtcNow:yyyyMM}-";
        var existingCodes = await _context.PurchaseRequests
            .AsNoTracking()
            .Where(pr => pr.TenantId == tenantId && pr.RequestNumber.StartsWith(prefix))
            .Select(pr => pr.RequestNumber)
            .ToListAsync();

        var maxNumber = 0;
        foreach (var code in existingCodes)
        {
            var suffix = code[prefix.Length..];
            if (int.TryParse(suffix, out var parsed) && parsed > maxNumber)
            {
                maxNumber = parsed;
            }
        }

        var next = maxNumber + 1;
        var candidate = $"{prefix}{next:0000}";
        while (await _context.PurchaseRequests.AnyAsync(pr => pr.TenantId == tenantId && pr.RequestNumber == candidate))
        {
            next++;
            candidate = $"{prefix}{next:0000}";
        }

        return candidate;
    }

    public async Task<int> GetPendingCountAsync(int tenantId)
    {
        return await _context.PurchaseRequests
            .AsNoTracking()
            .CountAsync(pr => pr.TenantId == tenantId &&
                (pr.Status == PurchaseRequestStatus.Pending || pr.Status == PurchaseRequestStatus.UnderReview));
    }

    public async Task<(List<PurchaseRequest> Items, int TotalCount)> GetPagedListAsync(
        int tenantId,
        PurchaseRequestQueryParameters query,
        int? customerId = null)
    {
        var q = _context.PurchaseRequests
            .AsNoTracking()
            .Include(pr => pr.Customer)
            .Include(pr => pr.RequestedByUser)
            .Include(pr => pr.Quotation)
            .Include(pr => pr.Items)
                .ThenInclude(i => i.Product)
            .Where(pr => pr.TenantId == tenantId);

        if (customerId.HasValue)
        {
            q = q.Where(pr => pr.CustomerId == customerId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            q = q.Where(pr =>
                pr.RequestNumber.ToLower().Contains(search) ||
                (pr.QuotationNumberSnapshot != null && pr.QuotationNumberSnapshot.ToLower().Contains(search)) ||
                (pr.Customer != null && (
                    pr.Customer.Name.ToLower().Contains(search) ||
                    (pr.Customer.CompanyName != null && pr.Customer.CompanyName.ToLower().Contains(search)) ||
                    pr.Customer.Email.ToLower().Contains(search))) ||
                pr.Items.Any(i => i.ItemNameSnapshot.ToLower().Contains(search) ||
                                  (i.ProductCodeSnapshot != null && i.ProductCodeSnapshot.ToLower().Contains(search))));
        }

        if (!string.IsNullOrWhiteSpace(query.Status) &&
            !string.Equals(query.Status, "All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedStatus = query.Status.Trim().Replace(" ", "", StringComparison.OrdinalIgnoreCase);
            if (Enum.TryParse<PurchaseRequestStatus>(normalizedStatus, true, out var statusEnum))
            {
                q = q.Where(pr => pr.Status == statusEnum);
            }
        }

        if (query.FromDate.HasValue)
        {
            var fromUtc = query.FromDate.Value.Date;
            q = q.Where(pr => pr.CreatedAtUtc >= fromUtc);
        }

        if (query.ToDate.HasValue)
        {
            var toUtc = query.ToDate.Value.Date.AddDays(1).AddTicks(-1);
            q = q.Where(pr => pr.CreatedAtUtc <= toUtc);
        }

        var totalCount = await q.CountAsync();

        var sortBy = (query.SortBy ?? "createdAt").Trim().ToLowerInvariant();
        var isAsc = string.Equals(query.SortOrder, "asc", StringComparison.OrdinalIgnoreCase);

        q = sortBy switch
        {
            "requestnumber" => isAsc ? q.OrderBy(pr => pr.RequestNumber) : q.OrderByDescending(pr => pr.RequestNumber),
            "customer" or "customername" => isAsc
                ? q.OrderBy(pr => pr.Customer != null ? pr.Customer.Name : string.Empty)
                : q.OrderByDescending(pr => pr.Customer != null ? pr.Customer.Name : string.Empty),
            "status" => isAsc ? q.OrderBy(pr => pr.Status) : q.OrderByDescending(pr => pr.Status),
            "quantity" => isAsc
                ? q.OrderBy(pr => pr.Items.Select(i => i.Quantity).FirstOrDefault())
                : q.OrderByDescending(pr => pr.Items.Select(i => i.Quantity).FirstOrDefault()),
            _ => isAsc ? q.OrderBy(pr => pr.CreatedAtUtc).ThenBy(pr => pr.Id) : q.OrderByDescending(pr => pr.CreatedAtUtc).ThenByDescending(pr => pr.Id)
        };

        var pageNumber = query.PageNumber < 1 ? 1 : query.PageNumber;
        var pageSize = query.PageSize < 1 ? 10 : (query.PageSize > 100 ? 100 : query.PageSize);

        var items = await q
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<PurchaseRequest> AddAsync(PurchaseRequest entity)
    {
        await _context.PurchaseRequests.AddAsync(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task<PurchaseRequest> UpdateAsync(PurchaseRequest entity)
    {
        entity.UpdatedAtUtc = DateTime.UtcNow;
        entity.RowVersion = DateTime.UtcNow;
        if (_context.Entry(entity).State == EntityState.Detached)
        {
            _context.PurchaseRequests.Update(entity);
        }
        await _context.SaveChangesAsync();
        return entity;
    }
}
