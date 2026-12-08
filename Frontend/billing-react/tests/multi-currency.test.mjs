import test from 'node:test';
import assert from 'node:assert/strict';
import { currency, currencyDecimals, convertMoneyValue, quotationTotals } from '../src/pages/Quotations/utils/quotationCalculations.js';
import { getCurrencyDecimals, convertCurrencyPreview, formatCurrencyValue } from '../src/utils/currencyHelpers.js';
import { CURRENCY_OPTIONS } from '../src/utils/currencies.js';
import { quotationPayload, normalizeQuotation } from '../../billing-api-client/quotationApi.js';

test('supports required international currencies in CURRENCY_OPTIONS', () => {
  const codes = new Set(CURRENCY_OPTIONS.map(o => o.value));
  for (const required of ['INR', 'USD', 'EUR', 'GBP', 'AED', 'AUD', 'CAD', 'SGD', 'SAR', 'JPY']) {
    assert.equal(codes.has(required), true, `Missing ${required}`);
  }
});

test('formats currencies with currency-specific decimal precision (0, 2, 3 decimals)', () => {
  assert.equal(currencyDecimals('JPY'), 0);
  assert.equal(currencyDecimals('USD'), 2);
  assert.equal(currencyDecimals('KWD'), 3);
  assert.equal(getCurrencyDecimals('JPY'), 0);
  assert.equal(getCurrencyDecimals('KWD'), 3);

  assert.equal(convertMoneyValue(1005, 1.74, 'JPY'), 1749);
  assert.equal(convertCurrencyPreview(10000, 0.0115, 'USD'), 115);
  assert.equal(formatCurrencyValue(183.2, 'USD'), '$183.20');
  assert.equal(currency(183.2, 'USD'), '$183.20');
});

test('quotationApi quotationPayload and normalizeQuotation preserve currency and snapshot fields', () => {
  const payload = quotationPayload({
    customerId: 42,
    quotationDate: '2026-12-08',
    validUntil: '2026-12-20',
    currencyCode: 'USD',
    pricingCurrencyCode: 'INR',
    charges: [{ amount: 500 }],
    items: [{ productId: 1, description: 'Prod A', quantity: 1, unitPrice: 10000, discountType: 'percentage', discountRate: 10, taxType: 'GST', taxRate: 18 }],
  });

  assert.equal(payload.currencyCode, 'USD');
  assert.equal(payload.pricingCurrencyCode, 'INR');

  const normalized = normalizeQuotation({
    id: 7,
    customerId: 42,
    quoteNumber: 'QT-007',
    baseCurrencyCode: 'INR',
    currencyCode: 'USD',
    currencySymbol: '$',
    exchangeRate: 0.0115,
    originalTotalAmount: 15930,
    convertedTotalAmount: 183.2,
    totalAmount: 183.2,
    items: [],
  });

  assert.equal(normalized.currencyCode, 'USD');
  assert.equal(normalized.baseCurrencyCode, 'INR');
  assert.equal(normalized.exchangeRate, 0.0115);
  assert.equal(normalized.originalTotalAmount, 15930);
});

test('quotationTotals computes INR totals cleanly before currency conversion', () => {
  const totals = quotationTotals(
    [
      { id: 1, quantity: 1, unitPrice: 10000, discountType: 'percentage', discountRate: 10, taxRate: 18 },
      { id: 2, quantity: 1, unitPrice: 5000, discountType: 'percentage', discountRate: 10, taxRate: 18 },
    ],
    { type: 'percentage', value: 0 },
    [],
  );

  assert.equal(totals.subtotal, 15000);
  assert.equal(totals.discountAmount, 1500);
  assert.equal(Math.round(totals.taxAmount), 2430);
  assert.equal(Math.round(totals.totalAmount), 15930);
  assert.equal(convertMoneyValue(Math.round(totals.totalAmount), 0.0115, 'USD'), 183.2);
});
