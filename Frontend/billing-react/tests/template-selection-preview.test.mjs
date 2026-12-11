import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import test from 'node:test';
import {
  configFromTemplate,
  configFromTemplateVersion,
  isCustomizableGalleryConfig,
  normalizeTemplateCompanyPhone,
  quotationSnapshotFromQuotation,
} from '../src/pages/InvoiceTemplates/templateCustomizationHelpers.js';

const repoRoot = path.resolve(import.meta.dirname, '..', '..', '..');

test('configFromTemplate extracts active version design and colors for selected templates', () => {
  const classicBurgundy = {
    id: 4,
    name: 'Classic Burgundy',
    style: 'Professional',
    isProtectedDefault: false,
    activeVersion: {
      id: 41,
      branding: { primaryColor: '#7F1D1D', secondaryColor: '#FEF2F2', accentColor: '#B91C1C' },
      layout: { templateDesign: 'GalleryProfessional', usePirnavStandardLayout: false },
      companyDetails: { companyName: 'Acme Technologies', email: 'billing@acme.test' },
      terms: { footerNote: 'Thank you!' },
    },
  };

  const cfg = configFromTemplate(classicBurgundy, true);
  assert.equal(cfg.name, 'Classic Burgundy');
  assert.equal(cfg.primary, '#7F1D1D');
  assert.equal(cfg.templateDesign, 'GalleryProfessional');
  assert.equal(isCustomizableGalleryConfig(cfg), true);

  const frozenCfg = configFromTemplateVersion(classicBurgundy.activeVersion, { name: 'Classic Burgundy' });
  assert.equal(frozenCfg.primary, '#7F1D1D');
  assert.equal(frozenCfg.company, 'Acme Technologies');
});

test('quotationSnapshotFromQuotation maps flat QuotationDetailResponse fields for LiveGalleryDocumentPreview', () => {
  const snapshot = quotationSnapshotFromQuotation(
    {
      id: 126,
      quoteNumber: 'QT-2026-12-0126',
      quotationDate: '2026-12-11T00:00:00Z',
      validUntil: '2027-01-10T00:00:00Z',
      status: 'Draft',
      currencyCode: 'INR',
      customerName: 'Ayyappa',
      customerCode: 'CUST-025',
      customerAddress: 'Subbalah thota 26-72, Andhra Pradesh',
      subtotal: 1499,
      discountAmount: 59.96,
      taxAmount: 0,
      chargesAmount: 0,
      totalAmount: 1439.04,
      items: [
        { id: 1, productName: 'Annual Support', quantity: 1, unitPrice: 1499, discountAmount: 59.96, taxRate: 0, totalAmount: 1439.04 },
      ],
    },
    { name: 'Acme STORE', companyEmail: 'info@acmetech.com' }
  );

  assert.equal(snapshot.invoiceNumber, 'QT-2026-12-0126');
  assert.equal(snapshot.customer.customerName, 'Ayyappa');
  assert.equal(snapshot.companyDetails.companyName, 'Acme STORE');
  assert.equal(snapshot.items[0].itemName, 'Annual Support');
});

test('QuotationDetails and InvoicePreview wire templateApi.getSelections and LiveGalleryDocumentPreview', () => {
  const quotationDetailsSrc = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/pages/Quotations/pages/QuotationDetails.jsx'),
    'utf8'
  );
  const invoicePreviewSrc = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/pages/Invoices/InvoicePreview.jsx'),
    'utf8'
  );

  assert.ok(quotationDetailsSrc.includes('templateApi.getSelections'));
  assert.ok(quotationDetailsSrc.includes('LiveGalleryDocumentPreview'));
  assert.ok(invoicePreviewSrc.includes('templateApi.getSelections'));
  assert.ok(invoicePreviewSrc.includes('LiveGalleryDocumentPreview'));
});

test('normalizeTemplateCompanyPhone compacts valid Indian numbers and avoids gallery blocking errors', () => {
  assert.equal(normalizeTemplateCompanyPhone('+91 9876543210'), '+919876543210');
  assert.equal(normalizeTemplateCompanyPhone('98765 43210'), '9876543210');
  assert.equal(normalizeTemplateCompanyPhone('+91-81210-76485'), '+918121076485');
  assert.equal(normalizeTemplateCompanyPhone('040-23456789', ''), '');
  assert.equal(normalizeTemplateCompanyPhone('', '+919876543210'), '+919876543210');
});
