import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import {
  TAX_DATE_MIN,
  TAX_DATE_MAX,
  isValidTaxDate,
  validateTaxDate,
  getLiveTaxDateError,
  validateTaxDateFields,
  validateTax,
  emptyTax,
} from '../src/pages/Taxes/taxModel.js';

test('tax date range constants restrict Effective From and Effective To to 4-digit years 1900-9999', () => {
  assert.equal(TAX_DATE_MIN, '1900-01-01');
  assert.equal(TAX_DATE_MAX, '9999-12-31');
});

test('validateTaxDate rejects years exceeding 4 digits (222222, 275760) and years outside 1900-9999', () => {
  const invalidYearSamples = [
    '222222-11-09',
    '275760-12-03',
    '+222222-11-09',
    '10000-01-01',
    '20266-05-01',
    '09-11-222222',
    '03-12-275760',
    '0001-01-01',
    '0026-11-30',
    '1899-12-31',
  ];

  for (const sample of invalidYearSamples) {
    assert.match(
      validateTaxDate(sample, { label: 'Effective from', required: true }),
      /4 digits between 1900 and 9999/,
      `Expected invalid year sample "${sample}" to be rejected`
    );
  }
});

test('validateTaxDate rejects impossible calendar dates and browser badInput while accepting valid 4-digit dates', () => {
  for (const invalidDate of ['2026-02-29', '2026-02-30', '2026-13-01', '2026-04-31', 'invalid']) {
    assert.equal(validateTaxDate(invalidDate, { label: 'Effective to' }), 'Enter a valid date.');
  }

  assert.match(
    validateTaxDate('', { label: 'Effective to', required: false, badInput: true }),
    /valid date with a 4-digit year \(1900-9999\)/
  );
  assert.match(
    validateTaxDate('', { label: 'Effective from', required: true, badInput: true }),
    /valid date with a 4-digit year \(1900-9999\)/
  );

  for (const valid of ['1900-01-01', '2024-02-29', '2026-11-30', '9999-12-31']) {
    assert.equal(isValidTaxDate(valid), true);
    assert.equal(validateTaxDate(valid, { label: 'Effective from', required: true }), '');
  }
  assert.equal(validateTaxDate('', { label: 'Effective to', required: false }), '');
  assert.equal(validateTaxDate('', { label: 'Effective from', required: true }), 'Effective from is required.');
});

test('getLiveTaxDateError flags >4-digit years immediately while deferring 1-3 digit partial years until blur', () => {
  assert.match(getLiveTaxDateError('222222-11-09', { label: 'Effective from' }), /4 digits between 1900 and 9999/);
  assert.match(getLiveTaxDateError('275760-12-03', { label: 'Effective to' }), /4 digits between 1900 and 9999/);
  assert.match(getLiveTaxDateError('1899-11-09', { label: 'Effective from' }), /4 digits between 1900 and 9999/);
  assert.equal(getLiveTaxDateError('0002-11-09', { label: 'Effective from' }), '');
  assert.equal(getLiveTaxDateError('0020-11-09', { label: 'Effective from' }), '');
  assert.equal(getLiveTaxDateError('0202-11-09', { label: 'Effective from' }), '');
  assert.equal(getLiveTaxDateError('2026-02-30', { label: 'Effective from' }), 'Enter a valid date.');
});

test('validateTaxDateFields avoids bogus comparison error on Effective To when Effective From has an invalid year', () => {
  const errors = validateTaxDateFields(
    { effectiveFrom: '222222-11-09', effectiveTo: '2026-12-03' },
    { requireFrom: true }
  );
  assert.match(errors.effectiveFrom, /4 digits between 1900 and 9999/);
  assert.equal(errors.effectiveTo, undefined);

  const orderedErrors = validateTaxDateFields(
    { effectiveFrom: '2026-12-03', effectiveTo: '2026-11-30' },
    { requireFrom: true }
  );
  assert.equal(orderedErrors.effectiveFrom, undefined);
  assert.equal(orderedErrors.effectiveTo, 'End date cannot be earlier than start date.');
});

test('validateTax rejects ticket samples on save and flags badInput optional Effective To', () => {
  const base = {
    ...emptyTax(),
    name: 'Standard GST',
    code: 'GST18',
    type: 'GST',
    rate: '18',
  };

  const invalidBoth = validateTax({
    ...base,
    effectiveFrom: '222222-11-09',
    effectiveTo: '275760-12-03',
  });
  assert.match(invalidBoth.effectiveFrom, /4 digits between 1900 and 9999/);
  assert.match(invalidBoth.effectiveTo, /4 digits between 1900 and 9999/);

  const badInputOptional = validateTax(
    { ...base, effectiveFrom: '2026-11-30', effectiveTo: '' },
    { effectiveFrom: false, effectiveTo: true }
  );
  assert.equal(badInputOptional.effectiveFrom, undefined);
  assert.match(badInputOptional.effectiveTo, /valid date with a 4-digit year \(1900-9999\)/);
});

test('Taxes.jsx constrains date inputs to TAX_DATE_MIN..TAX_DATE_MAX and validates on blur, change, input, and submit', () => {
  const file = fs.readFileSync(new URL('../src/pages/Taxes/Taxes.jsx', import.meta.url), 'utf8');
  assert.ok(file.includes('min: TAX_DATE_MIN'), 'Must set minimum 4-digit year date bound');
  assert.ok(file.includes('max: TAX_DATE_MAX'), 'Must set maximum 4-digit year date bound');
  assert.ok(file.includes('validateTaxDateFields'), 'Must use validateTaxDateFields for blur and change');
  assert.ok(file.includes('validity?.badInput'), 'Must check DOM badInput validity for invalid browser date text');
});
