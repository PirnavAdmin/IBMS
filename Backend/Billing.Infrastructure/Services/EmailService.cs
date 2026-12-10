using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Contracts.InvoiceTemplate;
using Billing.Domain.Entities;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Billing.Infrastructure.Services;

public class EmailService : IEmailService
{
    private readonly ITenantEmailSettingRepository _settingRepository;
    private readonly ISecretEncryptionService _encryptionService;
    private readonly ISmtpSecurityValidator _securityValidator;
    private readonly ICurrentUserService? _currentUserService;
    private readonly ITenantRepository? _tenantRepository;
    private readonly IInvoiceTemplateService? _templateService;
    private readonly ILogger<EmailService> _logger;
    private readonly IConfiguration _configuration;
    private static readonly Regex BodyOpenTagRegex = new(@"<body[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LeadingDivOpenTagRegex = new(@"^\s*<div[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public EmailService(
        ITenantEmailSettingRepository settingRepository,
        ISecretEncryptionService encryptionService,
        ISmtpSecurityValidator securityValidator,
        ILogger<EmailService> logger,
        IConfiguration configuration,
        ICurrentUserService? currentUserService = null,
        ITenantRepository? tenantRepository = null,
        IInvoiceTemplateService? templateService = null)
    {
        _settingRepository = settingRepository;
        _encryptionService = encryptionService;
        _securityValidator = securityValidator;
        _logger = logger;
        _configuration = configuration;
        _currentUserService = currentUserService;
        _tenantRepository = tenantRepository;
        _templateService = templateService;
    }

    public async Task SendEmailAsync(
        string toEmail,
        string subject,
        string body,
        byte[]? attachmentBytes = null,
        string? attachmentName = null)
    {
        var tenantId = (AmbientTenantContext.CurrentTenantId.HasValue && AmbientTenantContext.CurrentTenantId.Value > 0
            ? AmbientTenantContext.CurrentTenantId
            : null) ?? _currentUserService?.TenantId;
        if (!tenantId.HasValue || tenantId.Value <= 0)
        {
            if (_tenantRepository != null)
            {
                try
                {
                    var defaultTenant = await _tenantRepository.GetByIdAsync(1);
                    if (defaultTenant != null)
                    {
                        tenantId = defaultTenant.Id;
                    }
                    else
                    {
                        var allTenants = await _tenantRepository.GetAllAsync();
                        if (allTenants.Count > 0)
                        {
                            tenantId = allTenants[0].Id;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not resolve default tenant in SendEmailAsync: {Message}", ex.Message);
                }
            }
        }

        if (!tenantId.HasValue || tenantId.Value <= 0)
        {
            throw new InvalidOperationException("Email dispatch failed: No tenant context could be resolved for the current operation. Please specify the target tenant ID explicitly.");
        }

        await SendEmailForTenantAsync(tenantId.Value, toEmail, subject, body, attachmentBytes, attachmentName);
    }

    public async Task SendEmailForTenantAsync(
        int tenantId,
        string toEmail,
        string subject,
        string body,
        byte[]? attachmentBytes = null,
        string? attachmentName = null,
        CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tenantId), "Tenant ID must be greater than zero.");
        }

        var setting = await _settingRepository.GetByTenantIdAsync(tenantId, cancellationToken);

        if (setting == null)
        {
            var fallbackEmail = _configuration["EmailSettings:Email"]?.Trim();
            var fallbackPass = _configuration["EmailSettings:AppPassword"]?.Trim();

            if (!string.IsNullOrWhiteSpace(fallbackEmail) && !string.IsNullOrWhiteSpace(fallbackPass))
            {
                var tenant = _tenantRepository != null ? await _tenantRepository.GetByIdAsync(tenantId) : null;
                var companyName = !string.IsNullOrWhiteSpace(tenant?.Name) ? tenant.Name.Trim() : $"Workspace #{tenantId}";
                var initRegisteredEmail = !string.IsNullOrWhiteSpace(tenant?.CompanyEmail)
                    ? tenant.CompanyEmail.Trim()
                    : tenant?.Users?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u.Email))?.Email?.Trim();

                var senderEmail = !string.IsNullOrWhiteSpace(initRegisteredEmail) ? initRegisteredEmail : fallbackEmail;
                var cleanPass = fallbackPass.Replace(" ", "");
                var passwordEnc = _encryptionService != null ? _encryptionService.Protect(cleanPass) : cleanPass;

                _logger.LogInformation("Auto-initializing tenant-wise SMTP configuration for workspace #{TenantId} (Company: '{Company}', Sender: '{Sender}').", tenantId, companyName, senderEmail);
                setting = new TenantEmailSetting
                {
                    TenantId = tenantId,
                    Provider = "Gmail",
                    SmtpHost = _configuration["EmailSettings:Host"] ?? "smtp.gmail.com",
                    SmtpPort = int.TryParse(_configuration["EmailSettings:Port"], out var p) ? p : 587,
                    Username = fallbackEmail,
                    PasswordProtected = passwordEnc,
                    FromEmail = senderEmail,
                    FromName = companyName,
                    EncryptionMode = "StartTls",
                    IsEnabled = true,
                    IsVerified = true,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow,
                    UpdatedBy = "System"
                };

                try
                {
                    await _settingRepository.AddAsync(setting, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not persist auto-initialized TenantEmailSetting for workspace #{TenantId}: {Message}", tenantId, ex.Message);
                }
            }
            else
            {
                _logger.LogWarning("Email dispatch attempted for tenant {TenantId}, but no SMTP configuration exists.", tenantId);
                throw new InvalidOperationException(
                    $"Email dispatch failed: No SMTP configuration found for workspace #{tenantId}. Please configure your organization's SMTP server under Settings -> Email Configuration.");
            }
        }

        if (!setting.IsEnabled)
        {
            _logger.LogInformation("Email dispatch skipped for tenant {TenantId}: SMTP configuration is disabled.", tenantId);
            throw new InvalidOperationException(
                $"Email dispatch failed: SMTP email sending is currently disabled for workspace #{tenantId}. Please enable it under Settings -> Email Configuration.");
        }

        var activeSetting = setting;
        Tenant? resolvedTenant = null;
        if (_tenantRepository != null)
        {
            try { resolvedTenant = await _tenantRepository.GetByIdAsync(tenantId); }
            catch { }
        }

        var relayEmail = _configuration["EmailSettings:Email"]?.Trim();
        var relayPass = _configuration["EmailSettings:AppPassword"]?.Trim();

        var registeredEmail = !string.IsNullOrWhiteSpace(resolvedTenant?.CompanyEmail)
            ? resolvedTenant.CompanyEmail.Trim()
            : resolvedTenant?.Users?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u.Email))?.Email?.Trim();

        var defaultCredentialsEmail = !string.IsNullOrWhiteSpace(relayEmail)
            ? relayEmail
            : (!string.IsNullOrWhiteSpace(registeredEmail) ? registeredEmail : setting.FromEmail?.Trim() ?? setting.Username);
        var configuredSenderEmail = !string.IsNullOrWhiteSpace(setting.FromEmail)
            ? setting.FromEmail.Trim()
            : defaultCredentialsEmail;

        // Toggle ON (UseRegisteredEmail = true): send from tenant's configured/registered sender email (e.g. sandeep06)
        // Toggle OFF (UseRegisteredEmail = false): fall back to default platform/tenant credentials email (e.g. sandeep11)
        var effectiveFromEmail = setting.UseRegisteredEmail
            ? configuredSenderEmail
            : defaultCredentialsEmail;
        var effectiveFromName = !string.IsNullOrWhiteSpace(setting.FromName)
            ? setting.FromName.Trim()
            : (!string.IsNullOrWhiteSpace(resolvedTenant?.Name) ? resolvedTenant.Name.Trim() : $"Workspace #{tenantId}");

        // Validate configured destination before considering platform relay so SSRF protections always apply
        if (!string.IsNullOrWhiteSpace(setting.SmtpHost) &&
            !_securityValidator.ValidateSmtpDestination(setting.SmtpHost, setting.SmtpPort, out var hostErr))
        {
            throw new InvalidOperationException($"Invalid SMTP configuration for workspace #{setting.TenantId}: {hostErr}");
        }

        var shouldUsePlatformRelay = !setting.UseRegisteredEmail || string.IsNullOrWhiteSpace(setting.PasswordProtected);
        if (shouldUsePlatformRelay)
        {
            if (!string.IsNullOrWhiteSpace(relayEmail) && !string.IsNullOrWhiteSpace(relayPass))
            {
                activeSetting = new TenantEmailSetting
                {
                    TenantId = tenantId,
                    Provider = setting.Provider,
                    SmtpHost = _configuration["EmailSettings:Host"] ?? "smtp.gmail.com",
                    SmtpPort = int.TryParse(_configuration["EmailSettings:Port"], out var rp) ? rp : 587,
                    Username = relayEmail,
                    PasswordProtected = relayPass.Replace(" ", ""),
                    FromEmail = effectiveFromEmail,
                    FromName = effectiveFromName,
                    EncryptionMode = "StartTls",
                    IsEnabled = true,
                    UseRegisteredEmail = setting.UseRegisteredEmail,
                    IsVerified = setting.IsVerified
                };
            }
            else if (!string.Equals(effectiveFromEmail, setting.FromEmail, StringComparison.OrdinalIgnoreCase))
            {
                activeSetting = new TenantEmailSetting
                {
                    Id = setting.Id,
                    TenantId = setting.TenantId,
                    Provider = setting.Provider,
                    SmtpHost = setting.SmtpHost,
                    SmtpPort = setting.SmtpPort,
                    Username = setting.Username,
                    PasswordProtected = setting.PasswordProtected,
                    FromEmail = effectiveFromEmail,
                    FromName = effectiveFromName,
                    EncryptionMode = setting.EncryptionMode,
                    IsEnabled = setting.IsEnabled,
                    UseRegisteredEmail = setting.UseRegisteredEmail,
                    IsVerified = setting.IsVerified
                };
            }
        }

        await SendEmailWithConfigAsync(activeSetting, toEmail, subject, body, attachmentBytes, attachmentName, cancellationToken);
    }

    public string? GetPlatformRelayEmail() => _configuration["EmailSettings:Email"]?.Trim();

    public async Task SendPlatformEmailAsync(
        string toEmail,
        string subject,
        string body,
        CancellationToken cancellationToken = default)
    {
        var relayEmail = _configuration["EmailSettings:Email"]?.Trim();
        var relayPass = _configuration["EmailSettings:AppPassword"]?.Trim();
        if (string.IsNullOrWhiteSpace(relayEmail) || string.IsNullOrWhiteSpace(relayPass))
        {
            throw new InvalidOperationException("Platform mail relay (EmailSettings) is not configured to send OTP verification emails.");
        }

        var platformSetting = new TenantEmailSetting
        {
            TenantId = 0,
            Provider = "Gmail",
            SmtpHost = _configuration["EmailSettings:Host"] ?? "smtp.gmail.com",
            SmtpPort = int.TryParse(_configuration["EmailSettings:Port"], out var p) ? p : 587,
            Username = relayEmail,
            PasswordProtected = relayPass.Replace(" ", ""),
            FromEmail = relayEmail,
            FromName = "IBMS Verification",
            EncryptionMode = "StartTls",
            IsEnabled = true,
            IsVerified = true
        };

        await SendEmailWithConfigInternalAsync(
            platformSetting,
            toEmail,
            subject,
            body,
            attachmentBytes: null,
            attachmentName: null,
            allowDevSimulatedFallback: false,
            cancellationToken);
    }

    public virtual Task SendEmailWithConfigAsync(
        TenantEmailSetting setting,
        string toEmail,
        string subject,
        string body,
        byte[]? attachmentBytes = null,
        string? attachmentName = null,
        CancellationToken cancellationToken = default)
        => SendEmailWithConfigInternalAsync(
            setting,
            toEmail,
            subject,
            body,
            attachmentBytes,
            attachmentName,
            allowDevSimulatedFallback: true,
            cancellationToken);

    public Task SendTestEmailWithConfigAsync(
        TenantEmailSetting setting,
        string toEmail,
        string subject,
        string body,
        CancellationToken cancellationToken = default)
        => SendEmailWithConfigInternalAsync(
            setting,
            toEmail,
            subject,
            body,
            attachmentBytes: null,
            attachmentName: null,
            allowDevSimulatedFallback: false,
            cancellationToken);

    private async Task SendEmailWithConfigInternalAsync(
        TenantEmailSetting setting,
        string toEmail,
        string subject,
        string body,
        byte[]? attachmentBytes,
        string? attachmentName,
        bool allowDevSimulatedFallback,
        CancellationToken cancellationToken)
    {
        if (setting == null)
            throw new ArgumentNullException(nameof(setting));

        if (string.IsNullOrWhiteSpace(toEmail))
            throw new ArgumentException("Recipient email cannot be empty.", nameof(toEmail));

        // Enforce SSRF & safe host policy
        if (!_securityValidator.ValidateSmtpDestination(setting.SmtpHost, setting.SmtpPort, out var validationError))
        {
            throw new InvalidOperationException($"Invalid SMTP configuration for workspace #{setting.TenantId}: {validationError}");
        }

        // Decrypt password if encrypted, or use directly if plain text (e.g. ephemeral test connection)
        string? plainPassword = null;
        if (!string.IsNullOrWhiteSpace(setting.PasswordProtected))
        {
            if (_encryptionService.IsEncrypted(setting.PasswordProtected))
            {
                plainPassword = _encryptionService.Unprotect(setting.PasswordProtected);
                if (string.IsNullOrWhiteSpace(plainPassword))
                {
                    throw new InvalidOperationException(
                        $"SMTP encryption configuration error: unable to decrypt stored credentials for workspace #{setting.TenantId}.");
                }
            }
            else
            {
                plainPassword = setting.PasswordProtected;
            }
        }

        var smtpHost = setting.SmtpHost;
        var smtpPort = setting.SmtpPort;
        var smtpUser = setting.Username;
        var smtpPass = plainPassword;
        var smtpEncMode = setting.EncryptionMode;

        if (string.IsNullOrWhiteSpace(smtpPass))
        {
            var relayEmail = _configuration["EmailSettings:Email"]?.Trim();
            var relayPass = _configuration["EmailSettings:AppPassword"]?.Trim();
            if (!string.IsNullOrWhiteSpace(relayEmail) && !string.IsNullOrWhiteSpace(relayPass))
            {
                smtpHost = _configuration["EmailSettings:Host"] ?? "smtp.gmail.com";
                smtpPort = int.TryParse(_configuration["EmailSettings:Port"], out var rp) ? rp : 587;
                smtpUser = relayEmail;
                smtpPass = relayPass.Replace(" ", "");
                smtpEncMode = "StartTls";
            }
        }

        var email = new MimeMessage();
        var fromName = !string.IsNullOrWhiteSpace(setting.FromName) ? setting.FromName : "IBMS Notification";
        var fromEmail = !string.IsNullOrWhiteSpace(setting.FromEmail) ? setting.FromEmail : setting.Username;
        email.From.Add(new MailboxAddress(fromName, fromEmail));
        email.To.Add(MailboxAddress.Parse(toEmail));
        email.Subject = subject ?? string.Empty;

        // Route replies back to the selected sender email:
        email.ReplyTo.Add(new MailboxAddress(fromName, fromEmail));

        // When sending through an authenticated SMTP relay user whose username differs from FromEmail, set Sender header:
        if (!string.IsNullOrWhiteSpace(smtpUser) && !string.Equals(smtpUser, fromEmail, StringComparison.OrdinalIgnoreCase))
        {
            email.Sender = new MailboxAddress(fromName, smtpUser);
        }

        Tenant? tenant = null;
        if (_tenantRepository != null && setting.TenantId > 0)
        {
            try
            {
                tenant = await _tenantRepository.GetByIdAsync(setting.TenantId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not fetch tenant #{TenantId} to enrich Help & Contact email details: {Message}", setting.TenantId, ex.Message);
            }
        }

        var companyName = !string.IsNullOrWhiteSpace(tenant?.Name)
            ? tenant.Name.Trim()
            : (!string.IsNullOrWhiteSpace(setting.FromName) ? setting.FromName.Trim() : $"Workspace #{setting.TenantId}");
        var supportEmail = !string.IsNullOrWhiteSpace(fromEmail)
            ? fromEmail.Trim()
            : (!string.IsNullOrWhiteSpace(tenant?.CompanyEmail) ? tenant.CompanyEmail.Trim() : smtpUser);
        var supportPhone = tenant?.Phone;
        var address = tenant?.Address;

        body = HelpAndContactEmailHelper.EnsureHelpAndContactSection(body, companyName, supportEmail, supportPhone, address);

        email.Body = await BuildEmailMessageBodyAsync(
            setting.TenantId,
            companyName,
            body,
            attachmentBytes,
            attachmentName,
            cancellationToken);

        var secureSocketOptions = (smtpEncMode ?? string.Empty).ToLowerInvariant() switch
        {
            "ssltls" or "ssl" => SecureSocketOptions.SslOnConnect,
            "none" or "plain" => SecureSocketOptions.None,
            _ => smtpPort == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls
        };

        using var smtp = new SmtpClient();
        smtp.Timeout = 15000; // 15 seconds

        try
        {
            await smtp.ConnectAsync(
                smtpHost,
                smtpPort,
                secureSocketOptions,
                cancellationToken
            );

            if (!string.IsNullOrWhiteSpace(smtpPass))
            {
                await smtp.AuthenticateAsync(smtpUser, smtpPass, cancellationToken);
            }

            await smtp.SendAsync(email, cancellationToken);
            await smtp.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation(
                "Successfully dispatched email to {Recipient} via tenant {TenantId} SMTP host {Host}:{Port}",
                toEmail, setting.TenantId, smtpHost, smtpPort);
        }
        catch (Exception ex)
        {
            var sanitized = _securityValidator.SanitizeErrorMessage(ex.Message);
            _logger.LogError(ex,
                "SMTP dispatch failed for tenant {TenantId} to {Recipient} via {Host}:{Port}: {SanitizedError}",
                setting.TenantId, toEmail, setting.SmtpHost, setting.SmtpPort, sanitized);

            var devSimulated = allowDevSimulatedFallback &&
                bool.TryParse(_configuration["EmailSettings:EnableDevSimulatedFallback"], out var isDevSim) &&
                isDevSim;
            if (devSimulated)
            {
                _logger.LogWarning("Email delivery failed to {Recipient} ({SanitizedError}). DevSimulatedFallback is enabled: treating email dispatch as simulated success.", toEmail, sanitized);
                return;
            }

            throw new InvalidOperationException($"Failed to send email via workspace SMTP server: {sanitized}", ex);
        }
    }

    protected internal async Task<MimeEntity> BuildEmailMessageBodyAsync(
        int tenantId,
        string companyName,
        string body,
        byte[]? attachmentBytes,
        string? attachmentName,
        CancellationToken cancellationToken)
    {
        var builder = new BodyBuilder();
        var isHtml = !string.IsNullOrWhiteSpace(body) && (
            body.Contains("<html", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("<div", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("<p", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("<table", StringComparison.OrdinalIgnoreCase));

        if (isHtml)
        {
            var htmlBody = body;
            if (tenantId > 0 && !htmlBody.Contains("tenant-company-email-header", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    CompanyBrandingDto? companyBranding = null;
                    if (_templateService != null)
                    {
                        try { companyBranding = await _templateService.GetCompanyBrandingAsync(tenantId, cancellationToken); }
                        catch { }
                    }

                    Tenant? tenant = null;
                    if (_tenantRepository != null)
                    {
                        try { tenant = await _tenantRepository.GetByIdAsync(tenantId); }
                        catch { }
                    }

                    var details = companyBranding?.CompanyDetails;
                    var resolvedCompanyName = !string.IsNullOrWhiteSpace(details?.CompanyName)
                        ? details.CompanyName.Trim()
                        : (!string.IsNullOrWhiteSpace(tenant?.Name) ? tenant.Name.Trim() : companyName);

                    var contactParts = new List<string>();
                    var emailAddress = !string.IsNullOrWhiteSpace(details?.Email) ? details.Email.Trim() : tenant?.CompanyEmail?.Trim();
                    var phone = !string.IsNullOrWhiteSpace(details?.Phone) ? details.Phone.Trim() : tenant?.Phone?.Trim();
                    var addressSegments = new[]
                    {
                        details?.AddressLine1?.Trim(),
                        details?.AddressLine2?.Trim(),
                        details?.City?.Trim(),
                        details?.State?.Trim(),
                        details?.PostalCode?.Trim(),
                        details?.Country?.Trim()
                    }.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
                    var address = addressSegments.Length > 0
                        ? string.Join(", ", addressSegments)
                        : tenant?.Address?.Trim();
                    var taxId = !string.IsNullOrWhiteSpace(details?.TaxId) ? details.TaxId.Trim() : tenant?.TaxId?.Trim();

                    if (!string.IsNullOrWhiteSpace(emailAddress)) contactParts.Add(emailAddress);
                    if (!string.IsNullOrWhiteSpace(phone)) contactParts.Add(phone);
                    if (!string.IsNullOrWhiteSpace(address)) contactParts.Add(address);
                    if (!string.IsNullOrWhiteSpace(taxId)) contactParts.Add($"Tax ID: {taxId}");

                    if (!string.IsNullOrWhiteSpace(resolvedCompanyName))
                    {
                        htmlBody = InjectCompanyDetailsHeader(htmlBody, resolvedCompanyName, contactParts);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not build tenant company header in email body for tenant {TenantId}", tenantId);
                }
            }

            builder.HtmlBody = htmlBody;
        }
        else
        {
            builder.TextBody = body ?? string.Empty;
        }

        if (attachmentBytes != null && !string.IsNullOrWhiteSpace(attachmentName))
        {
            builder.Attachments.Add(attachmentName, attachmentBytes, ContentType.Parse("application/pdf"));
        }

        return builder.ToMessageBody();
    }

    private static string InjectCompanyDetailsHeader(string htmlBody, string companyName, IReadOnlyList<string> contactParts)
    {
        var encodedName = WebUtility.HtmlEncode(companyName.Trim());
        var encodedDetails = contactParts.Count > 0
            ? $"<div style=\"margin-top:4px;font-size:12px;color:#6B5B51;line-height:1.45;\">{WebUtility.HtmlEncode(string.Join(" | ", contactParts))}</div>"
            : string.Empty;

        var companyHeader =
            $"<div class=\"tenant-company-email-header\" style=\"margin:0 0 16px;padding-bottom:12px;border-bottom:1px solid #E7DBCD;\">" +
            $"<div style=\"font-size:16px;font-weight:700;color:#231914;letter-spacing:0.2px;\">{encodedName}</div>" +
            $"{encodedDetails}" +
            "</div>";

        if (BodyOpenTagRegex.IsMatch(htmlBody))
        {
            return BodyOpenTagRegex.Replace(htmlBody, m => m.Value + companyHeader, 1);
        }

        if (LeadingDivOpenTagRegex.IsMatch(htmlBody))
        {
            return LeadingDivOpenTagRegex.Replace(htmlBody, m => m.Value + companyHeader, 1);
        }

        return companyHeader + htmlBody;
    }
}
