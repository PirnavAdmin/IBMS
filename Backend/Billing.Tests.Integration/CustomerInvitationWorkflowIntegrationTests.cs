using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Billing.API.Controllers;
using Billing.Application;
using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.Customer;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Billing.Infrastructure.Data;
using Billing.Infrastructure.Repositories;
using Billing.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using Moq;
using Xunit;

namespace Billing.Tests.Integration;

public class CustomerInvitationWorkflowIntegrationTests
{
    private sealed class SentEmailRecord
    {
        public int TenantId { get; init; }
        public string ToEmail { get; init; } = string.Empty;
        public string Subject { get; init; } = string.Empty;
        public string Body { get; init; } = string.Empty;
    }

    private sealed class TestFixture : IDisposable
    {
        private readonly string _dbName;
        public BillingDbContext Db { get; }
        public CustomerInvitationRepository InvitationRepo { get; }
        public CustomerRepository CustomerRepo { get; }
        public UserRepository UserRepo { get; }
        public TenantRepository TenantRepo { get; }
        public CustomerInvitationService InvitationService { get; }
        public AuthService AuthService { get; }
        public List<SentEmailRecord> SentEmails { get; } = new();

        public TestFixture(string dbName)
        {
            _dbName = dbName;
            AppUrlResolver.Configure("https://app.ibms-test.local", "https://api.ibms-test.local");
            Db = CreateContext(dbName);

            InvitationRepo = new CustomerInvitationRepository(Db);
            CustomerRepo = new CustomerRepository(Db);
            UserRepo = new UserRepository(Db);
            TenantRepo = new TenantRepository(Db);
            var sessionRepo = new UserSessionRepository(Db);

            var emailMock = new Mock<IEmailService>();
            emailMock
                .Setup(e => e.SendEmailForTenantAsync(
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<byte[]?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback<int, string, string, string, byte[]?, string?, CancellationToken>((tid, to, subject, body, _, _, _) =>
                {
                    SentEmails.Add(new SentEmailRecord
                    {
                        TenantId = tid,
                        ToEmail = to,
                        Subject = subject,
                        Body = body
                    });
                })
                .Returns(Task.CompletedTask);

            var jwtSettings = new JwtSettings
            {
                SecretKey = "SuperSecretIntegrationTestSigningKey_ForIBMS_2026!",
                Issuer = "IBMS.Test",
                Audience = "IBMS.Test.Client",
                AccessTokenExpirationMinutes = 60,
                RefreshTokenExpirationDays = 7
            };
            var jwtService = new JwtTokenService(jwtSettings);

            InvitationService = new CustomerInvitationService(
                InvitationRepo,
                CustomerRepo,
                UserRepo,
                TenantRepo,
                emailMock.Object);

            AuthService = new AuthService(
                UserRepo,
                sessionRepo,
                jwtService,
                jwtSettings,
                TenantRepo,
                customerRepository: CustomerRepo);

            SeedTenants();
        }

        public BillingDbContext CreateSeparateScopeContext() => CreateContext(_dbName);

        public CustomerInvitationService CreateServiceForContext(BillingDbContext ctx)
        {
            var emailMock = new Mock<IEmailService>();
            return new CustomerInvitationService(
                new CustomerInvitationRepository(ctx),
                new CustomerRepository(ctx),
                new UserRepository(ctx),
                new TenantRepository(ctx),
                emailMock.Object);
        }

        private static BillingDbContext CreateContext(string dbName)
        {
            var opts = new DbContextOptionsBuilder<BillingDbContext>()
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            return new BillingDbContext(opts);
        }

        private void SeedTenants()
        {
            if (Db.Tenants.Any()) return;

            Db.Tenants.AddRange(
                new Tenant { Id = 1, Name = "Acme Holdings", TenantCode = "ACME", BaseCurrencyCode = "INR", Status = "Active" },
                new Tenant { Id = 2, Name = "Globex Corp", TenantCode = "GLOBEX", BaseCurrencyCode = "USD", Status = "Active" });

            Db.Users.AddRange(
                new User
                {
                    Id = 10,
                    TenantId = 1,
                    Name = "Acme Admin",
                    Username = "admin@acme.test",
                    Email = "admin@acme.test",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
                    Roles = new List<string> { "TenantAdmin" },
                    Status = "Active"
                },
                new User
                {
                    Id = 20,
                    TenantId = 2,
                    Name = "Globex Admin",
                    Username = "admin@globex.test",
                    Email = "admin@globex.test",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
                    Roles = new List<string> { "TenantAdmin" },
                    Status = "Active"
                });

            Db.SaveChanges();
        }

        public static string ExtractTokenFromEmail(string htmlBody)
        {
            var match = Regex.Match(htmlBody, @"/accept-invitation/([A-Za-z0-9\-_]+)");
            Assert.True(match.Success, "Invitation email body did not contain /accept-invitation/<token> link.");
            return Uri.UnescapeDataString(match.Groups[1].Value);
        }

        public static CustomerInvitationsController BuildController(
            ICustomerInvitationService service,
            int userId,
            int tenantId,
            string role)
        {
            var controller = new CustomerInvitationsController(service);
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim("TenantId", tenantId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim("role", role)
            };
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
                }
            };
            return controller;
        }

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public async Task EndToEnd_Invite_Register_Login_Claims_And_SingleUseReuseRejected()
    {
        using var fx = new TestFixture(Guid.NewGuid().ToString("N"));

        // 1. Tenant Admin sends invitation (no Customer or User created yet)
        var createRes = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest
            {
                CustomerName = "Priya Sharma",
                Email = "priya@customer.com",
                PhoneNumber = "+919876543210"
            },
            tenantId: 1,
            createdByUserId: 10);

        Assert.True(createRes.Success, createRes.Message);
        Assert.NotNull(createRes.Data);
        Assert.Equal("Pending", createRes.Data!.Status);
        Assert.Equal("priya@customer.com", createRes.Data.Email);
        Assert.Null(await fx.CustomerRepo.GetByEmailAsync("priya@customer.com", 1));
        Assert.Null(await fx.UserRepo.GetByEmailAsync("priya@customer.com"));

        // 2. Customer receives invitation email with correct subject, business name, and frontend link
        Assert.Single(fx.SentEmails);
        var email = fx.SentEmails[0];
        Assert.Equal(CustomerInvitationService.InvitationEmailSubject, email.Subject);
        Assert.Contains("Acme Holdings", email.Body);
        Assert.Contains("https://app.ibms-test.local/accept-invitation/", email.Body);
        var token = TestFixture.ExtractTokenFromEmail(email.Body);

        // Verify raw token is NOT stored in DB (only SHA-256 hash)
        var storedInvitation = await fx.Db.CustomerInvitations.SingleAsync(ci => ci.Id == createRes.Data.Id);
        Assert.DoesNotContain(token, storedInvitation.TokenHash);
        Assert.Equal(CustomerInvitationService.ComputeTokenHash(token), storedInvitation.TokenHash);

        // 3. Validate token before opening form
        var valRes = await fx.InvitationService.ValidateInvitationAsync(token);
        Assert.True(valRes.Success);
        Assert.True(valRes.Data!.Valid);
        Assert.Equal("priya@customer.com", valRes.Data.Email);
        Assert.Equal("Acme Holdings", valRes.Data.TenantName);

        // 4. Customer creates account via invitation
        var acceptRes = await fx.InvitationService.AcceptInvitationAsync(
            token,
            new AcceptCustomerInvitationRequest
            {
                FullName = "Priya Sharma",
                Email = "priya@customer.com",
                PhoneNumber = "+919876543210",
                Password = "Customer@2026",
                ConfirmPassword = "Customer@2026"
            });

        Assert.True(acceptRes.Success, acceptRes.Message);
        Assert.True(acceptRes.Data!.CustomerId > 0);
        Assert.Equal(1, acceptRes.Data.TenantId);

        // Verify Tenant Admin login continues working identically
        var adminLogin = await fx.AuthService.Login(
            new LoginRequest { Email = "admin@acme.test", Password = "Admin@123" },
            "127.0.0.1",
            "IntegrationTest");
        Assert.True(adminLogin.Success, adminLogin.Message);
        Assert.Equal("TenantAdmin", adminLogin.User!.Role);

        // 5 & 6. Customer can log in via existing AuthService and receives Customer role + TenantId + customer_id
        var loginRes = await fx.AuthService.Login(
            new LoginRequest
            {
                Email = "priya@customer.com",
                Password = "Customer@2026"
            },
            "127.0.0.1",
            "IntegrationTest");

        Assert.True(loginRes.Success, loginRes.Message);
        Assert.False(string.IsNullOrWhiteSpace(loginRes.AccessToken));
        Assert.Equal("Customer", loginRes.User!.Role);
        Assert.Equal("1", loginRes.User.TenantId);
        Assert.Equal(acceptRes.Data.CustomerId, loginRes.User.CustomerId);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(loginRes.AccessToken);
        Assert.Contains(jwt.Claims, c => c.Type == "customer_id" && c.Value == acceptRes.Data.CustomerId.ToString());
        Assert.Contains(jwt.Claims, c => c.Type == "TenantId" && c.Value == "1");
        Assert.Contains(jwt.Claims, c => (c.Type == ClaimTypes.Role || c.Type == "role") && c.Value == "Customer");

        // Customer role cannot call Tenant invitation management endpoints
        var customerController = TestFixture.BuildController(fx.InvitationService, acceptRes.Data.UserId, 1, "Customer");
        var forbidResult = await customerController.GetInvitations(new CustomerInvitationQueryParameters());
        Assert.IsType<ForbidResult>(forbidResult);

        // 7 & 8. Same invitation link cannot be reused by same or another person
        var revalidate = await fx.InvitationService.ValidateInvitationAsync(token);
        Assert.True(revalidate.Success);
        Assert.False(revalidate.Data!.Valid);
        Assert.Equal("ALREADY_USED", revalidate.Data.Code);
        Assert.Equal(CustomerInvitationService.InvitationUsedMessage, revalidate.Data.Message);

        var reuseAttempt = await fx.InvitationService.AcceptInvitationAsync(
            token,
            new AcceptCustomerInvitationRequest
            {
                FullName = "Second Person",
                Email = "priya@customer.com",
                PhoneNumber = "+919999999999",
                Password = "Customer@2026",
                ConfirmPassword = "Customer@2026"
            });

        Assert.False(reuseAttempt.Success);
        Assert.Equal(CustomerInvitationService.InvitationUsedMessage, reuseAttempt.Message);
        Assert.Equal(1, await fx.Db.Customers.CountAsync(c => c.Email == "priya@customer.com"));
    }

    [Fact]
    public async Task Expired_Revoked_And_WrongEmail_Are_Rejected()
    {
        using var fx = new TestFixture(Guid.NewGuid().ToString("N"));

        var createExpired = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Expired User", Email = "expired@test.com" },
            tenantId: 1,
            createdByUserId: 10);
        var expiredToken = TestFixture.ExtractTokenFromEmail(fx.SentEmails.Last().Body);

        var entity = await fx.Db.CustomerInvitations.SingleAsync(ci => ci.Id == createExpired.Data!.Id);
        entity.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-5);
        await fx.Db.SaveChangesAsync();

        // 9. Expired invitation rejected
        var valExpired = await fx.InvitationService.ValidateInvitationAsync(expiredToken);
        Assert.False(valExpired.Data!.Valid);
        Assert.Equal("EXPIRED", valExpired.Data.Code);

        var acceptExpired = await fx.InvitationService.AcceptInvitationAsync(
            expiredToken,
            new AcceptCustomerInvitationRequest
            {
                FullName = "Expired User",
                PhoneNumber = "9876543210",
                Password = "Customer@2026",
                ConfirmPassword = "Customer@2026"
            });
        Assert.False(acceptExpired.Success);

        // 10. Revoked invitation rejected
        var createRevoked = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Revoked User", Email = "revoked@test.com" },
            tenantId: 1,
            createdByUserId: 10);
        var revokedToken = TestFixture.ExtractTokenFromEmail(fx.SentEmails.Last().Body);

        var revokeRes = await fx.InvitationService.RevokeInvitationAsync(createRevoked.Data!.Id, 1);
        Assert.True(revokeRes.Success);
        Assert.Equal("Revoked", revokeRes.Data!.Status);

        var valRevoked = await fx.InvitationService.ValidateInvitationAsync(revokedToken);
        Assert.False(valRevoked.Data!.Valid);
        Assert.Equal("REVOKED", valRevoked.Data.Code);

        // 11. Wrong email rejected
        var createMismatch = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Invited Bob", Email = "bob@test.com" },
            tenantId: 1,
            createdByUserId: 10);
        var bobToken = TestFixture.ExtractTokenFromEmail(fx.SentEmails.Last().Body);

        var wrongEmailAccept = await fx.InvitationService.AcceptInvitationAsync(
            bobToken,
            new AcceptCustomerInvitationRequest
            {
                FullName = "Eve",
                Email = "eve@test.com",
                PhoneNumber = "9876543210",
                Password = "Customer@2026",
                ConfirmPassword = "Customer@2026"
            });
        Assert.False(wrongEmailAccept.Success);
        Assert.Contains("match", wrongEmailAccept.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DuplicatePending_ResendInvalidatesOld_ExistingUser_And_TenantIsolation()
    {
        using var fx = new TestFixture(Guid.NewGuid().ToString("N"));

        // 12. Duplicate pending invitations prevented; Resend invalidates previous token
        var firstInvite = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Riya", Email = "riya@test.com" },
            tenantId: 1,
            createdByUserId: 10);
        Assert.True(firstInvite.Success);
        var oldToken = TestFixture.ExtractTokenFromEmail(fx.SentEmails.Last().Body);

        var dupInvite = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Riya", Email = "RIYA@test.com" },
            tenantId: 1,
            createdByUserId: 10);
        Assert.False(dupInvite.Success);

        var resendRes = await fx.InvitationService.ResendInvitationAsync(firstInvite.Data!.Id, 1);
        Assert.True(resendRes.Success);
        var newToken = TestFixture.ExtractTokenFromEmail(fx.SentEmails.Last().Body);
        Assert.NotEqual(oldToken, newToken);

        var oldValidation = await fx.InvitationService.ValidateInvitationAsync(oldToken);
        Assert.False(oldValidation.Data!.Valid);
        var newValidation = await fx.InvitationService.ValidateInvitationAsync(newToken);
        Assert.True(newValidation.Data!.Valid);

        // 14. Tenant B cannot view, resend, or revoke Tenant A's invitation
        var tenantBList = await fx.InvitationService.GetInvitationsAsync(2, new CustomerInvitationQueryParameters());
        Assert.True(tenantBList.Success);
        Assert.Empty(tenantBList.Data!.Items);

        var crossResend = await fx.InvitationService.ResendInvitationAsync(firstInvite.Data.Id, 2);
        Assert.False(crossResend.Success);
        var crossRevoke = await fx.InvitationService.RevokeInvitationAsync(firstInvite.Data.Id, 2);
        Assert.False(crossRevoke.Success);

        // 13. Existing user / customer non-duplication check (existing admin email + existing customer email)
        var existingAdminInvite = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Existing Admin", Email = "admin@globex.test" },
            tenantId: 1,
            createdByUserId: 10);
        Assert.False(existingAdminInvite.Success);

        fx.Db.Customers.Add(new Customer
        {
            Id = 500,
            TenantId = 1,
            CustomerCode = "CUST-500",
            Name = "Already Linked",
            Email = "already@acme.test",
            Status = "Active"
        });
        await fx.Db.SaveChangesAsync();

        var existingCustomerInvite = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Already Linked", Email = "already@acme.test" },
            tenantId: 1,
            createdByUserId: 10);
        Assert.False(existingCustomerInvite.Success);
    }

    [Fact]
    public async Task SimultaneousRegistrations_CannotConsumeSingleInvitationTwice()
    {
        var dbName = Guid.NewGuid().ToString("N");
        using var fx = new TestFixture(dbName);

        var createRes = await fx.InvitationService.CreateInvitationAsync(
            new CreateCustomerInvitationRequest { CustomerName = "Race Customer", Email = "race@test.com" },
            tenantId: 1,
            createdByUserId: 10);
        Assert.True(createRes.Success);
        var token = TestFixture.ExtractTokenFromEmail(fx.SentEmails.Single().Body);

        // Two separate scoped DbContexts attempting simultaneous registration with the same token
        using var ctxA = fx.CreateSeparateScopeContext();
        using var ctxB = fx.CreateSeparateScopeContext();
        var svcA = fx.CreateServiceForContext(ctxA);
        var svcB = fx.CreateServiceForContext(ctxB);

        var reqA = new AcceptCustomerInvitationRequest
        {
            FullName = "Race User A",
            PhoneNumber = "9876543210",
            Password = "Customer@2026",
            ConfirmPassword = "Customer@2026"
        };
        var reqB = new AcceptCustomerInvitationRequest
        {
            FullName = "Race User B",
            PhoneNumber = "9876543211",
            Password = "Customer@2026",
            ConfirmPassword = "Customer@2026"
        };

        var results = await Task.WhenAll(
            Task.Run(() => svcA.AcceptInvitationAsync(token, reqA)),
            Task.Run(() => svcB.AcceptInvitationAsync(token, reqB)));

        var summary = string.Join(" | ", results.Select(r => $"{r.Success}:{r.Message}"));
        Assert.True(results.Count(r => r.Success) == 1, summary);
        Assert.True(results.Count(r => !r.Success && r.Message == CustomerInvitationService.InvitationUsedMessage) == 1, summary);

        using var verifyCtx = fx.CreateSeparateScopeContext();
        Assert.Equal(1, await verifyCtx.Users.CountAsync(u => u.Email == "race@test.com"));
        Assert.Equal(1, await verifyCtx.Customers.CountAsync(c => c.Email == "race@test.com"));
    }

    private sealed class InspectableEmailService : EmailService
    {
        public InspectableEmailService(
            ITenantEmailSettingRepository settingRepository,
            ISecretEncryptionService encryptionService,
            ISmtpSecurityValidator securityValidator,
            IConfiguration configuration,
            ITenantRepository tenantRepository)
            : base(settingRepository, encryptionService, securityValidator, NullLogger<EmailService>.Instance, configuration, null, tenantRepository, null)
        {
        }

        public Task<MimeEntity> RenderBodyAsync(int tenantId, string companyName, string body) =>
            BuildEmailMessageBodyAsync(tenantId, companyName, body, null, null, CancellationToken.None);
    }

    [Fact]
    public async Task EmailBody_DoesNotInjectCompanyDetailsHeaderOrLogo()
    {
        using var fx = new TestFixture(Guid.NewGuid().ToString("N"));
        var tenant = await fx.Db.Tenants.SingleAsync(t => t.Id == 1);
        tenant.CompanyEmail = "billing@acme.test";
        tenant.Phone = "+91-9000012345";
        tenant.Address = "Bengaluru, India";
        await fx.Db.SaveChangesAsync();

        var emailSvc = new InspectableEmailService(
            new Mock<ITenantEmailSettingRepository>().Object,
            new Mock<ISecretEncryptionService>().Object,
            new Mock<ISmtpSecurityValidator>().Object,
            new ConfigurationBuilder().Build(),
            fx.TenantRepo);

        const string originalHtml = "<div><h2>You are invited</h2><p>Welcome</p></div>";
        var entity = await emailSvc.RenderBodyAsync(
            1,
            "Acme Holdings",
            originalHtml);

        var htmlPart = Assert.IsType<TextPart>(entity);
        Assert.True(htmlPart.IsHtml);
        Assert.Equal(originalHtml, htmlPart.Text);
        Assert.DoesNotContain("tenant-company-email-header", htmlPart.Text);
        Assert.DoesNotContain("billing@acme.test", htmlPart.Text);
        Assert.DoesNotContain("+91-9000012345", htmlPart.Text);
        Assert.DoesNotContain("Bengaluru, India", htmlPart.Text);
        Assert.DoesNotContain("company-brand-logo", htmlPart.Text);
        Assert.DoesNotContain("pirnav", htmlPart.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", htmlPart.Text, StringComparison.OrdinalIgnoreCase);
    }
}
