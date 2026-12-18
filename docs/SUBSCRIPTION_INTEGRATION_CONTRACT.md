# IBMS Software Subscription Integration Contract (Developer Guide)

This document defines the event, webhook, and API contract between **IBMS** (Invoice & Billing Management System) and external software products (such as EMS, CRM, Inventory, Payroll, etc.) for a future integration phase.

---

## 1. Lifecycle Statuses & Responsibilities

| Status | Meaning | IBMS Responsibility | External Software Responsibility |
|---|---|---|---|
| `PendingPayment` | Subscription created; invoice not yet paid in full. | Issues invoice and awaits payment. | Do not provision or grant access. |
| `ReadyForActivation` | Qualifying full payment received by IBMS. | Emits `PaymentReceived` & `ReadyForActivation` events. | Provision tenant/account in external product, then call IBMS activation confirmation API. |
| `Active` | Activation confirmed (or `AutoActivateOnPayment = true`). | Emits `SubscriptionActivated`; schedules expiry reminders & expiry check. | Allow normal customer access until `SubscriptionExpiryDateUtc`. |
| `Expired` | `ExpiryDateUtc <= DateTime.UtcNow` reached. | Transitions status to `Expired`, emits `SubscriptionExpired` (IBMS tenant remains active). | Block/restrict access to the external software product and direct user to renew in IBMS. |
| `Suspended` | Administratively suspended in IBMS. | Emits `SubscriptionSuspended`. | Temporarily block access until reactivated/renewed. |
| `Cancelled` | Permanently cancelled in IBMS. | Emits `SubscriptionCancelled`. | Revoke access and prevent renewal. |

> **Important Distinction:**
> - `ReadyForActivation` means IBMS has received qualifying payment and the subscription is ready for provisioning.
> - `SubscriptionActivated` means activation has been confirmed by the external software or an authorized IBMS operator.
> - `SubscriptionExpired` means the IBMS subscription period has ended.

---

## 2. Trigger Events & Outbox Webhook Mapping

All 8 subscription lifecycle events are persisted in `subscription_trigger_events` and published through the IBMS Outbox (`OutboxMessages`) for webhook delivery:

| Internal `EventType` | Outbox / Webhook `event` | When Emitted |
|---|---|---|
| `PaymentReceived` | `subscription.payment_received` | Full qualifying payment received for subscription/renewal invoice |
| `ReadyForActivation` | `subscription.ready_for_activation` | Payment received and external/admin activation confirmation required |
| `SubscriptionActivated` | `subscription.subscription_activated` | Activation confirmed via `POST /api/v1/subscriptions/{id}/activate` (or auto-activate) |
| `SubscriptionExpiryReminder` | `subscription.subscription_expiry_reminder` | Scheduled job matches configured `ReminderDays` (e.g., 3, 2, 1 or 7, 5, 3, 1 days before expiry) |
| `SubscriptionExpired` | `subscription.subscription_expired` | UTC expiry boundary (`ExpiryDateUtc <= UtcNow`) reached |
| `SubscriptionRenewed` | `subscription.subscription_renewed` | Renewal invoice paid in full and `ExpiryDateUtc` extended |
| `SubscriptionSuspended` | `subscription.subscription_suspended` | Subscription suspended by authorized operator |
| `SubscriptionCancelled` | `subscription.subscription_cancelled` | Subscription cancelled by authorized operator |

### Event Payload Structure

```json
{
  "EventId": "8f1d4e6a9c2b4f7ea123456789abcdef",
  "EventType": "ReadyForActivation",
  "SubscriptionId": 42,
  "SubscriptionCode": "SUB-2026-0042",
  "CustomerId": 10,
  "CustomerName": "Acme Corp",
  "CustomerEmail": "billing@acme.test",
  "ProductId": 20,
  "InvoiceId": 301,
  "SoftwareProductName": "EMS Pro",
  "BillingCycle": "Monthly",
  "SubscriptionStatus": "ReadyForActivation",
  "PaymentStatus": "Paid",
  "EventDateUtc": "2026-12-17T09:15:00Z",
  "SubscriptionExpiryDateUtc": "2027-01-17T09:15:00Z",
  "ReminderDaysBeforeExpiry": null
}
```

---

## 3. Authentication & Webhook Signature Verification

- **Webhook Delivery:**
  - External consumers register a webhook endpoint under **IBMS → Webhooks** subscribing to `subscription.*` events.
  - Each webhook HTTP POST includes `X-Webhook-Signature` (HMAC-SHA256 hex digest of the raw request body using the webhook's configured secret) and `X-Webhook-Event` / `X-Webhook-EventId` headers.
  - Consumers **must** verify the HMAC-SHA256 signature in constant time before processing any payload.
- **API Authentication:**
  - Calling IBMS APIs (such as confirming activation) requires a valid JWT Bearer token (`Authorization: Bearer <token>`) with role `TenantAdmin`, `SuperAdmin`, `Admin`, or `BillingManager` scoped to the matching `TenantId`.

---

## 4. Idempotency, Retries & Delivery Tracking

- **Idempotency:**
  - Every `SubscriptionTriggerEvent` carries a unique `EventId` and database-enforced `(TenantId, IdempotencyKey)` constraint (e.g., `sub:42:inv:301:PaymentReceived`, `sub:42:exp:20270117:rem:3`, `sub:42:exp:20270117:expired`).
  - External consumers **must** store processed `EventId` values and handle duplicate deliveries idempotently.
- **Retries & Dead-Letter:**
  - Trigger dispatch tracks `DeliveryStatus` (`Pending`, `Delivered`, `Failed`, `DeadLetter`) and `EmailDeliveryStatus` (`Pending`, `Sent`, `Failed`, `Skipped`) independently.
  - Failed deliveries use exponential backoff (`2^retryCount * 5` minutes) up to 5 attempts before transitioning to `DeadLetter`.
  - Authorized administrators can inspect and manually retry failed/dead-lettered events via `GET /api/v1/subscriptions/triggers` and `POST /api/v1/subscriptions/triggers/{triggerEventId}/retry`.
- **Claim Leasing:**
  - Background retry workers acquire atomic 2-minute leases (`LockedByInstance`, `LockedUntilUtc`) so concurrent worker instances never process the same trigger simultaneously.

---

## 5. Activation Confirmation & Status APIs

- **Confirm Activation:**
  - `POST /api/v1/subscriptions/{id}/activate`
  - Body: `{ "reason": "External software tenant provisioned" }`
  - Precondition: `PaymentStatus == "Paid"` and status is not `Cancelled`.
  - Effect: Transitions `SubscriptionStatus` to `Active`, sets `ActivatedAtUtc`, appends `SubscriptionHistory`, and emits `SubscriptionActivated`.
- **Query Subscription Status:**
  - `GET /api/v1/subscriptions/{id}` returns current `subscriptionStatus`, `paymentStatus`, `startDateUtc`, `expiryDateUtc`, `history`, and `triggerEvents`.
