import React, { useEffect, useState } from 'react';
import { useForm, Controller } from 'react-hook-form';
import { yupResolver } from '@hookform/resolvers/yup';
import { useQuery } from '@tanstack/react-query';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import Collapse from '@mui/material/Collapse';
import Switch from '@mui/material/Switch';
import useMediaQuery from '@mui/material/useMediaQuery';
import Inventory2Outlined from '@mui/icons-material/Inventory2Outlined';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import TuneOutlined from '@mui/icons-material/TuneOutlined';
import ArrowBack from '@mui/icons-material/ArrowBack';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import {
  productValidationSchema,
  DEFAULT_PRODUCT_VALUES,
  PRODUCT_TYPES,
  TAX_CATEGORIES,
  STANDARD_UNITS,
  resolveProductUnit,
  resolveProductTax,
  getProductTaxValues,
} from '../validation/productValidation';
import '../styles/product-form.css';
import { useCategories } from '../services/categoryService';
import { productService } from '../services/productService';
import { taxService, toProductTaxCategoryOptions } from '../../../services/taxService';
import { phase5Api } from '../../Settings/services/phase5Api';
import { ProductSelectField } from './ProductSelect';
import { ProductEditableSelect } from './ProductEditableSelect';
import { getCurrencyOptions, filterCurrencyOption, getCurrencySymbol } from '../../../utils/currencies.js';
import { useReactHookFormDraft } from '../../../context/FormDraftContext';


export const getProductInitialValues = (values) => {
  if (!values) return DEFAULT_PRODUCT_VALUES;
  return {
    productCode: values.productCode || '',
    name: values.name || '',
    description: values.description || '',
    type: values.type || 'Product',
    categoryId: values.categoryId == null ? '' : String(values.categoryId),
    unit: values.unit && !STANDARD_UNITS.includes(values.unit) ? 'Others' : values.unit || 'Piece',
    customUnit: values.unit && !STANDARD_UNITS.includes(values.unit) ? values.unit : '',
    price: values.price !== undefined && values.price !== null ? values.price : '',
    currency: values.currency || 'INR',
    ...getProductTaxValues(values.taxCategory),
    hsnSac: values.hsnSac ?? values.hsnSacCode ?? '',
    discountPercentage: values.discountPercentage !== undefined && values.discountPercentage !== null && values.discountPercentage !== ''
      ? values.discountPercentage
      : (values.discountPercent !== undefined && values.discountPercent !== null && values.discountPercent !== ''
        ? values.discountPercent
        : (values.DiscountPercent !== undefined && values.DiscountPercent !== null && values.DiscountPercent !== ''
          ? values.DiscountPercent
          : '')),
    discountAllowed: values.discountAllowed !== undefined && values.discountAllowed !== null ? Boolean(values.discountAllowed) : false,
    status: values.status || 'Active',
  };
};

export function ProductForm({
  initialValues = null,
  onSubmit,
  isSubmitting = false,
  submitError = '',
  onCancel,
  mode = 'create',
}) {
  const reduceMotion = useMediaQuery('(prefers-reduced-motion: reduce)');
  const [loadingNextCode, setLoadingNextCode] = useState(mode === 'create' && !initialValues?.productCode);
  const [codeError, setCodeError] = useState('');
  const [codeRevision, setCodeRevision] = useState(0);
  const categoriesQuery = useCategories();
  const categories = categoriesQuery.data || [];
  const taxesQuery = useQuery({ queryKey: ['tax-settings'], queryFn: () => taxService.list(), retry: false });
  const taxCategoryOptions = toProductTaxCategoryOptions(taxesQuery.data, TAX_CATEGORIES);
  const discountConfigQuery = useQuery({
    queryKey: ['discount-settings'],
    queryFn: () => phase5Api.getDiscountConfiguration(),
    retry: false,
    staleTime: 0,
  });
  const discountRulesQuery = useQuery({
    queryKey: ['discount-rules'],
    queryFn: () => phase5Api.getDiscountRules(1, 100).then((res) => (Array.isArray(res?.items) ? res.items : [])),
    retry: false,
    staleTime: 0,
  });
  const discountConfig = discountConfigQuery.data || null;
  const activeProductDiscountRules = (discountRulesQuery.data || []).filter((rule) => {
    const isActive = rule && rule.isActive !== false && String(rule.status || 'Active').toLowerCase() === 'active';
    const isPct = String(rule?.type || '').toLowerCase() === 'percentage' || rule?.type === 1;
    const val = Number(rule?.value);
    return isActive && isPct && Number.isFinite(val) && val >= 0 && val <= 100;
  });


  const {
    register,
    handleSubmit,
    control,
    watch,
    reset,
    setValue,
    setError,
    trigger,
    formState: { errors },
  } = useForm({
    resolver: yupResolver(productValidationSchema),
    context: { existingCurrency: initialValues?.currency },
    defaultValues: getProductInitialValues(initialValues),
    mode: 'onTouched',
  });

  const draft = useReactHookFormDraft(`product:${initialValues?.id || 'new'}`, { reset, watch }, getProductInitialValues(initialValues));

  // Auto-fetch next sequential product code for create mode
  useEffect(() => {
    let isMounted = true;
    if (mode === 'create' && !initialValues?.productCode) {
      setLoadingNextCode(true);
      setCodeError('');
      productService
        .getNextProductCode()
        .then((code) => {
          if (typeof code !== 'string' || !code.trim()) throw new Error('The backend did not return a product code. Please retry.');
          if (isMounted) {
            setValue('productCode', code, { shouldValidate: true });
          }
        })
        .catch((err) => {
          if (isMounted) setCodeError(err.message || 'Unable to generate the product code. Please retry.');
        })
        .finally(() => {
          if (isMounted) setLoadingNextCode(false);
        });
    }
    return () => {
      isMounted = false;
    };
  }, [mode, initialValues?.productCode, setValue, codeRevision]);

  const selectedUnit = watch('unit');
  const setupError = Boolean(codeError) || categoriesQuery.isError;
  const setupLoading = loadingNextCode || categoriesQuery.isFetching;
  const retrySetup = () => {
    setCodeRevision(value => value + 1);
    categoriesQuery.refetch();
  };

  const selectedCurrency = watch('currency') || 'INR';
  const currencySymbol = getCurrencySymbol(selectedCurrency);
  const unitPrice = Number(watch('price'));
  const discountAllowed = watch('discountAllowed');
  const customDiscount = watch('discountPercentage');
  const discountPercent = Number(customDiscount);
  const discountError = errors.discountPercentage?.message || '';
  const discountPreview = discountAllowed && customDiscount !== '' && customDiscount != null && Number.isFinite(discountPercent) && discountPercent > 0 && discountPercent <= 100 && !discountError && Number.isFinite(unitPrice) && unitPrice > 0
    ? new Intl.NumberFormat('en-IN', { style: 'currency', currency: selectedCurrency }).format(unitPrice * (1 - discountPercent / 100)) : null;

  const currentCategoryId = initialValues?.categoryId;
  const categoryOptions = categories.filter(category => category.status === 'Active' || (mode === 'edit' && String(category.id) === String(currentCategoryId)));
  if (mode === 'edit' && currentCategoryId != null && !categoryOptions.some(category => String(category.id) === String(currentCategoryId))) {
    categoryOptions.push({ id: currentCategoryId, name: initialValues.category || `Category ${currentCategoryId}`, status: 'Inactive' });
  }

  const handleValidSubmit = (data) => {
    if (isSubmitting || loadingNextCode || codeError || categoriesQuery.isPending || categoriesQuery.isError) return;
    const selected = categoryOptions.find(category => String(category.id) === String(data.categoryId));
    if (!selected || (selected.status !== 'Active' && !(mode === 'edit' && String(selected.id) === String(currentCategoryId)))) {
      setError('categoryId', { message: 'Select an active category.' });
      return;
    }
    const { customUnit, customTaxPercentage, ...fields } = data;
    const payload = {
      ...fields,
      ...(initialValues?.rowVersion != null ? { rowVersion: initialValues.rowVersion } : {}),
      productCode: mode === 'edit' ? initialValues?.productCode : data.productCode,
      name: data.name?.trim(),
      description: data.description?.trim() || '',
      categoryId: Number(data.categoryId),
      category: selected.name,
      unit: resolveProductUnit(data),
      price: Number(data.price) || 0,
      currency: data.currency || 'INR',
      taxCategory: resolveProductTax(data),
      hsnSac: data.hsnSac?.trim() || '',
      discountAllowed: Boolean(data.discountAllowed),
      discountPercentage: data.discountAllowed ? Number(data.discountPercentage) : 0,
      status: data.status || 'Active',
    };
    onSubmit(payload);
  };

  return (
    <div className="product-form-container">
      {categoriesQuery.isPending && !setupError && <Alert severity="info">Loading categories...</Alert>}
      {setupError && <Alert severity="error" action={<Button disabled={setupLoading} onClick={retrySetup}>Retry</Button>}>Unable to load product setup data. Check your connection and try again.</Alert>}
      {!categoriesQuery.isPending && !categoriesQuery.isError && !categoryOptions.length && <Alert severity="info">No active categories are available. Activate or add a category before saving a product.</Alert>}
      {submitError && (
        <div className="product-alert product-alert-error" role="alert">
          <span>⚠️ {submitError}</span>
        </div>
      )}

      <form onSubmit={handleSubmit(handleValidSubmit)} className="product-form-panel" noValidate>
        {/* SECTION 1: Product Information */}
        <div className="product-form-section">
          <div className="product-section-header">
            <span className="product-section-icon" aria-hidden="true">
              <Inventory2Outlined fontSize="small" />
            </span>
            <div>
              <h3 className="product-section-title">Product Information</h3>
              <p className="product-section-subtitle">
                Core identification details for your product or service
              </p>
            </div>
          </div>

          <div className="product-form-grid">
            {/* Product Code */}
            <div className="product-form-field">
              <label htmlFor="productCode" className="product-field-label">
                Product Code
                {mode === 'create' && (
                  <span className="product-field-badge">
                    {loadingNextCode ? 'Generating…' : 'Auto-assigned'}
                  </span>
                )}
              </label>
              <input
                id="productCode"
                type="text"
                readOnly={mode === 'create' || Boolean(initialValues?.productCode)}
                tabIndex={-1}
                placeholder={loadingNextCode ? 'Generating code…' : 'e.g. PRD-8'}
                className={`product-input is-readonly ${errors.productCode ? 'has-error' : ''}`}
                aria-invalid={Boolean(errors.productCode)}
                aria-describedby={errors.productCode ? 'productCode-err' : undefined}
                {...register('productCode')}
              />
              {errors.productCode && (
                <span id="productCode-err" className="product-field-error" role="alert">
                  {errors.productCode.message}
                </span>
              )}
            </div>

            {/* Product Name */}
            <div className="product-form-field">
              <label htmlFor="productName" className="product-field-label">
                Product Name <span className="product-field-required">*</span>
              </label>
              <input
                id="productName"
                type="text"
                placeholder="e.g. Wireless Keyboard"
                className={`product-input ${errors.name ? 'has-error' : ''}`}
                aria-invalid={Boolean(errors.name)}
                aria-describedby={errors.name ? 'productName-err' : undefined}
                {...register('name')}
              />
              {errors.name && (
                <span id="productName-err" className="product-field-error" role="alert">
                  {errors.name.message}
                </span>
              )}
            </div>

            {/* Product Type */}
            <div className="product-form-field">
              <label htmlFor="productType" className="product-field-label">
                Product Type <span className="product-field-required">*</span>
              </label>
              <ProductSelectField control={control} name="type" id="productType" ariaLabel="Product Type"
                error={Boolean(errors.type)} options={[{ value: '', label: 'Select Type' }, ...PRODUCT_TYPES.map(value => ({ value, label: value }))]} onValueChange={() => trigger('hsnSac')} />
              {errors.type && (
                <span className="product-field-error" role="alert">
                  {errors.type.message}
                </span>
              )}
            </div>

            {/* Category */}
            <div className="product-form-field">
              <label htmlFor="productCategory" className="product-field-label">
                Category <span className="product-field-required">*</span>
              </label>
              <ProductSelectField control={control} name="categoryId" id="productCategory" ariaLabel="Category"
                error={Boolean(errors.categoryId)} options={[{ value: '', label: 'Select Category' }, ...categoryOptions.map(cat => ({ value: String(cat.id), label: `${cat.name}${cat.status !== 'Active' ? ' (Inactive)' : ''}`, disabled: cat.status !== 'Active' }))]} disabled={categoriesQuery.isPending || categoriesQuery.isError} aria-describedby={errors.categoryId ? 'productCategory-err' : undefined} />
              {errors.categoryId && (
                <span id="productCategory-err" className="product-field-error" role="alert">
                  {errors.categoryId.message}
                </span>
              )}
            </div>

            {/* Description */}
            <div className="product-form-field product-form-full">
              <label htmlFor="productDescription" className="product-field-label">
                Description
              </label>
              <textarea
                id="productDescription"
                rows={3}
                placeholder="Add product specifications, warranty details, or billing notes..."
                className={`product-textarea ${errors.description ? 'has-error' : ''}`}
                aria-invalid={Boolean(errors.description)}
                aria-describedby={errors.description ? 'productDescription-err' : undefined}
                {...register('description')}
              />
              {errors.description && (
                <span id="productDescription-err" className="product-field-error" role="alert">
                  {errors.description.message}
                </span>
              )}
            </div>
          </div>
        </div>

        {/* SECTION 2: Pricing & Tax */}
        <div className="product-form-section">
          <div className="product-section-header">
            <span className="product-section-icon" aria-hidden="true">
              <ReceiptLongOutlined fontSize="small" />
            </span>
            <div>
              <h3 className="product-section-title">Pricing &amp; Tax</h3>
              <p className="product-section-subtitle">
                Set base pricing, unit of measurement, and GST tax classifications
              </p>
            </div>
          </div>

          <div className="product-form-grid">
            {/* Unit */}
            <div className="product-form-field">
              <label htmlFor="productUnit" className="product-field-label">
                Unit of Measurement <span className="product-field-required">*</span>
              </label>
              <ProductSelectField control={control} name="unit" id="productUnit" ariaLabel="Unit of Measurement"
                error={Boolean(errors.unit)} options={STANDARD_UNITS.map(value => ({ value, label: value }))} />
              {errors.unit && (
                <span className="product-field-error" role="alert">
                  {errors.unit.message}
                </span>
              )}
              {selectedUnit === 'Others' && <>
                <label htmlFor="productCustomUnit" className="product-field-label">
                  Custom Unit of Measurement <span className="product-field-required">*</span>
                </label>
                <input id="productCustomUnit" type="text" required aria-required="true"
                  placeholder="e.g. Box, Pack, Hour, Day, Kg, Meter"
                  className={`product-input ${errors.customUnit ? 'has-error' : ''}`}
                  aria-invalid={Boolean(errors.customUnit)}
                  aria-describedby={errors.customUnit ? 'productCustomUnit-err' : undefined}
                  {...register('customUnit')} />
                {errors.customUnit && <span id="productCustomUnit-err" className="product-field-error" role="alert">{errors.customUnit.message}</span>}
              </>}
            </div>

            {/* Price */}
            <div className="product-form-field">
              <label htmlFor="productPrice" className="product-field-label">
                Unit Price ({currencySymbol}) <span className="product-field-required">*</span>
              </label>
              <div
                className={`product-input-group ${errors.price ? 'has-error' : ''}`}
                style={{ display: 'flex', alignItems: 'center', width: '100%', position: 'relative' }}
                onClick={() => document.getElementById('productPrice')?.focus()}
              >
                <span
                  className="product-input-prefix"
                  style={{
                    position: 'static',
                    display: 'inline-flex',
                    alignItems: 'center',
                    padding: '0 8px 0 14px',
                    flexShrink: 0,
                    whiteSpace: 'nowrap',
                    userSelect: 'none',
                    lineHeight: 1,
                  }}
                >
                  {currencySymbol}
                </span>
                <input
                  id="productPrice"
                  type="number"
                  step="any"
                  min="0"
                  placeholder="0.00"
                  className={`product-input has-prefix ${errors.price ? 'has-error' : ''}`}
                  style={{
                    border: 'none',
                    background: 'transparent',
                    padding: '10px 14px 10px 0',
                    width: '100%',
                    minWidth: 0,
                    flex: '1 1 auto',
                    outline: 'none',
                    boxShadow: 'none',
                  }}
                  aria-invalid={Boolean(errors.price)}
                  aria-describedby={errors.price ? 'productPrice-err' : undefined}
                  {...register('price')}
                />
              </div>
              {errors.price && (
                <span id="productPrice-err" className="product-field-error" role="alert">
                  {errors.price.message}
                </span>
              )}
            </div>

            {/* Currency */}
            <div className="product-form-field">
              <label htmlFor="productCurrency" className="product-field-label">
                Billing Currency
              </label>
              <ProductEditableSelect control={control} name="currency" id="productCurrency" label="Billing Currency" popupTitle="Select Currency"
                options={getCurrencyOptions(selectedCurrency)} filterOption={filterCurrencyOption}
                error={errors.currency} disabled={isSubmitting} placeholder="Search country, currency or code" />
              {errors.currency && <span id="productCurrency-err" className="product-field-error" role="alert">{errors.currency.message}</span>}
            </div>

            {/* Tax Category */}
            <div className="product-form-field">
              <label htmlFor="productTaxCategory" className="product-field-label">
                Tax Category
              </label>
              <ProductEditableSelect control={control} name="taxCategory" id="productTaxCategory" label="Tax Category" editable
                options={taxCategoryOptions.map(value => ({ value, label: value === 'Other' ? 'Other / type custom tax' : value }))}
                error={errors.taxCategory} disabled={isSubmitting} placeholder="Select or type a category, e.g. GST 7.5%" />
              {errors.taxCategory && <span id="productTaxCategory-err" className="product-field-error" role="alert">{errors.taxCategory.message}</span>}
            </div>

            {/* HSN/SAC */}
            <div className="product-form-field">
              <label htmlFor="productHsnSac" className="product-field-label">
                HSN / SAC Code
              </label>
              <input
                id="productHsnSac"
                type="text"
                placeholder="e.g. 84713010 or 998313"
                className={`product-input ${errors.hsnSac ? 'has-error' : ''}`}
                aria-invalid={Boolean(errors.hsnSac)}
                aria-describedby={errors.hsnSac ? 'productHsnSac-err' : undefined}
                {...register('hsnSac')}
              />
              {errors.hsnSac && (
                <span id="productHsnSac-err" className="product-field-error" role="alert">
                  {errors.hsnSac.message}
                </span>
              )}
            </div>
          </div>
        </div>

        {/* SECTION 3: Settings */}
        <div className="product-form-section">
          <div className="product-section-header">
            <span className="product-section-icon" aria-hidden="true">
              <TuneOutlined fontSize="small" />
            </span>
            <div>
              <h3 className="product-section-title">Settings</h3>
              <p className="product-section-subtitle">
                Availability, discounts, and item catalog status
              </p>
            </div>
          </div>

          <div className="product-form-grid">
            {/* Discount Allowed */}
            <div className="product-form-field">
              <div className="product-switch-field">
                <div className="product-switch-info">
                  <label htmlFor="productDiscountAllowed" className="product-switch-title">Discount Allowed</label>
                  <span id="product-discount-description" className="product-switch-desc">
                    Permit discounts on this item during invoice creation
                  </span>
                </div>
                <Controller
                  name="discountAllowed"
                  control={control}
                  render={({ field }) => (
                    <Switch
                      id="productDiscountAllowed"
                      className="product-discount-switch"
                      name={field.name}
                      inputRef={field.ref}
                      onBlur={field.onBlur}
                      disabled={isSubmitting}
                      inputProps={{ 'aria-describedby': 'product-discount-description' }}
                      checked={Boolean(field.value)}
                      onChange={(e) => {
                        field.onChange(e.target.checked);
                        if (!e.target.checked) setValue('discountPercentage', '', { shouldValidate: true, shouldDirty: true });
                      }}
                      color="primary"
                    />
                  )}
                />
              </div>
              <Collapse in={Boolean(discountAllowed)} timeout={reduceMotion ? 0 : 220} unmountOnExit>
              <div className="product-custom-discount">
                {activeProductDiscountRules.length > 0 && (
                  <div style={{ marginBottom: 10 }}>
                    <label htmlFor="productDiscountRule" className="product-field-label">Apply Discount Rule (optional)</label>
                    <select
                      id="productDiscountRule"
                      aria-label="Apply Discount Rule"
                      className="product-input"
                      disabled={isSubmitting}
                      defaultValue=""
                      onChange={(e) => {
                        const selected = activeProductDiscountRules.find((r) => String(r.id) === String(e.target.value));
                        if (selected) {
                          setValue('discountPercentage', String(Number(selected.value)), { shouldValidate: true, shouldDirty: true });
                        }
                      }}
                    >
                      <option value="">Custom percentage (enter manually)</option>
                      {activeProductDiscountRules.map((rule) => (
                        <option key={rule.id} value={String(rule.id)}>
                          {rule.name}{rule.code ? ` (${rule.code})` : ''} — {Number(rule.value)}%
                        </option>
                      ))}
                    </select>
                  </div>
                )}
                <label htmlFor="productCustomDiscount" className="product-field-label">Discount (%) <span className="product-field-required">*</span></label>
                <input id="productCustomDiscount" type="number" min="0" max="100" step="any" inputMode="decimal"
                  className={`product-input ${discountError ? 'has-error' : ''}`} placeholder="e.g. 10"
                  disabled={isSubmitting || !discountAllowed} required aria-required="true" {...register('discountPercentage')}
                  aria-invalid={Boolean(discountError)} aria-describedby="product-discount-note product-discount-feedback" />
                <span id="product-discount-note" className="product-switch-desc">
                  Enter 0 if there is no discount. This percentage is saved with the product.
                  {discountConfig && discountConfig.status === 'Active' && discountConfig.allowLineLevel === false
                    ? ' Line-level discounts are currently disabled in Discount Settings.'
                    : discountConfig && discountConfig.enforceMaximum && discountConfig.maximumType === 'Percentage'
                      ? ` Configured discount limit: ${discountConfig.maximumValue}%.`
                      : ''}
                </span>
                <div id="product-discount-feedback" aria-live="polite">
                  {discountError ? <span className="product-field-error">{discountError}</span>
                    : discountPreview && <span className="product-discount-total"><span className="product-discount-label">Price after discount:</span><span className="product-discount-amount"><strong>{discountPreview}</strong> <span>(before tax)</span></span></span>}
                </div>
              </div>
              </Collapse>
            </div>

            {/* Status */}
            <div className="product-form-field">
              <label htmlFor="productStatus" className="product-field-label">
                Status
              </label>
              <ProductSelectField control={control} name="status" id="productStatus" ariaLabel="Status"
                error={Boolean(errors.status)} options={['Active', 'Inactive'].map(value => ({ value, label: value }))} />
              {errors.status && (
                <span className="product-field-error" role="alert">
                  {errors.status.message}
                </span>
              )}
            </div>
          </div>
        </div>

        {/* Form Action Controls */}
        <div className="product-form-actions">
          <Button
            type="button"
            variant="outlined"
            onClick={() => { draft.clear(); onCancel?.(); }}
            disabled={isSubmitting}
            className="product-btn-cancel"
            startIcon={<ArrowBack />}
          >
            Cancel
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={isSubmitting || loadingNextCode || Boolean(codeError) || categoriesQuery.isPending || categoriesQuery.isError}
            className="product-btn-submit"
            startIcon={
              isSubmitting ? (
                <CircularProgress size={16} color="inherit" />
              ) : (
                <SaveOutlined />
              )
            }
          >
            {isSubmitting
              ? mode === 'edit'
                ? 'Saving Changes...'
                : 'Creating Product...'
              : mode === 'edit'
              ? 'Update Product'
              : 'Save Product'}
          </Button>
        </div>
      </form>
    </div>
  );
}

export default ProductForm;
