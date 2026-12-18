import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { applyAdditionalTaxes, computeQuotationTaxBreakdown, formatCombinedTaxType, parseTaxComponents } from '../src/pages/Quotations/utils/quotationCalculations.js';

test('computeQuotationTaxBreakdown calculates separate tax lines for multiple taxes on a single product', () => {
  const items = [
    {
      id: 'item-1',
      productId: 38,
      quantity: 1,
      unitPrice: 999,
      discountType: 'percentage',
      discountRate: 5,
      taxType: 'GST',
      taxRate: 5,
    },
  ];
  const taxRows = [
    { id: 't1', itemId: 'item-1', taxType: 'CGST', taxRate: '9' },
    { id: 't2', itemId: 'item-1', taxType: 'SGST', taxRate: '9' },
  ];

  const breakdown = computeQuotationTaxBreakdown(items, taxRows);
  assert.equal(breakdown.length, 3);
  assert.equal(breakdown[0].label, 'GST (5%)');
  assert.ok(Math.abs(breakdown[0].amount - 47.4525) < 0.001);
  assert.equal(breakdown[1].label, 'CGST (9%)');
  assert.ok(Math.abs(breakdown[1].amount - 85.4145) < 0.001);
  assert.equal(breakdown[2].label, 'SGST (9%)');
  assert.ok(Math.abs(breakdown[2].amount - 85.4145) < 0.001);

  const merged = applyAdditionalTaxes(items, taxRows);
  assert.equal(merged[0].taxRate, 23);
  assert.equal(merged[0].taxType, 'GST 5% + CGST 9% + SGST 9%');
  assert.ok(merged[0].taxType.length <= 32);

  const parsed = parseTaxComponents('GST 12% + SGST 13%', 25, 2192.13);
  assert.equal(parsed.length, 2);
  assert.equal(parsed[0].label, 'GST (12%)');
  assert.equal(parsed[0].amount, 1052.22);
  assert.equal(parsed[1].label, 'SGST (13%)');
  assert.equal(parsed[1].amount, 1139.91);
  assert.ok(formatCombinedTaxType([{ taxType: 'GST', taxRate: 12 }, { taxType: 'SGST', taxRate: 13 }]).length <= 32);
});

test('QuotationForm and InvoiceForm allow multiple taxes per product and show separate tax breakdown', () => {
  const quotationFormSrc = fs.readFileSync(new URL('../src/pages/Quotations/components/QuotationForm.jsx', import.meta.url), 'utf8');
  const invoiceFormSrc = fs.readFileSync(new URL('../src/pages/Invoices/InvoiceForm.jsx', import.meta.url), 'utf8');
  const invoiceSharedSrc = fs.readFileSync(new URL('../src/pages/Invoices/components/InvoiceShared.jsx', import.meta.url), 'utf8');

  assert.equal(quotationFormSrc.includes('!taxRows.some(other => other.id !== row.id && other.itemId === String(item.id))'), false);
  assert.ok(quotationFormSrc.includes('convertedTaxBreakdown'));
  assert.ok(invoiceFormSrc.includes('applyInvoiceTaxRows'));
  assert.ok(invoiceFormSrc.includes('invoiceTaxBreakdown'));
  assert.ok(invoiceSharedSrc.includes('taxSummaryRows'));
});
