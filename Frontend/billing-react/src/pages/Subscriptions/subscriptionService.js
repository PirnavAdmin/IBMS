import { apiClient } from '../../../../billing-api-client/apiClient.js';

export const subscriptionService = {
  async getSubscriptions(params = {}) {
    return apiClient.get('/api/v1/subscriptions', { params });
  },

  async getSummary(expiringWithinDays = 7) {
    return apiClient.get('/api/v1/subscriptions/summary', { params: { expiringWithinDays } });
  },

  async getById(id) {
    return apiClient.get(`/api/v1/subscriptions/${id}`);
  },

  async createSubscription(payload) {
    return apiClient.post('/api/v1/subscriptions', payload);
  },

  async renewSubscription(id, payload) {
    return apiClient.post(`/api/v1/subscriptions/${id}/renew`, payload);
  },

  async activateSubscription(id, reason) {
    return apiClient.post(`/api/v1/subscriptions/${id}/activate`, { reason });
  },

  async suspendSubscription(id, reason) {
    return apiClient.post(`/api/v1/subscriptions/${id}/suspend`, { reason });
  },

  async cancelSubscription(id, reason) {
    return apiClient.post(`/api/v1/subscriptions/${id}/cancel`, { reason });
  },

  async confirmActivation(id, payload = { success: true }) {
    return apiClient.post(`/api/v1/subscriptions/${id}/confirm-activation`, payload);
  },

  async confirmDeactivation(id, payload = { success: true }) {
    return apiClient.post(`/api/v1/subscriptions/${id}/confirm-deactivation`, payload);
  },

  async getRenewalDetailsByToken(token) {
    return apiClient.get(`/api/v1/subscriptions/renew-token/${encodeURIComponent(token)}`);
  },

  async createRenewalInvoiceByToken(token, payload) {
    return apiClient.post(`/api/v1/subscriptions/renew-token/${encodeURIComponent(token)}`, payload);
  },

  async getReminderSettings() {
    return apiClient.get('/api/v1/subscriptions/reminder-settings');
  },

  async updateReminderSettings(payload) {
    return apiClient.put('/api/v1/subscriptions/reminder-settings', payload);
  },

  async getTriggerEvents(params = {}) {
    return apiClient.get('/api/v1/subscriptions/triggers', { params });
  },

  async retryTriggerEvent(triggerEventId) {
    return apiClient.post(`/api/v1/subscriptions/triggers/${triggerEventId}/retry`);
  },

  async runLifecycleNow() {
    return apiClient.post('/api/v1/subscriptions/run-lifecycle');
  },

  async getCustomers() {
    return apiClient.get('/api/v1/customers', { params: { pageNumber: 1, pageSize: 100 } });
  },

  async getProducts() {
    return apiClient.get('/api/v1/products', { params: { type: 'Service', status: 'Active', pageNumber: 1, pageSize: 100 } });
  },
};
