const ZERO_DECIMALS = new Set(['JPY', 'KRW', 'VND']);
const THREE_DECIMALS = new Set(['KWD', 'BHD', 'OMR', 'JOD', 'TND']);

export const currencyDecimals = code => {
  const norm = String(code || 'INR').trim().toUpperCase();
  if (ZERO_DECIMALS.has(norm)) return 0;
  if (THREE_DECIMALS.has(norm)) return 3;
  return 2;
};

export const currency = (value, currencyCode = 'INR') => {
  const code = String(currencyCode || 'INR').trim().toUpperCase();
  const dec = currencyDecimals(code);
  try {
    return new Intl.NumberFormat(code === 'INR' ? 'en-IN' : 'en-US', {
      style: 'currency',
      currency: code,
      minimumFractionDigits: dec,
      maximumFractionDigits: dec,
    }).format(Number(value || 0));
  } catch {
    return `${code} ${Number(value || 0).toFixed(dec)}`;
  }
};

export const currencySymbol = code => {
  const norm = String(code || 'INR').trim().toUpperCase();
  try {
    return new Intl.NumberFormat('en', { style: 'currency', currency: norm, currencyDisplay: 'narrowSymbol' })
      .formatToParts(0)
      .find(part => part.type === 'currency')?.value || norm;
  } catch {
    return norm;
  }
};

export const convertMoneyValue = (value, exchangeRate = 1, targetCurrency = 'INR') => {
  const rate = Number(exchangeRate || 1);
  if (!Number.isFinite(rate) || rate <= 0) return Number(value || 0);
  const dec = currencyDecimals(targetCurrency);
  const factor = 10 ** dec;
  return Math.round(Number(value || 0) * rate * factor) / factor;
};

// UI preview only: the backend will be authoritative once quotation APIs are integrated.
export function lineTotals(item) {
  const gross = Math.max(0, Number(item.quantity || 0)) * Math.max(0, Number(item.unitPrice || 0));
  const rawDiscount = item.discountType === 'percentage' ? gross * Number(item.discountRate || 0) / 100 : Number(item.discountAmount || 0);
  const discount = Math.min(gross, Math.max(0, rawDiscount));
  const taxable = gross - discount;
  const tax = taxable * Math.max(0, Number(item.taxRate || 0)) / 100;
  return { gross, discount, taxable, tax, total: taxable + tax };
}

export function applyAdditionalDiscounts(items = [], additionalDiscounts = []) {
  const discountByItem = new Map();
  const remainingByItem = new Map(items.map(item => {
    const line = lineTotals(item);
    return [String(item.id), line.taxable];
  }));

  for (const discount of additionalDiscounts) {
    const itemKey = String(discount.itemId ?? '');
    const remaining = remainingByItem.get(itemKey);
    if (remaining === undefined || remaining <= 0) continue;
    const value = Math.max(0, Number(discount.discountValue) || 0);
    const requested = discount.discountType === 'percentage' ? remaining * value / 100 : value;
    const applied = Math.min(remaining, requested);
    discountByItem.set(itemKey, (discountByItem.get(itemKey) || 0) + applied);
    remainingByItem.set(itemKey, remaining - applied);
  }

  return items.map(item => {
    const itemDiscount = discountByItem.get(String(item.id)) || 0;
    if (!itemDiscount) return item;
    const combinedDiscount = lineTotals(item).discount + itemDiscount;
    return { ...item, discountType: 'fixed', discountRate: combinedDiscount, discountAmount: combinedDiscount };
  });
}

export function computeQuotationTaxBreakdown(
  items = [],
  additionalTaxes = [],
  invoiceDiscount = { type: 'percentage', value: 0 },
  additionalDiscounts = [],
) {
  const lines = items.map(lineTotals);
  const subtotal = lines.reduce((sum, line) => sum + line.gross, 0);
  const lineDiscount = lines.reduce((sum, line) => sum + line.discount, 0);
  const beforeInvoiceDiscount = subtotal - lineDiscount;
  const invoiceDiscountAmount = invoiceDiscount.type === 'percentage'
    ? beforeInvoiceDiscount * Number(invoiceDiscount.value || 0) / 100
    : Math.min(beforeInvoiceDiscount, Number(invoiceDiscount.value || 0));
  const baseTaxableAmount = Math.max(0, beforeInvoiceDiscount - invoiceDiscountAmount);

  const availableByItem = new Map(items.map((item, index) => [String(item.id), lines[index].taxable]));
  let additionalDiscountAmount = 0;
  for (const discount of additionalDiscounts) {
    const itemKey = String(discount.itemId ?? '');
    const available = availableByItem.get(itemKey) || 0;
    if (!itemKey || available <= 0) continue;
    const value = Math.max(0, Number(discount.discountValue) || 0);
    const amount = discount.discountType === 'percentage' ? available * value / 100 : value;
    const applied = Math.min(available, amount);
    additionalDiscountAmount += applied;
    availableByItem.set(itemKey, available - applied);
  }
  additionalDiscountAmount = Math.min(baseTaxableAmount, additionalDiscountAmount);
  const taxableAmount = Math.max(0, baseTaxableAmount - additionalDiscountAmount);
  const discountRatio = beforeInvoiceDiscount > 0 ? taxableAmount / beforeInvoiceDiscount : 1;

  const grouped = new Map();
  const addEntry = (taxType, taxRate, amount) => {
    if (!Number.isFinite(amount) || amount <= 0) return;
    const cleanType = String(taxType || 'Tax').trim() || 'Tax';
    const hasRate = taxRate != null && taxRate !== '' && Number.isFinite(Number(taxRate));
    const rateNum = hasRate ? Number(taxRate) : null;
    const label = hasRate ? `${cleanType} (${rateNum}%)` : cleanType;
    const existing = grouped.get(label) || { label, taxType: cleanType, taxRate: rateNum, amount: 0 };
    existing.amount += amount;
    grouped.set(label, existing);
  };

  items.forEach((item, index) => {
    if (!item?.productId) return;
    const itemTaxable = lines[index].taxable * discountRatio;
    const baseRate = Math.max(0, Number(item.taxRate) || 0);
    if (baseRate > 0) {
      addEntry(item.taxType || 'GST', baseRate, itemTaxable * baseRate / 100);
    }
    for (const tax of additionalTaxes) {
      if (String(tax.itemId ?? '') !== String(item.id ?? '')) continue;
      if (tax.taxRate !== undefined && tax.taxRate !== '') {
        const extraRate = Math.max(0, Number(tax.taxRate) || 0);
        if (extraRate > 0) {
          addEntry(tax.taxType || 'GST', extraRate, itemTaxable * extraRate / 100);
        }
      } else if (Number(tax.taxAmount || 0) > 0) {
        addEntry(tax.taxType || 'Tax', null, Number(tax.taxAmount));
      }
    }
  });

  return [...grouped.values()];
}

export function applyAdditionalTaxes(items = [], additionalTaxes = []) {
  const selectedTaxByItem = new Map();
  const taxByItem = new Map();
  for (const tax of additionalTaxes) {
    const itemKey = String(tax.itemId ?? '');
    if (!itemKey) continue;
    if (tax.taxRate !== undefined && tax.taxRate !== '') {
      const selected = selectedTaxByItem.get(itemKey) || { taxTypes: [], taxRate: 0 };
      if (tax.taxType && !selected.taxTypes.includes(tax.taxType)) selected.taxTypes.push(tax.taxType);
      selected.taxRate += Math.max(0, Number(tax.taxRate) || 0);
      selectedTaxByItem.set(itemKey, selected);
    } else {
      taxByItem.set(itemKey, (taxByItem.get(itemKey) || 0) + Math.max(0, Number(tax.taxAmount) || 0));
    }
  }

  return items.map(item => {
    const selectedTax = selectedTaxByItem.get(String(item.id));
    const additionalTaxAmount = taxByItem.get(String(item.id)) || 0;
    const taxable = lineTotals(item).taxable;
    const additionalRate = (selectedTax?.taxRate || 0) + (additionalTaxAmount && taxable > 0 ? additionalTaxAmount / taxable * 100 : 0);
    if (!additionalRate) return item;
    const taxTypes = [...new Set([item.taxType, ...(selectedTax?.taxTypes || [])].filter(Boolean))];
    return {
      ...item,
      taxType: (taxTypes.join(' + ') || item.taxType || 'GST').slice(0, 32),
      taxRate: Math.max(0, Number(item.taxRate) || 0) + additionalRate,
    };
  });
}

export function quotationTotals(items = [], invoiceDiscount = { type: 'percentage', value: 0 }, charges = [], additionalTaxes = [], additionalDiscounts = []) {
  const lines = items.map(lineTotals);
  const subtotal = lines.reduce((sum, line) => sum + line.gross, 0);
  const lineDiscount = lines.reduce((sum, line) => sum + line.discount, 0);
  const beforeInvoiceDiscount = subtotal - lineDiscount;
  const invoiceDiscountAmount = invoiceDiscount.type === 'percentage'
    ? beforeInvoiceDiscount * Number(invoiceDiscount.value || 0) / 100
    : Math.min(beforeInvoiceDiscount, Number(invoiceDiscount.value || 0));
  const baseTaxableAmount = Math.max(0, beforeInvoiceDiscount - invoiceDiscountAmount);
  const baseTaxAmount = lines.reduce((sum, line) => sum + line.tax, 0) * (beforeInvoiceDiscount ? baseTaxableAmount / beforeInvoiceDiscount : 1);
  const availableByItem = new Map(items.map((item, index) => [String(item.id), lines[index].taxable]));
  let additionalDiscountAmount = 0;
  for (const discount of additionalDiscounts) {
    const itemKey = String(discount.itemId ?? '');
    const available = availableByItem.get(itemKey) || 0;
    if (!itemKey || available <= 0) continue;
    const value = Math.max(0, Number(discount.discountValue) || 0);
    const amount = discount.discountType === 'percentage' ? available * value / 100 : value;
    const applied = Math.min(available, amount);
    additionalDiscountAmount += applied;
    availableByItem.set(itemKey, available - applied);
  }
  additionalDiscountAmount = Math.min(baseTaxableAmount, additionalDiscountAmount);
  const taxableAmount = Math.max(0, baseTaxableAmount - additionalDiscountAmount);
  const taxReduction = baseTaxableAmount ? taxableAmount / baseTaxableAmount : 1;
  const additionalTaxAmount = additionalTaxes.reduce((sum, tax) => sum + (tax.itemId ? Math.max(0, Number(tax.taxAmount) || 0) : 0), 0);
  const taxAmount = baseTaxAmount * taxReduction + additionalTaxAmount;
  const chargesAmount = charges.reduce((sum, charge) => {
    const minAmount = charge.minInvoiceAmount != null && charge.minInvoiceAmount !== '' ? Number(charge.minInvoiceAmount) : null;
    if (minAmount != null && Number.isFinite(minAmount) && taxableAmount < minAmount) return sum;
    const raw = charge.type === 'percentage' ? taxableAmount * Number(charge.amount || 0) / 100 : Number(charge.amount || 0);
    const maxAmount = charge.maxChargeAmount != null && charge.maxChargeAmount !== '' ? Number(charge.maxChargeAmount) : null;
    const applied = maxAmount != null && Number.isFinite(maxAmount) && maxAmount >= 0 ? Math.min(raw, maxAmount) : raw;
    return sum + applied;
  }, 0);
  return { subtotal, discountAmount: lineDiscount + invoiceDiscountAmount + additionalDiscountAmount, taxableAmount, taxAmount, chargesAmount, totalAmount: taxableAmount + taxAmount + chargesAmount, lines };
}
