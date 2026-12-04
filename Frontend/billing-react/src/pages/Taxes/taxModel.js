export const TAX_TYPES = ['GST', 'CGST', 'SGST', 'IGST', 'VAT', 'Custom Tax'];
export const emptyTax = () => ({ name: '', code: '', type: '', rate: '', calculation: 'Exclusive', priority: '1', effectiveFrom: '', effectiveTo: '', status: 'Active' });

export const TAX_NAME_REGEX = /^[\p{L}\p{M}0-9\s\-_()]+$/u;
export const TAX_CODE_REGEX = /^[a-zA-Z0-9\-_]+$/;

export function validateTaxName(name) {
  const trimmed = String(name ?? '').trim();
  if (!trimmed) {
    return 'Tax name is required.';
  }
  if (trimmed.length < 2) {
    return 'Tax name must be at least 2 characters.';
  }
  if (trimmed.length > 100) {
    return 'Tax name cannot exceed 100 characters.';
  }
  if (!TAX_NAME_REGEX.test(trimmed)) {
    return 'Tax name can only contain letters, numbers, spaces, hyphens, and parentheses.';
  }
  if (!/^[\p{L}\p{M}0-9]/u.test(trimmed)) {
    return 'Tax name must start with a letter or number.';
  }
  if (/[-_]{2,}/.test(trimmed)) {
    return 'Tax name cannot contain consecutive special characters.';
  }
  return '';
}

export function validateTaxCode(code) {
  const trimmed = String(code ?? '').trim();
  if (!trimmed) {
    return 'Tax code is required.';
  }
  if (trimmed.length < 2) {
    return 'Tax code must be at least 2 characters.';
  }
  if (trimmed.length > 64) {
    return 'Tax code cannot exceed 64 characters.';
  }
  if (!TAX_CODE_REGEX.test(trimmed)) {
    return 'Tax code can only contain letters, numbers, hyphens, and underscores.';
  }
  if (!/^[a-zA-Z0-9]/.test(trimmed)) {
    return 'Tax code must start with a letter or number.';
  }
  if (/[-_]{2,}/.test(trimmed)) {
    return 'Tax code cannot contain consecutive special characters.';
  }
  return '';
}

export function validateTaxRate(rate) {
  const raw = String(rate ?? '').trim();
  if (!raw) {
    return 'Tax rate is required.';
  }
  if (/[a-zA-Z]/.test(raw)) {
    return 'Tax rate must be a valid numeric value without alphabetic characters.';
  }
  if (/^-\d+(?:\.\d+)?$/.test(raw)) {
    return 'Enter a percentage from 1 to 100.';
  }
  if (!/^\d+(?:\.\d+)?$/.test(raw)) {
    return 'Enter a valid numeric tax rate from 1 to 100.';
  }
  if (raw.includes('.') && raw.split('.')[1].length > 2) {
    return 'Tax rate can have at most 2 decimal places.';
  }
  const numeric = Number(raw);
  if (!Number.isFinite(numeric) || numeric < 1 || numeric > 100) {
    return 'Enter a percentage from 1 to 100.';
  }
  if (raw.split('.')[0].length > 3) {
    return 'Enter a valid tax rate from 1 to 100.';
  }
  return '';
}

/** Validates rate while typing, deferring empty or mid-decimal ("18.") states until blur or submit. */
export function getLiveTaxRateError(rate) {
  const raw = String(rate ?? '').trim();
  if (!raw) return '';
  if (/^\d{1,3}\.$/.test(raw) && Number(raw.slice(0, -1)) >= 1 && Number(raw.slice(0, -1)) <= 100) {
    return '';
  }
  return validateTaxRate(raw);
}

export const TAX_DATE_MIN_YEAR = 1900;
export const TAX_DATE_MAX_YEAR = 9999;
export const TAX_DATE_MIN = `${TAX_DATE_MIN_YEAR}-01-01`;
export const TAX_DATE_MAX = `${TAX_DATE_MAX_YEAR}-12-31`;

function extractDateYear(raw) {
  const isoMatch = /^([+-]?\d+)-(\d{1,2})-(\d{1,2})$/.exec(raw);
  if (isoMatch && !/^\d{1,2}-\d{1,2}-\d{5,}$/.test(raw)) {
    return isoMatch[1];
  }
  const dmyMatch = /^\d{1,2}[-/]\d{1,2}[-/]([+-]?\d+)$/.exec(raw);
  if (dmyMatch) {
    return dmyMatch[1];
  }
  return null;
}

export function isValidTaxDate(value) {
  const raw = String(value ?? '').trim();
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(raw);
  if (!match) return false;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  if (year < TAX_DATE_MIN_YEAR || year > TAX_DATE_MAX_YEAR) return false;
  const dt = new Date(Date.UTC(year, month - 1, day));
  return (
    Number.isFinite(dt.getTime()) &&
    dt.getUTCFullYear() === year &&
    dt.getUTCMonth() + 1 === month &&
    dt.getUTCDate() === day
  );
}

export function validateTaxDate(value, { label = 'Effective from', required = false, badInput = false } = {}) {
  const raw = String(value ?? '').trim();
  if (badInput) {
    return `${label} must be a valid date with a 4-digit year (${TAX_DATE_MIN_YEAR}-${TAX_DATE_MAX_YEAR}).`;
  }
  if (!raw) {
    return required ? `${label} is required.` : '';
  }
  const yearStr = extractDateYear(raw);
  if (yearStr !== null) {
    const yearNum = Number(yearStr);
    if (!/^\d{4}$/.test(yearStr) || yearNum < TAX_DATE_MIN_YEAR || yearNum > TAX_DATE_MAX_YEAR) {
      return `${label} year must be 4 digits between ${TAX_DATE_MIN_YEAR} and ${TAX_DATE_MAX_YEAR}.`;
    }
  }
  if (!isValidTaxDate(raw)) {
    return 'Enter a valid date.';
  }
  return '';
}

/** Validates date values while typing, deferring intermediate 1-3 digit browser year states (<1000) until blur or submit. */
export function getLiveTaxDateError(value, { label = 'Effective from', badInput = false } = {}) {
  if (badInput) {
    return `${label} must be a valid date with a 4-digit year (${TAX_DATE_MIN_YEAR}-${TAX_DATE_MAX_YEAR}).`;
  }
  const raw = String(value ?? '').trim();
  if (!raw) return '';
  const yearStr = extractDateYear(raw);
  if (yearStr !== null && /^\d{4}$/.test(yearStr)) {
    const yearNum = Number(yearStr);
    if (yearNum > 0 && yearNum < 1000) {
      return '';
    }
  }
  return validateTaxDate(raw, { label, required: false, badInput: false });
}

export function validateTaxDateFields(values, { requireFrom = false, badInputs = {}, live = false } = {}) {
  const errors = {};
  const fromBad = Boolean(badInputs.effectiveFrom);
  const toBad = Boolean(badInputs.effectiveTo);
  const fromError = live && !fromBad
    ? getLiveTaxDateError(values.effectiveFrom, { label: 'Effective from' })
    : validateTaxDate(values.effectiveFrom, { label: 'Effective from', required: requireFrom, badInput: fromBad });
  const toError = live && !toBad
    ? getLiveTaxDateError(values.effectiveTo, { label: 'Effective to' })
    : validateTaxDate(values.effectiveTo, { label: 'Effective to', required: false, badInput: toBad });

  if (fromError) errors.effectiveFrom = fromError;
  if (toError) {
    errors.effectiveTo = toError;
  } else if (
    !fromError &&
    isValidTaxDate(values.effectiveFrom) &&
    isValidTaxDate(values.effectiveTo) &&
    values.effectiveTo < values.effectiveFrom
  ) {
    errors.effectiveTo = 'End date cannot be earlier than start date.';
  }
  return errors;
}

export function validateTax(values, badInputs = {}) {
  const errors = {};
  const nameError = validateTaxName(values.name);
  if (nameError) errors.name = nameError;
  const codeError = validateTaxCode(values.code);
  if (codeError) errors.code = codeError;
  if (!TAX_TYPES.includes(values.type)) errors.type = 'Select a tax type.';
  const rateError = validateTaxRate(values.rate);
  if (rateError) errors.rate = rateError;
  if (String(values.priority).trim() === '' || !Number.isSafeInteger(Number(values.priority)) || Number(values.priority) < 1) errors.priority = 'Enter a whole number starting from 1.';
  if (!['Inclusive', 'Exclusive'].includes(values.calculation)) errors.calculation = 'Select a calculation method.';
  if (!['Active', 'Inactive'].includes(values.status)) errors.status = 'Select a status.';
  Object.assign(errors, validateTaxDateFields(values, { requireFrom: true, badInputs, live: false }));
  return errors;
}

export function calculatePreview(amount, rate, calculation, type, transaction) {
  if (String(amount).trim() === '' || validateTaxRate(rate) !== '' || !Number.isFinite(Number(amount)) || Number(amount) < 0 || Number(amount) > 1e12) return null;
  const round = value => Math.round((value + Number.EPSILON) * 100) / 100;
  const input = round(Number(amount));
  const percent = Number(rate);
  const tax = round(calculation === 'Inclusive' ? input * percent / (100 + percent) : input * percent / 100);
  const taxable = calculation === 'Inclusive' ? round(input - tax) : input;
  const total = calculation === 'Inclusive' ? input : round(input + tax);
  const split = round(tax / 2);
  const lines = type === 'GST' && transaction === 'Intra-State'
    ? [{ label: `CGST (${percent / 2}%)`, amount: split }, { label: `SGST (${percent / 2}%)`, amount: round(tax - split) }]
    : [{ label: `${type === 'GST' ? 'IGST' : type} (${percent}%)`, amount: tax }];
  return { taxable, tax, total, lines };
}
