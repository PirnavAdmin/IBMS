import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import AddOutlined from '@mui/icons-material/AddOutlined';
import CalendarTodayOutlined from '@mui/icons-material/CalendarTodayOutlined';
import NotificationsActiveOutlined from '@mui/icons-material/NotificationsActiveOutlined';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import SupportAgentOutlined from '@mui/icons-material/SupportAgentOutlined';
import { getUserFriendlyError } from 'billing-api-client';
import { DashboardErrorState } from '../../components/dashboard/DashboardStates';
import { getCurrentUserRoles } from '../../utils/permissionUtils';
import { errorPresentation } from '../../utils/errorPresentation';
import { subscriptionService } from './subscriptionService';
import '../Settings/settings.css';

export const DEFAULT_SUBSCRIPTION_REMINDER_SETTINGS = {
  remindersEnabled: true,
  reminderDays: [3, 2, 1],
  emailDeliveryEnabled: true,
  webhookDeliveryEnabled: true,
  contactEmail: '',
  contactPhone: '',
  renewalInstructions: '',
};

function normalizeSubscriptionReminders(data = {}) {
  const days = Array.isArray(data.reminderDays) && data.reminderDays.length
    ? [...new Set(data.reminderDays.map(Number).filter((d) => Number.isInteger(d) && d > 0 && d <= 365))].sort((a, b) => b - a)
    : [3, 2, 1];
  return {
    remindersEnabled: Boolean(data.remindersEnabled ?? true),
    reminderDays: days,
    emailDeliveryEnabled: Boolean(data.emailDeliveryEnabled ?? true),
    webhookDeliveryEnabled: Boolean(data.webhookDeliveryEnabled ?? true),
    contactEmail: data.contactEmail || '',
    contactPhone: data.contactPhone || '',
    renewalInstructions: data.renewalInstructions || '',
  };
}

function validateSubscriptionReminders(form) {
  const errors = {};
  if (form.remindersEnabled && (!Array.isArray(form.reminderDays) || form.reminderDays.length === 0)) {
    errors.reminderDays = 'Add at least one reminder interval (days before expiry) when reminders are enabled.';
  }
  if (form.contactEmail && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(form.contactEmail.trim())) {
    errors.contactEmail = 'Enter a valid support contact email address.';
  }
  return errors;
}

export function SubscriptionReminderSettingsPanel({ onSaved, showHeader = true }) {
  const userRoles = getCurrentUserRoles().map((r) => r.toLowerCase());
  const canManage = userRoles.some((r) => ['tenantadmin', 'superadmin', 'admin', 'billingmanager'].includes(r));

  const [form, setForm] = useState(DEFAULT_SUBSCRIPTION_REMINDER_SETTINGS);
  const [saved, setSaved] = useState(DEFAULT_SUBSCRIPTION_REMINDER_SETTINGS);
  const [loaded, setLoaded] = useState(false);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [loadError, setLoadError] = useState('');
  const [saveError, setSaveError] = useState('');
  const [newDay, setNewDay] = useState('');
  const [dayError, setDayError] = useState('');
  const saveLock = useRef(false);

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError('');
    setSaveError('');
    try {
      const res = await subscriptionService.getReminderSettings();
      const raw = res?.data ?? res;
      if (res?.success === false) {
        throw new Error(res?.message || 'Unable to load subscription reminder settings.');
      }
      const normalized = normalizeSubscriptionReminders(raw);
      setForm(normalized);
      setSaved(normalized);
      setLoaded(true);
    } catch (err) {
      setLoadError(errorPresentation(err?.userMessage || (err?.response ? getUserFriendlyError(err) : err?.message)));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    load();
  }, [load]);

  const errors = useMemo(() => validateSubscriptionReminders(form), [form]);
  const hasErrors = Object.keys(errors).length > 0;
  const dirty = useMemo(() => (
    form.remindersEnabled !== saved.remindersEnabled ||
    form.emailDeliveryEnabled !== saved.emailDeliveryEnabled ||
    form.webhookDeliveryEnabled !== saved.webhookDeliveryEnabled ||
    form.contactEmail !== saved.contactEmail ||
    form.contactPhone !== saved.contactPhone ||
    form.renewalInstructions !== saved.renewalInstructions ||
    JSON.stringify(form.reminderDays) !== JSON.stringify(saved.reminderDays)
  ), [form, saved]);

  const updateField = (key, value) => {
    setSaveError('');
    setForm((prev) => ({ ...prev, [key]: value }));
  };

  const addDay = () => {
    const val = Number(newDay);
    if (!Number.isInteger(val) || val < 1 || val > 365) {
      setDayError('Enter a whole number between 1 and 365.');
      return;
    }
    if (form.reminderDays.includes(val)) {
      setDayError(`${val} day${val > 1 ? 's' : ''} is already in the schedule.`);
      return;
    }
    setDayError('');
    const updated = [...form.reminderDays, val].sort((a, b) => b - a);
    updateField('reminderDays', updated);
    setNewDay('');
  };

  const removeDay = (day) => {
    setDayError('');
    updateField('reminderDays', form.reminderDays.filter((d) => d !== day));
  };

  const handleSave = async () => {
    if (!canManage || saveLock.current || !loaded || hasErrors) return;
    saveLock.current = true;
    setSaving(true);
    setSaveError('');
    try {
      const payload = {
        remindersEnabled: Boolean(form.remindersEnabled),
        reminderDays: form.reminderDays,
        emailDeliveryEnabled: Boolean(form.emailDeliveryEnabled),
        webhookDeliveryEnabled: Boolean(form.webhookDeliveryEnabled),
        contactEmail: form.contactEmail.trim(),
        contactPhone: form.contactPhone.trim(),
        renewalInstructions: form.renewalInstructions.trim(),
      };
      const res = await subscriptionService.updateReminderSettings(payload);
      if (res?.success === false) {
        throw new Error(res?.message || 'Unable to save subscription reminder settings.');
      }
      const normalized = normalizeSubscriptionReminders(res?.data ?? res ?? payload);
      setForm(normalized);
      setSaved(normalized);
      onSaved?.('Subscription expiry reminder settings saved.');
    } catch (err) {
      setSaveError(errorPresentation(err?.userMessage || (err?.response ? getUserFriendlyError(err) : err?.message)));
    } finally {
      saveLock.current = false;
      setSaving(false);
    }
  };

  if (loadError) {
    return <DashboardErrorState title="Unable to load subscription reminder settings" message={loadError} onRetry={load} />;
  }

  if (loading) {
    return (
      <section className="settings-panel settings-full">
        <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: 1.5, py: 5 }}>
          <CircularProgress size={22} />
          <span>Loading subscription reminder settings...</span>
        </Box>
      </section>
    );
  }

  const scheduleSummary = form.remindersEnabled
    ? form.reminderDays.length
      ? `Customers will receive expiry reminders ${form.reminderDays.map((d) => `${d} day${d > 1 ? 's' : ''}`).join(', ')} before their subscription expires.`
      : 'No reminder days configured.'
    : 'Automated subscription expiry reminders are currently disabled.';

  return (
    <Box>
      {showHeader && (
        <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 2, mb: 2.5 }}>
          <div>
            <h2 style={{ margin: 0, fontSize: '1.15rem', fontWeight: 700 }}>Subscription Expiry Reminders</h2>
            <p style={{ margin: '4px 0 0', fontSize: '0.88rem', opacity: 0.78 }}>
              Configure automated reminder intervals, email/webhook delivery, and renewal contact details.
            </p>
          </div>
          {canManage && (
            <Button
              variant="contained"
              startIcon={<SaveOutlined />}
              disabled={!loaded || saving || hasErrors || !dirty}
              onClick={handleSave}
            >
              {saving ? 'Saving...' : 'Save Reminder Settings'}
            </Button>
          )}
        </Box>
      )}

      {!canManage && (
        <Alert severity="info" sx={{ mb: 2 }}>
          You have read-only access. TenantAdmin, Admin, or BillingManager permissions are required to update subscription reminder settings.
        </Alert>
      )}

      {saveError && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {saveError}
        </Alert>
      )}

      <div className="settings-layout" style={{ maxWidth: '100%' }}>
        {/* Left Panel: Schedule & Channels */}
        <section className="settings-panel" style={{ display: 'flex', flexDirection: 'column' }}>
          <div className="settings-panel-heading">
            <NotificationsActiveOutlined />
            <div>
              <h2>Expiry Reminder Schedule</h2>
              <p>Choose when and how customers are notified before a software subscription expires.</p>
            </div>
          </div>

          <div className="settings-switch-list">
            <div className="settings-switch-row">
              <div>
                <strong>Enable automatic expiry reminders</strong>
                <small>Trigger reminders on configured days before each active subscription&apos;s expiry date.</small>
              </div>
              <Switch
                checked={Boolean(form.remindersEnabled)}
                onChange={(e) => updateField('remindersEnabled', e.target.checked)}
                disabled={!canManage || saving}
                inputProps={{ 'aria-label': 'Enable automatic expiry reminders' }}
              />
            </div>

            <div className="settings-switch-row">
              <div>
                <strong>Send customer reminder emails</strong>
                <small>Dispatch branded renewal reminder emails to the customer&apos;s primary billing contact.</small>
              </div>
              <Switch
                checked={Boolean(form.emailDeliveryEnabled)}
                onChange={(e) => updateField('emailDeliveryEnabled', e.target.checked)}
                disabled={!canManage || !form.remindersEnabled || saving}
                inputProps={{ 'aria-label': 'Send customer reminder emails' }}
              />
            </div>

            <div className="settings-switch-row">
              <div>
                <strong>Publish outbox &amp; webhook events</strong>
                <small>Emit SubscriptionExpiryReminder trigger events for connected external applications.</small>
              </div>
              <Switch
                checked={Boolean(form.webhookDeliveryEnabled)}
                onChange={(e) => updateField('webhookDeliveryEnabled', e.target.checked)}
                disabled={!canManage || !form.remindersEnabled || saving}
                inputProps={{ 'aria-label': 'Publish outbox and webhook events' }}
              />
            </div>
          </div>

          <Box sx={{ mt: 2.5 }}>
            <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 1 }}>
              <CalendarTodayOutlined fontSize="small" color="primary" />
              <strong style={{ fontSize: '0.88rem' }}>Days Before Expiry</strong>
            </Stack>

            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 1.5 }}>
              {form.reminderDays.length ? (
                form.reminderDays.map((day) => (
                  <Chip
                    key={day}
                    label={`${day} day${day > 1 ? 's' : ''} before`}
                    onDelete={canManage && !saving ? () => removeDay(day) : undefined}
                    color="primary"
                    variant="outlined"
                    sx={{ fontWeight: 600 }}
                  />
                ))
              ) : (
                <span style={{ fontSize: '0.85rem', opacity: 0.7 }}>No reminder days added yet.</span>
              )}
            </Stack>

            {canManage && (
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'flex-start' }}>
                <TextField
                  size="small"
                  type="number"
                  label="Add Days"
                  placeholder="e.g. 7"
                  value={newDay}
                  disabled={!form.remindersEnabled || saving}
                  onChange={(e) => {
                    setNewDay(e.target.value);
                    setDayError('');
                  }}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') {
                      e.preventDefault();
                      addDay();
                    }
                  }}
                  error={Boolean(dayError || errors.reminderDays)}
                  helperText={dayError || errors.reminderDays || 'Enter 1–365 days before expiry'}
                  inputProps={{ min: 1, max: 365, step: 1 }}
                  sx={{ width: { xs: '100%', sm: 210 } }}
                />
                <Button
                  type="button"
                  variant="outlined"
                  startIcon={<AddOutlined />}
                  disabled={!form.remindersEnabled || saving}
                  onClick={addDay}
                  sx={{ height: 40, whiteSpace: 'nowrap' }}
                >
                  Add Interval
                </Button>
              </Stack>
            )}
          </Box>

          <div style={{ marginTop: 'auto', paddingTop: 16 }}>
            <Alert severity={form.remindersEnabled ? 'info' : 'warning'} className="settings-inline-alert" style={{ marginTop: 0 }}>
              {scheduleSummary}
            </Alert>
          </div>
        </section>

        {/* Right Panel: Support & Renewal Instructions */}
        <section className="settings-panel" style={{ display: 'flex', flexDirection: 'column' }}>
          <div className="settings-panel-heading">
            <SupportAgentOutlined />
            <div>
              <h2>Renewal Contact &amp; Instructions</h2>
              <p>Included inside subscription expiry reminder emails sent to customers.</p>
            </div>
          </div>

          <Stack spacing={2}>
            <TextField
              fullWidth
              label="Support Contact Email"
              type="email"
              placeholder="billing-support@company.com"
              value={form.contactEmail}
              disabled={!canManage || saving}
              onChange={(e) => updateField('contactEmail', e.target.value)}
              error={Boolean(errors.contactEmail)}
              helperText={errors.contactEmail || 'Optional support email shown in reminder emails'}
            />

            <TextField
              fullWidth
              label="Support Contact Phone"
              placeholder="+91 98765 43210"
              value={form.contactPhone}
              disabled={!canManage || saving}
              onChange={(e) => updateField('contactPhone', e.target.value)}
              helperText="Optional support phone number shown in reminder emails"
            />

            <TextField
              fullWidth
              multiline
              minRows={4}
              label="Renewal Instructions"
              placeholder="Pay your renewal invoice before the expiry date to avoid service interruption..."
              value={form.renewalInstructions}
              disabled={!canManage || saving}
              onChange={(e) => updateField('renewalInstructions', e.target.value)}
              helperText="Displayed to customers in expiry reminder notifications"
            />
          </Stack>

          {!showHeader && canManage && (
            <Box sx={{ mt: 'auto', pt: 2.5, display: 'flex', justifyContent: 'flex-end' }}>
              <Button
                variant="contained"
                startIcon={<SaveOutlined />}
                disabled={!loaded || saving || hasErrors || !dirty}
                onClick={handleSave}
              >
                {saving ? 'Saving...' : 'Save Subscription Reminders'}
              </Button>
            </Box>
          )}
        </section>
      </div>
    </Box>
  );
}

export default SubscriptionReminderSettingsPanel;
