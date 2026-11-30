import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import postcss from 'postcss';

const detailsSource = readFileSync(new URL('../src/pages/CreditNotes/pages/CreditNoteDetails.jsx', import.meta.url), 'utf8');
const cssSource = readFileSync(new URL('../src/pages/CreditNotes/styles/credit-notes.css', import.meta.url), 'utf8');
const root = postcss.parse(cssSource);

function findDecls(selectorFragment, media = null) {
  const decls = new Map();
  root.walkRules((rule) => {
    const scope = rule.parent.type === 'atrule' && rule.parent.name === 'media' ? rule.parent.params : null;
    if (scope !== media) return;
    if (!rule.selectors.includes(selectorFragment)) return;
    rule.walkDecls((decl) => {
      decls.set(decl.prop, { value: decl.value, important: Boolean(decl.important) });
    });
  });
  return decls;
}

test('CreditNoteDetails renders structured label/value items inside Credit Summary totals footer', () => {
  assert.match(detailsSource, /<div className="cn-detail-summary-footer">/);
  assert.match(detailsSource, /<div className="cn-detail-tax-breakdown">/);
  assert.match(detailsSource, /className="cn-tax-breakdown-item"><span className="cn-tax-breakdown-label">Taxable credit<\/span><strong className="cn-tax-breakdown-value">/);
  assert.match(detailsSource, /className="cn-tax-breakdown-item"><span className="cn-tax-breakdown-label">Tax adjustment<\/span><strong className="cn-tax-breakdown-value">/);
  assert.match(detailsSource, /<div className="cn-detail-total"><span className="cn-detail-total-label">Total credit<\/span><strong className="cn-detail-total-value">/);
});

test('Credit Summary totals use uniform two-column ledger alignment on screen instead of compressed inline wrap', () => {
  const footer = findDecls('.cn-detail-summary-footer');
  assert.equal(footer.get('width')?.value, 'min(100%, 340px)');
  assert.equal(footer.get('margin')?.value, '14px 0 0 auto');
  assert.equal(footer.get('display')?.value, 'flex');
  assert.equal(footer.get('flex-direction')?.value, 'column');

  const breakdown = findDecls('.cn-detail-tax-breakdown');
  assert.equal(breakdown.get('flex-direction')?.value, 'column');
  assert.equal(breakdown.has('flex-wrap'), false);
  assert.equal(breakdown.get('gap')?.value, '7px');

  const itemRow = findDecls('.cn-detail-tax-breakdown .cn-tax-breakdown-item');
  const totalRow = findDecls('.cn-detail-summary-footer .cn-detail-total');
  for (const row of [itemRow, totalRow]) {
    assert.equal(row.get('display')?.value, 'grid');
    assert.equal(row.get('grid-template-columns')?.value, 'minmax(0, 1fr) auto');
    assert.equal(row.get('column-gap')?.value, '24px');
    assert.equal(row.get('width')?.value, '100%');
  }

  const itemValue = findDecls('.cn-detail-tax-breakdown .cn-tax-breakdown-value');
  const totalValue = findDecls('.cn-detail-summary-footer .cn-detail-total .cn-detail-total-value');
  for (const val of [itemValue, totalValue]) {
    assert.equal(val.get('text-align')?.value, 'right');
    assert.equal(val.get('font-variant-numeric')?.value, 'tabular-nums');
    assert.equal(val.get('white-space')?.value, 'nowrap');
  }

  // Ensure descendant span does not override child .cn-tax-breakdown-label into a full-width grid cell.
  assert.doesNotMatch(cssSource, /\.cn-detail-tax-breakdown span\s*\{/);
});

test('Print preview preserves 3-column Credit summary cards and aligned totals ledger', () => {
  const summaryCards = findDecls('.cn-preview-page .cn-amount-summary', 'print');
  assert.equal(summaryCards.get('grid-template-columns')?.value, 'repeat(3, minmax(0, 1fr))');
  assert.equal(summaryCards.get('grid-template-columns')?.important, true);

  const tableWrap = findDecls('.cn-preview-page .cn-detail-table-wrap', 'print');
  assert.equal(tableWrap.get('overflow')?.value, 'visible');
  assert.equal(tableWrap.get('overflow')?.important, true);

  const footer = findDecls('.cn-preview-page .cn-detail-summary-footer', 'print');
  assert.equal(footer.get('width')?.value, 'min(100%, 250px)');
  assert.equal(footer.get('margin')?.value, '8px 0 0 auto');
  assert.equal(footer.get('break-inside')?.value, 'avoid');
  assert.equal(footer.get('print-color-adjust')?.value, 'exact');

  const breakdown = findDecls('.cn-preview-page .cn-detail-tax-breakdown', 'print');
  assert.equal(breakdown.get('flex-direction')?.value, 'column');
  assert.equal(breakdown.get('gap')?.value, '3px');

  const itemRow = findDecls('.cn-preview-page .cn-detail-tax-breakdown .cn-tax-breakdown-item', 'print');
  const totalRow = findDecls('.cn-preview-page .cn-detail-total', 'print');
  for (const row of [itemRow, totalRow]) {
    assert.equal(row.get('display')?.value, 'grid');
    assert.equal(row.get('grid-template-columns')?.value, 'minmax(0, 1fr) auto');
    assert.equal(row.get('column-gap')?.value, '16px');
    assert.equal(row.get('width')?.value, '100%');
    assert.equal(row.get('display')?.important, true);
    assert.equal(row.get('grid-template-columns')?.important, true);
    assert.equal(row.get('column-gap')?.important, true);
  }

  const itemLabel = findDecls('.cn-preview-page .cn-detail-tax-breakdown .cn-tax-breakdown-label', 'print');
  const itemVal = findDecls('.cn-preview-page .cn-detail-tax-breakdown .cn-tax-breakdown-value', 'print');
  const totalLabel = findDecls('.cn-preview-page .cn-detail-total .cn-detail-total-label', 'print');
  const totalVal = findDecls('.cn-preview-page .cn-detail-total .cn-detail-total-value', 'print');
  assert.equal(itemLabel.get('text-align')?.value, 'left');
  assert.equal(totalLabel.get('text-align')?.value, 'left');
  assert.equal(itemVal.get('text-align')?.value, 'right');
  assert.equal(totalVal.get('text-align')?.value, 'right');
  assert.equal(itemVal.get('font-variant-numeric')?.value, 'tabular-nums');
  assert.equal(totalVal.get('font-variant-numeric')?.value, 'tabular-nums');

  assert.equal(tableWrap.get('border')?.value, '1px solid #d8c8b6');
  assert.equal(tableWrap.get('border-radius')?.value, '6px');
  assert.equal(tableWrap.get('border-radius')?.important, true);
  const printTable = findDecls('.cn-preview-page .cn-detail-table-wrap .MuiTable-root', 'print');
  assert.equal(printTable.get('border-collapse')?.value, 'separate');
  assert.equal(printTable.get('border-spacing')?.value, '0');
  assert.equal(findDecls('.cn-preview-page .cn-detail-table-wrap .MuiTableCell-head:first-child', 'print').get('border-top-left-radius')?.value, '5px');
  assert.equal(findDecls('.cn-preview-page .cn-detail-table-wrap .MuiTableCell-head:last-child', 'print').get('border-top-right-radius')?.value, '5px');
  assert.equal(findDecls('.cn-preview-page .cn-detail-table-wrap .MuiTableRow-root:last-child .MuiTableCell-body:first-child', 'print').get('border-bottom-left-radius')?.value, '5px');
  assert.equal(findDecls('.cn-preview-page .cn-detail-table-wrap .MuiTableRow-root:last-child .MuiTableCell-body:last-child', 'print').get('border-bottom-right-radius')?.value, '5px');
});
