using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Domain.Entities;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class CustomerRepository : ICustomerRepository
{
    private readonly BillingDbContext _context;

    public CustomerRepository(BillingDbContext context)
    {
        _context = context;
    }

    public async Task<Customer?> GetByIdAsync(int id, int? tenantId = null)
    {
        var query = _context.Customers
            .AsNoTracking().Include(c => c.Invoices)
            .Include(c => c.Addresses)
            .Where(c => c.Id == id);

        if (tenantId.HasValue && tenantId.Value > 0)
        {
            query = query.Where(c => c.TenantId == tenantId.Value);
        }

        return await query.FirstOrDefaultAsync();
    }

    public async Task<Customer?> GetByIdForUpdateAsync(int id, int? tenantId = null)
    {
        var query = _context.Customers
            .Include(c => c.Addresses)
            .Where(c => c.Id == id);

        if (tenantId.HasValue && tenantId.Value > 0)
        {
            query = query.Where(c => c.TenantId == tenantId.Value);
        }

        return await query.FirstOrDefaultAsync();
    }

    public async Task<Customer?> GetByEmailAsync(string email, int? tenantId = null)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var query = _context.Customers
            .AsNoTracking()
            .Include(c => c.Addresses)
            .Where(c => c.Email.ToLower() == normalizedEmail);

        if (tenantId.HasValue && tenantId.Value > 0)
        {
            query = query.Where(c => c.TenantId == tenantId.Value);
        }

        return await query.FirstOrDefaultAsync();
    }

    public async Task<Customer?> GetByPhoneAsync(string phone, int? tenantId = null)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;

        var cleanPhone = phone.Trim();
        var digits = new string(cleanPhone.Where(char.IsDigit).ToArray());

        var query = _context.Customers
            .AsNoTracking()
            .Include(c => c.Addresses)
            .Where(c => c.Phone != null && c.Phone != "");

        if (tenantId.HasValue && tenantId.Value > 0)
        {
            query = query.Where(c => c.TenantId == tenantId.Value);
        }

        var candidates = await query.ToListAsync();
        return candidates.FirstOrDefault(c =>
        {
            if (string.IsNullOrWhiteSpace(c.Phone)) return false;
            var cPhone = c.Phone.Trim();
            if (string.Equals(cPhone, cleanPhone, StringComparison.OrdinalIgnoreCase)) return true;

            var cDigits = new string(cPhone.Where(char.IsDigit).ToArray());
            if (string.IsNullOrEmpty(cDigits) || string.IsNullOrEmpty(digits)) return false;
            if (cDigits == digits) return true;

            var bothHavePlus = cleanPhone.StartsWith("+") && cPhone.StartsWith("+");
            if (bothHavePlus) return false;

            if (digits.Length >= 10 && cDigits.Length >= 10)
            {
                var last10A = digits.Substring(digits.Length - 10);
                var last10B = cDigits.Substring(cDigits.Length - 10);
                if (last10A == last10B) return true;
            }

            return false;
        });
    }

    public async Task<Customer?> GetByCodeAsync(string customerCode, int? tenantId = null)
    {
        var normalizedCode = customerCode.Trim().ToLowerInvariant();
        var query = _context.Customers
            .AsNoTracking()
            .Include(c => c.Addresses)
            .Where(c => c.CustomerCode.ToLower() == normalizedCode);

        if (tenantId.HasValue && tenantId.Value > 0)
        {
            query = query.Where(c => c.TenantId == tenantId.Value);
        }

        return await query.FirstOrDefaultAsync();
    }

    public async Task<(List<Customer> Items, int TotalCount)> GetPagedListAsync(int? tenantId, CustomerQueryParameters query)
    {
        var queryable = _context.Customers
            .AsNoTracking().Include(c => c.Invoices)
            .Include(c => c.Addresses)
            .AsQueryable();

        if (tenantId.HasValue && tenantId.Value > 0)
        {
            queryable = queryable.Where(c => c.TenantId == tenantId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            queryable = queryable.Where(c =>
                c.CustomerCode.ToLower().Contains(search) ||
                c.Name.ToLower().Contains(search) ||
                c.Email.ToLower().Contains(search) ||
                (c.Phone != null && c.Phone.ToLower().Contains(search)) ||
                (c.CompanyName != null && c.CompanyName.ToLower().Contains(search)) ||
                (c.TaxId != null && c.TaxId.ToLower().Contains(search)));
        }

        if (query.IsActive.HasValue)
        {
            var targetStatus = query.IsActive.Value ? "Active" : "Inactive";
            queryable = queryable.Where(c => c.Status == targetStatus);
        }

        if (!string.IsNullOrWhiteSpace(query.CustomerType) && !string.Equals(query.CustomerType.Trim(), "all", StringComparison.OrdinalIgnoreCase))
        {
            var customerType = query.CustomerType.Trim();
            queryable = queryable.Where(c => c.CustomerType.ToLower() == customerType.ToLower());
        }

        var effectiveTaxFilter = !string.IsNullOrWhiteSpace(query.TaxRegistration)
            ? query.TaxRegistration.Trim()
            : (!string.IsNullOrWhiteSpace(query.TaxId) ? query.TaxId.Trim() : null);

        if (!string.IsNullOrWhiteSpace(effectiveTaxFilter) && !string.Equals(effectiveTaxFilter, "all", StringComparison.OrdinalIgnoreCase))
        {
            var taxLower = effectiveTaxFilter.ToLower();
            if (taxLower is "registered" or "yes" or "true")
            {
                // Non-GST customers may still have a PAN stored in TaxId. A GSTIN
                // is 15 characters, while PAN-only identifiers are not registered.
                queryable = queryable.Where(c => c.TaxId != null && c.TaxId.Length == 15);
            }
            else if (taxLower is "unregistered" or "no" or "false")
            {
                queryable = queryable.Where(c => c.TaxId == null || c.TaxId.Length != 15);
            }
            else
            {
                queryable = queryable.Where(c => c.TaxId != null && c.TaxId.ToLower().Contains(taxLower));
            }
        }

        if (!string.IsNullOrWhiteSpace(query.Outstanding) && !string.Equals(query.Outstanding.Trim(), "all", StringComparison.OrdinalIgnoreCase))
        {
            var outLower = query.Outstanding.Trim().ToLower().Replace("-", "").Replace("_", "").Replace(" ", "");
            if (outLower is "hasbalance" or "withbalance" or "unpaid" or "yes" or "true" or "hasoutstanding")
            {
                queryable = queryable.Where(c => c.Invoices.Any(i => i.TenantId == c.TenantId && i.Status != "Draft" && i.Status != "Cancelled" && i.Status != "Void" && i.BalanceAmount > 0));
            }
            else if (outLower is "none" or "nobalance" or "paid" or "zero" or "no" or "false" or "nooutstanding")
            {
                queryable = queryable.Where(c => !c.Invoices.Any(i => i.TenantId == c.TenantId && i.Status != "Draft" && i.Status != "Cancelled" && i.Status != "Void" && i.BalanceAmount > 0));
            }
        }

        var isAscending = string.Equals(query.SortOrder, "asc", StringComparison.OrdinalIgnoreCase);
        var sortBy = (query.SortBy ?? "createdat").Trim().ToLowerInvariant();

        queryable = sortBy switch
        {
            "code" or "customercode" => isAscending ? queryable.OrderBy(c => c.CustomerCode) : queryable.OrderByDescending(c => c.CustomerCode),
            "name" => isAscending ? queryable.OrderBy(c => c.Name) : queryable.OrderByDescending(c => c.Name),
            "email" => isAscending ? queryable.OrderBy(c => c.Email) : queryable.OrderByDescending(c => c.Email),
            "companyname" => isAscending ? queryable.OrderBy(c => c.CompanyName) : queryable.OrderByDescending(c => c.CompanyName),
            "updatedat" => isAscending ? queryable.OrderBy(c => c.UpdatedAtUtc) : queryable.OrderByDescending(c => c.UpdatedAtUtc),
            _ => isAscending ? queryable.OrderBy(c => c.CreatedAtUtc) : queryable.OrderByDescending(c => c.CreatedAtUtc)
        };

        var totalCount = await queryable.CountAsync();
        var skip = (query.PageNumber - 1) * query.PageSize;
        var items = await queryable.Skip(skip).Take(query.PageSize).ToListAsync();

        return (items, totalCount);
    }

    public async Task AddAsync(Customer customer)
    {
        customer.Tenant = null;
        foreach (var address in customer.Addresses)
        {
            address.Tenant = null;
        }

        await _context.Customers.AddAsync(customer);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsDuplicateKeyException(ex))
        {
            foreach (var address in customer.Addresses)
            {
                _context.Entry(address).State = EntityState.Detached;
            }
            _context.Entry(customer).State = EntityState.Detached;

            throw new Billing.Application.Common.DuplicateCustomerCodeException(
                $"Customer with code '{customer.CustomerCode}' already exists for this tenant.", ex);
        }
    }

    public async Task UpdateAsync(Customer customer)
    {
        // Reuse any already-tracked Customer instance for the same Id instead of attaching a second instance.
        var tracked = _context.Customers.Local.FirstOrDefault(c => c.Id == customer.Id);
        if (tracked != null && !ReferenceEquals(tracked, customer))
        {
            _context.Entry(tracked).CurrentValues.SetValues(customer);
            if (customer.RowVersion != default)
            {
                _context.Entry(tracked).Property(c => c.RowVersion).OriginalValue = customer.RowVersion;
            }

            if (!_context.Entry(tracked).Collection(c => c.Addresses).IsLoaded)
            {
                await _context.Entry(tracked).Collection(c => c.Addresses).LoadAsync();
            }

            SyncAddresses(tracked, customer.Addresses);
        }
        else
        {
            var entry = _context.Entry(customer);
            if (entry.State == EntityState.Detached)
            {
                customer.Tenant = null;
                foreach (var address in customer.Addresses)
                {
                    address.Tenant = null;
                }
                _context.Customers.Update(customer);
            }
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new Billing.Application.Common.ConcurrencyConflictException(
                "The customer record has been modified by another process. Please reload and try again.", ex);
        }
        catch (DbUpdateException ex) when (IsDuplicateKeyException(ex))
        {
            throw new Billing.Application.Common.DuplicateCustomerCodeException(
                $"Customer with code '{customer.CustomerCode}' already exists for this tenant.", ex);
        }
    }

    private void SyncAddresses(Customer tracked, ICollection<CustomerAddress>? incomingAddresses)
    {
        if (incomingAddresses == null) return;

        var incomingById = incomingAddresses
            .Where(a => a.Id > 0)
            .ToDictionary(a => a.Id);

        var toRemove = tracked.Addresses
            .Where(existing => existing.Id <= 0 || !incomingById.ContainsKey(existing.Id))
            .ToList();

        foreach (var stale in toRemove)
        {
            tracked.Addresses.Remove(stale);
        }

        foreach (var incoming in incomingAddresses)
        {
            if (incoming.Id > 0)
            {
                var existing = tracked.Addresses.FirstOrDefault(a => a.Id == incoming.Id);
                if (existing != null)
                {
                    _context.Entry(existing).CurrentValues.SetValues(incoming);
                    continue;
                }
            }

            tracked.Addresses.Add(new CustomerAddress
            {
                TenantId = incoming.TenantId > 0 ? incoming.TenantId : tracked.TenantId,
                CustomerId = tracked.Id,
                AddressType = incoming.AddressType,
                AddressLine1 = incoming.AddressLine1,
                AddressLine2 = incoming.AddressLine2,
                City = incoming.City,
                State = incoming.State,
                PostalCode = incoming.PostalCode,
                Country = incoming.Country,
                IsDefaultStatus = incoming.IsDefaultStatus,
                CreatedAtUtc = incoming.CreatedAtUtc,
                UpdatedAtUtc = incoming.UpdatedAtUtc
            });
        }
    }

    private static bool IsDuplicateKeyException(DbUpdateException ex)
    {
        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("IX_Customers_TenantId_CustomerCode", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<bool> ExistsAsync(int id, int? tenantId = null)
    {
        var query = _context.Customers.Where(c => c.Id == id);
        if (tenantId.HasValue && tenantId.Value > 0)
        {
            query = query.Where(c => c.TenantId == tenantId.Value);
        }

        return await query.AnyAsync();
    }

    public async Task<string> GetNextCustomerCodeAsync(int tenantId, string prefix = "CUST-")
    {
        var existingCodes = await _context.Customers
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.CustomerCode.StartsWith(prefix))
            .Select(c => c.CustomerCode)
            .ToListAsync();

        var maxNumber = 0;
        foreach (var code in existingCodes)
        {
            var numberPart = code.Substring(prefix.Length).Trim();
            if (int.TryParse(numberPart, out var n) && n > maxNumber)
            {
                if (n < 100000)
                {
                    maxNumber = n;
                }
            }
        }

        var nextNumber = maxNumber + 1;
        var candidate = $"{prefix}{nextNumber:D3}";

        while (await _context.Customers.AnyAsync(c => c.TenantId == tenantId && c.CustomerCode == candidate))
        {
            nextNumber++;
            candidate = $"{prefix}{nextNumber:D3}";
        }

        return candidate;
    }
}
