import React, { useEffect, useRef, useState } from 'react';
import { Link as RouterLink, useNavigate, useParams } from 'react-router-dom';
import Alert from '@mui/material/Alert';
import AlertTitle from '@mui/material/AlertTitle';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import InputAdornment from '@mui/material/InputAdornment';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import BusinessOutlined from '@mui/icons-material/BusinessOutlined';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import CheckOutlined from '@mui/icons-material/CheckOutlined';
import ErrorOutline from '@mui/icons-material/ErrorOutline';
import LockOutlined from '@mui/icons-material/LockOutlined';
import MailOutline from '@mui/icons-material/MailOutline';
import PersonOutline from '@mui/icons-material/PersonOutline';
import PhoneOutlined from '@mui/icons-material/PhoneOutlined';
import RadioButtonUncheckedOutlined from '@mui/icons-material/RadioButtonUncheckedOutlined';
import VerifiedUserOutlined from '@mui/icons-material/VerifiedUserOutlined';
import { customerApi } from 'billing-api-client';
import { BrandName } from '../../components/BrandName';
import { InvoiceBillingLogo } from '../../components/InvoiceBillingLogo';
import { PasswordVisibilityToggle } from '../../components/PasswordVisibilityToggle';
import { validateFullName } from '../../utils/authValidation';
import '../../styles/Login.css';

const PASSWORD_RULES = [
  ['lower', 'Lowercase letter', 'a-z', (v) => /[a-z]/.test(v)],
  ['upper', 'Uppercase letter', 'A-Z', (v) => /[A-Z]/.test(v)],
  ['number', 'Number', '0-9', (v) => /\d/.test(v)],
  ['special', 'Special character', '@#$', (v) => /[^A-Za-z0-9]/.test(v)],
  ['length', 'At least 8 characters', '8+', (v) => v.length >= 8],
];

export function validateInvitationForm({ fullName, phoneNumber, password, confirmPassword }) {
  const errors = {};
  const nameErr = validateFullName(fullName);
  if (nameErr) errors.fullName = nameErr;

  const trimmedPhone = String(phoneNumber || '').trim();
  const digits = trimmedPhone.replace(/\D/g, '');
  if (!trimmedPhone) {
    errors.phoneNumber = 'Phone number is required.';
  } else if (digits.length < 7 || trimmedPhone.length > 20) {
    errors.phoneNumber = 'Enter a valid phone number (7 to 20 characters).';
  }

  const pwd = String(password || '');
  if (!pwd) {
    errors.password = 'Password is required.';
  } else if (!PASSWORD_RULES.every(([, , , test]) => test(pwd))) {
    errors.password = 'Password must be at least 8 characters and include uppercase, lowercase, number, and special character.';
  }

  if (!confirmPassword) {
    errors.confirmPassword = 'Confirm password is required.';
  } else if (confirmPassword !== password) {
    errors.confirmPassword = 'Passwords do not match.';
  }

  return errors;
}

export const AcceptInvitation = () => {
  const { token } = useParams();
  const navigate = useNavigate();
  const submitLock = useRef(false);
  const redirectTimer = useRef(null);

  const [loading, setLoading] = useState(true);
  const [validation, setValidation] = useState(null);
  const [loadError, setLoadError] = useState('');

  const [fullName, setFullName] = useState('');
  const [phoneNumber, setPhoneNumber] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [showConfirmPassword, setShowConfirmPassword] = useState(false);
  const [passwordFocused, setPasswordFocused] = useState(false);

  const [fieldErrors, setFieldErrors] = useState({});
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState('');
  const [completed, setCompleted] = useState(false);

  useEffect(() => () => clearTimeout(redirectTimer.current), []);

  useEffect(() => {
    let active = true;
    const verify = async () => {
      if (!token?.trim()) {
        if (active) {
          setLoadError('Invalid invitation link.');
          setLoading(false);
        }
        return;
      }

      setLoading(true);
      setLoadError('');
      try {
        const res = await customerApi.validateCustomerInvitation(token.trim());
        const data = res?.data ?? res;
        if (!active) return;
        setValidation(data);
        if (data?.valid) {
          setFullName(data.customerName || '');
          setPhoneNumber(data.phoneNumber || '');
        } else {
          setLoadError(data?.message || 'This invitation link is no longer valid.');
        }
      } catch (err) {
        if (!active) return;
        setLoadError(err?.message || 'Unable to verify invitation link.');
      } finally {
        if (active) setLoading(false);
      }
    };

    void verify();
    return () => { active = false; };
  }, [token]);

  const passwordsMatch =
    Boolean(password) &&
    Boolean(confirmPassword) &&
    PASSWORD_RULES.every(([, , , test]) => test(password)) &&
    password === confirmPassword;

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (submitLock.current || completed || !validation?.valid) return;

    const errors = validateInvitationForm({ fullName, phoneNumber, password, confirmPassword });
    setFieldErrors(errors);
    if (Object.keys(errors).length > 0) return;

    submitLock.current = true;
    setSubmitting(true);
    setSubmitError('');

    try {
      await customerApi.acceptCustomerInvitation(token.trim(), {
        fullName: fullName.trim(),
        email: validation.email,
        phoneNumber: phoneNumber.trim(),
        password,
        confirmPassword,
      });

      setCompleted(true);
      redirectTimer.current = setTimeout(() => {
        navigate('/login', {
          replace: true,
          state: { registeredEmail: validation.email, invitedSuccess: true },
        });
      }, 1500);
    } catch (err) {
      submitLock.current = false;
      setSubmitError(err?.message || 'Unable to complete customer registration.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Box className="billing-auth-login-page">
      <Box className="billing-auth-hero-side">
        <div className="billing-auth-hero-top">
          <div className="billing-auth-brand-wrap">
            <InvoiceBillingLogo tone="auth" size={28} />
            <BrandName />
          </div>
        </div>

        <div className="billing-auth-hero-content">
          <span className="billing-auth-eyebrow">IBMS CUSTOMER PORTAL</span>
          <h1 className="billing-auth-hero-heading">
            Accept your<br />
            portal <span className="billing-auth-story-accent">invitation.</span>
          </h1>
          <p className="billing-auth-hero-sub">
            Complete your customer registration to view products and services, approve quotations, and manage invoices online.
          </p>

          <div className="billing-auth-feature-list">
            <div className="billing-auth-feature-item">
              <span className="billing-auth-feature-check">&#10003;</span>
              <span>Review quotations & pricing clearly</span>
            </div>
            <div className="billing-auth-feature-item">
              <span className="billing-auth-feature-check">&#10003;</span>
              <span>Submit product purchase requests</span>
            </div>
            <div className="billing-auth-feature-item">
              <span className="billing-auth-feature-check">&#10003;</span>
              <span>Track invoices and secure online payments</span>
            </div>
          </div>
        </div>

        <div className="billing-auth-hero-footer">
          <span className="billing-auth-hero-copyright">
            &copy; 2026 IBMS. Built for better business.
          </span>
        </div>
      </Box>

      <Box className="billing-auth-form-side register-form-side">
        <div className="register-form-stack">
          <div className="billing-auth-card register-card">
            <span className="billing-auth-step-tag" />

            <Typography variant="h4" className="billing-auth-form-title">
              Customer Portal Registration
            </Typography>
            <Typography variant="body2" className="billing-auth-form-subtitle">
              {validation?.valid
                ? `Invited by ${validation.tenantName || 'your business workspace'}.`
                : 'Verify your invitation details to create your portal account.'}
            </Typography>

            {loading ? (
              <Box sx={{ py: 5, display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 1.5 }}>
                <CircularProgress size={28} sx={{ color: '#65442E' }} />
                <Typography variant="body2" color="text.secondary">
                  Validating invitation link...
                </Typography>
              </Box>
            ) : loadError || !validation?.valid ? (
              <Stack spacing={2} role="alert" sx={{ mt: 1 }}>
                <Alert severity="error" icon={<ErrorOutline fontSize="small" />} sx={{ borderRadius: 2 }}>
                  <AlertTitle>
                    {validation?.code === 'ALREADY_USED'
                      ? 'Invitation Already Used'
                      : validation?.code === 'EXPIRED'
                        ? 'Invitation Expired'
                        : validation?.code === 'REVOKED'
                          ? 'Invitation Revoked'
                          : 'Invalid Invitation'}
                  </AlertTitle>
                  {loadError || validation?.message}
                </Alert>
                <Button
                  component={RouterLink}
                  to="/login"
                  fullWidth
                  variant="contained"
                  className="billing-auth-submit-btn"
                >
                  Go to Sign in
                </Button>
              </Stack>
            ) : completed ? (
              <Stack spacing={2} role="status" sx={{ mt: 1 }}>
                <Alert severity="success" icon={<VerifiedUserOutlined fontSize="small" />} sx={{ borderRadius: 2 }}>
                  <AlertTitle>Account Created Successfully</AlertTitle>
                  Your Customer Portal account for <strong>{validation.email}</strong> is ready. Redirecting to Sign in...
                </Alert>
                <Button
                  component={RouterLink}
                  to="/login"
                  state={{ registeredEmail: validation.email, invitedSuccess: true }}
                  fullWidth
                  variant="contained"
                  className="billing-auth-submit-btn"
                >
                  Sign in Now
                </Button>
              </Stack>
            ) : (
              <Box component="form" onSubmit={handleSubmit} noValidate>
                {submitError && (
                  <Alert severity="error" onClose={() => setSubmitError('')} sx={{ mb: 2, borderRadius: 2, py: 0.4 }}>
                    {submitError}
                  </Alert>
                )}

                <Stack spacing={1.2}>
                  <Box
                    sx={{
                      p: 1.25,
                      borderRadius: 2,
                      bgcolor: '#FAF4EC',
                      border: '1px solid #E7DBCD',
                      display: 'flex',
                      alignItems: 'center',
                      gap: 1,
                    }}
                  >
                    <BusinessOutlined fontSize="small" sx={{ color: '#65442E' }} />
                    <Typography variant="body2" sx={{ color: '#231914', fontWeight: 600 }}>
                      Workspace: {validation.tenantName}
                    </Typography>
                  </Box>

                  <Box>
                    <label className="billing-auth-input-label" htmlFor="invite-email">
                      Invited email
                    </label>
                    <TextField
                      fullWidth
                      size="small"
                      id="invite-email"
                      value={validation.email || ''}
                      disabled
                      className="billing-auth-input"
                      InputProps={{
                        readOnly: true,
                        startAdornment: (
                          <InputAdornment position="start">
                            <MailOutline fontSize="small" sx={{ color: '#7D6E66' }} />
                          </InputAdornment>
                        ),
                      }}
                    />
                  </Box>

                  <Box>
                    <label className="billing-auth-input-label" htmlFor="invite-fullname">
                      Full name<span className="billing-auth-required" aria-hidden="true"> *</span>
                    </label>
                    <TextField
                      fullWidth
                      size="small"
                      id="invite-fullname"
                      autoComplete="name"
                      required
                      placeholder="Your full name"
                      value={fullName}
                      disabled={submitting}
                      onChange={(e) => {
                        setFullName(e.target.value);
                        if (fieldErrors.fullName) setFieldErrors((prev) => ({ ...prev, fullName: '' }));
                      }}
                      error={Boolean(fieldErrors.fullName)}
                      helperText={fieldErrors.fullName}
                      className="billing-auth-input"
                      InputProps={{
                        startAdornment: (
                          <InputAdornment position="start">
                            <PersonOutline fontSize="small" sx={{ color: '#7D6E66' }} />
                          </InputAdornment>
                        ),
                      }}
                    />
                  </Box>

                  <Box>
                    <label className="billing-auth-input-label" htmlFor="invite-phone">
                      Phone number<span className="billing-auth-required" aria-hidden="true"> *</span>
                    </label>
                    <TextField
                      fullWidth
                      size="small"
                      id="invite-phone"
                      autoComplete="tel"
                      required
                      placeholder="+91 9876543210"
                      value={phoneNumber}
                      disabled={submitting}
                      onChange={(e) => {
                        setPhoneNumber(e.target.value);
                        if (fieldErrors.phoneNumber) setFieldErrors((prev) => ({ ...prev, phoneNumber: '' }));
                      }}
                      error={Boolean(fieldErrors.phoneNumber)}
                      helperText={fieldErrors.phoneNumber}
                      className="billing-auth-input"
                      InputProps={{
                        startAdornment: (
                          <InputAdornment position="start">
                            <PhoneOutlined fontSize="small" sx={{ color: '#7D6E66' }} />
                          </InputAdornment>
                        ),
                      }}
                    />
                  </Box>

                  <Box>
                    <label className="billing-auth-input-label" htmlFor="invite-password">
                      Password<span className="billing-auth-required" aria-hidden="true"> *</span>
                    </label>
                    <TextField
                      fullWidth
                      size="small"
                      id="invite-password"
                      autoComplete="new-password"
                      required
                      type={showPassword ? 'text' : 'password'}
                      placeholder="Create a strong password"
                      value={password}
                      disabled={submitting}
                      onFocus={() => setPasswordFocused(true)}
                      onChange={(e) => {
                        setPassword(e.target.value);
                        if (fieldErrors.password) setFieldErrors((prev) => ({ ...prev, password: '' }));
                      }}
                      error={Boolean(fieldErrors.password)}
                      helperText={fieldErrors.password}
                      className="billing-auth-input"
                      InputProps={{
                        startAdornment: (
                          <InputAdornment position="start">
                            <LockOutlined fontSize="small" sx={{ color: '#7D6E66' }} />
                          </InputAdornment>
                        ),
                        endAdornment: (
                          <InputAdornment position="end">
                            <PasswordVisibilityToggle
                              visible={showPassword}
                              onToggle={() => setShowPassword((prev) => !prev)}
                              inputId="invite-password"
                              label="password"
                              disabled={submitting}
                            />
                          </InputAdornment>
                        ),
                      }}
                    />
                    {(passwordFocused || password.length > 0) && (
                      <ul className="billing-auth-password-checks" aria-label="Password requirements">
                        {PASSWORD_RULES.map(([key, label, symbol, test]) => {
                          const met = test(password);
                          return (
                            <li key={key} className={met ? 'is-met' : ''} aria-label={`${label}: ${met ? 'met' : 'not met'}`}>
                              {met ? <CheckOutlined aria-hidden="true" /> : <RadioButtonUncheckedOutlined aria-hidden="true" />}
                              <span aria-hidden="true">{symbol}</span>
                            </li>
                          );
                        })}
                      </ul>
                    )}
                  </Box>

                  <Box>
                    <label className="billing-auth-input-label" htmlFor="invite-confirm-password">
                      Confirm password<span className="billing-auth-required" aria-hidden="true"> *</span>
                    </label>
                    <TextField
                      fullWidth
                      size="small"
                      id="invite-confirm-password"
                      autoComplete="new-password"
                      required
                      type={showConfirmPassword ? 'text' : 'password'}
                      placeholder="Re-enter your password"
                      value={confirmPassword}
                      disabled={submitting}
                      onChange={(e) => {
                        setConfirmPassword(e.target.value);
                        if (fieldErrors.confirmPassword) setFieldErrors((prev) => ({ ...prev, confirmPassword: '' }));
                      }}
                      error={Boolean(fieldErrors.confirmPassword)}
                      helperText={fieldErrors.confirmPassword}
                      className={`billing-auth-input ${passwordsMatch ? 'is-valid' : ''}`}
                      InputProps={{
                        startAdornment: (
                          <InputAdornment position="start">
                            <LockOutlined fontSize="small" sx={{ color: '#7D6E66' }} />
                          </InputAdornment>
                        ),
                        endAdornment: (
                          <InputAdornment position="end">
                            {passwordsMatch && <CheckCircleOutline className="billing-auth-valid-icon" role="img" aria-label="Passwords match" fontSize="small" />}
                            <PasswordVisibilityToggle
                              visible={showConfirmPassword}
                              onToggle={() => setShowConfirmPassword((prev) => !prev)}
                              inputId="invite-confirm-password"
                              label="confirm password"
                              disabled={submitting}
                            />
                          </InputAdornment>
                        ),
                      }}
                    />
                  </Box>

                  <Button
                    type="submit"
                    fullWidth
                    variant="contained"
                    disabled={submitting}
                    className="billing-auth-submit-btn"
                    sx={{ mt: 1 }}
                  >
                    {submitting ? <CircularProgress size={22} color="inherit" /> : 'Complete Registration'}
                  </Button>
                </Stack>
              </Box>
            )}

            <div className="billing-auth-footer-text" style={{ marginTop: 14 }}>
              Already have an account?{' '}
              <RouterLink to="/login" className="billing-auth-create-link billing-auth-route-button">
                Sign in
              </RouterLink>
            </div>
          </div>
        </div>
      </Box>
    </Box>
  );
};

export default AcceptInvitation;
