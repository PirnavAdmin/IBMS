import { useState } from 'react';
import { displayDate } from '../../../utils/localDate';
import { currency } from '../utils/quotationCalculations';
import { ThemedSelect } from './ThemedSelect';
export function QuotationDialog({ type, quotation, onClose, onConfirm, error }) {
  const [reason,setReason]=useState('Customer requested cancellation');
  const [other,setOther]=useState('');
  const [declineReason,setDeclineReason]=useState('');
  if(!type||!quotation)return null;
  const labels={
    send:['Send quotation','Send Quotation'],
    approve:['Approve quotation','Approve'],
    convert:['Convert to invoice','Convert to Invoice'],
    cancel:['Cancel quotation','Cancel Quotation'],
    'customer-approve':['Approve quotation','Confirm Approval'],
    'customer-decline':['Decline quotation','Confirm Decline'],
  };
  const [title,action]=labels[type], cancellationReason=reason==='Other'?other.trim():reason;
  const trimmedDeclineReason = declineReason.trim();
  const isDestructive = type === 'cancel' || type === 'customer-decline';
  const confirmDisabled = (type === 'cancel' && !cancellationReason) || (type === 'customer-decline' && !trimmedDeclineReason);
  const confirmPayload = type === 'cancel' ? cancellationReason : (type === 'customer-decline' ? trimmedDeclineReason : undefined);
  return <div className="quote-dialog-backdrop"><section className="quote-dialog" role="dialog" aria-modal="true" aria-labelledby="quote-dialog-title">
    <h2 id="quote-dialog-title">{title}</h2><p><strong>{quotation.quoteNumber}</strong> for {quotation.customer.name}</p>
    {error&&<p className="quote-error" role="alert">{error}</p>}
    <dl><div><dt>Recipient</dt><dd>{quotation.customer.email||'Not provided'}</dd></div><div><dt>Amount</dt><dd>{currency(quotation.totalAmount, quotation.currencyCode || 'INR')}</dd></div><div><dt>Valid until</dt><dd>{displayDate(quotation.validUntil)}</dd></div></dl>
    {type==='cancel'&&<label>Cancellation reason<ThemedSelect label="Cancellation reason" value={reason} onChange={setReason} options={['Customer requested cancellation','Pricing changed','Duplicate quotation','Expired requirement','Other'].map(v=>({value:v,label:v}))}/>{reason==='Other'&&<input value={other} onChange={e=>setOther(e.target.value)} placeholder="Enter cancellation reason"/>}</label>}
    {type==='customer-decline'&&<label>Reason for declining (required)<textarea rows={3} value={declineReason} onChange={e=>setDeclineReason(e.target.value)} placeholder="Please explain why you are declining this quotation..." style={{ width: '100%', marginTop: 6, padding: '8px 10px', borderRadius: 8, border: '1px solid #DECFBB', font: 'inherit' }} /></label>}
    <div className="quote-dialog-actions"><button className="quote-btn secondary" onClick={onClose}>Back</button><button disabled={confirmDisabled} className={`quote-btn ${isDestructive?'danger':'primary'}`} onClick={()=>onConfirm(confirmPayload)}>{action}</button></div>
  </section></div>;
}
