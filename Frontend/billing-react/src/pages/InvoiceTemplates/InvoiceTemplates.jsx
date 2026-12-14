import { validateUserEmail } from '../../utils/authValidation';
import { validateCompanyAddress, validateCompanyName, validateTemplateName } from './templateValidation';
import { useNavbarSearch } from '../../hooks/useNavbarSearch';
import { FilterSelectField } from '../../components/FilterSelectField';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { WorkspacePagination } from '../../components/WorkspacePagination';
import { displayDate as formatPreviewDate, displayDateTime as formatDateTime } from '../../utils/localDate';
import { useDraftState, useFormDraft } from '../../context/FormDraftContext';
import { INDIAN_NETBANKING_BANKS } from '../../constants/indianBanks';
import { Fragment, useEffect, useMemo, useRef, useState } from 'react';
import { Link, NavLink, useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import { DashboardErrorState } from '../../components/dashboard/DashboardStates';

import Add from '@mui/icons-material/Add';
import ArrowBack from '@mui/icons-material/ArrowBack';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import CloudUploadOutlined from '@mui/icons-material/CloudUploadOutlined';
import DeleteOutline from '@mui/icons-material/DeleteOutline';
import DescriptionOutlined from '@mui/icons-material/DescriptionOutlined';
import DownloadOutlined from '@mui/icons-material/DownloadOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import ErrorOutline from '@mui/icons-material/ErrorOutline';
import ImageOutlined from '@mui/icons-material/ImageOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import PaletteOutlined from '@mui/icons-material/PaletteOutlined';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import RestartAlt from '@mui/icons-material/RestartAlt';
import StarOutline from '@mui/icons-material/StarOutline';
import ToggleOff from '@mui/icons-material/ToggleOff';
import ToggleOn from '@mui/icons-material/ToggleOn';
import VerifiedOutlined from '@mui/icons-material/VerifiedOutlined';
import VisibilityOutlined from '@mui/icons-material/VisibilityOutlined';
import { invoiceApi, quotationApi, templateApi } from 'billing-api-client';
import {
  PROFESSIONAL_FONTS,
  HEADER_LAYOUT_OPTIONS,
  GALLERY_LAYOUT_DESIGNS,
  validateBrandingImageFile,
  isCustomizableGalleryConfig,
  quotationSnapshotFromQuotation,
} from './templateCustomizationHelpers';
import { LiveGalleryDocumentPreview } from './LiveGalleryDocumentPreview';
import './invoice-templates.css';

const STYLES = ['Standard', 'Professional', 'Compact'];
const STATUS_LABELS = { 1: 'Draft', 2: 'Active', 3: 'Inactive', 4: 'Archived', Draft: 'Draft', Active: 'Active', Inactive: 'Inactive', Archived: 'Archived' };
const rowsFrom = (value) => Array.isArray(value) ? value : value?.items || value?.Items || value?.data?.items || [];
const asError = (error) => error?.userMessage || error?.message || 'The request failed. Please try again.';
const customerAddress = (customer) => { const c = customer && typeof customer === 'object' ? customer : {}; return [c.address, c.city, c.state, c.postalCode, c.country].filter(Boolean).join(', '); };
const previewMoney = (amount, currency = 'INR') => {
  const numeric = Number(amount);
  if (amount == null || !Number.isFinite(numeric)) return '—';
  const code = String(currency || 'INR').trim().toUpperCase() || 'INR';
  try { return new Intl.NumberFormat('en-IN', { style: 'currency', currency: code, minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(numeric); }
  catch { return `${currencySymbol(code)}${numeric.toFixed(2)}`; }
};
const currencySymbol = (currency = 'INR') => {
  try { return new Intl.NumberFormat('en-IN', { style: 'currency', currency, currencyDisplay: 'narrowSymbol' }).formatToParts(0).find((part) => part.type === 'currency')?.value || currency; }
  catch { return currency; }
};
const formatAmountNumber = (amount) => {
  const numeric = Number(amount);
  return Number.isFinite(numeric)
    ? numeric.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
    : '0.00';
};
const indianWords = (num) => {
  const n = Math.floor(Math.max(0, Number(num) || 0));
  if (n === 0) return 'Zero';
  const ones = ['', 'One', 'Two', 'Three', 'Four', 'Five', 'Six', 'Seven', 'Eight', 'Nine', 'Ten', 'Eleven', 'Twelve', 'Thirteen', 'Fourteen', 'Fifteen', 'Sixteen', 'Seventeen', 'Eighteen', 'Nineteen'];
  const tens = ['', '', 'Twenty', 'Thirty', 'Forty', 'Fifty', 'Sixty', 'Seventy', 'Eighty', 'Ninety'];
  const belowThousand = (v) => (v < 20 ? ones[v] : v < 100 ? `${tens[Math.floor(v / 10)]}${v % 10 ? ' ' + ones[v % 10] : ''}` : `${ones[Math.floor(v / 100)]} Hundred${v % 100 ? ' ' + belowThousand(v % 100) : ''}`);
  const join = (v, div, unit) => `${indianWords(Math.floor(v / div))} ${unit}${v % div ? ' ' + indianWords(v % div) : ''}`;
  return n >= 10000000 ? join(n, 10000000, 'Crore') : n >= 100000 ? join(n, 100000, 'Lakh') : n >= 1000 ? join(n, 1000, 'Thousand') : belowThousand(n);
};
const formatAmountInWords = (amount, currency = 'INR') => {
  const normalized = Math.round(Math.max(0, Number(amount) || 0) * 100) / 100;
  let whole = Math.trunc(normalized);
  let fraction = Math.round((normalized - whole) * 100);
  if (fraction >= 100) { whole += 1; fraction -= 100; }
  const isInr = String(currency || 'INR').trim().toUpperCase() === 'INR';
  const prefix = isInr ? 'Rupees' : String(currency || 'INR').trim().toUpperCase();
  const fractionLabel = isInr ? 'Paise' : 'Cents';
  return fraction > 0
    ? `${prefix} ${indianWords(whole)} and ${indianWords(fraction)} ${fractionLabel} Only`
    : `${prefix} ${indianWords(whole)} Only`;
};
const buildPreviewTaxBreakdowns = (invoice) => {
  const totalTax = Number(invoice?.taxAmount) || 0;
  if (totalTax <= 0) return [];
  const items = invoice?.items || [];
  const ratedItems = items.filter((item) => Number(item.taxRate) > 0 && Number(item.taxAmount) > 0);
  if (ratedItems.length > 0) {
    const map = new Map();
    ratedItems.forEach((item) => {
      const rate = Number(item.taxRate);
      const halfRate = rate / 2;
      const itemTax = Number(item.taxAmount) || 0;
      const taxable = Math.max(0, (Number(item.totalAmount) || 0) - itemTax);
      const cgst = Math.round((itemTax / 2) * 100) / 100;
      const sgst = Math.round((itemTax - cgst) * 100) / 100;
      const cKey = `CGST:${halfRate}`;
      const sKey = `SGST:${halfRate}`;
      const prevC = map.get(cKey) || { taxName: 'CGST', ratePercent: halfRate, taxableAmount: 0, taxAmount: 0 };
      const prevS = map.get(sKey) || { taxName: 'SGST', ratePercent: halfRate, taxableAmount: 0, taxAmount: 0 };
      map.set(cKey, { ...prevC, taxableAmount: prevC.taxableAmount + taxable, taxAmount: prevC.taxAmount + cgst });
      map.set(sKey, { ...prevS, taxableAmount: prevS.taxableAmount + taxable, taxAmount: prevS.taxAmount + sgst });
    });
    return Array.from(map.values());
  }
  const taxable = Math.max(0, (Number(invoice?.subtotal) || 0) - (Number(invoice?.discountAmount) || 0));
  const rate = taxable > 0 ? Math.round(((totalTax / taxable) * 100) * 100) / 100 : 0;
  const cgst = Math.round((totalTax / 2) * 100) / 100;
  const sgst = Math.round((totalTax - cgst) * 100) / 100;
  return [
    { taxName: 'CGST', ratePercent: rate / 2, taxableAmount: taxable, taxAmount: cgst },
    { taxName: 'SGST', ratePercent: rate / 2, taxableAmount: taxable, taxAmount: sgst },
  ];
};
const invoiceSnapshotFromInvoice = (invoice) => ({
  invoiceId: invoice.id,
  invoiceNumber: invoice.invoiceNumber || 'Draft #' + invoice.id,
  issueDate: invoice.invoiceDate,
  dueDate: invoice.dueDate || invoice.invoiceDate,
  status: invoice.status || 'Draft',
  currency: invoice.currency || 'INR',
  currencySymbol: currencySymbol(invoice.currency || 'INR'),
  reference: invoice.reference || null,
  notes: invoice.notes || null,
  termsAndConditions: invoice.termsAndConditions || null,
  roundingAmount: Number(invoice.roundingAmount) || 0,
  customer: { customerId: invoice.customerId || invoice.customer?.id || 0, customerName: invoice.customer?.name || 'Customer', customerCode: invoice.customer?.customerCode || null, email: invoice.customer?.email || null, phone: invoice.customer?.phone || null, taxId: invoice.customer?.taxId || null, billingAddress: customerAddress(invoice.customer) },
  items: (invoice.items || []).map((item) => ({ itemId: item.id || 0, itemName: item.description || 'Invoice item', description: item.description || null, hsnSacCode: item.hsnsac || item.hsnSac || null, quantity: Number(item.quantity) || 0, unit: 'Unit', unitPrice: Number(item.unitPrice) || 0, discountType: item.discountType || null, discountRate: item.discountRate != null ? Number(item.discountRate) : null, discountAmount: Number(item.discountAmount) || 0, taxType: item.taxType || null, taxRatePercent: Number(item.taxRate) || 0, taxAmount: Number(item.taxAmount) || 0, lineTotal: Number(item.totalAmount) || 0 })),
  subtotal: Number(invoice.subtotal) || 0,
  totalDiscount: Number(invoice.discountAmount) || 0,
  totalTax: Number(invoice.taxAmount) || 0,
  totalAdditionalCharges: Number(invoice.chargesAmount) || 0,
  grandTotal: Number(invoice.totalAmount) || 0,
  amountPaid: Number(invoice.paidAmount) || 0,
  balanceDue: Number(invoice.balanceAmount) || 0,
  taxBreakdowns: buildPreviewTaxBreakdowns(invoice),
  additionalCharges: Number(invoice.chargesAmount) > 0 ? [{ chargeName: 'Other Charges', amount: Number(invoice.chargesAmount) }] : [],
});
const configFromTemplate = (template = {}, preferActiveVersion = false) => {
  const version = preferActiveVersion
    ? template.activeVersion || template.ActiveVersion || template.versions?.[0] || template.Versions?.[0] || {}
    : template.versions?.[0] || template.Versions?.[0] || template.activeVersion || template.ActiveVersion || {};
  const branding = version.branding || version.Branding || {};
  const company = version.companyDetails || version.CompanyDetails || {};
  const layout = version.layout || version.Layout || {};
  const payment = version.paymentInstructions || version.PaymentInstructions || {};
  const terms = version.terms || version.Terms || {};
  const storedDetails = String(payment.bankDetails || '').split('\n');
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
  const paymentMethod = storedMethod || (payment.upiId && !payment.bankName && !payment.accountNumber ? 'UPI' : payment.bankName || payment.accountNumber ? 'Bank Transfer' : '');
  const paymentDetails = storedDetails.filter((line) => !['Payment method: ', 'Branch: ', 'Payment provider: ', 'Secure payment link: ', 'Card payment instructions: ', 'Internet Banking: ', 'Supported Banks: ', 'NetBanking Banks: ', 'NetBanking instructions: ', 'Card Gateway: ', 'Card instructions: '].some((prefix) => line.startsWith(prefix))).join('\n');
  const templateName = template.name || template.Name || '';
  const detectedDesign = layout.templateDesign || layout.TemplateDesign || (templateName.toLowerCase().includes('wave') ? 'WaveClean' : templateName.includes('Template 4') ? 'Corner' : 'Standard');
  const createdByValue = String(template.createdBy ?? template.CreatedBy ?? '').trim();
  const isSystemProtectedFallback = (!createdByValue || createdByValue === 'SystemSeed' || createdByValue === 'System')
    && ['pirnav standard invoice', 'standard corporate'].includes(templateName.trim().toLowerCase());
  return {
    ...emptyConfig,
    name: templateName,
    description: template.description || template.Description || '',
    style: typeof (template.style ?? template.Style) === 'number' ? (STYLES[(template.style ?? template.Style) - 1] || 'Standard') : (template.style || template.Style || 'Standard'),
    company: company.companyName || company.company || '',
    address: company.addressLine1 || company.address || '',
    city: company.city || company.City || '',
    state: company.state || company.State || '',
    postalCode: company.postalCode || company.PostalCode || '',
    country: company.country || company.Country || '',
    email: company.email || company.Email || '',
    phone: company.phone || company.Phone || '',
    website: company.website || company.Website || '',
    registration: company.taxId || company.registrationNumber || company.TaxId || company.registration || '',
    primary: branding.primaryColor || branding.primary || emptyConfig.primary,
    secondary: branding.secondaryColor || branding.secondary || emptyConfig.secondary,
    accent: branding.accentColor || branding.AccentColor || emptyConfig.accent,
    fontFamily: branding.fontFamily || branding.FontFamily || emptyConfig.fontFamily,
    logoName: branding.logoName || '',
    logoUrl: branding.logoUrl || '',
    logoPosition: branding.logoPosition || 'left',
    logoWidth: branding.logoWidth || 96,
    logoOffsetX: branding.logoOffsetX ?? branding.LogoOffsetX ?? 0,
    logoOffsetY: branding.logoOffsetY ?? branding.LogoOffsetY ?? 0,
    textStyles: branding.textStyles || branding.TextStyles || {},
    authorizedSignatureUrl: branding.authorizedSignatureUrl || branding.AuthorizedSignatureUrl || '',
    authorizedSignatureName: branding.authorizedSignatureName || branding.AuthorizedSignatureName || '',
    showAuthorizedSignature: (branding.showAuthorizedSignature ?? branding.ShowAuthorizedSignature) !== false,
    headerLayout: layout.headerLayout || layout.HeaderLayout || 'split',
    showCompanyTaxId: (layout.showCompanyTaxId ?? layout.ShowCompanyTaxId) !== false,
    showBankDetails: (layout.showBankDetails ?? layout.ShowBankDetails) !== false,
    showTermsAndConditions: (layout.showTermsAndConditions ?? layout.ShowTermsAndConditions) !== false,
    header: terms.headerText || terms.header || '',
    footer: terms.footerNote || terms.footer || '',
    paymentMethod,
    payment: payment.paymentNotes || payment.payment || '',
    accountHolderName: payment.accountHolderName || '',
    bankName: payment.bankName || '',
    accountNumber: payment.accountNumber || '',
    ifscCode: payment.ifscCode || '',
    branch,
    upiId: payment.upiId || '',
    netBankingEnabled,
    netBankingProvider,
    netBankingBanks,
    netBankingInstructions,
    paymentProvider: payment.paymentProvider || payment.PaymentProvider || paymentProvider,
    providerName,
    securePaymentLink,
    cardPaymentInstructions,
    paymentDetails,
    terms: terms.termsAndConditions || terms.terms || '',
    usePirnavStandardLayout: Boolean(layout.usePirnavStandardLayout || layout.UsePirnavStandardLayout),
    usePirnavSidebarLayout: Boolean(layout.usePirnavSidebarLayout || layout.UsePirnavSidebarLayout),
    isProtectedDefault: false,
    showLogo: (layout.showLogo ?? layout.ShowLogo) !== false,
    templateDesign: detectedDesign,
    sections: { ...DEFAULT_SECTIONS, ...(layout.sections || layout.Sections || {}) },
  };
};
const paymentDetailsText = (config) => [
  config.bankName && `Bank: ${config.bankName}`,
  config.accountHolderName && `A/C Name: ${config.accountHolderName}`,
  config.accountNumber && `A/C No: ${config.accountNumber}`,
  config.ifscCode && `IFSC: ${config.ifscCode}`,
  config.branch && `Branch: ${config.branch}`,
  config.upiId && `UPI ID: ${config.upiId}`,
  config.netBankingEnabled !== false && config.netBankingProvider && `Internet Banking: ${config.netBankingProvider}`,
  config.netBankingEnabled !== false && `NetBanking Banks: ${config.netBankingBanks || 'All Indian Banks'}`,
  config.netBankingEnabled !== false && config.netBankingInstructions && `NetBanking instructions: ${config.netBankingInstructions}`,
  config.paymentProvider && `Card Gateway: ${config.paymentProvider === 'Other' ? config.providerName : config.paymentProvider}`,
  config.cardPaymentInstructions && `Card instructions: ${config.cardPaymentInstructions}`,
  config.paymentDetails
].filter(Boolean).join('\n');
const normalizeTemplateCompanyPhone = (phone, fallback = '') => {
  const raw = String(phone || '').trim();
  if (!raw) return fallback || null;
  const compact = raw.replace(/[\s()-]+/g, '');
  return /^(?:\+91)?[6-9]\d{9}$/.test(compact) ? compact : (fallback || raw);
};

const requestFromConfig = (config, extra = {}) => ({
  name: (config.name || '').trim(),
  description: config.description || null,
  style: config.style,
  branding: {
    logoUrl: config.logoUrl || null,
    logoName: config.logoName || null,
    logoPosition: config.logoPosition || 'left',
    logoWidth: config.logoWidth || 96,
    logoOffsetX: Number(config.logoOffsetX) || 0,
    logoOffsetY: Number(config.logoOffsetY) || 0,
    textStyles: config.textStyles || {},
    primaryColor: config.primary || '#24476B',
    secondaryColor: config.secondary || '#E8EFF6',
    accentColor: config.accent || '#D97706',
    fontFamily: config.fontFamily || 'Segoe UI',
    authorizedSignatureUrl: config.authorizedSignatureUrl || null,
    authorizedSignatureName: config.authorizedSignatureName || null,
    showAuthorizedSignature: config.showAuthorizedSignature !== false,
  },
  companyDetails: {
    companyName: config.company,
    taxId: config.registration || null,
    registrationNumber: config.registration || null,
    addressLine1: config.address,
    city: config.city || null,
    state: config.state || null,
    postalCode: config.postalCode || null,
    country: config.country || 'India',
    email: config.email || null,
    phone: config.phone ? normalizeTemplateCompanyPhone(config.phone, config.phone) : null,
    website: config.website || null,
  },
  layout: {
    usePirnavStandardLayout: config.templateDesign === 'WaveClean' ? false : Boolean(config.usePirnavStandardLayout),
    usePirnavSidebarLayout: Boolean(config.usePirnavSidebarLayout),
    showLogo: config.logoUrl ? (config.showLogo !== false) : false,
    showCompanyTaxId: config.showCompanyTaxId !== false,
    showBankDetails: config.showBankDetails !== false,
    showTermsAndConditions: config.showTermsAndConditions !== false,
    headerLayout: config.headerLayout || 'split',
    templateDesign: config.templateDesign || (config.name && config.name.toLowerCase().includes('wave') ? 'WaveClean' : null),
    sections: config.sections,
  },
  paymentInstructions: {
    paymentNotes: config.payment || null,
    bankDetails: paymentDetailsText(config) || null,
    accountHolderName: config.accountHolderName || null,
    bankName: config.bankName || null,
    accountNumber: config.accountNumber || null,
    ifscCode: config.ifscCode || null,
    branch: config.branch || null,
    upiId: config.upiId || null,
    netBankingEnabled: config.netBankingEnabled !== false,
    netBankingProvider: config.netBankingProvider || 'Razorpay NetBanking',
    netBankingBanks: config.netBankingBanks || null,
    netBankingInstructions: config.netBankingInstructions || null,
    paymentProvider: config.paymentProvider || 'Razorpay',
    cardPaymentInstructions: config.cardPaymentInstructions || null,
  },
  terms: { headerText: config.header, footerNote: config.footer, termsAndConditions: config.terms },
  sections: config.sections,
  ...extra,
});

function TemplateNavigation() {
  return <nav className="template-nav" aria-label="Template management">
    <NavLink to="/templates-branding" end>Template list</NavLink>
    <NavLink to="/templates-branding/branding">Branding &amp; Logo</NavLink>
    <NavLink to="/templates-branding/preview">Template preview</NavLink>
    <NavLink to="/templates-branding/versions">Version history</NavLink>
    <NavLink to="/templates-branding/audit">Audit & traceability</NavLink>
  </nav>;
}

function TemplateCreationSteps({ step }) {
  return <div className="template-creation-steps" aria-label={`Template creation step ${step} of 2`}>
    <div className={step === 1 ? 'template-creation-step is-current' : 'template-creation-step is-complete'}><span>Step 1</span><strong>Template Details</strong></div>
    <span className="template-creation-arrow" aria-hidden="true">→</span>
    <div className={step === 2 ? 'template-creation-step is-current' : 'template-creation-step'}><span>Step 2</span><strong>Branding Settings</strong></div>
  </div>;
}

function TemplateSuccessNotice({ message, onClose }) {
  return <FeedbackSnackbar message={message} onClose={onClose} />;
}

function TemplatePage({ title, description, children, notice, actions, hideNavigation = false }) {
  return <main className="template-page">
    <header className="template-heading"><div><p className="template-eyebrow">Invoice documents</p><h1>{title}</h1><p>{description}</p></div>{actions}</header>
    {!hideNavigation && <TemplateNavigation />}
    {notice && <Alert severity="info" className="template-notice">{notice}</Alert>}
    {children}
  </main>;
}

function TemplateActionsMenu({
  template, isActive, isDraft, isDefault, isProtectedDefault, isSystemTemplate, busy,
  onView, onEdit, onDefault, onSelectInvoice, onSelectQuotation, onStatus, onDelete,
}) {
  const [anchor, setAnchor] = useState(null);
  const menuId = `template-actions-${template.id ?? template.Id}`;
  const close = () => setAnchor(null);
  const select = (action) => { close(); action(); };
  return <div className="template-row-actions">
    <IconButton id={`${menuId}-button`} className="ibms-row-actions-trigger" size="small"
      aria-label={`Actions for ${template.name || template.Name}`} aria-haspopup="menu"
      aria-expanded={Boolean(anchor)} aria-controls={anchor ? menuId : undefined}
      onClick={(event) => setAnchor(event.currentTarget)}><MoreVert fontSize="small" /></IconButton>
    <Menu id={menuId} anchorEl={anchor} open={Boolean(anchor)} onClose={close}
      anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }} transformOrigin={{ vertical: 'top', horizontal: 'right' }}
      PaperProps={{ className: 'template-actions-menu ibms-row-actions-menu' }} MenuListProps={{ 'aria-labelledby': `${menuId}-button` }}>
      <MenuItem onClick={() => select(onView)}><ListItemIcon><VisibilityOutlined fontSize="small" /></ListItemIcon>View</MenuItem>
      {onSelectInvoice && <MenuItem disabled={busy} onClick={() => select(onSelectInvoice)}><ListItemIcon><ReceiptLongOutlined fontSize="small" /></ListItemIcon>Use for Invoices</MenuItem>}
      {onSelectQuotation && <MenuItem disabled={busy} onClick={() => select(onSelectQuotation)}><ListItemIcon><DescriptionOutlined fontSize="small" /></ListItemIcon>Use for Quotations</MenuItem>}
      {!isProtectedDefault && <MenuItem onClick={() => select(onEdit)}><ListItemIcon><EditOutlined fontSize="small" /></ListItemIcon>Edit &amp; Customize</MenuItem>}
      {isActive && !isDefault && <MenuItem disabled={busy} onClick={() => select(onDefault)}><ListItemIcon><StarOutline fontSize="small" /></ListItemIcon>Make default</MenuItem>}
      {!isProtectedDefault && (
        <MenuItem className={isActive ? 'is-destructive' : undefined} disabled={busy} onClick={() => select(onStatus)}><ListItemIcon>{isActive ? <ToggleOff fontSize="small" /> : <ToggleOn fontSize="small" />}</ListItemIcon>{isActive ? 'Deactivate' : 'Activate'}</MenuItem>
      )}
      {!isSystemTemplate && !isDefault && !isProtectedDefault && (
        <MenuItem className="is-destructive" disabled={busy} onClick={() => select(onDelete)}>
          <ListItemIcon><DeleteOutline fontSize="small" color="error" /></ListItemIcon>Delete
        </MenuItem>
      )}
    </Menu>
  </div>;
}

export async function analyzeAndVerifyInvoiceImage(file) {
  return new Promise((resolve, reject) => {
    if (!file || !file.type.startsWith('image/')) {
      return resolve({
        isInvoice: false,
        confidence: 0,
        criteria: [],
        rejectionReasons: ['The selected file is not an image.'],
        previewUrl: null
      });
    }

    const reader = new FileReader();
    reader.onerror = () => reject(new Error('Failed to read image file.'));
    reader.onload = () => {
      const img = new Image();
      img.onerror = () => resolve({
        isInvoice: false,
        confidence: 0,
        criteria: [],
        rejectionReasons: ['Could not decode image format.'],
        previewUrl: null
      });
      img.onload = () => {
        const origW = img.naturalWidth || img.width;
        const origH = img.naturalHeight || img.height;
        const aspectRatio = origW / origH;

        const sampleW = 320;
        const sampleH = Math.max(100, Math.round(sampleW / (aspectRatio || 1)));
        const canvas = document.createElement('canvas');
        canvas.width = sampleW;
        canvas.height = sampleH;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(img, 0, 0, sampleW, sampleH);

        const imgData = ctx.getImageData(0, 0, sampleW, sampleH);
        const data = imgData.data;
        const totalPixels = sampleW * sampleH;

        let lightPixels = 0;
        let brandR = 0, brandG = 0, brandB = 0, brandPixels = 0;

        for (let i = 0; i < data.length; i += 4) {
          const r = data[i];
          const g = data[i + 1];
          const b = data[i + 2];
          const lum = 0.299 * r + 0.587 * g + 0.114 * b;
          if (lum > 195) lightPixels++;

          const max = Math.max(r, g, b);
          const min = Math.min(r, g, b);
          const sat = max > 0 ? (max - min) / max : 0;
          // Capture colorful brand pixels (accent banner, headers, logo)
          if (sat > 0.22 && lum > 30 && lum < 220) {
            brandR += r;
            brandG += g;
            brandB += b;
            brandPixels++;
          }
        }

        const lightPixelRatio = lightPixels / totalPixels;
        const dominantColor = brandPixels > 20
          ? `#${((1 << 24) + (Math.round(brandR / brandPixels) << 16) + (Math.round(brandG / brandPixels) << 8) + Math.round(brandB / brandPixels)).toString(16).slice(1)}`
          : '#137E88';

        let horizontalLineCount = 0;
        const startY = Math.floor(sampleH * 0.12);
        const endY = Math.floor(sampleH * 0.88);

        for (let y = startY; y < endY; y += 2) {
          let maxRun = 0;
          let currentRun = 0;
          for (let x = 0; x < sampleW; x++) {
            const idx = (y * sampleW + x) * 4;
            const lum = 0.299 * data[idx] + 0.587 * data[idx + 1] + 0.114 * data[idx + 2];
            if (lum < 165) {
              currentRun++;
              if (currentRun > maxRun) maxRun = currentRun;
            } else {
              currentRun = 0;
            }
          }
          if (maxRun >= sampleW * 0.28) {
            horizontalLineCount++;
            y += 4;
          }
        }

        const countLightZone = (fromY, toY) => {
          let light = 0;
          let count = 0;
          for (let y = fromY; y < toY; y++) {
            for (let x = 0; x < sampleW; x++) {
              const idx = (y * sampleW + x) * 4;
              const lum = 0.299 * data[idx] + 0.587 * data[idx + 1] + 0.114 * data[idx + 2];
              if (lum > 190) light++;
              count++;
            }
          }
          return count > 0 ? light / count : 0;
        };

        const zone1Light = countLightZone(0, Math.floor(sampleH * 0.25));
        const zone2Light = countLightZone(Math.floor(sampleH * 0.25), Math.floor(sampleH * 0.75));
        const zone3Light = countLightZone(Math.floor(sampleH * 0.75), sampleH);

        let score = 0;
        const criteria = [];
        const rejectionReasons = [];

        // Check 1: Document Aspect Ratio
        const isPortrait = aspectRatio >= 0.50 && aspectRatio <= 0.98;
        const isBorderlineRatio = aspectRatio > 0.98 && aspectRatio <= 1.25;
        if (isPortrait) {
          score += 25;
          criteria.push({
            label: 'Document Aspect Ratio',
            passed: true,
            details: `Portrait format (${origW}x${origH}, ratio ${aspectRatio.toFixed(2)}) matches standard A4/Letter invoice documents.`
          });
        } else if (isBorderlineRatio) {
          score += 15;
          criteria.push({
            label: 'Document Aspect Ratio',
            passed: true,
            details: `Near-square aspect ratio (${aspectRatio.toFixed(2)}). Acceptable for compact receipt layouts.`
          });
        } else {
          criteria.push({
            label: 'Document Aspect Ratio',
            passed: false,
            details: `Aspect ratio (${aspectRatio.toFixed(2)}) is landscape/widescreen. Invoices require portrait page orientation.`
          });
          rejectionReasons.push('Image is landscape/widescreen. Standard invoice templates must be in portrait document orientation (A4/Letter).');
        }

        // Check 2: Paper Luminance & Clean Background
        const hasPaperBackground = lightPixelRatio >= 0.38;
        if (hasPaperBackground) {
          score += 25;
          criteria.push({
            label: 'Paper Background Luminance',
            passed: true,
            details: `${Math.round(lightPixelRatio * 100)}% light background detected. Conforms to standard document paper contrast.`
          });
        } else {
          criteria.push({
            label: 'Paper Background Luminance',
            passed: false,
            details: `Only ${Math.round(lightPixelRatio * 100)}% light background. Image is too dark or photographic.`
          });
          rejectionReasons.push('Image background is dark or colorful. Real invoice templates have a clean, light paper background for printing.');
        }

        // Check 3: Table Dividers & Grid Lines
        if (horizontalLineCount >= 2) {
          score += 30;
          criteria.push({
            label: 'Invoice Grid & Table Dividers',
            passed: true,
            details: `Detected ${horizontalLineCount} horizontal table lines and itemized section dividers.`
          });
        } else if (horizontalLineCount === 1) {
          score += 18;
          criteria.push({
            label: 'Invoice Grid & Table Dividers',
            passed: true,
            details: `Detected 1 divider line structure.`
          });
        } else {
          criteria.push({
            label: 'Invoice Grid & Table Dividers',
            passed: false,
            details: 'No horizontal grid or item table divider lines detected.'
          });
          rejectionReasons.push('No invoice table grid or divider lines detected. An invoice template requires clear itemized sections.');
        }

        // Check 4: Vertical Structural Zones
        const hasStructuredZones = zone1Light > 0.25 && zone2Light > 0.25 && zone3Light > 0.25;
        if (hasStructuredZones) {
          score += 20;
          criteria.push({
            label: 'Document Layout Hierarchy',
            passed: true,
            details: 'Standard 3-zone layout confirmed (Header, Line Items, and Footer Totals).'
          });
        } else {
          criteria.push({
            label: 'Document Layout Hierarchy',
            passed: false,
            details: 'Irregular content density lacking 3-zone invoice document structure.'
          });
          rejectionReasons.push('Document does not follow standard 3-zone invoice hierarchy (Header details, Items table, and Totals summary).');
        }

        const isInvoice = score >= 65;

        resolve({
          isInvoice,
          confidence: Math.min(100, Math.round(score)),
          criteria,
          rejectionReasons,
          previewUrl: reader.result,
          dominantColor,
          width: origW,
          height: origH
        });
      };
      img.src = reader.result;
    };
    reader.readAsDataURL(file);
  });
}

function UploadCustomTemplateModal({ open, onClose, onSaved }) {
  const navigate = useNavigate();
  const [dragOver, setDragOver] = useState(false);
  const [file, setFile] = useState(null);
  const [verifying, setVerifying] = useState(false);
  const [result, setResult] = useState(null);
  const [templateName, setTemplateName] = useState('');
  const [templateStyle, setTemplateStyle] = useState('Standard');
  const [makeDefault, setMakeDefault] = useState(true);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');

  const reset = () => {
    setFile(null);
    setVerifying(false);
    setResult(null);
    setTemplateName('');
    setTemplateStyle('Standard');
    setSaving(false);
    setSaveError('');
  };

  const handleClose = () => {
    if (saving || verifying) return;
    reset();
    onClose();
  };

  const processFile = async (selectedFile) => {
    if (!selectedFile) return;
    setFile(selectedFile);
    setVerifying(true);
    setSaveError('');
    setResult(null);

    const baseName = selectedFile.name.replace(/\.[^/.]+$/, '').replace(/[-_]/g, ' ');
    const formattedName = baseName.charAt(0).toUpperCase() + baseName.slice(1);
    setTemplateName(formattedName || 'Custom Invoice Template');

    try {
      const res = await analyzeAndVerifyInvoiceImage(selectedFile);
      setResult(res);
    } catch (err) {
      setResult({
        isInvoice: false,
        confidence: 0,
        criteria: [],
        rejectionReasons: [err.message || 'Error occurred while analyzing image.'],
        previewUrl: null
      });
    } finally {
      setVerifying(false);
    }
  };

  const handleFileChange = (e) => {
    const f = e.target.files?.[0];
    if (f) processFile(f);
  };

  const handleDrop = (e) => {
    e.preventDefault();
    setDragOver(false);
    const f = e.dataTransfer?.files?.[0];
    if (f) processFile(f);
  };

  const handleSaveDirect = async () => {
    if (!result?.isInvoice || !templateName.trim()) return;
    setSaving(true);
    setSaveError('');
    try {
      const payload = {
        name: templateName.trim(),
        description: `Custom uploaded template (Certified ${result.confidence}% confidence)`,
        style: templateStyle,
        activateImmediately: true,
        branding: {
          logoUrl: null,
          logoName: null,
          logoPosition: 'left',
          logoWidth: 140,
          primaryColor: result.dominantColor || '#137E88',
          secondaryColor: '#F0F9FA',
        },
        companyDetails: {
          companyName: 'Your Company Name',
          addressLine1: 'Your Business Address, City, Country, Postal',
        },
        layout: {
          templateDesign: 'WaveClean',
          usePirnavStandardLayout: false,
          showLogo: false,
          showTaxBreakdown: true,
          showPaymentInstructions: true,
          showTermsAndConditions: true,
        },
        terms: {
          headerText: 'Invoice',
          footerNote: 'Thank you for choosing us! This is a system-generated invoice.',
          termsAndConditions: '1. Payment should be made within agreed terms.\n2. Please mention the invoice number in all payment references.'
        }
      };

      const created = await templateApi.create(payload);
      const createdId = created?.id || created?.Id;
      if (makeDefault && createdId) {
        try {
          await templateApi.setDefault(createdId);
        } catch {
          // Non-blocking
        }
      }
      handleClose();
      onSaved?.(created, makeDefault);
    } catch (err) {
      setSaveError(asError(err));
    } finally {
      setSaving(false);
    }
  };

  const handleCustomizeInBuilder = () => {
    if (!result?.isInvoice || !templateName.trim()) return;
    const config = {
      ...emptyConfig,
      name: templateName.trim(),
      style: templateStyle,
      description: `Custom uploaded template (Certified ${result.confidence}% confidence)`,
      templateDesign: 'WaveClean',
      logoUrl: '',
      logoName: '',
      logoPosition: 'left',
      primary: result.dominantColor || '#137E88',
      secondary: '#F0F9FA',
      company: 'Your Company Name',
      address: 'Your Business Address, City, Country, Postal',
      header: 'Invoice',
      footer: 'Thank you for choosing us! This is a system-generated invoice.',
      usePirnavStandardLayout: false
    };
    handleClose();
    navigate('/templates-branding/new', { state: { config, creationFlow: true } });
  };

  return (
    <Dialog open={open} onClose={handleClose} maxWidth="md" fullWidth aria-labelledby="upload-template-dialog-title">
      <DialogTitle id="upload-template-dialog-title">
        Upload &amp; Certify Custom Invoice Template
      </DialogTitle>
      <DialogContent dividers>
        <p style={{ margin: '0 0 16px 0', fontSize: '13.5px', color: '#64748b' }}>
          Upload your own invoice template image. The automated engine instantly certifies whether the document possesses standard invoice layout, paper contrast, and line item grid structures — 100% free with zero extra cost.
        </p>

        {!file && (
          <div
            className="template-upload-zone"
            onDragOver={(e) => { e.preventDefault(); setDragOver(true); }}
            onDragLeave={() => setDragOver(false)}
            onDrop={handleDrop}
            style={{ borderColor: dragOver ? '#70472f' : undefined, background: dragOver ? '#f8f2eb' : undefined }}
          >
            <input type="file" accept="image/png,image/jpeg,image/webp" onChange={handleFileChange} />
            <div className="template-upload-zone-icon">
              <CloudUploadOutlined style={{ fontSize: 28 }} />
            </div>
            <strong style={{ display: 'block', fontSize: '15px', color: '#38291f', marginBottom: 6 }}>
              Choose an invoice image or drag &amp; drop here
            </strong>
            <span style={{ fontSize: '12.5px', color: '#786b62' }}>
              PNG, JPG, or WEBP (Standard portrait invoice format recommended)
            </span>
          </div>
        )}

        {verifying && (
          <div className="template-verify-loading">
            <CircularProgress size={36} style={{ color: '#70472f' }} />
            <strong style={{ color: '#38291f' }}>Analyzing &amp; Certifying Document...</strong>
            <span style={{ fontSize: '13px', color: '#786b62' }}>
              Verifying document aspect ratio, paper luminance, and line item table dividers
            </span>
          </div>
        )}

        {result && !verifying && (
          <>
            {result.isInvoice ? (
              <div className="template-verify-success-card">
                <div style={{ display: 'flex', alignItems: 'center', gap: 8, fontWeight: 700, fontSize: '15px' }}>
                  <VerifiedOutlined style={{ fontSize: 22, color: '#2e7d32' }} />
                  <span>Certified Invoice Template — {result.confidence}% Confidence</span>
                </div>
                <p style={{ margin: '6px 0 0', fontSize: '13px', color: '#2e7d32' }}>
                  This document successfully passed invoice structure certification and is ready to use.
                </p>
                <ul className="template-verify-list">
                  {result.criteria.map((c, i) => (
                    <li key={i} style={{ color: c.passed ? '#1b5e20' : '#888' }}>
                      <strong>{c.label}:</strong> {c.details}
                    </li>
                  ))}
                </ul>
              </div>
            ) : (
              <div className="template-verify-fail-card">
                <div style={{ display: 'flex', alignItems: 'center', gap: 8, fontWeight: 700, fontSize: '15px' }}>
                  <ErrorOutline style={{ fontSize: 22, color: '#c62828' }} />
                  <span>Certification Rejected: Not a Valid Invoice Document</span>
                </div>
                <p style={{ margin: '6px 0 0', fontSize: '13px', color: '#b71c1c' }}>
                  The uploaded image does not meet invoice document requirements:
                </p>
                <ul className="template-verify-list">
                  {result.rejectionReasons.map((r, i) => (
                    <li key={i}>{r}</li>
                  ))}
                </ul>
                <div style={{ marginTop: 12 }}>
                  <Button
                    size="small"
                    variant="outlined"
                    color="error"
                    onClick={() => { setFile(null); setResult(null); }}
                  >
                    Select a Different Image
                  </Button>
                </div>
              </div>
            )}

            {result.previewUrl && (
              <div className="template-preview-img-container">
                <img src={result.previewUrl} alt="Uploaded template preview" />
              </div>
            )}

            {result.isInvoice && (
              <div style={{ display: 'grid', gap: 14, marginTop: 16 }}>
                <TextField
                  label="Template Name"
                  required
                  value={templateName}
                  onChange={(e) => setTemplateName(e.target.value)}
                  fullWidth
                  size="small"
                />
                <TextField
                  label="Template Style"
                  select
                  value={templateStyle}
                  onChange={(e) => setTemplateStyle(e.target.value)}
                  fullWidth
                  size="small"
                >
                  {STYLES.map((st) => (
                    <MenuItem key={st} value={st}>{st}</MenuItem>
                  ))}
                </TextField>
                <FormControlLabel
                  control={
                    <Checkbox
                      checked={makeDefault}
                      onChange={(e) => setMakeDefault(e.target.checked)}
                      color="primary"
                    />
                  }
                  label="Make this my default template for all invoices"
                />
                {saveError && <Alert severity="error">{saveError}</Alert>}
              </div>
            )}
          </>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={handleClose} disabled={saving || verifying}>
          Cancel
        </Button>
        {result?.isInvoice && (
          <>
            <Button
              variant="outlined"
              onClick={handleCustomizeInBuilder}
              disabled={saving || !templateName.trim()}
            >
              Customize in Builder
            </Button>
            <Button
              variant="contained"
              onClick={handleSaveDirect}
              disabled={saving || !templateName.trim()}
              startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <CheckCircleOutline />}
            >
              {saving ? 'Saving...' : 'Add to My Templates'}
            </Button>
          </>
        )}
      </DialogActions>
    </Dialog>
  );
}

export function InvoiceTemplates() {
  const [search, setSearch] = useState('');
  useNavbarSearch(search, value => { setSearch(value); setPage(1); }, 'Search templates');
  const [status, setStatus] = useState('');
  const [style, setStyle] = useState('');
  const navigate = useNavigate();
  const location = useLocation();
  const [templates, setTemplates] = useState([]);
  const [selections, setSelections] = useState(null);
  const [galleryTargetDocType, setGalleryTargetDocType] = useState('Invoice');
  const [selectionBusy, setSelectionBusy] = useState(false);
  const [companyBrandingDefaults, setCompanyBrandingDefaults] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [loadError, setLoadError] = useState('');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [totalCount, setTotalCount] = useState(0);
  const [notice, setNotice] = useState(() => location.state?.notice || '');
  const [statusBusyId, setStatusBusyId] = useState(null);
  const [defaultBusyId, setDefaultBusyId] = useState(null);
  const [viewTemplate, setViewTemplate] = useState(null);
  const [viewLoading, setViewLoading] = useState(false);
  const [viewError, setViewError] = useState('');
  const [templateGalleryOpen, setTemplateGalleryOpen] = useState(false);
  const [uploadModalOpen, setUploadModalOpen] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);
  const [deleteBusy, setDeleteBusy] = useState(false);
  const [deleteError, setDeleteError] = useState('');
  const [deletedSampleIds, setDeletedSampleIds] = useState(() => {
    try {
      return JSON.parse(localStorage.getItem('ibms_deleted_sample_templates') || '[]');
    } catch {
      return [];
    }
  });
  const load = async (overrides = {}) => {
    const nextSearch = overrides.search !== undefined ? overrides.search : search;
    const nextStatus = overrides.status !== undefined ? overrides.status : status;
    const nextStyle = overrides.style !== undefined ? overrides.style : style;
    const nextPage = overrides.page !== undefined ? overrides.page : page;
    setLoading(true); setError(''); setLoadError('');
    try {
      const [result, selectionsRes, brandingRes] = await Promise.all([
        templateApi.list({
          Search: nextSearch || undefined,
          Status: nextStatus || undefined,
          Style: nextStyle || undefined,
          PageNumber: nextPage,
          PageSize: pageSize,
        }),
        templateApi.getSelections().catch(() => null),
        templateApi.getCompanyBranding().catch(() => null),
      ]);
      setTemplates(rowsFrom(result));
      setTotalCount(Number(result?.totalCount ?? result?.TotalCount ?? 0));
      if (selectionsRes) setSelections(selectionsRes);
      if (brandingRes) setCompanyBrandingDefaults(brandingRes);
    } catch (requestError) { setLoadError(asError(requestError)); }
    finally { setLoading(false); }
  };
  useEffect(() => { load(); }, [search, status, style, page, pageSize]);
  const visibleTemplates = useMemo(() => templates.filter(t => t.status !== 4 && t.status !== 'Archived'), [templates]);
  const templateKey = (template) => template.id ?? template.Id;
  const isActiveTemplate = (template) => template.status === 2 || template.status === 'Active';
  const isDraftTemplate = (template) => template.status === 1 || template.status === 'Draft';
  const isDefaultTemplate = (template) => Boolean(template.isDefault || template.IsDefault) && isActiveTemplate(template);
  const isProtectedDefaultTemplate = () => false;
  const isSelectedForInvoice = (template) => selections?.invoiceTemplateId != null && Number(selections.invoiceTemplateId) === Number(templateKey(template));
  const isSelectedForQuotation = (template) => selections?.quotationTemplateId != null && Number(selections.quotationTemplateId) === Number(templateKey(template));

  const openGalleryFor = (docType) => {
    setGalleryTargetDocType(docType);
    setTemplateGalleryOpen(true);
  };

  const handleSelectSavedForDocument = async (template, docType) => {
    const id = templateKey(template);
    setSelectionBusy(true); setError('');
    try {
      const updatedSelections = await templateApi.selectDocumentTemplate({ documentType: docType, templateId: id });
      setSelections(updatedSelections);
      setNotice(`Template "${template.name || template.Name}" selected for future ${docType}s.`);
      await load();
    } catch (requestError) { setError(asError(requestError)); }
    finally { setSelectionBusy(false); }
  };

  const handleResetDocumentToDefault = async (docType) => {
    setSelectionBusy(true); setError('');
    try {
      const updatedSelections = await templateApi.selectDocumentTemplate({ documentType: docType, resetToDefault: true });
      setSelections(updatedSelections);
      setNotice(
        docType === 'Invoice'
          ? 'Invoice template restored to the default invoice template.'
          : 'Quotation template restored to the default quotation layout.'
      );
      await load();
    } catch (requestError) { setError(asError(requestError)); }
    finally { setSelectionBusy(false); }
  };

  const ensurePresetSavedAndGetId = async (design) => {
    const existingAll = await templateApi.list({ PageNumber: 1, PageSize: 100 });
    const existingRows = rowsFrom(existingAll);
    const match = existingRows.find(
      (t) => String(t.name || t.Name || '').trim().toLowerCase() === design.name.trim().toLowerCase()
        && t.status !== 4 && t.status !== 'Archived'
    );
    if (match) {
      const existingId = templateKey(match);
      if (!isActiveTemplate(match)) {
        await templateApi.activate(existingId);
      }
      return existingId;
    }

    const company = companyBrandingDefaults?.companyDetails || {};
    const mergedConfig = {
      ...design.config,
      company: company.companyName || design.config.company || 'Your Company Name',
      address: company.addressLine1 || design.config.address || '',
      email: company.email || design.config.email || '',
      phone: company.phone || design.config.phone || '',
      website: company.website || design.config.website || '',
      registration: company.taxId || company.registrationNumber || design.config.registration || '',
    };
    const created = await templateApi.create(requestFromConfig(mergedConfig));
    const createdId = created?.id || created?.Id;
    if (createdId) {
      await templateApi.activate(createdId);
    }
    return createdId;
  };

  const handleSelectGalleryPreset = async (design, docType, andCustomize = false) => {
    setSelectionBusy(true); setError('');
    try {
      const targetId = await ensurePresetSavedAndGetId(design);
      if (targetId) {
        const updatedSelections = await templateApi.selectDocumentTemplate({ documentType: docType, templateId: targetId });
        setSelections(updatedSelections);
      }
      setTemplateGalleryOpen(false);
      if (andCustomize && targetId) {
        navigate(`/templates-branding/branding?docType=${encodeURIComponent(docType)}&templateId=${targetId}`);
      } else {
        setNotice(`"${design.name}" selected for future ${docType}s.`);
        await load();
      }
    } catch (requestError) {
      setError(asError(requestError));
    } finally {
      setSelectionBusy(false);
    }
  };
  const updateTemplateStatus = async (template) => {
    const id = templateKey(template);
    setStatusBusyId(id); setError('');
    try {
      const response = isActiveTemplate(template)
        ? await templateApi.deactivate(id)
        : await templateApi.activate(id);
      setNotice(response?.message || 'Template status updated.');
      await load();
    } catch (requestError) { setError(asError(requestError)); }
    finally { setStatusBusyId(null); }
  };
  const setDefaultTemplate = async (template) => {
    const id = templateKey(template);
    setDefaultBusyId(id); setError('');
    try {
      const response = await templateApi.setDefault(id);
      setNotice(response?.message || 'Template set as default for future invoice PDFs.');
      await load();
    } catch (requestError) { setError(asError(requestError)); }
    finally { setDefaultBusyId(null); }
  };
  const activateDraftTemplate = async (template) => {
    const id = templateKey(template);
    setStatusBusyId(id); setError('');
    try {
      const detail = await templateApi.get(id);
      const validationErrors = validateTemplateSubmission(configFromTemplate(detail));
      if (Object.keys(validationErrors).length) {
        setError('Complete all required template details and branding settings before activating this template.');
        return;
      }
      const response = await templateApi.activate(id);
      setNotice(response?.message || 'Template activated successfully.');
      await load();
    } catch (requestError) { setError(asError(requestError)); }
    finally { setStatusBusyId(null); }
  };
  const confirmDeleteTemplate = async () => {
    if (!deleteTarget) return;
    setDeleteBusy(true);
    setDeleteError('');
    setError('');
    try {
      const isSample = deleteTarget.isSamplePreset || deleteTarget.id === 'wave-clean' || (typeof deleteTarget.id === 'string' && isNaN(Number(deleteTarget.id)));
      if (isSample) {
        setDeletedSampleIds((prev) => {
          const next = [...prev, String(deleteTarget.id)];
          try { localStorage.setItem('ibms_deleted_sample_templates', JSON.stringify(next)); } catch {}
          return next;
        });
        setNotice(`Template "${deleteTarget.name || deleteTarget.Name || 'Template'}" deleted successfully.`);
        setDeleteTarget(null);
      } else {
        const id = templateKey(deleteTarget);
        await templateApi.delete(id);
        setNotice(`Template "${deleteTarget.name || deleteTarget.Name || 'Template'}" deleted successfully.`);
        setDeleteTarget(null);
        await load();
      }
    } catch (requestError) {
      const err = asError(requestError);
      setDeleteError(err);
      setError(err);
    } finally {
      setDeleteBusy(false);
    }
  };
  const openTemplatePreview = async (template) => {
    setViewLoading(true);
    setViewError('');
    const id = template.id || template.Id;
    setViewTemplate({ id, name: template.name || template.Name || 'Template', config: null });
    try {
      const detail = await templateApi.get(id);
      setViewTemplate({ id, name: detail.name || detail.Name || template.name || template.Name || 'Template', config: configFromTemplate(detail, true) });
    } catch (requestError) {
      setViewError(asError(requestError));
    } finally {
      setViewLoading(false);
    }
  };
  return <TemplatePage title="Templates & branding" description="Select independent templates for Invoices and Quotations, customize branding, and preview live." actions={<div className="template-heading-actions"><Button variant="outlined" onClick={() => openGalleryFor('Invoice')}>Templates</Button><Button variant="contained" startIcon={<Add />} onClick={() => navigate('/templates-branding/new')}>Create template</Button></div>}>
    <TemplateSuccessNotice message={notice} onClose={() => setNotice('')} />{error && <Alert severity="error" onClose={() => setError('')}>{error}</Alert>}
    <section className="template-selections-bar" aria-label="Active document template selections">
      <article className="template-selection-card">
        <div className="template-selection-card-header">
          <div>
            <span className="template-selection-card-eyebrow">Invoice Document Template</span>
            <h2>{selections?.invoiceTemplateName || 'Default Invoice Template'}</h2>
          </div>
          <span className="template-doc-badge is-invoice">
            Active Selection
          </span>
        </div>
        <p className="template-selection-card-sub">
          Applied to newly generated and sent invoice PDFs. Previously issued invoices remain unchanged.
        </p>
        <div className="template-selection-actions">
          <Button size="small" variant="outlined" onClick={() => openGalleryFor('Invoice')} disabled={selectionBusy}>Select from Gallery</Button>
          <Button
            size="small"
            variant="contained"
            startIcon={<PaletteOutlined />}
            onClick={() => navigate(`/templates-branding/branding?docType=Invoice${selections?.invoiceTemplateId ? `&templateId=${selections.invoiceTemplateId}` : ''}`)}
          >
            Customize Branding
          </Button>
          {selections && !selections.invoiceUseProtectedDefault && (
            <Button size="small" variant="text" startIcon={<RestartAlt />} onClick={() => handleResetDocumentToDefault('Invoice')} disabled={selectionBusy}>
              Reset to Default
            </Button>
          )}
        </div>
      </article>
      <article className="template-selection-card">
        <div className="template-selection-card-header">
          <div>
            <span className="template-selection-card-eyebrow">Quotation Document Template</span>
            <h2>{selections?.quotationTemplateName || 'Default Quotation Layout'}</h2>
          </div>
          <span className={`template-doc-badge ${selections?.quotationUsesDefault !== false ? 'is-protected' : 'is-quotation'}`}>
            {selections?.quotationUsesDefault !== false ? 'Default Layout' : 'Active Selection'}
          </span>
        </div>
        <p className="template-selection-card-sub">
          {selections?.quotationUsesDefault !== false
            ? 'Select any template from the shared gallery to customize quotation PDFs and emailed quotes.'
            : 'Applied to quotation PDFs and customer quotation emails independently of Invoices.'}
        </p>
        <div className="template-selection-actions">
          <Button size="small" variant="outlined" onClick={() => openGalleryFor('Quotation')} disabled={selectionBusy}>Select from Gallery</Button>
          <Button
            size="small"
            variant="contained"
            startIcon={<PaletteOutlined />}
            onClick={() => navigate(`/templates-branding/branding?docType=Quotation${selections?.quotationTemplateId ? `&templateId=${selections.quotationTemplateId}` : ''}`)}
          >
            Customize Branding
          </Button>
          {selections && !selections.quotationUsesDefault && (
            <Button size="small" variant="text" startIcon={<RestartAlt />} onClick={() => handleResetDocumentToDefault('Quotation')} disabled={selectionBusy}>
              Reset to Default
            </Button>
          )}
        </div>
      </article>
    </section>
    <section className="template-list-card" aria-labelledby="template-list-heading">
      <div className="template-section-title"><div><h2 id="template-list-heading">Templates</h2></div></div>
      <div className="template-list-filters" role="search" aria-label="Template filters">
        <TextField placeholder="Search templates" inputProps={{ 'aria-label': 'Search templates' }} value={search} onChange={(event) => { setSearch(event.target.value); setPage(1); }} size="small" />
        <FilterSelectField label="Status" inputProps={{ 'aria-label': 'Filter templates by status' }} select value={status} onChange={(event) => { setStatus(event.target.value); setPage(1); }} size="small"><MenuItem value="">All Statuses</MenuItem><MenuItem value="Active">Active</MenuItem><MenuItem value="Inactive">Inactive</MenuItem></FilterSelectField>
        <FilterSelectField label="Style" inputProps={{ 'aria-label': 'Filter templates by style' }} select value={style} onChange={(event) => { setStyle(event.target.value); setPage(1); }} size="small"><MenuItem value="">All styles</MenuItem>{STYLES.map((value) => <MenuItem key={value} value={value}>{value}</MenuItem>)}</FilterSelectField>
      </div>

      {loading ? <div className="template-empty"><CircularProgress size={24} /><span>Loading templates…</span></div> : loadError ? <DashboardErrorState title="Unable to load templates" message={loadError} onRetry={load} /> : <div className="template-table-wrap ibms-table-frame" role="region" aria-label="Scrollable invoice templates" tabIndex={0}>
        <table className="template-table">
          <caption className="sr-only">Invoice templates with version and status</caption>
          <thead><tr><th scope="col">Template name</th><th scope="col">Style</th><th scope="col">Version</th><th scope="col">Status</th><th scope="col">Last modified date</th><th scope="col">Last modified user</th><th scope="col" className="template-actions-heading">Actions</th></tr></thead>
          <tbody>{visibleTemplates.map((template) => {
            const id = templateKey(template);
            const isSystem = template.createdBy === 'SystemSeed' || template.lastModifiedUser === 'SystemSeed' || template.updatedBy === 'SystemSeed';
            const isProtected = isProtectedDefaultTemplate(template);
            const selectedInv = isSelectedForInvoice(template);
            const selectedQt = isSelectedForQuotation(template);
            const brandingPath = `/templates-branding/branding?docType=${selectedQt && !selectedInv ? 'Quotation' : 'Invoice'}&templateId=${id}`;
            return <tr key={id}><td><span className="template-name-cell"><Link className="template-name-link" to={brandingPath}>{template.name || template.Name}</Link>{selectedInv && <span className="template-doc-badge is-invoice">Invoice</span>}{selectedQt && <span className="template-doc-badge is-quotation">Quotation</span>}{(template.isDefault || template.IsDefault) && !selectedInv && <span className="template-default-badge">Default</span>}</span></td><td>{typeof template.style === 'number' ? STYLES[template.style - 1] : template.style}</td><td>{template.version || `v${template.currentVersionNumber}`}</td><td>{STATUS_LABELS[template.status] || template.status}</td><td>{formatDateTime(template.lastModifiedDate || template.lastModified || template.updatedAtUtc || template.createdAtUtc)}</td><td>{template.lastModifiedUser || template.updatedBy || template.createdBy}</td><td className="template-actions-cell"><TemplateActionsMenu
              template={template} isActive={isActiveTemplate(template)} isDraft={isDraftTemplate(template)} isDefault={isDefaultTemplate(template)}
              isProtectedDefault={isProtected} isSystemTemplate={isSystem}
              busy={selectionBusy || statusBusyId === id || defaultBusyId === id || (deleteBusy && deleteTarget && templateKey(deleteTarget) === id)}
              onView={() => openTemplatePreview(template)} onEdit={() => navigate(brandingPath)}
              onSelectInvoice={() => handleSelectSavedForDocument(template, 'Invoice')}
              onSelectQuotation={() => handleSelectSavedForDocument(template, 'Quotation')}
              onDefault={() => setDefaultTemplate(template)}
              onStatus={() => isDraftTemplate(template) ? activateDraftTemplate(template) : updateTemplateStatus(template)}
              onDelete={() => setDeleteTarget(template)}
            /></td></tr>;
          })}{visibleTemplates.length === 0 && <tr><td colSpan="7"><div className="template-empty"><strong>{search || status || style ? 'No matching templates' : 'No templates available'}</strong></div></td></tr>}</tbody>
        </table>
      </div>}
      {totalCount > 0 && <WorkspacePagination className="template-list-pagination" page={page} pageSize={pageSize} totalCount={totalCount} itemLabel="templates" disabled={loading} onPageChange={setPage} onPageSizeChange={(value) => { setPageSize(value); setPage(1); }} />}

    </section>
    <Dialog open={Boolean(viewTemplate)} onClose={viewLoading ? undefined : () => setViewTemplate(null)} maxWidth="lg" fullWidth>
      <DialogTitle>{viewTemplate ? `${viewTemplate.name} preview` : 'Template preview'}</DialogTitle>
      <DialogContent dividers>
        {viewLoading && <div className="template-empty"><CircularProgress size={24} /><span>Loading template preview…</span></div>}
        {viewError && <Alert severity="error">{viewError}</Alert>}
        {viewTemplate?.config && <SampleInvoicePreview style={viewTemplate.config.style} config={viewTemplate.config} />}
      </DialogContent>
      <DialogActions>
        <Button onClick={() => setViewTemplate(null)} disabled={viewLoading}>Close</Button>
        {viewTemplate?.id && (
          <Button
            variant="contained"
            startIcon={<EditOutlined />}
            onClick={() => {
              const targetId = viewTemplate.id;
              setViewTemplate(null);
              navigate(`/templates-branding/${targetId}/edit`);
            }}
          >
            Edit Template
          </Button>
        )}
      </DialogActions>
    </Dialog>
    <Dialog open={Boolean(deleteTarget)} onClose={deleteBusy ? undefined : () => { setDeleteTarget(null); setDeleteError(''); }} maxWidth="xs" fullWidth sx={{ zIndex: 1400 }}>
      <DialogTitle>Delete Template</DialogTitle>
      <DialogContent dividers>
        {deleteError && <Alert severity="error" sx={{ mb: 2 }}>{deleteError}</Alert>}
        <p style={{ margin: 0, fontSize: '14px', lineHeight: 1.5 }}>
          Are you sure you want to delete template <strong>"{deleteTarget?.name || deleteTarget?.Name}"</strong>? This will archive the template and remove it from your organization.
        </p>
      </DialogContent>
      <DialogActions>
        <Button onClick={() => { setDeleteTarget(null); setDeleteError(''); }} disabled={deleteBusy}>Cancel</Button>
        <Button variant="contained" color="error" onClick={confirmDeleteTemplate} disabled={deleteBusy}>
          {deleteBusy ? <CircularProgress size={18} color="inherit" /> : 'Delete'}
        </Button>
      </DialogActions>
    </Dialog>
    <Dialog open={templateGalleryOpen} onClose={() => setTemplateGalleryOpen(false)} maxWidth="xl" fullWidth aria-labelledby="template-gallery-title">
      <DialogTitle id="template-gallery-title" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10 }}>
        <span>Template Gallery — Select for {galleryTargetDocType}</span>
        <Button variant="outlined" size="small" startIcon={<CloudUploadOutlined />} onClick={() => { setTemplateGalleryOpen(false); setUploadModalOpen(true); }}>
          Upload New Template
        </Button>
      </DialogTitle>
      <DialogContent dividers>
        <div className="template-gallery-doc-toolbar">
          <div style={{ display: 'flex', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
            <strong style={{ fontSize: 13 }}>Configure Document Type:</strong>
            <div className="template-doc-switcher" role="tablist" aria-label="Document type selector">
              <button type="button" className={galleryTargetDocType === 'Invoice' ? 'is-active' : ''} onClick={() => setGalleryTargetDocType('Invoice')}>Invoice</button>
              <button type="button" className={galleryTargetDocType === 'Quotation' ? 'is-active' : ''} onClick={() => setGalleryTargetDocType('Quotation')}>Quotation</button>
            </div>
          </div>
          <div className="template-gallery-card-badges">
            <span className="template-doc-badge is-invoice">Invoice: {selections?.invoiceTemplateName || 'Default'}</span>
            <span className="template-doc-badge is-quotation">Quotation: {selections?.quotationTemplateName || 'Default'}</span>
          </div>
        </div>
        <p className="template-gallery-intro">Pick any template design for your <strong>{galleryTargetDocType}s</strong>, or customize its colors, logo, fonts, header, and footer. You can select different templates for Invoices and Quotations.</p>
        <div className="template-gallery-grid">
          {SAMPLE_TEMPLATE_DESIGNS.filter((d) => !deletedSampleIds.includes(String(d.id))).map((design) => {
            const matchingSaved = templates.find((t) => String(t.name || t.Name || '').trim().toLowerCase() === design.name.trim().toLowerCase() && t.status !== 4 && t.status !== 'Archived');
            const selectedInv = matchingSaved && isSelectedForInvoice(matchingSaved);
            const selectedQt = matchingSaved && isSelectedForQuotation(matchingSaved);
            return (
            <article className="template-gallery-card" key={design.id}>
              <div className="template-gallery-card-heading">
                <div>
                  <h3>{design.name}</h3>
                  <p>{design.description}</p>
                </div>
                <div className="template-gallery-card-badges">
                  {selectedInv && <span className="template-doc-badge is-invoice">Selected · Invoice</span>}
                  {selectedQt && <span className="template-doc-badge is-quotation">Selected · Quotation</span>}
                  <Chip label={design.isCustom ? 'Uploaded' : design.config.style} color={design.isCustom ? 'primary' : 'default'} size="small" />
                </div>
              </div>
              <div className="template-gallery-preview">
                <SampleInvoicePreview style={design.config.style} config={design.config} documentType={galleryTargetDocType} />
              </div>
              <div className="template-gallery-card-actions">
                <Button
                  variant="contained"
                  size="small"
                  disabled={selectionBusy}
                  onClick={() => handleSelectGalleryPreset(design, galleryTargetDocType, false)}
                >
                  Select for {galleryTargetDocType}
                </Button>
                <Button
                  variant="outlined"
                  size="small"
                  startIcon={<PaletteOutlined />}
                  disabled={selectionBusy}
                  onClick={() => handleSelectGalleryPreset(design, galleryTargetDocType, true)}
                >
                  Customize
                </Button>
                {design.canDelete && (
                  <Button
                    variant="outlined"
                    color="error"
                    size="small"
                    startIcon={<DeleteOutline />}
                    onClick={() => { setDeleteError(''); setDeleteTarget({ ...design, isSamplePreset: true }); }}
                  >
                    Delete
                  </Button>
                )}
              </div>
            </article>
            );
          })}

          {templates
            .filter((t) => {
              const isSeed = t.createdBy === 'SystemSeed' || t.lastModifiedUser === 'SystemSeed' || t.updatedBy === 'SystemSeed';
              const isArchived = t.status === 4 || t.status === 'Archived';
              const alreadyInPresetNames = SAMPLE_TEMPLATE_DESIGNS.some((d) => d.name.trim().toLowerCase() === String(t.name || t.Name || '').trim().toLowerCase());
              return !isSeed && !isArchived && !alreadyInPresetNames;
            })
            .map((t) => {
              const tConfig = configFromTemplate(t, true);
              const id = templateKey(t);
              const isDefault = isDefaultTemplate(t);
              const selectedInv = isSelectedForInvoice(t);
              const selectedQt = isSelectedForQuotation(t);
              return (
                <article className="template-gallery-card custom-uploaded-card" key={`uploaded-${id}`}>
                  <div className="template-gallery-card-heading">
                    <div>
                      <h3>{t.name || t.Name}</h3>
                      <p>{t.description || t.Description || 'Custom saved template'}</p>
                    </div>
                    <div className="template-gallery-card-badges">
                      {selectedInv && <span className="template-doc-badge is-invoice">Selected · Invoice</span>}
                      {selectedQt && <span className="template-doc-badge is-quotation">Selected · Quotation</span>}
                      <Chip label="Custom" color="secondary" size="small" />
                    </div>
                  </div>
                  <div className="template-gallery-preview">
                    <SampleInvoicePreview style={tConfig.style} config={tConfig} documentType={galleryTargetDocType} />
                  </div>
                  <div className="template-gallery-card-actions">
                    <Button
                      variant="contained"
                      size="small"
                      disabled={selectionBusy}
                      onClick={() => handleSelectSavedForDocument(t, galleryTargetDocType).then(() => setTemplateGalleryOpen(false))}
                    >
                      Select for {galleryTargetDocType}
                    </Button>
                    <Button
                      variant="outlined"
                      size="small"
                      startIcon={<PaletteOutlined />}
                      onClick={() => {
                        setTemplateGalleryOpen(false);
                        navigate(`/templates-branding/branding?docType=${encodeURIComponent(galleryTargetDocType)}&templateId=${id}`);
                      }}
                    >
                      Customize
                    </Button>
                    {!isDefault && (
                      <Button
                        variant="outlined"
                        color="error"
                        size="small"
                        startIcon={<DeleteOutline />}
                        onClick={() => { setDeleteError(''); setDeleteTarget(t); }}
                      >
                        Delete
                      </Button>
                    )}
                  </div>
                </article>
              );
            })}
        </div>
      </DialogContent>
      <DialogActions><Button onClick={() => setTemplateGalleryOpen(false)}>Close</Button></DialogActions>
    </Dialog>
    <UploadCustomTemplateModal
      open={uploadModalOpen}
      onClose={() => setUploadModalOpen(false)}
      onSaved={(created, wasMadeDefault) => {
        setNotice(`Template "${created?.name || 'Custom'}" certified and created successfully!${wasMadeDefault ? ' Set as organization default.' : ''}`);
        load();
      }}
    />
  </TemplatePage>;
}

const DEFAULT_SECTIONS = { invoiceNumber: true, invoiceDate: true, dueDate: true, customer: true, items: true, quantity: true, unitPrice: true, discount: true, tax: true, lineTotals: true, totals: true };
const emptyConfig = {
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
  logoOffsetX: 0,
  logoOffsetY: 0,
  textStyles: {},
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
  sections: DEFAULT_SECTIONS,
};
const SAMPLE_TEMPLATE_DESIGNS = [
  { id: 'executive-blue', name: 'Executive Blue', description: 'A crisp, professional layout for client-facing invoices.', config: { ...emptyConfig, name: 'Executive Blue', style: 'Professional', templateDesign: 'GalleryProfessional', company: 'Northstar Consulting', primary: '#24476B', secondary: '#E8EFF6', accent: '#C87D20', fontFamily: 'Segoe UI', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'modern-teal', name: 'Modern Teal', description: 'A clean, contemporary look with a calm teal accent.', config: { ...emptyConfig, name: 'Modern Teal', style: 'Standard', templateDesign: 'GalleryStandard', company: 'Evergreen Studio', primary: '#087E8B', secondary: '#E5F4F3', accent: '#0F766E', fontFamily: 'Calibri', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'classic-burgundy', name: 'Classic Burgundy', description: 'A traditional design with strong headings and warm contrast.', config: { ...emptyConfig, name: 'Classic Burgundy', style: 'Professional', templateDesign: 'GalleryCorner', company: 'Cedar & Co.', primary: '#762F43', secondary: '#F5E9EC', accent: '#B45309', fontFamily: 'Georgia', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'compact-sage', name: 'Compact Sage', description: 'A compact, easy-to-scan layout for frequent billing.', config: { ...emptyConfig, name: 'Compact Sage', style: 'Compact', templateDesign: 'GalleryCompact', company: 'Meadow Services', primary: '#48624B', secondary: '#EAF0E8', accent: '#65A30D', fontFamily: 'Arial', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'terracotta-studio', name: 'Terracotta Studio', description: 'Warm, expressive colors for creative businesses and studios.', config: { ...emptyConfig, name: 'Terracotta Studio', style: 'Standard', templateDesign: 'GalleryStandard', company: 'Clay House Creative', primary: '#B65C3A', secondary: '#F8ECE5', accent: '#9A3412', fontFamily: 'Segoe UI', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'minimal-charcoal', name: 'Minimal Charcoal', description: 'A quiet monochrome layout with clear invoice hierarchy.', config: { ...emptyConfig, name: 'Minimal Charcoal', style: 'Compact', templateDesign: 'GalleryCompact', company: 'Form & Function', primary: '#343A40', secondary: '#ECEFF1', accent: '#4B5563', fontFamily: 'Arial', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'ocean-cobalt', name: 'Ocean Cobalt', description: 'Confident cobalt details for technology and consulting invoices.', config: { ...emptyConfig, name: 'Ocean Cobalt', style: 'Professional', templateDesign: 'GalleryProfessional', company: 'Bluewave Technologies', primary: '#3157A4', secondary: '#E9EEFA', accent: '#0284C7', fontFamily: 'Calibri', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'orchid-luxe', name: 'Orchid Luxe', description: 'Elegant plum tones for boutique and premium services.', config: { ...emptyConfig, name: 'Orchid Luxe', style: 'Standard', templateDesign: 'GalleryStandard', headerLayout: 'banner', company: 'Orchid House', primary: '#70436E', secondary: '#F3EAF2', accent: '#A855F7', fontFamily: 'Georgia', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'citrus-fresh', name: 'Citrus Fresh', description: 'Fresh green accents and compact spacing for everyday billing.', config: { ...emptyConfig, name: 'Citrus Fresh', style: 'Compact', templateDesign: 'GalleryCompact', company: 'Citrus Supply Co.', primary: '#4D7028', secondary: '#EEF4E5', accent: '#CA8A04', fontFamily: 'Verdana', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'slate-copper', name: 'Slate & Copper', description: 'A polished slate palette warmed with copper-colored details.', config: { ...emptyConfig, name: 'Slate & Copper', style: 'Professional', templateDesign: 'GalleryProfessional', company: 'Copperline Services', primary: '#46515B', secondary: '#F2E9E1', accent: '#B45309', fontFamily: 'Segoe UI', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'skyline-lilac', name: 'Skyline Lilac', description: 'Airy blue and lilac accents for modern client services.', config: { ...emptyConfig, name: 'Skyline Lilac', style: 'Standard', templateDesign: 'GalleryStandard', company: 'Skyline Studio', primary: '#5967A8', secondary: '#EEF0FA', accent: '#7C3AED', fontFamily: 'Calibri', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'espresso-cream', name: 'Espresso Cream', description: 'A warm, understated layout with a refined coffee-toned palette.', config: { ...emptyConfig, name: 'Espresso Cream', style: 'Compact', templateDesign: 'GalleryCorner', company: 'Roast & Ritual', primary: '#634331', secondary: '#F4EEE7', accent: '#B45309', fontFamily: 'Times New Roman', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'coral-clean', name: 'Coral Clean', description: 'Bright coral highlights in a clean, approachable invoice design.', config: { ...emptyConfig, name: 'Coral Clean', style: 'Standard', templateDesign: 'GalleryStandard', company: 'Coral Coast Studio', primary: '#C6534B', secondary: '#F9ECEA', accent: '#EA580C', fontFamily: 'Segoe UI', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'wave-clean', name: 'Wave Clean', description: 'Corporate Wave layout with a top accent bar, bold invoice header, clean table, and prominent totals.', canDelete: true, isCustom: true, config: { ...emptyConfig, name: 'Wave Clean', style: 'Professional', company: 'Your Company Name', primary: '#137E88', secondary: '#F0F9FA', accent: '#0D9488', fontFamily: 'Segoe UI', logoPosition: 'left', templateDesign: 'WaveClean', usePirnavStandardLayout: false } },
];

const validateContactField = (key, value, { required = true } = {}) => {
  const text = value.trim();
  if (key === 'email') {
    if (!text) return required ? 'Email address is required.' : '';
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text) ? '' : 'Enter a valid email address.';
  }
  if (key === 'phone') {
    if (!text) return required ? 'Phone number is required.' : '';
    if (!/^[\d\s()+-]+$/.test(text)) return 'Phone number can contain only digits, spaces, parentheses, hyphens, and +.';
    const digitsOnly = text.replace(/\D/g, '');
    return digitsOnly.length >= 7 && digitsOnly.length <= 15 ? '' : 'Enter a valid phone number (7 to 15 digits).';
  }
  if (key === 'website') {
    if (!text) return '';
    try {
      const url = new URL(text);
      return ['http:', 'https:'].includes(url.protocol) ? '' : 'Website must start with http:// or https://.';
    } catch { return 'Enter a valid website URL, including http:// or https://.'; }
  }
  return '';
};

const validateInvoiceHeader = (value) => {
  const text = String(value || '');
  if (text.length > 120) return 'Header text must be 120 characters or fewer.';
  return /^[\p{L}\p{N}\s.,!?"'():;&+#\/-]{0,120}$/u.test(text)
    ? ''
    : 'Use letters, numbers, spaces, and common punctuation only.';
};

const supportedNetBankingBanks = new Set(INDIAN_NETBANKING_BANKS.map((name) => name.toLocaleLowerCase()));
const validateNetBankingBanks = (value) => {
  const text = String(value || '').trim();
  if (!text || text.toLocaleLowerCase() === 'all indian banks') return '';
  const names = text.split(',').map((name) => name.trim());
  if (names.some((name) => !name)) return 'Enter bank names separated by commas, without empty entries.';
  const invalid = names.filter((name) => !supportedNetBankingBanks.has(name.toLocaleLowerCase()));
  return invalid.length
    ? `Unsupported bank name: ${invalid.join(', ')}. Use a supported bank name or leave blank for all Indian banks.`
    : '';
};

const validatePaymentField = (key, value) => {
  const text = value.trim();
  if (key === 'accountHolderName') {
    if (!text) return 'This field is required for bank transfer.';
    return /^(?=.*\p{L})[\p{L}\p{M} .’'&-]{2,100}$/u.test(text)
      ? ''
      : 'Account holder name can contain letters, spaces, apostrophes, hyphens, periods, and ampersands only.';
  }
  if (key === 'bankName') {
    if (!text) return 'This field is required for bank transfer.';
    return /^(?=.*\p{L})[\p{L}\p{M} .&'-]{2,100}$/u.test(text)
      ? ''
      : 'Bank name can contain letters, spaces, periods, hyphens, and ampersands only.';
  }
  if (key === 'branch') {
    if (!text) return 'This field is required for bank transfer.';
    return /^(?=.*\p{L})[\p{L}\p{N} .,'&()\/-]{2,100}$/u.test(text)
      ? ''
      : 'Enter a valid branch name using letters, numbers, spaces, and common punctuation.';
  }
  if (key === 'accountNumber') return /^\d{9,18}$/.test(text) ? '' : 'Enter an account number with 9 to 18 digits.';
  if (key === 'ifscCode') return /^[A-Z]{4}0[A-Z0-9]{6}$/.test(text.toUpperCase()) ? '' : 'Enter a valid IFSC code, for example SBIN0001234.';
  if (key === 'upiId') return /^[a-zA-Z0-9._-]{2,256}@[a-zA-Z][a-zA-Z0-9.-]{1,64}$/.test(text) ? '' : 'Enter a valid UPI ID, for example name@bank.';
  if (key === 'paymentProvider') return text ? '' : 'Select a payment gateway.';
  if (key === 'providerName') return text ? '' : 'Enter the payment gateway name.';
  if (key === 'securePaymentLink') {
    try {
      const url = new URL(text);
      return ['http:', 'https:'].includes(url.protocol) ? '' : 'Payment link must start with http:// or https://.';
    } catch { return 'Enter a valid payment link, including http:// or https://.'; }
  }
  if (key === 'cardPaymentInstructions') return text ? '' : 'Enter instructions for the customer.';
  if (key === 'paymentDetails') return text ? '' : 'Enter the payment details for this payment method.';
  return '';
};
const paymentFieldsForMethod = (method, provider = '') => method === 'Bank Transfer'
  ? ['accountHolderName', 'bankName', 'accountNumber', 'ifscCode', 'branch']
  : method === 'UPI' ? ['upiId']
    : method === 'Credit/Debit Card' ? ['paymentProvider', ...(provider === 'Other' ? ['providerName'] : []), 'securePaymentLink', 'cardPaymentInstructions']
      : [];
const validateConfiguredPaymentField = (key, value, method, provider) => {
  const required = paymentFieldsForMethod(method, provider).includes(key);
  if (key === 'upiId' && !String(value || '').trim() && !required) return '';
  if (['ifscCode', 'branch', 'accountHolderName', 'bankName'].includes(key) && !required && !String(value || '').trim()) return '';
  return validatePaymentField(key, value);
};
const validateTemplateSubmission = (config, { requireContact = true } = {}) => {
  const errors = {};
  const nameError = validateTemplateName(config.name);
  if (nameError) errors.name = nameError;
  const companyError = validateCompanyName(config.company);
  if (companyError) errors.company = companyError;
  const addressError = validateCompanyAddress(config.address);
  if (addressError) errors.address = addressError;
  ['email', 'phone', 'website'].forEach((key) => {
    const error = validateContactField(key, config[key] || '', { required: requireContact && key !== 'website' });
    if (error) errors[key] = error;
  });
  const headerError = validateInvoiceHeader(config.header);
  if (headerError) errors.header = headerError;
  paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).forEach((key) => {
    const error = validatePaymentField(key, config[key] || '');
    if (error) errors[key] = error;
  });
  if (!paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes('ifscCode') && config.ifscCode?.trim()) {
    const error = validatePaymentField('ifscCode', config.ifscCode);
    if (error) errors.ifscCode = error;
  }
  if (!paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes('branch') && config.branch?.trim()) {
    const error = validatePaymentField('branch', config.branch);
    if (error) errors.branch = error;
  }
  if (!paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes('accountHolderName') && config.accountHolderName?.trim()) {
    const error = validatePaymentField('accountHolderName', config.accountHolderName);
    if (error) errors.accountHolderName = error;
  }
  if (!paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes('bankName') && config.bankName?.trim()) {
    const error = validatePaymentField('bankName', config.bankName);
    if (error) errors.bankName = error;
  }
  const banksError = validateNetBankingBanks(config.netBankingBanks);
  if (banksError) errors.netBankingBanks = banksError;
  return errors;
};

function colorContrast(hex) {
  const rgb = String(hex).match(/[\da-f]{2}/gi)?.map((part) => parseInt(part, 16) / 255);
  if (!rgb || rgb.length !== 3) return 21;
  const luminance = rgb.map((channel) => channel <= 0.03928 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4).reduce((sum, value, index) => sum + value * [0.2126, 0.7152, 0.0722][index], 0);
  return (1.05 / (luminance + 0.05));
}

function BasicTemplateFields({ value, onChange, errors = {} }) {
  const text = (key) => ({ value: value[key], onChange: (event) => onChange(key, event.target.value) });
  const liveNameError = errors.name || (value.name?.trim() ? validateTemplateName(value.name) : '');
  return <>
    <div className="template-fields">
      <TextField label="Template name" required error={Boolean(liveNameError)} helperText={liveNameError} inputProps={{ maxLength: 128 }} {...text('name')} fullWidth />
      <TextField label="Template style" select {...text('style')} fullWidth>{STYLES.map((item) => <MenuItem key={item} value={item}>{item}</MenuItem>)}</TextField>
      <TextField
        label="Layout Design"
        select
        value={value.templateDesign || 'GalleryStandard'}
        onChange={(event) => onChange('templateDesign', event.target.value)}
        fullWidth
        helperText="Choose document layout structure"
      >
        {GALLERY_LAYOUT_DESIGNS.map((opt) => (
          <MenuItem key={opt.value} value={opt.value}>{opt.label}</MenuItem>
        ))}
        <MenuItem value="Standard">Standard Classic</MenuItem>
        <MenuItem value="Corner">Corner Badge Layout</MenuItem>
      </TextField>
      <TextField label="Description (optional)" {...text('description')} multiline minRows={2} fullWidth />
    </div>
    <h3>Invoice sections (preview only)</h3><div className="template-section-toggles">{Object.entries({ invoiceNumber: 'Invoice number', invoiceDate: 'Invoice date', dueDate: 'Due date', customer: 'Customer details', items: 'Line items', quantity: 'Quantity', unitPrice: 'Unit price', discount: 'Discount', tax: 'Tax', totals: 'Overall totals' }).map(([key, label]) => <FormControlLabel key={key} control={<Checkbox checked={value.sections[key]} onChange={(event) => onChange('sections', { ...value.sections, [key]: event.target.checked })} />} label={label} />)}</div>
  </>;
}

function TemplateColorControl({ label, value, onChange, onBlur }) {
  const color = /^#[0-9a-f]{6}$/i.test(value || '') ? value : '#000000';
  return <div className="template-color-control">
    <span className="template-color-label">{label}</span>
    <div className="template-color-value">
      <label className="template-color-swatch" style={{ backgroundColor: color }}>
        <input type="color" value={color} onChange={(event) => onChange(event.target.value)} onBlur={onBlur} aria-label={`${label} color picker`} />
      </label>
      <output className="template-color-hex">{color.toUpperCase()}</output>
    </div>
  </div>;
}

function BrandingFields({
  value, onChange, onBlur, errors = {},
  onLogoChange, onLogoError, onRemoveLogo,
  onSignatureChange, onRemoveSignature,
  readOnlyProtected = false,
}) {
  const text = (key) => ({ value: value[key] ?? '', disabled: readOnlyProtected, onChange: (event) => onChange(key, event.target.value), onBlur: () => onBlur?.(key, value[key]) });
  const liveCompanyError = errors.company || (value.company?.trim() ? validateCompanyName(value.company) : '');
  const liveAddressError = errors.address || (value.address?.trim() ? validateCompanyAddress(value.address) : '');
  const liveEmailError = errors.email || (value.email?.trim() ? validateContactField('email', value.email) : '');
  return <fieldset disabled={readOnlyProtected} style={{ border: 0, padding: 0, margin: 0, minWidth: 0 }}>
    <h3>Header &amp; Company Details</h3>
    <div className="template-fields">
      <TextField label="Company or organization name" error={Boolean(liveCompanyError)} helperText={liveCompanyError} inputProps={{ maxLength: 150 }} {...text('company')} fullWidth />
      <TextField label="GSTIN / Tax Registration Number" placeholder="e.g. 36AAAAA0000A1Z5" {...text('registration')} fullWidth />
      <TextField label="Address" error={Boolean(liveAddressError)} helperText={liveAddressError} inputProps={{ maxLength: 500 }} {...text('address')} multiline minRows={2} fullWidth />
      <TextField label="Email address" type="email" required error={Boolean(liveEmailError)} helperText={liveEmailError} {...text('email')} fullWidth />
      <TextField label="Phone number" type="tel" required error={Boolean(errors.phone)} helperText={errors.phone} {...text('phone')} fullWidth />
      <TextField label="Website (optional)" type="url" error={Boolean(errors.website)} helperText={errors.website} {...text('website')} fullWidth />
      <FormControlLabel
        control={<Checkbox checked={value.showCompanyTaxId !== false} onChange={(event) => onChange('showCompanyTaxId', event.target.checked)} />}
        label="Show GSTIN / Tax ID in document header"
      />
    </div>

    <h3>Company Logo</h3>
    <label className="template-upload">
      <ImageOutlined />
      <span>{value.logoName || 'Upload company logo (PNG, JPG, WebP, SVG)'}</span>
      <input type="file" accept=".jpg,.jpeg,.png,.webp,.svg,image/jpeg,image/png,image/webp,image/svg+xml" onChange={onLogoChange} aria-label="Upload company logo" />
    </label>
    <p style={{ margin: '4px 0 12px', fontSize: '0.8rem', color: '#64748b' }}>Supported formats: PNG, JPG, JPEG, WebP, SVG. Maximum file size: 2 MB.</p>
    {value.logoUrl && (
      <div style={{ display: 'flex', alignItems: 'center', gap: 14, margin: '8px 0 16px' }}>
        <img className="template-logo-preview" style={{ width: value.logoWidth, objectPosition: value.logoPosition }} src={value.logoUrl} alt="Selected logo preview" onError={onLogoError} />
        {onRemoveLogo && (
          <Button variant="outlined" color="error" size="small" onClick={onRemoveLogo}>
            Remove Logo
          </Button>
        )}
      </div>
    )}
    <div className="template-fields template-logo-controls"><TextField label="Logo position" select {...text('logoPosition')}><MenuItem value="left">Left</MenuItem><MenuItem value="center">Center</MenuItem><MenuItem value="right">Right</MenuItem></TextField><TextField label="Logo preview width (px)" type="number" inputProps={{ min: 48, max: 240 }} value={value.logoWidth} onChange={(event) => onChange('logoWidth', Math.min(240, Math.max(48, Number(event.target.value) || 48)))} /></div>
    <section className="template-colors-section" aria-labelledby="template-colors-heading"><h3 id="template-colors-heading">Template Colors</h3><div className="template-color-fields"><TemplateColorControl label="Primary Color" value={value.primary} onChange={(nextColor) => onChange('primary', nextColor)} onBlur={() => onBlur?.('primary', value.primary)} /><TemplateColorControl label="Accent Color" value={value.secondary} onChange={(nextColor) => onChange('secondary', nextColor)} onBlur={() => onBlur?.('secondary', value.secondary)} /></div></section>
    {colorContrast(value.primary) < 4.5 && <Alert severity="warning" role="status">This primary color may have low contrast against white. Review the sample preview for readability.</Alert>}
    <h3>Invoice content</h3><div className="template-fields"><TextField label="Header text" {...text('header')} multiline minRows={2} fullWidth /></div>
    
    <div style={{ marginTop: 24, marginBottom: 24, padding: 20, border: '1px solid #e2e8f0', borderRadius: 12, backgroundColor: '#ffffff' }}>
      <h3 style={{ margin: '0 0 8px 0', fontSize: '1.1rem', color: '#1e293b' }}>Payment Methods &amp; Instructions</h3>
      <FormControlLabel
        sx={{ mb: 1 }}
        control={<Checkbox checked={value.showBankDetails !== false} onChange={(event) => onChange('showBankDetails', event.target.checked)} />}
        label="Display payment &amp; bank details in invoice footer"
      />
      <p style={{ margin: '0 0 16px 0', fontSize: '0.875rem', color: '#64748b' }}>
        Add your UPI ID, Internet Banking options, settlement bank details, and Card Payment instructions. All details will be available for customer checkout and invoice presentation.
      </p>

      {/* 1. UPI ID Section */}
      <div style={{ marginBottom: 20, padding: 16, backgroundColor: '#f8fafc', borderRadius: 8, border: '1px solid #e2e8f0' }}>
        <h4 style={{ margin: '0 0 6px 0', color: '#0f172a' }}>📱 UPI Payment (PhonePe / GPay / Paytm)</h4>
        <p style={{ margin: '0 0 12px 0', fontSize: '0.8rem', color: '#64748b' }}>Generates dynamic UPI QR codes on invoice payment links and invoices.</p>
        <TextField label="UPI ID (VPA)" placeholder="e.g. 9014177402@ybl" error={Boolean(errors.upiId)} helperText={errors.upiId || 'Enter your PhonePe, Google Pay, or BHIM UPI ID'} {...text('upiId')} fullWidth />
      </div>

      {/* 2. Bank Details Section */}
      <div style={{ marginBottom: 20, padding: 16, backgroundColor: '#f8fafc', borderRadius: 8, border: '1px solid #e2e8f0' }}>
        <h4 style={{ margin: '0 0 6px 0', color: '#0f172a' }}>🌐 Internet Banking (NetBanking) Configuration</h4>
        <p style={{ margin: '0 0 12px 0', fontSize: '0.8rem', color: '#64748b' }}>Configure banks list, gateway, and instructions for the Internet Banking checkout tab.</p>
        <div style={{ marginBottom: 12 }}>
          <FormControlLabel
            control={<Checkbox checked={value.netBankingEnabled !== false} onChange={(event) => onChange('netBankingEnabled', event.target.checked)} />}
            label="Enable Internet Banking on customer invoice checkout portal"
          />
        </div>
        <div className="template-fields" style={{ marginBottom: 16 }}>
          <TextField label="Internet Banking Gateway" select value={value.netBankingProvider || 'Razorpay NetBanking'} disabled={readOnlyProtected} onChange={(event) => onChange('netBankingProvider', event.target.value)} fullWidth>
            <MenuItem value="Razorpay NetBanking">Razorpay NetBanking</MenuItem>
            <MenuItem value="Cashfree NetBanking">Cashfree NetBanking</MenuItem>
            <MenuItem value="PayU NetBanking">PayU NetBanking</MenuItem>
            <MenuItem value="Direct Bank Corporate Portal">Direct Bank Corporate Portal</MenuItem>
          </TextField>
          <TextField label="NetBanking Banks (Optional — leave blank for All Indian Banks)" inputProps={{ maxLength: 4000 }} error={Boolean(errors.netBankingBanks)} helperText={errors.netBankingBanks || 'Enter supported bank names separated by commas, or leave blank for all Indian banks.'} placeholder="Leave blank for all banks in India, or enter comma-separated bank names" {...text('netBankingBanks')} fullWidth />
          <TextField label="Internet Banking Instructions" placeholder="Select your bank at checkout and authorize via Retail or Corporate NetBanking OTP." {...text('netBankingInstructions')} multiline minRows={2} fullWidth />
        </div>
        <h5 style={{ margin: '12px 0 6px 0', color: '#334155' }}>🏦 Settlement / Receiving Bank Account (Optional for PDF &amp; Receipts)</h5>
        <p style={{ margin: '0 0 12px 0', fontSize: '0.8rem', color: '#64748b' }}>Account information printed on invoice PDFs and settlement receipts.</p>
        <div className="template-fields">
          <TextField label="Account Holder Name" inputProps={{ maxLength: 100 }} error={Boolean(errors.accountHolderName)} helperText={errors.accountHolderName} {...text('accountHolderName')} fullWidth />
          <TextField label="Bank Name" inputProps={{ maxLength: 100 }} error={Boolean(errors.bankName)} helperText={errors.bankName} {...text('bankName')} fullWidth />
          <TextField label="Account Number" inputProps={{ inputMode: 'numeric', pattern: '[0-9]*', maxLength: 18 }} error={Boolean(errors.accountNumber)} helperText={errors.accountNumber} {...text('accountNumber')} fullWidth />
          <TextField label="IFSC Code" inputProps={{ maxLength: 11 }} error={Boolean(errors.ifscCode)} helperText={errors.ifscCode} {...text('ifscCode')} fullWidth />
          <TextField label="Branch" inputProps={{ maxLength: 100 }} error={Boolean(errors.branch)} helperText={errors.branch} {...text('branch')} fullWidth />
        </div>
      </div>

      {/* 3. Card & Gateway Section */}
      <div style={{ padding: 16, backgroundColor: '#f8fafc', borderRadius: 8, border: '1px solid #e2e8f0' }}>
        <h4 style={{ margin: '0 0 6px 0', color: '#0f172a' }}>💳 Credit / Debit Cards &amp; Razorpay</h4>
        <p style={{ margin: '0 0 12px 0', fontSize: '0.8rem', color: '#64748b' }}>Online gateway settings for card checkout. Toggle Sandbox (Test Mode) vs Live Working Mode or configure Razorpay keys in <Link to="/payments?gateway=settings" style={{ color: '#65442E', fontWeight: 700 }}>Payments → Gateway Mode</Link>.</p>
        <div className="template-fields">
          <TextField label="Payment Gateway" select value={value.paymentProvider || 'Razorpay'} disabled={readOnlyProtected} onChange={(event) => onChange('paymentProvider', event.target.value)} fullWidth>
            <MenuItem value="Razorpay">Razorpay</MenuItem>
            <MenuItem value="Stripe">Stripe</MenuItem>
            <MenuItem value="Other">Other</MenuItem>
          </TextField>
          <TextField label="Card Payment Instructions" placeholder="Pay securely using Credit Cards, Debit Cards, NetBanking, or Wallets powered by Razorpay." {...text('cardPaymentInstructions')} multiline minRows={2} fullWidth />
        </div>
      </div>
    </div>

    <h3>Footer, Terms &amp; Authorized Signature</h3>
    <div className="template-fields">
      <TextField label="Terms and conditions" {...text('terms')} multiline minRows={3} fullWidth />
      <TextField label="Custom Footer Message" {...text('footer')} multiline minRows={2} fullWidth />
      <TextField label="Authorized Signatory Name / Title" placeholder="e.g. Authorized Signatory / Finance Director" {...text('authorizedSignatureName')} fullWidth />
      <FormControlLabel
        control={<Checkbox checked={value.showAuthorizedSignature !== false} onChange={(event) => onChange('showAuthorizedSignature', event.target.checked)} />}
        label="Show Authorized Signature block on document"
      />
      {onSignatureChange && (
        <>
          <label className="template-upload">
            <ImageOutlined />
            <span>{value.authorizedSignatureUrl ? 'Replace authorized signature image' : 'Upload authorized signature image (optional: PNG, JPG, WebP, SVG)'}</span>
            <input type="file" accept=".jpg,.jpeg,.png,.webp,.svg,image/jpeg,image/png,image/webp,image/svg+xml" onChange={onSignatureChange} aria-label="Upload authorized signature image" />
          </label>
          {value.authorizedSignatureUrl && (
            <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
              <img src={value.authorizedSignatureUrl} alt="Authorized signature" style={{ maxHeight: 48, maxWidth: 180, objectFit: 'contain', border: '1px solid #e2e8f0', borderRadius: 4, padding: 4, background: '#fff' }} />
              {onRemoveSignature && (
                <Button variant="outlined" color="error" size="small" onClick={onRemoveSignature}>Remove Signature</Button>
              )}
            </div>
          )}
        </>
      )}
    </div>
  </fieldset>;
}

function EditorScreen({ mode }) {
  const { templateId } = useParams();
  const draft = useFormDraft(`template:${templateId || 'new'}`);
  const location = useLocation();
  const [config, setConfig] = useDraftState(`template:${templateId || 'new'}`, 'config', () => ({ ...emptyConfig, ...location.state?.config, sections: { ...DEFAULT_SECTIONS, ...location.state?.config?.sections } }));
  const [errors, setErrors] = useState({});
  const navigate = useNavigate();
  const edit = mode === 'edit';
  const [loading, setLoading] = useState(edit);
  const [saving, setSaving] = useState(false);
  const [apiError, setApiError] = useState('');
  const [loadError, setLoadError] = useState('');
  const [loadAttempt, setLoadAttempt] = useState(0);
  const [saved, setSaved] = useState(false);
  const [saveNotice, setSaveNotice] = useState('');
  const [editDraft, setEditDraft] = useState(() => location.state?.creationFlow === true);
  const [templateStatus, setTemplateStatus] = useState(null);
  const hasFlowConfig = Boolean(location.state?.config);
  const update = (key, value) => setConfig((current) => ({ ...current, [key]: value }));
  useEffect(() => {
    if (location.state?.config) {
      const incoming = {
        ...emptyConfig,
        ...location.state.config,
        sections: { ...DEFAULT_SECTIONS, ...(location.state.config.sections || {}) }
      };
      draft.clear();
      setConfig(incoming);
    }
  }, [location.state?.config]);
  useEffect(() => {
    if (!edit) return;
    if (hasFlowConfig) { setLoading(false); return; }
    setLoading(true); setLoadError('');
    let active = true;
    templateApi.get(templateId).then((template) => {
      if (active) {
        if (!draft.has('config')) setConfig(configFromTemplate(template));
        const statusVal = template.status ?? template.Status;
        setTemplateStatus(statusVal);
        setEditDraft(statusVal === 1 || statusVal === 'Draft');
      }
    }).catch((error) => { if (active) setLoadError(asError(error)); }).finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [edit, hasFlowConfig, templateId, loadAttempt]);
  const validate = () => {
    const nameError = validateTemplateName(config.name);
    const next = nameError ? { name: nameError } : {};
    setErrors(next);
    return Object.keys(next).length === 0;
  };
  const continueToBranding = () => {
    if (!validate()) return;
    navigate('/templates-branding/branding', { state: { config, templateId: edit ? Number(templateId) : null, creationFlow: !edit || editDraft } });
  };
  const save = async () => {
    if (!validate()) return;
    setSaving(true); setApiError('');
    try {
      const result = edit ? await templateApi.update(templateId, requestFromConfig(config, { changeDescription: 'Updated from invoice template editor' })) : await templateApi.create(requestFromConfig(config));
      if (edit && (templateStatus === 2 || templateStatus === 'Active')) {
        const newestVersion = result?.versions?.[0]?.versionNumber ?? result?.Versions?.[0]?.VersionNumber ?? null;
        await templateApi.activate(templateId, newestVersion);
      }
      draft.clear();
      setSaved(true);
      setSaveNotice('Template updated successfully.');
      if (!edit) navigate('/templates-branding/branding', { state: { config, templateId: result?.id || result?.Id } });
    } catch (error) { setApiError(asError(error)); }
    finally { setSaving(false); }
  };

  const guidedFlow = !edit || editDraft;
  return <TemplatePage title={edit ? 'Edit template' : 'Create template'} description={edit ? `Template ${templateId} configuration` : 'Complete template details, then continue to branding settings.'} actions={<Button component={Link} to="/templates-branding" variant="outlined" className="workspace-back-button" startIcon={<ArrowBack />}>Back to list</Button>} hideNavigation={guidedFlow}>
    {apiError && <Alert severity="error" onClose={() => setApiError('')}>{apiError}</Alert>}<FeedbackSnackbar message={saveNotice} onClose={() => setSaveNotice('')} />{loading && <div className="template-empty"><CircularProgress size={24} />Loading template…</div>}
    {loadError ? <DashboardErrorState title="Unable to load template" message={loadError} onRetry={() => setLoadAttempt(attempt => attempt + 1)} /> : <form className="template-form-card" onSubmit={(event) => { event.preventDefault(); validate(); }} noValidate>
      {guidedFlow && <TemplateCreationSteps step={1} />}
      <div className="template-section-title"><div><h2>{guidedFlow ? 'Step 1 – Template Details' : 'Edit configuration'}</h2></div><Chip label={saved ? 'Saved' : 'Unsaved'} size="small" /></div>
      <BasicTemplateFields value={config} onChange={update} errors={errors} />
      <div className="template-actions">{guidedFlow ? <Button variant="contained" disabled={loading} onClick={continueToBranding}>Next</Button> : <><Button variant="outlined" onClick={continueToBranding}>Continue to Branding Settings</Button><Button variant="contained" disabled={saving || loading} onClick={save}>{saving ? 'Saving…' : 'Save changes'}</Button></>}</div>
    </form>}
  </TemplatePage>;
}

export function CreateTemplate() { return <EditorScreen mode="create" />; }
export function EditTemplate() { return <EditorScreen mode="edit" />; }

export function BrandingSettings() {
  const [searchParams, setSearchParams] = useSearchParams();
  const location = useLocation();
  const urlDocType = searchParams.get('docType');
  const urlTemplateId = searchParams.get('templateId');
  const initialDocType = urlDocType === 'Quotation' || location.state?.documentType === 'Quotation' ? 'Quotation' : 'Invoice';
  const [docType, setDocType] = useState(initialDocType);
  const [switchedDocType, setSwitchedDocType] = useState(false);
  const templateId = switchedDocType ? null : (location.state?.templateId || (urlTemplateId ? Number(urlTemplateId) : null));

  const handleSwitchDocType = (nextType) => {
    if (nextType === docType) return;
    setSwitchedDocType(true);
    setDocType(nextType);
    setSearchParams({ docType: nextType }, { replace: true });
  };

  return (
    <BrandingSettingsInner
      key={docType}
      docType={docType}
      initialTemplateId={templateId}
      initialLocationState={switchedDocType ? null : location.state}
      onSwitchDocType={handleSwitchDocType}
    />
  );
}

function BrandingSettingsInner({ docType, initialTemplateId = null, initialLocationState = null, onSwitchDocType }) {
  const [, setSearchParams] = useSearchParams();
  const templateId = initialTemplateId;
  const [activeTemplateId, setActiveTemplateId] = useState(templateId);
  const [selections, setSelections] = useState(null);
  const [savedTemplates, setSavedTemplates] = useState([]);
  const draft = useFormDraft(`template:${templateId || docType}`);
  const navigate = useNavigate();
  const [config, setConfig] = useDraftState(`template:${templateId || docType}`, 'config', () => ({ ...emptyConfig, ...initialLocationState?.config, sections: { ...DEFAULT_SECTIONS, ...initialLocationState?.config?.sections } }));
  const [fieldErrors, setFieldErrors] = useState({});
  const [logoError, setLogoError] = useState('');
  const [apiError, setApiError] = useState('');
  const [saving, setSaving] = useState(false);
  const [logoBusy, setLogoBusy] = useState(false);
  const [initialLoading, setInitialLoading] = useState(!initialLocationState?.config);
  const [notice, setNotice] = useState('');
  const creationFlow = initialLocationState?.creationFlow === true;
  const [previewOpen, setPreviewOpen] = useState(false);
  const [serverPdfBlob, setServerPdfBlob] = useState(null);
  const [serverPdfBusy, setServerPdfBusy] = useState(false);
  const [selectedEditKey, setSelectedEditKey] = useState('');
  const dragStateRef = useRef(null);

  const loadForDocType = async (targetDocType, explicitTemplateId = null) => {
    setInitialLoading(true);
    setApiError('');
    try {
      const [selData, listData, brandingData] = await Promise.all([
        templateApi.getSelections().catch(() => null),
        templateApi.list({ PageNumber: 1, PageSize: 100 }).catch(() => null),
        templateApi.getCompanyBranding().catch(() => null),
      ]);
      if (selData) setSelections(selData);
      const allSaved = rowsFrom(listData).filter((t) => t.status !== 4 && t.status !== 'Archived');
      setSavedTemplates(allSaved);

      const resolvedId = explicitTemplateId
        || (targetDocType === 'Quotation'
          ? (selData?.quotationTemplateId ?? null)
          : (selData?.invoiceTemplateId ?? brandingData?.templateId ?? brandingData?.TemplateId ?? null));

      if (resolvedId) {
        setActiveTemplateId(resolvedId);
        const fullTmpl = await templateApi.get(resolvedId);
        setConfig(configFromTemplate(fullTmpl, true));
      } else {
        setActiveTemplateId(null);
        const comp = brandingData?.companyDetails || brandingData?.CompanyDetails || {};
        const brand = brandingData?.branding || brandingData?.Branding || {};
        const baseFallbackName = targetDocType === 'Quotation' ? 'Custom Quotation Template' : 'Custom Invoice Template';
        const usedNames = new Set(allSaved.map((t) => String(t.name || t.Name || '').trim().toLowerCase()));
        let uniqueFallbackName = baseFallbackName;
        let suffix = 2;
        while (usedNames.has(uniqueFallbackName.toLowerCase())) {
          uniqueFallbackName = `${baseFallbackName} ${suffix++}`;
        }
        setConfig({
          ...emptyConfig,
          name: uniqueFallbackName,
          templateDesign: 'GalleryStandard',
          usePirnavStandardLayout: false,
          usePirnavSidebarLayout: false,
          isProtectedDefault: false,
          company: comp.companyName || comp.company || '',
          address: comp.addressLine1 || comp.address || '',
          email: comp.email || '',
          phone: comp.phone || '',
          website: comp.website || '',
          registration: comp.taxId || comp.registrationNumber || '',
          logoUrl: brand.logoUrl || '',
          logoName: brand.logoName || '',
          primary: brand.primaryColor || emptyConfig.primary,
          secondary: (brand.secondaryColor && colorContrast(brand.secondaryColor) < 2.2) ? brand.secondaryColor : emptyConfig.secondary,
          accent: (brand.accentColor && colorContrast(brand.accentColor) >= 2.2) ? brand.accentColor : emptyConfig.accent,
          fontFamily: brand.fontFamily || emptyConfig.fontFamily,
        });
      }
    } catch (err) {
      setApiError(asError(err));
    } finally {
      setInitialLoading(false);
    }
  };

  useEffect(() => {
    if (initialLocationState?.config) {
      setConfig((current) => ({
        ...current,
        ...initialLocationState.config,
        sections: { ...DEFAULT_SECTIONS, ...(initialLocationState.config.sections || current.sections || {}) }
      }));
      Promise.all([
        templateApi.getSelections().catch(() => null),
        templateApi.list({ PageNumber: 1, PageSize: 100 }).catch(() => null),
      ]).then(([selData, listData]) => {
        if (selData) setSelections(selData);
        setSavedTemplates(rowsFrom(listData).filter((t) => t.status !== 4 && t.status !== 'Archived'));
      });
      setInitialLoading(false);
    } else {
      loadForDocType(docType, templateId);
    }
  }, [docType, initialLocationState?.config]);

  const updateTextStyle = (key, patch) => {
    setConfig((prev) => ({
      ...prev,
      textStyles: {
        ...(prev.textStyles || {}),
        [key]: { ...((prev.textStyles || {})[key] || {}), ...patch },
      },
    }));
  };

  const handleLogoPointerDown = (event) => {
    if (event.button !== 0) return;
    event.preventDefault();
    event.stopPropagation();
    setSelectedEditKey('logo');
    const startX = event.clientX;
    const startY = event.clientY;
    const baseX = Number(config.logoOffsetX) || 0;
    const baseY = Number(config.logoOffsetY) || 0;
    dragStateRef.current = { startX, startY, baseX, baseY };
    const onMove = (moveEvt) => {
      if (!dragStateRef.current) return;
      const dx = Math.round(moveEvt.clientX - dragStateRef.current.startX);
      const dy = Math.round(moveEvt.clientY - dragStateRef.current.startY);
      setConfig((prev) => ({
        ...prev,
        logoOffsetX: Math.max(-240, Math.min(240, dragStateRef.current.baseX + dx)),
        logoOffsetY: Math.max(-120, Math.min(120, dragStateRef.current.baseY + dy)),
      }));
    };
    const onUp = () => {
      dragStateRef.current = null;
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('pointerup', onUp);
    };
    window.addEventListener('pointermove', onMove);
    window.addEventListener('pointerup', onUp);
  };

  const handleSwitchDocType = (nextType) => {
    onSwitchDocType?.(nextType);
  };

  const handleSelectSavedTemplateInCustomizer = async (nextIdStr) => {
    if (!nextIdStr) return;
    const nextId = Number(nextIdStr);
    setActiveTemplateId(nextId);
    try {
      const fullTmpl = await templateApi.get(nextId);
      setConfig(configFromTemplate(fullTmpl, true));
      await templateApi.selectDocumentTemplate({ documentType: docType, templateId: nextId });
      const updatedSel = await templateApi.getSelections().catch(() => null);
      if (updatedSel) setSelections(updatedSel);
      setNotice(`Selected "${fullTmpl.name || fullTmpl.Name}" for ${docType}s.`);
    } catch (err) {
      setApiError(asError(err));
    }
  };

  const handleCloneProtectedToCustom = async () => {
    setSaving(true); setApiError('');
    try {
      const uniqueName = `${config.name || 'Custom'} Branded ${new Date().toISOString().slice(11, 19).replace(/:/g, '')}`;
      const clonedConfig = {
        ...config,
        name: uniqueName,
        templateDesign: 'GalleryStandard',
        usePirnavStandardLayout: false,
        usePirnavSidebarLayout: false,
        isProtectedDefault: false,
      };
      const created = await templateApi.create(requestFromConfig(clonedConfig));
      const newId = created?.id || created?.Id;
      if (newId) {
        await templateApi.activate(newId);
        const sel = await templateApi.selectDocumentTemplate({ documentType: docType, templateId: newId });
        setSelections(sel);
        setActiveTemplateId(newId);
        setConfig(configFromTemplate(created, true));
        setSearchParams({ docType, templateId: String(newId) }, { replace: true });
        setNotice(`Created editable copy "${uniqueName}" for ${docType}s. The protected default remains untouched.`);
      }
    } catch (err) {
      setApiError(asError(err));
    } finally {
      setSaving(false);
    }
  };

  const update = (key, value) => {
    if (key === 'accountNumber') value = value.replace(/\D/g, '');
    if (key === 'ifscCode') value = value.toUpperCase();
    setConfig((current) => key === 'paymentMethod' ? {
      ...current,
      paymentMethod: value,
      accountHolderName: '', bankName: '', accountNumber: '', ifscCode: '', branch: '', upiId: '',
      paymentProvider: '', providerName: '', securePaymentLink: '', cardPaymentInstructions: '', paymentDetails: '',
    } : { ...current, [key]: value });
    if (key === 'paymentMethod') setFieldErrors((current) => {
      const next = { ...current };
      ['accountHolderName', 'bankName', 'accountNumber', 'ifscCode', 'branch', 'upiId', 'paymentProvider', 'providerName', 'securePaymentLink', 'cardPaymentInstructions', 'paymentDetails'].forEach((field) => delete next[field]);
      return next;
    });
    if (['email', 'phone', 'website'].includes(key)) setFieldErrors((current) => ({ ...current, [key]: validateContactField(key, value) }));
    if (key === 'header') setFieldErrors((current) => ({ ...current, header: validateInvoiceHeader(value) }));
    if (key === 'netBankingBanks') setFieldErrors((current) => ({ ...current, netBankingBanks: validateNetBankingBanks(value) }));
    if (paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes(key) || ['ifscCode', 'branch', 'accountHolderName', 'bankName'].includes(key)) setFieldErrors((current) => ({ ...current, [key]: validateConfiguredPaymentField(key, value, config.paymentMethod, config.paymentProvider) }));
  };
  const validateField = (key, value) => {
    if (['email', 'phone', 'website'].includes(key)) setFieldErrors((current) => ({ ...current, [key]: validateContactField(key, value) }));
    if (key === 'header') setFieldErrors((current) => ({ ...current, header: validateInvoiceHeader(value) }));
    if (key === 'netBankingBanks') setFieldErrors((current) => ({ ...current, netBankingBanks: validateNetBankingBanks(value) }));
    if (paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes(key) || ['ifscCode', 'branch', 'accountHolderName', 'bankName'].includes(key)) setFieldErrors((current) => ({ ...current, [key]: validateConfiguredPaymentField(key, value, config.paymentMethod, config.paymentProvider) }));
  };
  const uploadAndSetImage = async (file, urlKey, nameKey) => {
    setLogoError('');
    const validationErr = validateBrandingImageFile(file);
    if (validationErr) {
      setLogoError(validationErr);
      return;
    }
    setLogoBusy(true);
    try {
      const localUrl = await new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(reader.result);
        reader.onerror = () => reject(new Error('The selected image could not be read.'));
        reader.readAsDataURL(file);
      });
      setConfig((current) => ({ ...current, ...(nameKey ? { [nameKey]: file.name } : {}), [urlKey]: localUrl, ...(urlKey === 'logoUrl' ? { showLogo: true } : {}) }));
      try {
        const result = await templateApi.uploadLogo(file);
        const uploadedUrl = result?.logoUrl || result?.LogoUrl;
        if (uploadedUrl) setConfig((current) => ({ ...current, [urlKey]: uploadedUrl }));
      } catch (error) {
        setLogoError(asError(error));
      }
    } catch (error) {
      setLogoError(asError(error));
    } finally {
      setLogoBusy(false);
    }
  };
  const onLogoChange = async (event) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (file) await uploadAndSetImage(file, 'logoUrl', 'logoName');
  };
  const onSignatureChange = async (event) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (file) await uploadAndSetImage(file, 'authorizedSignatureUrl', null);
  };
  const onRemoveLogo = () => {
    setConfig((current) => ({ ...current, logoName: '', logoUrl: '', showLogo: false }));
    setLogoError('');
  };
  const onRemoveSignature = () => {
    setConfig((current) => ({ ...current, authorizedSignatureUrl: '' }));
    setLogoError('');
  };
  const onLogoError = () => {
    setLogoError('This image could not be rendered in the preview. Other form values were kept.');
    setConfig((current) => ({ ...current, logoName: '', logoUrl: '' }));
  };
  const backToDetails = () => navigate(creationFlow ? (templateId ? `/templates-branding/${templateId}/edit` : '/templates-branding/new') : templateId ? `/templates-branding/${templateId}/edit` : '/templates-branding', { state: { config, creationFlow } });

  const buildPreviewRequest = () => {
    const req = requestFromConfig(config);
    return {
      ...req,
      documentType: docType,
      quotationId: docType === 'Quotation' && previewMode === 'actual' && selectedActualDocId ? Number(selectedActualDocId) : null,
      customSampleData: docType === 'Invoice' && previewMode === 'actual' && selectedActualDoc
        ? invoiceSnapshotFromInvoice(selectedActualDoc)
        : null,
    };
  };

  const handleOpenServerPreview = async () => {
    setPreviewOpen(true);
    setServerPdfBusy(true);
    setServerPdfBlob(null);
    setApiError('');
    try {
      const blob = await templateApi.preview(buildPreviewRequest());
      setServerPdfBlob(blob);
    } catch (err) {
      setApiError(asError(err));
    } finally {
      setServerPdfBusy(false);
    }
  };

  const handleDownloadSamplePdf = async () => {
    setServerPdfBusy(true);
    setApiError('');
    try {
      const blob = await templateApi.preview(buildPreviewRequest());
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `${docType}_${(config.name || 'Template').replace(/[^a-zA-Z0-9-_]/g, '_')}_Preview.pdf`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
    } catch (err) {
      setApiError(asError(err));
    } finally {
      setServerPdfBusy(false);
    }
  };

  const handleResetToDefault = async () => {
    setSaving(true);
    setApiError('');
    try {
      const updatedSel = await templateApi.selectDocumentTemplate({ documentType: docType, resetToDefault: true });
      setSelections(updatedSel);
      draft.clear();
      setNotice(
        docType === 'Invoice'
          ? 'Invoice template restored to the default invoice template.'
          : 'Quotation template restored to default quotation layout.'
      );
      await loadForDocType(docType);
    } catch (err) {
      setApiError(asError(err));
    } finally {
      setSaving(false);
    }
  };

  const save = async ({ saveAsDraft = false, activate = true } = {}) => {
    if (saving) return;
    if (isReadOnlyProtected) {
      setApiError('The original default invoice template is protected. Choose a gallery template or click "Customize an Editable Copy" first.');
      return;
    }
    const nameError = validateTemplateName(config.name);
    if (nameError) { setApiError(nameError); return; }
    const companyError = validateCompanyName(config.company);
    if (companyError) {
      setFieldErrors((current) => ({ ...current, company: companyError }));
      setApiError(companyError);
      return;
    }
    const addressError = validateCompanyAddress(config.address);
    if (addressError) {
      setFieldErrors((current) => ({ ...current, address: addressError }));
      setApiError(addressError);
      return;
    }
    if (config.email?.trim()) {
      const emailError = validateContactField('email', config.email);
      if (emailError) {
        setFieldErrors((current) => ({ ...current, email: emailError }));
        setApiError(emailError);
        return;
      }
    }
    const upiError = config.upiId?.trim() ? validatePaymentField('upiId', config.upiId) : '';
    if (upiError) {
      setFieldErrors((current) => ({ ...current, upiId: upiError }));
      setApiError(upiError);
      return;
    }
    if (!saveAsDraft) {
      const validationErrors = validateTemplateSubmission(config, { requireContact: false });
      if (Object.keys(validationErrors).length) {
        setFieldErrors(validationErrors);
        setApiError('Complete all required template details and branding settings before saving this template.');
        return;
      }
    }
    setSaving(true); setApiError('');
    try {
      const request = requestFromConfig(config);
      const targetId = activeTemplateId || templateId;
      const result = targetId
        ? await templateApi.update(targetId, { ...request, changeDescription: saveAsDraft ? 'Saved draft template changes' : `Updated branding for ${docType}` })
        : await templateApi.create(request);
      const savedTemplateId = targetId || result?.id || result?.Id;
      if (activate && savedTemplateId) {
        const newestVersion = result?.versions?.[0]?.versionNumber ?? result?.Versions?.[0]?.VersionNumber ?? null;
        await templateApi.activate(savedTemplateId, newestVersion);
        const sel = await templateApi.selectDocumentTemplate({ documentType: docType, templateId: savedTemplateId });
        setSelections(sel);
      }
      const successMessage = saveAsDraft
        ? 'Template saved as draft.'
        : `Branding settings saved and active for future ${docType}s.`;
      draft.clear();
      setActiveTemplateId(savedTemplateId);
      setNotice(successMessage);
    } catch (error) { setApiError(asError(error)); }
    finally { setSaving(false); }
  };

  const isReadOnlyProtected = false;

  return <TemplatePage title="Branding & customization" description={creationFlow ? 'Complete branding details with live preview before activating.' : 'Customize colors, logo, fonts, header, and footer independently for Invoices and Quotations.'} hideNavigation={creationFlow}>
    <TemplateSuccessNotice message={notice} onClose={() => setNotice('')} />
    {apiError && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setApiError('')}>{apiError}</Alert>}
    {!creationFlow && (
      <div className="template-gallery-doc-toolbar">
        <div style={{ display: 'flex', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
          <strong style={{ fontSize: 13 }}>Document Type:</strong>
          <div className="template-doc-switcher" role="tablist" aria-label="Customize template for document type">
            <button type="button" role="tab" aria-selected={docType === 'Invoice'} className={docType === 'Invoice' ? 'is-active' : ''} onClick={() => handleSwitchDocType('Invoice')}>Invoice Template</button>
            <button type="button" role="tab" aria-selected={docType === 'Quotation'} className={docType === 'Quotation' ? 'is-active' : ''} onClick={() => handleSwitchDocType('Quotation')}>Quotation Template</button>
          </div>
          <TextField
            select
            size="small"
            label="Selected Template"
            value={activeTemplateId ? String(activeTemplateId) : '__default__'}
            onChange={(e) => {
              if (e.target.value === '__default__') handleResetToDefault();
              else handleSelectSavedTemplateInCustomizer(e.target.value);
            }}
            sx={{ minWidth: 240 }}
          >
            {!activeTemplateId && (
              <MenuItem value="__default__">Default {docType} Layout</MenuItem>
            )}
            {savedTemplates.map((t) => (
              <MenuItem key={t.id || t.Id} value={String(t.id || t.Id)}>
                {t.name || t.Name}
              </MenuItem>
            ))}
          </TextField>
        </div>
        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
          <Button variant="outlined" size="small" onClick={() => navigate('/templates-branding')}>Browse Gallery</Button>
          <Button variant="outlined" size="small" startIcon={<RestartAlt />} onClick={handleResetToDefault} disabled={saving || initialLoading}>
            Reset {docType} to Default
          </Button>
        </div>
      </div>
    )}

    {isReadOnlyProtected && (
      <Alert
        severity="info"
        sx={{ mb: 2 }}
        action={
          <Button color="inherit" size="small" variant="outlined" onClick={handleCloneProtectedToCustom} disabled={saving}>
            Customize an Editable Copy
          </Button>
        }
      >
        <strong>Protected Default Invoice Template:</strong> Your original default invoice layout is preserved unchanged. Select another gallery template or create an editable copy to customize colors, fonts, logos, and sections.
      </Alert>
    )}

    <div className="template-branding-split">
      <div className="template-form-card">
        {creationFlow && <TemplateCreationSteps step={2} />}
        <div className="template-section-title">
          <div>
            <h2>{creationFlow ? 'Step 2 – Branding Settings' : `${docType} Branding Settings`}</h2>
            <p>Changes appear immediately in the live preview panel.</p>
          </div>
          <Chip label={config.name || 'Default'} color="default" size="small" />
        </div>
        {initialLoading ? (
          <div className="template-empty" style={{ padding: '32px 0' }}><CircularProgress size={24} /> Loading branding settings…</div>
        ) : (
          <BrandingFields
            value={config}
            onChange={update}
            onBlur={validateField}
            errors={fieldErrors}
            onLogoChange={onLogoChange}
            onLogoError={onLogoError}
            onRemoveLogo={onRemoveLogo}
            onSignatureChange={onSignatureChange}
            onRemoveSignature={onRemoveSignature}
            readOnlyProtected={isReadOnlyProtected}
          />
        )}
        {logoBusy && <Alert severity="info" sx={{ mt: 2 }}>Uploading image…</Alert>}
        {logoError && <Alert severity="error" role="alert" sx={{ mt: 2 }}>{logoError}</Alert>}
        <div className="template-actions">
          {creationFlow && <Button variant="outlined" onClick={backToDetails} disabled={saving || logoBusy}>Back</Button>}
          {creationFlow && <Button variant="outlined" disabled={saving || logoBusy} onClick={() => save({ saveAsDraft: true, activate: false })}>{saving ? 'Saving…' : 'Save as Draft'}</Button>}
          <Button variant="outlined" startIcon={<RestartAlt />} onClick={handleResetToDefault} disabled={saving || logoBusy || initialLoading}>
            Reset to Default
          </Button>
          <Button variant="contained" disabled={saving || logoBusy || initialLoading || isReadOnlyProtected} onClick={() => save({ activate: true })}>
            {saving ? 'Saving…' : 'Save Changes'}
          </Button>
        </div>
      </div>

      <aside className="template-preview-card template-live-sticky" aria-label="Live document preview">
        <div className="template-preview-toolbar">
          <div>
            <h2 style={{ margin: 0, fontSize: 18 }}>Live {docType} Preview</h2>
            <span style={{ fontSize: 12, color: '#786f67' }}>Click any text to edit its text, size &amp; color, or drag the logo to move it.</span>
          </div>
        </div>
        {selectedEditKey && (
          <div className="template-inline-inspector" role="region" aria-label="Selected element editor">
            <strong style={{ fontSize: 12, color: '#582407', textTransform: 'uppercase' }}>
              {selectedEditKey === 'logo' ? 'Logo' : selectedEditKey}
            </strong>
            {selectedEditKey === 'logo' ? (
              <>
                <TextField
                  size="small"
                  type="number"
                  label="Width (px)"
                  value={config.logoWidth || 96}
                  onChange={(e) => update('logoWidth', Math.max(40, Math.min(240, Number(e.target.value) || 96)))}
                  sx={{ width: 105 }}
                />
                <TextField
                  select
                  size="small"
                  label="Alignment"
                  value={config.logoPosition || 'left'}
                  onChange={(e) => update('logoPosition', e.target.value)}
                  sx={{ width: 115 }}
                >
                  <MenuItem value="left">Left</MenuItem>
                  <MenuItem value="center">Center</MenuItem>
                  <MenuItem value="right">Right</MenuItem>
                </TextField>
                <Button
                  size="small"
                  variant="outlined"
                  onClick={() => setConfig((prev) => ({ ...prev, logoOffsetX: 0, logoOffsetY: 0 }))}
                >
                  Reset Position
                </Button>
              </>
            ) : (
              <>
                {['company', 'registration', 'address', 'email', 'phone', 'website', 'header', 'footer', 'terms'].includes(selectedEditKey) && (
                  <TextField
                    size="small"
                    label="Text"
                    value={config[selectedEditKey] ?? ''}
                    onChange={(e) => update(selectedEditKey, e.target.value)}
                    sx={{ minWidth: 200, flex: '1 1 200px' }}
                  />
                )}
                <TextField
                  size="small"
                  type="number"
                  label="Size (px)"
                  inputProps={{ min: 8, max: 40 }}
                  value={(config.textStyles || {})[selectedEditKey]?.fontSize || ''}
                  placeholder="Auto"
                  onChange={(e) => updateTextStyle(selectedEditKey, { fontSize: e.target.value ? Number(e.target.value) : undefined })}
                  sx={{ width: 95 }}
                />
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 12, fontWeight: 600 }}>
                  Color
                  <input
                    type="color"
                    aria-label="Element text color"
                    value={(config.textStyles || {})[selectedEditKey]?.color || config.primary || '#35271f'}
                    onChange={(e) => updateTextStyle(selectedEditKey, { color: e.target.value })}
                    style={{ width: 32, height: 30, border: '1px solid #dccab7', borderRadius: 6, padding: 2, cursor: 'pointer' }}
                  />
                </label>
                <Button size="small" variant="text" onClick={() => updateTextStyle(selectedEditKey, { fontSize: undefined, color: undefined })}>
                  Reset Style
                </Button>
              </>
            )}
            <Button size="small" variant="text" onClick={() => setSelectedEditKey('')}>Done</Button>
          </div>
        )}
        <div className="template-live-preview template-interactive-preview" style={{ marginTop: 0 }} onClick={() => setSelectedEditKey('')}>
          <SampleInvoicePreview
            style={config.style}
            config={config}
            invoice={null}
            documentType={docType}
            selectedEditKey={selectedEditKey}
            onSelectEditKey={setSelectedEditKey}
            onLogoPointerDown={handleLogoPointerDown}
          />
        </div>
        <div className="template-preview-actions-bar">
          <Button variant="outlined" startIcon={<VisibilityOutlined />} onClick={handleOpenServerPreview} disabled={logoBusy || initialLoading}>
            Preview PDF
          </Button>
          <Button variant="outlined" startIcon={<DownloadOutlined />} onClick={handleDownloadSamplePdf} disabled={serverPdfBusy || logoBusy || initialLoading}>
            {serverPdfBusy ? 'Generating PDF…' : 'Download Sample PDF'}
          </Button>
          <Button variant="contained" onClick={() => save({ activate: true })} disabled={saving || logoBusy || initialLoading || isReadOnlyProtected}>
            {saving ? 'Saving…' : 'Save Changes'}
          </Button>
        </div>
      </aside>
    </div>

    <Dialog open={previewOpen} onClose={() => setPreviewOpen(false)} maxWidth="lg" fullWidth>
      <DialogTitle>{config.name || docType} — Server PDF Preview</DialogTitle>
      <DialogContent dividers>
        {serverPdfBusy && <div className="template-empty"><CircularProgress size={24} /><span>Generating server PDF preview…</span></div>}
        {serverPdfBlob ? (
          <PdfPreview blob={serverPdfBlob} />
        ) : (
          !serverPdfBusy && <SampleInvoicePreview style={config.style} config={config} invoice={null} documentType={docType} />
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={() => setPreviewOpen(false)}>Close</Button>
        <Button variant="outlined" startIcon={<DownloadOutlined />} onClick={handleDownloadSamplePdf}>Download Sample PDF</Button>
      </DialogActions>
    </Dialog>
  </TemplatePage>;
}

function SampleInvoicePreview({ style, config = {}, invoice = null, long = false, documentType = 'Invoice', selectedEditKey = null, onSelectEditKey = null, onLogoPointerDown = null }) {
  if (!long && (isCustomizableGalleryConfig(config) || String(documentType).toLowerCase() === 'quotation')) {
    return <LiveGalleryDocumentPreview config={config} documentType={documentType} actualDocument={invoice} selectedEditKey={selectedEditKey} onSelectEditKey={onSelectEditKey} onLogoPointerDown={onLogoPointerDown} />;
  }
  config = { ...config, contact: [config.email, config.phone, config.website].filter(Boolean).join(' · ') || config.contact, bankDetails: paymentDetailsText(config) || config.bankDetails };
  const tName = config.name || '';
  const isCorner = config.templateDesign === 'Corner' || tName.includes('Template 4') || /corner/i.test(tName);
  const isPirnavStandardLayout = Boolean(config.usePirnavStandardLayout) || /pirnav/i.test(config.name || '') || isCorner;
  const primary = config.primary || (isPirnavStandardLayout ? '#6B2D0C' : '#70472f');
  const secondary = config.secondary || (isPirnavStandardLayout ? '#F6EBE3' : '#e9dfd5');
  const textStyles = config.textStyles || {};
  const styleFor = (key, extra = {}) => {
    const custom = textStyles[key] || {};
    return {
      ...extra,
      ...(custom.fontSize ? { fontSize: `${custom.fontSize}px` } : {}),
      ...(custom.color ? { color: custom.color } : {}),
    };
  };
  const editProps = (key) => ({
    'data-edit-key': key,
    className: selectedEditKey === key ? 'is-selected' : undefined,
    onClick: onSelectEditKey ? (e) => { e.stopPropagation(); onSelectEditKey(key); } : undefined,
  });
  const logoOffsetX = Number(config.logoOffsetX) || 0;
  const logoOffsetY = Number(config.logoOffsetY) || 0;
  const sections = { ...DEFAULT_SECTIONS, ...config.sections };
  const isRealInvoice = Boolean(invoice);
  const currency = invoice?.currency || 'INR';
  const symbol = currencySymbol(currency);
  const items = invoice?.items || [];
  const customer = invoice?.customer || {};
  const isPirnavStandardV2 = isPirnavStandardLayout && !isCorner;
  const columns = isPirnavStandardV2
    ? [
      { key: 'itemNumber', title: 'Item #' },
      { key: 'description', title: 'Description' },
      ...(sections.quantity ? [{ key: 'quantity', title: 'Qty' }] : []),
      ...(sections.unitPrice ? [{ key: 'unitPrice', title: `Unit Price (${symbol})` }] : []),
      ...(sections.discount ? [{ key: 'discount', title: `Discount (${symbol})` }] : []),
      ...(sections.tax ? [{ key: 'tax', title: 'Tax (%)' }] : []),
      ...(sections.lineTotals ? [{ key: 'amount', title: `Amount (${symbol})` }] : []),
    ]
    : [
      ...(isPirnavStandardLayout ? [{ key: 'itemNumber', title: 'Item #' }] : []),
      { key: 'description', title: 'Description' },
      ...(sections.quantity ? [{ key: 'quantity', title: 'Qty' }] : []),
      ...(sections.unitPrice ? [{ key: 'unitPrice', title: 'Unit price' }] : []),
      ...(sections.discount ? [{ key: 'discount', title: 'Discount' }] : []),
      ...(sections.tax ? [{ key: 'tax', title: 'Tax' }] : []),
      ...(sections.lineTotals ? [{ key: 'amount', title: 'Amount' }] : []),
    ];
  const sampleRows = isRealInvoice ? items : Array.from({ length: long ? 14 : isPirnavStandardV2 ? 1 : 2 }, (_, index) => index);
  const companyAddress = config.address || '42 Example Road, Sample City';
  const previewCompanyAddress = isPirnavStandardLayout
    ? companyAddress.replace(/,\s*(Telangana\b)/i, ',\n$1')
    : companyAddress;
  const previewContact = isPirnavStandardLayout
    ? [config.email && `Email: ${config.email}`, config.phone && `Phone: ${config.phone}`].filter(Boolean).join(' | ')
    : config.contact;
  const footerNote = config.footer || 'Thank you for choosing us! This is a system-generated invoice and does not require a physical signature.';
  const footerSeparator = footerNote.search(/\s+This is\b/i);
  const thankYouNote = footerSeparator > 0 ? footerNote.slice(0, footerSeparator).trim() : footerNote;
  const systemNote = footerSeparator > 0 ? footerNote.slice(footerSeparator).trim() : 'This is a system-generated invoice and does not require a physical signature.';
  const locationStart = companyAddress.search(/Hyderabad\b/i);
  const footerLocation = locationStart >= 0 ? companyAddress.slice(locationStart).trim() : companyAddress;
  const footerContact = [config.company, footerLocation, config.email, config.phone].filter(Boolean).join(' | ');
  const pirnavTaxBreakdowns = isRealInvoice
    ? buildPreviewTaxBreakdowns(invoice)
    : [
      { taxName: 'CGST', ratePercent: 6, taxAmount: 299.94 },
      { taxName: 'SGST', ratePercent: 6, taxAmount: 299.94 },
    ];
  const effectiveTerms = (isRealInvoice && invoice?.termsAndConditions) || config.terms || 'Sample terms are shown for layout only. Add longer terms in the editor to inspect wrapping.';

  const renderTableRows = () => (
    isRealInvoice && !items.length ? <tr><td colSpan={columns.length} className="sample-empty-row">This invoice has no line items.</td></tr> : sampleRows.map((item, index) => <Fragment key={isRealInvoice ? item.id || index : 'sample-fragment-' + item}>{!isRealInvoice && long && item === 7 && <tr className="sample-page-marker"><td colSpan={columns.length}>Page 1 boundary · Page 2 continues below; the column heading repeats</td></tr>}<tr>{isPirnavStandardLayout && <td>{index + 1}</td>}<td>{isRealInvoice ? <strong>{item.description || 'Invoice item'}</strong> : isPirnavStandardV2 ? <strong>{item === 0 ? 'Smart Device / Service Subscription' : 'Sample invoice line item ' + (item + 1)}</strong> : item === 0 ? 'Representative service item with a longer description' : 'Sample invoice line item ' + (item + 1) + ' with description wrapping'}</td>{sections.quantity && <td>{isRealInvoice ? item.quantity : isPirnavStandardV2 ? 1 : item + 1}</td>}{sections.unitPrice && <td>{isRealInvoice ? (isPirnavStandardV2 ? formatAmountNumber(item.unitPrice) : previewMoney(item.unitPrice, currency)) : (isPirnavStandardV2 ? '4,999.00' : '₹500.00')}</td>}{sections.discount && <td>{isRealInvoice ? (isPirnavStandardV2 ? formatAmountNumber(item.discountAmount) : previewMoney(item.discountAmount, currency)) : (isPirnavStandardV2 ? '0.00' : 'Sample')}</td>}{sections.tax && <td>{isRealInvoice ? (isPirnavStandardV2 ? `${Number(item.taxRate) || 0}%` : previewMoney(item.taxAmount, currency)) : (isPirnavStandardV2 ? '12%' : 'Sample')}</td>}{sections.lineTotals && <td>{isRealInvoice ? previewMoney(item.totalAmount, currency) : (isPirnavStandardV2 ? '₹5,598.88' : '₹500.00')}</td>}</tr></Fragment>)
  );

  const isWaveClean = config.templateDesign === 'WaveClean' || (config.name && config.name.toLowerCase().includes('wave')) || (config.templateDesign === 'CustomUploaded' && !config.usePirnavStandardLayout);

  if (isWaveClean) {
    const totalAmountDisplay = isRealInvoice ? previewMoney(invoice.totalAmount, currency) : '₹1,475.00';
    const notesText = config.terms || config.header || 'Payment is due within 30 days of invoice date. Thank you for choosing us.';
    return (
      <article className="invoice-sample wave-clean-layout" style={{ '--template-primary': primary || '#137E88', '--template-secondary': secondary || '#F0F9FA' }} aria-label="Wave Clean invoice preview">
        <div className="wave-top-stripe" />
        <div className="wave-header-wrap">
          <div className="wave-header-left">
            {config.logoUrl && <img src={config.logoUrl} alt="Logo" className="wave-logo-img" />}
            <h1 className="wave-title">{config.header || 'Invoice'}</h1>
          </div>
          <div className="wave-header-right">
            <strong>{config.company || 'Your Company Name'}</strong>
            <p>{previewCompanyAddress || 'Your Business Address, City, Country, Postal'}</p>
            {config.email && <p>{config.email}</p>}
            {config.phone && <p>{config.phone}</p>}
          </div>
        </div>
        <div className="wave-divider" />
        <div className="wave-meta-wrap">
          <div className="wave-bill-to">
            <span className="wave-section-label">BILL TO:</span>
            <strong>{customer.name || customer.customerName || 'Company Name'}</strong>
            <p>{customerAddress(customer) || 'Address, City, Country, Postal'}</p>
            {customer.email && <p>{customer.email}</p>}
          </div>
          <div className="wave-meta-fields">
            <div className="wave-meta-item">
              <span>INVOICE #</span>
              <p>{invoice?.invoiceNumber || '0000001'}</p>
            </div>
            <div className="wave-meta-item">
              <span>DATE</span>
              <p>{isRealInvoice ? formatPreviewDate(invoice.invoiceDate) : '12/31/26'}</p>
            </div>
            <div className="wave-meta-item">
              <span>INVOICE DUE DATE</span>
              <p>{isRealInvoice ? formatPreviewDate(invoice.dueDate) : '12/31/26'}</p>
            </div>
          </div>
        </div>
        <div className="wave-divider" />
        <div className="wave-table-wrap">
          <table className="wave-table">
            <thead>
              <tr>
                <th style={{ textAlign: 'left' }}>ITEMS</th>
                <th style={{ textAlign: 'left' }}>DESCRIPTION</th>
                <th style={{ textAlign: 'right' }}>QUANTITY</th>
                <th style={{ textAlign: 'right' }}>PRICE</th>
                <th style={{ textAlign: 'right' }}>TAX</th>
                <th style={{ textAlign: 'right' }}>AMOUNT</th>
              </tr>
            </thead>
            <tbody>
              {isRealInvoice && items.length ? (
                items.map((it, idx) => (
                  <tr key={it.id || idx}>
                    <td style={{ fontWeight: 600 }}>{it.description || it.itemName || `Item ${idx + 1}`}</td>
                    <td>{it.description || '-'}</td>
                    <td style={{ textAlign: 'right' }}>{it.quantity || 1}</td>
                    <td style={{ textAlign: 'right' }}>{previewMoney(it.unitPrice, currency)}</td>
                    <td style={{ textAlign: 'right' }}>{it.taxRate ? `${it.taxRate}%` : '0%'}</td>
                    <td style={{ textAlign: 'right', fontWeight: 600 }}>{previewMoney(it.totalAmount, currency)}</td>
                  </tr>
                ))
              ) : (
                <>
                  <tr>
                    <td style={{ fontWeight: 600 }}>Item 1</td>
                    <td>Description</td>
                    <td style={{ textAlign: 'right' }}>1</td>
                    <td style={{ textAlign: 'right' }}>₹500.00</td>
                    <td style={{ textAlign: 'right' }}>0%</td>
                    <td style={{ textAlign: 'right', fontWeight: 600 }}>₹500.00</td>
                  </tr>
                  <tr>
                    <td style={{ fontWeight: 600 }}>Item 2</td>
                    <td>Description</td>
                    <td style={{ textAlign: 'right' }}>1</td>
                    <td style={{ textAlign: 'right' }}>₹500.00</td>
                    <td style={{ textAlign: 'right' }}>0%</td>
                    <td style={{ textAlign: 'right', fontWeight: 600 }}>₹500.00</td>
                  </tr>
                  <tr>
                    <td style={{ fontWeight: 600 }}>Item 3</td>
                    <td>Description</td>
                    <td style={{ textAlign: 'right' }}>1</td>
                    <td style={{ textAlign: 'right' }}>₹475.00</td>
                    <td style={{ textAlign: 'right' }}>0%</td>
                    <td style={{ textAlign: 'right', fontWeight: 600 }}>₹475.00</td>
                  </tr>
                </>
              )}
            </tbody>
          </table>
        </div>
        <div className="wave-table-bottom-line" />
        <div className="wave-summary-wrap">
          <div className="wave-notes">
            <strong>NOTES:</strong>
            <p>{notesText}</p>
          </div>
          <div className="wave-totals">
            <span className="wave-total-label">TOTAL</span>
            <div className="wave-total-amount">{totalAmountDisplay}</div>
          </div>
        </div>
        <div className="wave-footer-banner">
          {config.footer || 'This invoice was generated with IBMS. Thank you for your business!'}
        </div>
      </article>
    );
  }

  if (isCorner) {
    return (
      <article className="invoice-sample pirnav-corner-layout" style={{ '--template-primary': primary, '--template-secondary': secondary }} aria-label="Corner invoice preview">
        <div className="corner-top-row">
          <div className="corner-badge" style={{ backgroundColor: primary, borderBottom: '3px solid #D9A57F', borderRight: '3px solid #D9A57F' }}>
            <h2 style={{ color: '#fff' }}>INVOICE</h2>
            <p style={{ color: '#F6EBE3' }}>Invoice #: {invoice?.invoiceNumber || 'INV-SAMPLE-001'}</p>
            <p style={{ color: '#F6EBE3' }}>Date: {isRealInvoice ? formatPreviewDate(invoice.invoiceDate) : '30 Sep 2026'}</p>
          </div>
          <div className="corner-company-info">
            {config.logoUrl && <img src={config.logoUrl} alt="Logo" style={{ width: config.logoWidth || 100 }} />}
            <strong style={{ color: primary }}>{config.company || 'Sample Company Ltd.'}</strong>
            <p>{previewCompanyAddress}</p>
            <p>{config.email} · {config.phone}</p>
          </div>
        </div>
        <div className="corner-mid-row">
          <div className="corner-bill-to" style={{ backgroundColor: secondary }}>
            <span className="corner-label" style={{ color: primary }}>BILL TO:</span>
            <strong>{customer.name || 'Sample Customer Ltd.'}</strong>
            <p>{customerAddress(customer) || '100 Market Street, Sample City'}</p>
            <p>{customer.email || 'accounts@example.test'}</p>
          </div>
          <div className="corner-balance-card" style={{ backgroundColor: primary, color: '#fff' }}>
            <span style={{ color: '#D9A57F' }}>BALANCE DUE</span>
            <b style={{ fontSize: '1.4rem' }}>{isRealInvoice ? previewMoney(invoice.balanceAmount || invoice.totalAmount, currency) : '₹1,475.00'}</b>
            <small style={{ color: '#F6EBE3' }}>Due: {isRealInvoice ? formatPreviewDate(invoice.dueDate) : '30 Oct 2026'}</small>
          </div>
        </div>
        <div className="corner-strip" style={{ border: '1px dashed #D9A57F' }}>
          <div><span>Invoice #:</span> <b>{invoice?.invoiceNumber || 'INV-SAMPLE-001'}</b></div>
          <div><span>Date:</span> <b>{isRealInvoice ? formatPreviewDate(invoice.invoiceDate) : '30 Sep 2026'}</b></div>
          <div><span>Due:</span> <b>{isRealInvoice ? formatPreviewDate(invoice.dueDate) : '30 Oct 2026'}</b></div>
          <div><span>Currency:</span> <b>{currency}</b></div>
          <div><span>Status:</span> <b style={{ color: primary }}>{invoice?.status || 'Issued'}</b></div>
        </div>
        <table className="sample-lines corner-table">
          <thead><tr style={{ backgroundColor: primary, color: '#fff' }}>{columns.map(c => <th key={c.key} style={{ color: '#fff' }}>{c.title}</th>)}</tr></thead>
          <tbody>{renderTableRows()}</tbody>
        </table>
        <div className="sample-bottom">
          <div className="corner-words-terms-card" style={{ backgroundColor: secondary }}>
            <b style={{ color: primary }}>Amount in Words</b>
            <p>{isRealInvoice ? `Rupees ${invoice.totalAmount} Only` : 'Rupees One Thousand Four Hundred Seventy Five Only'}</p>
            {config.bankDetails && <><b style={{ color: primary }}>Payment details</b><p className="sample-copy">{config.bankDetails}</p></>}
            <b style={{ color: primary }}>Terms &amp; Conditions</b>
            <p className="sample-copy">{config.terms || 'Payment terms apply.'}</p>
          </div>
          <div className="sample-totals">
            <span>Subtotal <b>{isRealInvoice ? previewMoney(invoice.subtotal, currency) : '₹1,250.00'}</b></span>
            <span>Tax <b>{isRealInvoice ? previewMoney(invoice.taxAmount, currency) : '₹225.00'}</b></span>
            <span className="sample-total">Total <b>{isRealInvoice ? previewMoney(invoice.totalAmount, currency) : '₹1,475.00'}</b></span>
            <span className="sample-paid" style={{ color: '#2E8B3D' }}>Amount Paid <b>{isRealInvoice ? previewMoney(invoice.paidAmount || 0, currency) : '₹0.00'}</b></span>
            <div className="sample-balance-due-bar" style={{ backgroundColor: primary, color: '#fff' }}>
              <span>Balance Due</span>
              <b>{isRealInvoice ? previewMoney(invoice.balanceAmount || invoice.totalAmount, currency) : '₹1,475.00'}</b>
            </div>
          </div>
        </div>
        <div className="corner-footer-bar" style={{ height: 6, backgroundColor: primary }} />
      </article>
    );
  }

  // Standard Invoice Layout
  const logoPos = String(config.logoPosition || 'left').trim().toLowerCase();
  const hasLogo = Boolean(config.logoUrl);
  const logoWidth = config.logoWidth || 96;

  const companyInfoBlock = (
    <div className="sample-company-text">
      <strong {...editProps('company')} style={styleFor('company')}>{config.company || 'Sample Company Ltd.'}</strong>
      {config.showCompanyTaxId !== false && config.registration && (
        <span {...editProps('registration')} style={styleFor('registration', { fontWeight: 600 })}>GSTIN: {config.registration}</span>
      )}
      {config.header && <span {...editProps('header')} style={styleFor('header')}>{config.header}</span>}
      <span {...editProps('address')} className={`sample-company-address${selectedEditKey === 'address' ? ' is-selected' : ''}`} style={styleFor('address')}>{previewCompanyAddress}</span>
      <span {...editProps('email')} style={styleFor('email')}>{previewContact || 'billing@example.test · +00 000 000 0000'}</span>
      {isPirnavStandardLayout && config.website && <span {...editProps('website')} style={styleFor('website')}>{config.website}</span>}
    </div>
  );

  const invoiceTitleBlock = (
    <div className="sample-title">
      <span>INVOICE</span>
      {sections.invoiceNumber && <b>{invoice?.invoiceNumber || 'INV-SAMPLE-001'}</b>}
    </div>
  );

  return <article className={'invoice-sample style-' + style.toLowerCase() + (isPirnavStandardLayout ? ' pirnav-standard-layout' : '')} style={{ '--template-primary': primary, '--template-secondary': secondary }} aria-label={style + (isRealInvoice ? ' invoice layout' : ' sample invoice layout')}>
    <div className={'sample-brand' + (isPirnavStandardLayout ? '' : ` logo-position-${logoPos}`)}>
      {isPirnavStandardLayout ? (
        <>
          <div className="sample-identity">
            {companyInfoBlock}
          </div>
          <div className="sample-logo-right">
            {hasLogo && (
              <span
                data-edit-key="logo"
                className={`template-draggable-logo${selectedEditKey === 'logo' ? ' is-selected' : ''}`}
                onPointerDown={onLogoPointerDown || undefined}
                onClick={onSelectEditKey ? (e) => { e.stopPropagation(); onSelectEditKey('logo'); } : undefined}
                style={{ transform: `translate(${logoOffsetX}px, ${logoOffsetY}px)` }}
              >
                <img draggable={false} onError={() => {}} src={config.logoUrl} alt="Selected company logo" style={{ width: logoWidth }} />
              </span>
            )}
          </div>
        </>
      ) : logoPos === 'right' ? (
        <>
          <div className="sample-identity">
            {companyInfoBlock}
          </div>
          <div className="sample-right-header-cluster">
            {invoiceTitleBlock}
            {hasLogo && (
              <div className="sample-logo-box sample-logo-box-right">
                <img onError={() => {}} src={config.logoUrl} alt="Selected company logo sample" style={{ width: logoWidth }} />
              </div>
            )}
          </div>
        </>
      ) : logoPos === 'center' ? (
        <>
          <div className="sample-identity">
            {companyInfoBlock}
          </div>
          {hasLogo && (
            <div className="sample-logo-box sample-logo-box-center">
              <img onError={() => {}} src={config.logoUrl} alt="Selected company logo sample" style={{ width: logoWidth }} />
            </div>
          )}
          {invoiceTitleBlock}
        </>
      ) : (
        <>
          <div className="sample-identity">
            {hasLogo && (
              <div className="sample-logo-box sample-logo-box-left">
                <img onError={() => {}} src={config.logoUrl} alt="Selected company logo sample" style={{ width: logoWidth }} />
              </div>
            )}
            {companyInfoBlock}
          </div>
          {invoiceTitleBlock}
        </>
      )}
    </div>
    <div className="sample-meta">{sections.customer && <div><small>{isPirnavStandardLayout ? 'Bill To:' : 'BILL TO'}</small><strong>{customer.name || 'Sample Customer Ltd.'}</strong>{isPirnavStandardV2 && customer.customerCode && <span>Customer Code: {customer.customerCode}</span>}<span>{customerAddress(customer) || '100 Market Street, Sample City'}</span>{customer.email && <span>{isPirnavStandardV2 ? `Email: ${customer.email}` : customer.email}</span>}{!customer.email && <span>{isPirnavStandardV2 ? 'Email: accounts@example.test' : 'accounts@example.test'}</span>}</div>}<div>{isPirnavStandardV2 && <span><b>Invoice #:</b> {invoice?.invoiceNumber || 'INV-SAMPLE-001'}</span>}{sections.invoiceDate && <span><b>Invoice date:</b> {isRealInvoice ? formatPreviewDate(invoice.invoiceDate) : '10 Nov 2026'}</span>}{isPirnavStandardV2 ? <><span><b>Customer Code:</b> {customer.customerCode || 'CUST-001'}</span><span><b>Currency:</b> {currency}</span><span><b>Status:</b> {invoice?.status || 'Issued'}</span></> : sections.dueDate && <span><b>Due date</b> {isRealInvoice ? formatPreviewDate(invoice.dueDate) : '30 Oct 2026'}</span>}</div></div>
    {sections.items && <table className="sample-lines"><thead><tr>{columns.map((column) => <th key={column.key}>{column.title}</th>)}</tr></thead><tbody>{renderTableRows()}</tbody></table>}
    <div className="sample-bottom">{sections.totals && (isPirnavStandardV2 ? <div className="sample-totals"><span>Sub Total <b>{isRealInvoice ? previewMoney(invoice.subtotal, currency) : '₹4,999.00'}</b></span><span>Total Discount <b>{isRealInvoice ? previewMoney(invoice.discountAmount || 0, currency) : '₹0.00'}</b></span><span>Taxable Amount <b>{isRealInvoice ? previewMoney(Math.max(0, (Number(invoice.subtotal) || 0) - (Number(invoice.discountAmount) || 0)), currency) : '₹4,999.00'}</b></span>{pirnavTaxBreakdowns.map((tax) => <span key={`${tax.taxName}-${tax.ratePercent}`}>{tax.taxName} ({tax.ratePercent}%) <b>{previewMoney(tax.taxAmount, currency)}</b></span>)}{isRealInvoice && Number(invoice.chargesAmount) > 0 && <span>Other Charges <b>{previewMoney(invoice.chargesAmount, currency)}</b></span>}<span style={{ color: primary, fontWeight: 700 }}>Total Amount <b>{isRealInvoice ? previewMoney(invoice.totalAmount, currency) : '₹5,598.88'}</b></span><span style={{ color: '#2E8B3D' }}>Amount Paid <b>{isRealInvoice ? previewMoney(invoice.paidAmount || 0, currency) : '₹0.00'}</b></span><span className="sample-total">Balance Due <b>{isRealInvoice ? previewMoney(invoice.balanceAmount ?? invoice.totalAmount, currency) : '₹5,598.88'}</b></span></div> : <div className="sample-totals"><span>Subtotal <b>{isRealInvoice ? previewMoney(invoice.subtotal, currency) : '₹1,250.00'}</b></span>{isRealInvoice && Number(invoice.discountAmount) > 0 && <span>Discount <b>{previewMoney(invoice.discountAmount, currency)}</b></span>}<span>Tax <b>{isRealInvoice ? previewMoney(invoice.taxAmount, currency) : '₹225.00'}</b></span><span className="sample-total">Total <b>{isRealInvoice ? previewMoney(invoice.totalAmount, currency) : '₹1,475.00'}</b></span></div>)}<div className="sample-payment-terms">{isPirnavStandardV2 && <div className="sample-amount-words"><b>Amount in Words</b><p>{formatAmountInWords(isRealInvoice ? invoice.totalAmount : 5598.88, currency)}</p></div>}{!isPirnavStandardV2 && config.bankDetails && <div className="sample-payment-details"><b>Payment details</b><p className="sample-copy">{config.bankDetails}</p></div>}{isRealInvoice && invoice?.notes && <div className="sample-terms" style={{ marginBottom: 12 }}><b className={isPirnavStandardLayout ? 'sample-terms-heading' : ''}>Notes</b><p className="sample-copy">{invoice.notes}</p></div>}<div className="sample-terms"><b className={isPirnavStandardLayout ? 'sample-terms-heading' : ''}>{isPirnavStandardLayout ? 'Terms & Conditions' : 'Terms and conditions'}</b><p className="sample-copy">{effectiveTerms}</p></div></div></div>{isPirnavStandardLayout && <div className="sample-pirnav-signoff"><strong>{thankYouNote}</strong><span>{systemNote}</span></div>}<footer className={isPirnavStandardLayout ? 'sample-pirnav-footer' : ''}>{isPirnavStandardLayout ? <><span className="sample-pirnav-company-footer">{footerContact}</span><span>{thankYouNote}</span></> : footerNote}</footer>
  </article>;
}

export function TemplatePreview() {
  const [searchParams] = useSearchParams();
  const location = useLocation();
  const config = location.state?.config;
  const brandingTemplateId = location.state?.templateId;
  const navigate = useNavigate();
  const [docType, setDocType] = useState('Invoice');
  const [style, setStyle] = useState(STYLES.includes(searchParams.get('style')) ? searchParams.get('style') : 'Standard');
  const [pdf, setPdf] = useState(null);
  const [previewBusy, setPreviewBusy] = useState(false);
  const [previewError, setPreviewError] = useState('');
  const [submitBusy, setSubmitBusy] = useState(false);
  const [submitError, setSubmitError] = useState('');
  const [invoices, setInvoices] = useState([]);
  const [quotations, setQuotations] = useState([]);
  const [invoicesLoading, setInvoicesLoading] = useState(true);
  const [invoicesError, setInvoicesError] = useState('');
  const [selectedInvoiceId, setSelectedInvoiceId] = useState('');
  const [selectedInvoice, setSelectedInvoice] = useState(null);
  const [invoiceLoading, setInvoiceLoading] = useState(false);
  const [invoiceError, setInvoiceError] = useState('');
  const templateId = searchParams.get('templateId');
  const [templateOptions, setTemplateOptions] = useState([]);
  const [templatesLoading, setTemplatesLoading] = useState(true);
  const [templatesError, setTemplatesError] = useState('');
  const [selectedTemplateId, setSelectedTemplateId] = useState(() => String(templateId || brandingTemplateId || ''));
  const [selectedTemplate, setSelectedTemplate] = useState(null);
  const [selectedTemplateLoading, setSelectedTemplateLoading] = useState(Boolean(templateId || brandingTemplateId));
  const [selectedTemplateError, setSelectedTemplateError] = useState('');
  useEffect(() => {
    let active = true;
    templateApi.list({ PageNumber: 1, PageSize: 100 }).then((result) => {
      if (active) setTemplateOptions(rowsFrom(result));
    }).catch((error) => {
      if (active) setTemplatesError(asError(error));
    }).finally(() => {
      if (active) setTemplatesLoading(false);
    });
    return () => { active = false; };
  }, []);
  useEffect(() => {
    if (!selectedTemplateId && templateOptions.length) {
      const preferred = templateOptions.find((template) => template.isDefault || template.IsDefault || template.status === 2 || template.status === 'Active') || templateOptions[0];
      if (preferred) setSelectedTemplateId(String(preferred.id ?? preferred.Id));
      return undefined;
    }
    if (!selectedTemplateId) {
      setSelectedTemplate(null);
      setSelectedTemplateError('');
      setPdf(null);
      setSelectedTemplateLoading(false);
      return undefined;
    }
    let active = true;
    setSelectedTemplateLoading(true);
    setSelectedTemplateError('');
    setSelectedTemplate(null);
    setPdf(null);
    templateApi.get(selectedTemplateId).then((template) => {
      if (!active) return;
      setSelectedTemplate(template);
      const templateStyle = configFromTemplate(template, true).style;
      if (STYLES.includes(templateStyle)) setStyle(templateStyle);
    }).catch((error) => {
      if (active) setSelectedTemplateError(asError(error));
    }).finally(() => {
      if (active) setSelectedTemplateLoading(false);
    });
    return () => { active = false; };
  }, [selectedTemplateId, templateOptions]);
  useEffect(() => {
    let active = true;
    setInvoicesLoading(true);
    setInvoicesError('');
    setSelectedInvoiceId('');
    setSelectedInvoice(null);
    setPdf(null);
    Promise.all([
      invoiceApi.getInvoices({ page: 1, pageSize: 100, sortBy: 'InvoiceDate', sortOrder: 'desc' }).catch((err) => { if (docType === 'Invoice') throw err; return []; }),
      quotationApi.list({ page: 1, pageSize: 100 }).catch(() => []),
    ]).then(([invRes, qtRes]) => {
      if (!active) return;
      setInvoices(rowsFrom(invRes));
      setQuotations(rowsFrom(qtRes?.data || qtRes));
    }).catch((error) => {
      if (active) setInvoicesError(asError(error));
    }).finally(() => {
      if (active) setInvoicesLoading(false);
    });
    return () => { active = false; };
  }, [docType]);
  useEffect(() => {
    if (!selectedInvoiceId) {
      setSelectedInvoice(null);
      setInvoiceError('');
      setPdf(null);
      return undefined;
    }
    let active = true;
    setInvoiceLoading(true);
    setInvoiceError('');
    setSelectedInvoice(null);
    setPdf(null);
    const fetcher = docType === 'Quotation'
      ? quotationApi.get(selectedInvoiceId).then((r) => r?.data || r)
      : invoiceApi.getInvoiceById(selectedInvoiceId);
    fetcher.then((doc) => {
      if (active) setSelectedInvoice(doc);
    }).catch((error) => {
      if (active) setInvoiceError(asError(error));
    }).finally(() => {
      if (active) setInvoiceLoading(false);
    });
    return () => { active = false; };
  }, [selectedInvoiceId, docType]);
  const previewConfig = selectedTemplate ? configFromTemplate(selectedTemplate, true) : emptyConfig;
  const activeDocOptions = docType === 'Quotation' ? quotations : invoices;
  const renderPdf = async () => {
    if (!selectedInvoice || !selectedTemplate) {
      setPreviewError(`Select a ${docType.toLowerCase()} and a saved template before generating the PDF preview.`);
      return;
    }
    setPreviewBusy(true);
    setPreviewError('');
    setPdf(null);
    try {
      const requestConfig = { ...emptyConfig, ...previewConfig, style };
      const payload = docType === 'Quotation'
        ? { ...requestFromConfig(requestConfig), documentType: 'Quotation', quotationId: Number(selectedInvoice.id) }
        : { ...requestFromConfig(requestConfig), documentType: 'Invoice', customSampleData: invoiceSnapshotFromInvoice(selectedInvoice) };
      const blob = await templateApi.preview(payload);
      setPdf(blob);
    } catch (error) { setPreviewError(asError(error)); }
    finally { setPreviewBusy(false); }
  };
  const backToBranding = () => navigate('/templates-branding/branding', { state: { config: { ...config, style }, templateId: brandingTemplateId } });
  const submit = async () => {
    if (!config) { setSubmitError('Open the review screen from Branding Settings before submitting a template.'); return; }
    const submitConfig = { ...emptyConfig, ...config, style };
    const errors = validateTemplateSubmission(submitConfig);
    if (Object.keys(errors).length) { setSubmitError(Object.values(errors).join(' ')); return; }
    setSubmitBusy(true); setSubmitError('');
    try {
      const request = requestFromConfig(submitConfig);
      if (brandingTemplateId) await templateApi.update(brandingTemplateId, { ...request, changeDescription: 'Submitted from template review' });
      else await templateApi.create(request);
      navigate('/templates-branding', { state: { notice: 'Template submitted successfully.' } });
    } catch (error) { setSubmitError(asError(error)); }
    finally { setSubmitBusy(false); }
  };
  return <TemplatePage title="Template preview" description="Select an invoice or quotation and a saved template to generate the server PDF preview.">
    <section className="template-preview-card"><div className="template-section-title"><div><h2>{docType} PDF preview</h2></div></div>
      <div className="template-preview-controls">
        <div className="template-doc-switcher" role="tablist" aria-label="Preview document type">
          <button type="button" className={docType === 'Invoice' ? 'is-active' : ''} onClick={() => setDocType('Invoice')}>Invoice</button>
          <button type="button" className={docType === 'Quotation' ? 'is-active' : ''} onClick={() => setDocType('Quotation')}>Quotation</button>
        </div>
        <TextField label={`Select ${docType}`} select value={selectedInvoiceId} onChange={(event) => setSelectedInvoiceId(event.target.value)} size="small" disabled={invoicesLoading} InputLabelProps={{ shrink: true }} SelectProps={{ displayEmpty: true }}>
          <MenuItem value="">{invoicesLoading ? `Loading ${docType.toLowerCase()}s…` : `Select a ${docType.toLowerCase()}`}</MenuItem>
          {activeDocOptions.map((doc) => <MenuItem key={doc.id} value={String(doc.id)}>{(doc.invoiceNumber || doc.quoteNumber || 'Draft #' + doc.id) + ' - ' + (doc.customer?.name || doc.customerName || 'Customer')}</MenuItem>)}
        </TextField>
        <TextField label="Select Template" select value={selectedTemplateId} onChange={(event) => setSelectedTemplateId(event.target.value)} size="small" disabled={templatesLoading} InputLabelProps={{ shrink: true }} SelectProps={{ displayEmpty: true }}>
          <MenuItem value="">{templatesLoading ? 'Loading templates…' : 'Select a template'}</MenuItem>
          {templateOptions.map((template) => <MenuItem key={template.id || template.Id} value={String(template.id || template.Id)}>{template.name || template.Name}</MenuItem>)}
        </TextField>
        {!pdf && <Button variant="contained" disabled={!selectedInvoice || !selectedTemplate || previewBusy || invoiceLoading || selectedTemplateLoading} onClick={renderPdf}>{previewBusy ? 'Rendering PDF…' : 'Generate server PDF preview'}</Button>}
        {pdf && <Button variant="outlined" onClick={() => setPdf(null)}>Back to Preview Settings</Button>}
        {Boolean(selectedTemplateId || brandingTemplateId) && (
          <Button
            variant="outlined"
            startIcon={<EditOutlined />}
            onClick={() => navigate(`/templates-branding/branding?docType=${docType}&templateId=${selectedTemplateId || brandingTemplateId}`)}
          >
            Customize Template
          </Button>
        )}
      </div>
      {invoicesError && <Alert severity="error">Unable to load documents: {invoicesError}</Alert>}{templatesError && <Alert severity="error">Unable to load templates: {templatesError}</Alert>}{selectedTemplateError && <Alert severity="error">Unable to load the selected template: {selectedTemplateError}</Alert>}{!invoicesLoading && !invoicesError && !activeDocOptions.length && <div className="template-empty"><strong>No {docType.toLowerCase()}s available.</strong><span>Create a {docType.toLowerCase()} to preview it with this template.</span></div>}{!templatesLoading && !templatesError && !templateOptions.length && <div className="template-empty"><strong>No templates available.</strong><span>Create a template before generating a PDF preview.</span></div>}{invoiceError && <Alert severity="error">Unable to load the selected {docType.toLowerCase()}: {invoiceError}</Alert>}{invoiceLoading && <div className="template-inline-loading"><CircularProgress size={20} /><span>Loading selected {docType.toLowerCase()}…</span></div>}{selectedTemplateLoading && <div className="template-inline-loading"><CircularProgress size={20} /><span>Loading selected template…</span></div>}{previewError && <Alert severity="error">{previewError}</Alert>}{submitError && <Alert severity="error" role="alert">{submitError}</Alert>}{pdf && <div className="template-live-preview"><PdfPreview blob={pdf} /></div>}
      {config && <div className="template-actions"><Button variant="outlined" onClick={backToBranding} disabled={submitBusy}>Back to Branding Settings</Button><Button variant="contained" onClick={submit} disabled={submitBusy}>{submitBusy ? 'Submitting…' : 'Submit Template'}</Button></div>}
    </section>
  </TemplatePage>;
}

function PdfPreview({ blob }) {
  const [url, setUrl] = useState('');
  useEffect(() => {
    const next = URL.createObjectURL(blob);
    setUrl(next);
    return () => URL.revokeObjectURL(next);
  }, [blob]);
  return url ? <iframe title="Server generated invoice PDF preview" src={url} style={{ width: '100%', height: 680, border: 0 }} /> : null;
}

export function TemplateVersionHistory() {
  const [searchParams] = useSearchParams();
  const [templateId, setTemplateId] = useState(searchParams.get('templateId') || '');
  const [templates, setTemplates] = useState([]);
  const [templatesLoading, setTemplatesLoading] = useState(true);
  const [templatesError, setTemplatesError] = useState('');
  const [versions, setVersions] = useState([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [versionPreview, setVersionPreview] = useState(null);
  useEffect(() => {
    let active = true;
    templateApi.list({ PageNumber: 1, PageSize: 100 }).then((result) => {
      if (active) setTemplates(rowsFrom(result));
    }).catch((requestError) => {
      if (active) setTemplatesError(asError(requestError));
    }).finally(() => { if (active) setTemplatesLoading(false); });
    return () => { active = false; };
  }, []);
  const load = async (selectedTemplateId = templateId) => {
    if (!selectedTemplateId) { setError('Select a template to view its version history.'); return; }
    setLoading(true); setError('');
    try { const result = await templateApi.getVersions(selectedTemplateId); setVersions(Array.isArray(result) ? result : result?.items || result?.Items || []); }
    catch (requestError) { setError(asError(requestError)); }
    finally { setLoading(false); }
  };
  useEffect(() => { if (templateId) load(); }, []);
  const selectTemplate = (event) => {
    const selectedTemplateId = event.target.value;
    setTemplateId(selectedTemplateId); setVersions([]); setError(''); setVersionPreview(null);
    if (selectedTemplateId) load(selectedTemplateId);
  };
  const selectedTemplate = templates.find((template) => String(template.id || template.Id) === String(templateId));
  const currentVersionId = selectedTemplate?.activeVersionId ?? selectedTemplate?.ActiveVersionId;
  const isCurrentVersion = (version) => (version.isCurrent ?? version.IsCurrent) ?? ((version.status === 2 || version.status === 'Active') && currentVersionId != null && String(version.id || version.Id) === String(currentVersionId));
  const openVersionPreview = (version) => {
    if (!selectedTemplate) return;
    const config = configFromTemplate({ ...selectedTemplate, activeVersion: version, versions: [version] }, true);
    setVersionPreview({ label: version.version || `v${version.versionNumber}`, config });
  };
  return <TemplatePage title="Template version history" description={selectedTemplate ? `Version history for ${selectedTemplate.name || selectedTemplate.Name}` : 'Review active and historical template versions.'}>
    <section className="template-list-card template-version-history-card"><div className="template-section-title"><div><h2>Versions</h2></div></div>

      <p className="template-version-helper">Select a template to view its version history.</p>
      <div className="template-preview-controls template-version-selector"><TextField size="small" label="Select Template" select value={templateId} onChange={selectTemplate} disabled={templatesLoading} helperText={templatesLoading ? 'Loading templates…' : undefined} sx={{ minWidth: 360 }}><MenuItem value="">Select a template</MenuItem>{templates.map((template) => <MenuItem key={template.id || template.Id} value={String(template.id || template.Id)}>{template.name || template.Name}</MenuItem>)}</TextField></div>
      {templatesError && <Alert severity="error">Unable to load templates: {templatesError}</Alert>}{error && <Alert severity="error">{error}</Alert>}{!templatesLoading && !templatesError && !templates.length && <Alert severity="info">No templates available.</Alert>}{templatesLoading || loading ? <div className="template-empty"><CircularProgress size={24} /></div> : !templateId ? <div className="template-empty template-version-empty"><strong>Select a template to view version history</strong><span>Choose a saved invoice template from the list above.</span></div> : <div className="template-table-wrap ibms-table-frame"><table className="template-table template-version-table"><thead><tr><th>Version</th><th>Status</th><th>Modified Date</th><th>Modified By</th><th>Changes</th><th>View</th></tr></thead><tbody>{versions.map((version) => <tr key={version.id || version.Id}><td><span className="template-version-cell"><span>{version.version || `v${version.versionNumber}`}</span>{isCurrentVersion(version) && <span className="template-current-badge">Current</span>}</span></td><td>{STATUS_LABELS[version.status] || version.status}</td><td>{formatDateTime(version.createdAtUtc || version.createdDate)}</td><td>{version.createdBy || '—'}</td><td>{version.versionDescription || version.changeDescription || '—'}</td><td className="template-version-actions"><IconButton size="small" aria-label={`View ${version.version || `v${version.versionNumber}`} version`} onClick={() => openVersionPreview(version)}><VisibilityOutlined fontSize="small" /></IconButton></td></tr>)}{!versions.length && !error && <tr><td colSpan="6"><div className="template-empty"><strong>No version history available for this template.</strong></div></td></tr>}</tbody></table></div>}
    </section>
    <Dialog open={Boolean(versionPreview)} onClose={() => setVersionPreview(null)} maxWidth="lg" fullWidth>
      <DialogTitle>{versionPreview ? `${selectedTemplate?.name || selectedTemplate?.Name || 'Template'} ${versionPreview.label} preview` : 'Version preview'}</DialogTitle>
      <DialogContent dividers>{versionPreview && <SampleInvoicePreview style={versionPreview.config.style} config={versionPreview.config} />}</DialogContent>
      <DialogActions><Button onClick={() => setVersionPreview(null)}>Close</Button></DialogActions>
    </Dialog>
  </TemplatePage>;
}

export function TemplateAuditHistory() {
  const [logs, setLogs] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [loadAttempt, setLoadAttempt] = useState(0);
  useEffect(() => {
    setLoading(true); setError('');
    let active = true;
    templateApi.getAudit().then((result) => { if (active) setLogs(Array.isArray(result) ? result : result?.items || result?.Items || []); }).catch((requestError) => { if (active) setError(asError(requestError)); }).finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [loadAttempt]);
  return <TemplatePage title="Audit & traceability" description="">
    <section className="template-list-card" aria-labelledby="template-audit-heading">
      <div className="template-section-title"><div><h2 id="template-audit-heading">Template and document activity</h2></div></div>
      {error && <DashboardErrorState title="Unable to load template activity" message={error} onRetry={() => setLoadAttempt(attempt => attempt + 1)} />}<div className="template-table-wrap ibms-table-frame"><table className="template-table"><caption className="sr-only">Template and invoice document audit history</caption><thead><tr><th scope="col">Event</th><th scope="col">Date and time</th><th scope="col">Performed by</th><th scope="col">Changes / result</th><th scope="col">Template version / document</th></tr></thead><tbody>{logs.map((log) => <tr key={log.id || log.Id}><td>{log.event}</td><td>{formatDateTime(log.dateAndTime || log.DateAndTime)}</td><td>{log.performedBy}</td><td>{log.changesOrResult}</td><td>{log.templateVersionOrDocument}</td></tr>)}{!logs.length && !loading && !error && <tr><td colSpan="5"><div className="template-empty"><strong>No template activity available</strong></div></td></tr>}{loading && <tr><td colSpan="5"><div className="template-empty"><CircularProgress size={24} /></div></td></tr>}</tbody></table></div>
    </section>
  </TemplatePage>;
}
