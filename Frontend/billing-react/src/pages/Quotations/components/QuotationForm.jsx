import { useEffect, useMemo, useRef, useState } from 'react';
import { useDraftState, useFormDraft } from '../../../context/FormDraftContext';
import { useExclusiveDropdown } from '../../../hooks/useExclusiveDropdown';
import Add from '@mui/icons-material/Add';
import ArrowBack from '@mui/icons-material/ArrowBack';
import DeleteOutline from '@mui/icons-material/DeleteOutline';
import MoreVert from '@mui/icons-material/MoreVert';
import { applyAdditionalDiscounts, applyAdditionalTaxes, computeQuotationTaxBreakdown, convertMoneyValue, currency, currencySymbol, lineTotals, quotationTotals } from '../utils/quotationCalculations';
import { currencyService } from '../../../services/currencyService';
import { CURRENCY_OPTIONS } from '../../../utils/currencies';
import { validateQuotation } from '../utils/quotationValidation';
import { SearchablePicker } from './SearchablePicker';
import { ThemedSelect } from './ThemedSelect';
import { ThemedDatePicker } from './ThemedDatePicker';

const emptyItem = () => ({ id: `new-${Date.now()}-${Math.random()}`, productId: '', productName: '', description: '', quantity: 0, unitPrice: 0, discountType: 'percentage', discountRate: 0, discountAmount: 0, taxType: '', taxRate: 0, hsnSac: '' });
const taxTypeOptions = ['GST', 'CGST', 'IGST', 'SGST', 'VAT', 'Custom Tax'].map(name => ({ id: name, name }));
const productTaxTypes = item => String(item?.taxType || '').split(/\s*\+\s*/).map(type => type.trim().toLowerCase()).filter(Boolean);
const standardTaxRates = [0, 5, 12, 18, 28];
const splitTaxRates = [0, 2.5, 6, 9, 14];
const discountTypeOptions = [{ id: 'percentage', name: '%' }, { id: 'fixed', name: 'Fixed amount' }];
const SERVICE_PLAN_ORDER = ['Weekly', 'Monthly', 'Quarterly', 'HalfYearly', 'Yearly'];
const formatBillingCycleLabel = cycle => (cycle === 'HalfYearly' ? 'Half-Yearly' : cycle);

function getAvailableServicePlans(product) {
  if (!product || String(product.type || '').toLowerCase() !== 'service') return [];
  const plans = [];
  const rawPlans = Array.isArray(product.pricingPlans)
    ? product.pricingPlans
    : (Array.isArray(product.PricingPlans) ? product.PricingPlans : []);
  if (rawPlans.length > 0) {
    for (const p of rawPlans) {
      const cycle = p.billingCycle || p.BillingCycle || '';
      const price = Number(p.price ?? p.Price ?? 0);
      const status = String(p.status ?? p.Status ?? 'Active').toLowerCase();
      if (cycle && status === 'active' && Number.isFinite(price) && price > 0) {
        plans.push({
          id: p.id ?? p.Id ?? null,
          billingCycle: cycle,
          price,
          currencyCode: p.currencyCode || p.CurrencyCode || product.currency || 'INR',
          taxCategory: p.taxCategory || p.TaxCategory || product.taxCategory,
        });
      }
    }
  } else {
    const fallbackMap = [
      ['Weekly', product.weeklyPrice],
      ['Monthly', product.monthlyPrice],
      ['Quarterly', product.quarterlyPrice],
      ['HalfYearly', product.halfYearlyPrice],
      ['Yearly', product.yearlyPrice],
    ];
    for (const [cycle, val] of fallbackMap) {
      const price = Number(val);
      if (val !== '' && val != null && Number.isFinite(price) && price > 0) {
        plans.push({
          id: null,
          billingCycle: cycle,
          price,
          currencyCode: product.currency || 'INR',
          taxCategory: product.taxCategory,
        });
      }
    }
  }
  return plans.sort((a, b) => {
    const idxA = SERVICE_PLAN_ORDER.indexOf(a.billingCycle);
    const idxB = SERVICE_PLAN_ORDER.indexOf(b.billingCycle);
    return (idxA === -1 ? 99 : idxA) - (idxB === -1 ? 99 : idxB);
  });
}
export function quotationChargeSelection(configuredCharges, namePreset) {
  if (namePreset === 'custom') return { namePreset, name: '', amount: '0', type: 'fixed' };
  const config = configuredCharges.find(charge => String(charge.id) === String(namePreset))
    || configuredCharges.find(charge => charge.name.trim().toLocaleLowerCase() === String(namePreset).trim().toLocaleLowerCase());
  return {
    namePreset: config?.name || namePreset,
    name: config?.name || namePreset,
    amount: config?.value ?? '0',
    type: config?.calculationType?.toLowerCase() === 'percentage' ? 'percentage' : 'fixed',
    configuredChargeId: config?.id,
    configuredChargeCode: config?.code,
    ...(config?.minInvoiceAmount != null ? { minInvoiceAmount: config.minInvoiceAmount } : {}),
    ...(config?.maxChargeAmount != null ? { maxChargeAmount: config.maxChargeAmount } : {}),
  };
}
export function quotationDiscountSelection(configuredDiscounts = [], ruleId) {
  if (ruleId === 'custom' || !ruleId) return { rulePreset: ruleId === 'custom' ? 'custom' : '', configuredDiscountRuleId: undefined };
  const rule = configuredDiscounts.find(candidate => String(candidate.id) === String(ruleId));
  if (!rule) return { rulePreset: '', configuredDiscountRuleId: undefined };
  const isPct = String(rule.type || '').toLowerCase() === 'percentage' || rule.type === 1;
  const rawVal = Number(rule.value ?? 0);
  const capped = !isPct && rule.maxDiscountAmount != null ? Math.min(rawVal, Number(rule.maxDiscountAmount)) : rawVal;
  return {
    rulePreset: String(rule.id),
    configuredDiscountRuleId: rule.id,
    discountType: isPct ? 'percentage' : 'fixed',
    discountValue: String(Math.max(0, capped)),
  };
}
export function newQuotation() { const date = new Date().toISOString().slice(0, 10); const until = new Date(); until.setDate(until.getDate() + 30); return { customerId: '', currencyCode: '', quotationDate: date, validUntil: until.toISOString().slice(0, 10), reference: '', items: [emptyItem()], invoiceDiscount: { type: 'percentage', value: 0 }, charges: [], notes: 'Thank you for your business.', termsAndConditions: 'Goods once sold are subject to store policy.\nPlease check quantity and products before leaving the store.\nGST is applicable as per product category.\nKeep this invoice for returns and warranty claims.\nNo exchange or refund on opened products.' }; }
export function buildInitialQuotationDraft(initial, products = []) {
  const defaults = newQuotation();
  const extraDiscounts = [];
  const items = (initial?.items || defaults.items).map((rawItem, index) => {
    const qty = Number.isFinite(Number(rawItem.quantity)) ? Math.trunc(Number(rawItem.quantity)) : rawItem.quantity;
    const item = { ...rawItem, quantity: qty };
    if (!item.productId) return item;

    const product = products.find(p => String(p.id) === String(item.productId));
    const catalogAllowed = product?.discountAllowed === true || product?.DiscountAllowed === true;
    const rawCatalogRate = product?.discountPercentage ?? product?.discountPercent ?? product?.DiscountPercentage ?? product?.DiscountPercent;
    const catalogRate = catalogAllowed && Number.isFinite(Number(rawCatalogRate)) ? Math.max(0, Number(rawCatalogRate)) : 0;
    const savedRate = Number(item.discountRate || 0);
    const savedAmount = Number(item.discountAmount || 0);

    if (item.discountType === 'fixed') {
      const fixedTotal = savedAmount > 0 ? savedAmount : savedRate;
      if (fixedTotal > 0) {
        const gross = Math.max(0, Number(item.quantity || 0)) * Math.max(0, Number(item.unitPrice || 0));
        const catalogFixed = Math.round(Math.min(gross, (gross * catalogRate) / 100) * 100) / 100;
        const extraFixed = Math.round((fixedTotal - catalogFixed) * 100) / 100;
        if (extraFixed > 0.01) {
          extraDiscounts.push({
            id: `discount-restored-${item.id ?? index}`,
            itemId: String(item.id),
            discountType: 'fixed',
            discountValue: String(extraFixed),
          });
          return {
            ...item,
            discountType: 'percentage',
            discountRate: catalogRate,
            discountAmount: 0,
            discountAllowed: catalogRate > 0,
          };
        }
        if (Math.abs(extraFixed) <= 0.01 && catalogRate > 0) {
          return {
            ...item,
            discountType: 'percentage',
            discountRate: catalogRate,
            discountAmount: 0,
            discountAllowed: true,
          };
        }
        return {
          ...item,
          discountType: 'fixed',
          discountRate: fixedTotal,
          discountAmount: fixedTotal,
          discountAllowed: true,
        };
      }
    }

    return {
      ...item,
      discountAllowed: Boolean(item.discountAllowed || savedRate > 0 || savedAmount > 0),
    };
  });

  return {
    form: {
      ...defaults,
      ...initial,
      customerId: initial?.customerId || initial?.customer?.id || '',
      currencyCode: initial?.currencyCode || initial?.currency || initial?.customer?.currency || '',
      items,
    },
    extraDiscounts,
  };
}

export function QuotationForm({ initial, customers = [], products = [], configuredCharges = [], configuredTaxes = [], configuredDiscounts = [], discountConfiguration = null, onSave, onCancel, onBack, onNotice, readOnly = false }) {
  const draftKey = `quotation:${initial?.id || (initial?.purchaseRequestId ? `pr-${initial.purchaseRequestId}` : 'new')}`;
  const draft = useFormDraft(draftKey);
  const cancel = () => { draft.clear(); onCancel?.(); };
  const initialDraft = useMemo(() => buildInitialQuotationDraft(initial, products), [initial, products]);
  const [form, setForm] = useDraftState(draftKey, 'form', () => initialDraft.form); const [errors, setErrors] = useState({});
  const [itemsActionsOpen, setItemsActionsOpen] = useState(false);
  const itemsActionsRef = useRef(null);
  useExclusiveDropdown(itemsActionsOpen, setItemsActionsOpen);
  const [taxRows, setTaxRows] = useDraftState(draftKey, 'taxRows', []);
  const [discountRows, setDiscountRows] = useDraftState(draftKey, 'discountRows', () => initialDraft.extraDiscounts);
  const hasSelectedProducts = form.items.some(item => Boolean(String(item.productId ?? '').trim()));
  const canUseItemActions = !readOnly && hasSelectedProducts;
  useEffect(() => { if (!canUseItemActions) setItemsActionsOpen(false); }, [canUseItemActions]);
  const resolvedCharges = useMemo(() => (form.charges || []).map(charge => {
    const match = configuredCharges.find(option => String(option.id) === String(charge.configuredChargeId))
      || configuredCharges.find(option => option.name.trim().toLocaleLowerCase() === String(charge.name || '').trim().toLocaleLowerCase());
    return match
      ? { ...charge, minInvoiceAmount: charge.minInvoiceAmount ?? match.minInvoiceAmount, maxChargeAmount: charge.maxChargeAmount ?? match.maxChargeAmount }
      : charge;
  }), [form.charges, configuredCharges]);
  const selectedCustomer = customers.find(customer => String(customer.id) === String(form.customerId));
  const [baseCurrency, setBaseCurrency] = useState(initial?.baseCurrencyCode || 'INR');
  const [exchangeRate, setExchangeRate] = useState(Number(initial?.exchangeRate || 1));
  const [rateInfo, setRateInfo] = useState({ provider: initial?.exchangeRateProvider || null, timestamp: initial?.exchangeRateTimestamp || null });
  const [rateError, setRateError] = useState('');
  const [rateLoading, setRateLoading] = useState(false);
  const customerSelectionSeq = useRef(0);
  const selectedCurrency = form.currencyCode || '';
  const activeCurrency = selectedCurrency || baseCurrency || 'INR';
  const activeSymbol = typeof currencySymbol === 'function' ? currencySymbol(activeCurrency) : (activeCurrency === 'USD' ? '$' : activeCurrency === 'EUR' ? '€' : activeCurrency === 'GBP' ? '£' : '₹');
  const currencyPickerOptions = Array.isArray(CURRENCY_OPTIONS) ? CURRENCY_OPTIONS : [{ value: 'INR', label: 'INR (₹)', searchText: 'INR India Rupee' }];
  const isForeignCurrency = Boolean(selectedCurrency) && activeCurrency !== baseCurrency;

  useEffect(() => {
    let active = true;
    currencyService.getCompanySettings()
      .then(cfg => {
        if (!active) return;
        const resolvedBase = cfg?.baseCurrencyCode || 'INR';
        setBaseCurrency(resolvedBase);
        if (!initial?.id && initial?.purchaseRequestId && form.currencyCode && form.currencyCode !== resolvedBase) {
          resolveFxRate(form.currencyCode, resolvedBase);
        }
      })
      .catch(() => {});
    return () => { active = false; };
  }, []);

  const resolveFxRate = async (targetCode, baseCodeOverride = null, selectionSeq = null) => {
    const target = String(targetCode || 'INR').trim().toUpperCase();
    const effectiveBase = String(baseCodeOverride || baseCurrency || 'INR').trim().toUpperCase();
    if (target === effectiveBase) {
      setExchangeRate(1);
      setRateInfo({ provider: 'Identity', timestamp: new Date().toISOString() });
      setRateError('');
      return;
    }
    setRateLoading(true);
    setRateError('');
    try {
      const fx = await currencyService.getExchangeRate(effectiveBase, target);
      if (selectionSeq !== null && customerSelectionSeq.current !== selectionSeq) return;
      if (!fx?.rate || Number(fx.rate) <= 0) {
        throw new Error(`Exchange rate unavailable for ${effectiveBase} -> ${target}.`);
      }
      setExchangeRate(Number(fx.rate));
      setRateInfo({ provider: fx.provider, timestamp: fx.lastUpdatedAtUtc });
    } catch (err) {
      if (selectionSeq !== null && customerSelectionSeq.current !== selectionSeq) return;
      setRateError(err?.response?.data?.message || err?.message || `Live exchange rate for ${effectiveBase} -> ${target} is unavailable.`);
    } finally {
      if (selectionSeq === null || customerSelectionSeq.current === selectionSeq) {
        setRateLoading(false);
      }
    }
  };

  const handleCustomerChange = async (customerId) => {
    const requestSeq = ++customerSelectionSeq.current;
    if (!customerId) {
      patch({ customerId: '', currencyCode: '' });
      setExchangeRate(1);
      setRateInfo({ provider: null, timestamp: null });
      setRateError('');
      setRateLoading(false);
      setErrors(prev => ({ ...prev, customerId: 'Select a valid customer from the search results.' }));
      return;
    }
    patch({ customerId });
    setErrors(prev => { const next = { ...prev }; delete next.customerId; return next; });
    try {
      const custCurrency = await currencyService.getCustomerCurrency(customerId);
      if (customerSelectionSeq.current !== requestSeq) return;
      const preferred = custCurrency?.preferredCurrencyCode || baseCurrency;
      const compBase = custCurrency?.companyBaseCurrencyCode || baseCurrency;
      setBaseCurrency(compBase);
      patch({ currencyCode: preferred });
      if (preferred === compBase) {
        setExchangeRate(1);
        setRateError('');
      } else if (custCurrency?.currentExchangeRate > 0) {
        setExchangeRate(Number(custCurrency.currentExchangeRate));
        setRateInfo({ provider: custCurrency.exchangeRateProvider, timestamp: custCurrency.exchangeRateTimestamp });
        setRateError('');
      } else {
        await resolveFxRate(preferred, compBase, requestSeq);
      }
    } catch {
      if (customerSelectionSeq.current !== requestSeq) return;
      const cust = customers.find(c => String(c.id) === String(customerId));
      const fallback = cust?.currency || baseCurrency;
      patch({ currencyCode: fallback });
      await resolveFxRate(fallback, null, requestSeq);
    }
  };

  const taxAdjustedItems = useMemo(() => applyAdditionalTaxes(form.items, taxRows), [form.items, taxRows]); const totals = useMemo(() => quotationTotals(taxAdjustedItems, form.invoiceDiscount, resolvedCharges, [], discountRows), [taxAdjustedItems, form.invoiceDiscount, resolvedCharges, discountRows]);
  const taxBreakdown = useMemo(
    () => computeQuotationTaxBreakdown(form.items, taxRows, form.invoiceDiscount, discountRows),
    [form.items, taxRows, form.invoiceDiscount, discountRows],
  );
  const fxRateValue = isForeignCurrency ? Number(exchangeRate || 0) : 1;
  const convertedTotals = useMemo(() => {
    if (!isForeignCurrency || !(fxRateValue > 0)) return totals;
    const subtotal = convertMoneyValue(totals.subtotal, fxRateValue, activeCurrency);
    const discountAmount = convertMoneyValue(totals.discountAmount, fxRateValue, activeCurrency);
    const taxAmount = convertMoneyValue(totals.taxAmount, fxRateValue, activeCurrency);
    const chargesAmount = convertMoneyValue(totals.chargesAmount, fxRateValue, activeCurrency);
    const taxableAmount = Math.max(0, subtotal - discountAmount);
    return {
      ...totals,
      subtotal,
      discountAmount,
      taxableAmount,
      taxAmount,
      chargesAmount,
      totalAmount: Math.max(0, subtotal - discountAmount + taxAmount + chargesAmount),
    };
  }, [totals, isForeignCurrency, fxRateValue, activeCurrency]);
  const convertedTaxBreakdown = useMemo(
    () => taxBreakdown.map(entry => ({
      ...entry,
      convertedAmount: isForeignCurrency && fxRateValue > 0
        ? convertMoneyValue(entry.amount, fxRateValue, activeCurrency)
        : entry.amount,
    })),
    [taxBreakdown, isForeignCurrency, fxRateValue, activeCurrency],
  );
  const patch = data => setForm(current => (typeof data === 'function' ? data(current) : { ...current, ...data }));
  useEffect(() => {
    if (!itemsActionsOpen) return undefined;
    const closeWhenAnotherControlOpens = event => {
      if (!itemsActionsRef.current?.contains(event.target)) setItemsActionsOpen(false);
    };
    const closeOnEscape = event => {
      if (event.key === 'Escape') setItemsActionsOpen(false);
    };
    document.addEventListener('pointerdown', closeWhenAnotherControlOpens);
    document.addEventListener('keydown', closeOnEscape);
    return () => {
      document.removeEventListener('pointerdown', closeWhenAnotherControlOpens);
      document.removeEventListener('keydown', closeOnEscape);
    };
  }, [itemsActionsOpen]);
  const patchItem = (index, data) => {
    setForm(current => ({
      ...current,
      items: current.items.map((item, i) => i === index ? { ...item, ...data } : item),
    }));
    setErrors(current => {
      const next = { ...current };
      delete next[`item-${index}`];
      return next;
    });
  };
  const addTax = () => {
    if (!canUseItemActions) return;
    const itemId = [...taxRows].reverse().find(row => row.itemId)?.itemId || '';
    const product = form.items.find(item => String(item.id) === String(itemId));
    const nextType = itemId
      ? taxTypeOptions.find(option => !productTaxTypes(product).includes(option.id.toLowerCase()) && !taxRows.some(row => String(row.itemId) === String(itemId) && row.taxType === option.id))?.id || ''
      : 'GST';
    if (itemId && !nextType) {
      onNotice?.('All tax types are already added for this product.');
      return;
    }
    setTaxRows(rows => [...rows, { id: `tax-${Date.now()}-${Math.random()}`, itemId, taxType: nextType, taxRate: '', customTax: false }]);
  };
  const removeTaxRow = rowId => setTaxRows(rows => rows.filter(item => item.id !== rowId));
  const updateTaxRow = (rowId, data) => {
    const row = taxRows.find(item => item.id === rowId);
    if (!row) return;
    const next = { ...row, ...data };
    const product = form.items.find(item => String(item.id) === String(next.itemId));
    const duplicateTax = next.itemId && next.taxType && (
      productTaxTypes(product).includes(next.taxType.toLowerCase()) ||
      taxRows.some(item => item.id !== rowId && String(item.itemId) === String(next.itemId) && item.taxType === next.taxType)
    );
    if (duplicateTax && data.itemId !== undefined && data.taxType === undefined) {
      const availableType = taxTypeOptions.find(option => !productTaxTypes(product).includes(option.id.toLowerCase()) && !taxRows.some(item => item.id !== rowId && String(item.itemId) === String(next.itemId) && item.taxType === option.id));
      if (!availableType) {
        onNotice?.('All tax types are already added for this product.');
        return;
      }
      next.taxType = availableType.id;
      next.taxRate = '';
      next.customTax = false;
      onNotice?.(`${next.taxType} selected because ${row.taxType} is already added for this product.`);
    } else if (duplicateTax) {
      onNotice?.(`${next.taxType} is already added for this product.`);
      return;
    }
    if (data.taxType !== undefined) {
      next.taxRate = data.taxType === row.taxType ? row.taxRate : '';
      next.customTax = false;
    }
    setTaxRows(rows => rows.map(item => item.id === rowId ? next : item));
  };
  const itemTaxLabel = item => {
    if (!item.productId) return '';
    const baseTax = `${item.taxType || 'GST'} ${Number(item.taxRate) || 0}%`;
    const additionalTaxes = taxRows
      .filter(tax => String(tax.itemId) === String(item.id) && tax.taxType && tax.taxRate !== '')
      .map(tax => `${tax.taxType} ${Number(tax.taxRate) || 0}%`);
    return [baseTax, ...additionalTaxes].join(' + ');
  };
  const addDiscount = () => { if (!canUseItemActions) return; setDiscountRows(rows => [...rows, { id: `discount-${Date.now()}-${Math.random()}`, itemId: '', discountType: 'percentage', discountValue: '0' }]); };
  const handleAddTax = () => { if (!canUseItemActions) return; addTax(); setItemsActionsOpen(false); onNotice?.('Tax row added.'); };
  const handleAddDiscount = () => { if (!canUseItemActions) return; addDiscount(); setItemsActionsOpen(false); onNotice?.('Discount row added.'); };
  const handleAddItem = () => { if (readOnly) return; patch({ items: [...form.items, emptyItem()] }); setItemsActionsOpen(false); onNotice?.('Quotation item added.'); };
  const handleAddCharge = () => { if (!canUseItemActions) return; patch({ charges: [...(form.charges || []), { id: `charge-${Date.now()}`, itemId: '', name: "", type: "fixed", amount: 0 }] }); setItemsActionsOpen(false); onNotice?.('Additional charge added.'); };
  const updateDiscountRow = (rowId, data) => {
    const row = discountRows.find(item => item.id === rowId);
    if (!row) return;
    const next = { ...row, ...data };
    if (data.itemId !== undefined && row.itemId && data.itemId !== row.itemId) next.discountValue = '0';
    setDiscountRows(rows => rows.map(item => item.id === rowId ? next : item));
  };
  const removeDiscountRow = rowId => setDiscountRows(rows => rows.filter(item => item.id !== rowId));
  const chooseProduct = (index, productId) => {
    const product = products.find(item => String(item.id) === String(productId));
    if (!product) return patchItem(index, { productId, quantity: productId ? 1 : 0 });
    const discountAllowed = product.discountAllowed === true || product.DiscountAllowed === true;
    const configuredDiscount = product.discountPercentage ?? product.discountPercent ?? product.DiscountPercentage ?? product.DiscountPercent;
    const discountRate = discountAllowed && Number.isFinite(Number(configuredDiscount)) ? Math.max(0, Number(configuredDiscount)) : 0;
    const isServiceItem = String(product.type || '').toLowerCase() === 'service';
    const availablePlans = isServiceItem ? getAvailableServicePlans(product) : [];
    const defaultPlan = isServiceItem ? (availablePlans[0] || null) : null;
    const servicePlanPatch = isServiceItem
      ? {
          billingCycle: defaultPlan ? defaultPlan.billingCycle : 'Custom',
          servicePlanId: defaultPlan?.id ?? null,
          customDurationDays: defaultPlan ? '' : 30,
          unitPrice: defaultPlan ? Number(defaultPlan.price) : Number(product.price || 0),
        }
      : {
          billingCycle: '',
          servicePlanId: null,
          customDurationDays: '',
        };
    patchItem(index, {
      productId,
      productName: product.name,
      productType: product.type || 'Product',
      description: product.description,
      quantity: 1,
      unitPrice: product.price,
      discountType: 'percentage',
      discountRate,
      discountAmount: 0,
      discountAllowed: discountAllowed && discountRate > 0,
      taxType: product.taxCategory || 'GST',
      taxRate: product.taxRate,
      hsnSac: product.hsnSac || product.hsnSacCode || '',
      ...servicePlanPatch,
    });
  };
  const selectServicePlan = (index, product, nextCycle) => {
    if (nextCycle === 'Custom') {
      const currentItem = form.items[index] || {};
      return patchItem(index, {
        billingCycle: 'Custom',
        servicePlanId: null,
        customDurationDays: currentItem.customDurationDays || 30,
        unitPrice: currentItem.billingCycle === 'Custom' ? currentItem.unitPrice : (Number(currentItem.unitPrice) || 0),
      });
    }
    const availablePlans = getAvailableServicePlans(product);
    const matchedPlan = availablePlans.find(plan => plan.billingCycle === nextCycle);
    if (!matchedPlan) return undefined;
    return patchItem(index, {
      billingCycle: matchedPlan.billingCycle,
      servicePlanId: matchedPlan.id ?? null,
      customDurationDays: '',
      unitPrice: Number(matchedPlan.price),
    });
  };
  const itemHsnSac = item => {
    if (!item.productId) return '';
    if (item.hsnSac || item.hsnsac) return item.hsnSac || item.hsnsac;
    const product = products.find(candidate => String(candidate.id) === String(item.productId));
    return product?.hsnSac || product?.hsnSacCode || '';
  };
  const itemDiscountLabel = item => {
    if (!item.productId) return '';
    const hasDiscount = item.discountAllowed || Number(item.discountRate) > 0 || Number(item.discountAmount) > 0;
    if (!hasDiscount) return 'N/A';
    if (item.discountType === 'fixed') {
      const amount = Number(item.discountAmount || item.discountRate || 0);
      return amount > 0 ? currency(amount) : 'N/A';
    }
    const rate = Number(item.discountRate || 0);
    return rate > 0 ? `${rate}%` : 'N/A';
  };
  const previewDiscountedItems = useMemo(() => applyAdditionalDiscounts(form.items, discountRows), [form.items, discountRows]);
  const itemProductName = item => { const product = products.find(candidate => String(candidate.id) === String(item.productId)); return product?.name || product?.productName || item.productName || item.name || item.description || `Product ${form.items.indexOf(item) + 1}`; };
  const itemProductLabel = item => { const product = products.find(candidate => String(candidate.id) === String(item.productId)); const name = itemProductName(item); return product?.code ? `${name} (${product.code})` : name; };
  const itemProductSearchText = item => { const product = products.find(candidate => String(candidate.id) === String(item.productId)); return `${itemProductLabel(item)} ${product?.description || item.description || ''} ${product?.hsnSac || item.hsnSac || ''}`; };
  const productLabel = product => `${product.name || product.productName || 'Product'}${product.code ? ` (${product.code})` : ''}`;
  const draftErrors = validateQuotation(form, customers);
  const canSaveDraft = !readOnly && typeof onSave === 'function' && Object.keys(draftErrors).length === 0;
  const draftHint = Object.values(draftErrors)[0] || 'Ready to save as a draft.';
  const save = () => { if (readOnly) return; const next = validateQuotation(form, customers); setErrors(next); if (Object.keys(next).length === 0 && typeof onSave === 'function') onSave({ ...form, items: applyAdditionalTaxes(applyAdditionalDiscounts(form.items, discountRows), taxRows), charges: form.charges || [], customer: selectedCustomer, ...totals }); };
  return <main className="quotation-page quotation-form-page"><header className="quotation-header"><div className="quote-form-header-content"><div className="quote-form-header-meta"><span className="quote-eyebrow">QUOTATION WORKSPACE</span><button className="quote-back-link workspace-back-button" type="button" onClick={onBack || onCancel}><ArrowBack /> Back to quotations</button></div><h1>{initial?.id ? `Edit ${initial.quoteNumber}` : 'Create Quotation'}</h1><p>{readOnly ? 'This quotation is read-only because of its current status.' : 'Create a customer-ready quotation with instant preview calculations.'}</p></div></header>

    <div className="quote-form-card">{Object.entries(errors).filter(([key]) => ['reference','notes','termsAndConditions','discount'].includes(key)).map(([key,message]) => <p className="quote-error" key={key}>{message}</p>)}<div className="quote-form-layout"><div className="quote-form-main">
      <section className="quote-card quote-customer-card"><h2>Customer information</h2><div className="quote-fields two"><label><span>Customer <span className="quote-required" aria-hidden="true">*</span></span><SearchablePicker ariaLabel="Customer" required disabled={readOnly} value={form.customerId} onChange={handleCustomerChange} items={customers} getLabel={customer => `${customer.name} · ${customer.code}`} getSearchText={customer => `${customer.name} ${customer.code} ${customer.email} ${customer.mobile}`} placeholder="Search name, code, email or mobile" error={errors.customerId} />{errors.customerId && <small className="quote-error">{errors.customerId}</small>}</label><label><span>Quotation Currency</span><SearchablePicker ariaLabel="Quotation Currency" disabled={readOnly} value={selectedCurrency} onChange={async nextCurrency => { const code = nextCurrency ? String(nextCurrency).toUpperCase() : ''; patch({ currencyCode: code }); if (code) { await resolveFxRate(code); } else { setExchangeRate(1); setRateInfo({ provider: null, timestamp: null }); setRateError(''); } }} items={currencyPickerOptions.map(o => ({ id: o.value, name: o.label, searchText: o.searchText }))} getLabel={o => o.name} getSearchText={o => o.searchText || o.name} placeholder="Select currency" />{selectedCurrency && <small className="quote-field-guidance">{isForeignCurrency ? (rateLoading ? 'Fetching live exchange rate...' : `1 ${baseCurrency} = ${fxRateValue.toFixed(6)} ${activeCurrency}${rateInfo.provider ? ` (${rateInfo.provider})` : ''}`) : `Company base currency (${baseCurrency})`}</small>}{rateError && <small className="quote-error" role="alert">{rateError}</small>}</label></div>{selectedCustomer && <div className="quote-customer-preview"><strong>{selectedCustomer.name} <span>{selectedCustomer.code}</span></strong><span>{selectedCustomer.email} · {selectedCustomer.mobile}</span><span><b>Preferred Currency:</b> {selectedCustomer.currency || baseCurrency}</span><span><b>Billing:</b> {selectedCustomer.billingAddress}</span><span><b>Shipping:</b> {selectedCustomer.shippingAddress}</span><span><b>Tax:</b> {selectedCustomer.taxInfo}</span></div>}</section>
      <section className="quote-card quote-details-card"><h2>Quotation details</h2><div className="quote-fields three"><label>Quote number<input value={initial?.quoteNumber || 'Auto-generated on save'} readOnly /></label><label><span>Quotation date <span className="quote-required" aria-hidden="true">*</span></span><ThemedDatePicker required label="Quotation date" disabled={readOnly} value={form.quotationDate} onChange={quotationDate => { patch({ quotationDate }); if (quotationDate && form.validUntil && form.validUntil < quotationDate) { setErrors(prev => ({ ...prev, validUntil: 'Valid Until date must be greater than or equal to the Quotation Date.' })); } else { setErrors(prev => { const next = { ...prev }; delete next.quotationDate; if (prev.validUntil === 'Valid Until date must be greater than or equal to the Quotation Date.') { delete next.validUntil; } return next; }); } }} />{errors.quotationDate && <small className="quote-error">{errors.quotationDate}</small>}</label><label><span>Valid until <span className="quote-required" aria-hidden="true">*</span></span><ThemedDatePicker required label="Valid until" disabled={readOnly} min={form.quotationDate} value={form.validUntil} onChange={validUntil => { patch({ validUntil }); if (form.quotationDate && validUntil && validUntil < form.quotationDate) { setErrors(prev => ({ ...prev, validUntil: 'Valid Until date must be greater than or equal to the Quotation Date.' })); } else { setErrors(prev => { const next = { ...prev }; if (prev.validUntil === 'Valid Until date must be greater than or equal to the Quotation Date.') { delete next.validUntil; } return next; }); } }} />{(errors.validUntil || (form.quotationDate && form.validUntil && form.validUntil < form.quotationDate ? 'Valid Until date must be greater than or equal to the Quotation Date.' : '')) && <small className="quote-error">{errors.validUntil || 'Valid Until date must be greater than or equal to the Quotation Date.'}</small>}</label><label>Reference (Optional)<input disabled={readOnly} placeholder="REF-PO-2026-001" value={form.reference} onChange={event => patch({ reference: event.target.value })} /></label></div></section>
      <section className="quote-card">
        <div className="quote-section-heading"><div><h2>Line items</h2><p id="quotation-items-actions-help">{hasSelectedProducts ? "Review quantities, rates and taxes for your items." : "Select a product or service to enable tax, discount and charge actions."}</p></div>{!readOnly && <div className="quote-items-actions" ref={itemsActionsRef}><button type="button" className="quote-btn primary quote-add-item-button" onClick={handleAddItem}><Add /> Add item</button><strong>Actions</strong><button type="button" className="quote-items-actions-trigger ibms-row-actions-trigger" aria-label="Items actions" aria-haspopup="menu" aria-describedby="quotation-items-actions-help" disabled={!canUseItemActions} aria-expanded={canUseItemActions && itemsActionsOpen} onClick={() => { if (canUseItemActions) setItemsActionsOpen(open => !open); }}><MoreVert /></button>{canUseItemActions && itemsActionsOpen && <div className="quote-items-actions-menu ibms-row-actions-menu" role="menu" aria-label="Items actions"><button type="button" role="menuitem" onClick={handleAddTax}><Add /> Add tax</button><button type="button" role="menuitem" onClick={handleAddDiscount}><Add /> Add discount</button><button type="button" role="menuitem" onClick={handleAddCharge}><Add /> Add charge</button></div>}</div>}</div>
        {errors.items && <p className="quote-error">{errors.items}</p>}
        <div className="quote-table-wrap ibms-table-frame"><table className="quote-items-table">
          <thead><tr><th>Product / Service <span className="quote-required" aria-hidden="true">*</span></th><th>Description</th><th>HSN/SAC</th><th>Qty</th><th>Unit Price</th><th>Discount (%)</th><th>Tax</th><th className="quote-item-total-heading">Total</th><th>Remove</th></tr></thead>
          <tbody>{form.items.map((item, index) => {
            const calc = lineTotals(previewDiscountedItems[index] || item);
            const matchedCatalogProduct = products.find(candidate => String(candidate.id) === String(item.productId));
            const isServiceRow = String(matchedCatalogProduct?.type || item.productType || '').toLowerCase() === 'service' || Boolean(item.billingCycle);
            const availablePlans = getAvailableServicePlans(matchedCatalogProduct);
            const selectedPlanLabel = item.billingCycle === 'Custom'
              ? `Custom · ${item.customDurationDays || 30} days`
              : (formatBillingCycleLabel(item.billingCycle || availablePlans[0]?.billingCycle || 'Service plan'));
            return <tr key={item.id}>
              <td>
                <SearchablePicker className="quote-product-picker" ariaLabel="Product or service" required disabled={readOnly} value={item.productId} onChange={productId => chooseProduct(index, productId)} items={products} getLabel={productLabel} getSearchText={product => `${productLabel(product)} ${product.description || ''} ${product.hsnSac || ''}`} placeholder="Select product" showSearchIcon={false} showDropdownIcon showMenuSearch menuSearchOnly />
                {isServiceRow && item.productId && (
                  readOnly
                    ? <div className="quote-service-plan-summary"><span>Plan</span><strong>{selectedPlanLabel}</strong></div>
                    : <details className="quote-service-plan-details">
                      <summary><span>{selectedPlanLabel}</span><small>Edit plan</small></summary>
                      <div className="quote-service-plan-editor">
                        {availablePlans.length > 0 && <select
                          className="quote-service-plan-select"
                          aria-label={`Billing plan for item ${index + 1}`}
                          value={item.billingCycle || availablePlans[0].billingCycle}
                          onChange={event => selectServicePlan(index, matchedCatalogProduct, event.target.value)}
                        >
                          {availablePlans.map(plan => (
                            <option key={plan.billingCycle} value={plan.billingCycle}>
                              {`${formatBillingCycleLabel(plan.billingCycle)} (${currency(plan.price, plan.currencyCode)})`}
                            </option>
                          ))}
                          <option value="Custom">Custom</option>
                        </select>}
                        {item.billingCycle === 'Custom' && (
                          <div className="quote-service-custom-inputs">
                            <label>Duration (days)<input
                              type="number"
                              min="1"
                              step="1"
                              aria-label={`Custom duration in days for item ${index + 1}`}
                              value={item.customDurationDays ?? ''}
                              onChange={event => patchItem(index, { customDurationDays: event.target.value })}
                            /></label>
                            <label>Price<input
                              type="number"
                              min="0"
                              step="0.01"
                              aria-label={`Custom price for item ${index + 1}`}
                              value={item.unitPrice ?? ''}
                              onChange={event => patchItem(index, { unitPrice: event.target.value })}
                            /></label>
                          </div>
                        )}
                      </div>
                    </details>
                )}
                {errors[`item-${index}`] && <small className="quote-error">{errors[`item-${index}`]}</small>}
              </td>
              <td className="quote-item-description"><input type="text" readOnly value={item.productId ? item.description || '' : ''} placeholder={item.productId ? "No description" : "From product"} title="Description comes from the selected product." aria-describedby="quotation-item-entry-help" aria-label="Product description" /></td>
              <td className="quote-item-hsn"><input type="text" readOnly value={itemHsnSac(item)} placeholder={item.productId ? 'N/A' : 'Auto-filled'} title="HSN/SAC comes from the selected product." aria-describedby="quotation-item-entry-help" aria-label="HSN/SAC" tabIndex={-1} /></td>
              <td><input className="quote-item-quantity" aria-label={`Quantity for item ${index + 1}`} min="0" step="1" type="number" placeholder="Qty" title="Enter a whole-number quantity." aria-describedby="quotation-item-entry-help" disabled={readOnly} value={item.quantity} onChange={event => patchItem(index, { quantity: event.target.value })} /></td>
              <td><div className="quote-item-price-field"><span aria-hidden="true">₹</span><input className="quote-item-unit-price" min="0" type="number" step="0.01" readOnly placeholder="Auto-filled" title="Unit price comes from the selected product." aria-describedby="quotation-item-entry-help" value={item.productId ? item.unitPrice : ''} aria-label="Unit price" /></div></td>
              <td className="quote-item-discount"><input aria-label="Product discount" placeholder="Auto-filled" title="Discount comes from the selected product configuration." aria-describedby="quotation-item-entry-help" readOnly value={itemDiscountLabel(item)} /></td>
              <td><input className="quote-item-tax" aria-label="Product tax" placeholder="Auto-filled" title="Tax comes from the selected product configuration." aria-describedby="quotation-item-entry-help" readOnly value={itemTaxLabel(item)} /></td>
              <td className="quote-item-total"><strong>{currency(isForeignCurrency && fxRateValue > 0 ? convertMoneyValue(calc.total, fxRateValue, activeCurrency) : calc.total, activeCurrency)}</strong>{isForeignCurrency && <small style={{ display: 'block', color: '#64748b' }}>({currency(calc.total, baseCurrency)})</small>}</td>
              <td className="quote-item-remove">{!readOnly && <button className="quote-icon-btn" aria-label="Remove item" onClick={() => patch({ items: form.items.filter((_, i) => i !== index) })}><DeleteOutline /></button>}</td>
            </tr>;
          })}</tbody>
        </table></div>
        <p className="quote-item-field-help" id="quotation-item-entry-help">Select a product to fill its description, HSN/SAC, unit price, discount and tax. Quantity starts at 1 when a product is selected and can be changed.</p>
      </section>
      {taxRows.length > 0 && <section className="quote-card quote-charges"><h2>Tax</h2>{taxRows.map(row => { const eligibleItems = form.items.filter(item => item.productId && (!taxRows.some(other => other.id !== row.id && String(other.itemId) === String(item.id) && other.taxType === row.taxType) || String(row.itemId) === String(item.id))); const rowProduct = form.items.find(item => String(item.id) === String(row.itemId)); const rowTaxOptions = taxTypeOptions.filter(option => option.id === row.taxType || !row.itemId || (!productTaxTypes(rowProduct).includes(option.id.toLowerCase()) && !taxRows.some(other => other.id !== row.id && String(other.itemId) === String(row.itemId) && other.taxType === option.id))); const fallbackRates = row.taxType === 'CGST' || row.taxType === 'SGST' ? splitTaxRates : standardTaxRates; const configuredRates = [...new Set(configuredTaxes.filter(t => String(t.type || t.taxType || '').toLowerCase() === String(row.taxType || '').toLowerCase()).map(t => Number(t.rate)).filter(n => Number.isFinite(n)))].sort((a, b) => a - b); const rates = configuredRates.length > 0 ? configuredRates : fallbackRates; const customRateOption = '__custom-tax-rate__'; const rateOptions = [{ value: '', label: 'Select rate' }, ...rates.map(rate => ({ value: String(rate), label: `${rate}%` })), { value: customRateOption, label: 'Customize tax' }]; return <div className="quote-charge-row quote-tax-row" key={row.id}><SearchablePicker className="quote-charge-product-picker" ariaLabel="Tax product" showSearchIcon={false} showDropdownIcon disabled={readOnly} value={row.itemId} onChange={itemId => updateTaxRow(row.id, { itemId })} items={eligibleItems} getLabel={itemProductLabel} getSearchText={itemProductSearchText} placeholder="Select product" /><SearchablePicker className="quote-charge-tax-type-picker" ariaLabel="Tax type" showSearchIcon={false} showDropdownIcon disabled={readOnly} value={row.taxType} onChange={taxType => updateTaxRow(row.id, { taxType })} items={rowTaxOptions} getLabel={option => option.name} getSearchText={option => option.name} placeholder="Select tax type" />{row.customTax ? <div className="quote-charge-amount quote-charge-tax-custom-wrap"><span aria-hidden="true">%</span><input className="quote-charge-tax-custom-rate" aria-label="Custom tax rate" type="number" min="0" max="100" step="0.01" placeholder="Rate" value={row.taxRate} disabled={readOnly} onChange={event => updateTaxRow(row.id, { taxRate: event.target.value })} /></div> : <ThemedSelect className="quote-charge-tax-rate-picker" label="Tax rate" disabled={readOnly || !row.taxType} value={row.taxRate} onChange={taxRate => taxRate === customRateOption ? updateTaxRow(row.id, { customTax: true, taxRate: '' }) : updateTaxRow(row.id, { taxRate, customTax: false })} options={rateOptions} />}{!readOnly && <button type="button" className="quote-icon-btn quote-tax-delete" aria-label="Remove tax" onClick={() => removeTaxRow(row.id)}><DeleteOutline /></button>}</div>; })}</section>}
      {form.charges?.length > 0 && <section className="quote-card quote-charges"><h2>Additional charges</h2>{form.charges.map((charge, index) => { const selectedConfig = configuredCharges.find(option => String(option.id) === String(charge.configuredChargeId)) || configuredCharges.find(option => option.name.trim().toLocaleLowerCase() === String(charge.name).trim().toLocaleLowerCase()); const selectedName = charge.namePreset ?? (selectedConfig ? selectedConfig.name : charge.name ? 'custom' : ''); const chargePickerValue = selectedName === 'custom' ? 'custom' : selectedConfig ? String(selectedConfig.id) : ''; const chargeNameOptions = [...configuredCharges.map(option => ({ id: String(option.id), name: option.name })), { id: 'custom', name: 'Other / custom' }]; const chargeProducts = form.items.filter(item => item.productId); return <div className="quote-charge-row quote-additional-charge-row" key={charge.id || index}><SearchablePicker className="quote-charge-product-picker" ariaLabel="Charge product" showSearchIcon={false} showDropdownIcon disabled={readOnly} value={charge.itemId || ''} onChange={itemId => patch({ charges: form.charges.map((row, i) => i === index ? { ...row, itemId } : row) })} items={chargeProducts} getLabel={itemProductLabel} getSearchText={itemProductSearchText} placeholder="Select product" /><div className="quote-charge-name"><SearchablePicker className="quote-charge-name-picker" showSearchIcon={false} showDropdownIcon disabled={readOnly} value={chargePickerValue} onChange={chargeId => patch({ charges: form.charges.map((row, i) => { if (i !== index) return row; const { minInvoiceAmount: _m, maxChargeAmount: _x, ...rest } = row; return { ...rest, ...quotationChargeSelection(configuredCharges, chargeId) }; }) })} items={chargeNameOptions} getLabel={option => option.name} getSearchText={option => option.name} placeholder="Select charge name" />{selectedName === 'custom' && <input aria-label="Custom charge name" placeholder="Enter charge name" disabled={readOnly} value={charge.name || ''} onChange={event => patch({ charges: form.charges.map((row, i) => i === index ? { ...row, name: event.target.value, type: 'fixed' } : row) })} />}</div><div className={`quote-charge-amount${charge.type === 'percentage' ? ' quote-charge-amount-percentage' : ''}`}><span aria-hidden="true">{charge.type === 'percentage' ? '%' : '₹'}</span><input aria-label="Charge amount" type="number" min="0" step={charge.type === 'percentage' ? '0.01' : '1'} disabled={readOnly} value={typeof charge.amount === 'string' ? charge.amount : Number(charge.amount ?? 0).toFixed(2)} onChange={event => patch({ charges: form.charges.map((row, i) => i === index ? { ...row, amount: event.target.value } : row) })} /></div>{!readOnly && <button className="quote-icon-btn" aria-label="Remove charge" onClick={() => patch({ charges: form.charges.filter((_, i) => i !== index) })}><DeleteOutline /></button>}</div>; })}</section>}
      {discountRows.length > 0 && <section className="quote-card quote-charges"><h2>Discount</h2>{discountConfiguration && (discountConfiguration.status !== 'Active' || discountConfiguration.allowLineLevel === false) && <small className="quote-field-guidance">Line-level discounts are currently disabled in Discount Settings.</small>}{discountRows.map(row => { const eligibleItems = form.items.filter(item => item.productId && (!discountRows.some(other => other.id !== row.id && other.itemId === String(item.id)) || row.itemId === String(item.id))); const isPercentage = row.discountType === 'percentage'; const activeRules = (configuredDiscounts || []).filter(r => r && r.isActive !== false && String(r.status ?? 'Active').toLowerCase() === 'active'); const ruleOptions = [...activeRules.map(rule => ({ id: String(rule.id), name: `${rule.name} (${String(rule.type || '').toLowerCase() === 'percentage' || rule.type === 1 ? `${Number(rule.value ?? 0)}%` : currency(rule.value)})` })), { id: 'custom', name: 'Custom rule' }]; return <div className="quote-charge-row quote-discount-row" key={row.id}><SearchablePicker className="quote-charge-product-picker" ariaLabel="Discount product" showSearchIcon={false} showDropdownIcon value={row.itemId} disabled={readOnly} onChange={itemId => updateDiscountRow(row.id, { itemId })} items={eligibleItems} getLabel={itemProductLabel} getSearchText={itemProductSearchText} placeholder="Select product" />{activeRules.length > 0 && <SearchablePicker className="quote-charge-name-picker" ariaLabel="Discount rule" showSearchIcon={false} showDropdownIcon value={row.rulePreset || (row.configuredDiscountRuleId ? String(row.configuredDiscountRuleId) : '')} disabled={readOnly} onChange={ruleId => updateDiscountRow(row.id, quotationDiscountSelection(activeRules, ruleId))} items={ruleOptions} getLabel={option => option.name} getSearchText={option => option.name} placeholder="Rule (optional)" />}<SearchablePicker className="quote-charge-discount-type-picker" ariaLabel="Discount type" showSearchIcon={false} showDropdownIcon value={row.discountType} disabled={readOnly} onChange={discountType => updateDiscountRow(row.id, { discountType })} items={discountTypeOptions} getLabel={option => option.name} getSearchText={option => option.name} placeholder="Discount type" /><div className={`quote-charge-amount${isPercentage ? ' quote-charge-amount-percentage' : ''}`}><span aria-hidden="true">{isPercentage ? '%' : '₹'}</span><input aria-label={isPercentage ? 'Discount percentage' : 'Discount amount'} type="number" min="0" step={isPercentage ? '1' : '0.01'} value={row.discountValue} disabled={readOnly} onChange={event => updateDiscountRow(row.id, { discountValue: event.target.value, rulePreset: 'custom', configuredDiscountRuleId: undefined })} /></div>{row.itemId && <output className="quote-charge-calculated" aria-label="Applied discount amount">{currency(Math.min(lineTotals(form.items.find(item => String(item.id) === String(row.itemId)) || {}).taxable, isPercentage ? lineTotals(form.items.find(item => String(item.id) === String(row.itemId)) || {}).taxable * Math.max(0, Number(row.discountValue) || 0) / 100 : Math.max(0, Number(row.discountValue) || 0)))}</output>}{!readOnly && <button type="button" className="quote-icon-btn quote-tax-delete" aria-label="Remove discount" onClick={() => removeDiscountRow(row.id)}><DeleteOutline /></button>}</div>; })}</section>}
      <section className="quote-card quote-notes-card"><h2>Notes & terms</h2><div className="quote-fields two"><label>Notes<textarea disabled={readOnly} value={form.notes} onChange={event => patch({ notes: event.target.value })} /></label><label>Terms & Conditions<textarea disabled={readOnly} value={form.termsAndConditions} onChange={event => patch({ termsAndConditions: event.target.value })} /></label></div></section>
      <section className="quote-card quote-summary quote-summary-inline quote-summary-card"><h2>Quotation summary ({activeCurrency})</h2>{isForeignCurrency && <p className="quote-field-guidance" style={{ marginTop: 0 }}>Exchange Rate: 1 {baseCurrency} = {fxRateValue.toFixed(6)} {activeCurrency}</p>}<div className="quote-summary-rows">{[['Subtotal', convertedTotals.subtotal, totals.subtotal],['Discount', convertedTotals.discountAmount, totals.discountAmount],['Taxable Amount', convertedTotals.taxableAmount, totals.taxableAmount],...(convertedTaxBreakdown.length > 0 ? convertedTaxBreakdown.map(entry => [entry.label, entry.convertedAmount, entry.amount]) : [['Tax', convertedTotals.taxAmount, totals.taxAmount]]),['Charges', convertedTotals.chargesAmount, totals.chargesAmount]].map(([label,convVal,origVal]) => <div key={label}><span>{label}</span><strong>{currency(convVal, activeCurrency)}{isForeignCurrency && <small style={{ marginLeft: 6, color: '#64748b', fontWeight: 400 }}>({currency(origVal, baseCurrency)})</small>}</strong></div>)}<div className="quote-grand-total"><span>Grand Total ({activeCurrency})</span><strong>{currency(convertedTotals.totalAmount, activeCurrency)}{isForeignCurrency && <small style={{ marginLeft: 6, color: '#64748b', fontWeight: 400 }}>({currency(totals.totalAmount, baseCurrency)})</small>}</strong></div></div></section>
    </div></div><div className="quote-footer-actions">{!readOnly && <p className="quote-draft-hint" id="quotation-draft-hint" role="status">{draftHint}</p>}<div className="quote-footer-buttons"><button className="quote-btn secondary" onClick={cancel}>Cancel</button>{!readOnly && <button type="button" className="quote-btn primary" disabled={!canSaveDraft} aria-describedby="quotation-draft-hint" onClick={save}>Save Draft</button>}</div></div></div></main>;
}
