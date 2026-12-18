# Customer initiated credit note API contract

Base URL comes from the existing frontend API configuration. All routes below use the existing authenticated API client and the `/api/v1/credit-notes` prefix. The backend derives `tenantId` and `customerId` from JWT claims; never send either ID in a request body. Financial values are calculated from invoice snapshots on the server.

## Customer flow

### Find eligible invoices and original invoice lines

Use the existing customer scoped invoice list (`GET /api/v1/invoices`) to let the customer choose an invoice. For each candidate, call:

```http
GET /api/v1/credit-notes/invoices/{invoiceId}/creditable-summary
```

The response is the standard API envelope (`success`, `message`, `data`). `data.items[]` contains `invoiceItemId`, `productId`, `productCode`, `itemType`, `billingCycle`, `serviceDurationDays`, `description`, `originalQuantity`, `previouslyCreditedQuantity`, `remainingEligibleQuantity`, original `unitPrice`, `discountAmount`, `taxType`, `taxRate`, `taxAmount`, `isTaxInclusive`, `totalAmount`, `previouslyCreditedAmount`, and `remainingEligibleAmount`. Show only lines with a positive remaining eligible quantity and amount. Current catalog prices are not used.

### Submit a request

```http
POST /api/v1/credit-notes/customer-requests
Idempotency-Key: <unique key for this submission attempt>
Content-Type: application/json
```

```json
{
  "invoiceId": 481,
  "creditType": "Partial",
  "reasonCategory": "Damaged Product",
  "detailedExplanation": "The delivered monitor arrived damaged",
  "additionalComments": "Outer box was also torn",
  "items": [
    { "invoiceItemId": 2104, "requestedQuantity": 1 }
  ]
}
```

`creditType` is `Full` or `Partial`. A `Full` request must include every remaining eligible invoice line at its remaining quantity. A `Partial` request needs at least one line. Allowed reason categories: `Goods Returned`, `Damaged Product`, `Defective Product`, `Service Not Delivered`, `Service Deficiency`, `Service Cancellation`, `Incorrect Quantity`, `Incorrect Price`, `Duplicate Billing`, `Excess Billing`, `Tax Correction`, `Other`. Explanation must be non-empty, at most 1000 characters, and have at least two words. Quantity must be positive and within the unreserved quantity. Do not send prices, tax, discounts or totals. The API returns `201 Created` with the standard envelope and a `CreditNoteDetailDto` in `data`; its initial status is `PendingApproval`.

Customer credit request attachments are not supported by the current API. Do not send arbitrary file URLs or attachment references; secure upload and access endpoints have not been implemented.

### List, inspect, cancel

```http
GET /api/v1/credit-notes/customer-requests/my?PageNumber=1&PageSize=10&Search=&Status=PendingApproval&StartDate=2026-01-01&EndDate=2026-12-31&SortBy=CreatedAt&SortOrder=desc
GET /api/v1/credit-notes/customer-requests/my/{id}
POST /api/v1/credit-notes/customer-requests/my/{id}/cancel
```

Cancellation body: `{ "reason": "Submitted with the wrong quantity" }`. Only the owning customer can read/cancel, and cancellation is limited to pending requests. `GET` list data uses the existing paged shape: `{ "items": [], "totalCount": 0, "pageNumber": 1, "pageSize": 10, "totalPages": 0 }` inside `data`. Detail `data` includes request number, customer and invoice data, reason in `reason`, customer explanation in `notes`, additional comments, selected lines, totals and tax split, request timeline, decision metadata, linked credit note status and refund history.

## Tenant review flow

Tenant endpoints require an existing tenant credit note role or permission and are scoped to the tenant from the authenticated claim.

```http
GET /api/v1/credit-notes/customer-requests?PageNumber=1&PageSize=10&Search=&CustomerId=123&InvoiceNumber=INV-100&Status=PendingApproval&StartDate=2026-01-01&EndDate=2026-12-31&SortBy=CreatedAt&SortOrder=desc
GET /api/v1/credit-notes/customer-requests/{id}
POST /api/v1/credit-notes/customer-requests/{id}/approve
POST /api/v1/credit-notes/customer-requests/{id}/reject
GET /api/v1/credit-notes/customer-requests/summary
```

Approval body: `{ "approvalRemarks": "Return verified" }` (or an empty object). Rejection body: `{ "rejectionReason": "The invoice shows successful delivery", "additionalRemarks": "Contact support if you have more evidence" }`. Rejection reason is required, 5 to 500 characters. Decisions only apply to pending customer requests. Approval only moves the existing CreditNote record to `Approved`; tenant staff must then use the existing credit note issuance flow. Approval does not issue a note or trigger a refund. Rejection/cancellation release the request's reserved line quantities. Tenant detail uses the same detail DTO and includes customer contact information and invoice balances.

## Response states and errors

Status values: `PendingApproval`, `Approved`, `Rejected`, `Issued`, `PartiallyRefunded`, `Refunded`, `Cancelled`. Rejected requests cannot be issued. A pending request reserves its quantities and amount; approved requests keep those reservations through issuance. Existing issued credit notes and refund endpoints remain responsible for ledger changes.

The API uses the existing `{ "success": true|false, "message": "...", "data": ... }` envelope. Expect `400` for validation/business rule errors, `401` for missing/invalid login, `403` for role/tenant/customer claim failures, and `404` for a resource outside the scoped tenant/customer. Some existing service failures currently map to `400` rather than `409`; frontend should display `message` and refresh the request/invoice state after failed transitions. A missing idempotency key is permitted, but the frontend should supply a stable unique key per user submission and reuse it for retries.

## Integration notes

- The existing Credit Notes UI/API wrapper currently implements tenant credit note operations only. Add separate customer request methods and page flows rather than routing a customer request through the normal `POST /api/v1/credit-notes` draft endpoint.
- Customer UI needs invoice selection, invoice line selection/quantity input, mandatory category and explanation, confirmation of backend calculated estimate, and a `My Requests` list/detail/cancel flow.
- Tenant UI needs a customer request list, detail with original and requested quantities/calculations, approval remarks and rejection reason forms, and a link into the existing issuance flow after approval.
- Treat all displayed amounts as server-calculated estimates until the returned request detail is received. Never compute or submit authoritative money values in the browser.
- Customer and tenant request lifecycle notifications use existing in-app notifications. The API does not expose a dedicated notification-preferences contract for this feature.
