import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { DashboardErrorState } from '../../components/dashboard/DashboardStates';
import { useEffect, useRef, useState } from 'react';
import { useDraftState, useFormDraft } from '../../context/FormDraftContext';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import ListItemIcon from '@mui/material/ListItemIcon';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import TextField from '@mui/material/TextField';
import DeleteOutline from '@mui/icons-material/DeleteOutline';
import EditOutlined from '@mui/icons-material/EditOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import { WorkspacePagination } from '../../components/WorkspacePagination';
import { discountScopes, discountTypes, phase5Api, validateDiscountRule } from './services/phase5Api.js';

const blank = { name: '', code: '', description: '', type: 'Percentage', scope: 'Invoice', value: '', minInvoiceAmount: '', maxDiscountAmount: '', startDateUtc: '', endDateUtc: '', applicableRole: '', status: 'Active' };

export function DiscountRules() {
  const draft = useFormDraft('settings:discount-rule-editor');
  const closeEditor = () => { setForm(null); draft.clear(); };
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [result, setResult] = useState({ items: [], totalPages: 0 });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [formError, setFormError] = useState('');
  const [touched, setTouched] = useState({});
  const [form, setForm] = useDraftState('settings:discount-rule-editor', 'form', null);
  const [baseline, setBaseline] = useDraftState('settings:discount-rule-editor', 'baseline', null);
  const [confirm, setConfirm] = useState(null);
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);
  const [revision, setRevision] = useState(0);
  const [toast, setToast] = useState('');
  const [actionsMenu, setActionsMenu] = useState(null);
  useEffect(() => {
    let active = true;
    setLoading(true); setError('');
    phase5Api.getDiscountRules(page, pageSize).then((data) => {
      if (!active) return;
      if (!Array.isArray(data?.items)) throw new Error('The backend returned an unexpected rule list.');
      if (page > 1 && !data.items.length) { setPage(page - 1); return; }
      setResult(data);
    }).catch((failure) => { if (active) setError(failure.message); })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [page, pageSize, revision]);
  const open = (rule = blank) => { const next = { ...blank, ...rule }; setForm(next); setBaseline(next); setTouched({}); setFormError(''); };
  const fieldMaxLengths = { name: 128, code: 64, applicableRole: 64, description: 500 };
  const update = (key, value) => {
    const maxLen = fieldMaxLengths[key];
    const nextValue = (typeof value === 'string' && maxLen) ? value.slice(0, maxLen) : value;
    setForm((current) => ({ ...current, [key]: nextValue }));
  };
  const errors = form ? validateDiscountRule(form) : {};
  const fieldError = (key) => touched[key] ? errors[key] : '';
  const touch = (key) => setTouched((current) => ({ ...current, [key]: true }));
  const dirty = JSON.stringify(form) !== JSON.stringify(baseline);
  const mutate = async (operation, message) => {
    if (lock.current) return;
    lock.current = true; setBusy(true); setFormError('');
    try {
      await operation();
      closeEditor(); setConfirm(null); setToast(message); setRevision((value) => value + 1);
    } catch (failure) { setFormError(failure.message); }
    finally { lock.current = false; setBusy(false); }
  };
  return <Paper className="settings-panel settings-full" elevation={0} sx={{ mb: 2 }}>
    <div className="settings-panel-heading"><div><h2>Discount Rules</h2><p>Manage individual discount codes and their limits. These rules do not configure organization-wide permissions.</p></div><Button variant="contained" disabled={busy} onClick={() => open()}>Add Rule</Button></div>
    {loading ? <div className="settings-empty">Loading discount rules...</div> : error ? <DashboardErrorState title="Unable to load discount rules" message={error} onRetry={() => setRevision((value) => value + 1)} /> : (result.items.length ? <>
      <div className="settings-table-wrap ibms-table-frame"><table className="settings-table"><thead><tr><th>Name / Code</th><th>Type</th><th>Application Level</th><th>Value</th><th>Maximum Amount</th><th>Applicable Role</th><th>Status</th><th>Actions</th></tr></thead><tbody>
        {result.items.map((rule) => <tr key={rule.id}><td><strong>{rule.name}</strong><small className="settings-cell-note">{rule.code}</small></td><td>{discountTypes[rule.type] || rule.type}</td><td>{discountScopes[rule.scope] || rule.scope}</td><td>{rule.type === 'Percentage' ? `${rule.value}%` : `₹${rule.value}`}</td><td>{rule.maxDiscountAmount != null ? `₹${rule.maxDiscountAmount}` : 'Not set'}</td><td>{rule.applicableRole || 'Not restricted'}</td><td><span className={`settings-status ${String(rule.status).toLowerCase() === 'active' ? 'active' : 'inactive'}`}>{rule.status}</span></td><td><IconButton className="ibms-row-actions-trigger" size="small" aria-label={`Actions for ${rule.name}`} aria-haspopup="menu" aria-expanded={actionsMenu?.rule.id === rule.id} disabled={busy} onClick={(event) => setActionsMenu({ anchor: event.currentTarget, rule })}><MoreVert fontSize="small" /></IconButton></td></tr>)}
      </tbody></table></div><WorkspacePagination
        page={result.pageNumber || page}
        pageSize={result.pageSize || pageSize}
        totalCount={result.totalCount ?? result.items.length}
        itemLabel="discount rules"
        disabled={loading}
        onPageChange={setPage}
        onPageSizeChange={(value) => { setPageSize(value); setPage(1); }}
      />
    </> : <div className="settings-empty">No discount rules configured yet.</div>)}
    <Menu anchorEl={actionsMenu?.anchor} open={Boolean(actionsMenu)} onClose={() => setActionsMenu(null)} PaperProps={{ className: 'ibms-row-actions-menu' }}>
      {actionsMenu && <><MenuItem onClick={() => { open(actionsMenu.rule); setActionsMenu(null); }}><ListItemIcon><EditOutlined fontSize="small" /></ListItemIcon>Edit</MenuItem><MenuItem className="is-destructive" onClick={() => { setConfirm(actionsMenu.rule); setFormError(''); setActionsMenu(null); }}><ListItemIcon><DeleteOutline fontSize="small" /></ListItemIcon>Delete</MenuItem></>}
    </Menu>
    <Dialog className="settings-discount-dialog" open={Boolean(form)} onClose={() => { if (!busy) closeEditor(); }} fullWidth maxWidth="sm"><DialogTitle>{form?.id ? 'Edit Discount Rule' : 'Add Discount Rule'}</DialogTitle><DialogContent dividers>
      {form && <div className="settings-dialog-form">
        {['name', 'code'].map((key) => <TextField size="small" key={key} required label={key === 'name' ? 'Rule Name' : 'Rule Code'} value={form[key]} disabled={busy || (key === 'code' && Boolean(form.id))} onChange={(e) => update(key, e.target.value)} onBlur={() => touch(key)} error={Boolean(fieldError(key))} helperText={fieldError(key)} inputProps={{ maxLength: key === 'name' ? 128 : 64 }} />)}
        {[['type', 'Discount Type', discountTypes], ['scope', 'Application Level', discountScopes]].map(([key, label, choices]) => <TextField size="small" key={key} select label={label} value={form[key]} disabled={busy || Boolean(form.id)} onChange={(e) => update(key, e.target.value)}>{Object.entries(choices).map(([value, text]) => <MenuItem key={value} value={value}>{text}</MenuItem>)}</TextField>)}
        {[['value', 'Value'], ['minInvoiceAmount', 'Minimum Invoice Amount'], ['maxDiscountAmount', 'Maximum Discount Amount']].map(([key, label]) => <TextField size="small" key={key} type="number" required={key === 'value'} label={label} value={form[key] ?? ''} disabled={busy} onChange={(e) => update(key, e.target.value)} onBlur={() => touch(key)} error={Boolean(fieldError(key))} helperText={fieldError(key)} InputProps={key === 'value' && form.type === 'Percentage' ? { endAdornment: <InputAdornment position="end">%</InputAdornment> } : { startAdornment: <InputAdornment position="start">₹</InputAdornment> }} inputProps={{ min: 0, step: 'any' }} />)}
        {['startDateUtc', 'endDateUtc'].map((key) => <TextField size="small" key={key} type="date" label={key === 'startDateUtc' ? 'Start Date (UTC)' : 'End Date (UTC)'} InputLabelProps={{ shrink: true }} value={form[key] ? String(form[key]).slice(0, 10) : ''} disabled={busy} onChange={(e) => update(key, e.target.value)} onBlur={() => touch(key)} error={Boolean(fieldError(key))} helperText={fieldError(key) || 'Optional date in UTC.'} />)}
        <TextField size="small" label="Applicable Role" value={form.applicableRole ?? ''} disabled={busy} onChange={(e) => update('applicableRole', e.target.value)} onBlur={() => touch('applicableRole')} error={Boolean(fieldError('applicableRole'))} helperText={fieldError('applicableRole') || 'Optional backend role name; this does not grant permissions.'} inputProps={{ maxLength: 64 }} />
        {form.id && <TextField size="small" select label="Status" value={form.status} disabled={busy} onChange={(e) => update('status', e.target.value)}>{[...new Set(['Active', 'Inactive', form.status])].map((status) => <MenuItem key={status} value={status}>{status}</MenuItem>)}</TextField>}
        <TextField size="small" label="Description" multiline value={form.description ?? ''} disabled={busy} onChange={(e) => update('description', e.target.value)} onBlur={() => touch('description')} error={Boolean(fieldError('description'))} helperText={fieldError('description')} inputProps={{ maxLength: 500 }} />
      </div>}{formError && <Alert severity="error" sx={{ mt: 2 }}>{formError}</Alert>}
    </DialogContent><DialogActions><Button disabled={busy || !dirty} onClick={() => { setForm({ ...baseline }); setTouched({}); }}>Reset</Button><Button disabled={busy} onClick={closeEditor}>Cancel</Button><Button variant="contained" disabled={busy || !dirty || Object.keys(errors).length > 0} onClick={() => mutate(() => form.id ? phase5Api.updateDiscountRule(form.id, form) : phase5Api.createDiscountRule(form), 'Discount rule saved.')}>{busy ? 'Saving...' : 'Save Changes'}</Button></DialogActions></Dialog>
    <Dialog open={Boolean(confirm)} onClose={() => { if (!busy) setConfirm(null); }}><DialogTitle>Delete Discount Rule?</DialogTitle><DialogContent>Delete {confirm?.name} ({confirm?.code})?{formError && <Alert severity="error">{formError}</Alert>}</DialogContent><DialogActions><Button disabled={busy} onClick={() => setConfirm(null)}>Cancel</Button><Button disabled={busy} color="error" onClick={() => mutate(() => phase5Api.deleteDiscountRule(confirm.id), 'Discount rule deleted.')}>{busy ? 'Deleting...' : 'Delete'}</Button></DialogActions></Dialog>
    <FeedbackSnackbar message={toast} onClose={() => setToast('')} />
  </Paper>;
}
