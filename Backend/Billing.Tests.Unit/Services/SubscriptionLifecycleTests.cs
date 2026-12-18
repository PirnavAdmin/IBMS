using System.Reflection;
using System.Security.Claims;
using Billing.API.Controllers;
using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.Subscriptions;
using Billing.Domain.Entities;
using Billing.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Billing.Tests.Unit.Services;

public class SubscriptionLifecycleTests
{
    private const int TenantId = 1;

    private static (
        Mock<ISubscriptionRepository> SubRepo,
        Mock<ICustomerRepository> CustRepo,
        Mock<IProductRepository> ProdRepo,
        Mock<IInvoiceRepository> InvRepo,
        Mock<IInvoiceService> InvSvc,
        Mock<IOutboxService> Outbox,
        Mock<IEmailService> Email,
        Mock<IAuditLogRepository> AuditRepo,
        SubscriptionTriggerService TriggerSvc,
        SubscriptionService SubSvc,
        List<SoftwareSubscription> Subscriptions,
        List<SubscriptionTriggerEvent> Triggers,
        List<SubscriptionHistory> Histories) BuildHarness()
    {
        var subscriptions = new List<SoftwareSubscription>();
        var triggers = new List<SubscriptionTriggerEvent>();
        var histories = new List<SubscriptionHistory>();
        SubscriptionReminderSetting? reminderSetting = null;

        var subRepo = new Mock<ISubscriptionRepository>();
        var custRepo = new Mock<ICustomerRepository>();
        var prodRepo = new Mock<IProductRepository>();
        var invRepo = new Mock<IInvoiceRepository>();
        var invSvc = new Mock<IInvoiceService>();
        var outbox = new Mock<IOutboxService>();
        var email = new Mock<IEmailService>();
        var auditRepo = new Mock<IAuditLogRepository>();

        subRepo.Setup(r => r.GenerateNextSubscriptionCodeAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => $"SUB-2026-{subscriptions.Count + 1:D4}");

        subRepo.Setup(r => r.AddAsync(It.IsAny<SoftwareSubscription>(), It.IsAny<CancellationToken>()))
            .Callback<SoftwareSubscription, CancellationToken>((s, _) =>
            {
                if (s.Id == 0) s.Id = subscriptions.Count + 1;
                subscriptions.Add(s);
            })
            .ReturnsAsync((SoftwareSubscription s, CancellationToken _) => s);

        subRepo.Setup(r => r.UpdateAsync(It.IsAny<SoftwareSubscription>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        subRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), TenantId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, int tid, bool includeHistory, CancellationToken _) =>
            {
                var sub = subscriptions.FirstOrDefault(s => s.Id == id && s.TenantId == tid);
                if (sub != null && includeHistory)
                {
                    sub.History = histories.Where(h => h.SubscriptionId == id).ToList();
                    sub.TriggerEvents = triggers.Where(t => t.SubscriptionId == id).ToList();
                }
                return sub;
            });

        subRepo.Setup(r => r.GetByInvoiceIdAsync(It.IsAny<int>(), TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((int invId, int tid, CancellationToken _) =>
                subscriptions.FirstOrDefault(s => s.TenantId == tid && (s.LatestInvoiceId == invId || s.InvoiceId == invId)));

        subRepo.Setup(r => r.GetActiveOrReadyForLifecycleAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => subscriptions.Where(s => s.TenantId == TenantId && (s.SubscriptionStatus == "Active" || s.SubscriptionStatus == "ReadyForActivation")).ToList());

        subRepo.Setup(r => r.TryMarkExpiredIfActiveAsync(It.IsAny<int>(), TenantId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, int tid, DateTime expiredAt, CancellationToken _) =>
            {
                var sub = subscriptions.FirstOrDefault(s => s.Id == id && s.TenantId == tid &&
                    (s.SubscriptionStatus == "Active" || s.SubscriptionStatus == "ReadyForActivation") &&
                    s.ExpiryDateUtc <= expiredAt);
                if (sub == null) return false;
                sub.SubscriptionStatus = "Expired";
                sub.ExpiredAtUtc = expiredAt;
                return true;
            });

        subRepo.Setup(r => r.AddHistoryAsync(It.IsAny<SubscriptionHistory>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionHistory, CancellationToken>((h, _) =>
            {
                h.Id = histories.Count + 1;
                histories.Add(h);
            })
            .Returns(Task.CompletedTask);

        subRepo.Setup(r => r.GetReminderSettingAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => reminderSetting);

        subRepo.Setup(r => r.UpsertReminderSettingAsync(It.IsAny<SubscriptionReminderSetting>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionReminderSetting, CancellationToken>((s, _) =>
            {
                s.Id = 1;
                reminderSetting = s;
            })
            .ReturnsAsync((SubscriptionReminderSetting s, CancellationToken _) => s);

        subRepo.Setup(r => r.GetTriggerByIdempotencyKeyAsync(TenantId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int tid, string key, CancellationToken _) =>
                triggers.FirstOrDefault(t => t.TenantId == tid && t.IdempotencyKey == key));

        subRepo.Setup(r => r.GetTriggerByIdAsync(It.IsAny<long>(), TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((long id, int tid, CancellationToken _) =>
                triggers.FirstOrDefault(t => t.Id == id && t.TenantId == tid));

        subRepo.Setup(r => r.AddTriggerEventAsync(It.IsAny<SubscriptionTriggerEvent>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionTriggerEvent, CancellationToken>((t, _) =>
            {
                t.Id = triggers.Count + 1;
                triggers.Add(t);
            })
            .ReturnsAsync((SubscriptionTriggerEvent t, CancellationToken _) => t);

        subRepo.Setup(r => r.UpdateTriggerEventAsync(It.IsAny<SubscriptionTriggerEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        subRepo.Setup(r => r.GetFailedTriggersForRetryAsync(It.IsAny<DateTime>(), 5, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync((DateTime now, int maxRetry, int _, CancellationToken _) =>
                triggers.Where(t => (t.DeliveryStatus == "Failed" || t.EmailDeliveryStatus == "Failed") && t.RetryCount < maxRetry && (!t.NextRetryAtUtc.HasValue || t.NextRetryAtUtc <= now) && (!t.LockedUntilUtc.HasValue || t.LockedUntilUtc <= now)).ToList());

        subRepo.Setup(r => r.ClaimFailedTriggersForRetryAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<DateTime>(), 5, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string instanceId, TimeSpan lease, DateTime now, int maxRetry, int _, CancellationToken _) =>
            {
                var claimed = triggers.Where(t => (t.DeliveryStatus == "Failed" || t.EmailDeliveryStatus == "Failed") &&
                    t.RetryCount < maxRetry &&
                    (!t.NextRetryAtUtc.HasValue || t.NextRetryAtUtc <= now) &&
                    (!t.LockedUntilUtc.HasValue || t.LockedUntilUtc <= now)).ToList();
                foreach (var item in claimed)
                {
                    item.LockedByInstance = instanceId;
                    item.LockedUntilUtc = now.Add(lease);
                }
                return claimed;
            });

        outbox.Setup(o => o.PublishEventAsync(TenantId, It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string?>()))
            .ReturnsAsync((int tid, string et, object payload, string? eid) => new OutboxMessage
            {
                Id = 100 + triggers.Count,
                TenantId = tid,
                EventType = et,
                EventId = eid ?? Guid.NewGuid().ToString("N")
            });

        var triggerSvc = new SubscriptionTriggerService(
            subRepo.Object,
            Mock.Of<ILogger<SubscriptionTriggerService>>(),
            outbox.Object,
            email.Object,
            auditRepo.Object);

        var subSvc = new SubscriptionService(
            subRepo.Object,
            custRepo.Object,
            prodRepo.Object,
            invRepo.Object,
            invSvc.Object,
            triggerSvc,
            auditRepo.Object,
            Mock.Of<ILogger<SubscriptionService>>());

        return (subRepo, custRepo, prodRepo, invRepo, invSvc, outbox, email, auditRepo, triggerSvc, subSvc, subscriptions, triggers, histories);
    }

    [Fact]
    public async Task CreateSubscription_CreatesPendingPaymentSubscription_ForGenericSoftwareProduct()
    {
        var h = BuildHarness();
        h.CustRepo.Setup(c => c.GetByIdAsync(10, TenantId)).ReturnsAsync(new Customer { Id = 10, TenantId = TenantId, Name = "Acme Corp", Email = "billing@acme.test" });
        h.ProdRepo.Setup(p => p.GetByIdAsync(20, TenantId)).ReturnsAsync(new Product { Id = 20, TenantId = TenantId, Name = "EMS Pro", ProductCode = "SW-EMS", Price = 5000m, Currency = "INR" });
        h.InvSvc.Setup(i => i.CreateDraftAsync(It.IsAny<Invoice>(), TenantId, It.IsAny<string?>()))
            .ReturnsAsync(ApiResponse<Invoice>.Ok(new Invoice { Id = 301, TenantId = TenantId, InvoiceNumber = "INV-301", TotalAmount = 5000m, BalanceAmount = 5000m, Status = "Draft" }));
        h.InvSvc.Setup(i => i.IssueInvoiceAsync(301, TenantId, It.IsAny<string?>()))
            .ReturnsAsync(ApiResponse<Invoice>.Ok(new Invoice { Id = 301, TenantId = TenantId, InvoiceNumber = "INV-301", TotalAmount = 5000m, BalanceAmount = 5000m, Status = "Issued" }));

        var res = await h.SubSvc.CreateSubscriptionAsync(TenantId, new CreateSubscriptionRequest
        {
            CustomerId = 10,
            ProductId = 20,
            BillingCycle = "Monthly",
            CreateInvoice = true
        }, "Admin", Array.Empty<string>(), Array.Empty<string>());

        Assert.True(res.Success);
        Assert.NotNull(res.Data);
        Assert.Equal("PendingPayment", res.Data!.SubscriptionStatus);
        Assert.Equal("Pending", res.Data.PaymentStatus);
        Assert.Equal(301, res.Data.InvoiceId);
        Assert.Single(h.Histories);
    }

    [Fact]
    public async Task PaymentFailed_OrPending_DoesNotActivateSubscription()
    {
        var h = BuildHarness();
        h.Subscriptions.Add(new SoftwareSubscription
        {
            Id = 1,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0001",
            CustomerId = 10,
            ProductId = 20,
            InvoiceId = 301,
            LatestInvoiceId = 301,
            SubscriptionStatus = "PendingPayment",
            PaymentStatus = "Pending"
        });

        await h.SubSvc.HandleInvoicePaymentOutcomeAsync(TenantId, 301, 901, isPaidInFull: false, isPaymentFailed: true, "Gateway");

        Assert.Equal("PendingPayment", h.Subscriptions[0].SubscriptionStatus);
        Assert.Equal("Failed", h.Subscriptions[0].PaymentStatus);
        Assert.Empty(h.Triggers);
    }

    [Fact]
    public async Task PaymentSuccess_MovesToReadyForActivation_AndEmitsEventsIdempotently()
    {
        var h = BuildHarness();
        h.Subscriptions.Add(new SoftwareSubscription
        {
            Id = 1,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0001",
            CustomerId = 10,
            ProductId = 20,
            InvoiceId = 301,
            LatestInvoiceId = 301,
            SubscriptionStatus = "PendingPayment",
            PaymentStatus = "Pending",
            Product = new Product { Id = 20, Name = "EMS Pro" },
            Customer = new Customer { Id = 10, Name = "Acme Corp", Email = "billing@acme.test" }
        });

        await h.SubSvc.HandleInvoicePaymentOutcomeAsync(TenantId, 301, 901, isPaidInFull: true, isPaymentFailed: false, "Gateway");
        // Simulate duplicate callback
        await h.SubSvc.HandleInvoicePaymentOutcomeAsync(TenantId, 301, 901, isPaidInFull: true, isPaymentFailed: false, "Gateway");

        Assert.Equal("ReadyForActivation", h.Subscriptions[0].SubscriptionStatus);
        Assert.Equal("Paid", h.Subscriptions[0].PaymentStatus);
        Assert.Equal(2, h.Triggers.Count); // PaymentReceived + ReadyForActivation once
        Assert.Contains(h.Triggers, t => t.EventType == "PaymentReceived");
        Assert.Contains(h.Triggers, t => t.EventType == "ReadyForActivation");
    }

    [Fact]
    public async Task ConfigurableReminders_SupportsCustomDays_AndPreventsDuplicates()
    {
        var h = BuildHarness();
        var saveRes = await h.SubSvc.UpdateReminderSettingsAsync(TenantId, new UpdateSubscriptionReminderSettingRequest
        {
            RemindersEnabled = true,
            ReminderDays = new List<int> { 7, 5, 3, 1 },
            EmailDeliveryEnabled = true,
            WebhookDeliveryEnabled = true,
            ContactEmail = "support@ibms.test"
        }, "Admin");

        Assert.True(saveRes.Success);
        Assert.Equal(new List<int> { 7, 5, 3, 1 }, saveRes.Data!.ReminderDays);

        var today = DateTime.UtcNow.Date;
        h.Subscriptions.Add(new SoftwareSubscription
        {
            Id = 5,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0005",
            CustomerId = 10,
            ProductId = 20,
            SubscriptionStatus = "Active",
            PaymentStatus = "Paid",
            StartDateUtc = today.AddDays(-23),
            ExpiryDateUtc = today.AddDays(7),
            Product = new Product { Id = 20, Name = "HRMS Suite" },
            Customer = new Customer { Id = 10, Name = "Acme Corp", Email = "billing@acme.test" }
        });

        var tenantRepo = new Mock<ITenantRepository>();
        var job = new SubscriptionLifecycleJobService(h.SubRepo.Object, tenantRepo.Object, h.TriggerSvc, Mock.Of<ILogger<SubscriptionLifecycleJobService>>());

        var run1 = await job.ProcessSubscriptionLifecycleAsync(TenantId);
        var run2 = await job.ProcessSubscriptionLifecycleAsync(TenantId); // Duplicate scheduler execution

        Assert.True(run1.Success);
        Assert.Equal(1, run1.ProcessedCount);
        Assert.Equal(0, run2.ProcessedCount);
        Assert.Single(h.Triggers);
        Assert.Equal("SubscriptionExpiryReminder", h.Triggers[0].EventType);
        Assert.Equal(7, h.Triggers[0].ReminderDaysBeforeExpiry);
        h.Email.Verify(e => e.SendEmailForTenantAsync(TenantId, "billing@acme.test", It.IsAny<string>(), It.IsAny<string>(), null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EmailFailure_RetriesOnSubsequentRun_AndSucceeds()
    {
        var h = BuildHarness();
        int attempts = 0;
        h.Email.Setup(e => e.SendEmailForTenantAsync(TenantId, "billing@acme.test", It.IsAny<string>(), It.IsAny<string>(), null, null, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                attempts++;
                if (attempts == 1) throw new InvalidOperationException("Temporary SMTP error");
            })
            .Returns(Task.CompletedTask);

        var today = DateTime.UtcNow.Date;
        h.Subscriptions.Add(new SoftwareSubscription
        {
            Id = 6,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0006",
            CustomerId = 10,
            ProductId = 20,
            SubscriptionStatus = "Active",
            PaymentStatus = "Paid",
            ExpiryDateUtc = today.AddDays(3),
            Product = new Product { Id = 20, Name = "EMS Pro" },
            Customer = new Customer { Id = 10, Name = "Acme Corp", Email = "billing@acme.test" }
        });

        var job = new SubscriptionLifecycleJobService(h.SubRepo.Object, Mock.Of<ITenantRepository>(), h.TriggerSvc, Mock.Of<ILogger<SubscriptionLifecycleJobService>>());
        await job.ProcessSubscriptionLifecycleAsync(TenantId);

        Assert.Single(h.Triggers);
        Assert.Equal("Failed", h.Triggers[0].EmailDeliveryStatus);
        Assert.Equal(1, h.Triggers[0].RetryCount);

        h.Triggers[0].NextRetryAtUtc = DateTime.UtcNow.AddMinutes(-1);
        await job.ProcessSubscriptionLifecycleAsync(TenantId);

        Assert.Equal("Sent", h.Triggers[0].EmailDeliveryStatus);
        Assert.Equal("Delivered", h.Triggers[0].DeliveryStatus);
    }

    [Fact]
    public async Task SubscriptionExpiry_AndRenewal_WithDuplicateCallbackProtection()
    {
        var h = BuildHarness();
        var pastExpiry = DateTime.UtcNow.AddMinutes(-10);
        h.Subscriptions.Add(new SoftwareSubscription
        {
            Id = 7,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0007",
            CustomerId = 10,
            ProductId = 20,
            InvoiceId = 301,
            LatestInvoiceId = 301,
            BillingCycle = "Monthly",
            SubscriptionStatus = "Active",
            PaymentStatus = "Paid",
            ExpiryDateUtc = pastExpiry,
            Product = new Product { Id = 20, Name = "EMS Pro" },
            Customer = new Customer { Id = 10, Name = "Acme Corp", Email = "billing@acme.test" }
        });

        var job = new SubscriptionLifecycleJobService(h.SubRepo.Object, Mock.Of<ITenantRepository>(), h.TriggerSvc, Mock.Of<ILogger<SubscriptionLifecycleJobService>>());
        await job.ProcessSubscriptionLifecycleAsync(TenantId);

        Assert.Equal("Expired", h.Subscriptions[0].SubscriptionStatus);
        Assert.Contains(h.Triggers, t => t.EventType == "SubscriptionExpired");

        // Renewal invoice 401 paid + duplicate callback
        h.Subscriptions[0].LatestInvoiceId = 401;
        h.Subscriptions[0].AutoActivateOnPayment = true;
        await h.SubSvc.HandleInvoicePaymentOutcomeAsync(TenantId, 401, 950, isPaidInFull: true, isPaymentFailed: false, "Gateway");
        var expectedExpiryAfterFirst = h.Subscriptions[0].ExpiryDateUtc;
        await h.SubSvc.HandleInvoicePaymentOutcomeAsync(TenantId, 401, 950, isPaidInFull: true, isPaymentFailed: false, "Gateway");

        Assert.Equal("Active", h.Subscriptions[0].SubscriptionStatus);
        Assert.Equal(expectedExpiryAfterFirst, h.Subscriptions[0].ExpiryDateUtc);
        Assert.True(expectedExpiryAfterFirst > DateTime.UtcNow.AddDays(25));
        Assert.Single(h.Triggers.Where(t => t.EventType == "SubscriptionRenewed"));
    }

    [Fact]
    public async Task SubscriptionsController_ForbidsMissingTenantClaim()
    {
        var controller = new SubscriptionsController(Mock.Of<ISubscriptionService>(), Mock.Of<ISubscriptionLifecycleJobService>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
            }
        };

        var result = await controller.GetSubscriptions(new SubscriptionQueryParameters(), CancellationToken.None);
        Assert.IsType<ForbidResult>(result);
    }

    [Theory]
    [InlineData(nameof(SubscriptionsController.CreateSubscription))]
    [InlineData(nameof(SubscriptionsController.RenewSubscription))]
    [InlineData(nameof(SubscriptionsController.ActivateSubscription))]
    [InlineData(nameof(SubscriptionsController.SuspendSubscription))]
    [InlineData(nameof(SubscriptionsController.CancelSubscription))]
    public void SubscriptionsController_RestrictsMutatingOperations_ToAuthorizedManagementRoles(string methodName)
    {
        var method = typeof(SubscriptionsController).GetMethod(methodName);
        Assert.NotNull(method);
        var authorize = method!.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);
        var roles = (authorize!.Roles ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);

        Assert.DoesNotContain("User", roles);
        Assert.Contains("TenantAdmin", roles);
        Assert.Contains("SuperAdmin", roles);
        Assert.Contains("Admin", roles);
        Assert.Contains("BillingManager", roles);
    }

    [Fact]
    public async Task ClaimFailedTriggers_PreventsSimultaneousRetry_AndRecoversAfterLeaseExpiration()
    {
        var h = BuildHarness();
        int emailsSent = 0;
        h.Email.Setup(e => e.SendEmailForTenantAsync(TenantId, "billing@acme.test", It.IsAny<string>(), It.IsAny<string>(), null, null, It.IsAny<CancellationToken>()))
            .Callback(() => emailsSent++)
            .Returns(Task.CompletedTask);

        var sub = new SoftwareSubscription
        {
            Id = 12,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0012",
            CustomerId = 10,
            ProductId = 20,
            SubscriptionStatus = "Active",
            PaymentStatus = "Paid",
            ExpiryDateUtc = DateTime.UtcNow.AddDays(3),
            Product = new Product { Id = 20, Name = "EMS Pro" },
            Customer = new Customer { Id = 10, Name = "Acme Corp", Email = "billing@acme.test" }
        };
        h.Subscriptions.Add(sub);

        var activeLeaseTrigger = new SubscriptionTriggerEvent
        {
            Id = 201,
            TenantId = TenantId,
            SubscriptionId = 12,
            Subscription = sub,
            CustomerId = 10,
            ProductId = 20,
            SoftwareProductName = "EMS Pro",
            EventType = "SubscriptionExpiryReminder",
            IdempotencyKey = "sub:12:exp:20261220:rem:3",
            DeliveryStatus = "Failed",
            EmailDeliveryStatus = "Failed",
            RetryCount = 1,
            NextRetryAtUtc = DateTime.UtcNow.AddMinutes(-5),
            LockedByInstance = "worker-a",
            LockedUntilUtc = DateTime.UtcNow.AddMinutes(2) // Active lease held by another worker
        };
        h.Triggers.Add(activeLeaseTrigger);

        // Worker B tries to process retries while Worker A holds lease -> 0 claimed
        var firstAttempt = await h.TriggerSvc.ProcessFailedRetriesAsync();
        Assert.Equal(0, firstAttempt);
        Assert.Equal(0, emailsSent);

        // Manual retry also respects active lease
        await h.TriggerSvc.RetryTriggerEventAsync(201, TenantId);
        Assert.Equal(0, emailsSent);

        // Simulate lease expiration -> Worker B recovers and completes retry
        activeLeaseTrigger.LockedUntilUtc = DateTime.UtcNow.AddSeconds(-1);
        var recovered = await h.TriggerSvc.ProcessFailedRetriesAsync();
        Assert.Equal(1, recovered);
        Assert.Equal(1, emailsSent);
        Assert.Equal("Delivered", activeLeaseTrigger.DeliveryStatus);
        Assert.Equal("Sent", activeLeaseTrigger.EmailDeliveryStatus);
        Assert.Null(activeLeaseTrigger.LockedByInstance);
        Assert.Null(activeLeaseTrigger.LockedUntilUtc);
    }

    [Fact]
    public async Task ConcurrentExpiryProcessing_DoesNotCreateDuplicateHistoryRecords()
    {
        var h = BuildHarness();
        h.Subscriptions.Add(new SoftwareSubscription
        {
            Id = 15,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0015",
            CustomerId = 10,
            ProductId = 20,
            SubscriptionStatus = "Active",
            PaymentStatus = "Paid",
            ExpiryDateUtc = DateTime.UtcNow.AddMinutes(-5),
            Product = new Product { Id = 20, Name = "EMS Pro" },
            Customer = new Customer { Id = 10, Name = "Acme Corp", Email = "billing@acme.test" }
        });

        var job = new SubscriptionLifecycleJobService(h.SubRepo.Object, Mock.Of<ITenantRepository>(), h.TriggerSvc, Mock.Of<ILogger<SubscriptionLifecycleJobService>>());

        // Simulate two workers running simultaneously
        await Task.WhenAll(
            job.ProcessSubscriptionLifecycleAsync(TenantId),
            job.ProcessSubscriptionLifecycleAsync(TenantId));

        Assert.Single(h.Histories, x => x.SubscriptionId == 15 && x.Action == "Expired");
        Assert.Single(h.Triggers, t => t.SubscriptionId == 15 && t.EventType == "SubscriptionExpired");
    }

    [Fact]
    public async Task EmitEvent_HandlesDuplicateIdempotencyKeyException_Gracefully()
    {
        var h = BuildHarness();
        var sub = new SoftwareSubscription
        {
            Id = 18,
            TenantId = TenantId,
            SubscriptionCode = "SUB-2026-0018",
            CustomerId = 10,
            ProductId = 20,
            SubscriptionStatus = "Expired",
            PaymentStatus = "Paid",
            ExpiryDateUtc = DateTime.UtcNow.AddMinutes(-5),
            Product = new Product { Id = 20, Name = "EMS Pro" },
            Customer = new Customer { Id = 10, Name = "Acme Corp", Email = "billing@acme.test" }
        };

        var winner = new SubscriptionTriggerEvent
        {
            Id = 999,
            TenantId = TenantId,
            SubscriptionId = 18,
            EventType = "SubscriptionExpired",
            IdempotencyKey = "sub:18:race",
            DeliveryStatus = "Delivered"
        };

        var keyLookups = 0;
        h.SubRepo.Setup(r => r.GetTriggerByIdempotencyKeyAsync(TenantId, "sub:18:race", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ++keyLookups == 1 ? null : winner);

        h.SubRepo.Setup(r => r.AddTriggerEventAsync(It.IsAny<SubscriptionTriggerEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Duplicate entry 'sub:18:race' for key 'IX_subscription_trigger_events_TenantId_IdempotencyKey'"));

        var result = await h.TriggerSvc.EmitEventAsync(sub, "SubscriptionExpired", "sub:18:race");
        Assert.Equal(999, result.Id);
    }

    [Fact]
    public void BackgroundJobCoordinator_ConfiguresSubscriptionLifecycleJob_With15MinuteInterval()
    {
        var coordinator = new BackgroundJobCoordinator(
            Mock.Of<IOverdueInvoiceJobService>(),
            Mock.Of<IReminderJobService>(),
            Mock.Of<IPdfGenerationJobService>(),
            Mock.Of<IEmailNotificationJobService>(),
            Mock.Of<IWebhookDeliveryJobService>(),
            Mock.Of<IExportJobService>(),
            Mock.Of<IOperationalCleanupJobService>(),
            Mock.Of<ILogger<BackgroundJobCoordinator>>(),
            Mock.Of<ISubscriptionLifecycleJobService>());

        var statuses = coordinator.GetAllJobStatuses(TenantId);
        var subStatus = statuses.FirstOrDefault(s => s.JobName == "SubscriptionLifecycleJob");

        Assert.NotNull(subStatus);
        Assert.NotNull(subStatus!.NextScheduledRunUtc);
        var delta = subStatus.NextScheduledRunUtc!.Value - DateTime.UtcNow;
        Assert.InRange(delta.TotalMinutes, 14.0, 15.5);
    }

    [Fact]
    public async Task BackgroundWorkerHostedService_RespectsRunInApiHostFalse()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["BackgroundJobs:RunInApiHost"] = "false"
            })
            .Build();

        var sp = new Mock<IServiceProvider>();
        var hosted = new BackgroundWorkerHostedService(sp.Object, Mock.Of<ILogger<BackgroundWorkerHostedService>>(), config);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await hosted.StartAsync(cts.Token);
        await hosted.StopAsync(CancellationToken.None);

        sp.Verify(p => p.GetService(typeof(IBackgroundJobCoordinator)), Times.Never);
    }

    [Fact]
    public async Task CrossTenantIsolation_Tenant1CannotReadOrMutateTenant2Subscription_ViaControllerOrService()
    {
        var h = BuildHarness();
        const int tenant2 = 2;

        // Seed Tenant 2 subscription, history, reminder setting, and trigger event
        var t2Sub = new SoftwareSubscription
        {
            Id = 500,
            TenantId = tenant2,
            SubscriptionCode = "SUB-2026-0500",
            CustomerId = 90,
            ProductId = 91,
            InvoiceId = 901,
            LatestInvoiceId = 901,
            SubscriptionStatus = "ReadyForActivation",
            PaymentStatus = "Paid",
            ExpiryDateUtc = DateTime.UtcNow.AddDays(30),
            Product = new Product { Id = 91, TenantId = tenant2, Name = "Tenant 2 Secret App" },
            Customer = new Customer { Id = 90, TenantId = tenant2, Name = "Tenant 2 Customer" }
        };
        h.Subscriptions.Add(t2Sub);
        h.Histories.Add(new SubscriptionHistory
        {
            Id = 700,
            TenantId = tenant2,
            SubscriptionId = 500,
            Action = "Created",
            NewStatus = "ReadyForActivation"
        });
        h.Triggers.Add(new SubscriptionTriggerEvent
        {
            Id = 800,
            TenantId = tenant2,
            SubscriptionId = 500,
            CustomerId = 90,
            ProductId = 91,
            SoftwareProductName = "Tenant 2 Secret App",
            EventType = "ReadyForActivation",
            IdempotencyKey = "t2:500:ready",
            DeliveryStatus = "Failed"
        });

        h.SubRepo.Setup(r => r.QueryAsync(TenantId, It.IsAny<SubscriptionQueryParameters>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<SoftwareSubscription>(
                h.Subscriptions.Where(s => s.TenantId == TenantId).ToList(), 0, 1, 10));
        h.SubRepo.Setup(r => r.QueryTriggerEventsAsync(TenantId, It.IsAny<SubscriptionTriggerQueryParameters>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<SubscriptionTriggerEvent>(
                h.Triggers.Where(t => t.TenantId == TenantId).ToList(), 0, 1, 20));
        h.SubRepo.Setup(r => r.GetSummaryAsync(TenantId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionSummaryDto());

        var tenant1Identity = new ClaimsIdentity(new[]
        {
            new Claim("TenantId", TenantId.ToString()),
            new Claim(ClaimTypes.Role, "TenantAdmin"),
            new Claim(ClaimTypes.Email, "admin@tenant1.test")
        }, "TestAuth");

        var controller = new SubscriptionsController(h.SubSvc, Mock.Of<ISubscriptionLifecycleJobService>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(tenant1Identity) }
            }
        };

        // 1. Tenant 1 listing and summary exclude Tenant 2 records
        var listResult = Assert.IsType<OkObjectResult>(await controller.GetSubscriptions(new SubscriptionQueryParameters(), CancellationToken.None));
        var listEnvelope = Assert.IsType<ApiResponse<PagedResult<SoftwareSubscriptionDto>>>(listResult.Value);
        Assert.Empty(listEnvelope.Data!.Items);

        var trigListResult = Assert.IsType<OkObjectResult>(await controller.GetTriggerEvents(new SubscriptionTriggerQueryParameters(), CancellationToken.None));
        var trigListEnvelope = Assert.IsType<ApiResponse<PagedResult<SubscriptionTriggerEventDto>>>(trigListResult.Value);
        Assert.Empty(trigListEnvelope.Data!.Items);

        // 2. Tenant 1 cannot view, activate, renew, suspend, cancel, or retry Tenant 2 resources
        Assert.IsType<NotFoundObjectResult>(await controller.GetById(500, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.ActivateSubscription(500, null, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.RenewSubscription(500, new RenewSubscriptionRequest { CreateInvoice = false }, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.SuspendSubscription(500, null, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.CancelSubscription(500, null, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.RetryTriggerEvent(800, CancellationToken.None));

        // 3. Tenant 1 cannot create a subscription referencing Tenant 2 customer/product
        var crossCreate = await controller.CreateSubscription(new CreateSubscriptionRequest
        {
            CustomerId = 90,
            ProductId = 91,
            BillingCycle = "Monthly",
            CreateInvoice = false
        }, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(crossCreate);

        // 4. Tenant 2 subscription remains completely untouched
        Assert.Equal("ReadyForActivation", t2Sub.SubscriptionStatus);
    }
}
