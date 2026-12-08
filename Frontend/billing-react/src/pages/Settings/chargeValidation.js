const validStatus = (status) => /^(active|inactive)$/i.test(status || '');
const CHARGE_NAME_PATTERN = /^[A-Za-z0-9\s\-_.&/]+$/;
const CHARGE_CODE_PATTERN = /^[A-Za-z0-9_-]+$/;
export const validateCharge = (charge, existingCharges = []) => {
  const errors = {};
  const trimmedName = (charge.name || '').trim();
  const trimmedCode = (charge.code || '').trim();
  if (trimmedName.length < 2 || trimmedName.length > 128) errors.name = 'Charge name must be 2 to 128 characters.';
  else if (!CHARGE_NAME_PATTERN.test(trimmedName)) errors.name = 'Charge name can only contain letters, numbers, spaces, and - _ . & /.';
  if (trimmedCode.length < 2 || trimmedCode.length > 64) errors.code = 'Charge code must be 2 to 64 characters.';
  else if (!CHARGE_CODE_PATTERN.test(trimmedCode)) errors.code = 'Charge code can only contain letters, numbers, hyphens (-), and underscores (_).';
  else if (Array.isArray(existingCharges) && existingCharges.some((item) => item.id !== charge.id && (item.code || '').trim().toUpperCase() === trimmedCode.toUpperCase())) {
    errors.code = 'Charge Code already exists. Please enter a unique Charge Code.';
  }
  if (!charge.type) errors.type = 'Charge type is required.';
  if (!charge.calculationType) errors.calculationType = 'Calculation type is required.';
  if (charge.value === '' || !Number.isFinite(Number(charge.value)) || Number(charge.value) <= 0 || Number(charge.value) > 99999999.99) errors.value = 'Enter a value greater than 0 (up to 99,999,999.99).';
  if (charge.calculationType === 'Percentage' && Number(charge.value) > 100) errors.value = 'Percentage cannot exceed 100.';
  if (!validStatus(charge.status)) errors.status = 'Select Active or Inactive.';
  if (charge.description.length > 500) errors.description = 'Description cannot exceed 500 characters.';
  for (const key of ['minInvoiceAmount', 'maxChargeAmount']) {
    if (charge[key] != null && charge[key] !== '' && (!Number.isFinite(Number(charge[key])) || Number(charge[key]) < 0 || Number(charge[key]) > 99999999.99)) errors[key] = 'Enter an amount from 0 to 99,999,999.99, or leave blank.';
  }
  if ((charge.taxCategory || '').trim().length > 64) errors.taxCategory = 'Tax category cannot exceed 64 characters.';
  return errors;
};
