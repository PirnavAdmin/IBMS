import { phase5Api } from '../../Settings/services/phase5Api';
export function discountValidationRequest(item) {
  return { value:Number(item.discountType==='percentage'?item.discountRate||0:item.discountAmount||0), discountType:item.discountType==='percentage'?'Percentage':'Fixed', invoiceAmount:Number(item.quantity)*Number(item.unitPrice), isManualOverride:false };
}
export async function validateQuotationDiscounts(items = [], invoiceDiscount = null) {
  const discounted=(items || []).filter(item=>discountValidationRequest(item).value>0);
  const invValue=Number(invoiceDiscount?.value || 0);
  if(!discounted.length && invValue<=0)return;
  const configuration=await phase5Api.getDiscountConfiguration();
  if(discounted.length && (configuration.status!=='Active'||!configuration.allowLineLevel))throw new Error('Line discounts are not enabled in discount settings.');
  if(invValue>0 && (configuration.status!=='Active'||configuration.allowInvoiceLevel===false))throw new Error('Invoice-level discounts are not enabled in discount settings.');
  for(const item of discounted) {
    const request=discountValidationRequest(item);
    if(!request.value)continue;
    const result=await phase5Api.validateMaximumDiscount(request);
    if(!result?.isValid)throw new Error(result?.message||'The discount was not approved.');
  }
  if(invValue>0) {
    const subtotal=(items || []).reduce((sum, item)=>sum + Number(item.quantity || 0) * Number(item.unitPrice || 0), 0);
    const result=await phase5Api.validateMaximumDiscount({
      value: invValue,
      discountType: invoiceDiscount?.type==='fixed'?'Fixed':'Percentage',
      invoiceAmount: subtotal,
      isManualOverride: false,
    });
    if(!result?.isValid)throw new Error(result?.message||'The discount was not approved.');
  }
}
