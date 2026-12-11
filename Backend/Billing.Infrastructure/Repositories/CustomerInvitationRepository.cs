using System.Collections.Concurrent;
using Billing.Application.Interfaces;
using Billing.Contracts.Customer;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class CustomerInvitationRepository : ICustomerInvitationRepository
{
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> _consumeLocks = new();
    private readonly BillingDbContext _context;

    public CustomerInvitationRepository(BillingDbContext context)
    {
        _context = context;
    }

    public async Task<CustomerInvitation?> GetByIdAsync(int id, int? tenantId = null)
    {
        var query = _context.CustomerInvitations
            .Include(ci => ci.Tenant)
            .Where(ci => ci.Id == id);

        if (tenantId.HasValue && tenantId.Value > 0)
        {
            query = query.Where(ci => ci.TenantId == tenantId.Value);
        }

        return await query.FirstOrDefaultAsync();
    }

    public async Task<CustomerInvitation?> GetByTokenHashAsync(string tokenHash)
    {
        if (string.IsNullOrWhiteSpace(tokenHash)) return null;

        return await _context.CustomerInvitations
            .AsNoTracking()
            .Include(ci => ci.Tenant)
            .FirstOrDefaultAsync(ci => ci.TokenHash == tokenHash);
    }

    public async Task<CustomerInvitation?> GetPendingByEmailAsync(int tenantId, string normalizedEmail)
    {
        return await _context.CustomerInvitations
            .Include(ci => ci.Tenant)
            .Where(ci => ci.TenantId == tenantId &&
                         ci.Email == normalizedEmail &&
                         ci.Status == CustomerInvitationStatus.Pending)
            .OrderByDescending(ci => ci.CreatedAtUtc)
            .FirstOrDefaultAsync();
    }

    public async Task<(List<CustomerInvitation> Items, int TotalCount)> GetPagedByTenantAsync(
        int tenantId,
        CustomerInvitationQueryParameters query)
    {
        var baseQuery = _context.CustomerInvitations
            .AsNoTracking()
            .Include(ci => ci.Tenant)
            .Where(ci => ci.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(ci =>
                ci.CustomerName.ToLower().Contains(term) ||
                ci.Email.ToLower().Contains(term) ||
                (ci.PhoneNumber != null && ci.PhoneNumber.ToLower().Contains(term)));
        }

        var nowUtc = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(query.Status) &&
            Enum.TryParse<CustomerInvitationStatus>(query.Status.Trim(), true, out var statusFilter))
        {
            if (statusFilter == CustomerInvitationStatus.Expired)
            {
                baseQuery = baseQuery.Where(ci =>
                    ci.Status == CustomerInvitationStatus.Expired ||
                    (ci.Status == CustomerInvitationStatus.Pending && ci.ExpiresAtUtc <= nowUtc));
            }
            else if (statusFilter == CustomerInvitationStatus.Pending)
            {
                baseQuery = baseQuery.Where(ci =>
                    ci.Status == CustomerInvitationStatus.Pending && ci.ExpiresAtUtc > nowUtc);
            }
            else
            {
                baseQuery = baseQuery.Where(ci => ci.Status == statusFilter);
            }
        }

        var totalCount = await baseQuery.CountAsync();

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var items = await baseQuery
            .OrderByDescending(ci => ci.CreatedAtUtc)
            .ThenByDescending(ci => ci.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task AddAsync(CustomerInvitation invitation)
    {
        await _context.CustomerInvitations.AddAsync(invitation);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(CustomerInvitation invitation)
    {
        _context.CustomerInvitations.Update(invitation);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(CustomerInvitation invitation)
    {
        _context.CustomerInvitations.Remove(invitation);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> TryConsumeAndCompleteAsync(
        int invitationId,
        string tokenHash,
        DateTime nowUtc,
        Func<CustomerInvitation, Task<(int UserId, int CustomerId)>> onAcquired)
    {
        if (_context.Database.IsRelational())
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var claimed = await _context.CustomerInvitations
                .Where(ci => ci.Id == invitationId &&
                             ci.TokenHash == tokenHash &&
                             ci.Status == CustomerInvitationStatus.Pending &&
                             ci.ExpiresAtUtc > nowUtc)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(ci => ci.Status, CustomerInvitationStatus.Accepted)
                    .SetProperty(ci => ci.AcceptedAtUtc, nowUtc)
                    .SetProperty(ci => ci.UpdatedAtUtc, nowUtc));

            if (claimed != 1)
            {
                await transaction.RollbackAsync();
                return false;
            }

            var invitation = await _context.CustomerInvitations
                .Include(ci => ci.Tenant)
                .AsNoTracking()
                .FirstOrDefaultAsync(ci => ci.Id == invitationId);

            if (invitation == null)
            {
                await transaction.RollbackAsync();
                return false;
            }

            var (userId, customerId) = await onAcquired(invitation);

            await _context.CustomerInvitations
                .Where(ci => ci.Id == invitationId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(ci => ci.AcceptedByUserId, userId)
                    .SetProperty(ci => ci.CustomerId, customerId)
                    .SetProperty(ci => ci.UpdatedAtUtc, DateTime.UtcNow));

            await transaction.CommitAsync();
            return true;
        }

        var gate = _consumeLocks.GetOrAdd(invitationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            var entity = await _context.CustomerInvitations
                .Include(ci => ci.Tenant)
                .FirstOrDefaultAsync(ci => ci.Id == invitationId);

            if (entity != null)
            {
                await _context.Entry(entity).ReloadAsync();
            }

            if (entity == null ||
                !string.Equals(entity.TokenHash, tokenHash, StringComparison.Ordinal) ||
                entity.Status != CustomerInvitationStatus.Pending ||
                entity.ExpiresAtUtc <= nowUtc)
            {
                return false;
            }

            entity.Status = CustomerInvitationStatus.Accepted;
            entity.AcceptedAtUtc = nowUtc;
            entity.UpdatedAtUtc = nowUtc;
            await _context.SaveChangesAsync();

            try
            {
                var (userId, customerId) = await onAcquired(entity);
                entity.AcceptedByUserId = userId;
                entity.CustomerId = customerId;
                entity.UpdatedAtUtc = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                return true;
            }
            catch
            {
                entity.Status = CustomerInvitationStatus.Pending;
                entity.AcceptedAtUtc = null;
                entity.UpdatedAtUtc = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }
}
