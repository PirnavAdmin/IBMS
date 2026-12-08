import { safeCustomerMessage } from "../../../../../billing-contracts/customer.contracts.js";

export const customerCapabilities = {
  search: true,
  customerType: true,
  taxId: true,
  taxRegistration: true,
  outstanding: true,
  sorting: true,
};

const object = (value) =>
  value !== null && typeof value === "object" && !Array.isArray(value)
    ? value
    : {};
const string = (value) => (typeof value === "string" ? value : "");
const amount = (value) =>
  value !== null &&
  value !== undefined &&
  value !== "" &&
  Number.isFinite(Number(value))
    ? Number(value)
    : null;

export function unwrapCustomerResponse(response) {
  const envelope = object(response);
  if (envelope.success === false || envelope.isSuccess === false)
    throw new Error(
      safeCustomerMessage(envelope.message) ||
        "The customer request was rejected."
    );
  return Object.keys(object(envelope.data)).length
    ? object(envelope.data)
    : envelope;
}

export function customerQuery(params) {
  if (
    !Number.isInteger(params.page) ||
    params.page < 1 ||
    ![5, 10, 20, 50].includes(params.pageSize)
  )
    throw new Error("Invalid customer page or page size.");
  if (params.status && !["active", "inactive"].includes(params.status))
    throw new Error("Invalid customer status filter.");
  if (
    params.customerType &&
    !["Business", "Individual", "Organization"].includes(params.customerType)
  )
    throw new Error("Invalid customer type filter.");
  if (
    params.taxRegistration &&
    !["Registered", "Unregistered"].includes(params.taxRegistration)
  )
    throw new Error("Invalid tax registration filter.");
  if (
    params.outstanding &&
    !["Has Outstanding", "No Outstanding"].includes(params.outstanding)
  )
    throw new Error("Invalid outstanding filter.");
  let sortBy = params.sortBy === "customerCode" ? "code" : params.sortBy;
  if (sortBy === "id") {
    sortBy = "createdAt";
  }
  if (
    sortBy &&
    ![
      "createdAt",
      "name",
      "email",
      "companyName",
      "code",
      "updatedAt",
    ].includes(sortBy)
  )
    throw new Error(
      "Invalid customer sort field. Reset filters to load customers."
    );
  if (params.sortOrder && !["asc", "desc"].includes(params.sortOrder))
    throw new Error("Invalid customer sort direction.");
  return {
    pageNumber: params.page,
    pageSize: params.pageSize,
    status:
      params.status === "active"
        ? "Active"
        : params.status === "inactive"
        ? "Inactive"
        : "All",
    ...(params.search?.trim() ? { search: params.search.trim() } : {}),
    ...(params.customerType ? { customerType: params.customerType } : {}),
    ...(params.taxId?.trim() ? { taxId: params.taxId.trim() } : {}),
    ...(params.taxRegistration
      ? { taxRegistration: params.taxRegistration }
      : {}),
    ...(params.outstanding ? { outstanding: params.outstanding } : {}),
    ...(sortBy ? { sortBy, sortOrder: params.sortOrder || "desc" } : {}),
  };
}

/** Swagger omits response schemas. These defensive mappings require authenticated verification. */
export function mapCustomer(response) {
  const data = unwrapCustomerResponse(response);
  const row = Object.keys(object(data.customer)).length
    ? object(data.customer)
    : Object.keys(object(data.profile)).length
    ? object(data.profile)
    : data;
  const id = row.id ?? row.customerId;
  if (
    id === undefined ||
    id === null ||
    !/^\d+$/.test(String(id)) ||
    Number(id) < 1
  )
    throw new Error(
      "Customer API response is missing a valid numeric id/customerId. Confirm the backend response contract."
    );
  const tax = string(row.taxId);
  const gst = /^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$/i.test(tax);
  const status = string(row.status).toLowerCase();
  const pan = gst && tax.length === 15 ? tax.substring(2, 12) : (/^[A-Z]{5}[0-9]{4}[A-Z]$/i.test(tax) ? tax : (tax.length >= 10 ? tax.substring(0, 10) : ""));
  return {
    id: String(id),
    customerCode: string(row.customerCode),
    name: string(row.name),
    companyName: string(row.companyName),
    email: string(row.email),
    mobile: string(row.phone),
    taxId: tax,
    identityDocumentName: string(row.identityDocumentName),
    identityDocumentContentType: string(row.identityDocumentContentType),
    identityDocumentSizeBytes: amount(row.identityDocumentSizeBytes),
    identityDocumentCountry: string(row.identityDocumentCountry),
    gstin: gst ? tax : "",
    pan: pan,
    customerType: ["individual", "business", "organization"].includes(
      string(row.customerType).toLowerCase()
    )
      ? row.customerType.toLowerCase()
      : "",
    currency: string(row.currency ?? object(data.financialSummary).currency),
    outstandingBalance: amount(
      object(data.financialSummary).outstandingBalance ?? row.outstandingBalance
    ),
    creditLimit: amount(row.creditLimit),
    paymentTerms: string(row.paymentTerms),
    status:
      typeof row.isActive === "boolean"
        ? row.isActive
          ? "active"
          : "inactive"
        : status === "active" || status === "inactive"
        ? status
        : "unknown",
    createdAt: string(row.createdAt),
    notes: string(row.notes),
    backend: {
      ...row,
      ...(Array.isArray(data.addresses) ? { addresses: data.addresses } : {}),
    },
  };
}

export function mapCustomerPage(response, params) {
  const data = unwrapCustomerResponse(response);
  if (
    !Array.isArray(data.items) ||
    !Number.isInteger(data.totalCount) ||
    data.totalCount < 0
  ) {
    throw new Error(
      "Customer API must return items and totalCount (optionally inside data). Its Swagger does not define a response schema; confirm the authenticated response."
    );
  }
  const page = data.pageNumber ?? params.page;
  const pageSize = data.pageSize ?? params.pageSize;
  if (
    !Number.isInteger(page) ||
    page < 1 ||
    !Number.isInteger(pageSize) ||
    pageSize < 1
  )
    throw new Error("Customer API returned invalid pagination metadata.");
  return {
    items: data.items.map(mapCustomer),
    page,
    pageSize,
    totalCount: data.totalCount,
    totalPages: Math.max(1, Math.ceil(data.totalCount / pageSize)),
  };
}

const preserved = [
  "customerCode",
  "address",
  "city",
  "state",
  "postalCode",
  "country",
  "website",
  "addresses",
  "rowVersion",
  "status",
  "isActive",
];
export function customerPayload(values, existing) {
  const payload = {};
  if (existing)
    preserved.forEach((key) => {
      if (existing.backend[key] !== undefined)
        payload[key] = existing.backend[key];
    });
  for (const key of [
    "name",
    "companyName",
    "email",
    "notes",
    "currency",
    "paymentTerms",
  ]) {
    const value = values[key] ?? existing?.[key];
    if (value !== undefined) payload[key] = value;
  }
  if (values.mobile !== undefined) payload.phone = values.mobile;
  else if (existing) payload.phone = existing.mobile;
  if (values.gstin !== undefined || values.pan !== undefined || values.taxId !== undefined)
    payload.taxId = (values.gstin || values.pan || values.taxId || null)?.trim() || null;
  else if (existing) payload.taxId = (existing.gstin || existing.pan || existing.taxId || null)?.trim() || null;
  if (values.billingAddress) {
    const billing = values.billingAddress;
    const shipping = values.isShippingSameAsBilling ? billing : values.shippingAddress;
    payload.country = billing.country || null;
    payload.address = [billing.street, billing.addressLine2].filter(Boolean).join(', ') || null;
    payload.city = billing.city || null;
    payload.state = billing.state || null;
    payload.postalCode = billing.postalCode || null;
    payload.addresses = [
      { addressType: 'Billing', addressLine1: billing.street || '', addressLine2: billing.addressLine2 || null, city: billing.city || '', state: billing.state || null, postalCode: billing.postalCode || null, country: billing.country || '', isDefault: true },
      ...(shipping ? [{ addressType: 'Shipping', addressLine1: shipping.street || '', addressLine2: shipping.addressLine2 || null, city: shipping.city || '', state: shipping.state || null, postalCode: shipping.postalCode || null, country: shipping.country || '', isDefault: false }] : []),
    ];
  }
  return payload;
}
