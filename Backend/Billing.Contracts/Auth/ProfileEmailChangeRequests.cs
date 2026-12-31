using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts;

public class RequestProfileEmailChangeOtpRequest
{
    [Required(ErrorMessage = "New email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [MaxLength(254)]
    public string NewEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Current password is required.")]
    public string CurrentPassword { get; set; } = string.Empty;
}

public class ConfirmProfileEmailChangeRequest
{
    [Required(ErrorMessage = "New email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [MaxLength(254)]
    public string NewEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Verification OTP is required.")]
    [MaxLength(12)]
    public string Otp { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Name { get; set; }

    [MaxLength(50)]
    public string? Username { get; set; }
}
