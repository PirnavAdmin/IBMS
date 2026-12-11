const fields = {
  algeria: { label: 'National Identity Number (NIN)', placeholder: 'Enter the 18-digit NIN', pattern: /^\d{18}$/ },
  'united kingdom': { label: 'National Insurance Number', placeholder: 'e.g. AB123456C', pattern: /^(?!BG|GB|NK|KN|TN|NT|ZZ)[A-CEGHJ-PR-TW-Z]{2}\d{6}[A-D]$/ },
  'united states': { label: 'Social Security Number (SSN)', placeholder: 'e.g. 123-45-6789', validate: usSsn },
  canada: { label: 'Social Insurance Number (SIN)', placeholder: 'e.g. 123 456 789', validate: canadianSin },
  australia: { label: 'Tax File Number (TFN)', placeholder: 'Enter your 8 or 9-digit TFN', validate: australianTfn },
  'new zealand': { label: 'IRD Number', placeholder: 'Enter your 8 or 9-digit IRD number', pattern: /^\d{8,9}$/ },
  ireland: { label: 'Personal Public Service Number (PPSN)', placeholder: 'e.g. 1234567T', pattern: /^\d{7}[A-W](?:[A-IW])?$/ },
  germany: { label: 'Tax Identification Number (Steuer-ID)', placeholder: 'Enter your 11-digit Steuer-ID', pattern: /^\d{11}$/ },
  austria: { label: 'Tax Identification Number (Steuernummer)', placeholder: 'Enter your 9-digit tax number', pattern: /^\d{9}$/ },
  france: { label: 'Tax Identification Number (Numéro fiscal)', placeholder: 'Enter your 13-digit numéro fiscal', pattern: /^\d{13}$/ },
  italy: { label: 'Tax Code (Codice Fiscale)', placeholder: 'Enter your codice fiscale', pattern: /^(?:[A-Z]{6}[0-9LMNPQRSTUV]{2}[ABCDEHLMPRST][0-9LMNPQRSTUV]{2}[A-Z][0-9LMNPQRSTUV]{3}[A-Z]|\d{11})$/ },
  spain: { label: 'National Identity Number (DNI/NIE)', placeholder: 'Enter your DNI or NIE', validate: spanishId },
  netherlands: { label: 'Citizen Service Number (BSN)', placeholder: 'Enter your 8 or 9-digit BSN', validate: dutchBsn },
  belgium: { label: 'National Register Number', placeholder: 'Enter your 11-digit national register number', pattern: /^\d{11}$/ },
  sweden: { label: 'Personal Identity Number', placeholder: 'e.g. YYMMDD-XXXX', pattern: /^(?:\d{10}|\d{12})$/ },
  norway: { label: 'National Identity Number', placeholder: 'Enter your 11-digit identity number', pattern: /^\d{11}$/ },
  denmark: { label: 'Civil Registration Number (CPR)', placeholder: 'Enter your 10-digit CPR number', pattern: /^\d{10}$/ },
  finland: { label: 'Personal Identity Code', placeholder: 'e.g. DDMMYYCZZZQ', pattern: /^\d{6}[+\-ABCDEFUVWXY]\d{3}[0-9A-Y]$/ },
  portugal: { label: 'Tax Identification Number (NIF)', placeholder: 'Enter your 9-digit NIF', validate: portugueseNif },
  poland: { label: 'National Identification Number (PESEL/NIP)', placeholder: 'Enter your PESEL or NIP', validate: polishId },
  greece: { label: 'Tax Identification Number (AFM)', placeholder: 'Enter your 9-digit AFM', pattern: /^\d{9}$/ },
  switzerland: { label: 'AHV Number', placeholder: 'e.g. 756.1234.5678.90', pattern: /^756\d{10}$/ },
  japan: { label: 'Individual Number (My Number)', placeholder: 'Enter your 12-digit My Number', pattern: /^\d{12}$/ },
  singapore: { label: 'National Registration Identity Card (NRIC)', placeholder: 'e.g. S1234567D or F1234567N', pattern: /^[STFGM]\d{7}[A-Z]$/ },
  israel: { label: 'Israeli Identity Number', placeholder: 'Enter your 9-digit ID number', validate: israeliId },
};

const normalize = value => String(value || '').trim().toUpperCase().replace(/[\s.-]/g, '');
const digitsOnly = value => String(value || '').replace(/\D/g, '');

function luhnValid(value) {
  const digits = digitsOnly(value);
  if (!digits) return false;
  let sum = 0;
  for (let index = digits.length - 1, position = 0; index >= 0; index -= 1, position += 1) {
    let digit = Number(digits[index]);
    if (position % 2 === 1) {
      digit *= 2;
      if (digit > 9) digit -= 9;
    }
    sum += digit;
  }
  return sum % 10 === 0;
}

function usSsn(value) {
  const digits = digitsOnly(value);
  return digits.length === 9 && !/^000|^666|^9/.test(digits) && digits.slice(3, 5) !== '00' && digits.slice(5) !== '0000';
}

function canadianSin(value) {
  const digits = digitsOnly(value);
  return digits.length === 9 && luhnValid(digits);
}

function australianTfn(value) {
  const digits = digitsOnly(value);
  if (![8, 9].includes(digits.length)) return false;
  const weights = digits.length === 8 ? [10, 7, 8, 4, 6, 3, 5, 1] : [1, 4, 3, 7, 5, 8, 6, 9, 10];
  return digits.split('').reduce((sum, digit, index) => sum + Number(digit) * weights[index], 0) % 11 === 0;
}

function spanishId(value) {
  const id = normalize(value);
  const letters = 'TRWAGMYFPDXBNJZSQVHLCKE';
  const dni = id.match(/^(\d{8})([A-Z])$/);
  const nie = id.match(/^([XYZ])(\d{7})([A-Z])$/);
  const niePrefix = { X: '0', Y: '1', Z: '2' };
  const number = dni ? Number(dni[1]) : nie ? Number(`${niePrefix[nie[1]]}${nie[2]}`) : NaN;
  return Number.isFinite(number) && (dni?.[2] || nie?.[3]) === letters[number % 23];
}

function dutchBsn(value) {
  const digits = digitsOnly(value);
  if (!/^\d{8,9}$/.test(digits)) return false;
  const padded = digits.padStart(9, '0');
  const sum = padded.slice(0, 8).split('').reduce((total, digit, index) => total + Number(digit) * (9 - index), 0) - Number(padded[8]);
  return sum % 11 === 0;
}

function portugueseNif(value) {
  const digits = digitsOnly(value);
  if (!/^\d{9}$/.test(digits)) return false;
  const sum = digits.slice(0, 8).split('').reduce((total, digit, index) => total + Number(digit) * (9 - index), 0);
  const checkDigit = 11 - (sum % 11);
  return Number(digits[8]) === (checkDigit >= 10 ? 0 : checkDigit);
}

function polishId(value) {
  const digits = digitsOnly(value);
  if (/^\d{11}$/.test(digits)) {
    const weights = [1, 3, 7, 9, 1, 3, 7, 9, 1, 3];
    const check = weights.reduce((sum, weight, index) => sum + weight * Number(digits[index]), 0) % 10;
    return (10 - check) % 10 === Number(digits[10]);
  }
  if (/^\d{10}$/.test(digits)) {
    const weights = [6, 5, 7, 2, 3, 4, 5, 6, 7];
    return weights.reduce((sum, weight, index) => sum + weight * Number(digits[index]), 0) % 11 === Number(digits[9]);
  }
  return false;
}

function israeliId(value) {
  const digits = digitsOnly(value);
  return digits.length === 9 && luhnValid(digits);
}

export const countryIdentityField = country => fields[String(country || '').trim().toLowerCase()] || {
  label: `${String(country || 'Country')} National / Tax Identification Number`,
  placeholder: 'Enter the official identification or tax number',
  pattern: /^[A-Z0-9][A-Z0-9/ -]{3,63}$/,
};

export const validateCountryIdentityNumber = (country, value) => {
  const field = countryIdentityField(country);
  const normalized = normalize(value);
  if (!normalized) return false;
  if (field.validate) return field.validate(normalized);
  if (field.pattern) return field.pattern.test(normalized);
  return false;
};
