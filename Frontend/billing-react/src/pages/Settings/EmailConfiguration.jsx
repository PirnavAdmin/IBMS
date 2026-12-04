import { useCallback, useEffect, useMemo, useState } from 'react';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';

// Icons
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import EditOutlined from '@mui/icons-material/EditOutlined';
import EmailOutlined from '@mui/icons-material/EmailOutlined';
import ErrorOutline from '@mui/icons-material/ErrorOutline';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import SendOutlined from '@mui/icons-material/SendOutlined';
import TuneOutlined from '@mui/icons-material/TuneOutlined';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';

import { apiClient, getUserFriendlyError } from 'billing-api-client';
import { useCurrentUser } from '../../hooks/useCurrentUser';
import { getDisplayName } from '../../utils/userDisplay';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import './emailConfiguration.css';

const unwrapApiResponse = (res) => (res && typeof res.success === 'boolean' ? res : res?.data);

const extractErrorMessage = (errOrRes, fallback) => {
  if (!errOrRes) return fallback;
  if (Array.isArray(errOrRes.errors) && errOrRes.errors.length > 0) {
    return errOrRes.errors.filter(Boolean).join(' ');
  }
  if (typeof errOrRes.message === 'string' && errOrRes.message.trim()) {
    return errOrRes.message;
  }
  if (typeof errOrRes.userMessage === 'string' && errOrRes.userMessage.trim()) {
    return errOrRes.userMessage;
  }
  return getUserFriendlyError(errOrRes) || fallback;
};

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export function detectEmailProviderInfo(email) {
  const trimmed = (email || '').trim().toLowerCase();
  const atIndex = trimmed.indexOf('@');
  if (atIndex < 0 || atIndex === trimmed.length - 1) {
    return {
      provider: 'Custom',
      label: 'Standard Email',
      note: 'Enter your @gmail.com, @outlook.com, or business email address.'
    };
  }

  const domain = trimmed.slice(atIndex + 1);
  if (domain === 'gmail.com' || domain === 'googlemail.com') {
    return {
      provider: 'Gmail',
      label: 'Gmail (@gmail.com)',
      note: 'Gmail detected — emails will send using your Gmail sender identity and replies will route to this address.'
    };
  }
  if (
    domain === 'outlook.com' ||
    domain === 'hotmail.com' ||
    domain === 'live.com' ||
    domain === 'msn.com' ||
    domain === 'office365.com'
  ) {
    return {
      provider: 'Office365',
      label: `Outlook / Microsoft (@${domain})`,
      note: 'Outlook / Microsoft detected — emails will send using this Outlook sender identity and replies will route here.'
    };
  }
  if (domain.startsWith('yahoo.') || domain === 'ymail.com') {
    return {
      provider: 'Yahoo',
      label: `Yahoo Mail (@${domain})`,
      note: 'Yahoo Mail detected — emails will send using this Yahoo sender identity.'
    };
  }
  if (domain === 'zoho.com' || domain === 'zohomail.in') {
    return {
      provider: 'Zoho',
      label: `Zoho Mail (@${domain})`,
      note: 'Zoho Mail detected — emails will send using this Zoho sender identity.'
    };
  }
  if (domain.includes('hostinger')) {
    return {
      provider: 'Hostinger',
      label: `Hostinger (@${domain})`,
      note: 'Hostinger email detected — emails will send using this sender identity.'
    };
  }

  return {
    provider: 'Custom',
    label: `Business Domain (@${domain})`,
    note: `Emails will send via IBMS mail delivery using @${domain} as the sender identity.`
  };
}

const APP_PASSWORD_GUIDES = {
  Gmail: {
    title: 'How to get a Gmail App Password',
    steps: [
      'Open your Google Account and go to Security -> How you sign in to Google -> 2-Step Verification (must be turned ON).',
      'Scroll to the bottom and open App passwords (or search "App passwords" in the Google Account search bar).',
      'Enter an app name (e.g., IBMS), click Create, and paste the 16-character code here (spaces are okay).'
    ],
    linkLabel: 'Open Google App Passwords',
    linkUrl: 'https://myaccount.google.com/apppasswords'
  },
  Office365: {
    title: 'How to get an Outlook / Microsoft App Password',
    steps: [
      'Sign in to Microsoft Account Security and open Advanced security options.',
      'Turn Two-step verification ON if it is currently disabled.',
      'Under App passwords, click Create a new app password and paste the generated password here.'
    ],
    linkLabel: 'Open Microsoft Security',
    linkUrl: 'https://account.microsoft.com/security'
  },
  Yahoo: {
    title: 'How to get a Yahoo Mail App Password',
    steps: [
      'Open Yahoo Account Info -> Account Security.',
      'Enable 2-step verification, then click Generate app password (or Manage app passwords).',
      'Enter IBMS as the app name, click Generate, and paste the password here.'
    ],
    linkLabel: 'Open Yahoo Security',
    linkUrl: 'https://login.yahoo.com/account/security'
  },
  Zoho: {
    title: 'How to get a Zoho Mail App Password',
    steps: [
      'Sign in to Zoho Accounts and go to Security -> App Passwords.',
      'Click Generate New Password, label it IBMS, and paste the generated password here.'
    ],
    linkLabel: 'Open Zoho Accounts',
    linkUrl: 'https://accounts.zoho.com/home#security/security_pwd'
  },
  Hostinger: {
    title: 'How to get a Hostinger Email Password',
    steps: [
      'Open Hostinger hPanel -> Emails -> Manage your email domain.',
      'Use your mailbox password (or reset it under Email Accounts) and paste it here.'
    ],
    linkLabel: '',
    linkUrl: ''
  },
  Custom: {
    title: 'How to get an App / Mailbox Password',
    steps: [
      'If you use Gmail or Outlook with 2-Step Verification, generate a dedicated 16-character App Password in Account Security -> App passwords (do not use your normal login password).',
      'If you use a custom domain mailbox (cPanel, Hostinger, Zoho, or Google Workspace), enter the mailbox or App Password configured with your mail provider.'
    ],
    linkLabel: '',
    linkUrl: ''
  }
};

export function getAppPasswordGuide(provider) {
  return APP_PASSWORD_GUIDES[provider] || APP_PASSWORD_GUIDES.Custom;
}

export function EmailConfiguration() {
  const user = useCurrentUser();
  const fallbackUserName = getDisplayName(user) || user?.name || user?.Name || 'Admin';
  const fallbackUserEmail = user?.email || user?.Email || '';

  // Main State
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [togglingMode, setTogglingMode] = useState(false);
  const [testing, setTesting] = useState(false);
  const [config, setConfig] = useState(null);
  const [statusInfo, setStatusInfo] = useState(null);
  const [toastMessage, setToastMessage] = useState('');
  const [pageError, setPageError] = useState('');

  // Modals State
  const [editModalOpen, setEditModalOpen] = useState(false);
  const [testModalOpen, setTestModalOpen] = useState(false);
  const [testRecipient, setTestRecipient] = useState('');
  const [testResult, setTestResult] = useState(null);
  const [showPassword, setShowPassword] = useState(false);
  const [showAppPasswordGuide, setShowAppPasswordGuide] = useState(false);

  // Simplified Form State (No SMTP host/port/username/provider dropdown/transport security exposed)
  const [formData, setFormData] = useState({
    fromName: '',
    fromEmail: '',
    password: '',
    useRegisteredEmail: true
  });
  const [formErrors, setFormErrors] = useState({});

  const fetchSettings = useCallback(async () => {
    try {
      setLoading(true);
      setPageError('');

      const [rawConfigRes, rawStatusRes] = await Promise.all([
        apiClient.get('/api/v1/settings/email'),
        apiClient.get('/api/v1/settings/email/status')
      ]);

      const configRes = unwrapApiResponse(rawConfigRes);
      const statusRes = unwrapApiResponse(rawStatusRes);

      if (configRes?.success && configRes.data) {
        const data = configRes.data;
        setConfig(data);
        setFormData({
          fromName: data.fromName || fallbackUserName,
          fromEmail: data.fromEmail || data.registeredEmail || fallbackUserEmail,
          password: '',
          useRegisteredEmail: data.useRegisteredEmail ?? true
        });
      }

      if (statusRes?.success && statusRes.data) {
        setStatusInfo(statusRes.data);
      }
    } catch (err) {
      setPageError(extractErrorMessage(err, 'Failed to retrieve email sender configuration.'));
    } finally {
      setLoading(false);
    }
  }, [fallbackUserName, fallbackUserEmail]);

  useEffect(() => {
    fetchSettings();
  }, [fetchSettings]);

  const registeredEmail = (config?.registeredEmail || statusInfo?.registeredEmail || fallbackUserEmail || '').trim();
  const customEmail = (config?.fromEmail || '').trim();
  const useRegisteredEmail = config?.useRegisteredEmail ?? statusInfo?.useRegisteredEmail ?? true;

  const modalDomainInfo = useMemo(
    () => detectEmailProviderInfo(formData.fromEmail),
    [formData.fromEmail]
  );

  const normalizedModalEmail = (formData.fromEmail || '').trim().toLowerCase();
  const isKeepingExistingPassword = Boolean(
    config?.hasPasswordConfigured &&
    customEmail &&
    normalizedModalEmail === customEmail.toLowerCase()
  );
  const isDefaultCredentialsEmail = Boolean(
    registeredEmail &&
    normalizedModalEmail === registeredEmail.toLowerCase()
  );
  const appPasswordRequired = Boolean(
    EMAIL_PATTERN.test(normalizedModalEmail) &&
    !isKeepingExistingPassword &&
    !isDefaultCredentialsEmail
  );

  const activeSenderEmail = useRegisteredEmail
    ? (customEmail || registeredEmail || fallbackUserEmail)
    : (registeredEmail || customEmail || fallbackUserEmail);
  const activeSenderName = config?.fromName || fallbackUserName;
  const activeDomainInfo = useMemo(
    () => detectEmailProviderInfo(activeSenderEmail),
    [activeSenderEmail]
  );

  const hasVerifiedCustomEmail = Boolean(
    customEmail &&
    (config?.isVerified || config?.hasPasswordConfigured)
  );

  const validateForm = () => {
    const errors = {};
    if (!formData.fromName.trim()) {
      errors.fromName = 'Sender Display Name is required.';
    }
    if (!formData.fromEmail.trim()) {
      errors.fromEmail = 'Sender Email Address is required.';
    } else if (!EMAIL_PATTERN.test(formData.fromEmail.trim())) {
      errors.fromEmail = 'Enter a valid sender email address.';
    }
    if (appPasswordRequired && !(formData.password || '').trim()) {
      errors.password = 'App Password is required when configuring a custom sender email so outgoing mail shows From: this address.';
    }
    setFormErrors(errors);
    return Object.keys(errors).length === 0;
  };

  const handleEmailChange = (value) => {
    setFormData((prev) => ({ ...prev, fromEmail: value }));
    setFormErrors((prev) => ({ ...prev, fromEmail: undefined, password: undefined, submit: undefined }));
  };

  const handleSaveSubmit = async (e) => {
    e?.preventDefault();
    if (!validateForm()) return;

    try {
      setSaving(true);
      setFormErrors({});
      const normalizedEmail = formData.fromEmail.trim();
      const payload = {
        fromName: formData.fromName.trim(),
        fromEmail: normalizedEmail,
        isEnabled: true,
        useRegisteredEmail: !isDefaultCredentialsEmail
      };
      if ((formData.password || '').trim()) {
        payload.password = formData.password.trim();
      }

      const rawResponse = await apiClient.put('/api/v1/settings/email', payload);
      const response = unwrapApiResponse(rawResponse);
      if (response?.success) {
        setToastMessage(response.message || 'Email sender settings saved successfully.');
        setEditModalOpen(false);
        await fetchSettings();
      } else {
        setFormErrors({ submit: extractErrorMessage(response, 'Failed to save email settings.') });
      }
    } catch (err) {
      setFormErrors({ submit: extractErrorMessage(err, 'Failed to save email configuration.') });
    } finally {
      setSaving(false);
    }
  };

  const handleToggleSenderMode = async (e) => {
    const nextUseRegistered = Boolean(e.target.checked);
    if (nextUseRegistered && !hasVerifiedCustomEmail && !customEmail) {
      setPageError('');
      openEditModalForCustom();
      return;
    }

    try {
      setTogglingMode(true);
      setPageError('');
      const rawResponse = await apiClient.put('/api/v1/settings/email/status', {
        isEnabled: true,
        useRegisteredEmail: nextUseRegistered
      });
      const response = unwrapApiResponse(rawResponse);
      if (response?.success) {
        setToastMessage(
          response.message ||
          (nextUseRegistered
            ? 'All workspace emails will now send from your registered email.'
            : 'All workspace emails will now send from your verified custom email.')
        );
        await fetchSettings();
      } else {
        setPageError(extractErrorMessage(response, 'Failed to switch sender email mode.'));
      }
    } catch (err) {
      setPageError(extractErrorMessage(err, 'Failed to switch sender email mode.'));
    } finally {
      setTogglingMode(false);
    }
  };

  const handleSendTestMail = async () => {
    if (!testRecipient.trim() || !EMAIL_PATTERN.test(testRecipient.trim())) {
      setTestResult({
        success: false,
        message: 'Please enter a valid recipient email address.'
      });
      return;
    }

    try {
      setTesting(true);
      setTestResult(null);

      const rawResponse = await apiClient.post('/api/v1/settings/email/test', {
        recipientEmail: testRecipient.trim()
      });
      const response = unwrapApiResponse(rawResponse);

      if (response?.success && response?.data?.success !== false) {
        setTestResult({
          success: true,
          message: response.data?.message || response.message || `Test message accepted for delivery to ${testRecipient}.`
        });
        setToastMessage('Test email sent successfully!');
        await fetchSettings();
      } else {
        setTestResult({
          success: false,
          message: extractErrorMessage(response?.data || response, 'Test email delivery failed.')
        });
      }
    } catch (err) {
      setTestResult({
        success: false,
        message: extractErrorMessage(err, 'Failed to dispatch test email.')
      });
    } finally {
      setTesting(false);
    }
  };

  const openEditModal = () => {
    setFormErrors({});
    setShowPassword(false);
    setShowAppPasswordGuide(!config?.hasPasswordConfigured);
    setFormData({
      fromName: config?.fromName || fallbackUserName,
      fromEmail: config?.fromEmail || registeredEmail || fallbackUserEmail,
      password: '',
      useRegisteredEmail: config?.useRegisteredEmail ?? true
    });
    setEditModalOpen(true);
  };

  const openEditModalForCustom = () => {
    setFormErrors({});
    setShowPassword(false);
    setShowAppPasswordGuide(true);
    setFormData({
      fromName: config?.fromName || fallbackUserName,
      fromEmail: (customEmail && customEmail.toLowerCase() !== registeredEmail.toLowerCase()) ? customEmail : '',
      password: '',
      useRegisteredEmail: true
    });
    setEditModalOpen(true);
  };

  const openTestModal = () => {
    setTestRecipient(fallbackUserEmail || activeSenderEmail || '');
    setTestResult(null);
    setTestModalOpen(true);
  };

  const isConfigured = Boolean(activeSenderEmail);
  const isVerified = useRegisteredEmail
    ? Boolean(config?.isVerified || config?.hasPasswordConfigured)
    : Boolean(registeredEmail);
  const verificationBadgeLabel = !useRegisteredEmail
    ? 'Default Relay Ready'
    : config?.isVerified
      ? 'Verified'
      : config?.hasPasswordConfigured
        ? 'App Password Saved'
        : 'App Password Needed';

  return (
    <div className="email-config-container">
      <FeedbackSnackbar message={toastMessage} onClose={() => setToastMessage('')} />

      {pageError && (
        <Alert severity="error" sx={{ borderRadius: '10px' }}>
          {pageError}
        </Alert>
      )}

      {loading ? (
        <div style={{ display: 'flex', justifyContent: 'center', padding: '60px 0' }}>
          <CircularProgress size={36} />
        </div>
      ) : (
        <>
          {/* Card 1: Workspace Mail Sender */}
          <section className="email-card" aria-labelledby="workspace-sender-title">
            <header className="email-card-header">
              <div className="email-card-header-titles">
                <h2 id="workspace-sender-title">Workspace Mail Sender</h2>
                <p>Control which verified email identity sends invoices, quotations, and reminders across all workspace users and roles.</p>
              </div>
            </header>

            <div className="active-sender-meta">
              <EmailOutlined />
              <span>Active Sender</span>
            </div>

            <div className="active-sender-content">
              <div className="active-sender-identity">
                <h3>{activeSenderName}</h3>
                <p className="sender-email-text">{activeSenderEmail || 'No sender email configured'}</p>
              </div>

              <div className="active-sender-badges">
                <span className={`badge-pill ${isConfigured ? 'badge-configured' : 'badge-not-configured'}`}>
                  {isConfigured ? 'Sender Active' : 'Not Configured'}
                </span>
                <span className={`badge-pill ${isVerified ? 'badge-configured' : 'badge-not-configured'}`}>
                  {verificationBadgeLabel}
                </span>
                <span className="badge-pill badge-workspace-default">
                  {useRegisteredEmail ? 'Configured Sender Mode' : 'Default Credentials Mode'}
                </span>
                <span className="badge-pill badge-active-sender">
                  {activeDomainInfo.label}
                </span>
              </div>
            </div>

            <p className="sender-subtext-note">
              {useRegisteredEmail
                ? `Enabled: All workspace users and roles send customer emails from ${customEmail || activeSenderEmail}.`
                : `Disabled: Outgoing emails fall back to the default credentials mail (${registeredEmail || activeSenderEmail}).`}
            </p>

            <div className="active-sender-actions">
              <Button
                variant="outlined"
                startIcon={<EmailOutlined />}
                onClick={openTestModal}
                disabled={!isConfigured}
              >
                Send Test Mail
              </Button>
              <Button
                variant="outlined"
                startIcon={<TuneOutlined />}
                onClick={openEditModal}
              >
                Change Sender
              </Button>
            </div>

            {/* Sender Mode Toggle & Summary */}
            <div className="sender-details-section">
              <div
                style={{
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'space-between',
                  gap: '16px',
                  flexWrap: 'wrap',
                  padding: '14px 16px',
                  backgroundColor: '#f8fafc',
                  border: '1px solid #e2e8f0',
                  borderRadius: '10px',
                  marginBottom: '16px'
                }}
              >
                <div>
                  <div style={{ fontWeight: 700, color: '#0f172a', fontSize: '0.92rem' }}>
                    Send Emails Using Configured Sender Email
                  </div>
                  <div style={{ color: '#64748b', fontSize: '0.82rem', marginTop: '2px' }}>
                    {useRegisteredEmail
                      ? `ON: Workspace emails (for you and all created users) send from ${customEmail || registeredEmail || 'configured sender'}.`
                      : `OFF: Workspace emails fall back to default credentials mail (${registeredEmail || 'system default'}).`}
                  </div>
                </div>
                <FormControlLabel
                  sx={{ mr: 0 }}
                  control={
                    <Switch
                      checked={Boolean(useRegisteredEmail)}
                      onChange={handleToggleSenderMode}
                      disabled={togglingMode}
                      color="primary"
                      inputProps={{ 'aria-label': 'Send emails from registered email' }}
                    />
                  }
                  label={
                    <span style={{ fontSize: '0.85rem', fontWeight: 600 }}>
                      {useRegisteredEmail ? 'Configured Sender' : 'Default Credentials'}
                    </span>
                  }
                />
              </div>

              <div className="sender-details-strip">
                <div className="sender-detail-capsule">
                  <span className="detail-label">Mail Provider</span>
                  <span className="detail-value">{activeDomainInfo.label}</span>
                </div>
                <div className="sender-detail-capsule">
                  <span className="detail-label">Configured Sender Email</span>
                  <span className="detail-value">{hasVerifiedCustomEmail ? customEmail : (customEmail || 'Not Set')}</span>
                </div>
                <div className="sender-detail-capsule">
                  <span className="detail-label">Default Credentials Email</span>
                  <span className="detail-value">{registeredEmail || 'Not Set'}</span>
                </div>
              </div>
            </div>
          </section>

          {/* Card 2: Sender Identity Details (Simplified — no raw SMTP host/port/password) */}
          <section className="email-card" aria-labelledby="smtp-config-title">
            <header className="email-card-header">
              <div className="email-card-header-titles">
                <h2 id="smtp-config-title">Sender Identity &amp; Routing</h2>
                <p>Manage display name and authenticate custom sender emails directly using an App Password.</p>
              </div>
              <div style={{ display: 'flex', alignItems: 'center', gap: '12px' }}>
                <span className={`badge-pill ${isConfigured ? 'badge-configured' : 'badge-not-configured'}`}>
                  {useRegisteredEmail ? 'Using Configured Sender' : 'Using Default Mail'}
                </span>
                <Tooltip title="Edit Sender Identity">
                  <IconButton onClick={openEditModal} size="small" aria-label="Edit Sender Identity">
                    <EditOutlined fontSize="small" />
                  </IconButton>
                </Tooltip>
              </div>
            </header>

            <div className="smtp-details-grid">
              <div className="smtp-detail-row">
                <span className="row-label">Sender Display Name</span>
                <span className="row-value">{activeSenderName}</span>
              </div>
              <div className="smtp-detail-row">
                <span className="row-label">Active Sender Email</span>
                <span className="row-value">{activeSenderEmail || 'Not Configured'}</span>
              </div>
              <div className="smtp-detail-row">
                <span className="row-label">Detected Email Service</span>
                <span className="row-value">{activeDomainInfo.label}</span>
              </div>
              <div className="smtp-detail-row">
                <span className="row-label">Default Credentials Email</span>
                <span className="row-value">{registeredEmail || 'Not Configured'}</span>
              </div>
              <div className="smtp-detail-row">
                <span className="row-label">Authentication</span>
                <span className="row-value">
                  {config?.hasPasswordConfigured
                    ? 'App Password Encrypted'
                    : useRegisteredEmail
                      ? 'App Password Not Saved (Add to send directly)'
                      : 'Default System Relay'}
                </span>
              </div>
            </div>

            {config?.lastTestedAtUtc && (
              <div style={{ marginTop: '20px' }}>
                <Alert
                  severity={config.lastTestStatus === 'Success' ? 'success' : 'warning'}
                  icon={config.lastTestStatus === 'Success' ? <CheckCircleOutline /> : <ErrorOutline />}
                  sx={{ borderRadius: '10px' }}
                >
                  <strong>Last Test Mail ({new Date(config.lastTestedAtUtc).toLocaleString()}):</strong>{' '}
                  {config.lastTestStatus === 'Success'
                    ? 'Test email accepted and verified.'
                    : config.lastTestError || 'Last test mail failed.'}
                </Alert>
              </div>
            )}
          </section>
        </>
      )}

      {/* Edit Sender Identity Dialog */}
      <Dialog
        open={editModalOpen}
        onClose={() => !saving && setEditModalOpen(false)}
        maxWidth="sm"
        fullWidth
        className="smtp-edit-dialog"
      >
        <DialogTitle sx={{ fontWeight: 700, fontSize: '1.2rem', pb: 1 }}>
          Configure Sender Identity
        </DialogTitle>
        <DialogContent dividers>
          {formErrors.submit && (
            <Alert severity="error" sx={{ mb: 2, borderRadius: '8px' }}>
              {formErrors.submit}
            </Alert>
          )}

          <div className="provider-preset-card" style={{ marginBottom: 16 }}>
            <span>Routing Detection: </span>
            <strong>{modalDomainInfo.label}</strong> — {modalDomainInfo.note}
          </div>

          <form id="smtp-edit-form" onSubmit={handleSaveSubmit} style={{ display: 'flex', flexDirection: 'column', gap: '16px' }}>
            <TextField
              label="Sender Display Name"
              value={formData.fromName}
              onChange={(e) => setFormData({ ...formData, fromName: e.target.value })}
              error={Boolean(formErrors.fromName)}
              helperText={formErrors.fromName || 'Displayed as the sender name in customer emails'}
              placeholder="e.g. ACME Tech Corp"
              size="small"
              required
              fullWidth
              disabled={saving}
            />

            <TextField
              label="Sender Email Address"
              type="email"
              value={formData.fromEmail}
              onChange={(e) => handleEmailChange(e.target.value)}
              error={Boolean(formErrors.fromEmail)}
              helperText={
                formErrors.fromEmail ||
                (isDefaultCredentialsEmail
                  ? 'Uses system default credentials — no password required.'
                  : 'Emails sent while the toggle is enabled will show From: this address.')
              }
              placeholder="billing@company.com or you@gmail.com"
              size="small"
              required
              fullWidth
              disabled={saving}
            />

            {!isDefaultCredentialsEmail && (() => {
              const guide = getAppPasswordGuide(modalDomainInfo.provider);
              return (
                <div style={{ display: 'flex', flexDirection: 'column', gap: '10px' }}>
                  <TextField
                    label="App Password"
                    type={showPassword ? 'text' : 'password'}
                    value={formData.password}
                    onChange={(e) => {
                      setFormData({ ...formData, password: e.target.value });
                      setFormErrors((prev) => ({ ...prev, password: undefined, submit: undefined }));
                    }}
                    error={Boolean(formErrors.password)}
                    helperText={
                      formErrors.password ||
                      (isKeepingExistingPassword
                        ? 'Leave blank to keep your currently saved App Password, or enter a new one to replace it.'
                        : 'Required so customer emails literally show From: this email.')
                    }
                    placeholder={isKeepingExistingPassword ? 'Leave blank to keep saved password' : '16-character App Password'}
                    size="small"
                    required={appPasswordRequired}
                    fullWidth
                    disabled={saving}
                    inputProps={{ 'aria-label': 'App Password' }}
                    InputProps={{
                      endAdornment: (
                        <InputAdornment position="end">
                          <Tooltip title="Click for step-by-step instructions on how to get an App Password">
                            <IconButton
                              size="small"
                              edge="end"
                              onClick={() => setShowAppPasswordGuide((prev) => !prev)}
                              color={showAppPasswordGuide ? 'primary' : 'default'}
                              aria-label="App Password Info"
                              aria-expanded={showAppPasswordGuide}
                            >
                              <InfoOutlined fontSize="small" />
                            </IconButton>
                          </Tooltip>
                          <IconButton
                            size="small"
                            edge="end"
                            onClick={() => setShowPassword((prev) => !prev)}
                            aria-label={showPassword ? 'Hide password' : 'Show password'}
                          >
                            {showPassword ? <VisibilityOff fontSize="small" /> : <Visibility fontSize="small" />}
                          </IconButton>
                        </InputAdornment>
                      )
                    }}
                  />

                  <div style={{ display: 'flex', justifyContent: 'flex-start' }}>
                    <Button
                      type="button"
                      size="small"
                      onClick={() => setShowAppPasswordGuide((prev) => !prev)}
                      sx={{ textTransform: 'none', px: 0.5, fontSize: '0.8rem' }}
                    >
                      {showAppPasswordGuide ? 'Hide App Password guide' : 'How to get an App Password?'}
                    </Button>
                  </div>

                  {showAppPasswordGuide && (
                    <Alert
                      severity="info"
                      icon={<InfoOutlined fontSize="small" />}
                      sx={{ borderRadius: '8px', fontSize: '0.82rem', '& .MuiAlert-message': { width: '100%' } }}
                    >
                      <strong style={{ display: 'block', marginBottom: 6 }}>{guide.title}</strong>
                      <ol style={{ margin: 0, paddingLeft: '18px', display: 'flex', flexDirection: 'column', gap: '4px' }}>
                        {guide.steps.map((step, idx) => (
                          <li key={idx}>{step}</li>
                        ))}
                      </ol>
                      {guide.linkUrl && (
                        <div style={{ marginTop: 8 }}>
                          <a
                            href={guide.linkUrl}
                            target="_blank"
                            rel="noopener noreferrer"
                            style={{ fontWeight: 600, color: '#0369a1', textDecoration: 'underline' }}
                          >
                            {guide.linkLabel} &rarr;
                          </a>
                        </div>
                      )}
                    </Alert>
                  )}
                </div>
              );
            })()}
          </form>
        </DialogContent>
        <DialogActions sx={{ px: 3, py: 2 }}>
          <Button onClick={() => setEditModalOpen(false)} disabled={saving} color="inherit">
            Cancel
          </Button>
          <Button
            type="submit"
            form="smtp-edit-form"
            variant="contained"
            disabled={saving}
            startIcon={saving ? <CircularProgress size={16} color="inherit" /> : null}
          >
            {saving ? 'Saving...' : 'Save Configuration'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Send Test Mail Dialog */}
      <Dialog
        open={testModalOpen}
        onClose={() => !testing && setTestModalOpen(false)}
        maxWidth="sm"
        fullWidth
      >
        <DialogTitle sx={{ fontWeight: 700, fontSize: '1.2rem', pb: 1 }}>
          Send Test Mail
        </DialogTitle>
        <DialogContent dividers>
          <p style={{ fontSize: '0.875rem', color: '#64748b', marginTop: 0, marginBottom: 16 }}>
            Send a diagnostic test email using your active sender (<strong>{activeSenderName}</strong> — {activeSenderEmail || 'unconfigured'}).
          </p>

          {testResult && (
            <Alert
              severity={testResult.success ? 'success' : 'error'}
              icon={testResult.success ? <CheckCircleOutline /> : <ErrorOutline />}
              sx={{ mb: 2, borderRadius: '8px' }}
            >
              {testResult.message}
            </Alert>
          )}

          <TextField
            label="Recipient Email Address"
            type="email"
            value={testRecipient}
            onChange={(e) => setTestRecipient(e.target.value)}
            placeholder="your-email@domain.com"
            size="small"
            fullWidth
            required
            disabled={testing}
            helperText="We will send a diagnostic test message to this mailbox."
          />
        </DialogContent>
        <DialogActions sx={{ px: 3, py: 2 }}>
          <Button onClick={() => setTestModalOpen(false)} disabled={testing} color="inherit">
            Close
          </Button>
          <Button
            onClick={handleSendTestMail}
            variant="contained"
            disabled={testing || !testRecipient.trim()}
            startIcon={testing ? <CircularProgress size={16} color="inherit" /> : <SendOutlined />}
          >
            {testing ? 'Sending...' : 'Send Test Mail'}
          </Button>
        </DialogActions>
      </Dialog>
    </div>
  );
}

export default EmailConfiguration;
