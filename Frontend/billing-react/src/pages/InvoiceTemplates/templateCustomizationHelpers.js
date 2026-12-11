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

export function quotationSnapshotFromQuotation(quotation, tenantProfile = null) {
  if (!quotation) return null;
  const customer = quotation.customer || {};
  const billingParts = [
    quotation.billingAddress,
    customer.billingAddress,
    quotation.customerAddress,
    customer.address,
    customer.city,
    customer.state,
    customer.postalCode,
    customer.country,
  ].filter(Boolean);
  const billingAddress = Array.from(new Set(billingParts)).join(', ');
  const curr = quotation.currencyCode || quotation.currency || customer.currency || 'INR';
  const symbol = curr === 'USD' ? '$' : curr === 'EUR' ? '€' : curr === 'GBP' ? '£' : '₹';

  return {
    invoiceId: quotation.id,
    invoiceNumber: quotation.quoteNumber || `QT-${quotation.id}`,
    issueDate: quotation.quotationDate,
    dueDate: quotation.validUntil || quotation.quotationDate,
    status: quotation.status || 'Sent',
    currency: curr,
    baseCurrencyCode: quotation.baseCurrencyCode || 'INR',
    exchangeRate: quotation.exchangeRate || 1,
    currencySymbol: symbol,
    documentType: 'Quotation',
    includePayOnlineLink: false,
    reference: quotation.reference || null,
    notes: quotation.notes || null,
    termsAndConditions: quotation.termsAndConditions || null,
    companyName: tenantProfile?.name || quotation.companyName || null,
    companyDetails: tenantProfile ? {
      companyName: tenantProfile.name || '',
      addressLine1: tenantProfile.address || '',
      email: tenantProfile.companyEmail || '',
      phone: tenantProfile.phone || '',
      taxId: tenantProfile.taxId || '',
      website: tenantProfile.website || '',
    } : null,
    customer: {
      customerId: quotation.customerId || customer.id || 0,
      customerName: customer.name || quotation.customerName || 'Customer',
      customerCode: customer.customerCode || quotation.customerCode || null,
      email: customer.email || quotation.customerEmail || null,
      phone: customer.phone || customer.mobile || quotation.customerPhone || null,
      taxId: customer.taxId || customer.taxInfo || quotation.customerGstin || null,
      billingAddress,
    },
    items: (quotation.items || []).map((item, idx) => ({
      itemId: item.id || idx + 1,
      itemName: item.productName || item.description || 'Item',
      description: item.description || null,
      billingCycle: item.billingCycle || null,
      customDurationDays: item.customDurationDays || null,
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

const TEMPLATE_STYLES = ['Standard', 'Professional', 'Compact'];

export const DEFAULT_TEMPLATE_SECTIONS = {
  invoiceNumber: true,
  invoiceDate: true,
  dueDate: true,
  customer: true,
  items: true,
  quantity: true,
  unitPrice: true,
  discount: true,
  tax: true,
  lineTotals: true,
  totals: true,
};

export const EMPTY_TEMPLATE_CONFIG = {
  name: '',
  style: 'Standard',
  description: '',
  company: '',
  address: '',
  city: '',
  state: '',
  postalCode: '',
  country: 'India',
  email: '',
  phone: '',
  website: '',
  registration: '',
  primary: '#6B2E0C',
  secondary: '#F7EDE5',
  accent: '#D97706',
  fontFamily: 'Segoe UI',
  headerLayout: 'split',
  showCompanyTaxId: true,
  showBankDetails: true,
  showTermsAndConditions: true,
  authorizedSignatureUrl: '',
  authorizedSignatureName: '',
  showAuthorizedSignature: true,
  header: '',
  footer: 'Thank you for choosing us! This is a system-generated invoice and does not require a physical signature.',
  paymentMethod: '',
  payment: '',
  accountHolderName: '',
  bankName: '',
  accountNumber: '',
  ifscCode: '',
  branch: '',
  upiId: '',
  netBankingEnabled: true,
  netBankingProvider: 'Razorpay NetBanking',
  netBankingBanks: '',
  netBankingInstructions: 'Select your bank at checkout and authorize via Retail or Corporate NetBanking OTP.',
  paymentProvider: '',
  providerName: '',
  securePaymentLink: '',
  cardPaymentInstructions: '',
  paymentDetails: '',
  terms: '1. Payment should be made against this invoice as per the agreed payment terms.\n2. Please mention the invoice number in all payment references.\n3. Any billing discrepancy should be reported within 7 days from the invoice date.\n4. Services are subject to the agreed scope and commercial terms.',
  logoName: '',
  logoUrl: '',
  logoPosition: 'right',
  logoWidth: 132,
  showLogo: true,
  usePirnavStandardLayout: false,
  usePirnavSidebarLayout: false,
  isProtectedDefault: false,
  templateDesign: 'GalleryStandard',
  sections: DEFAULT_TEMPLATE_SECTIONS,
};

const PAYMENT_DETAIL_LINE_PREFIXES = [
  'Payment method: ',
  'Branch: ',
  'Payment provider: ',
  'Secure payment link: ',
  'Card payment instructions: ',
  'Internet Banking: ',
  'Supported Banks: ',
  'NetBanking Banks: ',
  'NetBanking instructions: ',
  'Card Gateway: ',
  'Card instructions: ',
];

export function configFromTemplateVersion(version = {}, meta = {}) {
  const branding = version?.branding || version?.Branding || {};
  const company = version?.companyDetails || version?.CompanyDetails || {};
  const layout = version?.layout || version?.Layout || {};
  const payment = version?.paymentInstructions || version?.PaymentInstructions || {};
  const terms = version?.terms || version?.Terms || {};
  const storedDetails = String(payment.bankDetails || payment.BankDetails || '').split('\n');
  const storedMethod = storedDetails.find((line) => line.startsWith('Payment method: '))?.replace('Payment method: ', '');
  const branch = storedDetails.find((line) => line.startsWith('Branch: '))?.replace('Branch: ', '') || '';
  const storedProvider = storedDetails.find((line) => line.startsWith('Payment provider: '))?.replace('Payment provider: ', '') || '';
  const paymentProvider = ['Razorpay', 'Stripe'].includes(storedProvider) ? storedProvider : storedProvider ? 'Other' : '';
  const providerName = paymentProvider === 'Other' ? storedProvider : '';
  const securePaymentLink = storedDetails.find((line) => line.startsWith('Secure payment link: '))?.replace('Secure payment link: ', '') || '';
  const cardPaymentInstructions = payment.cardPaymentInstructions || payment.CardPaymentInstructions || storedDetails.find((line) => line.startsWith('Card payment instructions: '))?.replace('Card payment instructions: ', '') || '';
  const netBankingEnabled = (payment.netBankingEnabled ?? payment.NetBankingEnabled) !== false;
  const netBankingProvider = payment.netBankingProvider || payment.NetBankingProvider || 'Razorpay NetBanking';
  const rawNetBankingBanks = payment.netBankingBanks || payment.NetBankingBanks || '';
  const netBankingBanks = rawNetBankingBanks.trim() === 'HDFC Bank, ICICI Bank, State Bank of India, Axis Bank, Kotak Mahindra Bank, Union Bank of India' ? '' : rawNetBankingBanks;
  const netBankingInstructions = payment.netBankingInstructions || payment.NetBankingInstructions || 'Select your bank at checkout and authorize via Retail or Corporate NetBanking OTP.';
  const bankName = payment.bankName || payment.BankName || '';
  const accountNumber = payment.accountNumber || payment.AccountNumber || '';
  const upiId = payment.upiId || payment.UpiId || '';
  const paymentMethod = storedMethod || (upiId && !bankName && !accountNumber ? 'UPI' : bankName || accountNumber ? 'Bank Transfer' : '');
  const paymentDetails = storedDetails.filter((line) => !PAYMENT_DETAIL_LINE_PREFIXES.some((prefix) => line.startsWith(prefix))).join('\n');
  const templateName = meta.name || meta.Name || '';
  const detectedDesign = layout.templateDesign || layout.TemplateDesign || (templateName.toLowerCase().includes('wave') ? 'WaveClean' : templateName.includes('Template 4') ? 'Corner' : 'Standard');
  const createdByValue = String(meta.createdBy ?? meta.CreatedBy ?? '').trim();
  const isSystemProtectedFallback = (!createdByValue || createdByValue === 'SystemSeed' || createdByValue === 'System')
    && ['pirnav standard invoice', 'standard corporate'].includes(templateName.trim().toLowerCase());
  const rawStyle = meta.style ?? meta.Style;

  return {
    ...EMPTY_TEMPLATE_CONFIG,
    name: templateName,
    description: meta.description || meta.Description || '',
    style: typeof rawStyle === 'number' ? (TEMPLATE_STYLES[rawStyle - 1] || 'Standard') : (rawStyle || 'Standard'),
    company: company.companyName || company.CompanyName || company.company || '',
    address: company.addressLine1 || company.AddressLine1 || company.address || '',
    city: company.city || company.City || '',
    state: company.state || company.State || '',
    postalCode: company.postalCode || company.PostalCode || '',
    country: company.country || company.Country || '',
    email: company.email || company.Email || '',
    phone: company.phone || company.Phone || '',
    website: company.website || company.Website || '',
    registration: company.taxId || company.TaxId || company.registrationNumber || company.RegistrationNumber || company.registration || '',
    primary: branding.primaryColor || branding.PrimaryColor || branding.primary || EMPTY_TEMPLATE_CONFIG.primary,
    secondary: branding.secondaryColor || branding.SecondaryColor || branding.secondary || EMPTY_TEMPLATE_CONFIG.secondary,
    accent: branding.accentColor || branding.AccentColor || EMPTY_TEMPLATE_CONFIG.accent,
    fontFamily: branding.fontFamily || branding.FontFamily || EMPTY_TEMPLATE_CONFIG.fontFamily,
    logoName: branding.logoName || branding.LogoName || '',
    logoUrl: branding.logoUrl || branding.LogoUrl || '',
    logoPosition: branding.logoPosition || branding.LogoPosition || 'left',
    logoWidth: branding.logoWidth || branding.LogoWidth || 96,
    authorizedSignatureUrl: branding.authorizedSignatureUrl || branding.AuthorizedSignatureUrl || '',
    authorizedSignatureName: branding.authorizedSignatureName || branding.AuthorizedSignatureName || '',
    showAuthorizedSignature: (branding.showAuthorizedSignature ?? branding.ShowAuthorizedSignature) !== false,
    headerLayout: layout.headerLayout || layout.HeaderLayout || 'split',
    showCompanyTaxId: (layout.showCompanyTaxId ?? layout.ShowCompanyTaxId) !== false,
    showBankDetails: (layout.showBankDetails ?? layout.ShowBankDetails) !== false,
    showTermsAndConditions: (layout.showTermsAndConditions ?? layout.ShowTermsAndConditions) !== false,
    header: terms.headerText || terms.HeaderText || terms.header || '',
    footer: terms.footerNote || terms.FooterNote || terms.footer || '',
    paymentMethod,
    payment: payment.paymentNotes || payment.PaymentNotes || payment.payment || '',
    accountHolderName: payment.accountHolderName || payment.AccountHolderName || '',
    bankName,
    accountNumber,
    ifscCode: payment.ifscCode || payment.IfscCode || '',
    branch,
    upiId,
    netBankingEnabled,
    netBankingProvider,
    netBankingBanks,
    netBankingInstructions,
    paymentProvider: payment.paymentProvider || payment.PaymentProvider || paymentProvider,
    providerName,
    securePaymentLink,
    cardPaymentInstructions,
    paymentDetails,
    terms: terms.termsAndConditions || terms.TermsAndConditions || terms.terms || '',
    usePirnavStandardLayout: Boolean(layout.usePirnavStandardLayout || layout.UsePirnavStandardLayout),
    usePirnavSidebarLayout: Boolean(layout.usePirnavSidebarLayout || layout.UsePirnavSidebarLayout),
    isProtectedDefault: Boolean(meta.isProtectedDefault || meta.IsProtectedDefault || isSystemProtectedFallback),
    showLogo: (layout.showLogo ?? layout.ShowLogo) !== false,
    templateDesign: detectedDesign,
    sections: { ...DEFAULT_TEMPLATE_SECTIONS, ...(layout.sections || layout.Sections || {}) },
  };
}

export function configFromTemplate(template = {}, preferActiveVersion = false) {
  const version = preferActiveVersion
    ? template.activeVersion || template.ActiveVersion || template.versions?.[0] || template.Versions?.[0] || {}
    : template.versions?.[0] || template.Versions?.[0] || template.activeVersion || template.ActiveVersion || {};
  return configFromTemplateVersion(version, template);
}

/**
 * Normalizes an inherited tenant company phone into a compact Indian mobile number
 * accepted by template creation, falling back cleanly if the stored phone is formatted
 * with spaces or belongs to a non-mobile format.
 */
export function normalizeTemplateCompanyPhone(phone, fallback = '') {
  const raw = String(phone || '').trim();
  if (!raw) return fallback;
  const compact = raw.replace(/[\s()-]+/g, '');
  if (/^(?:\+91)?[6-9]\d{9}$/.test(compact)) {
    return compact;
  }
  return fallback;
}
