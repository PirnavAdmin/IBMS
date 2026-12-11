using System.Security.Claims;
using Billing.API.Controllers;
using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.Financial;
using Billing.Contracts.Numbering;
using Billing.Contracts.Payment;
using Billing.Contracts.PurchaseRequest;
using Billing.Contracts.Quotation;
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
using Moq;
using Xunit;

namespace Billing.Tests.Integration;

public class PurchaseRequestWorkflowIntegrationTests
{
    private static BillingDbContext CreateDb(string dbName)
    {
        var opts = new DbContextOptionsBuilder<BillingDbContext>()
            .UseInMemoryDatabase(dbName)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new BillingDbContext(opts);
    }

    private static ClaimsPrincipal BuildPrincipal(int userId, int tenantId, string role, int? customerId = null, string? email = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new("UserId", userId.ToString()),
            new("TenantId", tenantId.ToString()),
            new("tenant_id", tenantId.ToString()),
            new(ClaimTypes.Role, role),
            new("role", role),
            new(ClaimTypes.Name, email ?? $"user{userId}@test.local"),
        };
        if (customerId.HasValue)
        {
            claims.Add(new Claim("customer_id", customerId.Value.ToString()));
            claims.Add(new Claim("CustomerId", customerId.Value.ToString()));
        }
        if (!string.IsNullOrWhiteSpace(email))
        {
            claims.Add(new Claim(ClaimTypes.Email, email));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private sealed class TestFixture
    {
        public BillingDbContext Db { get; }
        public PurchaseRequestRepository PrRepo { get; }
        public PurchaseRequestService PrService { get; }
        public CustomerRepository CustomerRepo { get; }
        public ProductRepository ProductRepo { get; }
        public QuotationRepository QuoteRepo { get; }
        public QuotationService QuoteService { get; }
        public QuotationActionService QuoteActionService { get; }
        public InvoiceRepository InvoiceRepo { get; }
        public InvoiceService InvoiceService { get; }
        public PaymentGatewayService GatewayService { get; }
        public Mock<IPaymentService> PaymentServiceMock { get; } = new();

        public TestFixture(string dbName)
        {
            Db = CreateDb(dbName);
            PrRepo = new PurchaseRequestRepository(Db);
            CustomerRepo = new CustomerRepository(Db);
            ProductRepo = new ProductRepository(Db);
            QuoteRepo = new QuotationRepository(Db);
            InvoiceRepo = new InvoiceRepository(Db);
            var taxRepo = new TaxRepository(Db);
            var auditRepo = new AuditLogRepository(Db);
            var tenantRepo = new TenantRepository(Db);
            var commRepo = new InvoiceCommunicationRepository(Db);
            var templateRepo = new InvoiceTemplateRepository(Db);

            var numMock = new Mock<INumberGenerationService>();
            var seq = 100;
            numMock.Setup(n => n.GenerateNextNumberAsync(It.IsAny<GenerateNumberRequest>(), It.IsAny<int>()))
                .ReturnsAsync((GenerateNumberRequest req, int _) =>
                {
                    var next = Interlocked.Increment(ref seq);
                    var prefix = string.Equals(req.DocumentType, "Quotation", StringComparison.OrdinalIgnoreCase) ? "QT" : "INV";
                    return ApiResponse<GenerateNumberResponseDto>.Ok(new GenerateNumberResponseDto
                    {
                        GeneratedNumber = $"{prefix}-2026-{next}"
                    });
                });

            var calcMock = new Mock<IFinancialCalculationEngine>();
            calcMock.Setup(c => c.CalculateAsync(It.IsAny<FinancialCalculationRequest>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .ReturnsAsync((FinancialCalculationRequest req, int _, string? _, string? _) =>
                {
                    var lines = req.Items.Select(i =>
                    {
                        var gross = i.UnitPrice * i.Quantity;
                        var rate = i.TaxRatePercent ?? 0m;
                        var tax = Math.Round(gross * (rate / 100m), 2);
                        return new CalculatedFinancialLineDto
                        {
                            Name = i.Name,
                            UnitPrice = i.UnitPrice,
                            Quantity = i.Quantity,
                            GrossAmount = gross,
                            DiscountAmount = 0m,
                            NetAmount = gross,
                            TaxRate = rate,
                            TaxAmount = tax,
                            LineTotal = gross + tax
                        };
                    }).ToList();
                    var subtotal = lines.Sum(l => l.GrossAmount);
                    var taxes = lines.Sum(l => l.TaxAmount);
                    return ApiResponse<FinancialCalculationResultDto>.Ok(new FinancialCalculationResultDto
                    {
                        Items = lines,
                        GrossSubtotal = subtotal,
                        TotalLineDiscounts = 0m,
                        InvoiceDiscountAmount = 0m,
                        TotalTaxes = taxes,
                        ChargesTotal = 0m,
                        TaxOnChargesTotal = 0m,
                        GrandTotal = subtotal + taxes
                    });
                });

            var emailMock = new Mock<IEmailService>();
            emailMock.Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]?>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);

            var uowMock = new Mock<IUnitOfWork>();
            uowMock.Setup(u => u.BeginTransactionAsync()).Returns(Task.CompletedTask);
            uowMock.Setup(u => u.CommitTransactionAsync()).Returns(Task.CompletedTask);
            uowMock.Setup(u => u.RollbackTransactionAsync()).Returns(Task.CompletedTask);

            var tmplMock = new Mock<IInvoiceTemplateService>();
            tmplMock.Setup(t => t.GenerateInvoicePdfAsync(It.IsAny<Billing.Contracts.InvoiceTemplate.GenerateInvoicePdfRequest>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Billing.Contracts.InvoiceTemplate.GenerateInvoicePdfRequest r, int _, string _, CancellationToken _) =>
                    new Billing.Contracts.InvoiceTemplate.InvoicePdfResponse { InvoiceId = r.InvoiceId, FileName = $"INV-{r.InvoiceId}.pdf" });
            tmplMock.Setup(t => t.GetInvoicePdfAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, int _, CancellationToken _) => (new byte[] { 1, 2, 3 }, $"INV-{id}.pdf", "application/pdf"));

            PrService = new PurchaseRequestService(PrRepo, CustomerRepo, ProductRepo, taxRepo, auditRepo);
            QuoteService = new QuotationService(QuoteRepo, CustomerRepo, numMock.Object, auditRepo, null, PrRepo);
            QuoteActionService = new QuotationActionService(
                QuoteRepo, InvoiceRepo, uowMock.Object, calcMock.Object, numMock.Object, auditRepo, emailMock.Object,
                null, null, tenantRepo, null, null, null, null, PrRepo);
            InvoiceService = new InvoiceService(
                InvoiceRepo, numMock.Object, calcMock.Object, uowMock.Object, auditRepo, emailMock.Object, commRepo,
                tmplMock.Object, null, null, null, QuoteRepo, null, CustomerRepo);

            PaymentServiceMock
                .Setup(p => p.CreatePaymentAsync(It.IsAny<int>(), It.IsAny<CreatePaymentRequest>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>?>(), It.IsAny<IEnumerable<string>?>(), It.IsAny<int?>()))
                .ReturnsAsync((int _, CreatePaymentRequest r, string _, IEnumerable<string>? _, IEnumerable<string>? _, int? _) =>
                {
                    var inv = Db.Invoices.First(i => i.Id == r.InvoiceId);
                    inv.PaidAmount += r.Amount;
                    inv.BalanceAmount = Math.Max(0m, inv.TotalAmount - inv.PaidAmount);
                    inv.Status = inv.BalanceAmount == 0m ? "Paid" : "Partially Paid";
                    Db.SaveChanges();
                    return PaymentOperationResult<PaymentDetailDto>.Success(new PaymentDetailDto
                    {
                        Id = 500,
                        PaymentNumber = $"PAY-{r.ProviderTransactionId}",
                        Amount = r.Amount,
                        Currency = r.Currency,
                        Status = "Completed"
                    });
                });

            var cfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["JwtSettings:SecretKey"] = "TestGatewayEncryptionSecretKeyWithAtLeast32Bytes!!"
                })
                .Build();

            GatewayService = new PaymentGatewayService(
                InvoiceRepo, PaymentServiceMock.Object, templateRepo,
                NullLogger<PaymentGatewayService>.Instance, null, Db, cfg);
        }

        public (Tenant Tenant, Customer CustomerA, Customer CustomerB, User UserA, User UserB, Product VisibleProduct, Product HiddenProduct) SeedBasicData()
        {
            var tenant = new Tenant { Id = 1, Name = "Acme Billing", TenantCode = "ACME", Status = "Active", IsActive = true };
            var tenant2 = new Tenant { Id = 2, Name = "Other Org", TenantCode = "OTHER", Status = "Active", IsActive = true };
            Db.Tenants.AddRange(tenant, tenant2);

            var custA = new Customer { Id = 10, TenantId = 1, CustomerCode = "CUST-010", Name = "Alice Buyer", Email = "alice@buyer.com", Currency = "INR", Status = "Active" };
            var custB = new Customer { Id = 11, TenantId = 1, CustomerCode = "CUST-011", Name = "Bob Buyer", Email = "bob@buyer.com", Currency = "INR", Status = "Active" };
            var custT2 = new Customer { Id = 12, TenantId = 2, CustomerCode = "CUST-012", Name = "Other Tenant Buyer", Email = "other@t2.com", Currency = "INR", Status = "Active" };
            Db.Customers.AddRange(custA, custB, custT2);

            var userA = new User { Id = 101, TenantId = 1, Name = "Alice Buyer", Email = "alice@buyer.com", Username = "alice@buyer.com", RolesString = "Customer", Status = "Active" };
            var userB = new User { Id = 102, TenantId = 1, Name = "Bob Buyer", Email = "bob@buyer.com", Username = "bob@buyer.com", RolesString = "Customer", Status = "Active" };
            Db.Users.AddRange(userA, userB);

            var pVisible = new Product { Id = 201, TenantId = 1, ProductCode = "PRD-201", Name = "Enterprise Laptop", Type = "Product", Price = 5000m, Currency = "INR", TaxCategory = "GST 18%", Status = "Active", IsVisibleToCustomers = true };
            var pHidden = new Product { Id = 202, TenantId = 1, ProductCode = "PRD-202", Name = "Internal Hidden Item", Type = "Product", Price = 1000m, Currency = "INR", Status = "Active", IsVisibleToCustomers = false };
            var pInactive = new Product { Id = 203, TenantId = 1, ProductCode = "PRD-203", Name = "Retired Item", Type = "Product", Price = 900m, Currency = "INR", Status = "Inactive", IsVisibleToCustomers = true };
            Db.Products.AddRange(pVisible, pHidden, pInactive);
            Db.TaxRates.Add(new TaxRate { Id = 1, TenantId = 1, Name = "GST 18%", Code = "GST18", TaxType = "GST", Rate = 18m, Status = "Active" });

            Db.SaveChanges();
            return (tenant, custA, custB, userA, userB, pVisible, pHidden);
        }
    }

    [Fact]
    public async Task EndToEnd_PurchaseRequest_To_Quotation_Approval_Invoice_And_PartialPayments()
    {
        var fx = new TestFixture(Guid.NewGuid().ToString());
        var (_, custA, _, userA, _, prod, _) = fx.SeedBasicData();

        // 1. Customer creates purchase request (Qty = 2)
        var createPr = await fx.PrService.CreateCustomerRequestAsync(new CreatePurchaseRequest
        {
            ProductId = prod.Id,
            Quantity = 2,
            CustomerMessage = "Need delivery by Monday"
        }, tenantId: 1, customerId: custA.Id, userId: userA.Id);

        Assert.True(createPr.Success, createPr.Message);
        Assert.StartsWith("PR-", createPr.Data!.RequestNumber);
        Assert.Equal("Pending", createPr.Data.Status);
        Assert.Equal(5000m, createPr.Data.Items.Single().RequestedUnitPriceSnapshot);

        // 2. Tenant marks under review & retrieves quotation prefill
        var reviewRes = await fx.PrService.MarkUnderReviewAsync(createPr.Data.Id, tenantId: 1, "Admin");
        Assert.True(reviewRes.Success);
        Assert.Equal("Under Review", reviewRes.Data!.Status);

        var prefillRes = await fx.PrService.GetQuotationPrefillAsync(createPr.Data.Id, tenantId: 1);
        Assert.True(prefillRes.Success);
        Assert.Equal(custA.Id, prefillRes.Data!.CustomerId);
        Assert.Equal(2m, prefillRes.Data.Items.Single().Quantity);
        Assert.Equal(18m, prefillRes.Data.Items.Single().TaxRate);

        // 3. Tenant creates Quotation from Purchase Request -> marks Request Quoted & blocks duplicate quotation
        var quoteRes = await fx.QuoteService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = prefillRes.Data.CustomerId,
            ValidUntil = DateTime.UtcNow.AddDays(30),
            PurchaseRequestId = createPr.Data.Id,
            Items = prefillRes.Data.Items.Select(i => new CreateQuotationItemRequest
            {
                ProductId = i.ProductId,
                Description = i.Description,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                TaxType = i.TaxType,
                TaxRate = i.TaxRate
            }).ToList()
        }, tenantId: 1, "Admin");

        Assert.True(quoteRes.Success, quoteRes.Message);
        var updatedPr = await fx.PrService.GetTenantRequestByIdAsync(createPr.Data.Id, tenantId: 1);
        Assert.Equal("Quoted", updatedPr.Data!.Status);
        Assert.Equal(quoteRes.Data!.Id, updatedPr.Data.QuotationId);

        var dupPrefill = await fx.PrService.GetQuotationPrefillAsync(createPr.Data.Id, tenantId: 1);
        Assert.False(dupPrefill.Success);
        Assert.Equal("DUPLICATE_QUOTATION_PREVENTED", dupPrefill.ErrorCode);

        // 4. Send Quotation -> Customer Approves -> Convert to Invoice
        Assert.True((await fx.QuoteActionService.SendQuotationAsync(quoteRes.Data.Id, 1, "Admin")).Success);
        var custApprove = await fx.QuoteActionService.CustomerDecisionAsync(quoteRes.Data.Id, 1, custA.Id, "Approve", null, custA.Name);
        Assert.True(custApprove.Success, custApprove.Message);

        var convRes = await fx.QuoteActionService.ConvertToInvoiceAsync(quoteRes.Data.Id, 1, "Admin");
        Assert.True(convRes.Success, convRes.Message);
        var invoiceId = convRes.Data;

        var issueRes = await fx.InvoiceService.IssueInvoiceAsync(invoiceId, 1, "Admin");
        Assert.True(issueRes.Success, issueRes.Message);

        // 5. Send Invoice with Partial Payment + Minimum Payment ₹3,000
        var sendInv = await fx.InvoiceService.DeliverInvoiceAsync(invoiceId, 1, "Admin", allowPartialPayments: true, includePayOnlineButton: true, minimumPaymentAmount: 3000m, minimumPaymentPercentage: null);
        Assert.True(sendInv.Success, sendInv.Message);

        // Below minimum (1000 < 3000) is rejected
        var belowMinOrder = await fx.GatewayService.CreateOrderAsync(1, new CreatePaymentOrderRequest { InvoiceId = invoiceId, Amount = 1000m, SkipGatewayOrderCreation = true });
        Assert.False(belowMinOrder.Success);
        Assert.Equal("MINIMUM_PAYMENT_NOT_MET", belowMinOrder.ErrorCode);

        // Above balance is rejected
        var overOrder = await fx.GatewayService.CreateOrderAsync(1, new CreatePaymentOrderRequest { InvoiceId = invoiceId, Amount = 999999m, SkipGatewayOrderCreation = true });
        Assert.False(overOrder.Success);
        Assert.Equal("EXCEEDS_BALANCE", overOrder.ErrorCode);

        // Valid partial payment (5000 >= 3000) succeeds and updates status to Partially Paid
        var partialPay = await fx.GatewayService.VerifyAndProcessPaymentAsync(1, new VerifyGatewayPaymentRequest
        {
            InvoiceId = invoiceId,
            OrderId = "ord_part_1",
            PaymentId = "pay_part_1",
            Amount = 5000m,
            Currency = "INR",
            Gateway = "Card"
        }, custA.Name);
        Assert.True(partialPay.Success, partialPay.Message);

        var afterFirstPay = await fx.InvoiceRepo.GetByIdAsync(invoiceId, 1);
        Assert.Equal("Partially Paid", afterFirstPay!.Status);
        Assert.Equal(5000m, afterFirstPay.PaidAmount);

        // Final remaining balance payment settles invoice
        var finalPay = await fx.GatewayService.VerifyAndProcessPaymentAsync(1, new VerifyGatewayPaymentRequest
        {
            InvoiceId = invoiceId,
            OrderId = "ord_part_2",
            PaymentId = "pay_part_2",
            Amount = afterFirstPay.BalanceAmount,
            Currency = "INR",
            Gateway = "Card"
        }, custA.Name);
        Assert.True(finalPay.Success, finalPay.Message);
        var settled = await fx.InvoiceRepo.GetByIdAsync(invoiceId, 1);
        Assert.Equal("Paid", settled!.Status);
        Assert.Equal(0m, settled.BalanceAmount);
    }

    [Fact]
    public async Task CustomerDecision_DeclineRequiresReason_AndSyncsLinkedPurchaseRequest()
    {
        var fx = new TestFixture(Guid.NewGuid().ToString());
        var (_, custA, _, userA, _, prod, _) = fx.SeedBasicData();

        var pr = (await fx.PrService.CreateCustomerRequestAsync(new CreatePurchaseRequest { ProductId = prod.Id, Quantity = 1 }, 1, custA.Id, userA.Id)).Data!;
        var quote = (await fx.QuoteService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = custA.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            PurchaseRequestId = pr.Id,
            Items = new List<CreateQuotationItemRequest> { new() { ProductId = prod.Id, Description = prod.Name, Quantity = 1, UnitPrice = 5000m } }
        }, 1, "Admin")).Data!;
        await fx.QuoteActionService.SendQuotationAsync(quote.Id, 1, "Admin");

        // Empty decline reason rejected
        var missingReason = await fx.QuoteActionService.CustomerDecisionAsync(quote.Id, 1, custA.Id, "Decline", "   ", custA.Name);
        Assert.False(missingReason.Success);
        Assert.Equal("REASON_REQUIRED", missingReason.ErrorCode);

        // Valid decline updates quotation AND linked purchase request while keeping quotation link
        var declined = await fx.QuoteActionService.CustomerDecisionAsync(quote.Id, 1, custA.Id, "Decline", "Budget approved only next quarter", custA.Name);
        Assert.True(declined.Success);

        var qReload = await fx.QuoteRepo.GetByIdAsync(quote.Id, 1);
        Assert.Equal(QuotationStatus.Declined, qReload!.Status);
        Assert.Equal("Budget approved only next quarter", qReload.CustomerDecisionReason);

        var prReload = await fx.PrService.GetTenantRequestByIdAsync(pr.Id, 1);
        Assert.Equal("Rejected", prReload.Data!.Status);
        Assert.Equal(quote.Id, prReload.Data.QuotationId);
    }

    [Fact]
    public async Task SecurityAndValidation_PreventsCrossCustomerAccess_InactiveProducts_DisabledOnlinePay_AndFullPaymentBypass()
    {
        var fx = new TestFixture(Guid.NewGuid().ToString());
        var (_, custA, custB, userA, userB, prod, hidden) = fx.SeedBasicData();

        // Hidden / inactive product cannot be requested
        Assert.False((await fx.PrService.CreateCustomerRequestAsync(new CreatePurchaseRequest { ProductId = hidden.Id, Quantity = 1 }, 1, custA.Id, userA.Id)).Success);
        Assert.False((await fx.PrService.CreateCustomerRequestAsync(new CreatePurchaseRequest { ProductId = 203, Quantity = 1 }, 1, custA.Id, userA.Id)).Success);
        Assert.False((await fx.PrService.CreateCustomerRequestAsync(new CreatePurchaseRequest { ProductId = prod.Id, Quantity = 0 }, 1, custA.Id, userA.Id)).Success);

        var prA = (await fx.PrService.CreateCustomerRequestAsync(new CreatePurchaseRequest { ProductId = prod.Id, Quantity = 1 }, 1, custA.Id, userA.Id)).Data!;

        // Cross-customer isolation on Controller & Service
        var ctrl = new PurchaseRequestsController(fx.PrService, fx.CustomerRepo)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = BuildPrincipal(userB.Id, 1, "Customer", custB.Id, custB.Email) }
            }
        };
        var crossCustomerRead = await ctrl.GetCustomerPurchaseRequestById(prA.Id);
        Assert.IsType<NotFoundObjectResult>(crossCustomerRead);

        // Cross-tenant isolation: Tenant 2 cannot see or prefill Tenant 1 request
        var tenant2Prefill = await fx.PrService.GetQuotationPrefillAsync(prA.Id, tenantId: 2);
        Assert.False(tenant2Prefill.Success);

        // Cancel stops quoting
        Assert.True((await fx.PrService.CancelCustomerRequestAsync(prA.Id, 1, custA.Id, userA.Id)).Success);
        Assert.False((await fx.PrService.GetQuotationPrefillAsync(prA.Id, 1)).Success);

        // Online payment disabled enforcement & Full-Payment-Only enforcement
        var inv = new Invoice
        {
            Id = 900,
            TenantId = 1,
            CustomerId = custA.Id,
            Customer = custA,
            InvoiceNumber = "INV-LOCKED-900",
            Currency = "INR",
            TotalAmount = 4000m,
            BalanceAmount = 4000m,
            Status = "Issued",
            IncludePayOnlineButton = false,
            AllowPartialPayments = false
        };
        fx.Db.Invoices.Add(inv);
        await fx.Db.SaveChangesAsync();

        var disabledOrder = await fx.GatewayService.CreateOrderAsync(1, new CreatePaymentOrderRequest { InvoiceId = inv.Id, SkipGatewayOrderCreation = true });
        Assert.False(disabledOrder.Success);
        Assert.Equal("ONLINE_PAYMENT_DISABLED", disabledOrder.ErrorCode);

        // Enable online payment, keep Full Payment Only -> partial rejected
        inv.IncludePayOnlineButton = true;
        await fx.Db.SaveChangesAsync();
        var partialRejected = await fx.GatewayService.CreateOrderAsync(1, new CreatePaymentOrderRequest { InvoiceId = inv.Id, Amount = 1500m, SkipGatewayOrderCreation = true });
        Assert.False(partialRejected.Success);
        Assert.Equal("FULL_PAYMENT_REQUIRED", partialRejected.ErrorCode);

        var fullAllowed = await fx.GatewayService.CreateOrderAsync(1, new CreatePaymentOrderRequest { InvoiceId = inv.Id, Amount = 4000m, SkipGatewayOrderCreation = true });
        Assert.True(fullAllowed.Success);
    }
}
