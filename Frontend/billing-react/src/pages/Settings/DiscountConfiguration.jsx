import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { DashboardErrorState } from '../../components/dashboard/DashboardStates';
import '../../styles/Dashboard.css';
import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { SettingsPageHeader } from './SettingsPageHeader';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import InputAdornment from '@mui/material/InputAdornment';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Select from '@mui/material/Select';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import LocalOfferOutlined from '@mui/icons-material/LocalOfferOutlined';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import RestartAlt from '@mui/icons-material/RestartAlt';
import { DiscountRules } from './DiscountRules';
import { MAX_FIXED_DISCOUNT_AMOUNT, phase5Api, validateDiscountConfiguration, validateRolePermissions } from './services/phase5Api';
import './settings.css';
import { useDraftState, useFormDraft } from '../../context/FormDraftContext';

const blank = { status: 'Active', maximumType: 'Percentage', maximumValue: '', discountType: 'Percentage', applicationLevel: 'Invoice Level', allowLineLevel: false, allowInvoiceLevel: false, enforceMaximum: false, allowManualOverride: false, requireOverrideReason: false, minimumReasonLength: 1, rowVersion: null };
const SwitchRow = ({ label, help, checked, onChange, disabled = false }) => <div className="settings-switch-row"><div><strong>{label}</strong><small>{help}</small></div><Switch checked={Boolean(checked)} onChange={(event) => onChange(event.target.checked)} disabled={disabled} inputProps={{ 'aria-label': label }} /></div>;
const validStatus = (status) => /^(active|inactive)$/i.test(status || '');

export function DiscountConfiguration() {
  const draft = useFormDraft('settings:discounts');
  const [loaded, setLoaded] = useState(false);
  const [maximumTouched, setMaximumTouched] = useState(false);
  const [config, setConfig] = useDraftState('settings:discounts', 'config', blank); const [saved, setSaved] = useState(blank);
  const [roles, setRoles] = useDraftState('settings:discounts', 'roles', []); const [savedRoles, setSavedRoles] = useState([]);
  const [loading, setLoading] = useState(true); const [saving, setSaving] = useState(false); const [savingRoles, setSavingRoles] = useState(false);
  const [error, setError] = useState(''); const [toast, setToast] = useState('');
  const [previewReason, setPreviewReason] = useState(''); const [discountPreview, setDiscountPreview] = useState(''); const [preview, setPreview] = useState(null);
  const requestLock = useRef(false);
  const configErrors = validateDiscountConfiguration(config); const roleErrors = validateRolePermissions(roles, config.maximumType);
  const dirty = JSON.stringify(config) !== JSON.stringify(saved); const rolesDirty = JSON.stringify(roles) !== JSON.stringify(savedRoles);
  const disabled = !loaded || loading || saving || savingRoles;
  const load = async () => {
    setLoading(true); setError('');
    try {
      const [nextConfig, nextRoles] = await Promise.all([phase5Api.getDiscountConfiguration(), phase5Api.getDiscountRolePermissions()]);
      setMaximumTouched(false); setConfig(draft.read('config') ?? nextConfig); setSaved(nextConfig); setRoles(draft.read('roles') ?? nextRoles); setSavedRoles(nextRoles); setLoaded(true);
    } catch (failure) { setError(failure.message); }
    finally { setLoading(false); }
  };
  useEffect(() => { load(); }, []);
  useEffect(() => {
    if (!loaded || !config.enforceMaximum || discountPreview === '' || !Number.isFinite(Number(discountPreview)) || Number(discountPreview) < 0) { setPreview(null); return undefined; }
    let active = true;
    setPreview(null);
    const timer = setTimeout(() => {
      const role = roles.find((item) => item.canApply)?.role;
      phase5Api.validateMaximumDiscount({ role, value: discountPreview, discountType: config.maximumType === 'Percentage' ? 'Percentage' : 'Fixed' }).then((result) => { if (active) setPreview(result); }).catch((failure) => { if (active) setPreview({ isValid: false, message: failure.message }); });
    }, 250);
    return () => { active = false; clearTimeout(timer); };
  }, [loaded, config.maximumType, config.enforceMaximum, discountPreview, roles, saved]);
  const update = (key, value) => {
    if (key === 'maximumValue') setMaximumTouched(true);
    setConfig((current) => ({ ...current, [key]: value }));
  };
  const updateRole = (id, key, value) => setRoles((current) => current.map((role) => role.id === id ? { ...role, [key]: value } : role));
  const save = async () => {
    if (Object.keys(configErrors).length || requestLock.current) return;
    requestLock.current = true; setSaving(true); setError('');
    try { const next = await phase5Api.updateDiscountConfiguration(config); setConfig(next); draft.clear('config'); setSaved(next); setToast('Discount configuration saved.'); }
    catch (failure) { setError(failure.message); }
    finally { requestLock.current = false; setSaving(false); }
  };
  const saveRoles = async () => {
    if (Object.keys(roleErrors).length || requestLock.current) return;
    requestLock.current = true; setSavingRoles(true); setError('');
    try { const next = await phase5Api.updateDiscountRolePermissions(roles); setRoles(next); draft.clear('roles'); setSavedRoles(next); setToast('Role permissions saved.'); }
    catch (failure) { setError(failure.message); }
    finally { requestLock.current = false; setSavingRoles(false); }
  };
  const unitAdornment = config.maximumType === 'Percentage'
    ? { endAdornment: <InputAdornment position="end">%</InputAdornment> }
    : { startAdornment: <InputAdornment position="start">₹</InputAdornment> };
  const previewInvalid = Boolean(preview && !preview.isValid);
  const previewHelperText = preview?.message
    ? (dirty ? `${preview.message} (Preview reflects saved settings — click Save Changes first.)` : preview.message)
    : (dirty ? 'Save changes first to preview updated settings against the backend.' : 'Enter a value to validate against the backend maximum.');
  return <main className="settings-page settings-discount-page"><SettingsPageHeader title="Discount Configuration" description="Control discount limits and who can apply or override them."><Button variant="outlined" startIcon={<RestartAlt />} disabled={disabled || !dirty} onClick={() => { setConfig(saved); draft.clear('config'); setMaximumTouched(false); }}>Reset</Button><Button variant="contained" startIcon={<SaveOutlined />} disabled={disabled || !dirty || Object.keys(configErrors).length > 0} onClick={save}>{saving ? 'Saving...' : 'Save Changes'}</Button></SettingsPageHeader>
    {error && (!loaded ? <DashboardErrorState title="Unable to load discount configuration" message={error} onRetry={load} /> : <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>)}
    {loading ? <div className="settings-empty">Loading discount configuration...</div> : !loaded ? null : <><section className="settings-layout"><Paper className="settings-panel" elevation={0}><div className="settings-panel-heading"><LocalOfferOutlined /><div><h2>Maximum Discount Rules</h2><p>The organization-wide cap for discounts entered by billing users.</p></div></div><div className="settings-form-grid"><TextField size="small" disabled={disabled} select label="Maximum Discount Type" value={config.maximumType} onChange={(e) => update('maximumType', e.target.value)}><MenuItem value="Percentage">Percentage</MenuItem><MenuItem value="Fixed Amount">Fixed Amount</MenuItem></TextField><TextField size="small" disabled={disabled} label="Maximum Discount Value" type="number" value={config.maximumValue} onChange={(e) => update('maximumValue', e.target.value)} onBlur={() => setMaximumTouched(true)} error={(maximumTouched || config.maximumValue !== '') && Boolean(configErrors.maximumValue)} helperText={((maximumTouched || config.maximumValue !== '') && configErrors.maximumValue) || (config.maximumValue !== '' && !configErrors.maximumValue ? `Configured maximum: ${config.maximumType === 'Percentage' ? `${config.maximumValue}%` : `₹${config.maximumValue}`}` : '')} InputProps={unitAdornment} inputProps={{ min: 0, max: config.maximumType === 'Percentage' ? 100 : MAX_FIXED_DISCOUNT_AMOUNT, step: 'any' }} /><div className="settings-select-field"><label htmlFor="discount-status">Configuration status</label><Select size="small" disabled={disabled} id="discount-status" inputProps={{ "aria-label": "Configuration status" }} value={config.status} onChange={(e) => update('status', e.target.value)}>{!validStatus(config.status) && <MenuItem disabled value={config.status}>Unknown ({config.status || 'empty'})</MenuItem>}<MenuItem value="Active">Active</MenuItem><MenuItem value="Inactive">Inactive</MenuItem></Select>{configErrors.status && <span className="settings-field-error">{configErrors.status}</span>}</div></div></Paper>
      <Paper className="settings-panel" elevation={0}><div className="settings-panel-heading"><div><h2>Discount Rule Controls</h2><p>Choose which discount methods are available while creating an invoice.</p></div></div><div className="settings-form-grid"><div className="settings-select-field"><label htmlFor="discount-type">Discount type</label><Select size="small" disabled={disabled} id="discount-type" inputProps={{ "aria-label": "Discount type" }} value={config.discountType} onChange={(e) => update('discountType', e.target.value)}><MenuItem value="Fixed">Fixed</MenuItem><MenuItem value="Percentage">Percentage</MenuItem></Select></div><div className="settings-select-field"><label htmlFor="application-level">Default application level</label><Select size="small" disabled={disabled} id="application-level" inputProps={{ "aria-label": "Default application level" }} value={config.applicationLevel} onChange={(e) => update('applicationLevel', e.target.value)}><MenuItem value="Line Level">Line Level</MenuItem><MenuItem value="Invoice Level">Invoice Level</MenuItem></Select></div></div><div className="settings-switch-list"><SwitchRow disabled={disabled} label="Allow line-level discount" help="Lets users discount an individual invoice item." checked={config.allowLineLevel} onChange={(value) => update('allowLineLevel', value)} /><SwitchRow disabled={disabled} label="Allow invoice-level discount" help="Lets users discount the total invoice." checked={config.allowInvoiceLevel} onChange={(value) => update('allowInvoiceLevel', value)} /><SwitchRow disabled={disabled} label="Enforce maximum discount" help="Blocks values that exceed the configured organization maximum." checked={config.enforceMaximum} onChange={(value) => update('enforceMaximum', value)} /></div>{config.enforceMaximum && <TextField size="small" disabled={disabled} className="settings-preview-input" label="Discount validation preview" type="number" value={discountPreview} onChange={(e) => setDiscountPreview(e.target.value)} error={previewInvalid} helperText={previewHelperText} InputProps={unitAdornment} inputProps={{ min: 0, step: 'any' }} />}</Paper>
      <Paper className="settings-panel settings-full" elevation={0}><div className="settings-panel-heading"><div><h2>Role Permissions</h2><p>Configure which backend roles may apply or override discounts.</p></div><Button variant="contained" disabled={disabled || !rolesDirty || Object.keys(roleErrors).length > 0} onClick={saveRoles}>{savingRoles ? 'Saving...' : 'Save Role Permissions'}</Button></div><div className="settings-table-wrap ibms-table-frame"><table className="settings-table"><thead><tr><th>Role</th><th>Can Apply Discount</th><th>Maximum Allowed ({config.maximumType === 'Percentage' ? '%' : '₹'})</th><th>Can Override Maximum</th><th>Requires Override Reason</th><th>Status</th></tr></thead><tbody>{!roles.length && <tr><td colSpan={6}>No custom roles created yet. Create roles in <Link to="/user-role-administration?tab=roles">User &amp; Role Administration</Link> to configure discount limits for them.</td></tr>}{roles.map((role) => <tr key={role.id}><td><strong>{role.role}</strong></td><td><Switch disabled={disabled} inputProps={{ "aria-label": `Allow ${role.role} to apply discounts` }} checked={role.canApply} onChange={(e) => updateRole(role.id, 'canApply', e.target.checked)} /></td><td><TextField disabled={disabled || !role.canApply} size="small" type="number" value={role.maximum} error={Boolean(roleErrors[role.id])} helperText={roleErrors[role.id]} onChange={(e) => updateRole(role.id, 'maximum', e.target.value)} InputProps={unitAdornment} inputProps={{ min: 0, max: config.maximumType === 'Percentage' ? 100 : MAX_FIXED_DISCOUNT_AMOUNT, step: 'any', 'aria-label': `Maximum discount for ${role.role}` }} /></td><td><Switch disabled={disabled || !role.canApply} inputProps={{ "aria-label": `Allow ${role.role} to override maximum` }} checked={role.canOverride} onChange={(e) => updateRole(role.id, 'canOverride', e.target.checked)} /></td><td><Switch disabled={disabled || !role.canApply || !role.canOverride} inputProps={{ "aria-label": `Require override reason for ${role.role}` }} checked={role.requiresReason} onChange={(e) => updateRole(role.id, 'requiresReason', e.target.checked)} /></td><td><span className={`settings-status ${role.status === 'Active' ? 'active' : 'inactive'}`}>{role.status}</span></td></tr>)}</tbody></table></div></Paper>
      <Paper className="settings-panel settings-full" elevation={0}><div className="settings-panel-heading"><div><h2>Manual Discount Rules / Overrides</h2><p>Define the safeguards used when an authorized user exceeds the usual limit.</p></div></div><div className="settings-switch-list"><SwitchRow disabled={disabled} label="Allow manual override" help="Lets permitted roles exceed the configured maximum." checked={config.allowManualOverride} onChange={(value) => update('allowManualOverride', value)} /><SwitchRow disabled={disabled || !config.allowManualOverride} label="Require override reason" help="Records a reason whenever an override is used." checked={config.requireOverrideReason} onChange={(value) => update('requireOverrideReason', value)} /></div>{config.allowManualOverride && <div className="settings-form-grid settings-preview"><TextField size="small" disabled={disabled || !config.requireOverrideReason} label="Minimum reason length" type="number" value={config.minimumReasonLength} onChange={(e) => update('minimumReasonLength', e.target.value)} error={Boolean(configErrors.minimumReasonLength)} helperText={configErrors.minimumReasonLength} inputProps={{ min: 1, step: 1 }} /><TextField size="small" disabled={disabled || !config.requireOverrideReason} label="Override Reason (preview)" placeholder="Enter reason for exceeding configured discount limit" value={previewReason} onChange={(e) => setPreviewReason(e.target.value)} error={config.requireOverrideReason && previewReason.length > 0 && previewReason.length < Number(config.minimumReasonLength)} helperText={config.requireOverrideReason ? `At least ${config.minimumReasonLength} characters required.` : ''} /></div>}</Paper></section><DiscountRules /></>}<FeedbackSnackbar message={toast} onClose={() => setToast('')} /></main>;
}
