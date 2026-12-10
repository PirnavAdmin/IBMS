import test from 'node:test';
import assert from 'node:assert/strict';

import {
  blankInvoice,
  formFromInvoice,
  invoiceDto,
  validateInvoice,
} from '../src/pages/Invoices/validation/invoiceValidation.js';
import { quotationPayload } from '../../billing-api-client/quotationApi.js';
import { isCustomerPortalRole } from '../src/utils/permissionUtils.js';

test('Customer payment options round-trip through blankInvoice, formFromInvoice, validateInvoice, and invoiceDto', () => {
  const empty = blankInvoice('INR');
  assert.equal(empty.includePayOnlineButton, true);
  assert.equal(empty.allowPartialPayments, true);

  const form = {
    ...empty,
    customerId: '10',
    currency: 'INR',
    includePayOnlineButton: true,
    allowPartialPayments: true,
    minimumPaymentType: 'amount',
    minimumPaymentAmount: '2500',
    items: [
      {
        productId: '5',
        description: 'Cloud Hosting',
        quantity: '2',
        unitPrice: '5000',
        discountType: 'Percentage',
        discountRate: '0',
        taxType: 'GST',
        taxRate: '18',
        hsnsac: '998315',
      },
    ],
  };

  assert.deepEqual(validateInvoice(form), {});
  const dto = invoiceDto(form, false, 1);
  assert.equal(dto.includePayOnlineButton, true);
  assert.equal(dto.allowPartialPayments, true);
  assert.equal(dto.minimumPaymentAmount, 2500);
  assert.equal(dto.minimumPaymentPercentage, null);

  // Disabled online payment forces allowPartialPayments false & clears min limits
  const disabledDto = invoiceDto({ ...form, includePayOnlineButton: false }, false, 1);
  assert.equal(disabledDto.includePayOnlineButton, false);
  assert.equal(disabledDto.allowPartialPayments, false);
  assert.equal(disabledDto.minimumPaymentAmount, null);

  // Percentage minimum validation rejects > 100
  const invalidPct = validateInvoice({ ...form, minimumPaymentType: 'percentage', minimumPaymentPercentage: '125' });
  assert.match(invalidPct.minimumPaymentPercentage, /between 0 and 100/i);

  // Hydrating back from invoice entity
  const hydrated = formFromInvoice({
    customerId: 10,
    invoiceDate: '2026-12-10T00:00:00Z',
    dueDate: '2027-01-10T00:00:00Z',
    currency: 'INR',
    discountAmount: 0,
    chargesAmount: 0,
    includePayOnlineButton: true,
    allowPartialPayments: true,
    minimumPaymentPercentage: 25,
    items: [],
  });
  assert.equal(hydrated.minimumPaymentType, 'percentage');
  assert.equal(hydrated.minimumPaymentPercentage, '25');
});

test('quotationPayload preserves purchaseRequestId when creating a quotation from a purchase request', () => {
  const payload = quotationPayload({
    customerId: '15',
    quotationDate: '2026-12-10',
    validUntil: '2027-01-10',
    purchaseRequestId: 77,
    items: [
      { productId: '9', description: 'License', quantity: 2, unitPrice: 1200, discountType: 'percentage', discountRate: 0, taxType: 'GST', taxRate: 18 },
    ],
  });
  assert.equal(payload.purchaseRequestId, 77);
});

test('isCustomerPortalRole distinguishes Customer-only users from Tenant staff', () => {
  assert.equal(isCustomerPortalRole({ roles: ['Customer'] }), true);
  assert.equal(isCustomerPortalRole({ roles: ['TenantAdmin'] }), false);
  assert.equal(isCustomerPortalRole({ roles: ['Customer', 'User'] }), false);
});
