const normalizeId = value => value == null ? '' : String(value).trim();

export function validateQuotation(form, customers) {
  const errors = {};
  const customerId = normalizeId(form.customerId);
  if (!customerId) {
    errors.customerId = 'Select a customer.';
  } else if (Array.isArray(customers) && customers.length > 0 && !customers.some(c => String(c.id) === customerId)) {
    errors.customerId = 'Select a valid customer from the search results.';
  }
  if (!form.quotationDate || !Number.isFinite(Date.parse(form.quotationDate))) errors.quotationDate = 'Quotation date is required.';
  if (!form.validUntil || !Number.isFinite(Date.parse(form.validUntil))) errors.validUntil = 'Valid until date is required.';
  if (form.quotationDate && form.validUntil && form.validUntil < form.quotationDate) errors.validUntil = 'Valid Until date must be greater than or equal to the Quotation Date.';
  if (!form.items?.length) errors.items = 'Add at least one quotation item.';
  form.items?.forEach((item, index) => {
    const key = `item-${index}`;
    if (!normalizeId(item.productId)) errors[key] = 'Select a valid product.';
    if (!Number.isInteger(Number(item.quantity)) || Number(item.quantity) < 0) errors[key] = 'Quantity must be a whole number of 0 or more.';
    if (item.unitPrice === '' || !Number.isFinite(Number(item.unitPrice)) || Number(item.unitPrice) < 0 || Number(item.unitPrice) > 1000000000) errors[key] = 'Enter a valid non-negative unit price.';
    const discount = Number(item.discountType === 'percentage' ? item.discountRate || 0 : item.discountAmount || 0);
    if (!Number.isFinite(discount) || discount < 0 || (item.discountType === 'percentage' ? discount > 100 : discount > Number(item.quantity) * Number(item.unitPrice))) errors[key] = 'Discount cannot exceed the item amount (or 100%).';
    if (!Number.isFinite(Number(item.taxRate)) || Number(item.taxRate) < 0 || Number(item.taxRate) > 100) errors[key] = 'Tax rate must be between 0 and 100.';
    if (item.hsnSac && !/^[0-9]{4,8}$/.test(String(item.hsnSac).trim())) errors[key] = 'HSN/SAC must be 4 to 8 digits.';
    if (item.billingCycle === 'Custom') {
      const days = Number(item.customDurationDays);
      if (!Number.isInteger(days) || days <= 0 || days > 36500) errors[key] = 'Custom service duration in days must be a whole number of 1 or more.';
    }
  });
  for (const [field, max] of [['reference', 128], ['notes', 2000], ['termsAndConditions', 4000]]) if ((form[field] || '').length > max) errors[field] = `${field}: maximum ${max} characters allowed.`;

  const invoiceDiscountValue = Number(form.invoiceDiscount?.value ?? 0);
  if (!Number.isFinite(invoiceDiscountValue) || invoiceDiscountValue < 0 || invoiceDiscountValue > 100) {
    errors.discount = 'Invoice discount must be between 0 and 100%.';
  }

  return errors;
}
