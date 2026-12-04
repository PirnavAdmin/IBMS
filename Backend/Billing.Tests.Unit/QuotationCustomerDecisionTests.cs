using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts.Quotation;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Moq;
using Xunit;

namespace Billing.Tests.Unit;

public class QuotationCustomerDecisionTests
{
    private readonly Mock<IQuotationRepository> _mockQuotationRepo = new();
    private readonly Mock<IInvoiceRepository> _mockInvoiceRepo = new();
    private readonly Mock<IUnitOfWork> _mockUnitOfWork = new();
    private readonly Mock<IFinancialCalculationEngine> _mockFinancialEngine = new();
    private readonly Mock<INumberGenerationService> _mockNumberService = new();
    private readonly Mock<IAuditLogRepository> _mockAuditRepo = new();
    private readonly Mock<IEmailService> _mockEmail = new();
    private readonly Mock<IOutboxService> _mockOutbox = new();
    private readonly Mock<ITenantRepository> _mockTenantRepo = new();
    private readonly Mock<IInAppNotificationService> _mockInAppNotif = new();
    private readonly QuotationActionService _service;

    public QuotationCustomerDecisionTests()
    {
        _service = new QuotationActionService(
            _mockQuotationRepo.Object,
            _mockInvoiceRepo.Object,
            _mockUnitOfWork.Object,
            _mockFinancialEngine.Object,
            _mockNumberService.Object,
            _mockAuditRepo.Object,
            _mockEmail.Object,
            _mockOutbox.Object,
            null,
            _mockTenantRepo.Object,
            null,
            null,
            _mockInAppNotif.Object);
    }

    [Fact]
    public async Task ProcessCustomerDecision_Approve_MarksQuotationApproved_AndSetsDecision()
    {
        // Arrange
        const string token = "token123";
        var q = new Quotation
        {
            Id = 10,
            TenantId = 1,
            Status = QuotationStatus.Sent,
            QuoteNumber = "QT-100",
            PublicActionToken = token,
            CustomerId = 200,
            Customer = new Customer { Id = 200, Name = "Alice", Email = "alice@example.com", Currency = "INR" },
            TotalAmount = 1500m
        };

        _mockQuotationRepo.Setup(r => r.GetByPublicActionTokenAsync(token, 1)).ReturnsAsync(q);
        _mockTenantRepo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new Tenant { Id = 1, Name = "Test Company" });

        // Act
        var result = await _service.ProcessCustomerDecisionAsync(token, "approve", 1);

        // Assert
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.IsAlreadyRecorded);
        Assert.Equal("Approved", result.Data.Decision);
        Assert.Equal(QuotationStatus.Approved, q.Status);
        Assert.Equal("Approved", q.CustomerDecision);
        Assert.NotNull(q.CustomerRespondedAtUtc);

        _mockQuotationRepo.Verify(r => r.UpdateAsync(q), Times.Once);
        _mockAuditRepo.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.Action == "Approved"), default), Times.Once);
    }

    [Fact]
    public async Task ProcessCustomerDecision_Decline_MarksQuotationCancelled_AndSetsDecision()
    {
        // Arrange
        const string token = "token456";
        var q = new Quotation
        {
            Id = 20,
            TenantId = 1,
            Status = QuotationStatus.Sent,
            QuoteNumber = "QT-200",
            PublicActionToken = token,
            CustomerId = 200,
            Customer = new Customer { Id = 200, Name = "Bob", Email = "bob@example.com", Currency = "INR" },
            TotalAmount = 2500m
        };

        _mockQuotationRepo.Setup(r => r.GetByPublicActionTokenAsync(token, 1)).ReturnsAsync(q);
        _mockTenantRepo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new Tenant { Id = 1, Name = "Test Company" });

        // Act
        var result = await _service.ProcessCustomerDecisionAsync(token, "decline", 1);

        // Assert
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.IsAlreadyRecorded);
        Assert.Equal("Declined", result.Data.Decision);
        Assert.Equal(QuotationStatus.Cancelled, q.Status);
        Assert.Equal("Declined", q.CustomerDecision);
        Assert.NotNull(q.CustomerRespondedAtUtc);
        Assert.Contains("Declined by customer", q.Notes);

        _mockQuotationRepo.Verify(r => r.UpdateAsync(q), Times.Once);
    }

    [Fact]
    public async Task ProcessCustomerDecision_SecondClick_IsSingleUseLocked_DoesNotChangeStatus()
    {
        // Arrange - quotation already approved
        const string token = "token789";
        var initialRespondedAt = DateTime.UtcNow.AddMinutes(-10);
        var q = new Quotation
        {
            Id = 30,
            TenantId = 1,
            Status = QuotationStatus.Approved,
            QuoteNumber = "QT-300",
            PublicActionToken = token,
            CustomerId = 300,
            Customer = new Customer { Id = 300, Name = "Charlie", Email = "charlie@example.com", Currency = "INR" },
            TotalAmount = 3000m,
            CustomerDecision = "Approved",
            CustomerRespondedAtUtc = initialRespondedAt
        };

        _mockQuotationRepo.Setup(r => r.GetByPublicActionTokenAsync(token, 1)).ReturnsAsync(q);
        _mockTenantRepo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new Tenant { Id = 1, Name = "Test Company" });

        // Act - Customer clicks "decline" button after having already approved
        var result = await _service.ProcessCustomerDecisionAsync(token, "decline", 1);

        // Assert
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.IsAlreadyRecorded); // LOCKED
        Assert.Equal("Approved", result.Data.Decision); // Preserves first decision
        Assert.Equal(QuotationStatus.Approved, q.Status); // Status must NOT change to Cancelled!
        Assert.Equal(initialRespondedAt, q.CustomerRespondedAtUtc);

        // UpdateAsync must NOT have been called on second click!
        _mockQuotationRepo.Verify(r => r.UpdateAsync(It.IsAny<Quotation>()), Times.Never);
    }

    [Fact]
    public async Task ProcessCustomerDecision_InvalidToken_Fails()
    {
        // Arrange
        _mockQuotationRepo.Setup(r => r.GetByPublicActionTokenAsync("invalid", 1)).ReturnsAsync((Quotation?)null);

        // Act
        var result = await _service.ProcessCustomerDecisionAsync("invalid", "approve", 1);

        // Assert
        Assert.False(result.Success);
        Assert.Equal("NOT_FOUND", result.ErrorCode);
    }

    [Fact]
    public async Task GetCustomerDecisionPreview_PendingQuotation_DoesNotMutateOrLockQuotation()
    {
        // Arrange
        const string token = "preview-token-1";
        var q = new Quotation
        {
            Id = 40,
            TenantId = 1,
            Status = QuotationStatus.Sent,
            QuoteNumber = "QT-400",
            PublicActionToken = token,
            CustomerId = 400,
            Customer = new Customer { Id = 400, Name = "Prefetch User", Email = "prefetch@example.com", Currency = "INR" },
            TotalAmount = 3200m
        };

        _mockQuotationRepo.Setup(r => r.GetByPublicActionTokenAsync(token, 1)).ReturnsAsync(q);
        _mockTenantRepo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new Tenant { Id = 1, Name = "Test Company" });

        // Act
        var preview = await _service.GetCustomerDecisionPreviewAsync(token, "approve", 1);

        // Assert - Scanner / GET preview leaves quotation untouched & unlocked
        Assert.True(preview.Success);
        Assert.NotNull(preview.Data);
        Assert.False(preview.Data.IsAlreadyRecorded);
        Assert.Equal("Approve", preview.Data.Decision);
        Assert.Equal(QuotationStatus.Sent, q.Status);
        Assert.Null(q.CustomerRespondedAtUtc);
        Assert.Null(q.CustomerDecision);
        _mockQuotationRepo.Verify(r => r.UpdateAsync(It.IsAny<Quotation>()), Times.Never);
        _mockAuditRepo.Verify(a => a.AddAsync(It.IsAny<AuditLog>(), default), Times.Never);
        _mockInAppNotif.Verify(n => n.PublishTenantNotificationAsync(It.IsAny<Billing.Contracts.Notification.PublishTenantNotificationCommand>(), default), Times.Never);
    }

    [Fact]
    public async Task QuotationsController_DirectPublicDecision_GetApprovesImmediately_AndSecondClickShowsAlreadyRecorded()
    {
        // Arrange
        const string token = "controller-direct-token";
        var q = new Quotation
        {
            Id = 41,
            TenantId = 2,
            Status = QuotationStatus.Sent,
            QuoteNumber = "QT-410",
            PublicActionToken = token,
            CustomerId = 410,
            Customer = new Customer { Id = 410, Name = "Mobile User", Email = "mobile@example.com", Currency = "INR" },
            TotalAmount = 4500m
        };

        _mockQuotationRepo.Setup(r => r.GetByPublicActionTokenAsync(token, 2)).ReturnsAsync(q);
        _mockTenantRepo.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(new Tenant { Id = 2, Name = "Acme Corp" });

        var controller = new Billing.API.Controllers.QuotationsController(
            new Mock<IQuotationService>().Object,
            _service,
            Mock.Of<Microsoft.Extensions.Logging.ILogger<Billing.API.Controllers.QuotationsController>>())
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext
            {
                HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext()
            }
        };

        // 1. First GET click approves immediately and shows Quotation Approved!
        var firstAction = await controller.PublicProcessQuotationDecision(token, "approve", 2);
        var firstContent = Assert.IsType<Microsoft.AspNetCore.Mvc.ContentResult>(firstAction);
        Assert.Contains("Quotation Approved!", firstContent.Content);
        Assert.Equal(QuotationStatus.Approved, q.Status);
        Assert.NotNull(q.CustomerRespondedAtUtc);

        // 2. Subsequent click on Decline (or Approve) shows Decision Already Recorded and does not change status
        var secondAction = await controller.PublicProcessQuotationDecision(token, "decline", 2);
        var secondContent = Assert.IsType<Microsoft.AspNetCore.Mvc.ContentResult>(secondAction);
        Assert.Contains("Decision Already Recorded", secondContent.Content);
        Assert.Equal(QuotationStatus.Approved, q.Status);
    }

    [Fact]
    public async Task AppUrlResolver_PrefersActiveNonLoopbackRequestOriginForTeammateAndCustomerLinks()
    {
        Billing.Application.Common.AppUrlResolver.Configure("http://localhost:5271", "http://localhost:5271");

        string? capturedBody = null;
        var q = new Quotation
        {
            Id = 505,
            TenantId = 2,
            QuoteNumber = "QT-2026-0505",
            Status = QuotationStatus.Draft,
            CustomerId = 10,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            TotalAmount = 1500m,
            Customer = new Customer { Id = 10, Name = "Teammate Customer", Email = "customer@example.com", Currency = "INR" },
            Items = new List<QuotationItem> { new() { Id = 1, Description = "Consulting", Quantity = 1, UnitPrice = 1500m, TotalAmount = 1500m } }
        };

        _mockQuotationRepo.Setup(r => r.GetByIdForUpdateAsync(505, 2)).ReturnsAsync(q);
        _mockTenantRepo.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(new Tenant { Id = 2, Name = "Acme Technologies" });
        _mockEmail.Setup(e => e.SendEmailAsync(
                "customer@example.com",
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<byte[]?>(),
                It.IsAny<string?>()))
            .Callback<string, string, string, byte[]?, string?>((_, _, body, _, _) => capturedBody = body)
            .Returns(Task.CompletedTask);

        using (Billing.Application.Common.AppUrlResolver.UseRequestUrls("https://acme-share.ngrok-free.app", "https://acme-share.ngrok-free.app"))
        {
            Assert.Equal("https://acme-share.ngrok-free.app", Billing.Application.Common.AppUrlResolver.GetFrontendBaseUrl());
            Assert.Equal("https://acme-share.ngrok-free.app", Billing.Application.Common.AppUrlResolver.GetApiBaseUrl());

            var res = await _service.SendQuotationAsync(505, 2, "acme-admin");
            Assert.True(res.Success);
        }

        Assert.NotNull(capturedBody);
        Assert.Contains("https://acme-share.ngrok-free.app/api/v1/quotations/public/decision", capturedBody);
        Assert.DoesNotContain("localhost", capturedBody);
        Assert.DoesNotContain("127.0.0.1", capturedBody);

        // Once the request scope ends, localhost falls back to LAN/configured resolution cleanly.
        Assert.DoesNotContain("acme-share.ngrok-free.app", Billing.Application.Common.AppUrlResolver.GetApiBaseUrl());
    }
}
