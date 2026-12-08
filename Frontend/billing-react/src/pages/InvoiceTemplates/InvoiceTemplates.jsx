import { useNavbarSearch } from '../../hooks/useNavbarSearch';
import { FilterSelectField } from '../../components/FilterSelectField';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { displayDate as formatPreviewDate, displayDateTime as formatDateTime } from '../../utils/localDate';
import { useDraftState, useFormDraft } from '../../context/FormDraftContext';
import { INDIAN_NETBANKING_BANKS } from '../../constants/indianBanks';
import { Fragment, useEffect, useMemo, useState } from 'react';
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
import EditOutlined from '@mui/icons-material/EditOutlined';
import ErrorOutline from '@mui/icons-material/ErrorOutline';
import ImageOutlined from '@mui/icons-material/ImageOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import StarOutline from '@mui/icons-material/StarOutline';
import ToggleOff from '@mui/icons-material/ToggleOff';
import ToggleOn from '@mui/icons-material/ToggleOn';
import VerifiedOutlined from '@mui/icons-material/VerifiedOutlined';
import VisibilityOutlined from '@mui/icons-material/VisibilityOutlined';
import { invoiceApi, templateApi } from 'billing-api-client';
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
  return { ...emptyConfig, name: templateName, description: template.description || template.Description || '', style: typeof (template.style ?? template.Style) === 'number' ? (STYLES[(template.style ?? template.Style) - 1] || 'Standard') : (template.style || template.Style || 'Standard'), company: company.companyName || company.company || '', address: company.addressLine1 || company.address || '', email: company.email || company.Email || '', phone: company.phone || company.Phone || '', website: company.website || company.Website || '', registration: company.registrationNumber || company.taxId || company.registration || '', primary: branding.primaryColor || branding.primary || emptyConfig.primary, secondary: branding.secondaryColor || branding.secondary || emptyConfig.secondary, logoName: branding.logoName || '', logoUrl: branding.logoUrl || '', logoPosition: branding.logoPosition || 'left', logoWidth: branding.logoWidth || 96, header: terms.headerText || terms.header || '', footer: terms.footerNote || terms.footer || '', paymentMethod, payment: payment.paymentNotes || payment.payment || '', accountHolderName: payment.accountHolderName || '', bankName: payment.bankName || '', accountNumber: payment.accountNumber || '', ifscCode: payment.ifscCode || '', branch, upiId: payment.upiId || '', netBankingEnabled, netBankingProvider, netBankingBanks, netBankingInstructions, paymentProvider: payment.paymentProvider || payment.PaymentProvider || paymentProvider, providerName, securePaymentLink, cardPaymentInstructions, paymentDetails, terms: terms.termsAndConditions || terms.terms || '', usePirnavStandardLayout: Boolean(layout.usePirnavStandardLayout || layout.UsePirnavStandardLayout), showLogo: (layout.showLogo ?? layout.ShowLogo) !== false, templateDesign: detectedDesign, sections: { ...DEFAULT_SECTIONS, ...(layout.sections || layout.Sections || {}) } };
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
const requestFromConfig = (config, extra = {}) => ({ name: config.name.trim(), description: config.description || null, style: config.style, branding: { logoUrl: config.logoUrl || null, logoName: config.logoName || null, logoPosition: config.logoPosition, logoWidth: config.logoWidth, primaryColor: config.primary, secondaryColor: config.secondary }, companyDetails: { companyName: config.company, addressLine1: config.address, email: config.email || null, phone: config.phone || null, website: config.website || null }, layout: { usePirnavStandardLayout: config.templateDesign === 'WaveClean' ? false : Boolean(config.usePirnavStandardLayout), showLogo: config.logoUrl ? true : config.showLogo !== false, templateDesign: config.templateDesign || (config.name && config.name.toLowerCase().includes('wave') ? 'WaveClean' : null), sections: config.sections }, paymentInstructions: { paymentNotes: null, bankDetails: paymentDetailsText(config) || null, accountHolderName: config.accountHolderName || null, bankName: config.bankName || null, accountNumber: config.accountNumber || null, ifscCode: config.ifscCode || null, branch: config.branch || null, upiId: config.upiId || null, netBankingEnabled: config.netBankingEnabled !== false, netBankingProvider: config.netBankingProvider || 'Razorpay NetBanking', netBankingBanks: config.netBankingBanks || null, netBankingInstructions: config.netBankingInstructions || null, paymentProvider: config.paymentProvider || 'Razorpay', cardPaymentInstructions: config.cardPaymentInstructions || null }, terms: { headerText: config.header, footerNote: config.footer, termsAndConditions: config.terms }, sections: config.sections, ...extra });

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

function TemplateActionsMenu({ template, isActive, isDraft, isDefault, isSystemTemplate, busy, onView, onEdit, onDefault, onStatus, onDelete }) {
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
      <MenuItem onClick={() => select(onEdit)}><ListItemIcon><EditOutlined fontSize="small" /></ListItemIcon>Edit</MenuItem>
      {isActive && !isDefault && <MenuItem disabled={busy} onClick={() => select(onDefault)}><ListItemIcon><StarOutline fontSize="small" /></ListItemIcon>Make default</MenuItem>}
      <MenuItem className={isActive ? 'is-destructive' : undefined} disabled={busy} onClick={() => select(onStatus)}><ListItemIcon>{isActive ? <ToggleOff fontSize="small" /> : <ToggleOn fontSize="small" />}</ListItemIcon>{isActive ? 'Deactivate' : 'Activate'}</MenuItem>
      {!isSystemTemplate && !isDefault && (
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
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [loadError, setLoadError] = useState('');
  const [page, setPage] = useState(1);
  const [pageCount, setPageCount] = useState(1);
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
  const load = async () => {
    setLoading(true); setError(''); setLoadError('');
    try {
      const result = await templateApi.list({ Search: search || undefined, Status: status || undefined, Style: style || undefined, PageNumber: page, PageSize: 10 });
      setTemplates(rowsFrom(result));
      setPageCount(Math.max(1, Number(result?.totalPages || result?.TotalPages || 1)));
    } catch (requestError) { setLoadError(asError(requestError)); }
    finally { setLoading(false); }
  };
  useEffect(() => { load(); }, [search, status, style, page]);
  const visibleTemplates = useMemo(() => templates.filter(t => t.status !== 4 && t.status !== 'Archived'), [templates]);
  const templateKey = (template) => template.id ?? template.Id;
  const isActiveTemplate = (template) => template.status === 2 || template.status === 'Active';
  const isDraftTemplate = (template) => template.status === 1 || template.status === 'Draft';
  const isDefaultTemplate = (template) => Boolean(template.isDefault || template.IsDefault) && isActiveTemplate(template);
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
  return <TemplatePage title="Invoice templates" description="Search and manage the invoice layouts available to your organization." actions={<div className="template-heading-actions"><Button variant="outlined" onClick={() => setTemplateGalleryOpen(true)}>Templates</Button><Button variant="contained" startIcon={<Add />} onClick={() => navigate('/templates-branding/new')}>Create template</Button></div>}>
    <TemplateSuccessNotice message={notice} onClose={() => setNotice('')} />{error && <Alert severity="error" onClose={() => setError('')}>{error}</Alert>}
    <section className="template-list-card" aria-labelledby="template-list-heading">
      <div className="template-section-title"><div><h2 id="template-list-heading">Templates</h2></div></div>
      <div className="template-list-filters">
        <TextField label="Search templates" value={search} onChange={(event) => setSearch(event.target.value)} size="small" />
        <FilterSelectField label="Status" select value={status} onChange={(event) => setStatus(event.target.value)} size="small"><MenuItem value="">All Statuses</MenuItem><MenuItem value="Active">Active</MenuItem><MenuItem value="Inactive">Inactive</MenuItem></FilterSelectField>
        <FilterSelectField label="Style" select value={style} onChange={(event) => setStyle(event.target.value)} size="small"><MenuItem value="">All styles</MenuItem>{STYLES.map((value) => <MenuItem key={value} value={value}>{value}</MenuItem>)}</FilterSelectField>
      </div>

      {loading ? <div className="template-empty"><CircularProgress size={24} /><span>Loading templates…</span></div> : loadError ? <DashboardErrorState title="Unable to load templates" message={loadError} onRetry={load} /> : <div className="template-table-wrap ibms-table-frame" role="region" aria-label="Scrollable invoice templates" tabIndex={0}>
        <table className="template-table">
          <caption className="sr-only">Invoice templates with version and status</caption>
          <thead><tr><th scope="col">Template name</th><th scope="col">Style</th><th scope="col">Version</th><th scope="col">Status</th><th scope="col">Last modified date</th><th scope="col">Last modified user</th><th scope="col" className="template-actions-heading">Actions</th></tr></thead>
          <tbody>{visibleTemplates.map((template) => {
            const id = templateKey(template);
            const isSystem = template.createdBy === 'SystemSeed' || template.lastModifiedUser === 'SystemSeed' || template.updatedBy === 'SystemSeed';
            return <tr key={id}><td><span className="template-name-cell"><Link className="template-name-link" to={`/templates-branding/${id}/edit`}>{template.name || template.Name}</Link>{(template.isDefault || template.IsDefault) && <span className="template-default-badge">Default</span>}</span></td><td>{typeof template.style === 'number' ? STYLES[template.style - 1] : template.style}</td><td>{template.version || `v${template.currentVersionNumber}`}</td><td>{STATUS_LABELS[template.status] || template.status}</td><td>{formatDateTime(template.lastModifiedDate || template.lastModified || template.updatedAtUtc || template.createdAtUtc)}</td><td>{template.lastModifiedUser || template.updatedBy || template.createdBy}</td><td className="template-actions-cell"><TemplateActionsMenu
              template={template} isActive={isActiveTemplate(template)} isDraft={isDraftTemplate(template)} isDefault={isDefaultTemplate(template)}
              isSystemTemplate={isSystem}
              busy={statusBusyId === id || defaultBusyId === id || (deleteBusy && deleteTarget && templateKey(deleteTarget) === id)}
              onView={() => openTemplatePreview(template)} onEdit={() => navigate(`/templates-branding/${id}/edit`)}
              onDefault={() => setDefaultTemplate(template)}
              onStatus={() => isDraftTemplate(template) ? activateDraftTemplate(template) : updateTemplateStatus(template)}
              onDelete={() => setDeleteTarget(template)}
            /></td></tr>;
          })}{visibleTemplates.length === 0 && <tr><td colSpan="7"><div className="template-empty"><strong>{search || status || style ? 'No matching templates' : 'No templates available'}</strong></div></td></tr>}</tbody>
        </table>
      </div>}
      <div className="template-actions"><Button disabled={page <= 1 || loading} onClick={() => setPage((value) => value - 1)}>Previous</Button><span>Page {page} of {pageCount}</span><Button disabled={page >= pageCount || loading} onClick={() => setPage((value) => value + 1)}>Next</Button></div>
      <p className="template-list-footnote">{visibleTemplates.length} templates shown</p>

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
      <DialogTitle id="template-gallery-title" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
        <span>Choose an invoice template</span>
        <Button variant="outlined" size="small" startIcon={<CloudUploadOutlined />} onClick={() => { setTemplateGalleryOpen(false); setUploadModalOpen(true); }}>
          Upload New Template
        </Button>
      </DialogTitle>
      <DialogContent dividers>
        <p className="template-gallery-intro">Pick a design to start with, or upload your existing company invoice layout. You can customize colors, logos, and sections before saving.</p>
        <div className="template-gallery-grid">
          {SAMPLE_TEMPLATE_DESIGNS.filter((d) => !deletedSampleIds.includes(String(d.id))).map((design) => (
            <article className="template-gallery-card" key={design.id}>
              <div className="template-gallery-card-heading">
                <div>
                  <h3>{design.name}</h3>
                  <p>{design.description}</p>
                </div>
                <Chip label={design.isCustom ? 'Uploaded' : design.config.style} color={design.isCustom ? 'primary' : 'default'} size="small" />
              </div>
              <div className="template-gallery-preview">
                <SampleInvoicePreview style={design.config.style} config={design.config} />
              </div>
              {design.canDelete ? (
                <div style={{ display: 'flex', gap: '8px', alignItems: 'center', justifyContent: 'flex-end', width: '100%', marginTop: '4px' }}>
                  <Button
                    variant="contained"
                    sx={{ flex: 1 }}
                    onClick={() => {
                      setTemplateGalleryOpen(false);
                      navigate('/templates-branding/new', { state: { config: design.config, creationFlow: true } });
                    }}
                  >
                    Use this template
                  </Button>
                  <Button
                    variant="outlined"
                    color="error"
                    startIcon={<DeleteOutline />}
                    onClick={() => { setDeleteError(''); setDeleteTarget({ ...design, isSamplePreset: true }); }}
                  >
                    Delete
                  </Button>
                </div>
              ) : (
                <Button
                  variant="contained"
                  onClick={() => {
                    setTemplateGalleryOpen(false);
                    navigate('/templates-branding/new', { state: { config: design.config, creationFlow: true } });
                  }}
                >
                  Use this template
                </Button>
              )}
            </article>
          ))}

          {templates
            .filter((t) => {
              const creator = t.createdBy || t.CreatedBy || '';
              const modifier = t.lastModifiedUser || t.LastModifiedUser || '';
              const updater = t.updatedBy || t.UpdatedBy || '';
              const isSeed = creator === 'SystemSeed' || modifier === 'SystemSeed' || updater === 'SystemSeed';
              const isArchived = t.status === 4 || t.status === 'Archived';
              return !isSeed && !isArchived;
            })
            .map((t) => {
              const tConfig = configFromTemplate(t, true);
              const id = templateKey(t);
              const isDefault = isDefaultTemplate(t);
              return (
                <article className="template-gallery-card custom-uploaded-card" key={`uploaded-${id}`}>
                  <div className="template-gallery-card-heading">
                    <div>
                      <h3>{t.name || t.Name}</h3>
                      <p>{t.description || t.Description || 'Custom uploaded template'}</p>
                    </div>
                    <Chip label="Uploaded" color="secondary" size="small" />
                  </div>
                  <div className="template-gallery-preview">
                    <SampleInvoicePreview style={tConfig.style} config={tConfig} />
                  </div>
                  <div style={{ display: 'flex', gap: '8px', alignItems: 'center', justifyContent: 'flex-end', width: '100%', marginTop: '4px' }}>
                    <Button
                      variant="contained"
                      sx={{ flex: 1 }}
                      onClick={() => {
                        setTemplateGalleryOpen(false);
                        navigate(`/templates-branding/${id}/edit`);
                      }}
                    >
                      Use this template
                    </Button>
                    {!isDefault && (
                      <Button
                        variant="outlined"
                        color="error"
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
const emptyConfig = { name: '', style: 'Standard', description: '', company: '', address: '', email: '', phone: '', website: '', registration: '', primary: '#6B2E0C', secondary: '#F7EDE5', header: '', footer: 'Thank you for choosing us! This is a system-generated invoice and does not require a physical signature.', paymentMethod: '', payment: '', accountHolderName: '', bankName: '', accountNumber: '', ifscCode: '', branch: '', upiId: '', netBankingEnabled: true, netBankingProvider: 'Razorpay NetBanking', netBankingBanks: '', netBankingInstructions: 'Select your bank at checkout and authorize via Retail or Corporate NetBanking OTP.', paymentProvider: '', providerName: '', securePaymentLink: '', cardPaymentInstructions: '', paymentDetails: '', terms: '1. Payment should be made against this invoice as per the agreed payment terms.\n2. Please mention the invoice number in all payment references.\n3. Any billing discrepancy should be reported within 7 days from the invoice date.\n4. Services are subject to the agreed scope and commercial terms.', logoName: '', logoUrl: '', logoPosition: 'right', logoWidth: 132, showLogo: true, usePirnavStandardLayout: true, templateDesign: '', sections: DEFAULT_SECTIONS };
const SAMPLE_TEMPLATE_DESIGNS = [
  { id: 'executive-blue', name: 'Executive Blue', description: 'A crisp, professional layout for client-facing invoices.', config: { ...emptyConfig, name: 'Executive Blue', style: 'Professional', company: 'Northstar Consulting', primary: '#24476B', secondary: '#E8EFF6', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'modern-teal', name: 'Modern Teal', description: 'A clean, contemporary look with a calm teal accent.', config: { ...emptyConfig, name: 'Modern Teal', style: 'Standard', company: 'Evergreen Studio', primary: '#087E8B', secondary: '#E5F4F3', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'classic-burgundy', name: 'Classic Burgundy', description: 'A traditional design with strong headings and warm contrast.', config: { ...emptyConfig, name: 'Classic Burgundy', style: 'Professional', company: 'Cedar & Co.', primary: '#762F43', secondary: '#F5E9EC', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'compact-sage', name: 'Compact Sage', description: 'A compact, easy-to-scan layout for frequent billing.', config: { ...emptyConfig, name: 'Compact Sage', style: 'Compact', company: 'Meadow Services', primary: '#48624B', secondary: '#EAF0E8', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'midnight-gold', name: 'Midnight Gold', description: 'A premium dark-blue identity with restrained gold accents.', config: { ...emptyConfig, name: 'Midnight Gold', style: 'Professional', company: 'Aurelia Partners', primary: '#172A46', secondary: '#F3EBD8', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'terracotta-studio', name: 'Terracotta Studio', description: 'Warm, expressive colors for creative businesses and studios.', config: { ...emptyConfig, name: 'Terracotta Studio', style: 'Standard', company: 'Clay House Creative', primary: '#B65C3A', secondary: '#F8ECE5', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'minimal-charcoal', name: 'Minimal Charcoal', description: 'A quiet monochrome layout with clear invoice hierarchy.', config: { ...emptyConfig, name: 'Minimal Charcoal', style: 'Compact', company: 'Form & Function', primary: '#343A40', secondary: '#ECEFF1', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'ocean-cobalt', name: 'Ocean Cobalt', description: 'Confident cobalt details for technology and consulting invoices.', config: { ...emptyConfig, name: 'Ocean Cobalt', style: 'Professional', company: 'Bluewave Technologies', primary: '#3157A4', secondary: '#E9EEFA', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'orchid-luxe', name: 'Orchid Luxe', description: 'Elegant plum tones for boutique and premium services.', config: { ...emptyConfig, name: 'Orchid Luxe', style: 'Standard', company: 'Orchid House', primary: '#70436E', secondary: '#F3EAF2', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'citrus-fresh', name: 'Citrus Fresh', description: 'Fresh green accents and compact spacing for everyday billing.', config: { ...emptyConfig, name: 'Citrus Fresh', style: 'Compact', company: 'Citrus Supply Co.', primary: '#4D7028', secondary: '#EEF4E5', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'slate-copper', name: 'Slate & Copper', description: 'A polished slate palette warmed with copper-colored details.', config: { ...emptyConfig, name: 'Slate & Copper', style: 'Professional', company: 'Copperline Services', primary: '#46515B', secondary: '#F2E9E1', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'skyline-lilac', name: 'Skyline Lilac', description: 'Airy blue and lilac accents for modern client services.', config: { ...emptyConfig, name: 'Skyline Lilac', style: 'Standard', company: 'Skyline Studio', primary: '#5967A8', secondary: '#EEF0FA', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'espresso-cream', name: 'Espresso Cream', description: 'A warm, understated layout with a refined coffee-toned palette.', config: { ...emptyConfig, name: 'Espresso Cream', style: 'Compact', company: 'Roast & Ritual', primary: '#634331', secondary: '#F4EEE7', logoPosition: 'left', usePirnavStandardLayout: false } },
  { id: 'coral-clean', name: 'Coral Clean', description: 'Bright coral highlights in a clean, approachable invoice design.', config: { ...emptyConfig, name: 'Coral Clean', style: 'Standard', company: 'Coral Coast Studio', primary: '#C6534B', secondary: '#F9ECEA', logoPosition: 'right', usePirnavStandardLayout: false } },
  { id: 'wave-clean', name: 'Wave Clean', description: 'Corporate Wave layout with a top accent bar, bold invoice header, clean table, and prominent totals.', canDelete: true, isCustom: true, config: { ...emptyConfig, name: 'Wave Clean', style: 'Professional', company: 'Your Company Name', primary: '#137E88', secondary: '#F0F9FA', logoPosition: 'left', templateDesign: 'WaveClean', usePirnavStandardLayout: false } },
];

const validateContactField = (key, value) => {
  const text = value.trim();
  if (key === 'email') {
    if (!text) return 'Email address is required.';
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text) ? '' : 'Enter a valid email address.';
  }
  if (key === 'phone') {
    if (!text) return 'Phone number is required.';
    if (!/^[\d()+-]+$/.test(text)) return 'Phone number must not contain spaces and can use only digits, parentheses, hyphens, and +.';
    const normalized = text.replace(/[()-]/g, '');
    return /^(?:\+91)?[6-9]\d{9}$/.test(normalized) ? '' : 'Enter a 10-digit Indian mobile number, optionally prefixed with +91.';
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
  if (key === 'accountHolderName' || key === 'bankName') return text ? '' : 'This field is required for bank transfer.';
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
  if (['ifscCode', 'branch'].includes(key) && !required && !String(value || '').trim()) return '';
  return validatePaymentField(key, value);
};
const validateTemplateSubmission = (config) => {
  const errors = {};
  if (!config.name?.trim()) errors.name = 'Template name is required.';
  else if (config.name.trim().length < 2) errors.name = 'Template name must contain at least 2 characters.';
  ['email', 'phone', 'website'].forEach((key) => {
    const error = validateContactField(key, config[key] || '');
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
  return <>
    <div className="template-fields">
      <TextField label="Template name" required error={Boolean(errors.name)} helperText={errors.name} {...text('name')} fullWidth />
      <TextField label="Template style" select {...text('style')} fullWidth>{STYLES.map((item) => <MenuItem key={item} value={item}>{item}</MenuItem>)}</TextField>
      <TextField
        label="Layout Design"
        select
        value={value.templateDesign || 'Standard'}
        onChange={(event) => onChange('templateDesign', event.target.value)}
        fullWidth
        helperText="Choose invoice layout structure"
      >
        <MenuItem value="Standard">Standard Layout</MenuItem>
        <MenuItem value="WaveClean">Wave Clean (Top Accent Bar, Bold Totals)</MenuItem>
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

function BrandingFields({ value, onChange, onBlur, errors = {}, onLogoChange, onLogoError, onRemoveLogo }) {
  const text = (key) => ({ value: value[key], onChange: (event) => onChange(key, event.target.value), onBlur: () => onBlur?.(key, value[key]) });
  return <>
    <h3>Company details</h3><div className="template-fields"><TextField label="Company or organization name" {...text('company')} fullWidth /><TextField label="Address" {...text('address')} multiline minRows={2} fullWidth /><TextField label="Email address" type="email" required error={Boolean(errors.email)} helperText={errors.email} {...text('email')} fullWidth /><TextField label="Phone number" type="tel" required error={Boolean(errors.phone)} helperText={errors.phone} {...text('phone')} fullWidth /><TextField label="Website (optional)" type="url" error={Boolean(errors.website)} helperText={errors.website} {...text('website')} fullWidth /></div>
    <h3>Logo and colors</h3>
    <label className="template-upload">
      <ImageOutlined />
      <span>{value.logoName || 'Choose image for sample preview'}</span>
      <input type="file" accept=".jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp" onChange={onLogoChange} aria-label="Choose an image for sample preview" />
    </label>
    <p style={{ margin: '4px 0 12px', fontSize: '0.8rem', color: '#64748b' }}>Supported image formats: PNG, JPG, JPEG, WebP. Maximum file size: 2 MB.</p>
    {value.logoUrl && (
      <div style={{ display: 'flex', alignItems: 'center', gap: 14, margin: '8px 0 16px' }}>
        <img className="template-logo-preview" style={{ width: value.logoWidth, objectPosition: value.logoPosition }} src={value.logoUrl} alt="Selected logo sample preview" onError={onLogoError} />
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
    <h3>Invoice content</h3><div className="template-fields"><TextField label="Header text" inputProps={{ maxLength: 120 }} error={Boolean(errors.header)} helperText={errors.header} {...text('header')} multiline minRows={2} fullWidth /></div>
    
    <div style={{ marginTop: 24, marginBottom: 24, padding: 20, border: '1px solid #e2e8f0', borderRadius: 12, backgroundColor: '#ffffff' }}>
      <h3 style={{ margin: '0 0 8px 0', fontSize: '1.1rem', color: '#1e293b' }}>Payment Methods & Instructions</h3>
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
          <TextField label="Internet Banking Gateway" select value={value.netBankingProvider || 'Razorpay NetBanking'} onChange={(event) => onChange('netBankingProvider', event.target.value)} fullWidth>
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
          <TextField label="Account Holder Name" {...text('accountHolderName')} fullWidth />
          <TextField label="Bank Name" {...text('bankName')} fullWidth />
          <TextField label="Account Number" inputProps={{ inputMode: 'numeric', pattern: '[0-9]*', maxLength: 18 }} error={Boolean(errors.accountNumber)} helperText={errors.accountNumber} {...text('accountNumber')} fullWidth />
          <TextField label="IFSC Code" inputProps={{ maxLength: 11 }} error={Boolean(errors.ifscCode)} helperText={errors.ifscCode} {...text('ifscCode')} fullWidth />
          <TextField label="Branch" inputProps={{ maxLength: 100 }} error={Boolean(errors.branch)} helperText={errors.branch} {...text('branch')} fullWidth />
        </div>
      </div>

      {/* 3. Card & Gateway Section */}
      <div style={{ padding: 16, backgroundColor: '#f8fafc', borderRadius: 8, border: '1px solid #e2e8f0' }}>
        <h4 style={{ margin: '0 0 6px 0', color: '#0f172a' }}>💳 Credit / Debit Cards & Razorpay</h4>
        <p style={{ margin: '0 0 12px 0', fontSize: '0.8rem', color: '#64748b' }}>Online gateway settings for card checkout. Toggle Sandbox (Test Mode) vs Live Working Mode or configure Razorpay keys in <Link to="/payments?gateway=settings" style={{ color: '#65442E', fontWeight: 700 }}>Payments → Gateway Mode</Link>.</p>
        <div className="template-fields">
          <TextField label="Payment Gateway" select value={value.paymentProvider || 'Razorpay'} onChange={(event) => onChange('paymentProvider', event.target.value)} fullWidth>
            <MenuItem value="Razorpay">Razorpay</MenuItem>
            <MenuItem value="Stripe">Stripe</MenuItem>
            <MenuItem value="Other">Other</MenuItem>
          </TextField>
          <TextField label="Card Payment Instructions" placeholder="Pay securely using Credit Cards, Debit Cards, NetBanking, or Wallets powered by Razorpay." {...text('cardPaymentInstructions')} multiline minRows={2} fullWidth />
        </div>
      </div>
    </div>

    <div className="template-fields"><TextField label="Terms and conditions" {...text('terms')} multiline minRows={3} fullWidth /><TextField label="Footer text" {...text('footer')} multiline minRows={2} fullWidth /></div>
  </>;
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
    const next = !config.name.trim() ? { name: 'Template name is required.' } : config.name.trim().length < 2 ? { name: 'Template name must contain at least 2 characters.' } : {};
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
  const location = useLocation();
  const templateId = location.state?.templateId;
  const [activeTemplateId, setActiveTemplateId] = useState(templateId);
  const draft = useFormDraft(`template:${templateId || 'new'}`);
  const navigate = useNavigate();
  const [config, setConfig] = useDraftState(`template:${templateId || 'new'}`, 'config', () => ({ ...emptyConfig, ...location.state?.config, sections: { ...DEFAULT_SECTIONS, ...location.state?.config?.sections } }));
  const [fieldErrors, setFieldErrors] = useState({});
  const [logoError, setLogoError] = useState('');
  const [apiError, setApiError] = useState('');
  const [saving, setSaving] = useState(false);
  const [logoBusy, setLogoBusy] = useState(false);
  const [initialLoading, setInitialLoading] = useState(!location.state?.config);
  const [notice, setNotice] = useState('');
  const creationFlow = location.state?.creationFlow === true;
  const [previewOpen, setPreviewOpen] = useState(false);
  useEffect(() => {
    if (location.state?.config) {
      setConfig((current) => ({
        ...current,
        ...location.state.config,
        sections: { ...DEFAULT_SECTIONS, ...(location.state.config.sections || current.sections || {}) }
      }));
    } else {
      setInitialLoading(true);
      templateApi.getCompanyBranding()
        .then((brandingData) => {
          if (brandingData) {
            const tId = brandingData.templateId || brandingData.TemplateId;
            if (tId) setActiveTemplateId(tId);
            if (tId) {
              templateApi.get(tId).then((fullTmpl) => {
                setConfig(configFromTemplate(fullTmpl));
              }).catch(() => {
                setConfig((current) => ({
                  ...current,
                  name: brandingData.templateName || 'Default Company Template',
                  style: brandingData.style || 'Standard',
                  company: brandingData.companyDetails?.companyName || '',
                  address: brandingData.companyDetails?.addressLine1 || '',
                  email: brandingData.companyDetails?.email || '',
                  phone: brandingData.companyDetails?.phone || '',
                  website: brandingData.companyDetails?.website || '',
                  primary: brandingData.branding?.primaryColor || current.primary,
                  secondary: brandingData.branding?.secondaryColor || current.secondary,
                  logoUrl: brandingData.branding?.logoUrl || '',
                  logoName: brandingData.branding?.logoName || '',
                  logoPosition: brandingData.branding?.logoPosition || 'left',
                  logoWidth: brandingData.branding?.logoWidth || 96
                }));
              });
            }
          }
        })
        .catch((err) => {
          setApiError(asError(err));
        })
        .finally(() => {
          setInitialLoading(false);
        });
    }
  }, [location.state?.config]);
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
    if (paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes(key) || ['ifscCode', 'branch'].includes(key)) setFieldErrors((current) => ({ ...current, [key]: validateConfiguredPaymentField(key, value, config.paymentMethod, config.paymentProvider) }));
  };
  const validateField = (key, value) => {
    if (['email', 'phone', 'website'].includes(key)) setFieldErrors((current) => ({ ...current, [key]: validateContactField(key, value) }));
    if (key === 'header') setFieldErrors((current) => ({ ...current, header: validateInvoiceHeader(value) }));
    if (key === 'netBankingBanks') setFieldErrors((current) => ({ ...current, netBankingBanks: validateNetBankingBanks(value) }));
    if (paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).includes(key) || ['ifscCode', 'branch'].includes(key)) setFieldErrors((current) => ({ ...current, [key]: validateConfiguredPaymentField(key, value, config.paymentMethod, config.paymentProvider) }));
  };
  const validateContactDetails = () => {
    const next = ['email', 'phone', 'website'].reduce((errors, key) => {
      const error = validateContactField(key, config[key] || '');
      if (error) errors[key] = error;
      return errors;
    }, {});
    setFieldErrors(next);
    return Object.keys(next).length === 0;
  };
  const validatePaymentDetails = () => {
    const next = paymentFieldsForMethod(config.paymentMethod, config.paymentProvider).reduce((errors, key) => {
      const error = validatePaymentField(key, config[key] || '');
      if (error) errors[key] = error;
      return errors;
    }, {});
    setFieldErrors((current) => ({ ...current, ...next }));
    return Object.keys(next).length === 0;
  };
  const onLogoChange = async (event) => {
    const file = event.target.files?.[0];
    // Clear the input so choosing the same file again still fires a change event.
    event.target.value = '';
    setLogoError('');
    if (file && !['image/png', 'image/jpeg', 'image/webp'].includes(file.type) && !/\.(png|jpe?g|webp)$/i.test(file.name)) setLogoError('Choose a PNG, JPG, or WebP image.');
    else if (file && file.size > 2 * 1024 * 1024) setLogoError('The logo must be no larger than 2 MB.');
    else if (file) {
      setLogoBusy(true);
      try {
        // Keep a local data URL for the sample preview immediately; the preview
        // route receives config through router state and must not depend on an upload URL.
        const localUrl = await new Promise((resolve, reject) => {
          const reader = new FileReader();
          reader.onload = () => resolve(reader.result);
          reader.onerror = () => reject(new Error('The selected image could not be read.'));
          reader.readAsDataURL(file);
        });
        setConfig((current) => ({ ...current, logoName: file.name, logoUrl: localUrl, showLogo: true }));
        try {
          const result = await templateApi.uploadLogo(file);
          const uploadedUrl = result?.logoUrl || result?.LogoUrl;
          if (uploadedUrl) setConfig((current) => ({ ...current, logoUrl: uploadedUrl, showLogo: true }));
        } catch (error) {
          // Local preview remains usable even if the optional server upload fails.
          setLogoError(asError(error));
        }
      } catch (error) { setLogoError(asError(error)); }
      finally { setLogoBusy(false); }
    }
  };
  const onRemoveLogo = () => {
    setConfig((current) => ({ ...current, logoName: '', logoUrl: '' }));
    setLogoError('');
  };
  const onLogoError = () => {
    setLogoError('This image could not be rendered in the preview. Other form values were kept.');
    setConfig((current) => ({ ...current, logoName: '', logoUrl: '' }));
  };
  const backToDetails = () => navigate(creationFlow ? (templateId ? `/templates-branding/${templateId}/edit` : '/templates-branding/new') : templateId ? `/templates-branding/${templateId}/edit` : '/templates-branding', { state: { config, creationFlow } });
  const save = async ({ saveAsDraft = false, activate = false } = {}) => {
    if (!config.name.trim() || config.name.trim().length < 2) { setApiError('Template name must contain at least 2 characters.'); return; }
    if (!saveAsDraft) {
      const validationErrors = validateTemplateSubmission(config);
      if (Object.keys(validationErrors).length) {
        setFieldErrors(validationErrors);
        setApiError('Complete all required template details and branding settings before activating this template.');
        return;
      }
    }
    setSaving(true); setApiError('');
    try {
      const request = requestFromConfig(config);
      const targetId = templateId || activeTemplateId;
      const result = targetId
        ? await templateApi.update(targetId, { ...request, changeDescription: saveAsDraft ? 'Saved draft template changes' : 'Completed template branding settings' })
        : await templateApi.create(request);
      const savedTemplateId = targetId || result?.id || result?.Id;
      if (activate && savedTemplateId) {
        const newestVersion = result?.versions?.[0]?.versionNumber ?? result?.Versions?.[0]?.VersionNumber ?? null;
        await templateApi.activate(savedTemplateId, newestVersion);
      }
      const successMessage = activate ? 'Template saved and activated successfully.' : saveAsDraft ? 'Template saved as draft.' : 'Template branding saved.';
      draft.clear();
      setNotice(successMessage);
      navigate('/templates-branding', { state: { notice: successMessage } });
    } catch (error) { setApiError(asError(error)); }
    finally { setSaving(false); }
  };
  return <TemplatePage title="Branding settings" description={creationFlow ? 'Complete the branding details for this template.' : 'Configure company identity and brand defaults for the sample preview.'} hideNavigation={creationFlow}>
    <div className="template-form-card">{creationFlow && <TemplateCreationSteps step={2} />}<div className="template-section-title"><div><h2>{creationFlow ? 'Step 2 – Branding Settings' : 'Organization branding'}</h2></div><Chip label="Unsaved sample" size="small" /></div>
      {initialLoading ? (
        <div className="template-empty" style={{ padding: '32px 0' }}><CircularProgress size={24} /> Loading company branding and logo…</div>
      ) : (
        <BrandingFields value={config} onChange={update} onBlur={validateField} errors={fieldErrors} onLogoChange={onLogoChange} onLogoError={onLogoError} onRemoveLogo={onRemoveLogo} />
      )}
      {logoBusy && <Alert severity="info">Uploading logo…</Alert>}{apiError && <Alert severity="error" onClose={() => setApiError('')}>{apiError}</Alert>}<TemplateSuccessNotice message={notice} onClose={() => setNotice('')} />
      {logoError && <Alert severity="error" role="alert">{logoError}</Alert>}
      <div className="template-actions">{creationFlow && <Button variant="outlined" onClick={backToDetails} disabled={saving || logoBusy}>Back</Button>}{creationFlow && <Button variant="outlined" disabled={saving || logoBusy} onClick={() => save({ saveAsDraft: true })}>{saving ? 'Saving…' : 'Save as Draft'}</Button>}<Button variant="outlined" startIcon={<VisibilityOutlined />} onClick={() => setPreviewOpen(true)} disabled={logoBusy || initialLoading}>Preview</Button><Button variant="contained" disabled={saving || logoBusy || initialLoading} onClick={() => save({ activate: true })}>{saving ? 'Saving…' : creationFlow ? 'Save & Activate' : 'Save branding'}</Button></div>
    </div>
    <Dialog open={previewOpen} onClose={() => setPreviewOpen(false)} maxWidth="lg" fullWidth>
      <DialogTitle>{config.name || 'Template'} preview</DialogTitle>
      <DialogContent dividers>
        <SampleInvoicePreview style={config.style} config={config} />
      </DialogContent>
      <DialogActions>
        <Button onClick={() => setPreviewOpen(false)}>Back to Branding Settings</Button>
        <Button
          variant="outlined"
          startIcon={<EditOutlined />}
          onClick={() => {
            setPreviewOpen(false);
            backToDetails();
          }}
        >
          Edit Template Details
        </Button>
      </DialogActions>
    </Dialog>
  </TemplatePage>;
}

function SampleInvoicePreview({ style, config = {}, invoice = null, long = false }) {
  config = { ...config, contact: [config.email, config.phone, config.website].filter(Boolean).join(' · ') || config.contact, bankDetails: paymentDetailsText(config) || config.bankDetails };
  const tName = config.name || '';
  const isCorner = config.templateDesign === 'Corner' || tName.includes('Template 4') || /corner/i.test(tName);
  const isPirnavStandardLayout = Boolean(config.usePirnavStandardLayout) || /pirnav/i.test(config.name || '') || isCorner;
  const primary = isPirnavStandardLayout ? '#6B2D0C' : config.primary || '#70472f';
  const secondary = isPirnavStandardLayout ? '#F6EBE3' : config.secondary || '#e9dfd5';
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
      <strong>{config.company || 'Sample Company Ltd.'}</strong>
      {config.header && <span>{config.header}</span>}
      <span className="sample-company-address">{previewCompanyAddress}</span>
      <span>{previewContact || 'billing@example.test · +00 000 000 0000'}</span>
      {isPirnavStandardLayout && config.website && <span>{config.website}</span>}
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
            {hasLogo && <img onError={() => {}} src={config.logoUrl} alt="Selected company logo" />}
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
  const [style, setStyle] = useState(STYLES.includes(searchParams.get('style')) ? searchParams.get('style') : 'Standard');
  const [pdf, setPdf] = useState(null);
  const [previewBusy, setPreviewBusy] = useState(false);
  const [previewError, setPreviewError] = useState('');
  const [submitBusy, setSubmitBusy] = useState(false);
  const [submitError, setSubmitError] = useState('');
  const [invoices, setInvoices] = useState([]);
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
    invoiceApi.getInvoices({ page: 1, pageSize: 100, sortBy: 'InvoiceDate', sortOrder: 'desc' }).then((result) => {
      if (active) setInvoices(rowsFrom(result));
    }).catch((error) => {
      if (active) setInvoicesError(asError(error));
    }).finally(() => {
      if (active) setInvoicesLoading(false);
    });
    return () => { active = false; };
  }, []);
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
    invoiceApi.getInvoiceById(selectedInvoiceId).then((invoice) => {
      if (active) setSelectedInvoice(invoice);
    }).catch((error) => {
      if (active) setInvoiceError(asError(error));
    }).finally(() => {
      if (active) setInvoiceLoading(false);
    });
    return () => { active = false; };
  }, [selectedInvoiceId]);
  const previewConfig = selectedTemplate ? configFromTemplate(selectedTemplate, true) : emptyConfig;
  const renderPdf = async () => {
    if (!selectedInvoice || !selectedTemplate) {
      setPreviewError('Select an invoice and a saved template before generating the PDF preview.');
      return;
    }
    setPreviewBusy(true);
    setPreviewError('');
    setPdf(null);
    try {
      const requestConfig = { ...emptyConfig, ...previewConfig, style };
      const blob = await templateApi.preview({ ...requestFromConfig(requestConfig), customSampleData: invoiceSnapshotFromInvoice(selectedInvoice) });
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
  return <TemplatePage title="Template preview" description="Select an invoice and saved template to generate the server PDF preview.">
    <section className="template-preview-card"><div className="template-section-title"><div><h2>Invoice PDF preview</h2></div></div>
      <div className="template-preview-controls">
        <TextField label="Select Invoice" select value={selectedInvoiceId} onChange={(event) => setSelectedInvoiceId(event.target.value)} size="small" disabled={invoicesLoading} InputLabelProps={{ shrink: true }} SelectProps={{ displayEmpty: true }}>
          <MenuItem value="">{invoicesLoading ? 'Loading invoices…' : 'Select an invoice'}</MenuItem>
          {invoices.map((invoice) => <MenuItem key={invoice.id} value={String(invoice.id)}>{(invoice.invoiceNumber || 'Draft #' + invoice.id) + ' - ' + (invoice.customer?.name || 'Customer')}</MenuItem>)}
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
            onClick={() => navigate(`/templates-branding/${selectedTemplateId || brandingTemplateId}/edit`)}
          >
            Edit Template
          </Button>
        )}
      </div>
      {invoicesError && <Alert severity="error">Unable to load invoices: {invoicesError}</Alert>}{templatesError && <Alert severity="error">Unable to load templates: {templatesError}</Alert>}{selectedTemplateError && <Alert severity="error">Unable to load the selected template: {selectedTemplateError}</Alert>}{!invoicesLoading && !invoicesError && !invoices.length && <div className="template-empty"><strong>No invoices available.</strong><span>Create an invoice to preview it with this template.</span></div>}{!templatesLoading && !templatesError && !templateOptions.length && <div className="template-empty"><strong>No templates available.</strong><span>Create a template before generating a PDF preview.</span></div>}{invoiceError && <Alert severity="error">Unable to load the selected invoice: {invoiceError}</Alert>}{invoiceLoading && <div className="template-inline-loading"><CircularProgress size={20} /><span>Loading selected invoice…</span></div>}{selectedTemplateLoading && <div className="template-inline-loading"><CircularProgress size={20} /><span>Loading selected template…</span></div>}{previewError && <Alert severity="error">{previewError}</Alert>}{submitError && <Alert severity="error" role="alert">{submitError}</Alert>}{pdf && <div className="template-live-preview"><PdfPreview blob={pdf} /></div>}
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
