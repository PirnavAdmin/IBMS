import AntButton from 'antd/es/button';
import ArrowBack from '@mui/icons-material/ArrowBack';
import { DateInput } from '../../components/DateField';
import { Fragment, useEffect, useRef, useState } from 'react';
import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { PaymentShell, PaymentState, PaymentValues, usePaymentUser } from './PaymentShared';
import { paymentService, RECORD_PAYMENT_METHODS, CARD_PROVIDER_OPTIONS, methodLabel, methodFields, money, displayDate, paymentError, createPaymentDto, createAttemptManager, createSubmissionGuard, invalidatePaymentData } from './paymentService';
import { INDIAN_NETBANKING_BANKS, filterIndianBankOptions } from '../../constants/indianBanks';
import { paymentSchema, validatePayment } from './paymentValidation';
import { useDraftState, useDraftResource, useFormDraft } from '../../context/FormDraftContext';
import { localCalendarDate } from '../../utils/localDate';

const initial = {invoice:'',date:'',amount:'',method:'',reference:'',notes:'',bankName:'',chequeNumber:'',clearingStatus:'',providerName:''};
const labels={reference:'Transaction Reference ID',bankName:'Bank Name',chequeNumber:'Cheque Number',clearingStatus:'Cheque Clearing Status',providerName:'Provider'};
const CUSTOM_BANK_OPTION = 'Other / Add Custom Bank';
const MAX_PAYMENT_AMOUNT = 1000000000;
const fieldOptions = {
  providerName: CARD_PROVIDER_OPTIONS,
  clearingStatus: ['Cleared', 'Uncleared', 'Pending', 'Bounced'],
};
const emptyOptionLabels = {
  providerName: 'Select Provider',
  clearingStatus: 'Select Cheque Clearing Status',
};
const PaymentField = ({ id, label, required = false, full = false, children }) => (
  <div className={`payment-field${full ? ' payment-full' : ''}`}>
    <label className="payment-field-label" htmlFor={id}>
      {label}{required && <span className="payment-field-required" aria-hidden="true"> *</span>}
    </label>
    {children}
  </div>
);
export function PaymentConfirmation({open,onClose,onConfirm,busy,values,error}) {
  return <Dialog className="payment-dialog" open={open} onClose={busy?undefined:onClose} fullWidth maxWidth="sm"><DialogTitle>Confirm Payment</DialogTitle><DialogContent><PaymentValues values={values} />{error && <Alert severity="error">{error}</Alert>}</DialogContent><DialogActions><Button onClick={onClose} disabled={busy}>Cancel</Button><Button variant="contained" disabled={busy} onClick={onConfirm}>{busy?'Recording...':'Confirm Payment'}</Button></DialogActions></Dialog>;
}
export function RecordPayment() {
  const draftKey = 'payment:new';
  const draft = useFormDraft(draftKey);
  const location=useLocation();
  const preselected=useRef(draft.has('form'));
  const [form,setForm]=useDraftState(draftKey,'form',()=>({...initial,date:localCalendarDate()}));const [search,setSearch]=useDraftState(draftKey,'search','');const [selected,setSelected]=useDraftState(draftKey,'selected',null);
  const [bankSearch,setBankSearch]=useState(()=>form.bankName || '');const [customBankMode,setCustomBankMode]=useState(false);
  const [retryRequest,setRetryRequest]=useDraftState(draftKey,'retryRequest',null);const [errors,setErrors]=useState({});const [confirmation,setConfirmation]=useState(null);const [message,setMessage]=useState('');const [busy,setBusy]=useState(false);
  const lock=useRef(useDraftResource(draftKey,'lock',createSubmissionGuard));const attempt=useRef(useDraftResource(draftKey,'attempt',createAttemptManager));const client=useQueryClient();const navigate=useNavigate();const user=usePaymentUser();
  const invoices=useQuery({queryKey:['payment-invoices'],queryFn:({signal})=>paymentService.getEligibleInvoices({signal}),retry:false});
  const balance=useQuery({queryKey:['payment-balance',selected?.invoiceId],queryFn:({signal})=>paymentService.getInvoiceBalance(selected.invoiceId,{signal}),enabled:Boolean(selected),retry:false,staleTime:0});
  const current=balance.error?null:balance.data;
  const rawInvoiceDate = String(current?.invoiceDate || selected?.invoiceDate || '').slice(0, 10);
  const minPaymentDate = /^\d{4}-\d{2}-\d{2}$/.test(rawInvoiceDate) ? rawInvoiceDate : undefined;
  useEffect(()=>{if(preselected.current || !location.state?.invoiceId || !invoices.data)return;const target=invoices.data.find(row=>String(row.invoiceId)===String(location.state.invoiceId));if(target){setSelected(target);setForm(previous=>({...previous,invoice:String(target.invoiceId)}));}else{setMessage('The selected invoice is not currently eligible for a payment. Refresh the invoice balance before proceeding.');}preselected.current=true;},[invoices.data,location.state]);
  const change = key => event => {
    let value = event.target.value;
    if (key === 'reference' && value.length > 128) {
      setErrors(previous => ({ ...previous, reference: 'Transaction Reference ID must not exceed 128 characters.' }));
      return;
    }
    if (key === 'amount' && value !== '') {
      // A number input accepts exponent notation (for example 1e100), so use
      // plain decimal text and reject invalid or out-of-range edits directly.
      if (!/^\d*(?:\.\d{0,2})?$/.test(value)) {
        setErrors(previous => ({ ...previous, amount: 'Enter a positive amount using digits and up to two decimal places.' }));
        return;
      }
      if (value.length > 13 || Number(value) > MAX_PAYMENT_AMOUNT) {
        setErrors(previous => ({ ...previous, amount: `Payment Amount must not exceed ${MAX_PAYMENT_AMOUNT}.` }));
        return;
      }
    }
    if (key === 'notes' && value && value.length > 1000) {
      value = value.slice(0, 1000);
    }
    if (key === 'method') {
      setBankSearch('');
      setCustomBankMode(false);
    }
    setForm(previous => ({ ...previous, [key]: value, ...(key === 'method' ? Object.fromEntries(Object.keys(labels).map(k => [k, ''])) : {}) }));
    setErrors(previous => ({ ...previous, [key]: '' }));
    setConfirmation(null);
  };
  const review = async event => {
    event.preventDefault(); if (!lock.current.acquire()) return; setBusy(true); setMessage('');
    try {
      const pendingBankName = (!customBankMode && methodFields[form.method]?.includes('bankName') && bankSearch.trim() && bankSearch.trim() !== CUSTOM_BANK_OPTION)
        ? bankSearch.trim()
        : form.bankName;
      const effectiveForm = pendingBankName !== form.bankName ? { ...form, bankName: pendingBankName } : form;
      if (effectiveForm !== form) setForm(effectiveForm);
      const result = await validatePayment(paymentSchema, effectiveForm, { invoiceDate: minPaymentDate }); setErrors(result.errors); if (Object.keys(result.errors).length) return;
      const fresh = await balance.refetch(); if (fresh.error) throw fresh.error;
      if (!fresh.data?.isEligibleForPayment) { setMessage(fresh.data?.ineligibilityReason || 'This invoice is not eligible for payment.'); return; }
      const freshInvoiceDate = String(fresh.data?.invoiceDate || minPaymentDate || '').slice(0, 10);
      if (/^\d{4}-\d{2}-\d{2}$/.test(freshInvoiceDate) && result.values.date < freshInvoiceDate) {
        setErrors({ date: `Payment Date cannot be earlier than the Invoice Date (${displayDate(freshInvoiceDate)}).` });
        return;
      }
      if (result.values.amount > fresh.data.currentOutstanding) { setErrors({ amount: 'Payment exceeds the current outstanding balance.' }); return; }
      setConfirmation({ values: result.values, invoice: fresh.data });
    } catch (error) { setMessage(paymentError(error)); } finally { lock.current.release(); setBusy(false); }
  };
  const submit=async()=>{
    if(!confirmation || !user.permissions.create || !lock.current.acquire())return;setBusy(true);setMessage('');
    try {
      const dto=confirmation.retryDto || createPaymentDto(confirmation.values,confirmation.invoice);
      if(!dto.idempotencyKey) dto.idempotencyKey=attempt.current.keyFor(dto);
      setRetryRequest({...confirmation,retryDto:dto});
      const payment=await paymentService.createPayment(dto);
      // The confirmed request remains in memory until success; retries retain its key.
      attempt.current.reset();setRetryRequest(null);draft.clear();await invalidatePaymentData(client);
      navigate(`/payments/${encodeURIComponent(payment.id)}`,{replace:true,state:{paymentNotice:'Payment recorded successfully.'}});
    } catch(error){setMessage(paymentError(error));setConfirmation(null);if(error.response?.status && error.response.status < 500) setRetryRequest(null);await balance.refetch();}
    finally{lock.current.release();setBusy(false);}
  };
  const field=(key)=>{
    if (key === 'bankName') {
      const selectedOption = customBankMode ? CUSTOM_BANK_OPTION : (form.bankName || null);
      return (
        <Fragment key="bankName-group">
          <PaymentField id="payment-bankName" label={labels.bankName}>
            <Autocomplete
              id="payment-bankName"
              freeSolo
              openOnFocus
              autoHighlight
              options={[CUSTOM_BANK_OPTION, ...INDIAN_NETBANKING_BANKS]}
              value={selectedOption}
              inputValue={bankSearch}
              isOptionEqualToValue={(option, val) => (typeof option === 'string' ? option : option?.inputValue) === (typeof val === 'string' ? val : val?.inputValue)}
              onInputChange={(_, newInput, reason) => {
                if (reason === 'input' || reason === 'clear') {
                  setBankSearch(newInput);
                  setErrors(previous => ({ ...previous, bankName: '' }));
                  if (!newInput.trim() && !customBankMode) {
                    setForm(previous => ({ ...previous, bankName: '' }));
                  }
                }
              }}
              filterOptions={(options, { inputValue }) => {
                const query = (inputValue || '').trim();
                if (!query || query.toLowerCase() === (selectedOption || '').toLowerCase()) {
                  return options;
                }
                const matched = filterIndianBankOptions(INDIAN_NETBANKING_BANKS, query, '');
                const exactMatch = matched.some(bank => bank.toLowerCase() === query.toLowerCase());
                return exactMatch
                  ? matched
                  : [...matched, { inputValue: query, label: `Add "${query}"`, isCustomAdd: true }, CUSTOM_BANK_OPTION];
              }}
              getOptionLabel={option => {
                if (typeof option === 'string') return option;
                if (option?.inputValue) return option.inputValue;
                return option?.label || '';
              }}
              renderOption={(props, option) => {
                const { key: optionKey, ...optionProps } = props;
                const text = typeof option === 'string' ? option : option.label;
                return <li key={optionKey} {...optionProps}>{text}</li>;
              }}
              onChange={(_, newValue) => {
                setErrors(previous => ({ ...previous, bankName: '' }));
                setConfirmation(null);
                if (!newValue) {
                  setCustomBankMode(false);
                  setBankSearch('');
                  setForm(previous => ({ ...previous, bankName: '' }));
                  return;
                }
                if (newValue === CUSTOM_BANK_OPTION) {
                  setCustomBankMode(true);
                  setBankSearch(CUSTOM_BANK_OPTION);
                  setForm(previous => ({
                    ...previous,
                    bankName: INDIAN_NETBANKING_BANKS.includes(previous.bankName) ? '' : previous.bankName,
                  }));
                  return;
                }
                const nextBank = typeof newValue === 'string'
                  ? newValue.trim()
                  : (newValue.inputValue || '').trim();
                setCustomBankMode(false);
                setBankSearch(nextBank);
                setForm(previous => ({ ...previous, bankName: nextBank }));
              }}
              onBlur={() => {
                if (customBankMode) return;
                const typed = bankSearch.trim();
                if (typed === CUSTOM_BANK_OPTION) return;
                if (typed !== (form.bankName || '')) {
                  setForm(previous => ({ ...previous, bankName: typed }));
                }
              }}
              renderInput={params => (
                <TextField
                  {...params}
                  placeholder="Search or select Bank Name"
                  inputProps={{ ...params.inputProps, maxLength: 128, "aria-label": labels.bankName }}
                  error={Boolean(errors.bankName)}
                  helperText={errors.bankName}
                />
              )}
            />
          </PaymentField>
          {customBankMode && (
            <PaymentField id="payment-customBankName" label="Custom Bank Name">
              <TextField
                id="payment-customBankName"
                placeholder="Enter custom bank name"
                inputProps={{ maxLength: 128, "aria-label": "Custom Bank Name" }}
                value={form.bankName}
                onChange={change('bankName')}
                error={Boolean(errors.bankName)}
                helperText={errors.bankName}
              />
            </PaymentField>
          )}
        </Fragment>
      );
    }
    const options = fieldOptions[key] || null;
    const emptyOptionLabel = emptyOptionLabels[key] || `Select ${labels[key]}`;
    const required = (key === 'reference' && ['BankTransfer', 'InternetBanking', 'UPI', 'Card'].includes(form.method)) || (key === 'chequeNumber' && form.method === 'Cheque');
    const value = options ? (options.includes(form[key]) ? form[key] : '') : form[key];
    return (
      <PaymentField key={key} id={`payment-${key}`} label={labels[key]} required={required}>
        <TextField id={`payment-${key}`} required={required} select={Boolean(options)} type={key.endsWith('Date')?'date':'text'} placeholder={labels[key]} inputProps={{ "aria-label": labels[key], ...(key === 'reference' ? { maxLength: 36 } : key === 'chequeNumber' ? { maxLength: 64 } : {}) }} value={value} onChange={change(key)} SelectProps={options ? { displayEmpty: true, MenuProps: { PaperProps: { style: { maxHeight: 280 } } } } : undefined} InputLabelProps={key.endsWith('Date')?{shrink:true}:undefined} error={Boolean(errors[key])} helperText={errors[key]}>
          {options && [<MenuItem key="none" value="">{emptyOptionLabel}</MenuItem>,...options.map(option=><MenuItem key={option} value={option}>{option}</MenuItem>)]}
        </TextField>
      </PaymentField>
    );
  };
  return <PaymentShell title="Record Payment" actions={<AntButton className="workspace-back-button" icon={<ArrowBack fontSize="small" />} disabled={busy} onClick={() => navigate('/payments')}>Back to Payments</AntButton>}>
    <PaymentState loading={invoices.isPending || user.isPending} error={invoices.error || user.error} onRetry={()=>{invoices.refetch();user.refetch();}} />
    <form className="payment-panel payment-entry-form" onSubmit={review} noValidate><fieldset disabled={busy || Boolean(retryRequest)} className="payment-fieldset">
      <h2>Invoice &amp; balance</h2><div className="payment-form-grid">
        <PaymentField id="payment-invoice" label="Invoice Search / Select" required>
          <Autocomplete id="payment-invoice" options={invoices.data || []} value={selected} inputValue={search} onInputChange={(_,value)=>setSearch(value)} loading={invoices.isFetching} getOptionLabel={option=>`${option.invoiceNumber} - ${option.customerName}`} isOptionEqualToValue={(a,b)=>a.invoiceId===b.invoiceId}
            noOptionsText={invoices.error?'Invoices could not be loaded.':'No eligible invoices available.'} onChange={(_,value)=>{setSelected(value);setForm(previous=>({...previous,invoice:value?String(value.invoiceId):''}));setConfirmation(null);setMessage('');}}
            renderInput={params=><TextField {...params} required placeholder="Search and select an eligible invoice" inputProps={{ ...params.inputProps, "aria-label": "Invoice search and selection" }} error={Boolean(errors.invoice)} helperText={errors.invoice} />} />
        </PaymentField>
        {['Customer','Invoice Total','Previously Paid','Current Outstanding'].map((label,index)=>{
          const fieldId = `payment-${label.toLowerCase().replace(/\s+/g, '-')}`;
          return (
            <PaymentField key={label} id={fieldId} label={label}>
              <TextField id={fieldId} value={current ? [current.customerName,money(current.invoiceTotal,current.currency),money(current.previouslyPaid,current.currency),money(current.currentOutstanding,current.currency)][index] : ''} placeholder="Select an eligible invoice" inputProps={{ "aria-label": label }} InputProps={{readOnly:true}} />
            </PaymentField>
          );
        })}
      </div><PaymentState loading={Boolean(selected)&&balance.isFetching} error={balance.error} onRetry={()=>balance.refetch()} />
      {current && !current.isEligibleForPayment && <Alert severity="warning">{current.ineligibilityReason || 'This invoice is not eligible for payment.'}</Alert>}
      <h2>Payment information</h2><div className="payment-form-grid">
        <PaymentField id="payment-date" label="Payment Date" required>
          <DateInput id="payment-date" required label="Payment Date" placeholder="Payment Date" pickerMin={minPaymentDate} inputProps={{ "aria-label": "Payment Date" }} value={form.date} onChange={change('date')} InputLabelProps={{shrink:true}} error={Boolean(errors.date)} helperText={errors.date} />
        </PaymentField>
        <PaymentField id="payment-amount" label="Payment Amount" required>
          <TextField id="payment-amount" required type="text" placeholder="Enter payment amount" inputProps={{inputMode:'decimal',maxLength:13,"aria-label":"Payment Amount"}} value={form.amount} onChange={change('amount')} error={Boolean(errors.amount)} helperText={errors.amount} />
        </PaymentField>
        <PaymentField id="payment-method" label="Payment Method" required>
          <TextField id="payment-method" select required placeholder="Payment Method" inputProps={{ "aria-label": "Payment Method" }} SelectProps={{ displayEmpty: true }} value={RECORD_PAYMENT_METHODS.includes(form.method) ? form.method : ''} onChange={change('method')} error={Boolean(errors.method)} helperText={errors.method}><MenuItem value="">Select payment method</MenuItem>{RECORD_PAYMENT_METHODS.map(method=><MenuItem key={method} value={method}>{methodLabel(method)}</MenuItem>)}</TextField>
        </PaymentField>
        {(methodFields[form.method] || []).map(field)}
        <PaymentField id="payment-notes" label="Notes" full>
          <TextField id="payment-notes" placeholder="Enter optional payment notes" inputProps={{ maxLength: 1000, "aria-label": "Notes" }} multiline minRows={3} value={form.notes} onChange={change('notes')} error={Boolean(errors.notes)} helperText={errors.notes || 'Maximum 1000 characters. Never enter card numbers, CVV, PIN, OTP or secrets.'} />
        </PaymentField>
      </div>{message && <Alert severity="error">{message}</Alert>}
      {!user.isPending && !user.permissions.create && <Alert severity="warning">Sign in with an authorized account to record a payment.</Alert>}
      <div className="payment-actions"><Button component={Link} to="/payments" onClick={() => draft.clear()} disabled={busy}>Cancel</Button><Button type="submit" variant="contained" disabled={busy || balance.isFetching || invoices.isPending || !user.permissions.create}>Review Payment</Button></div>
    </fieldset>{retryRequest && <Alert severity="warning" action={<Button disabled={busy} onClick={()=>setConfirmation(retryRequest)}>Retry Same Payment</Button>}>The previous request may have completed. Retry the identical request before entering another payment; its idempotency key is preserved.</Alert>}</form>
    <PaymentConfirmation open={Boolean(confirmation)} busy={busy} onClose={()=>setConfirmation(null)} onConfirm={submit} values={confirmation ? [
      ['Invoice Number',confirmation.invoice.invoiceNumber],['Customer',confirmation.invoice.customerName],['Current Outstanding',money(confirmation.invoice.currentOutstanding,confirmation.invoice.currency)],['Payment Amount',money(Number(confirmation.values.amount),confirmation.invoice.currency)],['Payment Method',methodLabel(confirmation.values.method)],['Payment Date',confirmation.values.date],['Reference',confirmation.values.reference || confirmation.values.chequeNumber],
    ] : []} />
  </PaymentShell>;
}
