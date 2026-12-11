using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Domain.Entities;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class InvoiceRepository : IInvoiceRepository
{
    private readonly BillingDbContext _dbContext;

    public InvoiceRepository(BillingDbContext dbContext)
    {
        _dbContext = dbContext;
    }

        public async Task<Invoice?> GetByIdAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        var invoice = await _dbContext.Invoices
            .Include(i => i.Customer)
            .Include(i => i.Items)
                .ThenInclude(item => item.Product)
            .Include(i => i.PaymentAllocations)
            .Include(i => i.CreditNotes)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId, cancellationToken);
            
        if (invoice != null && invoice.Items != null)
        {
            invoice.Items = invoice.Items.OrderBy(item => item.SortOrder).ToList();
        }
        
        return invoice;
    }

    public async Task<Invoice?> GetByIdForUpdateAsync(int id, int tenantId)
    {
        return await _dbContext.Invoices
            .Include(i => i.Customer)
            .Include(i => i.Items)
                .ThenInclude(item => item.Product)
            .Include(i => i.PaymentAllocations)
            .Include(i => i.CreditNotes)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId);
    }

    public async Task<Invoice?> GetByInvoiceNumberAsync(string invoiceNumber, int tenantId)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber)) return null;
        var norm = invoiceNumber.Trim().ToUpperInvariant();
        return await _dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.Items)
                .ThenInclude(item => item.Product)
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.InvoiceNumber.ToUpper() == norm);
    }

    public async Task<List<Invoice>> GetEligibleInvoicesAsync(int tenantId, string? search = null, int? customerId = null)
    {
        var query = _dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Where(i => i.TenantId == tenantId);

        if (customerId.HasValue && customerId.Value > 0)
        {
            query = query.Where(i => i.CustomerId == customerId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(i =>
                i.InvoiceNumber.ToLower().Contains(s) ||
                (i.Customer != null && i.Customer.Name.ToLower().Contains(s)) ||
                (i.Reference != null && i.Reference.ToLower().Contains(s)));
        }

        var invoices = await query
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.Id)
            .ToListAsync();

        return invoices
            .Where(i => i.IsEligibleForPayment(out _))
            .ToList();
    }

    public async Task<List<Invoice>> GetAllAsync(int tenantId)
    {
        return await _dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.Items)
            .Where(i => i.TenantId == tenantId)
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.Id)
            .ToListAsync();
    }

    public async Task<Invoice> AddAsync(Invoice invoice)
    {
        if (invoice.BalanceAmount == 0m && invoice.PaidAmount == 0m && invoice.TotalAmount > 0m)
        {
            invoice.BalanceAmount = Math.Round(invoice.TotalAmount, 2, MidpointRounding.AwayFromZero);
        }

        await _dbContext.Invoices.AddAsync(invoice);
        await _dbContext.SaveChangesAsync();
        return invoice;
    }
    public async Task<Invoice> UpdateAsync(Invoice invoice, CancellationToken cancellationToken = default)
    {
        invoice.UpdatedAtUtc = DateTime.UtcNow;

        var entry = _dbContext.Entry(invoice);
        Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<Invoice> targetEntry;

        if (entry.State == EntityState.Detached)
        {
            var existing = _dbContext.Invoices.Local.FirstOrDefault(i => i.Id == invoice.Id)
                ?? await _dbContext.Invoices.FirstOrDefaultAsync(i => i.Id == invoice.Id && i.TenantId == invoice.TenantId, cancellationToken);

            if (existing != null)
            {
                targetEntry = _dbContext.Entry(existing);
                var originalRowVersion = targetEntry.Property(i => i.RowVersion).OriginalValue;
                invoice.RowVersion = DateTime.UtcNow;
                targetEntry.CurrentValues.SetValues(invoice);
                targetEntry.Property(i => i.RowVersion).OriginalValue = originalRowVersion;
            }
            else
            {
                invoice.RowVersion = DateTime.UtcNow;
                _dbContext.Invoices.Attach(invoice);
                entry.State = EntityState.Modified;
                targetEntry = entry;
            }
        }
        else
        {
            invoice.RowVersion = DateTime.UtcNow;
            targetEntry = entry;
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            foreach (var failedEntry in ex.Entries)
            {
                var currentDbValues = await failedEntry.GetDatabaseValuesAsync(cancellationToken);
                if (currentDbValues == null)
                {
                    failedEntry.State = EntityState.Detached;
                    throw;
                }

                failedEntry.OriginalValues.SetValues(currentDbValues);
            }

            var retryValues = await targetEntry.GetDatabaseValuesAsync(cancellationToken);
            if (retryValues == null)
            {
                targetEntry.State = EntityState.Detached;
                throw;
            }

            targetEntry.OriginalValues.SetValues(retryValues);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return invoice;
    }

    public async Task<PagedResult<Invoice>> GetPagedAsync(int tenantId, InvoiceFilterRequest filter, CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Invoices
            .Include(i => i.Customer)
            .AsNoTracking()
            .Where(i => i.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var searchTerm = filter.SearchTerm.Trim().ToLower();
            query = query.Where(i => 
                (i.InvoiceNumber != null && i.InvoiceNumber.ToLower().Contains(searchTerm)) ||
                (i.Customer != null && i.Customer.Name.ToLower().Contains(searchTerm)) ||
                (i.Reference != null && i.Reference.ToLower().Contains(searchTerm)));
        }

        if (filter.CustomerId.HasValue)
            query = query.Where(i => i.CustomerId == filter.CustomerId.Value);

        if (filter.HideDrafts)
            query = query.Where(i => i.Status != "Draft");

        if (!string.IsNullOrWhiteSpace(filter.Status))
            query = query.Where(i => i.Status == filter.Status);

        if (filter.StartDate.HasValue)
            query = query.Where(i => i.InvoiceDate >= filter.StartDate.Value);

        if (filter.EndDate.HasValue)
            query = query.Where(i => i.InvoiceDate <= filter.EndDate.Value);

        if (!string.IsNullOrWhiteSpace(filter.Currency))
            query = query.Where(i => i.Currency == filter.Currency);

        if (!string.IsNullOrWhiteSpace(filter.PaymentState))
        {
            var pState = filter.PaymentState.Trim().ToLower();
            if (pState == "paid")
                query = query.Where(i => i.Status == "Paid");
            else if (pState == "partially paid")
                query = query.Where(i => i.Status == "Partially Paid");
            else if (pState == "unpaid")
                query = query.Where(i => i.Status == "Issued" && i.PaidAmount == 0);
            else if (pState == "outstanding")
                query = query.Where(i => i.BalanceAmount > 0 && (i.Status == "Issued" || i.Status == "Partially Paid" || i.Status == "Overdue"));
            else if (pState == "overdue")
                query = query.Where(i => i.Status == "Overdue" || (i.BalanceAmount > 0 && i.DueDate < DateTime.UtcNow.Date));
            else if (pState == "due soon")
            {
                var today = DateTime.UtcNow.Date;
                var dueSoonEndDate = today.AddDays(7);
                query = query.Where(i => i.Status != "Draft" && i.Status != "Voided" && i.Status != "Cancelled" && i.BalanceAmount > 0 && i.DueDate >= today && i.DueDate <= dueSoonEndDate);
            }
            else if (pState == "recently issued")
            {
                var recentEndDate = DateTime.UtcNow;
                var recentStartDate = DateTime.UtcNow.Date.AddDays(-30);
                query = query.Where(i => i.Status != "Draft" && i.Status != "Voided" && i.Status != "Cancelled" && i.InvoiceDate >= recentStartDate && i.InvoiceDate <= recentEndDate);
            }
        }

        if (filter.MinOutstandingAmount.HasValue)
            query = query.Where(i => i.BalanceAmount >= filter.MinOutstandingAmount.Value);
        if (filter.MaxOutstandingAmount.HasValue)
            query = query.Where(i => i.BalanceAmount <= filter.MaxOutstandingAmount.Value);
        if (filter.MinTotalAmount.HasValue)
            query = query.Where(i => i.TotalAmount >= filter.MinTotalAmount.Value);
        if (filter.MaxTotalAmount.HasValue)
            query = query.Where(i => i.TotalAmount <= filter.MaxTotalAmount.Value);

        var totalCount = await query.CountAsync(cancellationToken);

        bool isDesc = string.IsNullOrWhiteSpace(filter.SortOrder) || filter.SortOrder.ToLower() == "desc";
        var sortBy = filter.SortBy?.Trim().ToLower();

        query = sortBy switch
        {
            "invoicenumber" => isDesc ? query.OrderByDescending(i => i.InvoiceNumber) : query.OrderBy(i => i.InvoiceNumber),
            "totalamount" => isDesc ? query.OrderByDescending(i => i.TotalAmount) : query.OrderBy(i => i.TotalAmount),
            "balanceamount" => isDesc ? query.OrderByDescending(i => i.BalanceAmount) : query.OrderBy(i => i.BalanceAmount),
            _ => isDesc ? query.OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id) : query.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id),
        };

        var items = await query
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Invoice>(items, totalCount, filter.Page, filter.PageSize);
    }

    public Task<List<InvoiceSummaryDto>> GetSummaryAsync(int tenantId, CancellationToken cancellationToken = default)
        => GetSummaryAsync(tenantId, null, cancellationToken);

    public async Task<List<InvoiceSummaryDto>> GetSummaryAsync(int tenantId, int? customerId, CancellationToken cancellationToken = default)
    {
        var today = DateTime.UtcNow.Date;
        var recentStartDate = today.AddDays(-30);
        var recentEndDate = DateTime.UtcNow;
        var dueSoonEndDate = today.AddDays(7);
        var baseQuery = _dbContext.Invoices
            .Include(i => i.Customer)
            .AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Status != "Voided" && i.Status != "Cancelled");

        if (customerId.HasValue)
        {
            baseQuery = baseQuery.Where(i => i.CustomerId == customerId.Value && i.Status != "Draft");
        }

        var summaries = await baseQuery
            .GroupBy(i => !string.IsNullOrEmpty(i.Currency) ? i.Currency : "INR")
            .Select(g => new InvoiceSummaryDto
            {
                Currency = g.Key,
                TotalInvoiced = g.Sum(i => i.Status != "Draft" ? i.TotalAmount : 0),
                IssuedInvoiceCount = g.Count(i => i.Status != "Draft"),
                TotalPaid = g.Sum(i => i.PaidAmount),
                PaidInvoiceCount = g.Count(i => i.Status == "Paid"),
                TotalOutstanding = g.Sum(i => i.Status != "Draft" ? i.BalanceAmount : 0),
                OutstandingInvoiceCount = g.Count(i => i.Status != "Draft" && i.BalanceAmount > 0),
                UnpaidInvoiceCount = g.Count(i => i.Status == "Issued" && i.PaidAmount == 0),
                PartiallyPaidInvoiceCount = g.Count(i => i.Status == "Partially Paid"),
                DueDateInvoiceCount = g.Count(i => i.Status != "Draft" && i.BalanceAmount > 0 && i.DueDate >= today && i.DueDate <= dueSoonEndDate),
                RecentlyIssuedInvoiceCount = g.Count(i => i.Status != "Draft" && i.InvoiceDate >= recentStartDate && i.InvoiceDate <= recentEndDate),
                OverdueAmount = g.Sum(i => (i.Status == "Overdue" || (i.BalanceAmount > 0 && i.DueDate < DateTime.UtcNow.Date)) ? i.BalanceAmount : 0),
                OverdueCount = g.Count(i => i.Status == "Overdue" || (i.BalanceAmount > 0 && i.DueDate < DateTime.UtcNow.Date)),
                DraftCount = g.Count(i => i.Status == "Draft"),
                DraftAmount = g.Sum(i => i.Status == "Draft" ? i.TotalAmount : 0)
            })
            .ToListAsync(cancellationToken);

        return summaries;
    }
}








