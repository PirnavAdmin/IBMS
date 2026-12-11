const BILLING_CURRENCY_STORAGE_KEY = 'ibms.billingCurrency';

export const getBillingCurrencyPreference = (fallback = '') => {
  try {
    const value = window.sessionStorage.getItem(BILLING_CURRENCY_STORAGE_KEY)?.trim().toUpperCase();
    return value || fallback;
  } catch {
    return fallback;
  }
};

export const setBillingCurrencyPreference = (currency) => {
  const value = String(currency || '').trim().toUpperCase();
  if (!value) return;
  try {
    window.sessionStorage.setItem(BILLING_CURRENCY_STORAGE_KEY, value);
  } catch {
    // The route query still carries the currency when session storage is unavailable.
  }
};
