using System.Security.Claims;
using System.Text;
using Billing.API.Controllers;
using Billing.Application.Interfaces;
using Billing.Application.Services;
using Billing.Contracts;
using Billing.Contracts.BackgroundJobs;
using Billing.Contracts.Export;
using Billing.Contracts.Notification;
using Billing.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Billing.Tests.Unit.Services;

public class BackgroundAndExportJobBugFixTests
{
    private const int TenantId = 1;

    [Fact]
    public async Task BackgroundJobsController_ForbidsTenantSpoofing_CrossTenantRun_AndUnauthorizedRoles()
    {
        var coordinator = new Mock<IBackgroundJobCoordinator>();
        var controller = new BackgroundJobsController(coordinator.Object);

        // 1. Missing tenant claim + spoofed X-Tenant-Id header by non-SuperAdmin -> ForbidResult
        var spoofContext = new DefaultHttpContext();
        spoofContext.Request.Headers["X-Tenant-Id"] = "99";
        spoofContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "TenantAdmin")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = spoofContext };

        var triggerSpoof = controller.GetJobStatuses();
        Assert.IsType<ForbidResult>(triggerSpoof);

        // 2. Valid TenantId=1 claim, but request.TenantId=2 passed by non-SuperAdmin -> ForbidResult
        var crossTenantContext = new DefaultHttpContext();
        crossTenantContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "TenantAdmin"),
            new Claim("TenantId", "1")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = crossTenantContext };

        var crossTenantRun = await controller.RunJob("OverdueInvoiceJob", new RunJobRequest
        {
            TenantId = 2
        });
        Assert.IsType<ForbidResult>(crossTenantRun);

        // 3. Standard User / Viewer without backgroundjobs permission -> ForbidResult
        var standardUserContext = new DefaultHttpContext();
        standardUserContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "User"),
            new Claim("TenantId", "1")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = standardUserContext };

        Assert.IsType<ForbidResult>(controller.GetJobStatuses());

        // 4. Custom role with settings.manage or integrations.manage -> OkObjectResult
        coordinator.Setup(c => c.GetAllJobStatuses(1))
            .Returns(new List<BackgroundJobStatusDto>());

        var customManagerContext = new DefaultHttpContext();
        customManagerContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Operator"),
            new Claim("tenantId", "1"),
            new Claim("permissions", "integrations.manage")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = customManagerContext };

        Assert.IsType<OkObjectResult>(controller.GetJobStatuses());
    }

    [Fact]
    public async Task ExportJobsController_EnforcesPerEntityPermissions_BlocksCustomerRole_AndFiltersHistory()
    {
        var exportService = new Mock<IExportJobService>();
        ExportJobFilterRequest? capturedFilter = null;

        exportService.Setup(s => s.QueueExportJobAsync(
                It.IsAny<CreateExportJobRequest>(), TenantId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<ExportJobDto>.Ok(new ExportJobDto { Id = 1, JobType = "Invoice", Status = "Pending" }));

        exportService.Setup(s => s.GetExportJobsAsync(
                TenantId, It.IsAny<ExportJobFilterRequest>(), It.IsAny<CancellationToken>()))
            .Callback<int, ExportJobFilterRequest, CancellationToken>((_, filter, _) => capturedFilter = filter)
            .ReturnsAsync(ApiResponse<PagedResult<ExportJobDto>>.Ok(new PagedResult<ExportJobDto>(new List<ExportJobDto>(), 0, 1, 20)));

        var controller = new ExportJobsController(exportService.Object);

        // 1. Standard User attempting to export AuditLog -> ForbidResult
        var userContext = new DefaultHttpContext();
        userContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "User"),
            new Claim("TenantId", "1")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = userContext };

        var auditExportResult = await controller.QueueExportJob(
            new CreateExportJobRequest { JobType = "AuditLog", ExportFormat = "CSV" });
        Assert.IsType<ForbidResult>(auditExportResult);

        // 2. Standard User listing unfiltered exports -> ExcludeAuditLogs is set to true
        var listResult = await controller.GetExportJobs(new ExportJobFilterRequest());
        Assert.IsType<OkObjectResult>(listResult);
        Assert.NotNull(capturedFilter);
        Assert.True(capturedFilter!.ExcludeAuditLogs);

        // 3. BillingManager queueing Invoice export -> AcceptedAtActionResult
        var managerContext = new DefaultHttpContext();
        managerContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "BillingManager"),
            new Claim("TenantId", "1")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = managerContext };

        var invoiceExportResult = await controller.QueueExportJob(
            new CreateExportJobRequest { JobType = "Invoice", ExportFormat = "CSV" });
        Assert.IsType<AcceptedAtActionResult>(invoiceExportResult);

        // 4. Accountant attempting Customer export without customers.view permission -> ForbidResult
        var accountantContext = new DefaultHttpContext();
        accountantContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Accountant"),
            new Claim("TenantId", "1")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = accountantContext };

        var customerExportByAccountant = await controller.QueueExportJob(
            new CreateExportJobRequest { JobType = "Customer", ExportFormat = "CSV" });
        Assert.IsType<ForbidResult>(customerExportByAccountant);

        // 5. Customer portal role attempting Invoice export -> ForbidResult
        var customerRoleContext = new DefaultHttpContext();
        customerRoleContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Customer"),
            new Claim("TenantId", "1"),
            new Claim("permissions", "invoices.view,billing.view")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = customerRoleContext };

        var customerRoleExport = await controller.QueueExportJob(
            new CreateExportJobRequest { JobType = "Invoice", ExportFormat = "CSV" });
        Assert.IsType<ForbidResult>(customerRoleExport);

        // 6. Custom role (e.g. Operator) with invoices.view & customers.view -> allowed for Customer/Invoice, forbidden for Product
        var operatorContext = new DefaultHttpContext();
        operatorContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Operator"),
            new Claim("tenantId", "1"),
            new Claim("permissions", "invoices.view,customers.view")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = operatorContext };

        var operatorCustomerExport = await controller.QueueExportJob(
            new CreateExportJobRequest { JobType = "Customer", ExportFormat = "CSV" });
        Assert.IsType<AcceptedAtActionResult>(operatorCustomerExport);

        var operatorProductExport = await controller.QueueExportJob(
            new CreateExportJobRequest { JobType = "Product", ExportFormat = "CSV" });
        Assert.IsType<ForbidResult>(operatorProductExport);
    }

    [Fact]
    public async Task BackgroundJobCoordinator_IsolatesTenantJobStatuses()
    {
        var overdue = new Mock<IOverdueInvoiceJobService>();
        overdue.Setup(o => o.ProcessOverdueInvoicesAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new JobExecutionResultDto
            {
                JobName = "OverdueInvoiceJob",
                Success = true,
                ProcessedCount = 7,
                Message = "Tenant 1 overdue run"
            });

        var coordinator = new BackgroundJobCoordinator(
            overdue.Object,
            Mock.Of<IReminderJobService>(),
            Mock.Of<IPdfGenerationJobService>(),
            Mock.Of<IEmailNotificationJobService>(),
            Mock.Of<IWebhookDeliveryJobService>(),
            Mock.Of<IExportJobService>(),
            Mock.Of<IOperationalCleanupJobService>(),
            Mock.Of<ILogger<BackgroundJobCoordinator>>());

        await coordinator.RunJobByNameAsync("OverdueInvoiceJob", tenantId: 1);

        var tenant1Statuses = coordinator.GetAllJobStatuses(tenantId: 1);
        var tenant2Statuses = coordinator.GetAllJobStatuses(tenantId: 2);

        var t1Overdue = tenant1Statuses.First(s => s.JobName == "OverdueInvoiceJob");
        var t2Overdue = tenant2Statuses.First(s => s.JobName == "OverdueInvoiceJob");

        Assert.Equal(7, t1Overdue.LastProcessedCount);
        Assert.Equal("Tenant 1 overdue run", t1Overdue.LastRunMessage);
        Assert.NotEqual("Tenant 1 overdue run", t2Overdue.LastRunMessage);
    }

    [Fact]
    public async Task OverdueInvoiceJob_DoesNotOverwritePartiallyPaidInvoices()
    {
        var invoiceRepo = new Mock<IInvoiceRepository>();
        var tenantRepo = new Mock<ITenantRepository>();
        var auditRepo = new Mock<IAuditLogRepository>();
        var logger = new Mock<ILogger<OverdueInvoiceJobService>>();

        var partiallyPaidInvoice = new Invoice
        {
            Id = 99,
            TenantId = TenantId,
            InvoiceNumber = "INV-PART-99",
            Status = "Partially Paid",
            TotalAmount = 500m,
            BalanceAmount = 200m,
            DueDate = DateTime.UtcNow.AddDays(-3)
        };

        invoiceRepo.Setup(r => r.GetAllAsync(TenantId))
            .ReturnsAsync(new List<Invoice> { partiallyPaidInvoice });

        var job = new OverdueInvoiceJobService(
            invoiceRepo.Object,
            tenantRepo.Object,
            auditRepo.Object,
            logger.Object);

        var result = await job.ProcessOverdueInvoicesAsync(TenantId);

        Assert.True(result.Success);
        Assert.Equal(0, result.ProcessedCount);
        Assert.Equal("Partially Paid", partiallyPaidInvoice.Status);
        invoiceRepo.Verify(r => r.UpdateAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OverdueInvoiceJob_DoesNotFlipInvoiceWithPartialPaymentEvenIfStatusIsIssuedOrPartiallyPaidVariant()
    {
        var invoiceRepo = new Mock<IInvoiceRepository>();
        var tenantRepo = new Mock<ITenantRepository>();
        var auditRepo = new Mock<IAuditLogRepository>();
        var outbox = new Mock<IOutboxService>();
        var notification = new Mock<INotificationService>();
        var logger = new Mock<ILogger<OverdueInvoiceJobService>>();

        var issuedWithPartialPayment = new Invoice
        {
            Id = 101,
            TenantId = TenantId,
            InvoiceNumber = "INV-PART-101",
            Status = "Issued",
            TotalAmount = 500m,
            PaidAmount = 100m,
            BalanceAmount = 400m,
            DueDate = DateTime.UtcNow.AddDays(-5)
        };

        var noSpacePartiallyPaid = new Invoice
        {
            Id = 102,
            TenantId = TenantId,
            InvoiceNumber = "INV-PART-102",
            Status = "PartiallyPaid",
            TotalAmount = 500m,
            CreditedAmount = 150m,
            BalanceAmount = 350m,
            DueDate = DateTime.UtcNow.AddDays(-5)
        };

        invoiceRepo.Setup(r => r.GetAllAsync(TenantId))
            .ReturnsAsync(new List<Invoice> { issuedWithPartialPayment, noSpacePartiallyPaid });

        var job = new OverdueInvoiceJobService(
            invoiceRepo.Object,
            tenantRepo.Object,
            auditRepo.Object,
            logger.Object,
            outbox.Object,
            notification.Object);

        var result = await job.ProcessOverdueInvoicesAsync(TenantId);

        Assert.True(result.Success);
        Assert.Equal(0, result.ProcessedCount);
        invoiceRepo.Verify(r => r.UpdateAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Never);
        outbox.Verify(o => o.PublishEventAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>()), Times.Never);
        notification.Verify(n => n.SendInvoiceNotificationAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>(),
            It.IsAny<byte[]?>(), It.IsAny<string?>()), Times.Never);
        notification.Verify(n => n.SendInvoiceNotificationAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>(),
            It.IsAny<byte[]?>(), It.IsAny<string?>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task OverdueInvoiceJob_DoesNotSendDuplicateOverdueNotification_WhenAlreadyLoggedAsSent()
    {
        var invoiceRepo = new Mock<IInvoiceRepository>();
        var tenantRepo = new Mock<ITenantRepository>();
        var auditRepo = new Mock<IAuditLogRepository>();
        var outbox = new Mock<IOutboxService>();
        var notification = new Mock<INotificationService>();
        var notificationLogRepo = new Mock<INotificationLogRepository>();
        var logger = new Mock<ILogger<OverdueInvoiceJobService>>();

        var overdueCandidate = new Invoice
        {
            Id = 103,
            TenantId = TenantId,
            InvoiceNumber = "INV-OVD-103",
            Status = "Issued",
            TotalAmount = 500m,
            PaidAmount = 0m,
            CreditedAmount = 0m,
            BalanceAmount = 500m,
            DueDate = DateTime.UtcNow.AddDays(-5)
        };

        invoiceRepo.Setup(r => r.GetAllAsync(TenantId))
            .ReturnsAsync(new List<Invoice> { overdueCandidate });

        notificationLogRepo.Setup(r => r.QueryLogsAsync(TenantId, It.Is<NotificationLogQueryParameters>(q =>
                q.EntityType == "Invoice" &&
                q.EntityId == 103 &&
                q.EventType == "InvoiceOverdue" &&
                q.Status == "Sent")))
            .ReturnsAsync(new PagedResult<NotificationLog>
            {
                Items = new List<NotificationLog>
                {
                    new() { Id = 1, TenantId = TenantId, EntityType = "Invoice", EntityId = 103, EventType = "InvoiceOverdue", Status = "Sent" }
                },
                TotalCount = 1,
                PageNumber = 1,
                PageSize = 1
            });

        var job = new OverdueInvoiceJobService(
            invoiceRepo.Object,
            tenantRepo.Object,
            auditRepo.Object,
            logger.Object,
            outbox.Object,
            notification.Object,
            notificationLogRepo.Object);

        var result = await job.ProcessOverdueInvoicesAsync(TenantId);

        Assert.True(result.Success);
        Assert.Equal(1, result.ProcessedCount);
        Assert.Equal("Overdue", overdueCandidate.Status);
        invoiceRepo.Verify(r => r.UpdateAsync(overdueCandidate, It.IsAny<CancellationToken>()), Times.Once);
        outbox.Verify(o => o.PublishEventAsync(It.IsAny<int>(), "invoice.overdue", It.IsAny<object>()), Times.Never);
        notification.Verify(n => n.SendInvoiceNotificationAsync(
            It.IsAny<int>(), It.IsAny<int>(), "InvoiceOverdue", It.IsAny<string?>(),
            It.IsAny<byte[]?>(), It.IsAny<string?>()), Times.Never);
        notification.Verify(n => n.SendInvoiceNotificationAsync(
            It.IsAny<int>(), It.IsAny<int>(), "InvoiceOverdue", It.IsAny<string?>(),
            It.IsAny<byte[]?>(), It.IsAny<string?>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task OperationalCleanupJob_LogsSystemAuditWithNullTenantId_WithoutPollutingTenantOne()
    {
        var cleanupRepo = new Mock<IOperationalCleanupRepository>();
        var exportRepo = new Mock<IExportJobRepository>();
        var storage = new Mock<IDocumentStorageService>();
        var auditRepo = new Mock<IAuditLogRepository>();
        var logger = new Mock<ILogger<OperationalCleanupJobService>>();

        exportRepo.Setup(r => r.GetOldCompletedJobsAsync(It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ExportJob>());

        AuditLog? capturedLog = null;
        auditRepo.Setup(a => a.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
            .Callback<AuditLog, CancellationToken>((log, _) => capturedLog = log)
            .Returns(Task.CompletedTask);

        var job = new OperationalCleanupJobService(
            cleanupRepo.Object,
            exportRepo.Object,
            storage.Object,
            auditRepo.Object,
            logger.Object);

        var result = await job.RunOperationalCleanupAsync();

        Assert.True(result.Success);
        Assert.NotNull(capturedLog);
        Assert.Equal("Operational Cleanup", capturedLog!.Action);
        Assert.Null(capturedLog.TenantId);
    }

    [Fact]
    public async Task ExportJobService_AppliesFilters_AndSanitizesCsvFormulas()
    {
        var exportRepo = new Mock<IExportJobRepository>();
        var invoiceRepo = new Mock<IInvoiceRepository>();
        var storage = new Mock<IDocumentStorageService>();
        var logger = new Mock<ILogger<ExportJobService>>();

        var job = new ExportJob
        {
            Id = 77,
            TenantId = TenantId,
            JobType = "Invoice",
            ExportFormat = "CSV",
            Status = "Pending",
            FilterParametersJson = "{\"Status\":\"Paid\"}"
        };

        byte[]? savedBytes = null;
        exportRepo.Setup(r => r.GetPendingJobsAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ExportJob> { job });

        invoiceRepo.Setup(r => r.GetAllAsync(TenantId))
            .ReturnsAsync(new List<Invoice>
            {
                new()
                {
                    Id = 1,
                    TenantId = TenantId,
                    InvoiceNumber = "INV-PAID",
                    Status = "Paid",
                    TotalAmount = 100m,
                    Customer = new Customer { Name = "=cmd|' /C calc'!A0", Email = " =1+1" }
                },
                new()
                {
                    Id = 2,
                    TenantId = TenantId,
                    InvoiceNumber = "INV-DRAFT",
                    Status = "Draft",
                    TotalAmount = 200m,
                    Customer = new Customer { Name = "Draft Corp", Email = "draft@example.com" }
                }
            });

        storage.Setup(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), It.IsAny<string>(), "text/csv", TenantId, It.IsAny<CancellationToken>()))
            .Callback<byte[], string, string, int, CancellationToken>((bytes, _, _, _, _) => savedBytes = bytes)
            .ReturnsAsync("tenant_1/exports/filtered.csv");

        var service = new ExportJobService(
            exportRepo.Object,
            invoiceRepo.Object,
            Mock.Of<IPaymentRepository>(),
            Mock.Of<ICustomerRepository>(),
            Mock.Of<IAuditLogRepository>(),
            storage.Object,
            logger.Object);

        var result = await service.ProcessPendingExportJobsAsync();

        Assert.True(result.Success);
        Assert.Equal("Completed", job.Status);
        Assert.Equal(1, job.TotalRecords);
        Assert.NotNull(savedBytes);
        var csv = Encoding.UTF8.GetString(savedBytes!);
        Assert.Contains("INV-PAID", csv);
        Assert.DoesNotContain("INV-DRAFT", csv);
        Assert.Contains("'=cmd|' /C calc'!A0", csv);
        Assert.Contains("' =1+1", csv);
    }

    [Fact]
    public async Task ExportJobService_MarksCancelledExportAsFailed_WithoutSavingPartialFile()
    {
        var exportRepo = new Mock<IExportJobRepository>();
        var invoiceRepo = new Mock<IInvoiceRepository>();
        var storage = new Mock<IDocumentStorageService>();
        var logger = new Mock<ILogger<ExportJobService>>();

        var job = new ExportJob
        {
            Id = 78,
            TenantId = TenantId,
            JobType = "Invoice",
            ExportFormat = "CSV",
            Status = "Pending"
        };

        using var cts = new CancellationTokenSource();

        exportRepo.Setup(r => r.GetPendingJobsAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ExportJob> { job });

        invoiceRepo.Setup(r => r.GetAllAsync(TenantId))
            .Callback(() => cts.Cancel())
            .ReturnsAsync(new List<Invoice>
            {
                new() { Id = 1, TenantId = TenantId, InvoiceNumber = "INV-1", Status = "Issued" }
            });

        var service = new ExportJobService(
            exportRepo.Object,
            invoiceRepo.Object,
            Mock.Of<IPaymentRepository>(),
            Mock.Of<ICustomerRepository>(),
            Mock.Of<IAuditLogRepository>(),
            storage.Object,
            logger.Object);

        await service.ProcessPendingExportJobsAsync(cts.Token);

        Assert.Equal("Failed", job.Status);
        storage.Verify(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EmailNotificationJob_MarksFailedImmediatelyOnFirstDispatchFailure()
    {
        var logRepo = new Mock<INotificationLogRepository>();
        var tenantRepo = new Mock<ITenantRepository>();
        var emailService = new Mock<IEmailService>();
        var logger = new Mock<ILogger<EmailNotificationJobService>>();

        var queuedLog = new NotificationLog
        {
            Id = 88,
            TenantId = TenantId,
            Recipient = "fail@example.com",
            Subject = "Test",
            Message = "Body",
            Status = "Queued",
            RetryCount = 0
        };

        logRepo.Setup(r => r.QueryLogsAsync(TenantId, It.Is<NotificationLogQueryParameters>(p => p.Status == "Queued")))
            .ReturnsAsync(new PagedResult<NotificationLog>(new List<NotificationLog> { queuedLog }, 1, 1, 10));
        logRepo.Setup(r => r.GetFailedForRetryAsync(TenantId, 3))
            .ReturnsAsync(new List<NotificationLog>());
        logRepo.Setup(r => r.GetByIdAsync(88, TenantId)).ReturnsAsync(queuedLog);

        emailService.Setup(e => e.SendEmailForTenantAsync(TenantId, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), null, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("SMTP down"));

        var job = new EmailNotificationJobService(logRepo.Object, tenantRepo.Object, emailService.Object, logger.Object);
        await job.ProcessPendingEmailNotificationsAsync(TenantId);

        Assert.Equal("Failed", queuedLog.Status);
        Assert.Equal(1, queuedLog.RetryCount);
        Assert.NotNull(queuedLog.NextRetryAtUtc);
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("=\"cmd|'/C calc'!A0\"", "'=\"cmd|'/C calc'!A0\"")]
    [InlineData("+cmd|'/C calc'!A0", "'+cmd|'/C calc'!A0")]
    [InlineData("-cmd|'/C calc'!A0", "'-cmd|'/C calc'!A0")]
    [InlineData("@SUM(1,2)", "'@SUM(1,2)")]
    [InlineData(" =HYPERLINK(\"http://evil.test\",\"Click\")", "' =HYPERLINK(\"http://evil.test\",\"Click\")")]
    [InlineData("\t=1+1", "'\t=1+1")]
    [InlineData("-123.45", "-123.45")]
    [InlineData("Acme Corp", "Acme Corp")]
    public void CsvSanitizer_SanitizesFormulaInjectionPayloads_IncludingQuotedEqualsBypass(string input, string expected)
    {
        var actual = Billing.Application.Common.CsvSanitizer.SanitizeFormula(input);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ExportJobService_SanitizesQuotedEqualsFormulaBypass_InInvoiceCustomerName()
    {
        var exportRepo = new Mock<IExportJobRepository>();
        var invoiceRepo = new Mock<IInvoiceRepository>();
        var storage = new Mock<IDocumentStorageService>();
        var logger = new Mock<ILogger<ExportJobService>>();

        var job = new ExportJob
        {
            Id = 88,
            TenantId = TenantId,
            JobType = "Invoice",
            ExportFormat = "CSV",
            Status = "Pending"
        };

        exportRepo.Setup(r => r.GetPendingJobsAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ExportJob> { job });

        invoiceRepo.Setup(r => r.GetAllAsync(TenantId))
            .ReturnsAsync(new List<Invoice>
            {
                new()
                {
                    Id = 501,
                    TenantId = TenantId,
                    InvoiceNumber = "INV-SEC-501",
                    InvoiceDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
                    Status = "Issued",
                    Customer = new Customer { Name = "=\"cmd|'/C calc'!A0\"", Email = "@evil.test" }
                }
            });

        byte[]? capturedBytes = null;
        storage.Setup(s => s.SaveDocumentAsync(It.IsAny<byte[]>(), It.IsAny<string>(), "text/csv", TenantId, It.IsAny<CancellationToken>()))
            .Callback<byte[], string, string, int, CancellationToken>((bytes, _, _, _, _) => capturedBytes = bytes)
            .ReturnsAsync("exports/sec.csv");

        var service = new ExportJobService(
            exportRepo.Object,
            invoiceRepo.Object,
            Mock.Of<IPaymentRepository>(),
            Mock.Of<ICustomerRepository>(),
            Mock.Of<IAuditLogRepository>(),
            storage.Object,
            logger.Object);
        await service.ProcessPendingExportJobsAsync();

        Assert.NotNull(capturedBytes);
        var csv = Encoding.UTF8.GetString(capturedBytes!);
        Assert.Contains("\"'=\"\"cmd|'/C calc'!A0\"\"\"", csv);
        Assert.Contains("'@evil.test", csv);
    }
}
