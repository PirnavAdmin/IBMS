import React from 'react';
import Typography from '@mui/material/Typography';
import QrCode2 from '@mui/icons-material/QrCode2';
import Verified from '@mui/icons-material/Verified';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';

const getThemeVars = (inv) => ({
  '--inv-primary': inv.theme?.primary || '#9A4F2F',
  '--inv-secondary': inv.theme?.secondary || '#2D211C',
  '--inv-tint': inv.theme?.tint || '#F5ECE3',
  '--inv-border': inv.theme?.border || '#E7D8CB',
  '--inv-shade': inv.theme?.shade || 'rgba(45, 33, 28, 0.76)',
});

const AbstractTable = ({ headers, rowCount = 3, variant = 'default' }) => (
  <div className={`sheet-table-wrapper is-${variant}`}>
    <table className="sheet-table">
      <thead>
        <tr>
          <th>{headers[0]}</th>
          <th>{headers[1]}</th>
          <th>{headers[2]}</th>
          <th style={{ textAlign: 'right' }}>{headers[3]}</th>
        </tr>
      </thead>
      <tbody>
        {Array.from({ length: rowCount }).map((_, idx) => (
          <tr key={idx}>
            <td><div className={`abstract-table-bar ${idx === 0 ? 'w-80' : idx === 1 ? 'w-65' : 'w-75'}`} /></td>
            <td><div className="abstract-table-bar w-50" /></td>
            <td><div className="abstract-table-bar w-40" /></td>
            <td style={{ textAlign: 'right' }}>
              <div className={`abstract-table-bar ml-auto ${idx === 0 ? 'w-60' : idx === 1 ? 'w-55' : 'w-70'}`} />
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  </div>
);

const FeaturesRow = ({ features }) => (
  <div className="sheet-features-row">
    {features?.map((feat, idx) => (
      <span key={idx} className="sheet-feat-pill">
        <CheckCircleOutline className="sheet-feat-icon" sx={{ fontSize: 12 }} />
        <span>{feat}</span>
      </span>
    ))}
  </div>
);

const FooterBlock = ({ reverse = false, qrLabel = 'Instant UPI Ready', stampTitle = 'Digitally Signed', stampSub = 'GST Standard Verified' }) => {
  const qr = (
    <div className="upi-qr-block">
      <div className="qr-box">
        <QrCode2 className="sheet-qr-icon" sx={{ fontSize: 36 }} />
      </div>
      <span className="qr-sub">{qrLabel}</span>
    </div>
  );
  const stamp = (
    <div className="digital-stamp">
      <Verified className="sheet-verified-icon" sx={{ fontSize: 15 }} />
      <div className="stamp-text-group">
        <span className="stamp-main">{stampTitle}</span>
        <span className="stamp-sub">{stampSub}</span>
      </div>
    </div>
  );
  return <div className="sheet-footer-clean">{reverse ? <>{stamp}{qr}</> : <>{qr}{stamp}</>}</div>;
};

export const TaxInvoiceSheet = ({ inv, isSelected, onSelect }) => {
  const layout = inv.layout || 'classic-grid';
  const headers = inv.tableHeaders || ['Item Description', 'HSN / SAC', 'Tax Slab', 'Total'];
  const titleText = inv.docTitle || 'TAX INVOICE';

  return (
    <div
      style={getThemeVars(inv)}
      className={`tax-invoice-sheet sheet-layout-${layout} ${isSelected ? 'sheet-highlight' : ''}`}
      role={onSelect ? 'button' : undefined}
      tabIndex={onSelect ? 0 : undefined}
      aria-label={onSelect ? `Preview ${inv.company} invoice` : undefined}
      onClick={() => onSelect?.(inv.id)}
      onKeyDown={event => {
        if (onSelect && (event.key === 'Enter' || event.key === ' ')) {
          event.preventDefault();
          onSelect(inv.id);
        }
      }}
    >
      {/* LAYOUT 1: Tata — Classic Bordered Corporate Grid */}
      {layout === 'classic-grid' && (
        <>
          <div className="invoice-sheet-top">
            <div className="sheet-company-block">
              <div className={`company-logo-badge ${inv.logoType}`}>
                <span className="logo-text">{inv.logoText || inv.company}</span>
              </div>
              <Typography variant="subtitle2" className="sheet-company-name">{inv.company}</Typography>
              <Typography variant="caption" className="sheet-company-tagline">{inv.tagline}</Typography>
            </div>
            <div className="sheet-title-badge">
              <span className="tax-inv-label">{titleText}</span>
              <span className="template-format-chip">{inv.badge || 'GST Ready'}</span>
            </div>
          </div>
          <div className="sheet-abstract-meta">
            <div className="abstract-bar bar-long" />
            <div className="abstract-bar bar-medium" />
            <div className="abstract-bar bar-short" />
          </div>
          <AbstractTable headers={headers} rowCount={3} variant="grid" />
          <FeaturesRow features={inv.features} />
          <FooterBlock qrLabel="Instant UPI Ready" stampTitle="IRN Verified" stampSub="GST e-Invoice Sealed" />
        </>
      )}

      {/* LAYOUT 2: Amazon — Dark Order Strip + Dual Summary Boxes + Flipped Footer */}
      {layout === 'marketplace-slip' && (
        <>
          <div className="sheet-strip-bar">
            <span className={`company-logo-badge ${inv.logoType} is-inline`}>
              <span className="logo-text">{inv.logoText}</span>
            </span>
            <span className="sheet-strip-chip">{inv.badge}</span>
          </div>
          <div className="sheet-dual-meta">
            <div className="sheet-mini-box">
              <span className="sheet-mini-label">SELLER</span>
              <div className="abstract-bar w-80" />
              <div className="abstract-bar w-55" />
            </div>
            <div className="sheet-mini-box">
              <span className="sheet-mini-label">ORDER INFO</span>
              <div className="abstract-bar w-75" />
              <div className="abstract-bar w-50" />
            </div>
          </div>
          <Typography variant="caption" className="sheet-company-tagline is-compact">{inv.tagline}</Typography>
          <AbstractTable headers={headers} rowCount={3} variant="minimal" />
          <FeaturesRow features={inv.features} />
          <FooterBlock reverse qrLabel="Scan to Pay" stampTitle="Marketplace Seal" stampSub="Automated GST Trail" />
        </>
      )}

      {/* LAYOUT 3: LTIMindtree — Thick Left Accent Stripe + Executive Underline Table */}
      {layout === 'left-accent' && (
        <>
          <div className="invoice-sheet-top is-split">
            <div className="sheet-company-block">
              <div className={`company-logo-badge ${inv.logoType}`}>
                <span className="logo-text">{inv.logoText}</span>
              </div>
              <Typography variant="caption" className="sheet-company-tagline">{inv.tagline}</Typography>
            </div>
            <span className="template-format-chip is-solid">{inv.badge}</span>
          </div>
          <div className="sheet-exec-meta">
            <div className="sheet-exec-col"><span className="sheet-mini-label">CLIENT</span><div className="abstract-bar w-80" /></div>
            <div className="sheet-exec-col"><span className="sheet-mini-label">INVOICE</span><div className="abstract-bar w-65" /></div>
            <div className="sheet-exec-col"><span className="sheet-mini-label">CURRENCY</span><div className="abstract-bar w-50" /></div>
          </div>
          <AbstractTable headers={headers} rowCount={3} variant="underline" />
          <FeaturesRow features={inv.features} />
          <FooterBlock qrLabel="Wire / UPI" stampTitle="TDS Compliant" stampSub="Enterprise Verified" />
        </>
      )}

      {/* LAYOUT 4: Jio — Telecom Statement with 3 Billing Summary Pills */}
      {layout === 'telecom-bill' && (
        <>
          <div className="invoice-sheet-top is-telecom">
            <div className="sheet-telecom-brand">
              <span className="sheet-jio-dot">{inv.logoText}</span>
              <div>
                <Typography variant="subtitle2" className="sheet-company-name">{inv.company}</Typography>
                <Typography variant="caption" className="sheet-company-tagline">{inv.tagline}</Typography>
              </div>
            </div>
            <span className="template-format-chip">{inv.badge}</span>
          </div>
          <div className="sheet-kpi-row">
            <div className="sheet-kpi-pill"><span className="sheet-mini-label">PLAN</span><div className="abstract-bar w-70" /></div>
            <div className="sheet-kpi-pill"><span className="sheet-mini-label">CYCLE</span><div className="abstract-bar w-60" /></div>
            <div className="sheet-kpi-pill is-accent"><span className="sheet-mini-label">DUE</span><div className="abstract-bar w-75" /></div>
          </div>
          <AbstractTable headers={headers} rowCount={2} variant="striped" />
          <FeaturesRow features={inv.features} />
          <FooterBlock reverse qrLabel="Auto-Debit QR" stampTitle="e-Bill Certified" stampSub="Circle GST Split" />
        </>
      )}

      {/* LAYOUT 5: Zomato — Centered Modern Receipt Style with Dashed Dividers */}
      {layout === 'receipt-card' && (
        <>
          <div className="sheet-receipt-header">
            <div className={`company-logo-badge ${inv.logoType}`}>
              <span className="logo-text">{inv.logoText}</span>
            </div>
            <Typography variant="caption" className="sheet-company-tagline">{inv.tagline}</Typography>
            <span className="template-format-chip is-pill">{titleText} · {inv.badge}</span>
          </div>
          <div className="sheet-dashed-divider" />
          <AbstractTable headers={headers} rowCount={3} variant="receipt" />
          <div className="sheet-receipt-total-bar">
            <span className="sheet-mini-label">SETTLEMENT TOTAL</span>
            <div className="abstract-bar w-40" />
          </div>
          <FeaturesRow features={inv.features} />
          <FooterBlock qrLabel="Merchant QR" stampTitle="GSTR-1 Synced" stampSub="5% & 18% Slabs" />
        </>
      )}

      {/* LAYOUT 6: Infosys — Minimal Swiss Mirrored Header (Title Left, Logo Right) */}
      {layout === 'corporate-modern' && (
        <>
          <div className="invoice-sheet-top is-mirrored">
            <div className="sheet-title-badge is-left">
              <span className="tax-inv-label">{titleText}</span>
              <span className="template-format-chip">{inv.badge}</span>
            </div>
            <div className="sheet-company-block is-right">
              <div className={`company-logo-badge ${inv.logoType}`}>
                <span className="logo-text">{inv.logoText}</span>
              </div>
              <Typography variant="caption" className="sheet-company-tagline">{inv.tagline}</Typography>
            </div>
          </div>
          <div className="sheet-abstract-meta is-clean">
            <div className="abstract-bar bar-long" />
            <div className="abstract-bar bar-medium" />
          </div>
          <AbstractTable headers={headers} rowCount={3} variant="clean" />
          <FeaturesRow features={inv.features} />
          <FooterBlock reverse qrLabel="Global UPI / FX" stampTitle="Cryptographic IRN" stampSub="SEZ & Domestic Ready" />
        </>
      )}
    </div>
  );
};

export default TaxInvoiceSheet;
