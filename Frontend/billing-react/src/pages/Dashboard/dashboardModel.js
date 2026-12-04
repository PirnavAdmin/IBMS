import { searchInputError } from '../../utils/search.js';
import { agingLabels, agingDays, agingIndex, roundMoney } from './dashboardAging.js';
import { isCurrencyEnabled } from '../../utils/currencies.js';
export const defaultDashboardFilters = () => ({ start: '', end: '' });
export const defaultDashboardFiltersWithCurrency = () => ({ ...defaultDashboardFilters(), currency: 'INR' });
export const selectDashboardCurrency = (currencies, selected) => {
  const enabled = currencies.filter(isCurrencyEnabled);
  return enabled.includes(selected) ? selected : enabled.includes('INR') ? 'INR' : enabled[0];
};
export const getCurrencyLocale = (currency) => {
  if (currency === 'INR') return 'en-IN';
  return 'en-US';
};
export const money = (value, currency = 'INR') => {
  if (value == null) return '—';
  const num = Number(value);
  if (!Number.isFinite(num)) return '—';
  const curr = currency || 'INR';
  const locale = getCurrencyLocale(curr);
  return new Intl.NumberFormat(locale, { style: 'currency', currency: curr, maximumFractionDigits: 2 }).format(num);
};
export async function collectPages(load, signal, limit = 2000) {
  const first = await load(1, signal);
  if (first.totalCount > limit) throw new Error(`This range contains more than ${limit.toLocaleString()} records. Narrow the dates to load accurate analytics.`);
  const rows = [...first.items];
  const pages = Math.ceil(first.totalCount / first.pageSize);
  for (let page = 2; page <= pages; page++) {
    if (signal?.aborted) throw new Error('Request cancelled.');
    const next = await load(page, signal);
    if (next.totalCount !== first.totalCount) throw new Error('Billing records changed while loading. Refresh to calculate accurate totals.');
    rows.push(...next.items);
  }
  if (rows.length !== first.totalCount || new Set(rows.map(row => row.id)).size !== rows.length) throw new Error('Incomplete billing response. Refresh and try again.');
  return rows;
}
export function recentDashboardRecords(rows = [], currency = '', dateKey = 'paymentDate', limit = 6) {
  const scoped = currency ? rows.filter(row => row.currency === currency) : [...rows];
  return scoped
    .sort((a, b) => String(b[dateKey] || '').localeCompare(String(a[dateKey] || '')) || (b.id - a.id))
    .slice(0, limit);
}

export function billingInsights(invoices, payments, currency, now = new Date()) {
  validateBillingRecords(invoices, 'invoices');
  validateBillingRecords(payments, 'payments');
  const selected = invoices.filter(row => row.currency === currency);
  const issued = selected.filter(row => !['Draft', 'Cancelled', 'Voided'].includes(row.status));
  const paid = payments.filter(row => row.currency === currency && row.status === 'Completed');
  const outstanding = issued.filter(row => row.balanceAmount > 0);
  const overdue = outstanding.filter(row => agingDays(row, now) > 0 || row.status === 'Overdue');
  const sum = (rows, key) => rows.reduce((total, row) => {
    if (!Number.isFinite(row[key])) throw new Error(`Missing ${key} in billing response.`);
    return total + row[key];
  }, 0);
  const drafts = selected.filter(row => row.status === 'Draft');
  const summary = [
    { id: 'invoiced', label: 'Total Invoiced', value: sum(issued, 'totalAmount'), meta: `${issued.length} issued invoices`, icon: 'invoice' },
    { id: 'paid', label: 'Total Paid', value: sum(paid, 'amount'), meta: `${paid.length} completed payments`, icon: 'paid' },
    { id: 'outstanding', label: 'Outstanding', value: sum(outstanding, 'balanceAmount'), meta: `${outstanding.length} unpaid invoices`, icon: 'wallet' },
    { id: 'overdue', label: 'Overdue', value: sum(overdue, 'balanceAmount'), meta: `${overdue.length} overdue invoices`, icon: 'warning' },
    { id: 'drafts', label: 'Draft Invoices', value: drafts.length, valueType: 'number', meta: 'Not included in invoiced totals', icon: 'draft' },
  ].map(row => ({ ...row, value: roundMoney(row.value), currency }));
  const months = new Map();
  const add = (row, dateKey, amountKey, series) => {
    const key = row[dateKey]?.slice(0, 7);
    if (!key) throw new Error('Missing billing date in response.');
    if (!months.has(key)) months.set(key, { label: key, invoiced: 0, collected: 0 });
    months.get(key)[series] += row[amountKey];
  };
  issued.forEach(row => add(row, 'invoiceDate', 'totalAmount', 'invoiced'));
  paid.forEach(row => add(row, 'paymentDate', 'amount', 'collected'));
  const buckets = agingLabels.map(label => ({ label, value: 0 }));
  outstanding.forEach(row => { buckets[agingIndex(row, now)].value += row.balanceAmount; });
  buckets.forEach(row => { row.value = roundMoney(row.value); });
  return { summary, revenue: [...months.values()].map(row => ({ ...row, invoiced: roundMoney(row.invoiced), collected: roundMoney(row.collected) })).sort((a, b) => a.label.localeCompare(b.label)), aging: buckets, invoices: recentDashboardRecords(selected, currency, 'invoiceDate'), payments: recentDashboardRecords(payments, currency, 'paymentDate') };
}

// Validate whole source before calculating; malformed records must never become zero totals.
export function validateBillingRecords(rows, source) {
  const dateKey = source === 'invoices' ? 'invoiceDate' : 'paymentDate';
  const amounts = source === 'invoices' ? ['totalAmount', 'balanceAmount'] : ['amount'];
  for (const row of rows) {
    if (!row.currency || !row.status || !Number.isInteger(row.id)) throw new Error(`Invalid ${source} record. Currency, status and identifier are required.`);
    for (const key of amounts) if (!Number.isFinite(row[key])) throw new Error(`Missing ${key} in billing response.`);
    if (!row[dateKey] || !Number.isFinite(Date.parse(row[dateKey]))) throw new Error(`Invalid ${dateKey} in billing response.`);
    if (row.dueDate && !Number.isFinite(Date.parse(row.dueDate))) throw new Error('Invalid due date in billing response.');
    try { money(0, row.currency); } catch { throw new Error('Invalid currency in billing response.'); }
  }
  return rows;
}

// Search the complete loaded ledger before applying the recent-record limit.
export function filterDashboardRecords(rows, query = '') {
  if (searchInputError(query)) return [];
  const terms = query.trim().toLocaleLowerCase().split(/\s+/).filter(Boolean);
  if (!terms.length) return rows;
  return rows.filter(row => {
    const text = [row.invoiceNumber, row.paymentNumber, row.customerName, row.customerCode, row.customer?.name, row.customer?.email, row.customer?.phone, row.status, row.currency, row.invoiceDate, row.paymentDate, row.amount, row.totalAmount].filter(value => value != null).join(' ').toLocaleLowerCase();
    return terms.every(term => text.includes(term));
  });
}
