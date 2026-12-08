using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.Currency;
using Billing.Contracts.Payment;
using Billing.Contracts.Quotation;
using Billing.Domain.Entities;
using Billing.Domain.Enums;
using Billing.Infrastructure.Services;
using Billing.Tests.Unit.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Billing.Tests.Unit;

public class MultiCurrencyTests
{
    private readonly FakeTenantRepository _tenantRepo;
    private readonly FakeExchangeRateRepository _rateRepo;
    private readonly FakeExchangeRateProvider _fxProvider;
    private readonly FakeAuditLogRepository _auditRepo;
    private readonly FakeCustomerRepository _customerRepo;
    private readonly FakeQuotationRepository _quotationRepo;
    private readonly FakeInvoiceRepository _invoiceRepo;
    private readonly FakePaymentRepository _paymentRepo;
    private readonly NumberGenerationService _numberGenService;
    private readonly CurrencyService _currencyService;
    private readonly CustomerService _customerService;
    private readonly QuotationService _quotationService;
    private readonly QuotationActionService _quotationActionService;

    public MultiCurrencyTests()
    {
        _tenantRepo = new FakeTenantRepository(new List<Tenant>
        {
            new() { Id = 1, Name = "Acme India", TenantCode = "acme-1", BaseCurrencyCode = "INR", Status = "Active" },
            new() { Id = 2, Name = "Beta Europe", TenantCode = "beta-2", BaseCurrencyCode = "EUR", Status = "Active" }
        });

        _rateRepo = new FakeExchangeRateRepository();
        _fxProvider = new FakeExchangeRateProvider();
        _auditRepo = new FakeAuditLogRepository();
        _customerRepo = new FakeCustomerRepository();
        _quotationRepo = new FakeQuotationRepository();
        _invoiceRepo = new FakeInvoiceRepository();
        _paymentRepo = new FakePaymentRepository();
        var numberingRepo = new FakeNumberingRepository();
        _numberGenService = new NumberGenerationService(numberingRepo);

        _currencyService = new CurrencyService(_tenantRepo, _rateRepo, _fxProvider, _auditRepo);
        _customerService = new CustomerService(_customerRepo, outboxService: null, _currencyService);
        _quotationService = new QuotationService(_quotationRepo, _customerRepo, _numberGenService, _auditRepo, _currencyService);

        var taxRepo = new FakeTaxRepository();
        var discountRepo = new FakeDiscountRuleRepository();
        var chargeRepo = new FakeChargeRepository();
        var finEngine = new FinancialCalculationEngine(
            new DiscountService(discountRepo, _auditRepo, NullLogger<DiscountService>.Instance),
            new TaxCalculationService(taxRepo),
            new ChargeCalculationService(chargeRepo),
            taxRepo);

        var snapshotAudit = new SnapshotAuditLogRepository();
        var uow = new FakeTransactionalUnitOfWork(_invoiceRepo, _paymentRepo, snapshotAudit);
        var emailMock = new Mock<IEmailService>();

        _quotationActionService = new QuotationActionService(
            _quotationRepo,
            _invoiceRepo,
            uow,
            finEngine,
            _numberGenService,
            _auditRepo,
            emailMock.Object,
            tenantRepository: _tenantRepo);
    }

    private async Task<Customer> SeedCustomerAsync(string? currency, int tenantId = 1, string email = "buyer@example.com")
    {
        var created = await _customerService.CreateCustomerAsync(new CreateCustomerRequest
        {
            Name = "Global Client",
            Email = email,
            Currency = currency
        }, tenantId);

        Assert.True(created.Success);
        return (await _customerRepo.GetByIdAsync(created.Data!.Id, tenantId))!;
    }

    // 1. Create customer with USD currency
    [Fact]
    public async Task Test01_CreateCustomer_WithUsdCurrency_PersistsUsdPreference()
    {
        var resp = await _customerService.CreateCustomerAsync(new CreateCustomerRequest
        {
            Name = "US Buyer",
            Email = "us@example.com",
            Currency = "usd"
        }, tenantId: 1);

        Assert.True(resp.Success);
        Assert.Equal("USD", resp.Data!.Currency);

        var curResp = await _customerService.GetCustomerCurrencyAsync(resp.Data.Id, 1);
        Assert.True(curResp.Success);
        Assert.Equal("USD", curResp.Data!.PreferredCurrencyCode);
        Assert.Equal("INR", curResp.Data.CompanyBaseCurrencyCode);
        Assert.Equal(0.0115m, curResp.Data.CurrentExchangeRate);
    }

    // 2. Create customer without currency (fallback to base currency)
    [Fact]
    public async Task Test02_CreateCustomer_WithoutCurrency_FallsBackToCompanyBaseCurrency()
    {
        var respInr = await _customerService.CreateCustomerAsync(new CreateCustomerRequest
        {
            Name = "Default India Client",
            Email = "india@example.com",
            Currency = null
        }, tenantId: 1);

        Assert.True(respInr.Success);
        Assert.Equal("INR", respInr.Data!.Currency);

        var respEur = await _customerService.CreateCustomerAsync(new CreateCustomerRequest
        {
            Name = "Default Europe Client",
            Email = "eu@example.com",
            Currency = ""
        }, tenantId: 2);

        Assert.True(respEur.Success);
        Assert.Equal("EUR", respEur.Data!.Currency);
    }

    // 3. Retrieve exchange rate from provider + cache hits
    [Fact]
    public async Task Test03_GetExchangeRate_CachesInDatabaseAndAvoidsDuplicateProviderCalls()
    {
        var first = await _currencyService.GetExchangeRateAsync(1, "INR", "USD");
        Assert.True(first.Success);
        Assert.False(first.Data!.IsCached);
        Assert.Equal(0.0115m, first.Data.Rate);
        Assert.Equal(1, _fxProvider.FetchCallCount);

        var second = await _currencyService.GetExchangeRateAsync(1, "INR", "USD");
        Assert.True(second.Success);
        Assert.True(second.Data!.IsCached);
        Assert.Equal(0.0115m, second.Data.Rate);
        Assert.Equal(1, _fxProvider.FetchCallCount);
    }

    // 4. Create quotation for INR customer
    [Fact]
    public async Task Test04_CreateQuotation_ForInrCustomer_KeepsOriginalInrAmountsUnchanged()
    {
        var cust = await SeedCustomerAsync("INR");

        var res = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(15),
            Items = new List<CreateQuotationItemRequest>
            {
                new() { Description = "Laptop", Quantity = 1m, UnitPrice = 10000m, TaxType = "GST", TaxRate = 18m }
            }
        }, tenantId: 1);

        Assert.True(res.Success);
        Assert.Equal("INR", res.Data!.CurrencyCode);
        Assert.Equal(1m, res.Data.ExchangeRate);
        Assert.Equal(10000m, res.Data.Subtotal);
        Assert.Equal(1800m, res.Data.TaxAmount);
        Assert.Equal(11800m, res.Data.TotalAmount);
        Assert.Equal(11800m, res.Data.OriginalTotalAmount);
    }

    // 5. Create quotation for USD customer (matches prompt example values!)
    [Fact]
    public async Task Test05_CreateQuotation_ForUsdCustomer_ConvertsProductsDiscountsTaxesAndTotalAccurately()
    {
        var cust = await SeedCustomerAsync("USD");

        var res = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(15),
            Items = new List<CreateQuotationItemRequest>
            {
                new() { Description = "Product A", Quantity = 1m, UnitPrice = 10000m, DiscountType = "Percentage", DiscountRate = 10m, TaxType = "GST", TaxRate = 18m },
                new() { Description = "Product B", Quantity = 1m, UnitPrice = 5000m, DiscountType = "Percentage", DiscountRate = 10m, TaxType = "GST", TaxRate = 18m }
            }
        }, tenantId: 1);

        Assert.True(res.Success);
        var q = res.Data!;
        Assert.Equal("INR", q.BaseCurrencyCode);
        Assert.Equal("USD", q.CurrencyCode);
        Assert.Equal(0.0115m, q.ExchangeRate);
        Assert.Equal(15000m, q.OriginalSubtotal);
        Assert.Equal(172.50m, q.ConvertedSubtotal);
        Assert.Equal(1500m, q.OriginalDiscountAmount);
        Assert.Equal(17.25m, q.ConvertedDiscountAmount);
        Assert.Equal(2430m, q.OriginalTaxAmount);
        Assert.Equal(27.95m, q.ConvertedTaxAmount);
        Assert.Equal(15930m, q.OriginalTotalAmount);
        Assert.Equal(183.20m, q.ConvertedTotalAmount);
        Assert.Equal(183.20m, q.TotalAmount);
    }

    // 6. Create quotation with fixed discount and percentage discount
    [Fact]
    public async Task Test06_CreateQuotation_WithFixedAndPercentageDiscounts_ConvertsFixedAndPreservesPercentage()
    {
        var cust = await SeedCustomerAsync("GBP"); // Rate: 0.0091

        var res = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(15),
            Items = new List<CreateQuotationItemRequest>
            {
                new() { Description = "Item Fixed Disc", Quantity = 1m, UnitPrice = 10000m, DiscountType = "Fixed", DiscountRate = 1000m, TaxType = "GST", TaxRate = 0m },
                new() { Description = "Item Pct Disc", Quantity = 1m, UnitPrice = 10000m, DiscountType = "Percentage", DiscountRate = 10m, TaxType = "GST", TaxRate = 0m }
            }
        }, tenantId: 1);

        Assert.True(res.Success);
        var q = res.Data!;
        Assert.Equal("GBP", q.CurrencyCode);
        Assert.Equal(2000m, q.OriginalDiscountAmount);
        Assert.Equal(18.20m, q.ConvertedDiscountAmount); // 2000 * 0.0091 = 18.20
        Assert.Equal(10m, q.Items[1].DiscountRate);
        Assert.Equal(18000m, q.OriginalTotalAmount);
        Assert.Equal(163.80m, q.TotalAmount);
    }

    // 7. Apply GST and additional charges without double-taxation or double-conversion
    [Fact]
    public async Task Test07_CreateQuotation_AppliesGstOnceAndConvertsAdditionalCharges()
    {
        var cust = await SeedCustomerAsync("AED"); // Rate: 0.0422

        var res = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(15),
            ChargesAmount = 500m, // ₹500 shipping in base currency -> 21.10 AED
            Items = new List<CreateQuotationItemRequest>
            {
                new() { Description = "Consulting", Quantity = 1m, UnitPrice = 10000m, TaxType = "IGST", TaxRate = 18m }
            }
        }, tenantId: 1);

        Assert.True(res.Success);
        var q = res.Data!;
        Assert.Equal("AED", q.CurrencyCode);
        Assert.Equal(10000m, q.OriginalSubtotal);
        Assert.Equal(422.00m, q.ConvertedSubtotal);
        Assert.Equal(1800m, q.OriginalTaxAmount);
        Assert.Equal(75.96m, q.ConvertedTaxAmount); // 1800 * 0.0422 = 75.96 (no double tax!)
        Assert.Equal(500m, q.OriginalChargesAmount);
        Assert.Equal(21.10m, q.ConvertedChargesAmount);
        Assert.Equal(12300m, q.OriginalTotalAmount);
        Assert.Equal(519.06m, q.TotalAmount);
    }

    // 8. Customer approves quotation
    [Fact]
    public async Task Test08_CustomerApprovesQuotation_PreservesSnapshotAndAllowsConversion()
    {
        var cust = await SeedCustomerAsync("USD");
        var draft = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            Items = new List<CreateQuotationItemRequest> { new() { Description = "License", Quantity = 1m, UnitPrice = 10000m, TaxRate = 18m } }
        }, 1);

        var entity = await _quotationRepo.GetByIdAsync(draft.Data!.Id, 1);
        entity!.Status = QuotationStatus.Sent;
        entity.PublicActionToken = "tok-approve-1";
        entity.Tenant = await _tenantRepo.GetByIdAsync(1);
        entity.Customer = cust;

        var decision = await _quotationActionService.ProcessCustomerDecisionAsync("tok-approve-1", "approve", 1);
        Assert.True(decision.Success);
        Assert.Equal("Approved", decision.Data!.Decision);
        Assert.Equal("USD", decision.Data.Currency);
        Assert.Equal(0.0115m, decision.Data.ExchangeRate);
        Assert.Equal(QuotationStatus.Approved, entity.Status);
    }

    // 9. Customer declines quotation and blocks invoice conversion
    [Fact]
    public async Task Test09_CustomerDeclinesQuotation_SetsDeclinedAndBlocksInvoiceConversion()
    {
        var cust = await SeedCustomerAsync("USD");
        var draft = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            Items = new List<CreateQuotationItemRequest> { new() { Description = "License", Quantity = 1m, UnitPrice = 10000m } }
        }, 1);

        var entity = await _quotationRepo.GetByIdAsync(draft.Data!.Id, 1);
        entity!.Status = QuotationStatus.Sent;
        entity.PublicActionToken = "tok-decline-1";
        entity.Tenant = await _tenantRepo.GetByIdAsync(1);
        entity.Customer = cust;

        var decision = await _quotationActionService.ProcessCustomerDecisionAsync("tok-decline-1", "decline", 1);
        Assert.True(decision.Success);
        Assert.Equal("Declined", decision.Data!.Decision);
        Assert.Equal(QuotationStatus.Declined, entity.Status);

        var convert = await _quotationActionService.ConvertToInvoiceAsync(entity.Id, 1, "admin");
        Assert.False(convert.Success);
        Assert.Contains("Declined", convert.Message, StringComparison.OrdinalIgnoreCase);
    }

    // 10. Convert approved quotation to invoice + QuestPDF uses converted currency
    [Fact]
    public async Task Test10_ConvertApprovedQuotationToInvoice_CarriesForwardSnapshotAndGeneratesForeignCurrencyPdf()
    {
        var cust = await SeedCustomerAsync("USD");
        var draft = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            ChargesAmount = 1000m,
            Items = new List<CreateQuotationItemRequest> { new() { Description = "SaaS Tier", Quantity = 2m, UnitPrice = 5000m, TaxRate = 18m } }
        }, 1);

        var entity = await _quotationRepo.GetByIdAsync(draft.Data!.Id, 1);
        entity!.Status = QuotationStatus.Approved;
        entity.Customer = cust;

        var convert = await _quotationActionService.ConvertToInvoiceAsync(entity.Id, 1, "admin");
        Assert.True(convert.Success);

        var invoice = await _invoiceRepo.GetByIdAsync(convert.Data, 1);
        Assert.NotNull(invoice);
        Assert.Equal("USD", invoice!.Currency);
        Assert.Equal("INR", invoice.BaseCurrencyCode);
        Assert.Equal(0.0115m, invoice.ExchangeRate);
        Assert.Equal(115.00m, invoice.Subtotal);
        Assert.Equal(20.70m, invoice.TaxAmount);
        Assert.Equal(11.50m, invoice.ChargesAmount);
        Assert.Equal(147.20m, invoice.TotalAmount);
        Assert.Equal(12800m, invoice.OriginalTotalAmount);

        var pdfEngine = new QuestPdfQuotationEngine();
        var pdfBytes = pdfEngine.GenerateQuotationPdf(entity, await _tenantRepo.GetByIdAsync(1));
        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 100);
    }

    // 11. Exchange rate changes after quotation generation -> preserved rate remains frozen!
    [Fact]
    public async Task Test11_ExternalRateChangesAfterQuotationSent_QuotationAndInvoiceKeepFrozenSnapshotRate()
    {
        var cust = await SeedCustomerAsync("USD");
        var draft = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            Items = new List<CreateQuotationItemRequest> { new() { Description = "Service", Quantity = 1m, UnitPrice = 10000m } }
        }, 1);

        var qEntity = await _quotationRepo.GetByIdAsync(draft.Data!.Id, 1);
        qEntity!.Status = QuotationStatus.Sent;
        qEntity.Customer = cust;
        Assert.Equal(115.00m, qEntity.TotalAmount);

        // External rate jumps from 0.0115 to 0.0200!
        _fxProvider.MockRates["USD"] = 0.0200m;
        await _currencyService.RefreshExchangeRatesAsync(1);

        // Send / Approve / Convert MUST keep frozen 0.0115 rate & 115.00 USD total!
        await _quotationActionService.ApproveQuotationAsync(qEntity.Id, 1, "admin");
        var conv = await _quotationActionService.ConvertToInvoiceAsync(qEntity.Id, 1, "admin");
        Assert.True(conv.Success);

        var inv = await _invoiceRepo.GetByIdAsync(conv.Data, 1);
        Assert.Equal(0.0115m, inv!.ExchangeRate);
        Assert.Equal(115.00m, inv.TotalAmount);
    }

    // 12. Exchange rate API failure / unavailable rate -> explicit failure, NEVER silent fallback!
    [Fact]
    public async Task Test12_ExternalFxApiFailure_ReturnsExplicitErrorAndNeverUsesInvalidFallbackRate()
    {
        _fxProvider.ShouldFail = true;
        var cust = await SeedCustomerAsync("USD");

        var rateResp = await _currencyService.GetExchangeRateAsync(1, "INR", "USD");
        Assert.False(rateResp.Success);
        Assert.Equal("EXCHANGE_RATE_UNAVAILABLE", rateResp.ErrorCode);

        var quoteResp = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            Items = new List<CreateQuotationItemRequest> { new() { Description = "Blocked Item", Quantity = 1m, UnitPrice = 10000m } }
        }, 1);

        Assert.False(quoteResp.Success);
        Assert.Equal("EXCHANGE_RATE_UNAVAILABLE", quoteResp.ErrorCode);
    }

    // 13. Payment gateway integration -> currency validation, minor units, UPI INR-only guard
    [Fact]
    public async Task Test13_PaymentGateway_ValidatesCurrencyGuardsUpiAndScalesMinorUnits()
    {
        await _invoiceRepo.AddAsync(new Invoice
        {
            Id = 501,
            TenantId = 1,
            InvoiceNumber = "INV-USD-1",
            Currency = "USD",
            BaseCurrencyCode = "INR",
            ExchangeRate = 0.0115m,
            TotalAmount = 183.20m,
            BalanceAmount = 183.20m,
            Status = "Issued",
            Customer = new Customer { Id = 1, Name = "US Client", Email = "us@test.com" }
        });

        var paymentSvcMock = new Mock<IPaymentService>();
        var tplRepoMock = new Mock<IInvoiceTemplateRepository>();
        var gateway = new PaymentGatewayService(_invoiceRepo, paymentSvcMock.Object, tplRepoMock.Object, NullLogger<PaymentGatewayService>.Instance);

        // Mismatched currency rejected
        var mismatch = await gateway.CreateOrderAsync(1, new CreatePaymentOrderRequest { InvoiceId = 501, Currency = "EUR", SkipGatewayOrderCreation = true });
        Assert.False(mismatch.Success);
        Assert.Equal("CURRENCY_MISMATCH", mismatch.ErrorCode);

        // Valid USD order keeps USD and disables UPI QR
        var okOrder = await gateway.CreateOrderAsync(1, new CreatePaymentOrderRequest { InvoiceId = 501, SkipGatewayOrderCreation = true });
        Assert.True(okOrder.Success);
        Assert.Equal("USD", okOrder.Data!.Currency);
        Assert.False(okOrder.Data.UpiSupported);
        Assert.Null(okOrder.Data.UpiUri);

        // UPI payment verification on USD invoice rejected cleanly
        var upiAttempt = await gateway.VerifyAndProcessPaymentAsync(1, new VerifyGatewayPaymentRequest
        {
            InvoiceId = 501,
            Gateway = "UPI_Direct",
            Amount = 183.20m,
            PaymentId = "utr_test"
        }, "customer");
        Assert.False(upiAttempt.Success);
        Assert.Equal("UNSUPPORTED_CURRENCY_FOR_METHOD", upiAttempt.ErrorCode);

        // Minor-unit precision check (JPY 0-dec, USD 2-dec, KWD 3-dec)
        Assert.Equal(18320L, CurrencyCatalog.ToMinorUnits(183.20m, "USD"));
        Assert.Equal(17400L, CurrencyCatalog.ToMinorUnits(17400m, "JPY"));
        Assert.Equal(3530L, CurrencyCatalog.ToMinorUnits(3.53m, "KWD"));
    }

    // 14. Tenant isolation check
    [Fact]
    public async Task Test14_TenantIsolation_PreventsCrossTenantExchangeRatesAndQuotations()
    {
        await _currencyService.GetExchangeRateAsync(1, "INR", "USD");
        var tenant2Rates = await _currencyService.GetExchangeRatesAsync(2, "INR");
        Assert.True(tenant2Rates.Success);
        Assert.Empty(tenant2Rates.Data!);

        var cust1 = await SeedCustomerAsync("USD", tenantId: 1, email: "t1@test.com");
        var quote1 = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = cust1.Id,
            ValidUntil = DateTime.UtcNow.AddDays(5),
            Items = new List<CreateQuotationItemRequest> { new() { Description = "Secret T1", Quantity = 1m, UnitPrice = 1000m } }
        }, tenantId: 1);
        Assert.True(quote1.Success);

        var crossTenantRead = await _quotationService.GetByIdAsync(quote1.Data!.Id, tenantId: 2);
        Assert.False(crossTenantRead.Success);
    }

    // 15. Currency decimal conventions (0, 2, 3 decimals) & reverse conversion
    [Fact]
    public async Task Test15_CurrencyPrecisionAndReverseConversion_RespectDecimalConventions()
    {
        var custJpy = await SeedCustomerAsync("JPY", email: "tokyo@example.com"); // Rate 1.74, 0 decimals!
        var jpyQuote = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = custJpy.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            Items = new List<CreateQuotationItemRequest> { new() { Description = "Tokyo Hardware", Quantity = 1m, UnitPrice = 1005m } }
        }, 1);

        Assert.True(jpyQuote.Success);
        // 1005 * 1.74 = 1748.7 -> 1749 JPY (whole number!)
        Assert.Equal(1749m, jpyQuote.Data!.TotalAmount);
        Assert.Equal(0m, jpyQuote.Data.TotalAmount % 1m);

        var custKwd = await SeedCustomerAsync("KWD", email: "kuwait@example.com"); // Rate 0.00353, 3 decimals!
        var kwdQuote = await _quotationService.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = custKwd.Id,
            ValidUntil = DateTime.UtcNow.AddDays(10),
            Items = new List<CreateQuotationItemRequest> { new() { Description = "Kuwait Service", Quantity = 1m, UnitPrice = 1000m } }
        }, 1);

        Assert.True(kwdQuote.Success);
        // 1000 * 0.00353 = 3.530 KWD
        Assert.Equal(3.530m, kwdQuote.Data!.TotalAmount);

        // Reverse conversion check
        Assert.Equal(10000m, _currencyService.ReverseConvertDecimal(115.00m, 0.0115m, "INR"));
    }
}
