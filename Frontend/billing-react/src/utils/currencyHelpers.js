const ZERO_DECIMAL = new Set(['JPY', 'KRW', 'VND']);
const THREE_DECIMAL = new Set(['KWD', 'BHD', 'OMR', 'JOD', 'TND']);

export function getCurrencyDecimals(code) {
  const norm = String(code || 'INR').trim().toUpperCase();
  if (ZERO_DECIMAL.has(norm)) return 0;
  if (THREE_DECIMAL.has(norm)) return 3;
  return 2;
}

export function roundForCurrency(amount, code) {
  const num = Number(amount || 0);
  if (!Number.isFinite(num)) return 0;
  const dec = getCurrencyDecimals(code);
  const factor = 10 ** dec;
  return Math.round(num * factor) / factor;
}

export function convertCurrencyPreview(amount, rate, targetCurrency) {
  const num = Number(amount || 0);
  const fx = Number(rate || 1);
  if (!Number.isFinite(num) || !Number.isFinite(fx) || fx <= 0) return 0;
  return roundForCurrency(num * fx, targetCurrency);
}

export function getSafeCurrencySymbol(code) {
  const norm = String(code || 'INR').trim().toUpperCase();
  try {
    return new Intl.NumberFormat('en', { style: 'currency', currency: norm, currencyDisplay: 'narrowSymbol' })
      .formatToParts(0)
      .find(p => p.type === 'currency')?.value || norm;
  } catch {
    return norm;
  }
}

export function formatCurrencyValue(amount, currencyCode = 'INR') {
  const code = String(currencyCode || 'INR').trim().toUpperCase();
  const dec = getCurrencyDecimals(code);
  const num = Number(amount || 0);
  const safeNum = Number.isFinite(num) ? num : 0;
  try {
    return new Intl.NumberFormat(code === 'INR' ? 'en-IN' : 'en-US', {
      style: 'currency',
      currency: code,
      minimumFractionDigits: dec,
      maximumFractionDigits: dec,
    }).format(safeNum);
  } catch {
    return `${getSafeCurrencySymbol(code)} ${safeNum.toFixed(dec)}`;
  }
}
