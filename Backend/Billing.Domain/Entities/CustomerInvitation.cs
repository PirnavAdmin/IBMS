using Billing.Domain.Enums;

namespace Billing.Domain.Entities;

public class CustomerInvitation
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public string CustomerName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? PhoneNumber { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public CustomerInvitationStatus Status { get; set; } = CustomerInvitationStatus.Pending;

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? AcceptedAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    public int? CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }

    public int? AcceptedByUserId { get; set; }
    public User? AcceptedByUser { get; set; }

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public DateTime RowVersion { get; set; } = DateTime.UtcNow;
}
