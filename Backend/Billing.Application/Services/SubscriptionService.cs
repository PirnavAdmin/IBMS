using Billing.Application.Common;
using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Subscriptions;
using Billing.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Services;

public class SubscriptionService : ISubscriptionService
{
    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly IProductRepository _productRepository;
    private readonly IInvoiceRepository _invoiceRepository;
    private readonly IInvoiceService _invoiceService;
    private readonly ISubscriptionTriggerService _triggerService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ILogger<SubscriptionService> _logger;

    public SubscriptionService(
        ISubscriptionRepository subscriptionRepository,
        ICustomerRepository customerRepository,
        IProductRepository productRepository,
        IInvoiceRepository invoiceRepository,
        IInvoiceService invoiceService,
        ISubscriptionTriggerService triggerService,
        IAuditLogRepository auditLogRepository,
        ILogger<SubscriptionService> logger)
    {
        _subscriptionRepository = subscriptionRepository;
        _customerRepository = customerRepository;
        _productRepository = productRepository;
        _invoiceRepository = invoiceRepository;
        _invoiceService = invoiceService;
        _triggerService = triggerService;
        _auditLogRepository = auditLogRepository;
        _logger = logger;
    }

    public async Task<ApiResponse<PagedResult<SoftwareSubscriptionDto>>> GetSubscriptionsAsync(int tenantId, SubscriptionQueryParameters parameters, CancellationToken ct = default)
    {
        var paged = await _subscriptionRepository.QueryAsync(tenantId, parameters, ct);
        var dtos = paged.Items.Select(s => MapToDto(s, parameters.ExpiringWithinDays)).ToList();
        return ApiResponse<PagedResult<SoftwareSubscriptionDto>>.Ok(
            new PagedResult<SoftwareSubscriptionDto>(dtos, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    public async Task<ApiResponse<SubscriptionSummaryDto>> GetSummaryAsync(int tenantId, int expiringWithinDays = 7, CancellationToken ct = default)
    {
        var summary = await _subscriptionRepository.GetSummaryAsync(tenantId, expiringWithinDays, ct);
        return ApiResponse<SubscriptionSummaryDto>.Ok(summary);
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> GetByIdAsync(int id, int tenantId, CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByIdAsync(id, tenantId, includeHistory: true, ct);
        if (sub == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found.");

        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(sub));
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> CreateSubscriptionAsync(
        int tenantId,
        CreateSubscriptionRequest request,
        string actor,
        string[] roles,
        string[] permissions,
        CancellationToken ct = default)
    {
        var customer = await _customerRepository.GetByIdAsync(request.CustomerId, tenantId);
        if (customer == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Customer not found for this tenant.");

        var product = await _productRepository.GetByIdAsync(request.ProductId, tenantId);
        if (product == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Software product not found for this tenant.");

        var normalizedCycle = NormalizeBillingCycle(request.BillingCycle);
        if (normalizedCycle == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Invalid billing cycle. Supported values: Weekly, Monthly, Quarterly, Half-Yearly, Yearly, Custom.");

        if (normalizedCycle == "Custom" && (!request.DurationDays.HasValue || request.DurationDays.Value <= 0))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("DurationDays must be positive when BillingCycle is Custom.");

        var startUtc = request.StartDateUtc.HasValue
            ? DateTime.SpecifyKind(request.StartDateUtc.Value, DateTimeKind.Utc)
            : DateTime.UtcNow;
        var expiryUtc = CalculateExpiryDate(startUtc, normalizedCycle, request.DurationDays);

        Invoice? linkedInvoice = null;
        if (request.InvoiceId.HasValue)
        {
            linkedInvoice = await _invoiceRepository.GetByIdAsync(request.InvoiceId.Value, tenantId);
            if (linkedInvoice == null)
                return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Referenced invoice not found.");
        }
        else if (request.CreateInvoice)
        {
            var invResult = await CreateAndIssueSubscriptionInvoiceAsync(
                tenantId, customer, product, normalizedCycle, request.DurationDays,
                request.UnitPriceOverride, request.SendInvoice, actor, ct);
            if (!invResult.Success || invResult.Data == null)
                return ApiResponse<SoftwareSubscriptionDetailDto>.Fail(invResult.Message ?? "Failed to create subscription invoice.");
            linkedInvoice = invResult.Data;
        }

        var code = await _subscriptionRepository.GenerateNextSubscriptionCodeAsync(tenantId, ct);
        var isAlreadyPaid = linkedInvoice != null &&
                            (string.Equals(linkedInvoice.Status, "Paid", StringComparison.OrdinalIgnoreCase) ||
                             (linkedInvoice.TotalAmount > 0m && linkedInvoice.BalanceAmount <= 0m));

        var initialStatus = isAlreadyPaid
            ? (request.AutoActivateOnPayment ? "Active" : "ReadyForActivation")
            : "PendingPayment";

        var sub = new SoftwareSubscription
        {
            TenantId = tenantId,
            SubscriptionCode = code,
            CustomerId = customer.Id,
            ProductId = product.Id,
            InvoiceId = linkedInvoice?.Id,
            LatestInvoiceId = linkedInvoice?.Id,
            StartDateUtc = startUtc,
            ExpiryDateUtc = expiryUtc,
            SubscriptionStatus = initialStatus,
            PaymentStatus = isAlreadyPaid ? "Paid" : "Pending",
            AccessStatus = isAlreadyPaid
                ? (request.AutoActivateOnPayment ? "Active" : "ActivationPending")
                : "Inactive",
            ExternalApplicationId = request.ExternalApplicationId ?? product.ExternalApplicationId,
            BillingCycle = normalizedCycle,
            DurationDays = request.DurationDays,
            AutoActivateOnPayment = request.AutoActivateOnPayment,
            AutoRenew = request.AutoRenew,
            Notes = request.Notes,
            ActivatedAtUtc = initialStatus == "Active" ? DateTime.UtcNow : null,
            AccessConfirmedAtUtc = initialStatus == "Active" ? DateTime.UtcNow : null,
            CreatedAtUtc = DateTime.UtcNow
        };

        await _subscriptionRepository.AddAsync(sub, ct);
        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = tenantId,
            SubscriptionId = sub.Id,
            InvoiceId = linkedInvoice?.Id,
            Action = "Created",
            PreviousStatus = null,
            NewStatus = sub.SubscriptionStatus,
            PeriodStartUtc = sub.StartDateUtc,
            PeriodEndUtc = sub.ExpiryDateUtc,
            NewExpiryDateUtc = sub.ExpiryDateUtc,
            Notes = $"Created {normalizedCycle} subscription for {product.Name}.",
            PerformedBy = actor,
            CreatedAtUtc = DateTime.UtcNow
        }, ct);

        if (isAlreadyPaid && linkedInvoice != null)
        {
            await EmitPaidTransitionsAsync(sub, linkedInvoice.Id, null, isRenewal: false, requireConfirmation: !request.AutoActivateOnPayment, ct);
        }
        else if (linkedInvoice == null || !string.Equals(linkedInvoice.Status, "Draft", StringComparison.OrdinalIgnoreCase))
        {
            await _triggerService.EmitEventAsync(
                sub,
                "SubscriptionCreated",
                $"sub:{sub.Id}:created",
                linkedInvoice?.Id,
                sendCustomerEmail: false,
                publishWebhook: true,
                ct: ct);
        }

        var reloaded = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(reloaded ?? sub), "Subscription created successfully.");
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> RenewSubscriptionAsync(
        int id,
        int tenantId,
        RenewSubscriptionRequest request,
        string actor,
        string[] roles,
        string[] permissions,
        CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByIdAsync(id, tenantId, includeHistory: true, ct);
        if (sub == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found.");

        if (string.Equals(sub.SubscriptionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Cancelled subscriptions cannot be renewed.");

        var cycle = string.IsNullOrWhiteSpace(request.BillingCycle)
            ? sub.BillingCycle
            : NormalizeBillingCycle(request.BillingCycle);
        if (cycle == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Invalid billing cycle.");

        var durationDays = request.DurationDays ?? sub.DurationDays;
        if (cycle == "Custom" && (!durationDays.HasValue || durationDays.Value <= 0))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("DurationDays must be positive for Custom billing cycle.");

        Invoice? renewalInvoice = null;
        if (request.InvoiceId.HasValue)
        {
            renewalInvoice = await _invoiceRepository.GetByIdAsync(request.InvoiceId.Value, tenantId);
            if (renewalInvoice == null)
                return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Referenced renewal invoice not found.");
        }
        else if (request.CreateInvoice)
        {
            var customer = sub.Customer ?? await _customerRepository.GetByIdAsync(sub.CustomerId, tenantId);
            var product = sub.Product ?? await _productRepository.GetByIdAsync(sub.ProductId, tenantId);
            if (customer == null || product == null)
                return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Customer or product record not found.");

            var invResult = await CreateAndIssueSubscriptionInvoiceAsync(
                tenantId, customer, product, cycle, durationDays,
                request.UnitPriceOverride, request.SendInvoice, actor, ct);
            if (!invResult.Success || invResult.Data == null)
                return ApiResponse<SoftwareSubscriptionDetailDto>.Fail(invResult.Message ?? "Failed to create renewal invoice.");
            renewalInvoice = invResult.Data;
        }

        sub.BillingCycle = cycle;
        sub.DurationDays = durationDays;
        if (renewalInvoice != null)
        {
            sub.LatestInvoiceId = renewalInvoice.Id;
        }

        var isAlreadyPaid = renewalInvoice != null &&
                            (string.Equals(renewalInvoice.Status, "Paid", StringComparison.OrdinalIgnoreCase) ||
                             (renewalInvoice.TotalAmount > 0m && renewalInvoice.BalanceAmount <= 0m));

        if (!isAlreadyPaid && renewalInvoice != null)
        {
            var previousStatus = sub.SubscriptionStatus;
            sub.PaymentStatus = "Pending";
            if (string.Equals(sub.SubscriptionStatus, "Expired", StringComparison.OrdinalIgnoreCase))
            {
                sub.SubscriptionStatus = "RenewalPending";
            }
            await _subscriptionRepository.UpdateAsync(sub, ct);
            await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
            {
                TenantId = tenantId,
                SubscriptionId = sub.Id,
                InvoiceId = renewalInvoice.Id,
                Action = "RenewalInvoiced",
                PreviousStatus = previousStatus,
                NewStatus = sub.SubscriptionStatus,
                PreviousExpiryDateUtc = sub.ExpiryDateUtc,
                NewExpiryDateUtc = sub.ExpiryDateUtc,
                Notes = request.Notes ?? $"Renewal invoice {renewalInvoice.InvoiceNumber} issued.",
                PerformedBy = actor,
                CreatedAtUtc = DateTime.UtcNow
            }, ct);

            await _triggerService.EmitEventAsync(
                sub,
                "SubscriptionRenewalInitiated",
                $"sub:{sub.Id}:inv:{renewalInvoice.Id}:SubscriptionRenewalInitiated",
                renewalInvoice.Id,
                sendCustomerEmail: false,
                publishWebhook: true,
                ct: ct);
        }
        else
        {
            await ApplyRenewalExtensionAsync(sub, renewalInvoice?.Id, null, request.RequireActivationConfirmation, actor, request.Notes, ct);
        }

        var reloaded = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(reloaded ?? sub), "Subscription renewal processed.");
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> ActivateSubscriptionAsync(int id, int tenantId, string actor, SubscriptionActionRequest? request = null, CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByIdAsync(id, tenantId, includeHistory: true, ct);
        if (sub == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found.");

        if (!string.Equals(sub.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Cannot activate subscription before payment is confirmed.");

        if (string.Equals(sub.SubscriptionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Cancelled subscriptions cannot be activated.");

        var previous = sub.SubscriptionStatus;
        sub.SubscriptionStatus = "Active";
        sub.AccessStatus = "Active";
        sub.ActivatedAtUtc ??= DateTime.UtcNow;
        sub.AccessConfirmedAtUtc ??= DateTime.UtcNow;
        sub.DeactivatedAtUtc = null;
        await _subscriptionRepository.UpdateAsync(sub, ct);

        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = tenantId,
            SubscriptionId = sub.Id,
            InvoiceId = sub.LatestInvoiceId ?? sub.InvoiceId,
            Action = "Activated",
            PreviousStatus = previous,
            NewStatus = "Active",
            PeriodStartUtc = sub.StartDateUtc,
            PeriodEndUtc = sub.ExpiryDateUtc,
            NewExpiryDateUtc = sub.ExpiryDateUtc,
            Notes = request?.Reason ?? "Subscription activated.",
            PerformedBy = actor,
            CreatedAtUtc = DateTime.UtcNow
        }, ct);

        await _triggerService.EmitEventAsync(
            sub,
            "SubscriptionActivated",
            $"sub:{sub.Id}:inv:{sub.LatestInvoiceId ?? sub.InvoiceId ?? 0}:SubscriptionActivated",
            sub.LatestInvoiceId ?? sub.InvoiceId,
            sendCustomerEmail: true,
            publishWebhook: true,
            ct: ct);

        var reloaded = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(reloaded ?? sub), "Subscription activated.");
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> SuspendSubscriptionAsync(int id, int tenantId, string actor, SubscriptionActionRequest? request = null, CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByIdAsync(id, tenantId, includeHistory: true, ct);
        if (sub == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found.");

        if (string.Equals(sub.SubscriptionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Cancelled subscriptions cannot be suspended.");

        var previous = sub.SubscriptionStatus;
        sub.SubscriptionStatus = "Suspended";
        sub.AccessStatus = string.Equals(sub.AccessStatus, "Active", StringComparison.OrdinalIgnoreCase) ? "DeactivationPending" : sub.AccessStatus;
        sub.SuspendedAtUtc = DateTime.UtcNow;
        await _subscriptionRepository.UpdateAsync(sub, ct);

        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = tenantId,
            SubscriptionId = sub.Id,
            Action = "Suspended",
            PreviousStatus = previous,
            NewStatus = "Suspended",
            Notes = request?.Reason ?? "Subscription suspended.",
            PerformedBy = actor,
            CreatedAtUtc = DateTime.UtcNow
        }, ct);

        await _triggerService.EmitEventAsync(
            sub,
            "SubscriptionSuspended",
            $"sub:{sub.Id}:suspended:{sub.SuspendedAtUtc:yyyyMMddHHmmss}",
            sub.LatestInvoiceId ?? sub.InvoiceId,
            sendCustomerEmail: false,
            publishWebhook: true,
            ct: ct);

        var reloaded = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(reloaded ?? sub), "Subscription suspended.");
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> CancelSubscriptionAsync(int id, int tenantId, string actor, SubscriptionActionRequest? request = null, CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByIdAsync(id, tenantId, includeHistory: true, ct);
        if (sub == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found.");

        var previous = sub.SubscriptionStatus;
        sub.SubscriptionStatus = "Cancelled";
        sub.AccessStatus = string.Equals(sub.AccessStatus, "Active", StringComparison.OrdinalIgnoreCase) ? "DeactivationPending" : "Deactivated";
        sub.CancelledAtUtc = DateTime.UtcNow;
        await _subscriptionRepository.UpdateAsync(sub, ct);

        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = tenantId,
            SubscriptionId = sub.Id,
            Action = "Cancelled",
            PreviousStatus = previous,
            NewStatus = "Cancelled",
            Notes = request?.Reason ?? "Subscription cancelled.",
            PerformedBy = actor,
            CreatedAtUtc = DateTime.UtcNow
        }, ct);

        await _triggerService.EmitEventAsync(
            sub,
            "SubscriptionCancelled",
            $"sub:{sub.Id}:cancelled:{sub.CancelledAtUtc:yyyyMMddHHmmss}",
            sub.LatestInvoiceId ?? sub.InvoiceId,
            sendCustomerEmail: false,
            publishWebhook: true,
            ct: ct);

        var reloaded = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(reloaded ?? sub), "Subscription cancelled.");
    }

    public async Task HandleInvoicePaymentOutcomeAsync(
        int tenantId,
        int invoiceId,
        int? paymentId,
        bool isPaidInFull,
        bool isPaymentFailed,
        string actor,
        CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByInvoiceIdAsync(invoiceId, tenantId, ct);
        if (sub == null) return;

        if (isPaymentFailed)
        {
            sub.PaymentStatus = "Failed";
            await _subscriptionRepository.UpdateAsync(sub, ct);
            await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
            {
                TenantId = tenantId,
                SubscriptionId = sub.Id,
                InvoiceId = invoiceId,
                PaymentId = paymentId,
                Action = "PaymentFailed",
                PreviousStatus = sub.SubscriptionStatus,
                NewStatus = sub.SubscriptionStatus,
                Notes = "Payment failed or pending; subscription remains inactive.",
                PerformedBy = actor,
                CreatedAtUtc = DateTime.UtcNow
            }, ct);
            return;
        }

        if (!isPaidInFull)
        {
            if (paymentId.HasValue && sub.PaymentStatus != "Paid")
            {
                sub.PaymentStatus = "PartiallyPaid";
                await _subscriptionRepository.UpdateAsync(sub, ct);
            }
            return;
        }

        // Idempotency guard: if this exact invoice has already been processed for PaymentReceived, skip duplicate transition/renewal.
        var paymentReceivedKey = $"sub:{sub.Id}:inv:{invoiceId}:PaymentReceived";
        var alreadyProcessed = await _subscriptionRepository.GetTriggerByIdempotencyKeyAsync(tenantId, paymentReceivedKey, ct);
        if (alreadyProcessed != null)
        {
            return;
        }

        var isRenewal = sub.InvoiceId.HasValue && sub.InvoiceId.Value != invoiceId &&
                        (sub.SubscriptionStatus == "Active" || sub.SubscriptionStatus == "Expired" || sub.SubscriptionStatus == "RenewalPending" || sub.SubscriptionStatus == "ReadyForActivation" || sub.RenewedAtUtc.HasValue);

        if (isRenewal)
        {
            await ApplyRenewalExtensionAsync(sub, invoiceId, paymentId, requireConfirmation: !sub.AutoActivateOnPayment, actor, $"Renewed via invoice #{invoiceId}.", ct);
            return;
        }

        var previous = sub.SubscriptionStatus;
        sub.PaymentStatus = "Paid";
        sub.LastPaymentId = paymentId;
        sub.SubscriptionStatus = sub.AutoActivateOnPayment ? "Active" : "ReadyForActivation";
        sub.AccessStatus = sub.AutoActivateOnPayment ? "Active" : "ActivationPending";
        if (sub.AutoActivateOnPayment)
        {
            sub.ActivatedAtUtc ??= DateTime.UtcNow;
            sub.AccessConfirmedAtUtc ??= DateTime.UtcNow;
        }

        await _subscriptionRepository.UpdateAsync(sub, ct);
        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = tenantId,
            SubscriptionId = sub.Id,
            InvoiceId = invoiceId,
            PaymentId = paymentId,
            Action = sub.AutoActivateOnPayment ? "Activated" : "ReadyForActivation",
            PreviousStatus = previous,
            NewStatus = sub.SubscriptionStatus,
            PeriodStartUtc = sub.StartDateUtc,
            PeriodEndUtc = sub.ExpiryDateUtc,
            NewExpiryDateUtc = sub.ExpiryDateUtc,
            Notes = $"Invoice #{invoiceId} paid in full.",
            PerformedBy = actor,
            CreatedAtUtc = DateTime.UtcNow
        }, ct);

        await EmitPaidTransitionsAsync(sub, invoiceId, paymentId, isRenewal: false, requireConfirmation: !sub.AutoActivateOnPayment, ct);
    }

    public async Task<ApiResponse<SubscriptionReminderSettingDto>> GetReminderSettingsAsync(int tenantId, CancellationToken ct = default)
    {
        var setting = await _subscriptionRepository.GetReminderSettingAsync(tenantId, ct);
        if (setting == null)
        {
            setting = await _subscriptionRepository.UpsertReminderSettingAsync(new SubscriptionReminderSetting
            {
                TenantId = tenantId,
                RemindersEnabled = true,
                ReminderDaysCsv = "3,2,1",
                EmailDeliveryEnabled = true,
                WebhookDeliveryEnabled = true
            }, ct);
        }

        return ApiResponse<SubscriptionReminderSettingDto>.Ok(MapSettingToDto(setting));
    }

    public async Task<ApiResponse<SubscriptionReminderSettingDto>> UpdateReminderSettingsAsync(
        int tenantId,
        UpdateSubscriptionReminderSettingRequest request,
        string actor,
        CancellationToken ct = default)
    {
        var cleanedDays = (request.ReminderDays ?? new List<int>())
            .Where(d => d > 0 && d <= 365)
            .Distinct()
            .OrderByDescending(d => d)
            .ToList();

        if (cleanedDays.Count == 0)
            return ApiResponse<SubscriptionReminderSettingDto>.Fail("At least one valid positive reminder day (1-365) is required.");

        var updated = await _subscriptionRepository.UpsertReminderSettingAsync(new SubscriptionReminderSetting
        {
            TenantId = tenantId,
            RemindersEnabled = request.RemindersEnabled,
            ReminderDaysCsv = string.Join(",", cleanedDays),
            EmailDeliveryEnabled = request.EmailDeliveryEnabled,
            WebhookDeliveryEnabled = request.WebhookDeliveryEnabled,
            ContactEmail = request.ContactEmail?.Trim(),
            ContactPhone = request.ContactPhone?.Trim(),
            RenewalInstructions = request.RenewalInstructions?.Trim(),
            UpdatedBy = actor
        }, ct);

        return ApiResponse<SubscriptionReminderSettingDto>.Ok(MapSettingToDto(updated), "Subscription reminder settings saved.");
    }

    public async Task<ApiResponse<PagedResult<SubscriptionTriggerEventDto>>> GetTriggerEventsAsync(int tenantId, SubscriptionTriggerQueryParameters parameters, CancellationToken ct = default)
    {
        var paged = await _subscriptionRepository.QueryTriggerEventsAsync(tenantId, parameters, ct);
        var dtos = paged.Items.Select(MapTriggerToDto).ToList();
        return ApiResponse<PagedResult<SubscriptionTriggerEventDto>>.Ok(
            new PagedResult<SubscriptionTriggerEventDto>(dtos, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    public async Task<ApiResponse<SubscriptionTriggerEventDto>> RetryTriggerEventAsync(long triggerEventId, int tenantId, CancellationToken ct = default)
    {
        var retried = await _triggerService.RetryTriggerEventAsync(triggerEventId, tenantId, ct);
        if (retried == null)
            return ApiResponse<SubscriptionTriggerEventDto>.Fail("Trigger event not found.");

        return ApiResponse<SubscriptionTriggerEventDto>.Ok(MapTriggerToDto(retried), "Trigger event delivery retried.");
    }

    private async Task ApplyRenewalExtensionAsync(
        SoftwareSubscription sub,
        int? invoiceId,
        int? paymentId,
        bool requireConfirmation,
        string actor,
        string? notes,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var prevExpiry = sub.ExpiryDateUtc;
        var prevStatus = sub.SubscriptionStatus;
        var baseDate = prevExpiry > now ? prevExpiry : now;
        var newExpiry = CalculateExpiryDate(baseDate, sub.BillingCycle, sub.DurationDays);

        sub.PaymentStatus = "Paid";
        sub.LastPaymentId = paymentId ?? sub.LastPaymentId;
        sub.ExpiryDateUtc = newExpiry;
        sub.RenewedAtUtc = now;
        sub.ExpiredAtUtc = null;
        sub.DeactivatedAtUtc = null;
        sub.SubscriptionStatus = requireConfirmation ? "ReadyForActivation" : "Active";
        sub.AccessStatus = requireConfirmation ? "ActivationPending" : "Active";
        if (!requireConfirmation)
        {
            sub.ActivatedAtUtc ??= now;
            sub.AccessConfirmedAtUtc ??= now;
        }

        await _subscriptionRepository.UpdateAsync(sub, ct);
        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = sub.TenantId,
            SubscriptionId = sub.Id,
            InvoiceId = invoiceId,
            PaymentId = paymentId,
            Action = "Renewed",
            PreviousStatus = prevStatus,
            NewStatus = sub.SubscriptionStatus,
            PeriodStartUtc = baseDate,
            PeriodEndUtc = newExpiry,
            PreviousExpiryDateUtc = prevExpiry,
            NewExpiryDateUtc = newExpiry,
            Notes = notes ?? $"Subscription renewed through {newExpiry:yyyy-MM-dd}.",
            PerformedBy = actor,
            CreatedAtUtc = now
        }, ct);

        await EmitPaidTransitionsAsync(sub, invoiceId ?? sub.LatestInvoiceId ?? 0, paymentId, isRenewal: true, requireConfirmation: requireConfirmation, ct);
    }

    private async Task EmitPaidTransitionsAsync(
        SoftwareSubscription sub,
        int invoiceId,
        int? paymentId,
        bool isRenewal,
        bool requireConfirmation,
        CancellationToken ct)
    {
        await _triggerService.EmitEventAsync(
            sub,
            "PaymentReceived",
            $"sub:{sub.Id}:inv:{invoiceId}:PaymentReceived",
            invoiceId,
            sendCustomerEmail: false,
            publishWebhook: true,
            ct: ct);

        if (isRenewal)
        {
            await _triggerService.EmitEventAsync(
                sub,
                "SubscriptionRenewed",
                $"sub:{sub.Id}:inv:{invoiceId}:SubscriptionRenewed",
                invoiceId,
                sendCustomerEmail: true,
                publishWebhook: true,
                ct: ct);
        }

        if (requireConfirmation)
        {
            await _triggerService.EmitEventAsync(
                sub,
                "ReadyForActivation",
                $"sub:{sub.Id}:inv:{invoiceId}:ReadyForActivation",
                invoiceId,
                sendCustomerEmail: false,
                publishWebhook: true,
                ct: ct);
        }
        else if (!isRenewal)
        {
            await _triggerService.EmitEventAsync(
                sub,
                "SubscriptionActivated",
                $"sub:{sub.Id}:inv:{invoiceId}:SubscriptionActivated",
                invoiceId,
                sendCustomerEmail: true,
                publishWebhook: true,
                ct: ct);
        }
    }

    private async Task<ApiResponse<Invoice>> CreateAndIssueSubscriptionInvoiceAsync(
        int tenantId,
        Customer customer,
        Product product,
        string billingCycle,
        int? durationDays,
        decimal? unitPriceOverride,
        bool sendInvoice,
        string actor,
        CancellationToken ct)
    {
        decimal unitPrice = unitPriceOverride ?? ResolveProductCyclePrice(product, billingCycle);
        var now = DateTime.UtcNow;

        var invoice = new Invoice
        {
            TenantId = tenantId,
            CustomerId = customer.Id,
            InvoiceDate = now,
            DueDate = now.AddDays(7),
            Currency = string.IsNullOrWhiteSpace(customer.Currency) ? product.Currency : customer.Currency,
            Notes = $"Software Subscription ({billingCycle}) - {product.Name}",
            Items = new List<InvoiceItem>
            {
                new()
                {
                    ProductId = product.Id,
                    Description = $"{product.Name} ({billingCycle} Subscription)",
                    HSNSAC = product.HsnSacCode,
                    Quantity = 1m,
                    UnitPrice = unitPrice,
                    TaxType = product.TaxCategory,
                    BillingCycle = billingCycle,
                    CustomDurationDays = durationDays
                }
            }
        };

        var draft = await _invoiceService.CreateDraftAsync(invoice, tenantId, actor);
        if (!draft.Success || draft.Data == null)
            return ApiResponse<Invoice>.Fail(draft.Message ?? "Failed to create draft invoice.");

        var issued = await _invoiceService.IssueInvoiceAsync(draft.Data.Id, tenantId, actor);
        if (!issued.Success || issued.Data == null)
            return ApiResponse<Invoice>.Fail(issued.Message ?? "Failed to issue invoice.");

        if (sendInvoice)
        {
            await _invoiceService.DeliverInvoiceAsync(issued.Data.Id, tenantId, actor, allowPartialPayments: false);
        }

        return issued;
    }

    private static decimal ResolveProductCyclePrice(Product product, string billingCycle)
    {
        var plan = product.PricingPlans?.FirstOrDefault(p =>
            string.Equals(p.BillingCycle, billingCycle, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Status, "Active", StringComparison.OrdinalIgnoreCase));

        return plan != null && plan.Price > 0m ? plan.Price : product.Price;
    }

    public static string? NormalizeBillingCycle(string? cycle)
    {
        if (string.IsNullOrWhiteSpace(cycle)) return null;
        return cycle.Trim().ToLowerInvariant() switch
        {
            "weekly" => "Weekly",
            "monthly" => "Monthly",
            "quarterly" => "Quarterly",
            "half-yearly" or "halfyearly" or "half yearly" => "Half-Yearly",
            "yearly" or "annual" or "annually" => "Yearly",
            "custom" => "Custom",
            _ => null
        };
    }

    public static DateTime CalculateExpiryDate(DateTime startUtc, string billingCycle, int? durationDays)
    {
        return billingCycle switch
        {
            "Weekly" => startUtc.AddDays(7),
            "Monthly" => startUtc.AddMonths(1),
            "Quarterly" => startUtc.AddMonths(3),
            "Half-Yearly" => startUtc.AddMonths(6),
            "Yearly" => startUtc.AddYears(1),
            "Custom" => startUtc.AddDays(Math.Max(1, durationDays ?? 30)),
            _ => startUtc.AddMonths(1)
        };
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> ConfirmAccessActivationAsync(
        int id,
        int tenantId,
        int? externalApplicationId,
        string actor,
        ExternalAccessConfirmationRequest? request = null,
        CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByIdAsync(id, tenantId, includeHistory: true, ct);
        if (sub == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found.");

        if (!string.Equals(sub.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Cannot confirm activation before payment is received.");

        if (string.Equals(sub.SubscriptionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Cancelled subscriptions cannot be activated.");

        var now = DateTime.UtcNow;
        var isSuccess = request?.Success ?? true;
        var previousStatus = sub.SubscriptionStatus;

        sub.ExternalApplicationId = externalApplicationId ?? sub.ExternalApplicationId;
        if (!string.IsNullOrWhiteSpace(request?.ExternalReference))
            sub.ExternalReference = request.ExternalReference.Trim();
        if (!string.IsNullOrWhiteSpace(request?.Notes))
            sub.AccessNotes = request.Notes.Trim();

        if (!isSuccess)
        {
            sub.AccessStatus = "ActivationFailed";
            await _subscriptionRepository.UpdateAsync(sub, ct);
            await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
            {
                TenantId = tenantId,
                SubscriptionId = sub.Id,
                InvoiceId = sub.LatestInvoiceId ?? sub.InvoiceId,
                Action = "AccessActivationFailed",
                PreviousStatus = previousStatus,
                NewStatus = sub.SubscriptionStatus,
                Notes = request?.Notes ?? "External software reported activation failure.",
                PerformedBy = actor,
                CreatedAtUtc = now
            }, ct);

            var failedReload = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
            return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(failedReload ?? sub), "Activation failure recorded.");
        }

        sub.SubscriptionStatus = "Active";
        sub.AccessStatus = "Active";
        sub.ActivatedAtUtc ??= now;
        sub.AccessConfirmedAtUtc = now;
        sub.DeactivatedAtUtc = null;
        await _subscriptionRepository.UpdateAsync(sub, ct);

        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = tenantId,
            SubscriptionId = sub.Id,
            InvoiceId = sub.LatestInvoiceId ?? sub.InvoiceId,
            Action = "AccessActivated",
            PreviousStatus = previousStatus,
            NewStatus = "Active",
            PeriodStartUtc = sub.StartDateUtc,
            PeriodEndUtc = sub.ExpiryDateUtc,
            NewExpiryDateUtc = sub.ExpiryDateUtc,
            Notes = request?.Notes ?? $"External software access confirmed{(string.IsNullOrWhiteSpace(sub.ExternalReference) ? "" : $" ({sub.ExternalReference})")}.",
            PerformedBy = actor,
            CreatedAtUtc = now
        }, ct);

        await _triggerService.EmitEventAsync(
            sub,
            "SubscriptionActivated",
            $"sub:{sub.Id}:inv:{sub.LatestInvoiceId ?? sub.InvoiceId ?? 0}:SubscriptionActivated",
            sub.LatestInvoiceId ?? sub.InvoiceId,
            sendCustomerEmail: true,
            publishWebhook: true,
            ct: ct);

        var reloaded = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(reloaded ?? sub), "External software access activation confirmed.");
    }

    public async Task<ApiResponse<SoftwareSubscriptionDetailDto>> ConfirmAccessDeactivationAsync(
        int id,
        int tenantId,
        int? externalApplicationId,
        string actor,
        ExternalAccessConfirmationRequest? request = null,
        CancellationToken ct = default)
    {
        var sub = await _subscriptionRepository.GetByIdAsync(id, tenantId, includeHistory: true, ct);
        if (sub == null)
            return ApiResponse<SoftwareSubscriptionDetailDto>.Fail("Subscription not found.");

        var now = DateTime.UtcNow;
        var previousStatus = sub.SubscriptionStatus;

        sub.ExternalApplicationId = externalApplicationId ?? sub.ExternalApplicationId;
        if (!string.IsNullOrWhiteSpace(request?.ExternalReference))
            sub.ExternalReference = request.ExternalReference.Trim();
        if (!string.IsNullOrWhiteSpace(request?.Notes))
            sub.AccessNotes = request.Notes.Trim();

        sub.AccessStatus = "Deactivated";
        sub.DeactivatedAtUtc = now;
        await _subscriptionRepository.UpdateAsync(sub, ct);

        await _subscriptionRepository.AddHistoryAsync(new SubscriptionHistory
        {
            TenantId = tenantId,
            SubscriptionId = sub.Id,
            InvoiceId = sub.LatestInvoiceId ?? sub.InvoiceId,
            Action = "AccessDeactivated",
            PreviousStatus = previousStatus,
            NewStatus = sub.SubscriptionStatus,
            Notes = request?.Notes ?? "External software access deactivation confirmed.",
            PerformedBy = actor,
            CreatedAtUtc = now
        }, ct);

        await _triggerService.EmitEventAsync(
            sub,
            "SubscriptionDeactivated",
            $"sub:{sub.Id}:deactivated:{now:yyyyMMddHHmmss}",
            sub.LatestInvoiceId ?? sub.InvoiceId,
            sendCustomerEmail: false,
            publishWebhook: true,
            ct: ct);

        var reloaded = await _subscriptionRepository.GetByIdAsync(sub.Id, tenantId, includeHistory: true, ct);
        return ApiResponse<SoftwareSubscriptionDetailDto>.Ok(MapToDetailDto(reloaded ?? sub), "External software access deactivation confirmed.");
    }

    public string GenerateRenewalToken(int subscriptionId, int tenantId, int customerId, DateTime? expiresAtUtc = null)
        => SubscriptionRenewalTokenHelper.GenerateToken(subscriptionId, tenantId, customerId, expiresAtUtc);

    public async Task<ApiResponse<SubscriptionRenewalLinkDto>> GetRenewalDetailsByTokenAsync(string token, CancellationToken ct = default)
    {
        if (!SubscriptionRenewalTokenHelper.TryValidateToken(token, out var subId, out var tenantId, out var customerId, out var error))
            return ApiResponse<SubscriptionRenewalLinkDto>.Fail(error);

        var sub = await _subscriptionRepository.GetByIdAsync(subId, tenantId, includeHistory: false, ct);
        if (sub == null || sub.CustomerId != customerId)
            return ApiResponse<SubscriptionRenewalLinkDto>.Fail("Subscription not found for this renewal link.");

        if (string.Equals(sub.SubscriptionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SubscriptionRenewalLinkDto>.Fail("This subscription has been cancelled and cannot be renewed.");

        var product = sub.Product ?? await _productRepository.GetByIdAsync(sub.ProductId, tenantId);
        var setting = await _subscriptionRepository.GetReminderSettingAsync(tenantId, ct);
        var currency = !string.IsNullOrWhiteSpace(sub.Customer?.Currency) ? sub.Customer.Currency : (product?.Currency ?? "INR");

        var plans = new List<SubscriptionRenewalPlanOptionDto>();
        if (product?.PricingPlans != null && product.PricingPlans.Count > 0)
        {
            foreach (var p in product.PricingPlans.Where(x => string.Equals(x.Status, "Active", StringComparison.OrdinalIgnoreCase) && x.Price > 0m))
            {
                var norm = NormalizeBillingCycle(p.BillingCycle) ?? p.BillingCycle;
                plans.Add(new SubscriptionRenewalPlanOptionDto
                {
                    ServicePlanId = p.Id,
                    BillingCycle = norm,
                    Price = p.Price,
                    Currency = string.IsNullOrWhiteSpace(p.CurrencyCode) ? currency : p.CurrencyCode,
                    DurationDays = EstimateCycleDays(norm, null)
                });
            }
        }

        if (plans.Count == 0 && product != null)
        {
            plans.Add(new SubscriptionRenewalPlanOptionDto
            {
                BillingCycle = sub.BillingCycle,
                Price = product.Price,
                Currency = currency,
                DurationDays = EstimateCycleDays(sub.BillingCycle, sub.DurationDays)
            });
        }

        return ApiResponse<SubscriptionRenewalLinkDto>.Ok(new SubscriptionRenewalLinkDto
        {
            SubscriptionId = sub.Id,
            SubscriptionCode = sub.SubscriptionCode,
            CustomerName = sub.Customer?.Name ?? "Customer",
            SoftwareProductName = product?.Name ?? $"Software #{sub.ProductId}",
            PreviousBillingCycle = sub.BillingCycle,
            SubscriptionStatus = sub.SubscriptionStatus,
            AccessStatus = sub.AccessStatus,
            ExpiryDateUtc = sub.ExpiryDateUtc,
            Currency = currency,
            RenewalInstructions = setting?.RenewalInstructions,
            ContactEmail = setting?.ContactEmail,
            ContactPhone = setting?.ContactPhone,
            AvailablePlans = plans
        });
    }

    public async Task<ApiResponse<SelfServiceRenewSubscriptionResponse>> CreateRenewalInvoiceByTokenAsync(
        string token,
        SelfServiceRenewSubscriptionRequest request,
        CancellationToken ct = default)
    {
        if (!SubscriptionRenewalTokenHelper.TryValidateToken(token, out var subId, out var tenantId, out var customerId, out var error))
            return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail(error);

        var sub = await _subscriptionRepository.GetByIdAsync(subId, tenantId, includeHistory: false, ct);
        if (sub == null || sub.CustomerId != customerId)
            return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail("Subscription not found for this renewal link.");

        if (string.Equals(sub.SubscriptionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail("Cancelled subscriptions cannot be renewed.");

        // Prevent duplicate renewal invoice creation if an unpaid renewal invoice is already pending
        if (string.Equals(sub.SubscriptionStatus, "RenewalPending", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(sub.PaymentStatus, "Pending", StringComparison.OrdinalIgnoreCase) &&
            sub.LatestInvoiceId.HasValue &&
            sub.LatestInvoiceId != sub.InvoiceId)
        {
            var pendingInvoice = await _invoiceRepository.GetByIdAsync(sub.LatestInvoiceId.Value, tenantId);
            if (pendingInvoice != null &&
                pendingInvoice.BalanceAmount > 0m &&
                !string.Equals(pendingInvoice.Status, "Cancelled", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(pendingInvoice.Status, "Voided", StringComparison.OrdinalIgnoreCase))
            {
                return ApiResponse<SelfServiceRenewSubscriptionResponse>.Ok(new SelfServiceRenewSubscriptionResponse
                {
                    SubscriptionId = sub.Id,
                    InvoiceId = pendingInvoice.Id,
                    InvoiceNumber = pendingInvoice.InvoiceNumber,
                    TotalAmount = pendingInvoice.TotalAmount,
                    Currency = pendingInvoice.GetCurrency(),
                    PaymentPath = $"/pay/{pendingInvoice.Id}"
                }, "Existing pending renewal invoice retrieved. Proceed to payment.");
            }
        }

        // Validate selected plan strictly against product's active configured plans (prevents price/duration tampering)
        var product = sub.Product ?? await _productRepository.GetByIdAsync(sub.ProductId, tenantId);
        if (product == null)
            return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail("Software product not found.");

        var requestedCycle = NormalizeBillingCycle(request.BillingCycle);
        if (requestedCycle == null || requestedCycle == "Custom")
            return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail("Please select a valid configured billing plan.");

        decimal? validatedPriceOverride = null;
        var activePlans = product.PricingPlans?
            .Where(x => string.Equals(x.Status, "Active", StringComparison.OrdinalIgnoreCase) && x.Price > 0m)
            .ToList() ?? new List<ServicePricingPlan>();

        if (activePlans.Count > 0)
        {
            var matchedPlan = request.ServicePlanId.HasValue
                ? activePlans.FirstOrDefault(p => p.Id == request.ServicePlanId.Value)
                : activePlans.FirstOrDefault(p => string.Equals(NormalizeBillingCycle(p.BillingCycle) ?? p.BillingCycle, requestedCycle, StringComparison.OrdinalIgnoreCase));

            if (matchedPlan == null)
                return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail("Selected billing plan is not available for this software product.");

            requestedCycle = NormalizeBillingCycle(matchedPlan.BillingCycle) ?? matchedPlan.BillingCycle;
            validatedPriceOverride = matchedPlan.Price;
        }
        else if (!string.Equals(requestedCycle, NormalizeBillingCycle(sub.BillingCycle) ?? sub.BillingCycle, StringComparison.OrdinalIgnoreCase))
        {
            return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail("Selected billing plan is not available for this software product.");
        }

        var renewResult = await RenewSubscriptionAsync(
            sub.Id,
            tenantId,
            new RenewSubscriptionRequest
            {
                BillingCycle = requestedCycle,
                DurationDays = null,
                UnitPriceOverride = validatedPriceOverride,
                CreateInvoice = true,
                SendInvoice = true,
                RequireActivationConfirmation = true,
                Notes = "Customer self-service renewal initiated."
            },
            sub.Customer?.Email ?? "CustomerSelfService",
            new[] { "Customer" },
            Array.Empty<string>(),
            ct);

        if (!renewResult.Success || renewResult.Data == null)
            return ApiResponse<SelfServiceRenewSubscriptionResponse>.Fail(renewResult.Message ?? "Unable to create renewal invoice.");

        var invoiceId = renewResult.Data.LatestInvoiceId ?? renewResult.Data.InvoiceId ?? 0;
        var invoice = invoiceId > 0 ? await _invoiceRepository.GetByIdAsync(invoiceId, tenantId) : null;

        return ApiResponse<SelfServiceRenewSubscriptionResponse>.Ok(new SelfServiceRenewSubscriptionResponse
        {
            SubscriptionId = sub.Id,
            InvoiceId = invoiceId,
            InvoiceNumber = invoice?.InvoiceNumber ?? renewResult.Data.LatestInvoiceNumber ?? string.Empty,
            TotalAmount = invoice?.TotalAmount ?? 0m,
            Currency = invoice?.GetCurrency() ?? "INR",
            PaymentPath = invoiceId > 0 ? $"/pay/{invoiceId}" : "/invoices"
        }, "Renewal invoice generated. Proceed to payment.");
    }

    private static int EstimateCycleDays(string cycle, int? customDays) => cycle switch
    {
        "Weekly" => 7,
        "Monthly" => 30,
        "Quarterly" => 90,
        "Half-Yearly" => 180,
        "Yearly" => 365,
        "Custom" => Math.Max(1, customDays ?? 30),
        _ => 30
    };

    private static SoftwareSubscriptionDto MapToDto(SoftwareSubscription s, int expiringWithinDays = 7)
    {
        var now = DateTime.UtcNow;
        var daysRemaining = (int)Math.Ceiling((s.ExpiryDateUtc.Date - now.Date).TotalDays);
        return new SoftwareSubscriptionDto
        {
            Id = s.Id,
            TenantId = s.TenantId,
            SubscriptionCode = s.SubscriptionCode,
            CustomerId = s.CustomerId,
            CustomerName = s.Customer?.Name ?? $"Customer #{s.CustomerId}",
            CustomerEmail = s.Customer?.Email,
            ProductId = s.ProductId,
            SoftwareProductName = s.Product?.Name ?? $"Product #{s.ProductId}",
            ProductCode = s.Product?.ProductCode,
            InvoiceId = s.InvoiceId,
            InvoiceNumber = s.Invoice?.InvoiceNumber,
            LatestInvoiceId = s.LatestInvoiceId,
            LatestInvoiceNumber = s.LatestInvoice?.InvoiceNumber,
            LastPaymentId = s.LastPaymentId,
            StartDateUtc = s.StartDateUtc,
            ExpiryDateUtc = s.ExpiryDateUtc,
            SubscriptionStatus = s.SubscriptionStatus,
            PaymentStatus = s.PaymentStatus,
            AccessStatus = s.AccessStatus,
            ExternalApplicationId = s.ExternalApplicationId,
            ExternalReference = s.ExternalReference,
            AccessConfirmedAtUtc = s.AccessConfirmedAtUtc,
            DeactivatedAtUtc = s.DeactivatedAtUtc,
            AccessNotes = s.AccessNotes,
            BillingCycle = s.BillingCycle,
            DurationDays = s.DurationDays,
            AutoActivateOnPayment = s.AutoActivateOnPayment,
            AutoRenew = s.AutoRenew,
            Notes = s.Notes,
            DaysRemaining = daysRemaining,
            IsExpiringSoon = s.SubscriptionStatus == "Active" && daysRemaining >= 0 && daysRemaining <= expiringWithinDays,
            ActivatedAtUtc = s.ActivatedAtUtc,
            RenewedAtUtc = s.RenewedAtUtc,
            SuspendedAtUtc = s.SuspendedAtUtc,
            CancelledAtUtc = s.CancelledAtUtc,
            ExpiredAtUtc = s.ExpiredAtUtc,
            CreatedAtUtc = s.CreatedAtUtc,
            UpdatedAtUtc = s.UpdatedAtUtc
        };
    }

    private static SoftwareSubscriptionDetailDto MapToDetailDto(SoftwareSubscription s)
    {
        var baseDto = MapToDto(s);
        return new SoftwareSubscriptionDetailDto
        {
            Id = baseDto.Id,
            TenantId = baseDto.TenantId,
            SubscriptionCode = baseDto.SubscriptionCode,
            CustomerId = baseDto.CustomerId,
            CustomerName = baseDto.CustomerName,
            CustomerEmail = baseDto.CustomerEmail,
            ProductId = baseDto.ProductId,
            SoftwareProductName = baseDto.SoftwareProductName,
            ProductCode = baseDto.ProductCode,
            InvoiceId = baseDto.InvoiceId,
            InvoiceNumber = baseDto.InvoiceNumber,
            LatestInvoiceId = baseDto.LatestInvoiceId,
            LatestInvoiceNumber = baseDto.LatestInvoiceNumber,
            LastPaymentId = baseDto.LastPaymentId,
            StartDateUtc = baseDto.StartDateUtc,
            ExpiryDateUtc = baseDto.ExpiryDateUtc,
            SubscriptionStatus = baseDto.SubscriptionStatus,
            PaymentStatus = baseDto.PaymentStatus,
            AccessStatus = baseDto.AccessStatus,
            ExternalApplicationId = baseDto.ExternalApplicationId,
            ExternalReference = baseDto.ExternalReference,
            AccessConfirmedAtUtc = baseDto.AccessConfirmedAtUtc,
            DeactivatedAtUtc = baseDto.DeactivatedAtUtc,
            AccessNotes = baseDto.AccessNotes,
            BillingCycle = baseDto.BillingCycle,
            DurationDays = baseDto.DurationDays,
            AutoActivateOnPayment = baseDto.AutoActivateOnPayment,
            AutoRenew = baseDto.AutoRenew,
            Notes = baseDto.Notes,
            DaysRemaining = baseDto.DaysRemaining,
            IsExpiringSoon = baseDto.IsExpiringSoon,
            ActivatedAtUtc = baseDto.ActivatedAtUtc,
            RenewedAtUtc = baseDto.RenewedAtUtc,
            SuspendedAtUtc = baseDto.SuspendedAtUtc,
            CancelledAtUtc = baseDto.CancelledAtUtc,
            ExpiredAtUtc = baseDto.ExpiredAtUtc,
            CreatedAtUtc = baseDto.CreatedAtUtc,
            UpdatedAtUtc = baseDto.UpdatedAtUtc,
            History = s.History.OrderByDescending(h => h.CreatedAtUtc).Select(h => new SubscriptionHistoryDto
            {
                Id = h.Id,
                SubscriptionId = h.SubscriptionId,
                InvoiceId = h.InvoiceId,
                PaymentId = h.PaymentId,
                Action = h.Action,
                PreviousStatus = h.PreviousStatus,
                NewStatus = h.NewStatus,
                PeriodStartUtc = h.PeriodStartUtc,
                PeriodEndUtc = h.PeriodEndUtc,
                PreviousExpiryDateUtc = h.PreviousExpiryDateUtc,
                NewExpiryDateUtc = h.NewExpiryDateUtc,
                Notes = h.Notes,
                PerformedBy = h.PerformedBy,
                CreatedAtUtc = h.CreatedAtUtc
            }).ToList(),
            TriggerEvents = s.TriggerEvents.OrderByDescending(t => t.EventDateUtc).Select(MapTriggerToDto).ToList()
        };
    }

    private static SubscriptionReminderSettingDto MapSettingToDto(SubscriptionReminderSetting setting)
    {
        return new SubscriptionReminderSettingDto
        {
            TenantId = setting.TenantId,
            RemindersEnabled = setting.RemindersEnabled,
            ReminderDays = setting.GetReminderDays(),
            EmailDeliveryEnabled = setting.EmailDeliveryEnabled,
            WebhookDeliveryEnabled = setting.WebhookDeliveryEnabled,
            ContactEmail = setting.ContactEmail,
            ContactPhone = setting.ContactPhone,
            RenewalInstructions = setting.RenewalInstructions,
            UpdatedAtUtc = setting.UpdatedAtUtc,
            UpdatedBy = setting.UpdatedBy
        };
    }

    private static SubscriptionTriggerEventDto MapTriggerToDto(SubscriptionTriggerEvent t)
    {
        return new SubscriptionTriggerEventDto
        {
            Id = t.Id,
            EventId = t.EventId,
            IdempotencyKey = t.IdempotencyKey,
            EventType = t.EventType,
            SubscriptionId = t.SubscriptionId,
            SubscriptionCode = t.Subscription?.SubscriptionCode,
            CustomerId = t.CustomerId,
            CustomerName = t.Subscription?.Customer?.Name,
            ProductId = t.ProductId,
            InvoiceId = t.InvoiceId,
            SoftwareProductName = t.SoftwareProductName,
            SubscriptionStatus = t.SubscriptionStatus,
            PaymentStatus = t.PaymentStatus,
            EventDateUtc = t.EventDateUtc,
            SubscriptionExpiryDateUtc = t.SubscriptionExpiryDateUtc,
            ReminderDaysBeforeExpiry = t.ReminderDaysBeforeExpiry,
            PayloadJson = t.PayloadJson,
            DeliveryStatus = t.DeliveryStatus,
            EmailDeliveryStatus = t.EmailDeliveryStatus,
            RetryCount = t.RetryCount,
            NextRetryAtUtc = t.NextRetryAtUtc,
            LastError = t.LastError,
            OutboxMessageId = t.OutboxMessageId,
            DeliveredAtUtc = t.DeliveredAtUtc,
            CreatedAtUtc = t.CreatedAtUtc
        };
    }
}
