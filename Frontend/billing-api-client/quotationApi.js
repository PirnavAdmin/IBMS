import { apiClient } from './apiClient.js';
const base = '/api/v1/quotations';
export function unwrap(response) {
  if (response?.success === false || response?.isSuccess === false) throw new Error(response.message || 'Request failed.');
  return response && Object.hasOwn(response, 'data') ? response.data : response;
}
const path = id => {
  if (!Number.isInteger(Number(id)) || Number(id) <= 0) throw new Error('Invalid quotation ID.');
  return `${base}/${Number(id)}`;
};
export function quotationPayload(q) {
  const chargesAmount = Array.isArray(q.charges)
    ? q.charges.reduce((acc, c) => acc + (Number(c.amount) || 0), 0)
    : Number(q.chargesAmount || 0);
  return { customerId: Number(q.customerId), quotationDate: q.quotationDate, validUntil: q.validUntil,
    reference: q.reference || null, notes: q.notes || null, termsAndConditions: q.termsAndConditions || null,
    chargesAmount: chargesAmount,
    ...(q.currencyCode ? { currencyCode: q.currencyCode } : {}),
    ...(q.pricingCurrencyCode ? { pricingCurrencyCode: q.pricingCurrencyCode } : {}),
    ...(q.purchaseRequestId ? { purchaseRequestId: Number(q.purchaseRequestId) } : {}),
    ...(q.id ? { rowVersion: q.rowVersion } : {}),
    items: q.items.map(i => ({ productId: i.productId ? Number(i.productId) : null, description: i.description.trim(),
      quantity: Number(i.quantity), unitPrice: Number(i.unitPrice), discountType: i.discountType === 'percentage' ? 'Percentage' : 'Fixed',
      discountRate: Number(i.discountType === 'percentage' ? i.discountRate || 0 : i.discountAmount || 0),
      taxType: i.taxType, taxRate: Number(i.taxRate || 0), hsnsac: i.hsnSac || null,
      ...(i.billingCycle ? { billingCycle: i.billingCycle } : {}),
      ...(i.servicePlanId ? { servicePlanId: Number(i.servicePlanId) } : {}),
      ...(i.billingCycle === 'Custom' && i.customDurationDays ? { customDurationDays: Number(i.customDurationDays) } : {}) })) };
}
export const normalizeCommunication = row => ({ ...row, date: row.sentAt || row.date, type: row.communicationType || row.type });
export const normalizeAuditLog = row => ({
  ...row,
  id: row.id,
  action: row.action || row.label || '',
  date: row.timestamp || row.date,
  user: row.userName || row.user,
  description: row.changes || row.description || '',
});
export function normalizeQuotation(q) {
  if (!q?.id) throw new Error('Invalid quotation response.');
  return { ...q, customerId: String(q.customerId),
    customer: { id: String(q.customerId), name: q.customerName || '', code: q.customerCode || '', email: q.customerEmail || '', mobile: q.customerPhone || '' },
    quotationDate: q.quotationDate?.slice(0,10) || '', validUntil: q.validUntil?.slice(0,10) || '',
    reference: q.reference || '', notes: q.notes || '', termsAndConditions: q.termsAndConditions || '',
    baseCurrencyCode: q.baseCurrencyCode || 'INR',
    currencyCode: q.currencyCode || 'INR',
    currencySymbol: q.currencySymbol || '₹',
    exchangeRate: Number(q.exchangeRate || 1),
    originalSubtotal: Number(q.originalSubtotal ?? q.subtotal ?? 0),
    convertedSubtotal: Number(q.convertedSubtotal ?? q.subtotal ?? 0),
    originalDiscountAmount: Number(q.originalDiscountAmount ?? q.discountAmount ?? 0),
    convertedDiscountAmount: Number(q.convertedDiscountAmount ?? q.discountAmount ?? 0),
    originalTaxAmount: Number(q.originalTaxAmount ?? q.taxAmount ?? 0),
    convertedTaxAmount: Number(q.convertedTaxAmount ?? q.taxAmount ?? 0),
    originalChargesAmount: Number(q.originalChargesAmount ?? q.chargesAmount ?? 0),
    convertedChargesAmount: Number(q.convertedChargesAmount ?? q.chargesAmount ?? 0),
    originalTotalAmount: Number(q.originalTotalAmount ?? q.totalAmount ?? 0),
    convertedTotalAmount: Number(q.convertedTotalAmount ?? q.totalAmount ?? 0),
    exchangeRateProvider: q.exchangeRateProvider || null,
    exchangeRateTimestamp: q.exchangeRateTimestamp || null,
    invoiceDiscount: {type:'percentage',value:0},
    charges: Number(q.chargesAmount) > 0 ? [{ id: 'charge-1', name: 'Additional Charges', type: 'fixed', amount: Number(q.chargesAmount) }] : [],
    taxableAmount: Number(q.totalAmount || 0) - Number(q.taxAmount || 0) - Number(q.chargesAmount || 0),
    items: (q.items || []).map(i => {
      const discountType = i.discountType?.toLowerCase() || 'percentage';
      const discountRate = Number(i.discountRate || 0);
      const discountAmount = Number(i.discountAmount || 0);
      return {
        ...i,
        productId: i.productId == null ? '' : String(i.productId),
        productName: i.productName || i.description || '',
        productType: i.productType || '',
        description: i.description || '',
        discountType,
        discountRate,
        discountAmount,
        discountAllowed: i.discountAllowed ?? (discountRate > 0 || discountAmount > 0),
        taxType: i.taxType || '',
        taxRate: i.taxRate || 0,
        hsnSac: i.hsnsac || i.hsnSac || '',
        billingCycle: i.billingCycle || '',
        servicePlanId: i.servicePlanId ?? null,
        customDurationDays: i.customDurationDays ?? '',
      };
    }),
    communications: (q.communications || []).map(normalizeCommunication), auditLogs: [] };
}
export function normalizeQuotationProduct(p) {
  const label = p.taxCategory || '';
  const rate = label.match(/(\d+(?:\.\d+)?)\s*%/);
  const type = label.match(/\b(CGST|SGST|IGST|GST|VAT)\b/i)?.[1]?.toUpperCase() || 'Custom Tax';
  const pricingPlans = Array.isArray(p.pricingPlans)
    ? p.pricingPlans
    : (Array.isArray(p.PricingPlans) ? p.PricingPlans : []);
  return { ...p, id: String(p.id), code: p.productCode || '', type: p.type || 'Product', price: p.price ?? 0,
    pricingPlans,
    description: p.description || p.name || '', hsnSac: p.hsnSacCode || p.hsnSac || '',
    taxCategory: type, taxRate: p.taxRate ?? (rate ? Number(rate[1]) : 0) };
}
export async function fetchAllPages(fetchPage) {
  const rows=[];
  for (let pageNumber=1;;pageNumber++) {
    const page=await fetchPage({pageNumber,pageSize:100});
    const items=Array.isArray(page)?page:page?.items;
    if (!Array.isArray(items)) throw new Error('Invalid list response.');
    rows.push(...items);
    if (Array.isArray(page) || !items.length || rows.length>=page.totalCount || pageNumber>=page.totalPages ||
      (page.totalCount == null && page.totalPages == null && items.length<100)) return rows;
  }
}
export const quotationApi = {
  list: async params => unwrap(await apiClient.get(base,{params})),
  get: async id => normalizeQuotation(unwrap(await apiClient.get(path(id)))),
  save: async q => normalizeQuotation(unwrap(await (q.id ? apiClient.put(path(q.id),quotationPayload(q)) : apiClient.post(base,quotationPayload(q))))),
  action: async (id,action,reason) => {
    if (!['send','approve','cancel','convert'].includes(action)) throw new Error('Invalid quotation action.');
    if (action==='cancel' && !reason?.trim()) throw new Error('Cancellation reason is required.');
    return unwrap(await apiClient.post(`${path(id)}/${action}`,action==='cancel'?{reason:reason.trim()}:undefined));
  },
  customerDecision: async (id, action, reason) => {
    const normalized = String(action || '').trim();
    if (!normalized) throw new Error('Decision action is required.');
    if (normalized.toLowerCase().startsWith('declin') && !reason?.trim()) {
      throw new Error('A reason is required when declining a quotation.');
    }
    return unwrap(await apiClient.post(`${path(id)}/customer-decision`, { action: normalized, reason: reason?.trim() || null }));
  },
  communication: async id => unwrap(await apiClient.get(`${path(id)}/communication`)),
  audit: async id => (unwrap(await apiClient.get(`${path(id)}/audit`)) || []).map(normalizeAuditLog),
};
