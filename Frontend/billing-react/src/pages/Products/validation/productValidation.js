import * as yup from 'yup';
import { CURRENCY_CODES } from '../../../utils/currencies.js';

const CODE_REGEX = /^[A-Za-z0-9_-]{2,64}$/;
const HSN_SAC_REGEX = /^[0-9]{4,8}$/;
export const PRODUCT_NAME_REGEX = /^[a-zA-Z0-9\s.,\-_/()'+]+$/;
export const CONSECUTIVE_SYMBOLS_REGEX = /[.,\-_/()'+]{2,}/;

export function normalizeProductTax(value) {
  const text = String(value ?? '').trim();
  const rate = text.match(/^(?:GST\s*)?(-?\d+(?:\.\d+)?)\s*%?$/i);
  return rate ? `GST ${rate[1]}%` : text;
}

export const PRODUCT_TYPES = ['Product', 'Service'];
export const CURRENCIES = CURRENCY_CODES;
export const TAX_CATEGORIES = ['Not Applicable', 'GST 5%', 'GST 12%', 'GST 18%', 'GST 28%', 'Other'];
export const STANDARD_UNITS = ['Piece', 'Set', 'Others'];
export const SERVICE_BILLING_CYCLES = [
  { key: 'weeklyPrice', cycle: 'Weekly', label: 'Weekly Price' },
  { key: 'monthlyPrice', cycle: 'Monthly', label: 'Monthly Price' },
  { key: 'quarterlyPrice', cycle: 'Quarterly', label: 'Quarterly Price' },
  { key: 'halfYearlyPrice', cycle: 'HalfYearly', label: 'Half-Yearly Price' },
  { key: 'yearlyPrice', cycle: 'Yearly', label: 'Yearly Price' },
];

const optionalNonNegativePriceSchema = (label) => yup
  .number()
  .transform((value, original) => (original === '' || original == null ? null : value))
  .nullable()
  .typeError(`${label} must be a valid number`)
  .min(0, `${label} cannot be negative`)
  .max(999999999.99, `${label} must not exceed 999999999.99`);

export const productValidationSchema = yup.object({
  // 1. Product Information
  productCode: yup
    .string()
    .trim()
    .transform((value) => value === '' ? undefined : value)
    .optional()
    .min(2, 'Product code must be at least 2 characters')
    .max(64, 'Product code must not exceed 64 characters')
    .matches(CODE_REGEX, 'Product code must contain only letters, numbers, hyphens, and underscores'),

  name: yup
    .string()
    .trim()
    .required('Product name is required')
    .min(2, 'Product name must be at least 2 characters')
    .max(256, 'Product name must not exceed 256 characters')
    .matches(
      PRODUCT_NAME_REGEX,
      "Product name can only contain letters, numbers, spaces, and standard characters (- _ . / ( ) ' +)"
    )
    .test(
      'no-consecutive-symbols',
      'Product name cannot contain consecutive special characters',
      value => !CONSECUTIVE_SYMBOLS_REGEX.test(value || '')
    )
    .test(
      'has-alphanumeric',
      'Product name must contain letters or numbers',
      value => /[a-zA-Z0-9]/.test(value || '')
    ),

  type: yup
    .string()
    .transform(value => value === '' ? undefined : value)
    .required('Please select a product type.')
    .oneOf(PRODUCT_TYPES, 'Select a valid product type'),

  categoryId: yup
    .string()
    .trim()
    .required('Category is required')
    .matches(/^[1-9][0-9]*$/, 'Select a valid category'),

  description: yup
    .string()
    .trim()
    .max(1000, 'Description must not exceed 1000 characters')
    .nullable()
    .transform((curr, orig) => (orig === '' ? null : curr)),

  // 2. Pricing & Tax
  unit: yup
    .string()
    .trim()
    .when('type', {
      is: 'Service',
      then: schema => schema
        .transform((value) => (value === '' || value == null ? 'Service' : value))
        .max(32, 'Unit must not exceed 32 characters')
        .default('Service'),
      otherwise: schema => schema
        .required('Unit is required')
        .max(32, 'Unit must not exceed 32 characters')
        .default('Piece'),
    }),

  customUnit: yup.string().when(['type', 'unit'], {
    is: (type, unit) => type !== 'Service' && unit === 'Others',
    then: schema => schema.trim().required('Please enter a custom unit of measurement.')
      .max(32, 'Unit must not exceed 32 characters'),
    otherwise: schema => schema.strip(),
  }),

  price: yup
    .number()
    .when('type', {
      is: 'Service',
      then: schema => schema
        .transform((value, original) => (original === '' || original == null ? 0 : value))
        .typeError('Price must be a valid number')
        .min(0, 'Price cannot be negative')
        .max(999999999.99, 'Price must not exceed 999999999.99')
        .default(0),
      otherwise: schema => schema
        .typeError('Price must be a valid number')
        .required('Price is required')
        .min(0, 'Price cannot be negative')
        .max(999999999.99, 'Price must not exceed 999999999.99'),
    }),

  weeklyPrice: optionalNonNegativePriceSchema('Weekly price'),
  monthlyPrice: optionalNonNegativePriceSchema('Monthly price'),
  quarterlyPrice: optionalNonNegativePriceSchema('Quarterly price'),
  halfYearlyPrice: optionalNonNegativePriceSchema('Half-yearly price'),
  yearlyPrice: optionalNonNegativePriceSchema('Yearly price'),

  currency: yup
    .string()
    .required('Select a currency')
    .matches(/^[A-Z]{3}$/, 'Select a valid currency code')
    .test('supported-currency', 'Select a valid currency', function (value) {
      return CURRENCIES.includes(value) || value === this.options.context?.existingCurrency;
    })
    .default('INR'),

  taxCategory: yup
    .string()
    .transform(normalizeProductTax)
    .trim()
    .required('Select or enter a tax category')
    .max(64, 'Tax category must not exceed 64 characters')
    .notOneOf(['Other'], 'Enter your custom tax category in this field')
    .test('tax-percentage', 'Tax percentage must be between 0 and 100%', value => {
      if (!value?.includes('%')) return true;
      const percentages = [...value.matchAll(/(-?\d+(?:\.\d+)?)\s*%/g)];
      return percentages.length > 0 && percentages.every(match => Number(match[1]) >= 0 && Number(match[1]) <= 100);
    })
    .default('Not Applicable'),

  customTaxPercentage: yup.mixed().strip(),

  hsnSac: yup
    .string()
    .when('type', {
      is: 'Product',
      then: schema => schema.matches(/^[0-9]{8}$/, { message: 'HSN code must contain exactly 8 digits.', excludeEmptyString: true }),
      otherwise: schema => schema.when('type', {
        is: 'Service',
        then: serviceSchema => serviceSchema.matches(/^[0-9]{6}$/, { message: 'SAC code must contain exactly 6 digits.', excludeEmptyString: true }),
        // Preserve the existing rule for the other supported product type.
        otherwise: otherSchema => otherSchema.trim().max(16, 'HSN/SAC must not exceed 16 characters')
          .matches(HSN_SAC_REGEX, { message: 'HSN/SAC must be 4 to 8 digits', excludeEmptyString: true }),
      }),
    })
    .nullable()
    .transform((curr, orig) => (orig === '' ? null : curr)),

  discountPercentage: yup.number().when('discountAllowed', {
    is: true,
    then: schema => schema
      .transform((value, original) => typeof original === 'string' && original.trim() === '' ? undefined : value)
      .typeError('Discount must be a valid number')
      .required('Discount is required (enter 0 for no discount)')
      .min(0, 'Discount must be between 0 and 100%')
      .max(100, 'Discount must be between 0 and 100%'),
    otherwise: schema => schema.transform(() => 0).default(0),
  }),

  // 3. Settings
  discountAllowed: yup
    .boolean()
    .default(false),

  status: yup
    .string()
    .oneOf(['Active', 'Inactive'], 'Select a valid status')
    .default('Active'),

  imageUrl: yup
    .string()
    .trim()
    .max(1000, 'Image URL must not exceed 1000 characters')
    .nullable()
    .transform((curr, orig) => (orig === '' ? null : curr)),

  isVisibleToCustomers: yup
    .boolean()
    .default(true),

  isSubscriptionEnabled: yup
    .boolean()
    .default(false),

  externalApplicationId: yup
    .string()
    .nullable()
    .optional(),
});

export const DEFAULT_PRODUCT_VALUES = {
  productCode: '',
  name: '',
  type: '',
  categoryId: '',
  description: '',
  unit: 'Piece',
  customUnit: '',
  price: '',
  weeklyPrice: '',
  monthlyPrice: '',
  quarterlyPrice: '',
  halfYearlyPrice: '',
  yearlyPrice: '',
  currency: 'INR',
  taxCategory: 'Not Applicable',
  hsnSac: '',
  discountPercentage: '',
  discountAllowed: false,
  status: 'Active',
  imageUrl: '',
  isVisibleToCustomers: true,
  isSubscriptionEnabled: false,
  externalApplicationId: '',
};

export function resolveProductUnit({ unit, customUnit }) {
  return (unit === 'Others' ? customUnit : unit)?.trim();
}

export function resolveProductTax({ taxCategory }) {
  return normalizeProductTax(taxCategory);
}

export function getProductTaxValues(taxCategory) {
  return { taxCategory: normalizeProductTax(taxCategory) || 'Not Applicable' };
}
