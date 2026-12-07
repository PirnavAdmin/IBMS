export const PROFESSIONAL_FONTS = [
  { value: 'Segoe UI', label: 'Segoe UI (Clean Sans)', css: '"Segoe UI", system-ui, -apple-system, Arial, sans-serif' },
  { value: 'Arial', label: 'Arial (Universal Classic)', css: 'Arial, Helvetica, sans-serif' },
  { value: 'Calibri', label: 'Calibri (Modern Business)', css: 'Calibri, "Segoe UI", Arial, sans-serif' },
  { value: 'Georgia', label: 'Georgia (Editorial Serif)', css: 'Georgia, "Times New Roman", serif' },
  { value: 'Times New Roman', label: 'Times New Roman (Traditional)', css: '"Times New Roman", Times, serif' },
  { value: 'Verdana', label: 'Verdana (High Readability)', css: 'Verdana, Geneva, sans-serif' },
];

export const HEADER_LAYOUT_OPTIONS = [
  { value: 'split', label: 'Split Header (Company Left, Title Right)' },
  { value: 'banner', label: 'Branded Banner Header (Soft Tinted Band)' },
  { value: 'centered', label: 'Centered Identity Header' },
];

export const GALLERY_LAYOUT_DESIGNS = [
  { value: 'GalleryStandard', label: 'Standard Clean' },
  { value: 'GalleryProfessional', label: 'Professional Accent' },
  { value: 'GalleryCompact', label: 'Compact Density' },
  { value: 'GalleryCorner', label: 'Corner Badge' },
  { value: 'GallerySidebar', label: 'Executive Sidebar' },
  { value: 'WaveClean', label: 'Wave Top Stripe' },
];

export function fontCssFor(fontFamily) {
  const matched = PROFESSIONAL_FONTS.find(
    (f) => f.value.toLowerCase() === String(fontFamily || '').trim().toLowerCase()
  );
  return (matched || PROFESSIONAL_FONTS[0]).css;
}

export function validateBrandingImageFile(file) {
  if (!file) return 'No file selected.';
  const validMime = ['image/png', 'image/jpeg', 'image/webp', 'image/svg+xml'].includes(file.type);
  const validExt = /\.(png|jpe?g|webp|svg)$/i.test(file.name || '');
  if (!validMime && !validExt) {
    return 'Supported formats: PNG, JPG, JPEG, WebP, and SVG.';
  }
  if (file.size > 2 * 1024 * 1024) {
    return 'Image size exceeds the 2 MB limit.';
  }
  return '';
}

export function resolveGalleryDesignKey(config = {}) {
  const raw = String(config.templateDesign || '').trim();
  if (raw) return raw;
  const style = String(config.style || '').trim().toLowerCase();
  if (style === 'professional') return 'GalleryProfessional';
  if (style === 'compact') return 'GalleryCompact';
  return 'GalleryStandard';
}

export function isCustomizableGalleryConfig(config = {}) {
  if (!config || config.isProtectedDefault) return false;
  if (config.usePirnavStandardLayout || config.usePirnavSidebarLayout) return false;
  const design = String(config.templateDesign || '').trim();
  return design.startsWith('Gallery') || design === 'WaveClean' || design === 'CustomUploaded';
}

export function quotationSnapshotFromQuotation(quotation) {
  if (!quotation) return null;
  const customer = quotation.customer || {};
  const billingParts = [
    customer.billingAddress,
    customer.address,
    customer.city,
    customer.state,
    customer.postalCode,
    customer.country,
  ].filter(Boolean);
  const billingAddress = billingParts.join(', ');
  const curr = quotation.currency || customer.currency || 'INR';
  const symbol = curr === 'USD' ? '$' : curr === 'EUR' ? '€' : curr === 'GBP' ? '£' : '₹';

  return {
    invoiceId: quotation.id,
    invoiceNumber: quotation.quoteNumber || `QT-${quotation.id}`,
    issueDate: quotation.quotationDate,
    dueDate: quotation.validUntil || quotation.quotationDate,
    status: quotation.status || 'Sent',
    currency: curr,
    currencySymbol: symbol,
    documentType: 'Quotation',
    includePayOnlineLink: false,
    reference: quotation.reference || null,
    notes: quotation.notes || null,
    termsAndConditions: quotation.termsAndConditions || null,
    customer: {
      customerId: quotation.customerId || customer.id || 0,
      customerName: customer.name || quotation.customerName || 'Customer',
      customerCode: customer.customerCode || null,
      email: customer.email || quotation.customerEmail || null,
      phone: customer.phone || customer.mobile || quotation.customerPhone || null,
      taxId: customer.taxId || customer.taxInfo || quotation.customerGstin || null,
      billingAddress,
    },
    items: (quotation.items || []).map((item, idx) => ({
      itemId: item.id || idx + 1,
      itemName: item.productName || item.description || 'Item',
      description: item.description || null,
      hsnSacCode: item.hsnsac || item.hsnSac || null,
      quantity: Number(item.quantity) || 0,
      unit: item.unit || 'Unit',
      unitPrice: Number(item.unitPrice) || 0,
      discountAmount: Number(item.discountAmount) || 0,
      taxRatePercent: Number(item.taxRate) || 0,
      taxRate: Number(item.taxRate) || 0,
      taxAmount: Number(item.taxAmount) || 0,
      lineTotal: Number(item.totalAmount) || 0,
      totalAmount: Number(item.totalAmount) || 0,
    })),
    subtotal: Number(quotation.subtotal) || 0,
    discountAmount: Number(quotation.discountAmount) || 0,
    totalDiscount: Number(quotation.discountAmount) || 0,
    taxAmount: Number(quotation.taxAmount) || 0,
    totalTax: Number(quotation.taxAmount) || 0,
    chargesAmount: Number(quotation.chargesAmount) || 0,
    totalAdditionalCharges: Number(quotation.chargesAmount) || 0,
    totalAmount: Number(quotation.totalAmount) || 0,
    grandTotal: Number(quotation.totalAmount) || 0,
    paidAmount: 0,
    amountPaid: 0,
    balanceAmount: Number(quotation.totalAmount) || 0,
    balanceDue: Number(quotation.totalAmount) || 0,
    additionalCharges: Number(quotation.chargesAmount) > 0
      ? [{ chargeName: 'Additional Charges', amount: Number(quotation.chargesAmount) }]
      : [],
  };
}
