using Billing.Contracts.Customer;
using Billing.Domain.Entities;

namespace Billing.Application.Interfaces;

public interface ICustomerInvitationRepository
{
    Task<CustomerInvitation?> GetByIdAsync(int id, int? tenantId = null);

    Task<CustomerInvitation?> GetByTokenHashAsync(string tokenHash);

    Task<CustomerInvitation?> GetPendingByEmailAsync(int tenantId, string normalizedEmail);

    Task<(List<CustomerInvitation> Items, int TotalCount)> GetPagedByTenantAsync(
        int tenantId,
        CustomerInvitationQueryParameters query);

    Task AddAsync(CustomerInvitation invitation);

    Task UpdateAsync(CustomerInvitation invitation);

    Task DeleteAsync(CustomerInvitation invitation);

    /// <summary>
    /// Atomically transitions a matching Pending, non-expired invitation to Accepted inside
    /// a concurrency-safe boundary (DB transaction on relational providers; keyed lock otherwise),
    /// ensuring simultaneous requests cannot consume the same invitation twice.
    /// </summary>
    Task<bool> TryConsumeAndCompleteAsync(
        int invitationId,
        string tokenHash,
        DateTime nowUtc,
        Func<CustomerInvitation, Task<(int UserId, int CustomerId)>> onAcquired);
}
