using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Settings;
using Billing.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Services;

public class TenantEmailSettingService : ITenantEmailSettingService
{
    private sealed record SenderOtpEntry(string OtpCode, DateTime ExpiresAtUtc, int FailedAttempts);
    private static readonly ConcurrentDictionary<string, SenderOtpEntry> _otpStore = new(StringComparer.OrdinalIgnoreCase);

    private readonly ITenantEmailSettingRepository _settingRepository;
    private readonly ISecretEncryptionService _encryptionService;
    private readonly ISmtpSecurityValidator _securityValidator;
    private readonly IEmailService _emailService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly ILogger<TenantEmailSettingService> _logger;

    public TenantEmailSettingService(
        ITenantEmailSettingRepository settingRepository,
        ISecretEncryptionService encryptionService,
        ISmtpSecurityValidator securityValidator,
        IEmailService emailService,
        IAuditLogRepository auditLogRepository,
        ITenantRepository tenantRepository,
        ILogger<TenantEmailSettingService> logger)
    {
        _settingRepository = settingRepository;
        _encryptionService = encryptionService;
        _securityValidator = securityValidator;
        _emailService = emailService;
        _auditLogRepository = auditLogRepository;
        _tenantRepository = tenantRepository;
        _logger = logger;
    }

    public async Task<ApiResponse<TenantEmailSettingDto>> GetSettingAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var companyName = tenant?.Name ?? string.Empty;
        var registeredEmail = ResolveDefaultCredentialsEmail(tenant);

        var setting = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        if (setting == null)
        {
            var inferred = InferProviderFromEmail(registeredEmail);
            return ApiResponse<TenantEmailSettingDto>.Ok(new TenantEmailSettingDto
            {
                TenantId = tenantId,
                Provider = inferred.Provider,
                SmtpHost = inferred.SmtpHost,
                SmtpPort = inferred.SmtpPort,
                EncryptionMode = inferred.EncryptionMode,
                FromName = companyName,
                FromEmail = registeredEmail,
                Username = registeredEmail,
                RegisteredEmail = registeredEmail,
                UseRegisteredEmail = true,
                IsEnabled = true,
                IsVerified = !string.IsNullOrWhiteSpace(registeredEmail),
                HasPasswordConfigured = false
            }, "Default email configuration initialized with company details.");
        }

        return ApiResponse<TenantEmailSettingDto>.Ok(MapToDto(setting, registeredEmail), "Email configuration retrieved successfully.");
    }

    public async Task<ApiResponse<SendEmailSenderOtpResultDto>> SendSenderOtpAsync(
        int tenantId,
        SendEmailSenderOtpRequest request,
        string? callerEmail = null,
        string? userName = null,
        CancellationToken cancellationToken = default)
    {
        if (request == null || !IsValidEmailAddress(request.FromEmail))
            return ApiResponse<SendEmailSenderOtpResultDto>.Fail("Please enter a valid sender email address.");

        var normalizedEmail = request.FromEmail.Trim();
        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var defaultCredentialsEmail = ResolveDefaultCredentialsEmail(tenant);
        var registeredEmail = ResolveRegisteredEmail(tenant);
        var existing = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        var inferred = InferProviderFromEmail(normalizedEmail);

        if (IsTrustedWithoutOtp(normalizedEmail, registeredEmail, defaultCredentialsEmail, callerEmail, existing))
        {
            return ApiResponse<SendEmailSenderOtpResultDto>.Ok(new SendEmailSenderOtpResultDto
            {
                OtpRequired = false,
                TargetEmail = normalizedEmail,
                DetectedProvider = inferred.Label,
                Message = "This email is already trusted for your workspace. No OTP verification required.",
                ExpiresInSeconds = 0
            }, "No OTP verification required.");
        }

        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var key = BuildOtpKey(tenantId, normalizedEmail);
        _otpStore[key] = new SenderOtpEntry(otp, DateTime.UtcNow.AddMinutes(10), 0);

        var tenantLabel = !string.IsNullOrWhiteSpace(tenant?.Name) ? tenant.Name.Trim() : $"Workspace #{tenantId}";
        var displayName = !string.IsNullOrWhiteSpace(request.FromName) ? request.FromName.Trim() : tenantLabel;
        var subject = $"[IBMS] {otp} is your sender email verification code";
        var htmlBody = $@"
<!DOCTYPE html>
<html>
<body style='font-family:-apple-system,BlinkMacSystemFont,Segoe UI,Roboto,sans-serif;background:#f8fafc;padding:24px;color:#1e293b;'>
  <div style='max-width:520px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:12px;padding:28px;'>
    <h2 style='margin:0 0 8px;color:#0f172a;font-size:20px;'>Verify Sender Email Address</h2>
    <p style='margin:0 0 16px;color:#475569;font-size:14px;line-height:1.5;'>
      Use this one-time verification code to authorize <strong>{System.Net.WebUtility.HtmlEncode(normalizedEmail)}</strong> ({System.Net.WebUtility.HtmlEncode(displayName)}) as an outgoing email sender for <strong>{System.Net.WebUtility.HtmlEncode(tenantLabel)}</strong>.
    </p>
    <div style='background:#f1f5f9;border:1px dashed #94a3b8;border-radius:10px;padding:16px;text-align:center;margin:16px 0;'>
      <span style='font-size:30px;font-weight:800;letter-spacing:8px;color:#0f172a;font-family:monospace;'>{otp}</span>
    </div>
    <p style='margin:0;color:#64748b;font-size:12px;'>This code expires in 10 minutes. If you did not request this change, you can safely ignore this email.</p>
  </div>
</body>
</html>";

        try
        {
            await _emailService.SendPlatformEmailAsync(normalizedEmail, subject, htmlBody, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _otpStore.TryRemove(key, out _);
            var sanitized = _securityValidator.SanitizeErrorMessage(ex.Message);
            _logger.LogWarning(ex, "Failed to send sender verification OTP for TenantId {TenantId} to {Email}: {Error}", tenantId, normalizedEmail, sanitized);
            return ApiResponse<SendEmailSenderOtpResultDto>.Fail($"Failed to send verification OTP: {sanitized}");
        }

        await LogAuditAsync(tenantId, existing?.Id ?? 0, "SendEmailSenderOtp",
            $"Dispatched OTP verification code to candidate sender email {normalizedEmail}", userName);

        return ApiResponse<SendEmailSenderOtpResultDto>.Ok(new SendEmailSenderOtpResultDto
        {
            OtpRequired = true,
            TargetEmail = normalizedEmail,
            DetectedProvider = inferred.Label,
            Message = $"A 6-digit verification OTP has been sent to {normalizedEmail}.",
            ExpiresInSeconds = 600
        }, $"Verification OTP sent to {normalizedEmail}.");
    }

    public async Task<ApiResponse<TenantEmailSettingDto>> VerifySenderOtpAsync(
        int tenantId,
        VerifyEmailSenderOtpRequest request,
        string? userName = null,
        CancellationToken cancellationToken = default)
    {
        if (request == null || !IsValidEmailAddress(request.FromEmail))
            return ApiResponse<TenantEmailSettingDto>.Fail("Please provide a valid sender email address.");

        if (string.IsNullOrWhiteSpace(request.FromName))
            return ApiResponse<TenantEmailSettingDto>.Fail("Sender display name is required.");

        var normalizedEmail = request.FromEmail.Trim();
        if (!TryValidateAndConsumeOtp(tenantId, normalizedEmail, request.Otp, out var otpError))
            return ApiResponse<TenantEmailSettingDto>.Fail(otpError);

        var saveReq = new SaveTenantEmailSettingRequest
        {
            FromEmail = normalizedEmail,
            FromName = request.FromName.Trim(),
            UseRegisteredEmail = request.UseRegisteredEmail,
            IsEnabled = true
        };

        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var defaultCredentialsEmail = ResolveDefaultCredentialsEmail(tenant);
        var existing = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        var inferred = InferProviderFromEmail(normalizedEmail);
        var now = DateTime.UtcNow;

        if (existing == null)
        {
            var created = new TenantEmailSetting
            {
                TenantId = tenantId,
                Provider = inferred.Provider,
                SmtpHost = inferred.SmtpHost,
                SmtpPort = inferred.SmtpPort,
                Username = normalizedEmail,
                PasswordProtected = null,
                FromEmail = normalizedEmail,
                FromName = saveReq.FromName,
                EncryptionMode = inferred.EncryptionMode,
                IsEnabled = true,
                UseRegisteredEmail = request.UseRegisteredEmail,
                IsVerified = true,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                UpdatedBy = userName ?? "System"
            };
            await _settingRepository.AddAsync(created, cancellationToken);
            await LogAuditAsync(tenantId, created.Id, "VerifyEmailSenderOtp",
                $"Verified custom sender {normalizedEmail} via OTP and saved configuration", userName);
            return ApiResponse<TenantEmailSettingDto>.Ok(MapToDto(created, defaultCredentialsEmail), "Sender email verified and saved successfully.");
        }

        existing.Provider = inferred.Provider;
        existing.SmtpHost = inferred.SmtpHost;
        existing.SmtpPort = inferred.SmtpPort;
        existing.Username = normalizedEmail;
        existing.PasswordProtected = null; // Verified via OTP relay; clear any stale custom SMTP password
        existing.FromEmail = normalizedEmail;
        existing.FromName = saveReq.FromName;
        existing.EncryptionMode = inferred.EncryptionMode;
        existing.IsEnabled = true;
        existing.UseRegisteredEmail = request.UseRegisteredEmail;
        existing.IsVerified = true;
        existing.UpdatedAtUtc = now;
        existing.UpdatedBy = userName ?? "System";

        await _settingRepository.UpdateAsync(existing, cancellationToken);
        await LogAuditAsync(tenantId, existing.Id, "VerifyEmailSenderOtp",
            $"Verified custom sender {normalizedEmail} via OTP and updated configuration", userName);

        return ApiResponse<TenantEmailSettingDto>.Ok(MapToDto(existing, defaultCredentialsEmail), "Sender email verified and saved successfully.");
    }

    public async Task<ApiResponse<TenantEmailSettingDto>> SaveSettingAsync(
        int tenantId,
        SaveTenantEmailSettingRequest request,
        string? userName = null,
        CancellationToken cancellationToken = default,
        string? callerEmail = null)
    {
        if (request == null)
            return ApiResponse<TenantEmailSettingDto>.Fail("Request body cannot be null.");

        if (!IsValidEmailAddress(request.FromEmail))
            return ApiResponse<TenantEmailSettingDto>.Fail("Invalid sender email address (FromEmail).");

        if (string.IsNullOrWhiteSpace(request.FromName))
            return ApiResponse<TenantEmailSettingDto>.Fail("Sender display name (FromName) is required.");

        var normalizedFromEmail = request.FromEmail.Trim();
        var normalizedFromName = request.FromName.Trim();
        var existing = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        var isNew = existing == null;
        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var registeredEmail = ResolveRegisteredEmail(tenant);
        var defaultCredentialsEmail = ResolveDefaultCredentialsEmail(tenant);

        var hasExplicitSmtpConfig = !string.IsNullOrWhiteSpace(request.SmtpHost);
        var inferred = InferProviderFromEmail(normalizedFromEmail);

        var normalizedHost = hasExplicitSmtpConfig ? request.SmtpHost.Trim() : inferred.SmtpHost;
        var effectivePort = request.SmtpPort > 0 ? request.SmtpPort : inferred.SmtpPort;
        var normalizedProvider = !string.IsNullOrWhiteSpace(request.Provider) && !string.Equals(request.Provider, "Custom", StringComparison.OrdinalIgnoreCase)
            ? request.Provider.Trim()
            : (!hasExplicitSmtpConfig ? inferred.Provider : "Custom");
        var normalizedEncryptionMode = hasExplicitSmtpConfig
            ? NormalizeEncryptionMode(request.EncryptionMode, effectivePort)
            : inferred.EncryptionMode;
        var normalizedUsername = !string.IsNullOrWhiteSpace(request.Username)
            ? request.Username.Trim()
            : normalizedFromEmail;

        // SSRF & Port Validation whenever explicit host is used or inferred
        if (!_securityValidator.ValidateSmtpDestination(normalizedHost, effectivePort, out var validationError))
        {
            return ApiResponse<TenantEmailSettingDto>.Fail(validationError ?? "Invalid SMTP destination.");
        }

        string? protectedPassword;
        var verifiedByOtp = false;

        if (!string.IsNullOrWhiteSpace(request.Password))
        {
            var rawPassword = NormalizeSmtpPassword(request.Password, normalizedProvider, normalizedHost);
            protectedPassword = _encryptionService.Protect(rawPassword);
            if (string.IsNullOrWhiteSpace(protectedPassword))
            {
                _logger.LogError("SMTP password encryption returned empty ciphertext for TenantId {TenantId}.", tenantId);
                return ApiResponse<TenantEmailSettingDto>.Fail("SMTP encryption configuration error: unable to protect SMTP password.");
            }
        }
        else if (!isNew && !string.IsNullOrWhiteSpace(existing!.PasswordProtected) &&
                 string.Equals(existing.FromEmail, normalizedFromEmail, StringComparison.OrdinalIgnoreCase))
        {
            // Retain previous encrypted password when email did not change
            protectedPassword = existing.PasswordProtected;
        }
        else if (IsTrustedWithoutOtp(normalizedFromEmail, registeredEmail, defaultCredentialsEmail, callerEmail, existing))
        {
            // Trusted email (tenant's registered email or already-verified custom email): no password or OTP required
            protectedPassword = existing != null && string.Equals(existing.FromEmail, normalizedFromEmail, StringComparison.OrdinalIgnoreCase)
                ? existing.PasswordProtected
                : null;
            verifiedByOtp = true;
        }
        else if (!string.IsNullOrWhiteSpace(request.OtpCode))
        {
            if (!TryValidateAndConsumeOtp(tenantId, normalizedFromEmail, request.OtpCode, out var otpError))
                return ApiResponse<TenantEmailSettingDto>.Fail(otpError);

            protectedPassword = null;
            verifiedByOtp = true;
        }
        else if (hasExplicitSmtpConfig)
        {
            // Preserves backward compatibility for API callers requiring password on explicit SMTP setup without OTP
            return ApiResponse<TenantEmailSettingDto>.Fail("Password / App Password is required when creating a new email configuration.");
        }
        else
        {
            return ApiResponse<TenantEmailSettingDto>.Fail("Please verify this sender email address with a 6-digit OTP before saving.");
        }

        var useRegistered = request.UseRegisteredEmail
            ?? (existing?.UseRegisteredEmail ?? true);

        var now = DateTime.UtcNow;

        if (isNew)
        {
            var newSetting = new TenantEmailSetting
            {
                TenantId = tenantId,
                Provider = normalizedProvider,
                SmtpHost = normalizedHost,
                SmtpPort = effectivePort,
                Username = normalizedUsername,
                PasswordProtected = protectedPassword,
                FromEmail = normalizedFromEmail,
                FromName = normalizedFromName,
                EncryptionMode = normalizedEncryptionMode,
                IsEnabled = request.IsEnabled,
                UseRegisteredEmail = useRegistered,
                IsVerified = verifiedByOtp,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                UpdatedBy = userName ?? "System"
            };

            try
            {
                await _settingRepository.AddAsync(newSetting, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Database save failure while creating TenantEmailSetting for TenantId {TenantId}.", tenantId);
                return ApiResponse<TenantEmailSettingDto>.Fail("Database save failure: unable to save email configuration. Please try again.");
            }

            await LogAuditAsync(tenantId, newSetting.Id, "CreateSmtpConfig",
                $"Configured email settings for {newSetting.FromName} <{newSetting.FromEmail}> (UseRegisteredEmail={newSetting.UseRegisteredEmail})", userName);

            return ApiResponse<TenantEmailSettingDto>.Ok(MapToDto(newSetting, defaultCredentialsEmail), "Email configuration saved successfully.");
        }
        else
        {
            var hostOrAuthChanged = !string.Equals(existing!.SmtpHost, normalizedHost, StringComparison.OrdinalIgnoreCase)
                || existing.SmtpPort != effectivePort
                || !string.Equals(existing.Username, normalizedUsername, StringComparison.Ordinal)
                || (!string.IsNullOrWhiteSpace(request.Password) && existing.PasswordProtected != protectedPassword);

            existing.Provider = normalizedProvider;
            existing.SmtpHost = normalizedHost;
            existing.SmtpPort = effectivePort;
            existing.Username = normalizedUsername;
            existing.PasswordProtected = protectedPassword;
            existing.FromEmail = normalizedFromEmail;
            existing.FromName = normalizedFromName;
            existing.EncryptionMode = normalizedEncryptionMode;
            existing.IsEnabled = request.IsEnabled;
            existing.UseRegisteredEmail = useRegistered;
            if (verifiedByOtp)
            {
                existing.IsVerified = true;
            }
            else if (hostOrAuthChanged)
            {
                existing.IsVerified = false;
            }
            existing.UpdatedAtUtc = now;
            existing.UpdatedBy = userName ?? "System";

            try
            {
                await _settingRepository.UpdateAsync(existing, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Database save failure while updating TenantEmailSetting for TenantId {TenantId}.", tenantId);
                return ApiResponse<TenantEmailSettingDto>.Fail("Database save failure: unable to update email configuration. Please try again.");
            }

            await LogAuditAsync(tenantId, existing.Id, "UpdateSmtpConfig",
                $"Updated email settings for {existing.FromName} <{existing.FromEmail}> (UseRegisteredEmail={existing.UseRegisteredEmail})", userName);

            return ApiResponse<TenantEmailSettingDto>.Ok(MapToDto(existing, defaultCredentialsEmail), "Email configuration updated successfully.");
        }
    }

    public async Task<ApiResponse<TestEmailResultDto>> TestSmtpConnectionAsync(
        int tenantId,
        TestEmailSettingRequest request,
        string? userName = null,
        CancellationToken cancellationToken = default)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.RecipientEmail))
            return ApiResponse<TestEmailResultDto>.Fail("Recipient email is required for the test.");

        if (!IsValidEmailAddress(request.RecipientEmail))
            return ApiResponse<TestEmailResultDto>.Fail("Recipient email is not a valid email address.");

        var existing = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var registeredEmail = ResolveRegisteredEmail(tenant);
        var defaultCredentialsEmail = ResolveDefaultCredentialsEmail(tenant);

        // Determine effective values (allowing modal test overrides or saved config)
        // Toggle ON (useRegistered = true): use configured/registered sender email (existing.FromEmail)
        // Toggle OFF (useRegistered = false): fall back to default credentials email
        var useRegistered = existing?.UseRegisteredEmail ?? true;
        var defaultFromEmail = useRegistered
            ? (!string.IsNullOrWhiteSpace(existing?.FromEmail) ? existing.FromEmail : defaultCredentialsEmail)
            : defaultCredentialsEmail;

        var fromEmail = request.FromEmail?.Trim() ?? defaultFromEmail;
        var fromName = request.FromName?.Trim() ?? existing?.FromName ?? tenant?.Name ?? "IBMS Test";
        var inferred = InferProviderFromEmail(fromEmail ?? string.Empty);

        var host = !string.IsNullOrWhiteSpace(request.SmtpHost)
            ? request.SmtpHost.Trim()
            : (!string.IsNullOrWhiteSpace(existing?.SmtpHost) ? existing.SmtpHost : inferred.SmtpHost);
        var port = request.SmtpPort ?? existing?.SmtpPort ?? inferred.SmtpPort;
        var username = !string.IsNullOrWhiteSpace(request.Username)
            ? request.Username.Trim()
            : (!string.IsNullOrWhiteSpace(existing?.Username) ? existing.Username : fromEmail);
        var encMode = NormalizeEncryptionMode(request.EncryptionMode ?? existing?.EncryptionMode, port);

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(fromEmail))
        {
            return ApiResponse<TestEmailResultDto>.Fail("Sender email must be configured before sending a test mail.");
        }

        // Determine password (decrypt custom SMTP secret when active; null uses IBMS relay)
        var effectiveProvider = request.Provider ?? existing?.Provider ?? inferred.Provider;
        string? plainPassword = null;
        if (!string.IsNullOrWhiteSpace(request.Password))
        {
            plainPassword = NormalizeSmtpPassword(request.Password, effectiveProvider, host);
        }
        else if (useRegistered && existing != null && !string.IsNullOrWhiteSpace(existing.PasswordProtected))
        {
            plainPassword = _encryptionService.Unprotect(existing.PasswordProtected);
            if (string.IsNullOrWhiteSpace(plainPassword))
            {
                return ApiResponse<TestEmailResultDto>.Fail(
                    "SMTP encryption configuration error: stored credentials could not be decrypted. Please re-verify your sender email.");
            }
        }

        // Validate destination
        if (!_securityValidator.ValidateSmtpDestination(host, port, out var validationError))
        {
            return ApiResponse<TestEmailResultDto>.Fail(validationError ?? "Invalid SMTP destination.");
        }

        var tenantLabel = tenant?.Name ?? $"Workspace #{tenantId}";
        var testTimestamp = DateTime.UtcNow;

        var testConfig = new TenantEmailSetting
        {
            TenantId = tenantId,
            Provider = effectiveProvider,
            SmtpHost = host,
            SmtpPort = port,
            Username = username,
            PasswordProtected = plainPassword, // Null means use IBMS platform relay in EmailService
            FromEmail = fromEmail,
            FromName = fromName,
            EncryptionMode = encMode,
            IsEnabled = true,
            UseRegisteredEmail = useRegistered,
            IsVerified = existing?.IsVerified ?? false
        };

        var subject = $"[IBMS] SMTP Configuration Test - {tenantLabel}";
        var htmlBody = $@"
<!DOCTYPE html>
<html>
<head>
  <meta charset='utf-8'/>
  <style>
    body {{ font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; background-color: #f7fafc; margin: 0; padding: 24px; }}
    .card {{ background: #ffffff; max-width: 580px; margin: 0 auto; border: 1px solid #e2e8f0; border-radius: 12px; padding: 32px; box-shadow: 0 4px 6px -1px rgba(0,0,0,0.1); }}
    .badge {{ display: inline-block; padding: 4px 10px; background-color: #def7ec; color: #03543f; border-radius: 9999px; font-size: 13px; font-weight: 600; margin-bottom: 16px; }}
    h2 {{ color: #1a202c; margin-top: 0; margin-bottom: 8px; font-size: 20px; }}
    p {{ color: #4a5568; line-height: 1.6; font-size: 14px; }}
    .table {{ width: 100%; border-collapse: collapse; margin-top: 16px; margin-bottom: 20px; }}
    .table td {{ padding: 8px 12px; border-bottom: 1px solid #edf2f7; font-size: 13px; }}
    .table td.label {{ color: #718096; width: 38%; font-weight: 500; }}
    .table td.value {{ color: #2d3748; font-weight: 600; font-family: monospace; }}
    .footer {{ font-size: 12px; color: #a0aec0; border-top: 1px solid #edf2f7; padding-top: 16px; margin-top: 24px; }}
  </style>
</head>
<body>
  <div class='card'>
    <div class='badge'>✓ SMTP Connected Successfully</div>
    <h2>Workspace Mail Delivery Verified</h2>
    <p>This test email confirms that your organization's SMTP credentials have been successfully authenticated by the mail server and accepted for delivery.</p>
    
    <table class='table'>
      <tr><td class='label'>Workspace</td><td class='value'>{System.Net.WebUtility.HtmlEncode(tenantLabel)}</td></tr>
      <tr><td class='label'>SMTP Host</td><td class='value'>{System.Net.WebUtility.HtmlEncode(host)}</td></tr>
      <tr><td class='label'>SMTP Port</td><td class='value'>{port}</td></tr>
      <tr><td class='label'>Security Mode</td><td class='value'>{System.Net.WebUtility.HtmlEncode(encMode)}</td></tr>
      <tr><td class='label'>Sender Address</td><td class='value'>{System.Net.WebUtility.HtmlEncode(fromEmail)}</td></tr>
      <tr><td class='label'>Authenticated User</td><td class='value'>{System.Net.WebUtility.HtmlEncode(username)}</td></tr>
      <tr><td class='label'>Dispatched At</td><td class='value'>{testTimestamp:yyyy-MM-dd HH:mm:ss} UTC</td></tr>
    </table>

    <p style='font-size: 13px; color: #718096;'>
      <strong>Note:</strong> SMTP server acceptance confirms valid host, port, credentials, and transport negotiation. Inbox delivery depends on your provider's SPF, DKIM, and DMARC DNS records.
    </p>

    <div class='footer'>
      Sent automatically by IBMS (Invoice &amp; Billing Management System) for workspace #{tenantId}.
    </div>
  </div>
</body>
</html>";

        try
        {
            await _emailService.SendTestEmailWithConfigAsync(
                testConfig,
                request.RecipientEmail.Trim(),
                subject,
                htmlBody,
                cancellationToken);

            // If saved setting exists, update verification status
            if (existing != null)
            {
                existing.IsVerified = true;
                existing.LastTestedAtUtc = testTimestamp;
                existing.LastTestStatus = "Success";
                existing.LastTestError = null;
                await _settingRepository.UpdateAsync(existing, cancellationToken);
            }

            await LogAuditAsync(tenantId, existing?.Id ?? 0, "TestSmtpSuccess",
                $"Successfully verified SMTP connection and dispatched test email to {request.RecipientEmail}", userName);

            return ApiResponse<TestEmailResultDto>.Ok(new TestEmailResultDto
            {
                Success = true,
                Message = $"SMTP connection verified successfully. A test message was accepted for delivery to {request.RecipientEmail}.",
                ProviderResponse = "250 Message accepted for delivery",
                TestedAtUtc = testTimestamp
            }, "SMTP test completed successfully.");
        }
        catch (Exception ex)
        {
            var sanitizedError = _securityValidator.SanitizeErrorMessage(ex.Message);
            _logger.LogWarning(ex, "SMTP test failed for TenantId {TenantId} on host {Host}:{Port}: {SanitizedError}",
                tenantId, host, port, sanitizedError);

            if (existing != null)
            {
                existing.LastTestedAtUtc = testTimestamp;
                existing.LastTestStatus = "Failed";
                existing.LastTestError = sanitizedError;
                await _settingRepository.UpdateAsync(existing, cancellationToken);
            }

            await LogAuditAsync(tenantId, existing?.Id ?? 0, "TestSmtpFailed",
                $"SMTP test to {request.RecipientEmail} failed: {sanitizedError}", userName);

            return ApiResponse<TestEmailResultDto>.Fail($"SMTP test failed: {sanitizedError}");
        }
    }

    public async Task<ApiResponse<TenantEmailSettingDto>> SetStatusAsync(
        int tenantId,
        bool isEnabled,
        string? userName = null,
        CancellationToken cancellationToken = default,
        bool? useRegisteredEmail = null)
    {
        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var defaultCredentialsEmail = ResolveDefaultCredentialsEmail(tenant);
        var existing = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);

        if (useRegisteredEmail.HasValue)
        {
            if (existing == null)
            {
                var inferred = InferProviderFromEmail(defaultCredentialsEmail);
                existing = new TenantEmailSetting
                {
                    TenantId = tenantId,
                    Provider = inferred.Provider,
                    SmtpHost = inferred.SmtpHost,
                    SmtpPort = inferred.SmtpPort,
                    Username = defaultCredentialsEmail,
                    FromEmail = defaultCredentialsEmail,
                    FromName = tenant?.Name ?? string.Empty,
                    EncryptionMode = inferred.EncryptionMode,
                    IsEnabled = true,
                    UseRegisteredEmail = useRegisteredEmail.Value,
                    IsVerified = !string.IsNullOrWhiteSpace(defaultCredentialsEmail),
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow,
                    UpdatedBy = userName ?? "System"
                };
                await _settingRepository.AddAsync(existing, cancellationToken);
            }
            else
            {
                if (useRegisteredEmail.Value && string.IsNullOrWhiteSpace(existing.FromEmail))
                {
                    return ApiResponse<TenantEmailSettingDto>.Fail("Please configure and OTP-verify a sender email before enabling configured-sender mode.");
                }

                existing.UseRegisteredEmail = useRegisteredEmail.Value;
                existing.IsEnabled = true;
                existing.UpdatedAtUtc = DateTime.UtcNow;
                existing.UpdatedBy = userName ?? "System";
                await _settingRepository.UpdateAsync(existing, cancellationToken);
            }

            await LogAuditAsync(tenantId, existing.Id, useRegisteredEmail.Value ? "UseConfiguredSender" : "UseDefaultCredentials",
                $"Workspace email sender switched to {(useRegisteredEmail.Value ? $"configured sender email ({existing.FromEmail})" : $"default credentials email ({defaultCredentialsEmail})")}", userName);

            return ApiResponse<TenantEmailSettingDto>.Ok(MapToDto(existing, defaultCredentialsEmail),
                useRegisteredEmail.Value
                    ? $"Emails will now send using {existing.FromEmail}."
                    : $"Emails will now send using {defaultCredentialsEmail}.");
        }

        if (existing == null)
            return ApiResponse<TenantEmailSettingDto>.Fail("No email configuration found for this workspace. Please configure email settings first.");

        existing.IsEnabled = isEnabled;
        existing.UpdatedAtUtc = DateTime.UtcNow;
        existing.UpdatedBy = userName ?? "System";

        await _settingRepository.UpdateAsync(existing, cancellationToken);

        await LogAuditAsync(tenantId, existing.Id, isEnabled ? "EnableSmtp" : "DisableSmtp",
            $"Tenant email sending {(isEnabled ? "enabled" : "disabled")}", userName);

        return ApiResponse<TenantEmailSettingDto>.Ok(MapToDto(existing, defaultCredentialsEmail),
            $"Email sending {(isEnabled ? "enabled" : "disabled")} successfully.");
    }

    public async Task<ApiResponse<EmailSettingStatusDto>> GetStatusAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        var defaultCredentialsEmail = ResolveDefaultCredentialsEmail(tenant);
        var setting = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        if (setting == null)
        {
            var companyName = tenant?.Name ?? string.Empty;
            var inferred = InferProviderFromEmail(defaultCredentialsEmail);

            return ApiResponse<EmailSettingStatusDto>.Ok(new EmailSettingStatusDto
            {
                IsConfigured = false,
                IsEnabled = true,
                UseRegisteredEmail = true,
                RegisteredEmail = defaultCredentialsEmail,
                IsVerified = !string.IsNullOrWhiteSpace(defaultCredentialsEmail),
                Provider = inferred.Provider,
                FromEmail = defaultCredentialsEmail,
                FromName = companyName,
                SmtpHost = inferred.SmtpHost,
                SmtpPort = inferred.SmtpPort,
                EncryptionMode = inferred.EncryptionMode
            }, "Email settings status initialized with workspace defaults.");
        }

        return ApiResponse<EmailSettingStatusDto>.Ok(new EmailSettingStatusDto
        {
            IsConfigured = true,
            IsEnabled = setting.IsEnabled,
            UseRegisteredEmail = setting.UseRegisteredEmail,
            RegisteredEmail = defaultCredentialsEmail,
            IsVerified = setting.IsVerified,
            Provider = setting.Provider,
            FromEmail = setting.FromEmail,
            FromName = setting.FromName,
            SmtpHost = setting.SmtpHost,
            SmtpPort = setting.SmtpPort,
            EncryptionMode = setting.EncryptionMode,
            LastTestedAtUtc = setting.LastTestedAtUtc,
            LastTestStatus = setting.LastTestStatus,
            LastTestError = setting.LastTestError
        }, "Email settings status retrieved.");
    }

    public async Task<TenantEmailSetting?> GetRawSettingForTenantAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        return await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);
    }

    private static TenantEmailSettingDto MapToDto(TenantEmailSetting entity, string registeredEmail = "")
    {
        return new TenantEmailSettingDto
        {
            Id = entity.Id,
            TenantId = entity.TenantId,
            Provider = entity.Provider,
            SmtpHost = entity.SmtpHost,
            SmtpPort = entity.SmtpPort,
            Username = entity.Username,
            FromEmail = entity.FromEmail,
            FromName = entity.FromName,
            EncryptionMode = entity.EncryptionMode,
            IsEnabled = entity.IsEnabled,
            UseRegisteredEmail = entity.UseRegisteredEmail,
            RegisteredEmail = registeredEmail,
            IsVerified = entity.IsVerified,
            HasPasswordConfigured = !string.IsNullOrWhiteSpace(entity.PasswordProtected),
            LastTestedAtUtc = entity.LastTestedAtUtc,
            LastTestStatus = entity.LastTestStatus,
            LastTestError = entity.LastTestError,
            CreatedAtUtc = entity.CreatedAtUtc,
            UpdatedAtUtc = entity.UpdatedAtUtc,
            UpdatedBy = entity.UpdatedBy
        };
    }

    private string ResolveDefaultCredentialsEmail(Tenant? tenant)
    {
        var relayEmail = _emailService.GetPlatformRelayEmail()?.Trim();
        if (!string.IsNullOrWhiteSpace(relayEmail))
            return relayEmail;

        return ResolveRegisteredEmail(tenant);
    }

    private static string ResolveRegisteredEmail(Tenant? tenant)
    {
        if (tenant == null) return string.Empty;
        if (!string.IsNullOrWhiteSpace(tenant.CompanyEmail))
            return tenant.CompanyEmail.Trim();

        return tenant.Users?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u.Email))?.Email?.Trim() ?? string.Empty;
    }

    private static bool IsTrustedWithoutOtp(
        string normalizedFromEmail,
        string registeredEmail,
        string defaultCredentialsEmail,
        string? callerEmail,
        TenantEmailSetting? existing)
    {
        if (!string.IsNullOrWhiteSpace(registeredEmail) &&
            string.Equals(normalizedFromEmail, registeredEmail.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(defaultCredentialsEmail) &&
            string.Equals(normalizedFromEmail, defaultCredentialsEmail.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(callerEmail) &&
            string.Equals(normalizedFromEmail, callerEmail.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(registeredEmail) || string.Equals(registeredEmail.Trim(), callerEmail.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (existing != null &&
            existing.IsVerified &&
            string.Equals(existing.FromEmail, normalizedFromEmail, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static (string Provider, string SmtpHost, int SmtpPort, string EncryptionMode, string Label) InferProviderFromEmail(string email)
    {
        var atIdx = email?.IndexOf('@') ?? -1;
        var domain = atIdx >= 0 && atIdx < email!.Length - 1
            ? email[(atIdx + 1)..].Trim().ToLowerInvariant()
            : string.Empty;

        if (domain is "gmail.com" or "googlemail.com")
            return ("Gmail", "smtp.gmail.com", 587, "StartTls", "Gmail");

        if (domain is "outlook.com" or "hotmail.com" or "live.com" or "msn.com" or "office365.com")
            return ("Office365", "smtp.office365.com", 587, "StartTls", "Outlook / Microsoft");

        if (domain.StartsWith("yahoo.", StringComparison.OrdinalIgnoreCase) || domain is "ymail.com")
            return ("Yahoo", "smtp.mail.yahoo.com", 587, "StartTls", "Yahoo Mail");

        if (domain is "zoho.com" or "zohomail.in")
            return ("Zoho", "smtp.zoho.com", 587, "StartTls", "Zoho Mail");

        if (domain.Contains("hostinger", StringComparison.OrdinalIgnoreCase))
            return ("Hostinger", "smtp.hostinger.com", 465, "SslTls", "Hostinger");

        var label = string.IsNullOrWhiteSpace(domain) ? "Custom" : $"Custom ({domain})";
        var host = string.IsNullOrWhiteSpace(domain) ? "smtp.gmail.com" : $"mail.{domain}";
        return ("Custom", host, 587, "StartTls", label);
    }

    private static string BuildOtpKey(int tenantId, string email) => $"{tenantId}:{email.Trim().ToLowerInvariant()}";

    private static bool TryValidateAndConsumeOtp(int tenantId, string normalizedEmail, string? otpInput, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(otpInput))
        {
            error = "Please enter the 6-digit verification OTP sent to your email.";
            return false;
        }

        var key = BuildOtpKey(tenantId, normalizedEmail);
        if (!_otpStore.TryGetValue(key, out var entry))
        {
            error = "No active OTP verification request found for this email. Please click Send OTP.";
            return false;
        }

        if (DateTime.UtcNow > entry.ExpiresAtUtc)
        {
            _otpStore.TryRemove(key, out _);
            error = "The verification OTP has expired. Please request a new OTP.";
            return false;
        }

        var supplied = otpInput.Trim();
        var expectedBytes = Encoding.UTF8.GetBytes(entry.OtpCode);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        var matches = expectedBytes.Length == suppliedBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);

        if (!matches)
        {
            var nextAttempts = entry.FailedAttempts + 1;
            if (nextAttempts >= 5)
            {
                _otpStore.TryRemove(key, out _);
                error = "Too many invalid OTP attempts. Please request a new OTP.";
            }
            else
            {
                _otpStore[key] = entry with { FailedAttempts = nextAttempts };
                error = "Invalid verification OTP. Please check the code and try again.";
            }
            return false;
        }

        _otpStore.TryRemove(key, out _);
        return true;
    }

    private static string NormalizeSmtpPassword(string password, string? provider, string? smtpHost)
    {
        var trimmed = password.Trim();
        var isGmail = string.Equals(provider, "Gmail", StringComparison.OrdinalIgnoreCase)
            || string.Equals(smtpHost, "smtp.gmail.com", StringComparison.OrdinalIgnoreCase);

        // Google displays 16-char App Passwords with spaces (e.g. "abcd efgh ijkl mnop"); strip whitespace for Gmail AUTH.
        return isGmail
            ? string.Concat(trimmed.Where(c => !char.IsWhiteSpace(c)))
            : trimmed;
    }

    private static string NormalizeEncryptionMode(string? mode, int port)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return port == 465 ? "SslTls" : "StartTls";
        }

        var lower = mode.Trim().ToLowerInvariant();
        return lower switch
        {
            "ssltls" or "ssl" or "tls" or "ssl/tls" => "SslTls",
            "none" or "plain" or "unencrypted" => "None",
            _ => "StartTls"
        };
    }

    private static bool IsValidEmailAddress(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        try
        {
            var addr = new MailAddress(email.Trim());
            return addr.Address == email.Trim();
        }
        catch
        {
            return false;
        }
    }

    private async Task LogAuditAsync(int tenantId, int entityId, string action, string changes, string? userName)
    {
        try
        {
            await _auditLogRepository.AddAsync(new AuditLog
            {
                TenantId = tenantId,
                EntityName = "TenantEmailSetting",
                EntityId = entityId.ToString(),
                Action = action,
                Changes = changes,
                UserName = userName ?? "System",
                Timestamp = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write audit log for TenantEmailSetting {Action}", action);
        }
    }
}
