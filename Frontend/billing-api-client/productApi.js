import { apiClient } from './apiClient.js';
import { API_ENDPOINTS } from './endpoints.js';
import { productRequestError } from './productError.js';

const ensureSuccess = (response) => {
  if (response?.success === false || response?.isSuccess === false) {
    throw Object.assign(new Error('Product request failed.'), { response: { status: 400, data: response } });
  }
  return response?.data ?? response;
};

export const productApi = {
  getProducts: async (params = {}) => {
    try {
      const response = await apiClient.get(API_ENDPOINTS.PRODUCTS.BASE, { params });
      return ensureSuccess(response);
    } catch (err) {
      throw productRequestError(err, 'Failed to load products.');
    }
  },

  getCustomerCatalog: async (params = {}) => {
    try {
      const response = await apiClient.get(API_ENDPOINTS.PRODUCTS.CUSTOMER_CATALOG, { params });
      return ensureSuccess(response);
    } catch (err) {
      throw productRequestError(err, 'Failed to load catalog.');
    }
  },

  uploadImage: async (file) => {
    try {
      const formData = new FormData();
      formData.append('file', file);
      const response = await apiClient.post(API_ENDPOINTS.PRODUCTS.UPLOAD_IMAGE, formData, {
        headers: { 'Content-Type': 'multipart/form-data' },
      });
      return ensureSuccess(response);
    } catch (err) {
      throw productRequestError(err, 'Failed to upload product image.');
    }
  },

  getProductById: async (id) => {
    try {
      const endpoint = API_ENDPOINTS.PRODUCTS.BY_ID(encodeURIComponent(id));
      const response = await apiClient.get(endpoint);
      const product = ensureSuccess(response);
      if (!product) {
        throw Object.assign(new Error('Product not found.'), { code: 'NOT_FOUND', status: 404 });
      }
      return product;
    } catch (err) {
      throw productRequestError(err, `Failed to load product with ID ${id}.`);
    }
  },

  createProduct: async (data) => {
    try {
      const response = await apiClient.post(API_ENDPOINTS.PRODUCTS.BASE, data);
      return ensureSuccess(response);
    } catch (err) {
      throw productRequestError(err, 'Failed to create product.');
    }
  },

  updateProduct: async (id, data) => {
    try {
      const endpoint = API_ENDPOINTS.PRODUCTS.BY_ID(encodeURIComponent(id));
      const response = await apiClient.put(endpoint, data);
      return ensureSuccess(response);
    } catch (err) {
      throw productRequestError(err, 'Failed to update product.');
    }
  },

  getNextProductCode: async () => {
    try {
      const response = await apiClient.get(API_ENDPOINTS.PRODUCTS.NEXT_CODE);
      return ensureSuccess(response);
    } catch (err) {
      throw productRequestError(err, 'Failed to generate next product code.');
    }
  },
};

export default productApi;
