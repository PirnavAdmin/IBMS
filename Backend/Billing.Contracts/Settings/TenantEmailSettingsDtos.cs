using System;
using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts.Settings;

/// <summary>
/// DTO representing tenant-isolated email configuration returned to authenticated clients.
/// Stored passwords and cryptographic secrets are strictly omitted.
/// </summary>
public class TenantEmailSettingDto
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Provider { get; set; } = "Custom";
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public string Username { get; set; } = string.Empty;
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    public string EncryptionMode { get; set; } = "StartTls";
    public bool IsEnabled { get; set; } = true;
    public bool UseRegisteredEmail { get; set; } = true;
    public string RegisteredEmail { get; set; } = string.Empty;
    public bool IsVerified { get; set; } = false;
    public bool HasPasswordConfigured { get; set; }
    public DateTime? LastTestedAtUtc { get; set; }
    public string? LastTestStatus { get; set; }
    public string? LastTestError { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// Request payload to create or update a tenant's email sender configuration.
/// Supports both simplified OTP-verified sender setup and explicit SMTP relay overrides.
/// </summary>
public class SaveTenantEmailSettingRequest
{
    [MaxLength(64)]
    public string Provider { get; set; } = "Custom";

    [MaxLength(255)]
    public string SmtpHost { get; set; } = string.Empty;

    [Range(1, 65535, ErrorMessage = "SMTP Port must be between 1 and 65535.")]
    public int SmtpPort { get; set; } = 587;

    [MaxLength(255)]
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// Password or app-specific password (optional in OTP-verified mode).
    /// When updating an existing configuration, leaving this blank preserves the existing password.
    /// </summary>
    [MaxLength(256)]
    public string? Password { get; set; }

    [Required(ErrorMessage = "Sender Email (FromEmail) is required.")]
    [EmailAddress(ErrorMessage = "FromEmail must be a valid email address.")]
    [MaxLength(255)]
    public string FromEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Sender Name (FromName) is required.")]
    [MaxLength(255)]
    public string FromName { get; set; } = string.Empty;

    [MaxLength(32)]
    public string EncryptionMode { get; set; } = "StartTls";

    public bool IsEnabled { get; set; } = true;

    public bool? UseRegisteredEmail { get; set; }

    [MaxLength(16)]
    public string? OtpCode { get; set; }
}

/// <summary>
/// Request payload to test the SMTP connection and send a test message.
/// </summary>
public class TestEmailSettingRequest
{
    [Required(ErrorMessage = "Recipient email is required for the test.")]
    [EmailAddress(ErrorMessage = "Recipient email must be a valid email address.")]
    public string RecipientEmail { get; set; } = string.Empty;

    /// <summary>
    /// Optional overrides allowing testing before saving.
    /// </summary>
    public string? Provider { get; set; }
    public string? SmtpHost { get; set; }
    public int? SmtpPort { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? FromEmail { get; set; }
    public string? FromName { get; set; }
    public string? EncryptionMode { get; set; }
}

/// <summary>
/// Request payload to toggle sender mode or enable/disable status.
/// </summary>
public class UpdateEmailSettingStatusRequest
{
    public bool IsEnabled { get; set; } = true;
    public bool? UseRegisteredEmail { get; set; }
}

/// <summary>
/// Request payload to send an OTP to verify ownership of a custom sender email address.
/// </summary>
public class SendEmailSenderOtpRequest
{
    [Required(ErrorMessage = "Sender email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [MaxLength(255)]
    public string FromEmail { get; set; } = string.Empty;

    [MaxLength(255)]
    public string? FromName { get; set; }
}

/// <summary>
/// Response metadata returned after initiating sender email OTP verification.
/// </summary>
public class SendEmailSenderOtpResultDto
{
    public bool OtpRequired { get; set; } = true;
    public string TargetEmail { get; set; } = string.Empty;
    public string DetectedProvider { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int ExpiresInSeconds { get; set; } = 600;
}

/// <summary>
/// Request payload to verify an OTP code and persist the tenant's verified sender email.
/// </summary>
public class VerifyEmailSenderOtpRequest
{
    [Required(ErrorMessage = "Sender email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [MaxLength(255)]
    public string FromEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Sender display name is required.")]
    [MaxLength(255)]
    public string FromName { get; set; } = string.Empty;

    [Required(ErrorMessage = "OTP code is required.")]
    [MaxLength(16)]
    public string Otp { get; set; } = string.Empty;

    public bool UseRegisteredEmail { get; set; } = false;
}

/// <summary>
/// Status summary of the tenant's email configuration.
/// </summary>
public class EmailSettingStatusDto
{
    public bool IsConfigured { get; set; }
    public bool IsEnabled { get; set; }
    public bool UseRegisteredEmail { get; set; } = true;
    public string RegisteredEmail { get; set; } = string.Empty;
    public bool IsVerified { get; set; }
    public string? Provider { get; set; }
    public string? FromEmail { get; set; }
    public string? FromName { get; set; }
    public string? SmtpHost { get; set; }
    public int? SmtpPort { get; set; }
    public string? EncryptionMode { get; set; }
    public DateTime? LastTestedAtUtc { get; set; }
    public string? LastTestStatus { get; set; }
    public string? LastTestError { get; set; }
}

/// <summary>
/// Result of an SMTP test connection and dispatch attempt.
/// </summary>
public class TestEmailResultDto
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? ProviderResponse { get; set; }
    public DateTime TestedAtUtc { get; set; } = DateTime.UtcNow;
}
