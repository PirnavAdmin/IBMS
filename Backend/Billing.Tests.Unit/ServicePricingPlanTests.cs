using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.Quotation;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Billing.Tests.Unit.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Billing.Tests.Unit;

public class ServicePricingPlanTests
{
    private static ProductService BuildProductService(FakeProductRepository repo, List<TaxRate>? rates = null)
    {
        var taxRepo = new Mock<ITaxRepository>();
        taxRepo.Setup(r => r.GetRatesAsync(It.IsAny<int>(), null, "Active", null, null))
            .ReturnsAsync(rates ?? new List<TaxRate>
            {
                new() { Id = 18, TenantId = 1, Name = "GST 18%", Code = "GST18", TaxType = "GST", Rate = 18m, Status = "Active" }
            });
        taxRepo.Setup(r => r.GetSettingsAsync(It.IsAny<int>()))
            .ReturnsAsync(new TaxSetting { TenantId = 1, IsTaxEnabled = true });

        return new ProductService(repo, taxRepo.Object);
    }

    [Fact]
    public async Task CreateAndEditService_PersistsAllBillingPlanPrices_ReusesTaxAndCurrency_AndHandlesZeroOrClearedPlans()
    {
        var repo = new FakeProductRepository();
        var service = BuildProductService(repo);

        var createRes = await service.CreateProductAsync(new CreateProductRequest
        {
            Name = "Managed Cloud Suite",
            Type = "Service",
            Category = "Cloud",
            Currency = "INR",
            TaxCategory = "GST 18%",
            WeeklyPrice = 499.50m,
            MonthlyPrice = 1800.00m,
            QuarterlyPrice = 5000.00m,
            HalfYearlyPrice = 9500.00m,
            YearlyPrice = 18000.00m,
            HsnSacCode = "998315",
            Status = "Active"
        }, tenantId: 1);

        Assert.True(createRes.Success);
        Assert.NotNull(createRes.Data);
        Assert.Equal("Service", createRes.Data.Type);
        Assert.Equal(5, createRes.Data.PricingPlans.Count);
        Assert.Equal(499.50m, createRes.Data.WeeklyPrice);
        Assert.Equal(1800.00m, createRes.Data.MonthlyPrice);
        Assert.Equal(5000.00m, createRes.Data.QuarterlyPrice);
        Assert.Equal(9500.00m, createRes.Data.HalfYearlyPrice);
        Assert.Equal(18000.00m, createRes.Data.YearlyPrice);
        Assert.All(createRes.Data.PricingPlans, plan =>
        {
            Assert.Equal("INR", plan.CurrencyCode);
            Assert.Equal(18, plan.TaxRateId);
            Assert.Equal("GST 18%", plan.TaxCategory);
            Assert.Equal("Active", plan.Status);
        });

        // Edit: update Monthly, mark Quarterly as 0 (not offered), clear HalfYearly
        var updateRes = await service.UpdateProductAsync(createRes.Data.Id, new UpdateProductRequest
        {
            ProductCode = createRes.Data.ProductCode,
            Name = "Managed Cloud Suite",
            Type = "Service",
            Category = "Cloud",
            Currency = "INR",
            TaxCategory = "GST 18%",
            PricingPlans = new List<ServicePricingPlanRequest>
            {
                new() { BillingCycle = "Weekly", Price = 499.50m },
                new() { BillingCycle = "Monthly", Price = 2100.00m },
                new() { BillingCycle = "Quarterly", Price = 0m },
                new() { BillingCycle = "Yearly", Price = 19500.00m }
            }
        }, tenantId: 1);

        Assert.True(updateRes.Success);
        Assert.Equal(4, updateRes.Data!.PricingPlans.Count);
        Assert.Equal(2100.00m, updateRes.Data.MonthlyPrice);
        Assert.Equal(0m, updateRes.Data.QuarterlyPrice);
        Assert.Equal("Inactive", updateRes.Data.PricingPlans.Single(p => p.BillingCycle == "Quarterly").Status);
        Assert.Null(updateRes.Data.HalfYearlyPrice);
    }

    [Fact]
    public async Task CreateService_RejectsNegativePricesCustomCycleAndDuplicateBillingCycles()
    {
        var repo = new FakeProductRepository();
        var service = BuildProductService(repo);

        var negRes = await service.CreateProductAsync(new CreateProductRequest
        {
            Name = "Invalid Neg Service",
            Type = "Service",
            MonthlyPrice = -10m
        }, tenantId: 1);
        Assert.False(negRes.Success);

        var customRes = await service.CreateProductAsync(new CreateProductRequest
        {
            Name = "Invalid Custom Cycle",
            Type = "Service",
            PricingPlans = new List<ServicePricingPlanRequest>
            {
                new() { BillingCycle = "Custom", Price = 500m }
            }
        }, tenantId: 1);
        Assert.False(customRes.Success);

        var dupRes = await service.CreateProductAsync(new CreateProductRequest
        {
            Name = "Dup Cycle Service",
            Type = "Service",
            Currency = "INR",
            PricingPlans = new List<ServicePricingPlanRequest>
            {
                new() { BillingCycle = "Monthly", Price = 1000m, CurrencyCode = "INR" },
                new() { BillingCycle = "Monthly", Price = 1200m, CurrencyCode = "INR" }
            }
        }, tenantId: 1);
        Assert.False(dupRes.Success);
    }

    [Fact]
    public async Task QuotationAndInvoice_PreserveSavedServicePlanAndCustomDurationDetails_WithCurrencyConversion()
    {
        var quoteRepo = new FakeQuotationRepository();
        var customerRepo = new FakeCustomerRepository();
        customerRepo.Customers.Add(new Customer
        {
            Id = 5,
            TenantId = 1,
            Name = "Global Tech",
            CustomerCode = "CUST-5",
            Email = "billing@global.test",
            Currency = "USD",
            Status = "Active"
        });

        var tenantRepo = new FakeTenantRepository(new List<Tenant>
        {
            new() { Id = 1, Name = "Acme", TenantCode = "acme-1", BaseCurrencyCode = "INR", Status = "Active" }
        });

        var rateRepo = new FakeExchangeRateRepository();
        rateRepo.Rates.Add(new ExchangeRate
        {
            Id = 1,
            TenantId = 1,
            BaseCurrency = "INR",
            TargetCurrency = "USD",
            Rate = 0.012m,
            Provider = "TestFX",
            RetrievedAtUtc = DateTime.UtcNow,
            LastUpdatedAtUtc = DateTime.UtcNow
        });

        var auditRepo = new FakeAuditLogRepository();
        var numberGen = new NumberGenerationService(new FakeNumberingRepository());
        var currencyService = new CurrencyService(tenantRepo, rateRepo, new FakeExchangeRateProvider(), auditRepo);
        var quotationService = new QuotationService(
            quoteRepo,
            customerRepo,
            numberGen,
            auditRepo,
            currencyService);

        // Missing duration days for Custom must fail
        var invalidCustom = await quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = 5,
            ValidUntil = DateTime.UtcNow.AddDays(15),
            Items = new List<CreateQuotationItemRequest>
            {
                new()
                {
                    ProductId = 10,
                    Description = "Custom SLA",
                    Quantity = 1,
                    UnitPrice = 2000m,
                    BillingCycle = "Custom",
                    CustomDurationDays = 0
                }
            }
        }, tenantId: 1);
        Assert.False(invalidCustom.Success);

        // Create quotation with saved Monthly plan (2 cycles) and Custom plan (45 days)
        var createdQuote = await quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = 5,
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Items = new List<CreateQuotationItemRequest>
            {
                new()
                {
                    ProductId = 10,
                    Description = "Cloud Support",
                    Quantity = 2,
                    UnitPrice = 1000m,
                    TaxType = "GST",
                    TaxRate = 18m,
                    BillingCycle = "Monthly",
                    ServicePlanId = 3
                },
                new()
                {
                    ProductId = 11,
                    Description = "Migration Engagement",
                    Quantity = 1,
                    UnitPrice = 5000m,
                    TaxType = "GST",
                    TaxRate = 18m,
                    BillingCycle = "Custom",
                    CustomDurationDays = 45
                }
            }
        }, tenantId: 1);

        Assert.True(createdQuote.Success);
        Assert.Equal("USD", createdQuote.Data!.CurrencyCode);
        Assert.Equal(2, createdQuote.Data.Items.Count);
        Assert.Equal("Monthly", createdQuote.Data.Items[0].BillingCycle);
        Assert.Equal(3, createdQuote.Data.Items[0].ServicePlanId);
        Assert.Null(createdQuote.Data.Items[0].CustomDurationDays);
        Assert.Equal(12.00m, createdQuote.Data.Items[0].UnitPrice);
        Assert.Equal("Custom", createdQuote.Data.Items[1].BillingCycle);
        Assert.Equal(45, createdQuote.Data.Items[1].CustomDurationDays);
        Assert.Equal(60.00m, createdQuote.Data.Items[1].UnitPrice);

        // Approve & Convert to Invoice preserving service plan fields
        var storedQuote = quoteRepo.Quotations.Single(q => q.Id == createdQuote.Data.Id);
        storedQuote.Status = QuotationStatus.Approved;
        var invoiceRepo = new FakeInvoiceRepository();
        var paymentRepo = new FakePaymentRepository();
        var taxRepo = new FakeTaxRepository();
        var finEngine = new FinancialCalculationEngine(
            new DiscountService(new FakeDiscountRuleRepository(), auditRepo, NullLogger<DiscountService>.Instance),
            new TaxCalculationService(taxRepo),
            new ChargeCalculationService(new FakeChargeRepository()),
            taxRepo);
        var uow = new FakeTransactionalUnitOfWork(invoiceRepo, paymentRepo, new SnapshotAuditLogRepository());

        var actionService = new QuotationActionService(
            quoteRepo,
            invoiceRepo,
            uow,
            finEngine,
            numberGen,
            auditRepo,
            Mock.Of<IEmailService>(),
            tenantRepository: tenantRepo);

        var converted = await actionService.ConvertToInvoiceAsync(storedQuote.Id, tenantId: 1, userId: "admin");
        Assert.True(converted.Success);

        var invoice = await invoiceRepo.GetByIdAsync(converted.Data, tenantId: 1);
        Assert.NotNull(invoice);
        Assert.Equal(2, invoice.Items.Count);
        Assert.Equal("Monthly", invoice.Items.ElementAt(0).BillingCycle);
        Assert.Equal(3, invoice.Items.ElementAt(0).ServicePlanId);
        Assert.Equal("Custom", invoice.Items.ElementAt(1).BillingCycle);
        Assert.Equal(45, invoice.Items.ElementAt(1).CustomDurationDays);
    }
}
