using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.Numbering;
using Billing.Contracts.Quotation;
using Billing.Domain.Entities;
using Billing.Infrastructure.Data;
using Billing.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Billing.Tests.Integration;

public class CustomerTrackingIntegrationTests
{
    private static BillingDbContext CreateDb(string name)
    {
        var opts = new DbContextOptionsBuilder<BillingDbContext>()
            .UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new BillingDbContext(opts);
    }

    [Fact]
    public async Task CreateAndUpdateCustomer_InSameDbContext_DoesNotAttachDuplicateCustomerInstances()
    {
        await using var db = CreateDb(nameof(CreateAndUpdateCustomer_InSameDbContext_DoesNotAttachDuplicateCustomerInstances));
        db.Tenants.Add(new Tenant { Id = 1, Name = "Acme", TenantCode = "ACME", Status = "Active" });
        await db.SaveChangesAsync();

        var repo = new CustomerRepository(db);
        var service = new CustomerService(repo);

        var created = await service.CreateCustomerAsync(new CreateCustomerRequest
        {
            CustomerCode = "CUST-101",
            Name = "Alice Johnson",
            Email = "alice@example.com",
            Phone = "+919876543210",
            Currency = "INR",
            Address = "10 MG Road",
            City = "Bengaluru",
            Country = "India",
            Addresses = new List<CustomerAddressDto>
            {
                new() { AddressType = "Billing", AddressLine1 = "10 MG Road", City = "Bengaluru", Country = "India", IsDefault = true }
            }
        }, tenantId: 1);

        Assert.True(created.Success);
        Assert.NotNull(created.Data);

        var updated = await service.UpdateCustomerAsync(created.Data!.Id, new UpdateCustomerRequest
        {
            Name = "Alice Updated",
            Email = "alice.updated@example.com",
            Phone = "+919876500000",
            CustomerCode = "CUST-101R",
            Currency = "USD",
            Addresses = new List<CustomerAddressDto>
            {
                new() { AddressType = "Billing", AddressLine1 = "20 Brigade Road", City = "Bengaluru", Country = "India", IsDefault = true }
            }
        }, tenantId: 1);

        Assert.True(updated.Success);
        Assert.Equal("Alice Updated", updated.Data!.Name);
        Assert.Equal("USD", updated.Data.Currency);
        Assert.Single(updated.Data.Addresses);
        Assert.Equal("20 Brigade Road", updated.Data.Addresses[0].AddressLine1);
    }

    [Fact]
    public async Task UniquenessLookups_UseNoTracking_AndDetachedUpdateReusesTrackedCustomer()
    {
        await using var db = CreateDb(nameof(UniquenessLookups_UseNoTracking_AndDetachedUpdateReusesTrackedCustomer));
        var existing = new Customer
        {
            Id = 50,
            TenantId = 1,
            CustomerCode = "CUST-050",
            Name = "Original Customer",
            Email = "orig@example.com",
            Phone = "+919999988888",
            Currency = "INR",
            Addresses = new List<CustomerAddress>
            {
                new() { Id = 500, TenantId = 1, CustomerId = 50, AddressType = "Billing", AddressLine1 = "Old Street", City = "Pune", Country = "India" }
            }
        };
        db.Customers.Add(existing);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repo = new CustomerRepository(db);

        // Read-only lookups must not pollute ChangeTracker
        Assert.NotNull(await repo.GetByEmailAsync("orig@example.com", 1));
        Assert.NotNull(await repo.GetByPhoneAsync("+919999988888", 1));
        Assert.NotNull(await repo.GetByCodeAsync("CUST-050", 1));
        Assert.Empty(db.ChangeTracker.Entries<Customer>());

        // Load tracked instance, then call UpdateAsync with a detached instance sharing the same Id
        var tracked = await repo.GetByIdForUpdateAsync(50, 1);
        Assert.NotNull(tracked);

        var detachedClone = new Customer
        {
            Id = 50,
            TenantId = 1,
            CustomerCode = "CUST-050",
            Name = "Updated Via Clone",
            Email = "orig@example.com",
            Phone = "+919999988888",
            Currency = "EUR",
            Status = "Active",
            Addresses = new List<CustomerAddress>
            {
                new() { Id = 500, TenantId = 1, CustomerId = 50, AddressType = "Billing", AddressLine1 = "New Street", City = "Mumbai", Country = "India" }
            }
        };

        await repo.UpdateAsync(detachedClone);

        var saved = await repo.GetByIdAsync(50, 1);
        Assert.NotNull(saved);
        Assert.Equal("Updated Via Clone", saved!.Name);
        Assert.Equal("EUR", saved.Currency);
        Assert.Single(saved.Addresses);
        Assert.Equal("New Street", saved.Addresses.First().AddressLine1);
    }

    [Fact]
    public async Task QuotationCreateAndUpdate_WithAuditLogSave_DoesNotAttachDuplicateCustomer()
    {
        await using var db = CreateDb(nameof(QuotationCreateAndUpdate_WithAuditLogSave_DoesNotAttachDuplicateCustomer));
        db.Tenants.Add(new Tenant { Id = 1, Name = "Acme", TenantCode = "ACME", Status = "Active", BaseCurrencyCode = "INR" });
        db.Customers.Add(new Customer { Id = 77, TenantId = 1, CustomerCode = "CUST-077", Name = "Quotation Client", Email = "qc@example.com", Currency = "INR" });
        db.Products.Add(new Product { Id = 88, TenantId = 1, ProductCode = "PRD-088", Name = "Consulting", Price = 1000m, Currency = "INR", Status = "Active" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var quotationRepo = new QuotationRepository(db);
        var customerRepo = new CustomerRepository(db);
        var auditRepo = new AuditLogRepository(db);
        var numberGen = new Mock<INumberGenerationService>();
        numberGen.Setup(n => n.GenerateNextNumberAsync(It.IsAny<GenerateNumberRequest>(), 1))
            .ReturnsAsync(ApiResponse<GenerateNumberResponseDto>.Ok(new GenerateNumberResponseDto { GeneratedNumber = "QT-2026-0001" }));

        var service = new QuotationService(quotationRepo, customerRepo, numberGen.Object, auditRepo);

        var created = await service.CreateDraftAsync(new CreateQuotationRequest
        {
            CustomerId = 77,
            QuotationDate = DateTime.UtcNow.Date,
            ValidUntil = DateTime.UtcNow.Date.AddDays(15),
            Items = new List<CreateQuotationItemRequest>
            {
                new() { ProductId = 88, Description = "Consulting", Quantity = 1, UnitPrice = 1000m }
            }
        }, tenantId: 1, userId: "tester");

        Assert.True(created.Success);
        Assert.Equal("Quotation Client", created.Data!.CustomerName);

        db.ChangeTracker.Clear();

        var updated = await service.UpdateDraftAsync(created.Data.Id, new UpdateQuotationRequest
        {
            CustomerId = 77,
            QuotationDate = DateTime.UtcNow.Date,
            ValidUntil = DateTime.UtcNow.Date.AddDays(30),
            Notes = "Updated quotation",
            Items = new List<CreateQuotationItemRequest>
            {
                new() { ProductId = 88, Description = "Consulting", Quantity = 2, UnitPrice = 1000m }
            }
        }, tenantId: 1, userId: "tester");

        Assert.True(updated.Success);
        Assert.Equal("Quotation Client", updated.Data!.CustomerName);
    }
}
