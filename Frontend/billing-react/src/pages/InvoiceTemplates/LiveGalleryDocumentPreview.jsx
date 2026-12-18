import './invoice-templates.css';
import { fontCssFor, resolveGalleryDesignKey } from './templateCustomizationHelpers';

const money = (amount, currency = 'INR') => {
  const num = Number(amount);
  if (!Number.isFinite(num)) return '—';
  const code = String(currency || 'INR').trim().toUpperCase() || 'INR';
  try {
    return new Intl.NumberFormat('en-IN', { style: 'currency', currency: code, minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(num);
  } catch {
    return `${code} ${num.toFixed(2)}`;
  }
};

const formatDateShort = (val, fallback) => {
  if (!val) return fallback;
  const d = new Date(val);
  if (Number.isNaN(d.getTime())) return String(val);
  return d.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
};

/**
 * Branded Live Preview component for customizable gallery templates (Invoices and Quotations).
 * Intentionally separate from the protected default invoice template preview so original defaults remain untouched.
 */
export function LiveGalleryDocumentPreview({
  config = {},
  documentType = 'Invoice',
  actualDocument = null,
  selectedEditKey = null,
  onSelectEditKey = null,
  onLogoPointerDown = null,
}) {
  const isQuotation = String(documentType || '').toLowerCase() === 'quotation';
  const docTitle = isQuotation ? 'QUOTATION' : 'INVOICE';
  const numberLabel = isQuotation ? 'Quotation #' : 'Invoice #';
  const dateLabel = isQuotation ? 'Quotation Date' : 'Invoice Date';
  const dueLabel = isQuotation ? 'Valid Until' : 'Due Date';

  const primary = config.primary || '#24476B';
  const secondary = config.secondary || '#E8EFF6';
  const accent = config.accent || '#D97706';
  const fontCss = fontCssFor(config.fontFamily);
  const design = resolveGalleryDesignKey(config);
  const headerLayout = (config.headerLayout || 'split').toLowerCase();

  const isWave = design === 'WaveClean' || design === 'GalleryWave';
  const isCompact = design === 'GalleryCompact';
  const isProfessional = design === 'GalleryProfessional';
  const isSidebar = design === 'GallerySidebar';
  const isCorner = design === 'GalleryCorner';

  const hasDoc = Boolean(actualDocument);
  const currency = actualDocument?.currency || 'INR';
  const docNumber = actualDocument?.invoiceNumber || actualDocument?.quoteNumber || (isQuotation ? 'QT-SAMPLE-001' : 'INV-SAMPLE-001');
  const issueDate = formatDateShort(actualDocument?.invoiceDate || actualDocument?.quotationDate || actualDocument?.issueDate, '04 Dec 2026');
  const dueDate = formatDateShort(actualDocument?.dueDate || actualDocument?.validUntil, '19 Dec 2026');
  const docStatus = actualDocument?.status || (isQuotation ? 'Sent' : 'Issued');

  const customer = actualDocument?.customer || {};
  const customerName = customer.customerName || customer.name || 'Enterprise Global Corp';
  const customerAddress = customer.billingAddress || [customer.address, customer.city, customer.state, customer.postalCode, customer.country].filter(Boolean).join(', ') || 'Plot 42, Hitech City, Hyderabad, Telangana 500081';
  const customerEmail = customer.email || 'billing@enterpriseglobal.com';
  const customerTaxId = customer.taxId || '36AAACH7409R1ZZ';

  const items = hasDoc && Array.isArray(actualDocument.items) && actualDocument.items.length
    ? actualDocument.items
    : [
        { itemName: 'Enterprise Platform Subscription', description: 'Annual cloud license', quantity: 1, unitPrice: 12000, discountAmount: 1000, taxRate: 18, totalAmount: 12980 },
        { itemName: 'Onboarding & Consulting', description: 'Dedicated setup assistance', quantity: 5, unitPrice: 1200, discountAmount: 0, taxRate: 18, totalAmount: 7080 },
      ];

  const subtotal = hasDoc ? Number(actualDocument.subtotal ?? 0) : 18000;
  const discount = hasDoc ? Number(actualDocument.discountAmount ?? actualDocument.totalDiscount ?? 0) : 1000;
  const tax = hasDoc ? Number(actualDocument.taxAmount ?? actualDocument.totalTax ?? 0) : 3060;
  const grandTotal = hasDoc ? Number(actualDocument.totalAmount ?? actualDocument.grandTotal ?? 0) : 20060;
  const amountPaid = !isQuotation && hasDoc ? Number(actualDocument.paidAmount ?? actualDocument.amountPaid ?? 0) : 0;
  const balanceDue = !isQuotation && hasDoc ? Number(actualDocument.balanceAmount ?? actualDocument.balanceDue ?? grandTotal) : grandTotal;

  const taxBreakdowns = (() => {
    if (hasDoc && Array.isArray(actualDocument.taxBreakdowns) && actualDocument.taxBreakdowns.length > 0) {
      return actualDocument.taxBreakdowns.map((b) => ({
        label: `${b.taxName || b.TaxName || 'Tax'} (${Number(b.ratePercent ?? b.RatePercent ?? 0)}%)`,
        amount: Number(b.taxAmount ?? b.TaxAmount ?? 0),
      }));
    }
    if (hasDoc && Array.isArray(items) && items.length > 0) {
      const grouped = new Map();
      for (const item of items) {
        const taxAmt = Number(item.taxAmount || 0);
        if (taxAmt <= 0) continue;
        const rawType = String(item.taxType || 'GST').trim();
        const rateNum = Number(item.taxRate ?? item.taxRatePercent ?? 0);
        if (rawType.includes('+')) {
          const parts = rawType.split('+').map((p) => p.trim()).filter(Boolean);
          const parsed = parts.map((part) => {
            const m = part.match(/^([A-Za-z0-9 ]+?)\s+(\d+(?:\.\d+)?)\s*%?$/);
            return m ? { taxType: m[1].trim(), rate: Number(m[2]) } : { taxType: part, rate: null };
          });
          const ratedSum = parsed.reduce((s, p) => s + (p.rate != null ? p.rate : 0), 0);
          if (ratedSum > 0 && parsed.every((p) => p.rate != null)) {
            let remaining = taxAmt;
            parsed.forEach((p, idx) => {
              const share = idx === parsed.length - 1
                ? remaining
                : Math.round(((taxAmt * p.rate) / ratedSum) * 100) / 100;
              remaining = Math.round((remaining - share) * 100) / 100;
              const label = `${p.taxType} (${p.rate}%)`;
              grouped.set(label, (grouped.get(label) || 0) + share);
            });
          } else {
            const perPart = taxAmt / parts.length;
            for (const part of parts) grouped.set(part, (grouped.get(part) || 0) + perPart);
          }
        } else {
          const label = rateNum > 0 ? `${rawType} (${rateNum}%)` : rawType;
          grouped.set(label, (grouped.get(label) || 0) + taxAmt);
        }
      }
      if (grouped.size > 0) return [...grouped.entries()].map(([label, amount]) => ({ label, amount }));
    }
    return [];
  })();

  const companyName = config.company || 'Your Company Name';
  const companyAddress = [config.address, config.city, config.state, config.postalCode, config.country].filter(Boolean).join(', ') || '123 Business Park, Hyderabad, India';
  const companyContact = [config.email && `Email: ${config.email}`, config.phone && `Phone: ${config.phone}`].filter(Boolean).join(' | ') || 'billing@company.com | +91 98765 43210';
  const companyTax = config.registration || config.taxId;
  const showLogo = config.showLogo !== false && Boolean(config.logoUrl);
  const logoPos = (config.logoPosition || 'left').toLowerCase();
  const logoWidth = Math.min(220, Math.max(48, Number(config.logoWidth) || 96));
  const logoOffsetX = Number(config.logoOffsetX) || 0;
  const logoOffsetY = Number(config.logoOffsetY) || 0;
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
  const logoNode = (extraStyle = {}) => (
    <span
      data-edit-key="logo"
      className={`template-draggable-logo${selectedEditKey === 'logo' ? ' is-selected' : ''}`}
      onPointerDown={onLogoPointerDown || undefined}
      onClick={onSelectEditKey ? (e) => { e.stopPropagation(); onSelectEditKey('logo'); } : undefined}
      title={onLogoPointerDown ? 'Drag to reposition logo or click to resize' : undefined}
      style={{ transform: `translate(${logoOffsetX}px, ${logoOffsetY}px)` }}
    >
      <img src={config.logoUrl} alt="Company logo" draggable={false} style={{ width: logoWidth, maxHeight: 64, objectFit: 'contain', ...extraStyle }} />
    </span>
  );

  const bankLines = [
    config.bankName && `Bank: ${config.bankName}`,
    config.accountHolderName && `Account: ${config.accountHolderName}`,
    config.accountNumber && `A/C #: ${config.accountNumber}`,
    config.ifscCode && `IFSC: ${config.ifscCode}`,
    config.upiId && `UPI ID: ${config.upiId}`,
  ].filter(Boolean);

  const termsText = actualDocument?.termsAndConditions || config.terms || '1. Payment is due within 15 days of issue.\n2. Please reference the document number on transfers.';
  const footerText = config.footer || `Thank you for choosing ${companyName}!`;
  const signatureName = config.authorizedSignatureName || 'Authorized Signatory';

  const cssVars = {
    '--template-primary': primary,
    '--template-secondary': secondary,
    '--template-accent': accent,
    '--template-font': fontCss,
  };

  if (isSidebar) {
    return (
      <article className="gallery-doc-sample gallery-sidebar-sample" style={cssVars} aria-label={`${docTitle} sidebar live preview`}>
        <aside className="gallery-sidebar-rail">
          {showLogo && (
            <div style={{ background: '#fff', borderRadius: 6, padding: 8, textAlign: 'center' }}>
              {logoNode({ maxWidth: Math.min(logoWidth, 140), maxHeight: 44 })}
            </div>
          )}
          <div>
            <div style={{ fontSize: 9, fontWeight: 700, color: secondary, letterSpacing: '0.06em' }}>FROM</div>
            <strong {...editProps('company')} style={styleFor('company', { display: 'block', fontSize: 12, marginTop: 2 })}>{companyName}</strong>
            {config.showCompanyTaxId !== false && companyTax && <div {...editProps('registration')} style={styleFor('registration', { color: secondary, marginTop: 2 })}>GSTIN: {companyTax}</div>}
            <div {...editProps('address')} style={styleFor('address', { opacity: 0.9, marginTop: 2 })}>{companyAddress}</div>
            <div {...editProps('contact')} style={styleFor('contact', { opacity: 0.9, marginTop: 2 })}>{companyContact}</div>
          </div>
          <div>
            <div style={{ fontSize: 9, fontWeight: 700, color: secondary, letterSpacing: '0.06em' }}>BILLED TO</div>
            <strong style={{ display: 'block', fontSize: 12, marginTop: 2 }}>{customerName}</strong>
            <div style={{ opacity: 0.9, marginTop: 2 }}>{customerAddress}</div>
            <div style={{ opacity: 0.9, marginTop: 2 }}>{customerEmail}</div>
          </div>
          <div>
            <div style={{ fontSize: 9, fontWeight: 700, color: secondary, letterSpacing: '0.06em' }}>DETAILS</div>
            <div style={{ marginTop: 3 }}>{dateLabel}: <b>{issueDate}</b></div>
            <div>{dueLabel}: <b>{dueDate}</b></div>
            <div>Currency: <b>{currency}</b></div>
            <div style={{ color: accent, fontWeight: 700 }}>Status: {docStatus}</div>
          </div>
        </aside>
        <div className="gallery-sidebar-main">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', marginBottom: 12 }}>
            <div>
              <h2 style={{ margin: 0, fontSize: 22, color: primary }}>{docTitle}</h2>
              <div style={{ fontSize: 12, fontWeight: 600, color: '#4b5563' }}># {docNumber}</div>
              {config.header && <div style={{ fontSize: 11, color: accent, marginTop: 2 }}>{config.header}</div>}
              <div style={{ width: 56, height: 3, background: accent, marginTop: 5, borderRadius: 2 }} />
            </div>
          </div>
          {renderItemsTable(items, currency, isWave)}
          {renderBottomSummary({
            isQuotation, subtotal, discount, tax, taxBreakdowns, grandTotal, amountPaid, balanceDue, currency,
            showBank: !isQuotation && config.showBankDetails !== false && bankLines.length > 0, bankLines,
            termsText, showTerms: config.showTermsAndConditions !== false,
            signatureName, signatureUrl: config.authorizedSignatureUrl, showSignature: config.showAuthorizedSignature !== false, companyName,
          })}
          <div className="gallery-footer-line"><span>{footerText}</span><span>Page 1 of 1</span></div>
        </div>
      </article>
    );
  }

  return (
    <article
      className={`gallery-doc-sample${isCompact ? ' is-compact' : ''}${isWave ? ' is-wave' : ''}`}
      style={cssVars}
      aria-label={`${docTitle} live preview`}
    >
      {isWave && <div className="gallery-wave-bar" />}
      {isProfessional && !isWave && <div className="gallery-pro-bar" />}

      {isCorner ? (
        <header className="gallery-header-split" style={{ borderBottomColor: primary }}>
          <div style={{ background: primary, color: '#fff', borderRadius: 6, padding: '10px 14px', borderRight: `3px solid ${accent}`, borderBottom: `3px solid ${accent}` }}>
            <strong style={{ display: 'block', fontSize: 18 }}>{docTitle}</strong>
            <div style={{ fontSize: 11, color: secondary }}>{numberLabel}: {docNumber}</div>
            <div style={{ fontSize: 11, color: secondary }}>{dateLabel}: {issueDate}</div>
          </div>
          <div style={{ textAlign: 'right', display: 'flex', flexDirection: 'column', alignItems: 'flex-end', gap: 2 }}>
            {showLogo && logoNode({ maxHeight: 54, marginBottom: 4 })}
            <span {...editProps('company')} className={`gallery-company-name${selectedEditKey === 'company' ? ' is-selected' : ''}`} style={styleFor('company')}>{companyName}</span>
            {config.header && <span {...editProps('header')} className={`gallery-header-tagline${selectedEditKey === 'header' ? ' is-selected' : ''}`} style={styleFor('header')}>{config.header}</span>}
            {config.showCompanyTaxId !== false && companyTax && <span {...editProps('registration')} className={`gallery-company-line${selectedEditKey === 'registration' ? ' is-selected' : ''}`} style={styleFor('registration')}>GSTIN: {companyTax}</span>}
            <span {...editProps('address')} className={`gallery-company-line${selectedEditKey === 'address' ? ' is-selected' : ''}`} style={styleFor('address')}>{companyAddress}</span>
            <span {...editProps('contact')} className={`gallery-company-line${selectedEditKey === 'contact' ? ' is-selected' : ''}`} style={styleFor('contact')}>{companyContact}</span>
          </div>
        </header>
      ) : headerLayout === 'centered' ? (
        <header className="gallery-header-centered">
          {showLogo && logoNode({ maxHeight: 60, marginBottom: 4 })}
          <span {...editProps('company')} className={`gallery-company-name${selectedEditKey === 'company' ? ' is-selected' : ''}`} style={styleFor('company')}>{companyName}</span>
          {config.header && <span {...editProps('header')} className={`gallery-header-tagline${selectedEditKey === 'header' ? ' is-selected' : ''}`} style={styleFor('header')}>{config.header}</span>}
          {config.showCompanyTaxId !== false && companyTax && <span {...editProps('registration')} className={`gallery-company-line${selectedEditKey === 'registration' ? ' is-selected' : ''}`} style={styleFor('registration')}>GSTIN: {companyTax}</span>}
          <span {...editProps('address')} className={`gallery-company-line${selectedEditKey === 'address' ? ' is-selected' : ''}`} style={styleFor('address')}>{companyAddress}</span>
          <span {...editProps('contact')} className={`gallery-company-line${selectedEditKey === 'contact' ? ' is-selected' : ''}`} style={styleFor('contact')}>
            {companyContact}
          </span>
          <div style={{ marginTop: 6, background: primary, color: '#fff', padding: '4px 14px', borderRadius: 4, fontWeight: 700, fontSize: 12 }}>
            {docTitle} # {docNumber}
          </div>
        </header>
      ) : (
        <header className={`gallery-header-split${headerLayout === 'banner' ? ' gallery-header-banner' : ''}`}>
          <div className="gallery-company-cluster">
            {showLogo && logoPos === 'left' && logoNode({ maxWidth: Math.min(logoWidth, 150), maxHeight: 62, flexShrink: 0 })}
            <div className="gallery-company-info">
              {showLogo && logoPos === 'center' && logoNode({ maxWidth: Math.min(logoWidth, 160), maxHeight: 56, alignSelf: 'center', marginBottom: 4 })}
              <span {...editProps('company')} className={`gallery-company-name${selectedEditKey === 'company' ? ' is-selected' : ''}`} style={styleFor('company')}>{companyName}</span>
              {config.header && <span {...editProps('header')} className={`gallery-header-tagline${selectedEditKey === 'header' ? ' is-selected' : ''}`} style={styleFor('header')}>{config.header}</span>}
              {config.showCompanyTaxId !== false && companyTax && (
                <span {...editProps('registration')} className={`gallery-company-line${selectedEditKey === 'registration' ? ' is-selected' : ''}`} style={styleFor('registration')}><strong>GSTIN:</strong> {companyTax}</span>
              )}
              <span {...editProps('address')} className={`gallery-company-line${selectedEditKey === 'address' ? ' is-selected' : ''}`} style={styleFor('address')}>{companyAddress}</span>
              <span {...editProps('contact')} className={`gallery-company-line${selectedEditKey === 'contact' ? ' is-selected' : ''}`} style={styleFor('contact')}>{companyContact}</span>
              {config.website && <span {...editProps('website')} className={`gallery-company-line${selectedEditKey === 'website' ? ' is-selected' : ''}`} style={styleFor('website')}>{config.website}</span>}
            </div>
          </div>
          <div className="gallery-title-cluster">
            {showLogo && logoPos === 'right' && logoNode({ maxWidth: Math.min(logoWidth, 160), maxHeight: 58 })}
            <div className="gallery-title-card">
              <strong>{docTitle}</strong>
              <span># {docNumber}</span>
              <small>Status: {docStatus}</small>
            </div>
          </div>
        </header>
      )}

      <div className="gallery-meta-row">
        <div className="gallery-bill-to">
          <small>BILLED TO</small>
          <strong style={{ display: 'block', fontSize: 13, marginTop: 2 }}>{customerName}</strong>
          <div style={{ fontSize: 11, color: '#4b5563' }}>{customerAddress}</div>
          {customerTaxId && <div style={{ fontSize: 11, color: '#374151' }}>GSTIN: {customerTaxId}</div>}
          <div style={{ fontSize: 11, color: '#4b5563' }}>{customerEmail}</div>
        </div>
        {isCorner ? (
          <div style={{ background: primary, color: '#fff', borderRadius: 6, padding: 12, display: 'flex', flexDirection: 'column', justifyContent: 'center', textAlign: 'center' }}>
            <span style={{ fontSize: 10, fontWeight: 700, color: secondary }}>{isQuotation ? 'QUOTATION TOTAL' : 'BALANCE DUE'}</span>
            <b style={{ fontSize: 18, marginTop: 2 }}>{money(isQuotation ? grandTotal : balanceDue, currency)}</b>
            <small style={{ color: secondary, marginTop: 2 }}>{dueLabel}: {dueDate}</small>
          </div>
        ) : (
          <div className="gallery-meta-box">
            <div><span>{numberLabel}:</span><b>{docNumber}</b></div>
            <div><span>{dateLabel}:</span><b>{issueDate}</b></div>
            <div><span>{dueLabel}:</span><b>{dueDate}</b></div>
            <div><span>Currency:</span><b>{currency}</b></div>
            <div><span>Status:</span><b style={{ color: accent }}>{docStatus}</b></div>
          </div>
        )}
      </div>

      {renderItemsTable(items, currency, isWave)}

      {renderBottomSummary({
        isQuotation, subtotal, discount, tax, taxBreakdowns, grandTotal, amountPaid, balanceDue, currency,
        showBank: !isQuotation && config.showBankDetails !== false && bankLines.length > 0, bankLines,
        termsText, showTerms: config.showTermsAndConditions !== false,
        signatureName, signatureUrl: config.authorizedSignatureUrl, showSignature: config.showAuthorizedSignature !== false, companyName,
      })}

      <footer className="gallery-footer-line">
        <span>{footerText}</span>
        <span>Page 1 of 1</span>
      </footer>
    </article>
  );
}

function renderItemsTable(items, currency, isWave) {
  return (
    <table className={`gallery-table${isWave ? ' is-wave-table' : ''}`}>
      <thead>
        <tr>
          <th style={{ width: 28 }}>#</th>
          <th>Item &amp; Description</th>
          <th>Qty</th>
          <th>Rate</th>
          <th>Disc</th>
          <th>Tax %</th>
          <th>Amount</th>
        </tr>
      </thead>
      <tbody>
        {items.map((item, idx) => (
          <tr key={item.itemId || item.id || idx}>
            <td>{idx + 1}</td>
            <td>
              <strong>{item.itemName || item.description || `Item ${idx + 1}`}</strong>
              {item.description && item.description !== item.itemName && (
                <div style={{ fontSize: 10, color: '#6b7280' }}>{item.description}</div>
              )}
            </td>
            <td>{item.quantity}</td>
            <td>{money(item.unitPrice, currency)}</td>
            <td>{Number(item.discountAmount) > 0 ? money(item.discountAmount, currency) : '-'}</td>
            <td>{Number(item.taxRate ?? item.taxRatePercent) || 0}%</td>
            <td><strong>{money(item.lineTotal ?? item.totalAmount, currency)}</strong></td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function renderBottomSummary({
  isQuotation, subtotal, discount, tax, taxBreakdowns = [], grandTotal, amountPaid, balanceDue, currency,
  showBank, bankLines, termsText, showTerms, signatureName, signatureUrl, showSignature, companyName,
}) {
  return (
    <div className="gallery-bottom-grid">
      <div>
        {showBank && (
          <div style={{ background: 'var(--template-secondary)', border: '1px solid #e5e7eb', borderRadius: 4, padding: 8, marginBottom: 10 }}>
            <strong style={{ display: 'block', fontSize: 10, color: 'var(--template-primary)', marginBottom: 4 }}>PAYMENT &amp; BANK DETAILS</strong>
            {bankLines.map((line) => (
              <div key={line} style={{ fontSize: 10.5, color: '#374151' }}>{line}</div>
            ))}
          </div>
        )}
        {showTerms && termsText && (
          <div>
            <strong style={{ display: 'block', fontSize: 10, color: 'var(--template-primary)', marginBottom: 3 }}>TERMS &amp; CONDITIONS</strong>
            <div style={{ fontSize: 10.5, color: '#4b5563', whiteSpace: 'pre-wrap' }}>{termsText}</div>
          </div>
        )}
      </div>
      <div>
        <div className="gallery-totals-card">
          <div className="gallery-total-row"><span>Subtotal</span><b>{money(subtotal, currency)}</b></div>
          {discount > 0 && <div className="gallery-total-row" style={{ color: '#dc2626' }}><span>Discount</span><b>-{money(discount, currency)}</b></div>}
          {taxBreakdowns.length > 0
            ? taxBreakdowns.map((entry) => (
                <div className="gallery-total-row" key={entry.label}><span>{entry.label}</span><b>{money(entry.amount, currency)}</b></div>
              ))
            : <div className="gallery-total-row"><span>Tax</span><b>{money(tax, currency)}</b></div>}
          <div className="gallery-grand-row">
            <span>{isQuotation ? 'Total Payable' : 'Grand Total'}</span>
            <span>{money(grandTotal, currency)}</span>
          </div>
          {!isQuotation && (amountPaid > 0 || balanceDue !== grandTotal) && (
            <>
              <div className="gallery-total-row" style={{ color: '#166534' }}><span>Amount Paid</span><b>{money(amountPaid, currency)}</b></div>
              <div className="gallery-total-row" style={{ color: 'var(--template-accent)', fontWeight: 700 }}><span>Balance Due</span><b>{money(balanceDue, currency)}</b></div>
            </>
          )}
        </div>
        {showSignature && (
          <div className="gallery-signature-box">
            <div style={{ fontSize: 10.5, fontWeight: 700, color: 'var(--template-primary)' }}>For {companyName}</div>
            {signatureUrl ? (
              <img src={signatureUrl} alt="Authorized signature" />
            ) : (
              <div style={{ height: 22 }} />
            )}
            <div className="gallery-signature-line" />
            <div style={{ fontSize: 10.5, color: '#4b5563' }}>{signatureName}</div>
          </div>
        )}
      </div>
    </div>
  );
}
