import { apiClient } from './apiClient.js';
import { API_ENDPOINTS } from './endpoints.js';

function unwrapResponse(response) {
  if (response?.success === false || response?.isSuccess === false) {
    const err = new Error(response.message || 'Purchase request failed.');
    err.response = { status: 400, data: response };
    throw err;
  }
  return response && Object.hasOwn(response, 'data') ? response.data : response;
}

export const purchaseRequestApi = {
  // Customer Portal
  createRequest: async (payload) => {
    const res = await apiClient.post(API_ENDPOINTS.PURCHASE_REQUESTS.BASE, payload);
    return unwrapResponse(res);
  },

  getMyRequests: async (params = {}) => {
    const res = await apiClient.get(API_ENDPOINTS.PURCHASE_REQUESTS.MY, { params });
    return unwrapResponse(res);
  },

  getMyRequestById: async (id) => {
    const res = await apiClient.get(API_ENDPOINTS.PURCHASE_REQUESTS.MY_BY_ID(encodeURIComponent(id)));
    return unwrapResponse(res);
  },

  cancelMyRequest: async (id) => {
    const res = await apiClient.post(API_ENDPOINTS.PURCHASE_REQUESTS.CANCEL(encodeURIComponent(id)));
    return unwrapResponse(res);
  },

  // Tenant Portal
  getTenantRequests: async (params = {}) => {
    const res = await apiClient.get(API_ENDPOINTS.PURCHASE_REQUESTS.BASE, { params });
    return unwrapResponse(res);
  },

  getPendingCount: async () => {
    const res = await apiClient.get(API_ENDPOINTS.PURCHASE_REQUESTS.PENDING_COUNT);
    return Number(unwrapResponse(res) ?? 0);
  },

  getTenantRequestById: async (id) => {
    const res = await apiClient.get(API_ENDPOINTS.PURCHASE_REQUESTS.BY_ID(encodeURIComponent(id)));
    return unwrapResponse(res);
  },

  markUnderReview: async (id) => {
    const res = await apiClient.post(API_ENDPOINTS.PURCHASE_REQUESTS.UNDER_REVIEW(encodeURIComponent(id)));
    return unwrapResponse(res);
  },

  rejectRequest: async (id, reason) => {
    const res = await apiClient.post(API_ENDPOINTS.PURCHASE_REQUESTS.REJECT(encodeURIComponent(id)), { reason });
    return unwrapResponse(res);
  },

  getQuotationPrefill: async (id) => {
    const res = await apiClient.get(API_ENDPOINTS.PURCHASE_REQUESTS.QUOTATION_PREFILL(encodeURIComponent(id)));
    return unwrapResponse(res);
  },
};

export default purchaseRequestApi;
