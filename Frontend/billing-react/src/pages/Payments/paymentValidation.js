import * as yup from 'yup';
import { CARD_PROVIDER_OPTIONS, RECORD_PAYMENT_METHODS } from './paymentService';

const BANK_NAME_PATTERN = /^[A-Za-z0-9\s.&'()-]+$/;

export const paymentSchema = yup.object({
  invoice: yup.string().required('Select an eligible invoice.'),
  date: yup.string().required('Payment Date is required.')
    .test('date', 'Enter a valid payment date.', value => {
      if (!value) return true;
      return value >= '2000-01-01' && value <= new Date(Date.now() + 86400000).toISOString().slice(0, 10) && /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(value)) && new Date(value).toISOString().slice(0, 10) === value;
    })
    .test('notBeforeInvoiceDate', 'Payment Date cannot be earlier than the Invoice Date.', function (value) {
      const invoiceDate = String(this.options?.context?.invoiceDate || '').slice(0, 10);
      if (!value || !/^\d{4}-\d{2}-\d{2}$/.test(value) || !/^\d{4}-\d{2}-\d{2}$/.test(invoiceDate)) return true;
      return value >= invoiceDate;
    }),
  amount: yup.number().transform((value, original) => original === '' ? undefined : value)
    .typeError('Enter a numeric payment amount.').required('Payment Amount is required.')
    .min(0.01, 'Payment Amount must be greater than zero.').max(1000000000, 'Payment Amount must not exceed 1000000000.').test('finite', 'Enter a finite payment amount.', value => value == null || Number.isFinite(value))
    .test('precision', 'Payment Amount must have at most two decimal places.', value => value == null || Number(value.toFixed(2)) === value),
  method: yup.string().oneOf(RECORD_PAYMENT_METHODS, 'Select a supported payment method.').required('Payment Method is required.'),
  reference: yup.string().trim().max(128, 'Transaction Reference ID must not exceed 128 characters.').when('method', {
    is: method => ['BankTransfer', 'InternetBanking', 'UPI', 'Card'].includes(method),
    then: schema => schema.required('Transaction Reference ID is required.'),
  }),
  bankName: yup.string().trim().max(128, 'Bank Name must not exceed 128 characters.')
    .test('validBankName', "Bank Name can only contain letters, numbers, spaces, and . & ' ( ) -.", value => !value || BANK_NAME_PATTERN.test(value)),
  providerName: yup.string().trim().max(64).when('method', {
    is: 'Card',
    then: schema => schema.oneOf(['', ...CARD_PROVIDER_OPTIONS], 'Select Credit Card or Debit Card.'),
  }),
  chequeNumber: yup.string().trim().max(64).when('method', { is: 'Cheque', then: s => s.required('Cheque Number is required.') }),
  clearingStatus: yup.string().oneOf(['', 'Cleared', 'Uncleared', 'Pending', 'Bounced']),
  // CreatePaymentRequest limits notes to 1000 characters.
  notes: yup.string().trim().max(1000, 'Notes must not exceed 1000 characters.'),
});
export const reversalSchema = yup.object({ reason: yup.string().trim().required('Reversal Reason is required.').min(3, 'Reason must contain at least 3 characters.').max(500, 'Reason must not exceed 500 characters.') });
export async function validatePayment(schema, values, context) {
  try { return { values: await schema.validate(values, { abortEarly: false, context }), errors: {} }; }
  catch (error) {
    if (!error.inner) throw error;
    return { errors: Object.fromEntries(error.inner.map(item => [item.path, item.message])) };
  }
}
