using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts.Customer;

public class CreateCustomerInvitationRequest
{
    [Required(ErrorMessage = "Customer name is required.")]
    [MaxLength(256)]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Customer email is required.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? PhoneNumber { get; set; }
}

public class CustomerInvitationQueryParameters
{
    public string? Search { get; set; }
    public string? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public class CustomerInvitationDto
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? AcceptedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int? CustomerId { get; set; }
    public int? AcceptedByUserId { get; set; }
    public bool IsExpired { get; set; }
}

public class CustomerInvitationValidationDto
{
    public bool Valid { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class AcceptCustomerInvitationRequest
{
    [Required(ErrorMessage = "Full name is required.")]
    [MaxLength(256)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(256)]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Phone number is required.")]
    [MaxLength(64)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm password is required.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class AcceptCustomerInvitationResultDto
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public int UserId { get; set; }
    public int TenantId { get; set; }
    public string TenantName { get; set; } = string.Empty;
}
