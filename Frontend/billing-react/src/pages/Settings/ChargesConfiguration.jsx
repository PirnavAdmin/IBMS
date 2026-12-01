import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { DashboardErrorState } from '../../components/dashboard/DashboardStates';
import '../../styles/Dashboard.css';
import { useEffect, useRef, useState } from 'react';
import { SettingsPageHeader } from './SettingsPageHeader';
import AddOutlined from '@mui/icons-material/AddOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import ToggleOff from '@mui/icons-material/ToggleOff';
import ToggleOn from '@mui/icons-material/ToggleOn';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Select from '@mui/material/Select';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import { formatChargeValue } from './chargeDisplay';
import { validateCharge } from './chargeValidation';
import { phase5Api } from './services/phase5Api';
import './settings.css';
import { useDraftState, useFormDraft } from '../../context/FormDraftContext';

const blankCharge = { name: '', code: '', type: 'Shipping', calculationType: 'Fixed', value: '', taxable: true, description: '', status: 'Active', minInvoiceAmount: '', maxChargeAmount: '', taxCategory: '' };
const chargeTypes = ['Shipping', 'Handling', 'ConvenienceFee', 'LateFee', 'Custom'];
const validStatus = (status) => /^(active|inactive)$/i.test(status || '');

// ChargeConfigurationDto supplies no currency; fixed values remain explicitly unlabelled.

export function ChargesConfiguration() {
  const draft = useFormDraft('settings:charge-editor');
  const closeEditor = () => { setDialog(null); draft.clear(); };
  const requestLock = useRef(false);
  const [charges, setCharges] = useState([]); const [loading, setLoading] = useState(true); const [busy, setBusy] = useState(false); const [apiError, setApiError] = useState(''); const [dialog, setDialog] = useDraftState('settings:charge-editor', 'dialog', null); const [form, setForm] = useDraftState('settings:charge-editor', 'form', blankCharge); const [errors, setErrors] = useState({}); const [confirm, setConfirm] = useState(null); const [toast, setToast] = useState(''); const [actionsMenu, setActionsMenu] = useState(null);
  const load = async () => { setLoading(true); setApiError(''); try { setCharges(await phase5Api.getCharges()); } catch (error) { setApiError(error.message); } finally { setLoading(false); } };
  useEffect(() => { load(); }, []);
  const rememberCharge = (result) => setCharges(current => current.some(item => item.id === result.id) ? current.map(item => item.id === result.id ? result : item) : [...current, result]);
  const openNew = () => { setForm(blankCharge); setErrors({}); setApiError(''); setDialog('new'); };
  const openEdit = (charge) => { setForm({ ...charge, minInvoiceAmount: charge.minInvoiceAmount ?? '', maxChargeAmount: charge.maxChargeAmount ?? '', taxCategory: charge.taxCategory ?? '' }); setErrors({}); setApiError(''); setDialog('edit'); };
  const update = (key, value) => {
    setForm((current) => ({ ...current, [key]: value }));
    setErrors((current) => {
      if (!current[key]) return current;
      const next = { ...current };
      delete next[key];
      return next;
    });
  };
  const submit = async () => {
    const nextErrors = validateCharge(form); setErrors(nextErrors); if (Object.keys(nextErrors).length || requestLock.current) return;
    requestLock.current = true; setBusy(true); setApiError('');
    try { const result = dialog === 'new' ? await phase5Api.createCharge(form) : await phase5Api.updateCharge(form); rememberCharge(result); closeEditor(); setToast(dialog === 'new' ? `${result.name} added.` : `${result.name} updated.`); await load(); }
    catch (error) { setApiError(error.message); }
    finally { requestLock.current = false; setBusy(false); }
  };
  const changeStatus = async () => {
    if (requestLock.current || !confirm) return;
    requestLock.current = true; setBusy(true); setApiError(''); const next = confirm.status === 'Active' ? 'Inactive' : 'Active';
    try { const result = await phase5Api.updateCharge({ ...confirm, status: next }); rememberCharge(result); setConfirm(null); setToast(`${result.name} ${next === 'Active' ? 'activated' : 'deactivated'}.`); await load(); }
    catch (error) { setApiError(error.message); }
    finally { requestLock.current = false; setBusy(false); }
  };
  return <main className="settings-page"><SettingsPageHeader title="Charges Configuration" description="Configure charges for invoices."><Button variant="contained" startIcon={<AddOutlined />} disabled={busy || loading} onClick={openNew}>Add Charge</Button></SettingsPageHeader>
    {apiError && !dialog && !confirm ? <DashboardErrorState title="Unable to load charges" message={apiError} onRetry={load} /> : <section className="settings-panel settings-full"><div className="settings-panel-heading"><div><h2>Configured Charges</h2><p>Shipping, handling, convenience, late fee, and custom charges.</p></div></div>{loading ? <div className="settings-empty">Loading charges...</div> : charges.length ? <div className="settings-table-wrap ibms-table-frame"><table className="settings-table"><thead><tr><th>Charge Name</th><th>Charge Code</th><th>Charge Type</th><th>Calculation</th><th>Value</th><th>Taxable</th><th>Status</th><th>Actions</th></tr></thead><tbody>{charges.map((charge) => <tr key={charge.id}><td><strong>{charge.name}</strong><small className="settings-cell-note">{charge.description}</small></td><td>{charge.code}</td><td>{charge.type}</td><td>{charge.calculationType}</td><td>{formatChargeValue(charge)}{charge.calculationType !== 'Percentage' && <small className="settings-cell-note">Currency not provided</small>}</td><td>{charge.taxable ? 'Yes' : 'No'}</td><td><span className={`settings-status ${charge.status === 'Active' ? 'active' : 'inactive'}`}>{validStatus(charge.status) ? charge.status : `Unknown (${charge.status || 'empty'})`}</span></td><td><IconButton className="ibms-row-actions-trigger" size="small" aria-label={`Actions for ${charge.name}`} aria-haspopup="menu" aria-expanded={actionsMenu?.charge.id === charge.id} disabled={busy || loading} onClick={(event) => setActionsMenu({ anchor: event.currentTarget, charge })}><MoreVert fontSize="small" /></IconButton></td></tr>)}</tbody></table></div> : <div className="settings-empty"><h2>No charges configured yet.</h2><p>Use Add Charge to begin defining your billing rules.</p></div>}</section>}
    <Menu anchorEl={actionsMenu?.anchor} open={Boolean(actionsMenu)} onClose={() => setActionsMenu(null)} PaperProps={{ className: 'ibms-row-actions-menu' }}>
      {actionsMenu && <><MenuItem onClick={() => { openEdit(actionsMenu.charge); setActionsMenu(null); }}><ListItemIcon><EditOutlined fontSize="small" /></ListItemIcon>Edit</MenuItem><MenuItem disabled={!validStatus(actionsMenu.charge.status)} onClick={() => { setApiError(''); setConfirm(actionsMenu.charge); setActionsMenu(null); }}><ListItemIcon>{actionsMenu.charge.status === 'Active' ? <ToggleOff fontSize="small" /> : <ToggleOn fontSize="small" />}</ListItemIcon>{actionsMenu.charge.status === 'Active' ? 'Deactivate' : 'Activate'}</MenuItem></>}
    </Menu>
    <Dialog open={Boolean(dialog)} onClose={() => { if (!busy) closeEditor(); }} fullWidth maxWidth="sm"><DialogTitle>{dialog === 'new' ? 'Add Charge' : 'Edit Charge'}</DialogTitle><DialogContent dividers><fieldset disabled={busy} style={{ border: 0, padding: 0, margin: 0 }}><div className="settings-dialog-form"><TextField autoFocus required label="Charge Name" value={form.name} onChange={(e) => update('name', e.target.value)} error={Boolean(errors.name)} helperText={errors.name} /><TextField required label="Charge Code" value={form.code} onChange={(e) => update('code', e.target.value)} error={Boolean(errors.code)} helperText={errors.code} inputProps={{ maxLength: 64 }} /><div className="settings-select-field"><label htmlFor="charge-type">Charge Type *</label><Select id="charge-type" inputProps={{ "aria-label": "Charge Type" }} value={form.type} onChange={(e) => update('type', e.target.value)} error={Boolean(errors.type)}>{chargeTypes.map((type) => <MenuItem key={type} value={type}>{type}</MenuItem>)}</Select></div><div className="settings-select-field"><label htmlFor="calculation-type">Calculation Type *</label><Select id="calculation-type" inputProps={{ "aria-label": "Calculation Type" }} value={form.calculationType} onChange={(e) => update('calculationType', e.target.value)}>{['Fixed', 'Percentage'].map((type) => <MenuItem key={type} value={type}>{type}</MenuItem>)}</Select></div><TextField required label={`Value${form.calculationType === 'Percentage' ? ' (%)' : ' (amount)'}`} type="number" value={form.value} onChange={(e) => update('value', e.target.value)} error={Boolean(errors.value)} helperText={errors.value} inputProps={{ min: 0, max: form.calculationType === 'Percentage' ? 100 : undefined, step: 'any' }} />{[['minInvoiceAmount', 'Minimum Invoice Amount', 'Apply this charge only when the invoice subtotal reaches this amount.'], ['maxChargeAmount', 'Maximum Charge Amount', 'Limit the calculated charge to this amount.']].map(([key, label, help]) => <TextField key={key} label={label} type="number" value={form[key] ?? ''} onChange={event => update(key, event.target.value)} error={Boolean(errors[key])} helperText={errors[key] || help + ' Optional.'} inputProps={{ min: 0, max: 99999999.99, step: 'any' }} />)}<TextField label="Tax Category" value={form.taxCategory ?? ''} onChange={event => update('taxCategory', event.target.value)} error={Boolean(errors.taxCategory)} helperText={errors.taxCategory || 'Optional tax category for this charge.'} inputProps={{ maxLength: 64 }} /><div className="settings-toggle-field"><FormControlLabel control={<Switch checked={form.taxable} onChange={(e) => update('taxable', e.target.checked)} />} label="Taxable" /><div className="settings-select-field"><label htmlFor="charge-status">Status *</label><Select id="charge-status" inputProps={{ "aria-label": "Status" }} value={form.status} onChange={(e) => update('status', e.target.value)} error={Boolean(errors.status)}>{!validStatus(form.status) && <MenuItem disabled value={form.status}>Unknown ({form.status || 'empty'})</MenuItem>}<MenuItem value="Active">Active</MenuItem><MenuItem value="Inactive">Inactive</MenuItem></Select>{errors.status && <span className="settings-field-error">{errors.status}</span>}</div></div>{!validStatus(form.status) && <Alert severity="warning">This record has an unsupported backend status. Select Active or Inactive before saving.</Alert>}<TextField className="settings-form-span" label="Description" multiline minRows={3} value={form.description} onChange={(e) => update('description', e.target.value)} error={Boolean(errors.description)} helperText={errors.description} /></div></fieldset>{apiError && <Alert severity="error" sx={{ mt: 2 }}>{apiError}</Alert>}</DialogContent><DialogActions><Button disabled={busy} onClick={closeEditor}>Cancel</Button><Button variant="contained" disabled={busy} onClick={submit}>{busy ? 'Saving...' : dialog === 'new' ? 'Add Charge' : 'Save Changes'}</Button></DialogActions></Dialog>
    <Dialog open={Boolean(confirm)} onClose={() => { if (!busy) setConfirm(null); }} fullWidth maxWidth="xs"><DialogTitle>{confirm?.status === 'Active' ? 'Deactivate Charge?' : 'Activate Charge?'}</DialogTitle><DialogContent><p>{confirm?.status === 'Active' ? `Are you sure you want to deactivate ${confirm?.name}?` : `Activate ${confirm?.name}?`}</p>{apiError && <Alert severity="error">{apiError}</Alert>}</DialogContent><DialogActions><Button disabled={busy} onClick={() => setConfirm(null)}>Cancel</Button><Button variant="contained" disabled={busy} color={confirm?.status === 'Active' ? 'error' : 'primary'} onClick={changeStatus}>{confirm?.status === 'Active' ? 'Deactivate' : 'Activate'}</Button></DialogActions></Dialog><FeedbackSnackbar message={toast} onClose={() => setToast('')} /></main>;
}
