using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Billing.Application.Interfaces;
using Billing.Contracts.InvoiceTemplate;
using Billing.Domain.Entities;
using Billing.Infrastructure.Security;
using Billing.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using Moq;
using Xunit;

namespace Billing.Tests.Unit.Services;

public class EmailServiceTests
{
    private readonly Mock<ITenantEmailSettingRepository> _settingRepoMock = new();
    private readonly Mock<ISecretEncryptionService> _encryptionServiceMock = new();
    private readonly ISmtpSecurityValidator _securityValidator = new SmtpSecurityValidator();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly Mock<ITenantRepository> _tenantRepoMock = new();
    private readonly Mock<IConfiguration> _configMock = new();

    private EmailService CreateEmailService()
    {
        return new EmailService(
            _settingRepoMock.Object,
            _encryptionServiceMock.Object,
            _securityValidator,
            NullLogger<EmailService>.Instance,
            _configMock.Object,
            _currentUserServiceMock.Object,
            _tenantRepoMock.Object
        );
    }

    [Fact]
    public async Task SendEmailForTenantAsync_ThrowsWhenTenantNotConfigured()
    {
        var service = CreateEmailService();
        _settingRepoMock.Setup(r => r.GetByTenantIdAsync(99, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TenantEmailSetting?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendEmailForTenantAsync(99, "customer@domain.com", "Invoice INV-001", "Body"));

        Assert.Contains("No SMTP configuration found for workspace #99", ex.Message);
        Assert.Contains("Settings -> Email Configuration", ex.Message);
    }

    [Fact]
    public async Task SendEmailForTenantAsync_ThrowsWhenTenantConfigurationDisabled()
    {
        var service = CreateEmailService();
        var disabledSetting = new TenantEmailSetting
        {
            Id = 5,
            TenantId = 12,
            IsEnabled = false
        };

        _settingRepoMock.Setup(r => r.GetByTenantIdAsync(12, It.IsAny<CancellationToken>()))
            .ReturnsAsync(disabledSetting);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendEmailForTenantAsync(12, "customer@domain.com", "Invoice INV-001", "Body"));

        Assert.Contains("SMTP email sending is currently disabled for workspace #12", ex.Message);
    }

    [Fact]
    public async Task SendEmailForTenantAsync_ThrowsWhenTenantHostInvalidSSRF()
    {
        var service = CreateEmailService();
        var ssrfSetting = new TenantEmailSetting
        {
            Id = 6,
            TenantId = 15,
            SmtpHost = "127.0.0.1",
            SmtpPort = 587,
            IsEnabled = true
        };

        _settingRepoMock.Setup(r => r.GetByTenantIdAsync(15, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ssrfSetting);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendEmailForTenantAsync(15, "customer@domain.com", "Invoice", "Body"));

        Assert.Contains("Invalid SMTP configuration", ex.Message);
    }

    [Fact]
    public async Task SendEmailAsync_ThrowsWhenNoAmbientTenantResolved()
    {
        var service = CreateEmailService();
        _currentUserServiceMock.Setup(c => c.TenantId).Returns((int?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendEmailAsync("customer@domain.com", "Invoice", "Body"));

        Assert.Contains("No tenant context could be resolved", ex.Message);
    }

    [Fact]
    public async Task SendEmailForTenantAsync_ThrowsForInvalidTenantId()
    {
        var service = CreateEmailService();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.SendEmailForTenantAsync(0, "customer@domain.com", "Invoice", "Body"));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.SendEmailForTenantAsync(-5, "customer@domain.com", "Invoice", "Body"));
    }

    [Fact]
    public async Task SendEmailForTenantAsync_AutoInitializesWithTenantCompanyAndRegisteredEmail_WhenFallbackAvailable()
    {
        var service = CreateEmailService();
        _settingRepoMock.Setup(r => r.GetByTenantIdAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TenantEmailSetting?)null);

        _tenantRepoMock.Setup(r => r.GetByIdAsync(2))
            .ReturnsAsync(new Tenant
            {
                Id = 2,
                Name = "Dinakar Enterprises",
                CompanyEmail = "dinakar@dinakarenterprises.com"
            });

        _configMock.Setup(c => c["EmailSettings:Email"]).Returns("smtp-relay@gmail.com");
        _configMock.Setup(c => c["EmailSettings:AppPassword"]).Returns("apppassword123");
        _configMock.Setup(c => c["EmailSettings:Host"]).Returns("smtp.gmail.com");
        _configMock.Setup(c => c["EmailSettings:Port"]).Returns("587");
        _configMock.Setup(c => c["EmailSettings:EnableDevSimulatedFallback"]).Returns("true");

        await service.SendEmailForTenantAsync(2, "recipient@example.com", "Invoice INV-001", "Please find attached.");

        _settingRepoMock.Verify(r => r.AddAsync(It.Is<TenantEmailSetting>(s =>
            s.TenantId == 2 &&
            s.FromName == "Dinakar Enterprises" &&
            s.FromEmail == "dinakar@dinakarenterprises.com" &&
            s.Username == "smtp-relay@gmail.com" &&
            s.IsEnabled &&
            s.IsVerified
        ), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendTestEmailWithConfigAsync_ThrowsEvenWhenDevSimulatedFallbackEnabled()
    {
        var service = CreateEmailService();
        _configMock.Setup(c => c["EmailSettings:EnableDevSimulatedFallback"]).Returns("true");

        var setting = new TenantEmailSetting
        {
            TenantId = 2,
            Provider = "Custom",
            SmtpHost = "nonexistent-smtp.invalid",
            SmtpPort = 587,
            Username = "acmetech@gmail.com",
            PasswordProtected = "plain_test_pass",
            FromEmail = "acmetech@gmail.com",
            FromName = "ACME Tech",
            EncryptionMode = "StartTls",
            IsEnabled = true
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendTestEmailWithConfigAsync(setting, "recipient@example.com", "Test", "Body"));
    }

    [Fact]
    public async Task SendEmailWithConfigAsync_ThrowsEncryptionError_WhenEncryptedSecretCannotBeDecrypted()
    {
        var service = CreateEmailService();
        _encryptionServiceMock.Setup(e => e.IsEncrypted("enc:v2:k9:unreadable")).Returns(true);
        _encryptionServiceMock.Setup(e => e.Unprotect("enc:v2:k9:unreadable")).Returns((string?)null);

        var setting = new TenantEmailSetting
        {
            TenantId = 2,
            Provider = "Gmail",
            SmtpHost = "smtp.gmail.com",
            SmtpPort = 587,
            Username = "acmetech@gmail.com",
            PasswordProtected = "enc:v2:k9:unreadable",
            FromEmail = "acmetech@gmail.com",
            FromName = "ACME Tech",
            EncryptionMode = "StartTls",
            IsEnabled = true
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendEmailWithConfigAsync(setting, "recipient@example.com", "Test", "Body"));

        Assert.Contains("encryption configuration error", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SendEmailAsync_PrioritizesAmbientTenantContextOverCurrentUserTenant()
    {
        var service = CreateEmailService();
        _currentUserServiceMock.Setup(c => c.TenantId).Returns(1);

        _settingRepoMock.Setup(r => r.GetByTenantIdAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantEmailSetting
            {
                Id = 2,
                TenantId = 2,
                IsEnabled = false
            });

        using (Billing.Application.Common.AmbientTenantContext.SetTenantId(2))
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.SendEmailAsync("customer@example.com", "Subject", "Body"));

            Assert.Contains("workspace #2", ex.Message);
        }

        _settingRepoMock.Verify(r => r.GetByTenantIdAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _settingRepoMock.Verify(r => r.GetByTenantIdAsync(1, It.IsAny<CancellationToken>()), Times.Never);
    }

    private sealed class CapturingEmailService : EmailService
    {
        public TenantEmailSetting? CapturedSetting { get; private set; }

        public CapturingEmailService(
            ITenantEmailSettingRepository settingRepository,
            ISecretEncryptionService encryptionService,
            ISmtpSecurityValidator securityValidator,
            Microsoft.Extensions.Logging.ILogger<EmailService> logger,
            IConfiguration configuration,
            ICurrentUserService currentUserService,
            ITenantRepository tenantRepository,
            IInvoiceTemplateService? templateService = null)
            : base(settingRepository, encryptionService, securityValidator, logger, configuration, currentUserService, tenantRepository, templateService)
        {
        }

        public Task<MimeEntity> InvokeBuildEmailMessageBodyAsync(
            int tenantId,
            string companyName,
            string body,
            byte[]? attachmentBytes = null,
            string? attachmentName = null,
            CancellationToken cancellationToken = default)
            => BuildEmailMessageBodyAsync(tenantId, companyName, body, attachmentBytes, attachmentName, cancellationToken);

        public override Task SendEmailWithConfigAsync(
            TenantEmailSetting setting,
            string toEmail,
            string subject,
            string body,
            byte[]? attachmentBytes = null,
            string? attachmentName = null,
            CancellationToken cancellationToken = default)
        {
            CapturedSetting = setting;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task SendEmailForTenantAsync_SwitchesSenderBetweenRegisteredAndVerifiedCustomEmail()
    {
        _configMock.Setup(c => c["EmailSettings:Email"]).Returns("relay@ibms.test");
        _configMock.Setup(c => c["EmailSettings:AppPassword"]).Returns("relay-secret");
        _configMock.Setup(c => c["EmailSettings:Host"]).Returns("smtp.gmail.com");
        _configMock.Setup(c => c["EmailSettings:Port"]).Returns("587");

        _tenantRepoMock.Setup(t => t.GetByIdAsync(2))
            .ReturnsAsync(new Tenant { Id = 2, Name = "ACME Tech", CompanyEmail = "registered@acmetech.com" });

        var setting = new TenantEmailSetting
        {
            TenantId = 2,
            Provider = "Office365",
            SmtpHost = "smtp-mail.outlook.com",
            SmtpPort = 587,
            Username = "custom@outlook.com",
            FromEmail = "custom@outlook.com",
            FromName = "ACME Tech Corp",
            EncryptionMode = "StartTls",
            IsEnabled = true,
            UseRegisteredEmail = true,
            IsVerified = true
        };
        _settingRepoMock.Setup(r => r.GetByTenantIdAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(setting);

        var service = new CapturingEmailService(
            _settingRepoMock.Object,
            _encryptionServiceMock.Object,
            _securityValidator,
            NullLogger<EmailService>.Instance,
            _configMock.Object,
            _currentUserServiceMock.Object,
            _tenantRepoMock.Object);

        // Toggle ON -> sends from configured/verified email (custom@outlook.com)
        await service.SendEmailForTenantAsync(2, "client@example.com", "Invoice", "Body");
        Assert.NotNull(service.CapturedSetting);
        Assert.Equal("custom@outlook.com", service.CapturedSetting!.FromEmail);
        Assert.Equal("ACME Tech Corp", service.CapturedSetting.FromName);

        // Toggle OFF -> falls back to default credentials email (relay@ibms.test)
        setting.UseRegisteredEmail = false;
        await service.SendEmailForTenantAsync(2, "client@example.com", "Invoice", "Body");
        Assert.Equal("relay@ibms.test", service.CapturedSetting!.FromEmail);
        Assert.Equal("relay@ibms.test", service.CapturedSetting.Username);

        // Toggle ON with saved App Password -> authenticates directly as configured sender (From: custom@outlook.com)
        setting.UseRegisteredEmail = true;
        setting.PasswordProtected = "enc:v2:k1:app_password_secret";
        await service.SendEmailForTenantAsync(2, "client@example.com", "Invoice", "Body");
        Assert.Equal("custom@outlook.com", service.CapturedSetting!.FromEmail);
        Assert.Equal("custom@outlook.com", service.CapturedSetting.Username);
        Assert.Equal("enc:v2:k1:app_password_secret", service.CapturedSetting.PasswordProtected);
    }

    [Fact]
    public async Task BuildEmailMessageBodyAsync_EmbedsUpdatedCompanyLogoAsInlineResourceInHtmlEmails()
    {
        var templateServiceMock = new Mock<IInvoiceTemplateService>();
        templateServiceMock
            .Setup(s => s.GetCompanyBrandingAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyBrandingDto
            {
                Branding = new BrandingConfigDto
                {
                    LogoUrl = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=",
                    LogoName = "updated.png"
                }
            });

        var service = new CapturingEmailService(
            _settingRepoMock.Object,
            _encryptionServiceMock.Object,
            _securityValidator,
            NullLogger<EmailService>.Instance,
            _configMock.Object,
            _currentUserServiceMock.Object,
            _tenantRepoMock.Object,
            templateServiceMock.Object);

        var bodyEntity = await service.InvokeBuildEmailMessageBodyAsync(
            2,
            "Acme Technologies",
            "<div style='font-family:sans-serif;'><p>Dear Customer,</p></div>",
            new byte[] { 1, 2, 3 },
            "INV-001.pdf");

        var mixed = Assert.IsType<Multipart>(bodyEntity);
        var related = mixed.OfType<MultipartRelated>().FirstOrDefault();
        Assert.NotNull(related);

        var htmlPart = related!.OfType<TextPart>().FirstOrDefault(t => t.IsHtml);
        Assert.NotNull(htmlPart);
        Assert.Contains("src=\"cid:company-brand-logo\"", htmlPart!.Text);
        Assert.Contains("alt=\"Acme Technologies\"", htmlPart.Text);

        var logoResource = related.OfType<MimePart>().FirstOrDefault(p => p.ContentId == "company-brand-logo");
        Assert.NotNull(logoResource);
        Assert.Equal("image/png", logoResource!.ContentType.MimeType);
    }

    [Fact]
    public async Task BuildEmailMessageBodyAsync_LeavesPlainTextEmailsUnchanged()
    {
        var templateServiceMock = new Mock<IInvoiceTemplateService>();
        templateServiceMock
            .Setup(s => s.GetCompanyBrandingAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyBrandingDto
            {
                Branding = new BrandingConfigDto
                {
                    LogoUrl = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
                }
            });

        var service = new CapturingEmailService(
            _settingRepoMock.Object,
            _encryptionServiceMock.Object,
            _securityValidator,
            NullLogger<EmailService>.Instance,
            _configMock.Object,
            _currentUserServiceMock.Object,
            _tenantRepoMock.Object,
            templateServiceMock.Object);

        var bodyEntity = await service.InvokeBuildEmailMessageBodyAsync(2, "Acme Technologies", "Plain text body");

        var textPart = Assert.IsType<TextPart>(bodyEntity);
        Assert.False(textPart.IsHtml);
        Assert.Equal("Plain text body", textPart.Text);
    }
}
