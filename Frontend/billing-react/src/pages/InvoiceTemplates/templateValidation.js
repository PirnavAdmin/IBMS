const TEMPLATE_NAME_PATTERN = /^[A-Za-z0-9\s\-_.()&]+$/;
const COMPANY_NAME_PATTERN = /^[\p{L}\p{M}0-9\s\-'.,()&]+$/u;
const COMPANY_ADDRESS_PATTERN = /^[\p{L}\p{M}0-9\s,.\-/&'():]+$/u;

export const validateTemplateName = (name) => {
  const trimmed = String(name ?? '').trim();
  if (!trimmed) return 'Template name is required.';
  if (trimmed.length < 2) return 'Template name must contain at least 2 characters.';
  if (trimmed.length > 128) return 'Template name cannot exceed 128 characters.';
  if (!TEMPLATE_NAME_PATTERN.test(trimmed)) return 'Template name can only contain letters, numbers, spaces, and - _ . ( ) &.';
  return '';
};

export const validateCompanyName = (name) => {
  const trimmed = String(name ?? '').trim();
  if (!trimmed) return '';
  if (trimmed.length > 150) return 'Company Name cannot exceed 150 characters.';
  if (!COMPANY_NAME_PATTERN.test(trimmed)) {
    return 'Company Name can only contain letters, numbers, spaces, hyphens, apostrophes, periods, commas, parentheses, and ampersands.';
  }
  return '';
};

export const validateCompanyAddress = (address) => {
  const trimmed = String(address ?? '').trim();
  if (!trimmed) return '';
  if (trimmed.length > 500) return 'Address cannot exceed 500 characters.';
  if (!COMPANY_ADDRESS_PATTERN.test(trimmed)) {
    return 'Address can only contain letters, numbers, spaces, commas, periods, hyphens, slashes, and & \' ( ) :.';
  }
  return '';
};
