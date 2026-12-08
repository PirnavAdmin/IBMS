import { apiClient } from 'billing-api-client';
import {
  getCurrencyDecimals,
  roundForCurrency,
  convertCurrencyPreview,
  getSafeCurrencySymbol,
  formatCurrencyValue,
} from '../utils/currencyHelpers.js';

export {
  getCurrencyDecimals,
  roundForCurrency,
  convertCurrencyPreview,
  getSafeCurrencySymbol,
  formatCurrencyValue,
};

function unwrap(response) {
  if (response?.success === false || response?.isSuccess === false) {
    throw new Error(response?.message || 'Request failed.');
  }
  return response && Object.hasOwn(response, 'data') ? response.data : response;
}

export const currencyService = {
  getSupportedCurrencies: async () => unwrap(await apiClient.get('/api/v1/currencies')),
  getCompanySettings: async () => unwrap(await apiClient.get('/api/v1/settings/currency')),
  updateCompanyBaseCurrency: async (baseCurrencyCode) =>
    unwrap(await apiClient.put('/api/v1/settings/currency', { baseCurrencyCode })),
  getExchangeRates: async (baseCurrency = null) =>
    unwrap(await apiClient.get('/api/v1/currencies/rates', baseCurrency ? { params: { baseCurrency } } : undefined)),
  getExchangeRate: async (fromCurrency, toCurrency, forceRefresh = false) =>
    unwrap(await apiClient.get('/api/v1/currencies/rate', { params: { fromCurrency, toCurrency, forceRefresh } })),
  refreshExchangeRates: async (payload = {}) =>
    unwrap(await apiClient.post('/api/v1/currencies/rates/refresh', payload)),
  convertAmount: async (payload) =>
    unwrap(await apiClient.post('/api/v1/currencies/convert', payload)),
  getCustomerCurrency: async (customerId) =>
    unwrap(await apiClient.get(`/api/v1/customers/${customerId}/currency`)),
  getQuotationCurrencyDetails: async (id) =>
    unwrap(await apiClient.get(`/api/v1/quotations/${id}/currency-details`)),
  getInvoiceCurrencyDetails: async (id) =>
    unwrap(await apiClient.get(`/api/v1/invoices/${id}/currency-details`)),
};

export default currencyService;
