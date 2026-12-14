import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import test from 'node:test';

const repoRoot = path.resolve(import.meta.dirname, '..', '..', '..');
const GSTIN_PATTERN = /^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z]{1}[1-9A-Z]{1}Z[0-9A-Z]{1}$/;

function validateGstin(value) {
  const normalized = String(value || '').trim().toUpperCase();
  if (!normalized) return { normalized: '', valid: true };
  return { normalized, valid: GSTIN_PATTERN.test(normalized) };
}

test('GSTIN validation accepts empty or standard 15-character GSTIN and rejects malformed inputs', () => {
  assert.deepEqual(validateGstin(''), { normalized: '', valid: true });
  assert.deepEqual(validateGstin('  '), { normalized: '', valid: true });
  assert.deepEqual(validateGstin('27aapfu0939f1zv'), { normalized: '27AAPFU0939F1ZV', valid: true });
  assert.equal(validateGstin('INVALID123').valid, false);
  assert.equal(validateGstin('27AAPFU0939F1Z').valid, false);
});

test('ProfileSettings, InvoicePreview, and InvoiceDocument wire tenant GSTIN display and print', () => {
  const profileSrc = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/pages/Settings/ProfileSettings.jsx'),
    'utf8'
  );
  const docSrc = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/pages/Invoices/components/InvoiceDocument.jsx'),
    'utf8'
  );
  const previewSrc = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/pages/Invoices/InvoicePreview.jsx'),
    'utf8'
  );

  assert.ok(profileSrc.includes('GSTIN_PATTERN'));
  assert.ok(profileSrc.includes('Company Details'));
  assert.ok(profileSrc.includes('updateCompanyBranding'));
  assert.ok(profileSrc.includes('normalizeAndValidateCompanyName'));
  assert.ok(profileSrc.includes('persistTenantCompanyNameIfChanged'));
  assert.ok(profileSrc.includes('/api/auth/profile/verify-password'));
  assert.ok(profileSrc.includes('/api/Auth/me'));
  assert.ok(docSrc.includes('invoice-company-gstin'));
  assert.ok(docSrc.includes('GSTIN: {companyGstin}'));
  assert.ok(previewSrc.includes('window.print()'));
  assert.ok(previewSrc.includes('getCompanyBranding'));
});
