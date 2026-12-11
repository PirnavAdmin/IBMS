import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControl from '@mui/material/FormControl';
import InputLabel from '@mui/material/InputLabel';
import MenuItem from '@mui/material/MenuItem';
import Select from '@mui/material/Select';
import Step from '@mui/material/Step';
import StepLabel from '@mui/material/StepLabel';
import Stepper from '@mui/material/Stepper';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import { creditNoteService } from '../CreditNotes/services/creditNoteService';
import { CreditNoteStatusBadge } from '../CreditNotes/components/CreditNoteStatusBadge';
import { WorkspacePagination } from '../../components/WorkspacePagination';
import { money, formatDate } from '../CreditNotes/utils/creditNoteCalculations';
import '../CreditNotes/styles/credit-notes.css';
import './customer-credit-note-requests.css';

const reasons = ['Goods Returned', 'Damaged Product', 'Defective Product', 'Service Not Delivered', 'Service Deficiency', 'Service Cancellation', 'Incorrect Quantity', 'Incorrect Price', 'Duplicate Billing', 'Excess Billing', 'Tax Correction', 'Other'];
const words = value => (String(value || '').trim().match(/[\p{L}\p{N}]+/gu) || []).filter(word => word.length >= 2 && /\p{L}/u.test(word));

export function CustomerCreditNoteRequests() {
  const client = useQueryClient();
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [formOpen, setFormOpen] = useState(false);
  const [detailId, setDetailId] = useState(null);
  const [step, setStep] = useState(0);
  const [invoiceId, setInvoiceId] = useState('');
  const [type, setType] = useState('Partial');
  const [quantities, setQuantities] = useState({});
  const [reason, setReason] = useState('');
  const [explanation, setExplanation] = useState('');
  const [comments, setComments] = useState('');
  const [reference, setReference] = useState('');
  const [validation, setValidation] = useState('');
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [notice, setNotice] = useState('');

  const requests = useQuery({ queryKey: ['myCreditNoteRequests', page, pageSize], queryFn: () => creditNoteService.listMyCustomerRequests({ page, pageSize }) });
  const invoices = useQuery({ queryKey: ['customerCreditEligibleInvoices'], queryFn: () => creditNoteService.getInvoices(), enabled: formOpen });
  const detail = useQuery({ queryKey: ['myCreditNoteRequest', detailId], queryFn: () => creditNoteService.getMyCustomerRequest(detailId), enabled: Boolean(detailId) });
  const selectedInvoice = invoices.data?.find(invoice => String(invoice.id) === String(invoiceId));
  const selectedItems = useMemo(() => (selectedInvoice?.items || []).map(line => ({
    ...line,
    requestedQuantity: type === 'Full' ? Number(line.remainingQuantity) : Math.min(Number(quantities[line.invoiceItemId] || 0), Number(line.remainingQuantity)),
  })).filter(line => line.requestedQuantity > 0), [selectedInvoice, type, quantities]);
  const estimatedTotal = selectedItems.reduce((sum, line) => {
    const base = Number(line.remainingEligibleAmount || line.totalAmount || 0);
    const qty = Number(line.remainingQuantity || line.quantity || 0);
    return sum + (qty > 0 ? base * line.requestedQuantity / qty : 0);
  }, 0);
  const requestLoadError = requests.error?.status === 404
    ? 'This billing API does not have the customer request endpoint yet. Rebuild and restart it with the latest backend changes, then retry.'
    : requests.error?.message?.includes('temporarily unavailable')
      ? 'The billing service is not responding. Check that the billing API is running, then try again.'
      : requests.error?.message || 'Your requests could not be loaded. Please try again.';

  const createRequest = useMutation({
    mutationFn: () => creditNoteService.createCustomerRequest({
      invoiceId: Number(invoiceId), type, reason,
      notes: [explanation.trim(), comments.trim() ? `Additional comments: ${comments.trim()}` : '', reference.trim() ? `Customer reference: ${reference.trim()}` : ''].filter(Boolean).join('\n'),
      idempotencyKey: globalThis.crypto?.randomUUID?.(),
      items: selectedItems.map(line => ({
        invoiceItemId: Number(line.invoiceItemId), productId: line.productId || null,
        description: line.description, quantity: line.requestedQuantity,
        unitPrice: Number(line.unitPrice || 0), discountAmount: Number(line.discountAmount || 0),
        taxType: line.taxType || null, taxRate: Number(line.taxRate || 0), hsnSac: line.code || null,
      })),
    }),
    onSuccess: note => {
      client.invalidateQueries({ queryKey: ['myCreditNoteRequests'] });
      client.invalidateQueries({ queryKey: ['customerCreditEligibleInvoices'] });
      setConfirmOpen(false); setFormOpen(false); setNotice(`Request ${note.number} was submitted for review.`); resetForm();
    },
  });
  const cancelRequest = useMutation({
    mutationFn: id => creditNoteService.cancelMyCustomerRequest(id),
    onSuccess: () => { client.invalidateQueries({ queryKey: ['myCreditNoteRequests'] }); client.invalidateQueries({ queryKey: ['myCreditNoteRequest', detailId] }); setNotice('Your request was cancelled.'); },
  });

  function resetForm() {
    setStep(0); setInvoiceId(''); setType('Partial'); setQuantities({}); setReason(''); setExplanation(''); setComments(''); setReference(''); setValidation(''); createRequest.reset();
  }
  function chooseInvoice(value) { setInvoiceId(value); setQuantities({}); }
  function nextStep() {
    if (step === 0 && !invoiceId) return setValidation('Select an eligible invoice to continue.');
    if (step === 1 && !selectedItems.length) return setValidation('Select at least one item and enter a quantity.');
    if (step === 2 && (!reasons.includes(reason) || words(explanation).length < 2 || explanation.trim().length > 1000)) return setValidation('Choose a reason and enter at least two meaningful words (up to 1000 characters).');
    if (step === 2 && [explanation.trim(), comments.trim() ? `Additional comments: ${comments.trim()}` : '', reference.trim() ? `Customer reference: ${reference.trim()}` : ''].filter(Boolean).join('\n').length > 1000) return setValidation('Explanation, comments, and reference together must fit within 1000 characters.');
    setValidation(''); setStep(value => value + 1);
  }
  function openForm() { resetForm(); setFormOpen(true); }

  return <main className="cn-page customer-credit-requests">
    <header className="cn-page-heading">
      <div><span className="cn-eyebrow">CUSTOMER PORTAL</span><h1>My Credit Note Requests</h1><p>Request a credit for an eligible invoice and track the review status.</p></div>
      <Button variant="contained" onClick={openForm}>Raise Credit Note Request</Button>
    </header>

    {notice && <Alert className="customer-credit-requests__notice" severity="success" onClose={() => setNotice('')}>{notice}</Alert>}
    <section className="cn-list-panel">
      <div className="cn-list-heading"><div><h2>Request history</h2><p>Submitted requests and tenant decisions.</p></div><span className="customer-credit-requests__count">{requests.isError ? '—' : requests.data ? `${requests.data.totalCount} requests` : 'Loading…'}</span></div>
      {requests.isError && <Alert className="customer-credit-requests__error" severity="error" action={<Button color="inherit" onClick={() => requests.refetch()} disabled={requests.isFetching}>{requests.isFetching ? 'Loading…' : 'Retry'}</Button>}>{requestLoadError}</Alert>}
      <TableContainer className="ibms-table-frame cn-table-wrap"><Table aria-label="My credit note requests">
        <TableHead><TableRow>{['Request number', 'Invoice', 'Request date', 'Type', 'Amount', 'Items', 'Reason', 'Status', 'Tenant response', 'Last updated', 'Actions'].map(label => <TableCell key={label}>{label}</TableCell>)}</TableRow></TableHead>
        <TableBody>
          {requests.isPending && <TableRow><TableCell className="customer-credit-requests__table-state" colSpan={11}>Loading your requests…</TableCell></TableRow>}
          {!requests.isPending && !requests.isError && !requests.data?.items.length && <TableRow><TableCell className="customer-credit-requests__table-state" colSpan={11}><strong>No credit note requests yet</strong><span>When you submit a request, its status and updates will appear here.</span></TableCell></TableRow>}
          {requests.data?.items.map(item => <TableRow hover key={item.id}>
            <TableCell><strong>{item.number}</strong></TableCell><TableCell>{item.invoiceNumber}</TableCell><TableCell>{formatDate(item.createdAt || item.date)}</TableCell>
            <TableCell>{item.type}</TableCell><TableCell>{money(item.total, item.currency)}</TableCell><TableCell>{item.itemCount}</TableCell><TableCell>{item.reason}</TableCell><TableCell><CreditNoteStatusBadge status={item.status} /></TableCell><TableCell>{item.rejectionReason || item.approvalRemarks || '—'}</TableCell><TableCell>{formatDate(item.updatedAt || item.createdAt)}</TableCell>
            <TableCell><Button size="small" onClick={() => setDetailId(item.id)}>View</Button>{item.status === 'Pending Approval' && <Button size="small" color="error" disabled={cancelRequest.isPending} onClick={() => cancelRequest.mutate(item.id)}>Cancel</Button>}</TableCell>
          </TableRow>)}
        </TableBody>
      </Table></TableContainer>
      {requests.data?.totalCount > 0 && <WorkspacePagination page={page} pageSize={pageSize} totalCount={requests.data.totalCount} itemLabel="requests" onPageChange={setPage} onPageSizeChange={value => { setPageSize(value); setPage(1); }} />}
    </section>

    <Dialog open={formOpen} onClose={() => !createRequest.isPending && setFormOpen(false)} fullWidth maxWidth="lg" scroll="paper">
      <DialogTitle>Raise Credit Note Request</DialogTitle>
      <DialogContent dividers>
        <Stepper activeStep={step} sx={{ mb: 3 }}>{['Invoice', 'Items', 'Reason', 'Review'].map(label => <Step key={label}><StepLabel>{label}</StepLabel></Step>)}</Stepper>
        {validation && <Alert severity="error" sx={{ mb: 2 }}>{validation}</Alert>}
        {createRequest.isError && <Alert severity="error" sx={{ mb: 2 }}>{createRequest.error.message}</Alert>}
        {step === 0 && <>
          {invoices.isPending && <p>Loading eligible invoices…</p>}
          {invoices.isError && <Alert severity="error" action={<Button onClick={() => invoices.refetch()}>Retry</Button>}>{invoices.error.message}</Alert>}
          {!invoices.isPending && !invoices.isError && !invoices.data?.length && <Alert severity="info">There are no invoices currently eligible for a credit request.</Alert>}
          <TableContainer><Table size="small"><TableHead><TableRow>{['Invoice', 'Date', 'Total', 'Paid', 'Outstanding', 'Previous credits', 'Remaining eligible', 'Status', 'Select'].map(value => <TableCell key={value}>{value}</TableCell>)}</TableRow></TableHead><TableBody>
            {(invoices.data || []).map(invoice => <TableRow key={invoice.id} selected={String(invoiceId) === String(invoice.id)}>
              <TableCell>{invoice.number}</TableCell><TableCell>{formatDate(invoice.date)}</TableCell><TableCell>{money(invoice.total, invoice.currency)}</TableCell><TableCell>{money(invoice.paid, invoice.currency)}</TableCell><TableCell>{money(invoice.currentDue, invoice.currency)}</TableCell><TableCell>{money(invoice.previousCredits, invoice.currency)}</TableCell><TableCell>{money(invoice.remainingAmount, invoice.currency)}</TableCell><TableCell>{invoice.invoiceStatus}</TableCell><TableCell><Button size="small" variant={String(invoiceId) === String(invoice.id) ? 'contained' : 'outlined'} onClick={() => chooseInvoice(invoice.id)}>Select</Button></TableCell>
            </TableRow>)}
          </TableBody></Table></TableContainer>
        </>}
        {step === 1 && <>
          <Alert severity="info" sx={{ mb: 2 }}>Invoice {selectedInvoice?.number} · original invoice values are used to calculate the request.</Alert>
          <FormControl fullWidth sx={{ mb: 2 }}><InputLabel>Credit type</InputLabel><Select label="Credit type" value={type} onChange={event => { setType(event.target.value); setQuantities({}); }}><MenuItem value="Partial">Partial Credit</MenuItem><MenuItem value="Full">Full Credit</MenuItem></Select></FormControl>
          <TableContainer><Table size="small"><TableHead><TableRow>{['Product / service', 'Code', 'Type / period', 'HSN/SAC', 'Original qty', 'Previously credited', 'Available qty', 'Unit price', 'Tax', 'Requested qty', 'Estimated credit'].map(value => <TableCell key={value}>{value}</TableCell>)}</TableRow></TableHead><TableBody>
            {(selectedInvoice?.items || []).map(line => {
              const quantity = type === 'Full' ? Number(line.remainingQuantity) : Number(quantities[line.invoiceItemId] || 0);
              const base = Number(line.remainingEligibleAmount || line.totalAmount || 0);
              const qty = Number(line.remainingQuantity || line.quantity || 0);
              return <TableRow key={line.invoiceItemId}><TableCell>{line.description}</TableCell><TableCell>{line.productCode || '—'}</TableCell><TableCell>{line.itemType}{line.billingCycle ? ` · ${line.billingCycle}` : ''}</TableCell><TableCell>{line.code || '—'}</TableCell><TableCell>{line.originalQuantity}</TableCell><TableCell>{line.previouslyCreditedQuantity}</TableCell><TableCell>{line.remainingQuantity}</TableCell><TableCell>{money(line.unitPrice, selectedInvoice.currency)}</TableCell><TableCell>{line.taxRate == null ? '—' : `${line.taxRate}%`}</TableCell><TableCell>{type === 'Full' ? quantity : <TextField size="small" type="number" value={quantities[line.invoiceItemId] || ''} inputProps={{ min: 0, max: line.remainingQuantity, step: 0.01 }} onChange={event => setQuantities(current => ({ ...current, [line.invoiceItemId]: event.target.value }))} />}</TableCell><TableCell>{money(qty > 0 ? base * quantity / qty : 0, selectedInvoice.currency)}</TableCell></TableRow>;
            })}
          </TableBody></Table></TableContainer>
          <h3>Estimated requested credit: {money(estimatedTotal, selectedInvoice?.currency)}</h3>
        </>}
        {step === 2 && <>
          <FormControl fullWidth sx={{ mb: 2 }}><InputLabel>Reason category</InputLabel><Select label="Reason category" value={reason} onChange={event => setReason(event.target.value)}>{reasons.map(value => <MenuItem key={value} value={value}>{value}</MenuItem>)}</Select></FormControl>
          <TextField fullWidth required multiline minRows={3} maxRows={6} label="Detailed explanation" value={explanation} onChange={event => setExplanation(event.target.value.slice(0, 1000))} helperText={`${words(explanation).length} meaningful words · ${explanation.length}/1000`} sx={{ mb: 2 }} />
          <TextField fullWidth multiline minRows={2} label="Additional comments (optional)" value={comments} onChange={event => setComments(event.target.value.slice(0, 350))} inputProps={{ maxLength: 350 }} />
          <TextField fullWidth label="Reference information (optional)" value={reference} onChange={event => setReference(event.target.value.slice(0, 100))} inputProps={{ maxLength: 100 }} sx={{ mt: 2 }} />
        </>}
        {step === 3 && <>
          <Alert severity="info" sx={{ mb: 2 }}>Review the request before submitting. Submission does not issue a credit note or refund.</Alert>
          <p><strong>Customer:</strong> {selectedInvoice?.customer}</p><p><strong>Invoice:</strong> {selectedInvoice?.number} · {formatDate(selectedInvoice?.date)} · {money(selectedInvoice?.total, selectedInvoice?.currency)}</p>
          <p><strong>Type:</strong> {type} · <strong>Requested credit:</strong> {money(estimatedTotal, selectedInvoice?.currency)}</p>
          <TableContainer><Table size="small"><TableHead><TableRow><TableCell>Product / service</TableCell><TableCell>Original qty</TableCell><TableCell>Requested qty</TableCell><TableCell>Unit price</TableCell><TableCell>Discount</TableCell><TableCell>Tax</TableCell><TableCell>Estimated amount</TableCell></TableRow></TableHead><TableBody>{selectedItems.map(line => { const qty = Number(line.remainingQuantity || line.quantity); const amount = Number(line.remainingEligibleAmount || line.totalAmount || 0) * line.requestedQuantity / Math.max(qty, 1); return <TableRow key={line.invoiceItemId}><TableCell>{line.description}</TableCell><TableCell>{line.originalQuantity}</TableCell><TableCell>{line.requestedQuantity}</TableCell><TableCell>{money(line.unitPrice, selectedInvoice.currency)}</TableCell><TableCell>{money(line.discountAmount, selectedInvoice.currency)}</TableCell><TableCell>{line.taxRate ?? 0}%</TableCell><TableCell>{money(amount, selectedInvoice.currency)}</TableCell></TableRow>; })}</TableBody></Table></TableContainer>
          <p><strong>Reason:</strong> {reason}</p><p><strong>Explanation:</strong> {explanation}</p>{comments && <p><strong>Additional comments:</strong> {comments}</p>}{reference && <p><strong>Reference:</strong> {reference}</p>}
        </>}
      </DialogContent>
      <DialogActions>
        <Button onClick={() => step ? setStep(value => value - 1) : setFormOpen(false)} disabled={createRequest.isPending}>{step ? 'Back' : 'Cancel'}</Button>
        {step < 3 ? <Button variant="contained" onClick={nextStep} disabled={(step === 0 && (invoices.isPending || !invoices.data?.length)) || (step === 1 && !selectedInvoice)}>Next</Button> : <Button variant="contained" disabled={createRequest.isPending} onClick={() => setConfirmOpen(true)}>Submit request</Button>}
      </DialogActions>
    </Dialog>

    <Dialog open={confirmOpen} onClose={() => !createRequest.isPending && setConfirmOpen(false)}>
      <DialogTitle>Submit this credit note request?</DialogTitle><DialogContent>Your request for {money(estimatedTotal, selectedInvoice?.currency)} on invoice {selectedInvoice?.number} will be sent to the billing team for review.</DialogContent>
      <DialogActions><Button onClick={() => setConfirmOpen(false)} disabled={createRequest.isPending}>Back to review</Button><Button variant="contained" onClick={() => createRequest.mutate()} disabled={createRequest.isPending}>{createRequest.isPending ? 'Submitting…' : 'Confirm submission'}</Button></DialogActions>
    </Dialog>

    <Dialog open={Boolean(detailId)} onClose={() => setDetailId(null)} fullWidth maxWidth="md" scroll="paper">
      <DialogTitle>Credit Note Request Details</DialogTitle><DialogContent dividers>
        {detail.isPending && <p>Loading request…</p>}{detail.isError && <Alert severity="error">{detail.error.message}</Alert>}
        {detail.data && <>
          <p><strong>Request:</strong> {detail.data.number} · <CreditNoteStatusBadge status={detail.data.status} /></p>
          <p><strong>Invoice:</strong> {detail.data.invoiceNumber} · {money(detail.data.invoiceTotal, detail.data.currency)} · Paid {money(detail.data.invoicePaid, detail.data.currency)}</p>
          <p><strong>Credit type:</strong> {detail.data.type} · <strong>Requested amount:</strong> {money(detail.data.total, detail.data.currency)}</p>
          <TableContainer><Table size="small"><TableHead><TableRow><TableCell>Product / service</TableCell><TableCell>Code / HSN-SAC</TableCell><TableCell>Original qty</TableCell><TableCell>Previously credited</TableCell><TableCell>Requested qty</TableCell><TableCell>Unit price</TableCell><TableCell>Discount</TableCell><TableCell>Tax</TableCell><TableCell>Credit amount</TableCell></TableRow></TableHead><TableBody>{detail.data.items.map(line => <TableRow key={line.id}><TableCell>{line.description}{line.billingCycle ? ` · ${line.billingCycle}` : ''}</TableCell><TableCell>{line.productCode || line.code || '—'}</TableCell><TableCell>{line.originalQuantity}</TableCell><TableCell>{line.previouslyCreditedQuantity}</TableCell><TableCell>{line.quantity}</TableCell><TableCell>{money(line.unitPrice, detail.data.currency)}</TableCell><TableCell>{money(line.discountAmount, detail.data.currency)}</TableCell><TableCell>{money(line.taxAmount, detail.data.currency)}</TableCell><TableCell>{money(line.totalAmount, detail.data.currency)}</TableCell></TableRow>)}</TableBody></Table></TableContainer>
          <p><strong>Reason:</strong> {detail.data.reason}</p><p><strong>Explanation:</strong> {detail.data.reasonNote}</p>{detail.data.approvalRemarks && <p><strong>Tenant response:</strong> {detail.data.approvalRemarks}</p>}{detail.data.rejectionReason && <Alert severity="error">Rejected: {detail.data.rejectionReason}</Alert>}
          <h3>Status timeline</h3>{detail.data.timeline.map((entry, index) => <p key={`${entry.label}-${index}`}><Chip size="small" label={entry.label} /> {formatDate(entry.timestamp)} · {entry.actor}{entry.reason ? ` · ${entry.reason}` : ''}</p>)}
          {detail.data.refundHistory?.length > 0 && <><h3>Refunds</h3>{detail.data.refundHistory.map(refund => <p key={refund.id}>{refund.refundNumber} · {money(refund.amount, detail.data.currency)} · {refund.method} · {formatDate(refund.date)}</p>)}</>}
        </>}
      </DialogContent><DialogActions>{detail.data?.status === 'Pending Approval' && <Button color="error" disabled={cancelRequest.isPending} onClick={() => cancelRequest.mutate(detailId)}>Cancel request</Button>}<Button onClick={() => setDetailId(null)}>Close</Button></DialogActions>
    </Dialog>
  </main>;
}

export default CustomerCreditNoteRequests;
