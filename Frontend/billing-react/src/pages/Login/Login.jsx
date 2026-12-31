import { loginDestination } from '../Platform/platformAccess';
import { BrandName } from '../../components/BrandName';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import React, { useState, useEffect, useRef } from 'react';
import {
  Link as RouterLink,
  useNavigate,
  useLocation,
} from 'react-router-dom';

import { useForm } from 'react-hook-form';
import { yupResolver } from '@hookform/resolvers/yup';
import * as yup from 'yup';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import CircularProgress from '@mui/material/CircularProgress';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';

import MailOutline from '@mui/icons-material/MailOutline';
import LockOutlined from '@mui/icons-material/LockOutlined';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import VpnKeyOutlined from '@mui/icons-material/VpnKeyOutlined';
import LockResetOutlined from '@mui/icons-material/LockResetOutlined';
import ErrorOutline from '@mui/icons-material/ErrorOutline';
import SendOutlined from '@mui/icons-material/SendOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import VerifiedUserOutlined from '@mui/icons-material/VerifiedUserOutlined';

import { authApi, recordUserActivity } from 'billing-api-client';
import { errorPresentation } from '../../utils/errorPresentation';
import { OtpInputGroup } from '../../components/OtpInputGroup';
import { PasswordVisibilityToggle } from '../../components/PasswordVisibilityToggle';
import { workEmailSchema } from '../../utils/authValidation';

import '../../styles/Login.css';
import { InvoiceBillingLogo } from '../../components/InvoiceBillingLogo';

// ============================================================
// INVOICE BILLING MANAGEMENT SYSTEM LOGO
// ============================================================



// ============================================================
// LOGIN VALIDATION
// ============================================================

const loginIdentifierSchema = yup
  .string()
  .transform((value) => (typeof value === 'string' ? value.trim() : ''))
  .required('Email or username is required')
  .test('valid-identifier', 'Enter a valid email address or username (min 3 characters, no spaces).', (value) => {
    if (!value) return false;
    if (/\s/.test(value)) return false;
    if (value.includes('@')) {
      return workEmailSchema().isValidSync(value);
    }
    return /^[a-zA-Z0-9][a-zA-Z0-9._-]{2,49}$/.test(value);
  });

const loginSchema = yup
  .object({
    email: loginIdentifierSchema,

    password: yup
      .string()
      .required('Password is required'),
  })
  .required();

// ============================================================
// LOGIN COMPONENT
// ============================================================

export const Login = () => {
  const navigate = useNavigate();
  const location = useLocation();

  // ==========================================================
  // AUTHENTICATION STEP
  // login | forgot | otp | reset
  // ==========================================================

  const [authStep, setAuthStep] = useState('login');

  // ==========================================================
  // LOGIN STATE
  // ==========================================================

  const [showPassword, setShowPassword] = useState(false);
  const [rememberMe, setRememberMe] = useState(() => Boolean(localStorage.getItem('billing_remembered_email')));
  const loginLock = useRef(false);
  const recoveryLock = useRef(false);
  const redirectTimer = useRef(null);
  useEffect(() => () => clearTimeout(redirectTimer.current), []);
  const [apiError, setApiError] = useState(() => new URLSearchParams(location.search).get('reason') === 'session-expired' ? 'Your session has timed out. Please log in again.' : null);

  // ==========================================================
  // FORGOT PASSWORD STATE
  // ==========================================================

  const [forgotEmail, setForgotEmail] = useState('');
  const [recoveryError, setRecoveryError] = useState(null);
  const [recoverySuccess, setRecoverySuccess] = useState(null);
  const [recoveryLoading, setRecoveryLoading] = useState(false);

  // ==========================================================
  // OTP STATE
  // ==========================================================

  const [otp, setOtp] = useState([
    '',
    '',
    '',
    '',
    '',
    '',
  ]);

  const [timer, setTimer] = useState(30);

  // ==========================================================
  // RESET PASSWORD STATE
  // ==========================================================

  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');

  const [showNewPassword, setShowNewPassword] = useState(false);
  const [showConfirmPassword, setShowConfirmPassword] =
    useState(false);

  // ==========================================================
  // REACT HOOK FORM
  // ==========================================================

  const {
    register,
    handleSubmit,
    setValue,
    getValues,
    clearErrors,
    formState: {
      errors,
      isSubmitting,
    },
  } = useForm({
    resolver: yupResolver(loginSchema),

    defaultValues: {
      email:
        location.state?.prefillEmail ||
        location.state?.registeredEmail ||
        localStorage.getItem('billing_remembered_email') || '',

      password: '',
    },

    mode: 'onChange',
  });

  const openRegister = (event) => {
    event.preventDefault();
    event.stopPropagation();
    clearErrors();
    setApiError(null);
    navigate('/register');
  };

  // ==========================================================
  // PREFILL EMAIL
  // ==========================================================

  useEffect(() => {
    const prefill =
      location.state?.prefillEmail ||
      location.state?.registeredEmail;

    if (prefill) {
      setValue('email', prefill);
    }
  }, [location.state, setValue]);

  // ==========================================================
  // OTP COUNTDOWN TIMER
  // ==========================================================

  useEffect(() => {
    if (authStep !== 'otp' || timer <= 0) {
      return undefined;
    }

    const interval = setInterval(() => {
      setTimer((currentTimer) => currentTimer - 1);
    }, 1000);

    return () => clearInterval(interval);
  }, [authStep, timer]);

  // ==========================================================
  // LOGIN SUBMIT
  // ==========================================================

  const onSubmitLogin = async (data) => {
    if (loginLock.current) return;
    loginLock.current = true;
    try {
      setApiError(null);

      // ------------------------------------------------------
      // CALL BACKEND LOGIN API
      // ------------------------------------------------------

      const response = await authApi.login({
        email: data.email.trim(),
        password: data.password,
      });



      // ------------------------------------------------------
      // GET TOKEN FROM BACKEND RESPONSE
      // ------------------------------------------------------

      const token =
        response?.token ||
        response?.accessToken ||
        response?.data?.token ||
        response?.data?.accessToken;

      // ------------------------------------------------------
      // TOKEN IS REQUIRED
      // ------------------------------------------------------

      if (!token) {
        throw new Error(
          'Authentication token was not returned by the server.'
        );
      }

      // ------------------------------------------------------
      // SAVE REAL BACKEND TOKEN
      // ------------------------------------------------------

      localStorage.setItem(
        'billing_auth_token',
        token.replace(/^(?:Bearer\s+)+/i, '').trim()
      );
      const refreshToken = response?.refreshToken || response?.data?.refreshToken;
      if (refreshToken) {
        localStorage.setItem('billing_refresh_token', String(refreshToken).trim());
      }
      recordUserActivity();

      // ------------------------------------------------------
      // GET USER FROM BACKEND RESPONSE
      // ------------------------------------------------------

      const user =
        response?.user ||
        response?.data?.user;

      // ------------------------------------------------------
      // SAVE USER
      // ------------------------------------------------------

      if (user) {
        localStorage.setItem(
          'billing_auth_user',
          JSON.stringify({ email: data.email.trim(), ...user })
        );
      }

      // ------------------------------------------------------
      // LOGIN SUCCESS
      // ------------------------------------------------------

      if (rememberMe) localStorage.setItem('billing_remembered_email', data.email.trim());
      else localStorage.removeItem('billing_remembered_email');
      navigate(loginDestination(user));

    } catch (error) {
      console.error('Login failed:', error);

      if (error?.userMessage === 'Network Error' || error?.message === 'Network Error') {
        setApiError(errorPresentation(error));
        return;
      }

      const status = error?.response?.status;

      // ------------------------------------------------------
      // 401 UNAUTHORIZED
      // ------------------------------------------------------

      if (status === 401) {
        setApiError(
          error?.response?.data?.message ||
          'Invalid email/username or password.'
        );

        return;
      }

      // ------------------------------------------------------
      // 404 NOT FOUND
      // ------------------------------------------------------

      if (status === 404) {
        setApiError(
          'Login API endpoint was not found. Please check the backend API URL.'
        );

        return;
      }

      // ------------------------------------------------------
      // 400 BAD REQUEST
      // ------------------------------------------------------

      if (status === 400) {
        setApiError(
          error?.response?.data?.message ||
          'Invalid login request.'
        );

        return;
      }

      // ------------------------------------------------------
      // 403 FORBIDDEN
      // ------------------------------------------------------

      if (status === 403) {
        setApiError(
          error?.response?.data?.message ||
          'You are not authorized to access this application.'
        );

        return;
      }

      // ------------------------------------------------------
      // 500 SERVER ERROR
      // ------------------------------------------------------

      if (status >= 500) {
        setApiError(errorPresentation(error));

        return;
      }

      // ------------------------------------------------------
      // GENERAL ERROR
      // ------------------------------------------------------

      setApiError(
        error?.response?.data?.message ||
        error?.message ||
        'Login failed. Please check your credentials.'
      );

    } finally { loginLock.current = false; }
  };

  // ==========================================================
  // OPEN FORGOT PASSWORD
  // ==========================================================

  const handleOpenForgot = (event) => {
    event.preventDefault();
    event.stopPropagation();

    clearErrors();
    setApiError(null);
    setRecoveryError(null);
    setRecoverySuccess(null);

    const currentEmail = getValues('email');

    if (currentEmail) {
      setForgotEmail(currentEmail);
    }

    setAuthStep('forgot');
  };

  // ==========================================================
  // SEND OTP
  // ==========================================================

  const handleForgotSubmit = async (event) => {
    event.preventDefault();

    if (recoveryLock.current) return;
    const cleanEmail = forgotEmail.trim();

    // --------------------------------------------------------
    // VALIDATE EMAIL
    // --------------------------------------------------------

    if (!workEmailSchema().isValidSync(cleanEmail)) {
      setRecoveryError(
        'Please enter a valid work email address.'
      );

      return;
    }

    recoveryLock.current = true;
    try {
      setRecoveryLoading(true);
      setRecoveryError(null);
      setRecoverySuccess(null);

      // ------------------------------------------------------
      // CALL BACKEND
      // ------------------------------------------------------

      await authApi.forgotPassword({
        email: cleanEmail,
      });

      // ------------------------------------------------------
      // RESET OTP
      // ------------------------------------------------------

      setOtp([
        '',
        '',
        '',
        '',
        '',
        '',
      ]);

      setTimer(30);

      setRecoverySuccess(
        `6-digit authentication code sent to ${cleanEmail}`
      );

      setAuthStep('otp');

    } catch (error) {
      console.error(
        'Forgot password failed:',
        error
      );

      setRecoveryError(
        error?.response?.data?.message ||
        error?.message ||
        'Unable to send recovery code. Please verify your email.'
      );

    } finally {
      recoveryLock.current = false;
      setRecoveryLoading(false);
    }
  };

  // ==========================================================
  // RESEND OTP
  // ==========================================================

  const handleResendOtp = async () => {
    if (timer > 0 || recoveryLock.current) {
      return;
    }

    recoveryLock.current = true;
    try {
      setRecoveryLoading(true);
      setRecoveryError(null);
      setRecoverySuccess(null);

      // ------------------------------------------------------
      // CALL BACKEND
      // ------------------------------------------------------

      await authApi.forgotPassword({
        email: forgotEmail.trim(),
      });

      // ------------------------------------------------------
      // RESET OTP
      // ------------------------------------------------------

      setOtp([
        '',
        '',
        '',
        '',
        '',
        '',
      ]);

      setTimer(30);

      setRecoverySuccess(
        'A fresh 6-digit code has been dispatched to your email.'
      );

    } catch (error) {
      console.error(
        'Resend OTP failed:',
        error
      );

      setRecoveryError(
        error?.response?.data?.message ||
        error?.message ||
        'Unable to resend code. Please try again.'
      );

    } finally {
      recoveryLock.current = false;
      setRecoveryLoading(false);
    }
  };

  // ==========================================================
  // VERIFY OTP
  // ==========================================================

  const handleOtpSubmit = async (event) => {
    event.preventDefault();
    if (recoveryLock.current) return;

    const enteredCode = otp.join('').trim();

    // --------------------------------------------------------
    // VALIDATE OTP
    // --------------------------------------------------------

    if (!/^\d{6}$/.test(enteredCode)) {
      setRecoveryError(
        'Please enter all 6 digits of the authentication code.'
      );

      return;
    }

    recoveryLock.current = true;
    try {
      setRecoveryLoading(true);
      setRecoveryError(null);
      setRecoverySuccess(null);

      // ------------------------------------------------------
      // CALL BACKEND
      // ------------------------------------------------------

      await authApi.verifyOtp({
        email: forgotEmail.trim(),
        otp: enteredCode,
      });

      // ------------------------------------------------------
      // SUCCESS
      // ------------------------------------------------------

      setRecoverySuccess(
        'Code verified successfully! Now choose your new password.'
      );

      setAuthStep('reset');

    } catch (error) {
      console.error(
        'OTP verification failed:',
        error
      );

      setRecoveryError(
        error?.response?.data?.message ||
        error?.message ||
        'Invalid or expired authentication code.'
      );

    } finally {
      recoveryLock.current = false;
      setRecoveryLoading(false);
    }
  };

  // ==========================================================
  // RESET PASSWORD
  // ==========================================================

  const handleResetSubmit = async (event) => {
    event.preventDefault();
    if (recoveryLock.current) return;
    let resetSucceeded = false;

    // --------------------------------------------------------
    // PASSWORD VALIDATION
    // --------------------------------------------------------

    if (newPassword.length < 8) {
      setRecoveryError(
        'Password must be at least 8 characters long.'
      );

      return;
    }

    if (newPassword !== confirmPassword) {
      setRecoveryError(
        'Passwords do not match. Please re-enter.'
      );

      return;
    }

    recoveryLock.current = true;
    try {
      setRecoveryLoading(true);
      setRecoveryError(null);
      setRecoverySuccess(null);

      // ------------------------------------------------------
      // CALL BACKEND
      // ------------------------------------------------------

      await authApi.resetPassword({
        email: forgotEmail.trim(),
        newPassword,
        confirmPassword,
      });

      // ------------------------------------------------------
      // SUCCESS
      // ------------------------------------------------------

      setRecoverySuccess(
        'Password reset successfully! Redirecting to sign in...'
      );

      // ------------------------------------------------------
      // RETURN TO LOGIN
      // ------------------------------------------------------

      resetSucceeded = true;
      redirectTimer.current = setTimeout(() => {
        recoveryLock.current = false;
        setRecoveryLoading(false);
        setValue('email', forgotEmail);
        setValue('password', '');

        setNewPassword('');
        setConfirmPassword('');

        setAuthStep('login');

        setRecoverySuccess(null);
        setRecoveryError(null);
        setApiError(null);
      }, 1200);

    } catch (error) {
      console.error(
        'Password reset failed:',
        error
      );

      setRecoveryError(
        error?.response?.data?.message ||
        error?.message ||
        'Unable to reset password. Please try again.'
      );

    } finally {
      if (!resetSucceeded) {
        recoveryLock.current = false;
        setRecoveryLoading(false);
      }
    }
  };

  // ==========================================================
  // RENDER
  // ==========================================================

  return (
    <Box className="billing-auth-login-page">

      {/* ======================================================
          HOME BUTTON
      ====================================================== */}

      <RouterLink
        to="/"
        className="billing-auth-home-btn"
        onClick={() => {
          clearErrors();
          setApiError(null);
        }}
      >
        &larr; Home
      </RouterLink>

      {/* ======================================================
          LEFT HERO PANEL
      ====================================================== */}

      <Box className="billing-auth-hero-side">

        <div className="billing-auth-hero-top">

          <div className="billing-auth-brand-wrap">

            <InvoiceBillingLogo tone="auth" size={28} />

            <BrandName />

          </div>

          <span className="billing-auth-secure-tag">
            SECURE INVOICING
          </span>

        </div>

        <div className="billing-auth-hero-content">

          <span className="billing-auth-eyebrow">
            YOUR BUSINESS, IN BALANCE
          </span>

          <h1 className="billing-auth-hero-heading">
            Where every invoice
            <br />
            tells your{' '}
            <span className="billing-auth-story-accent">
              story.
            </span>
          </h1>

          <p className="billing-auth-hero-sub">
            Professional billing made simple. Send invoices,
            collect payments, and know exactly where your
            business stands.
          </p>

          {/* ==================================================
              INVOICE MOCKUP
          ================================================== */}

          <article className="billing-auth-inv-card" aria-label="Sample invoice preview">

            <div className="billing-auth-card-top">

              <div className="billing-auth-card-brand">

                <InvoiceBillingLogo tone="auth" size={20} />

                <BrandName />

              </div>

              <div className="billing-auth-card-inv-meta">
                <span className="billing-auth-card-inv-id">INVOICE #0248</span>
                <span>ISSUED &middot; 01 DEC 2026</span>
              </div>

            </div>

            <div className="billing-auth-card-parties">
              <div>
                <span className="billing-auth-card-label">BILLED TO</span>
                <strong>Acme Technologies</strong>
                <span>accounts@acme.com</span>
              </div>
              <span className="billing-auth-card-paid">PAID</span>
            </div>

            <div className="billing-auth-card-items">
              <div className="billing-auth-card-item billing-auth-card-item-head">
                <span>DESCRIPTION</span><span>AMOUNT</span>
              </div>
              <div className="billing-auth-card-item">
                <span><strong>Consulting services</strong><small>2 hours &times; &#8377;10,000</small></span>
                <strong>&#8377;20,000</strong>
              </div>
              <div className="billing-auth-card-item">
                <span><strong>Implementation</strong><small>One time</small></span>
                <strong>&#8377;1,000</strong>
              </div>
            </div>

            <div className="billing-auth-card-totals">
              <div><span>Subtotal</span><span>&#8377;21,000</span></div>
              <div><span>GST (18%)</span><span>&#8377;3,780</span></div>
              <div className="billing-auth-card-due-date"><span>Due date</span><span>15 Dec 2026</span></div>
            </div>

            <div className="billing-auth-card-bottom">
              <div className="billing-auth-card-due-group">
                <span className="billing-auth-card-due-lbl">TOTAL PAID</span>
                <span className="billing-auth-card-small-note">Thank you for your business</span>
              </div>
              <span className="billing-auth-card-amount">&#8377;24,780</span>
            </div>

          </article>

        </div>

        <div className="billing-auth-hero-footer" />

      </Box>

      {/* ======================================================
          RIGHT FORM PANEL
      ====================================================== */}

      <Box className="billing-auth-form-side">

        <div className="login-form-stack">
          {authStep === 'reset' && (
            <button
              type="button"
              onClick={() => {
                setRecoveryError(null);
                setRecoverySuccess(null);

                if (authStep === 'otp') {
                  setAuthStep('forgot');
                } else if (authStep === 'reset') {
                  setNewPassword('');
                  setConfirmPassword('');
                  setOtp(['', '', '', '', '', '']);
                  setAuthStep('login');
                } else {
                  setAuthStep('login');
                }
              }}
              disabled={recoveryLoading}
              className="billing-auth-back-link recovery-back-link"
            >
              &larr;{' '}
              {authStep === 'otp'
                ? 'Change email'
                : 'Back to sign in'}
            </button>
          )}
        <div className={`billing-auth-card ${authStep === 'login' ? 'billing-login-card' : authStep === 'forgot' ? 'billing-recovery-card' : authStep === 'otp' ? 'billing-otp-card' : ''}`}>

          {/* ==================================================
              CARD ICON
          ================================================== */}

          <div className={`billing-auth-card-badge ${authStep === 'login' ? 'billing-login-lock-badge' : ''}`}>

            {authStep === 'login' && (
              <LockOutlined aria-hidden="true" />
            )}

            {authStep === 'forgot' && (
              <VpnKeyOutlined
                sx={{
                  fontSize: 20,
                  color: '#9A4F2F',
                }}
              />
            )}

            {authStep === 'otp' && (
              <LockOutlined
                sx={{
                  fontSize: 20,
                  color: '#9A4F2F',
                }}
              />
            )}

            {authStep === 'reset' && (
              <LockResetOutlined
                sx={{
                  fontSize: 20,
                  color: '#9A4F2F',
                }}
              />
            )}

          </div>

          {/* ==================================================
              BACK LINK
          ================================================== */}



          {/* ==================================================
              TITLE
          ================================================== */}

          <Typography
            variant="h4"
            className="billing-auth-form-title"
          >
            {authStep === 'login' &&
              'Welcome Back!'}

            {authStep === 'forgot' &&
              'Reset password'}

            {authStep === 'otp' &&
              'Enter verification code'}

            {authStep === 'reset' &&
              'Create new password'}
          </Typography>

          <Typography
            variant="body2"
            className="billing-auth-form-subtitle"
          >
            {authStep === 'login' &&
              'Sign in to manage your invoices and payments.'}

            {authStep === 'forgot' &&
              'Enter your work email to receive a recovery code.'}

            {authStep === 'otp' &&
              `Enter the 6-digit code sent to ${
                forgotEmail || 'your email'
              }.`}

            {authStep === 'reset' &&
              'Set a new password for your account.'}
          </Typography>

          {/* ==================================================
              API ERROR
          ================================================== */}

          {apiError && (
            <Alert
              severity="error"
              onClose={() => setApiError(null)}
              sx={{
                mb: 2,
                borderRadius: 2,
                py: 0.3,
              }}
            >
              {apiError}
            </Alert>
          )}

          {!apiError && authStep === 'login' && location.state?.pendingApproval && (
            <Alert
              severity="info"
              sx={{
                mb: 2,
                borderRadius: 2,
                py: 0.5,
              }}
            >
              Account created for {location.state?.registeredEmail || 'your email'}. SuperAdmin permission is required before you can sign in.
            </Alert>
          )}

          {authStep === 'login' && location.state?.invitedSuccess && (
            <Alert
              severity="success"
              sx={{
                mb: 2,
                borderRadius: 2,
                py: 0.5,
              }}
            >
              Registration completed for {location.state?.registeredEmail || 'your email'}. Sign in with your password to open your Customer Portal.
            </Alert>
          )}

          {/* ==================================================
              RECOVERY ERROR
          ================================================== */}

          {recoveryError && (
            <Alert
              severity="error"
              onClose={() => setRecoveryError(null)}
              sx={{
                mb: 2,
                borderRadius: 2,
                py: 0.3,
              }}
            >
              {recoveryError}
            </Alert>
          )}

          {/* ==================================================
              RECOVERY SUCCESS
          ================================================== */}

          {recoverySuccess && (
            <FeedbackSnackbar message={recoverySuccess} onClose={() => setRecoverySuccess(null)} />
          )}

          {/* ==================================================
              STEP 1: LOGIN
          ================================================== */}

          {authStep === 'login' && (
            <>
            <Box
              component="form"
              onSubmit={handleSubmit(onSubmitLogin)}
              noValidate
            >

              <Stack spacing={1.4}>

                {/* EMAIL OR USERNAME */}

                <Box>

                  <label
                    className="billing-auth-input-label"
                    htmlFor="email"
                  >
                    Email or Username<span className="billing-auth-required" aria-hidden="true"> *</span>
                  </label>

                  <TextField
                    fullWidth
                    size="small"
                    id="email"
                    required
                    type="text"
                    placeholder="name@company.com or username"
                    autoComplete="username"
                    disabled={isSubmitting}
                    {...register('email')}
                    error={Boolean(errors.email)}
                    helperText={errors.email?.message}
                    FormHelperTextProps={{ role: errors.email ? 'alert' : undefined }}
                    className="billing-auth-input"
                    InputProps={{
                      endAdornment: errors.email ? <InputAdornment position="end"><ErrorOutline className="billing-auth-field-warning" aria-hidden="true" fontSize="small" /></InputAdornment> : undefined,
                      startAdornment: (
                        <InputAdornment position="start">
                          <MailOutline
                            fontSize="small"
                            sx={{
                              color: '#7D6E66',
                            }}
                          />
                        </InputAdornment>
                      ),
                    }}
                  />

                </Box>

                {/* PASSWORD */}

                <Box>

                  <label
                    className="billing-auth-input-label"
                    htmlFor="password"
                  >
                    Password<span className="billing-auth-required" aria-hidden="true"> *</span>
                  </label>

                  <TextField
                    fullWidth
                    size="small"
                    id="password"
                    required
                    type={showPassword ? 'text' : 'password'}
                    placeholder="••••••••"
                    autoComplete="current-password"
                    disabled={isSubmitting}
                    {...register('password')}
                    error={Boolean(errors.password)}
                    helperText={errors.password?.message}
                    className="billing-auth-input"
                    InputProps={{
                      startAdornment: (
                        <InputAdornment position="start">
                          <LockOutlined
                            fontSize="small"
                            sx={{
                              color: '#7D6E66',
                            }}
                          />
                        </InputAdornment>
                      ),

                      endAdornment: (
                        <InputAdornment position="end">

                          <PasswordVisibilityToggle visible={showPassword} onToggle={() => setShowPassword(current => !current)} inputId="password" disabled={isSubmitting} />

                        </InputAdornment>
                      ),
                    }}
                  />

                </Box>

                {/* OPTIONS */}

                <div className="billing-auth-options-row">

                  <FormControlLabel
                    className="billing-auth-remember-control"
                    control={
                      <Checkbox
                        checked={rememberMe}
                        onChange={(event) =>
                          setRememberMe(
                            event.target.checked
                          )
                        }
                        size="small"
                        sx={{
                          color: '#E7D8CB',
                          p: 0.5,

                          '&.Mui-checked': {
                            color: '#9A4F2F',
                          },
                        }}
                      />
                    }
                    label={
                      <span className="billing-auth-remember-label">
                        Remember email / username
                      </span>
                    }
                    sx={{
                      m: 0,
                    }}
                  />

                  <button
                    type="button"
                    disabled={isSubmitting}
                    onClick={handleOpenForgot}
                    className="billing-auth-forgot-link"
                  >
                    Forgot password?
                  </button>

                </div>

                {/* LOGIN BUTTON */}

                <Button
                  type="submit"
                  fullWidth
                  variant="contained"
                  disabled={isSubmitting}
                  className="billing-auth-submit-btn"
                >
                  {isSubmitting ? (
                    <CircularProgress
                      size={22}
                      color="inherit"
                    />
                  ) : (
                    'Sign in'
                  )}
                </Button>

              </Stack>
            </Box>

            {/* Kept outside the login form so this link can never submit it. */}
            <div className="billing-auth-footer-text">
              New to IBMS?{' '}
              <button
                type="button"
                className="billing-auth-create-link billing-auth-route-button"
                disabled={isSubmitting}
                onClick={openRegister}
              >
                Create an account
              </button>
            </div>
            </>
          )}

          {/* ==================================================
              STEP 2: FORGOT PASSWORD
          ================================================== */}

          {authStep === 'forgot' && (
            <Box
              component="form"
              onSubmit={handleForgotSubmit}
              noValidate
            >

              <Stack spacing={1.4}>

                <Box>

                  <label
                    className="billing-auth-input-label"
                    htmlFor="forgot-email"
                  >
                    Work email<span className="billing-auth-required" aria-hidden="true"> *</span>
                  </label>

                  <TextField
                    fullWidth
                    size="small"
                    id="forgot-email"
                    required
                    autoComplete="email"
                    type="email"
                    placeholder="name@company.com"
                    autoFocus
                    disabled={recoveryLoading}
                    value={forgotEmail}
                    onChange={(event) =>
                      setForgotEmail(
                        event.target.value
                      )
                    }
                    className="billing-auth-input"
                    InputProps={{
                      startAdornment: (
                        <InputAdornment position="start">
                          <MailOutline
                            fontSize="small"
                            sx={{
                              color: '#7D6E66',
                            }}
                          />
                        </InputAdornment>
                      ),
                    }}
                  />

                </Box>

                <div className="billing-auth-recovery-nav"><RouterLink to="/login" onClick={event => { event.preventDefault(); if (recoveryLock.current) return; setRecoveryError(null); setRecoverySuccess(null); setAuthStep('login'); }}>Back to Login</RouterLink></div>

                <Button
                  type="submit"
                  fullWidth
                  variant="contained"
                  disabled={
                    recoveryLoading ||
                    !forgotEmail.trim()
                  }
                  className="billing-auth-submit-btn"
                  endIcon={!recoveryLoading && <SendOutlined fontSize="small" />}
                  sx={{
                    mt: 1,
                  }}
                >
                  {recoveryLoading ? (
                    <CircularProgress
                      size={20}
                      color="inherit"
                    />
                  ) : (
                    'Send OTP'
                  )}
                </Button>

              </Stack>

            </Box>
          )}

          {/* ==================================================
              STEP 3: OTP
          ================================================== */}

          {authStep === 'otp' && (
            <Box
              component="form"
              onSubmit={handleOtpSubmit}
              noValidate
            >

              <OtpInputGroup
                otp={otp}
                onChange={setOtp}
                disabled={recoveryLoading}
                autoFocus
              />

              <div className="billing-auth-recovery-nav"><Button type="button" startIcon={<EditOutlined fontSize="small" />} disabled={recoveryLoading} onClick={() => { setRecoveryError(null); setRecoverySuccess(null); setAuthStep('forgot'); }}>Change email</Button></div>

              <div className="otp-timer-row">

                <span>
                  {timer > 0
                    ? `Resend available in ${timer}s`
                    : "Didn't get the code?"}
                </span>

                <button
                  type="button"
                  onClick={handleResendOtp}
                  disabled={
                    timer > 0 ||
                    recoveryLoading
                  }
                  className="otp-resend-btn"
                >
                  Resend OTP
                </button>

              </div>

              <Button
                type="submit"
                fullWidth
                variant="contained"
                disabled={
                  recoveryLoading ||
                  otp.join('').trim().length < 6
                }
                className="billing-auth-submit-btn"
                endIcon={!recoveryLoading && <VerifiedUserOutlined fontSize="small" />}
              >
                {recoveryLoading ? (
                  <CircularProgress
                    size={20}
                    color="inherit"
                  />
                ) : (
                  'Verify code'
                )}
              </Button>

            </Box>
          )}

          {/* ==================================================
              STEP 4: RESET PASSWORD
          ================================================== */}

          {authStep === 'reset' && (
            <Box
              component="form"
              onSubmit={handleResetSubmit}
              noValidate
            >

              <Stack spacing={1.4}>

                {/* NEW PASSWORD */}

                <Box>

                  <label
                    className="billing-auth-input-label"
                    htmlFor="new-password"
                  >
                    New password
                  </label>

                  <TextField
                    fullWidth
                    size="small"
                    id="new-password"
                    type={
                      showNewPassword
                        ? 'text'
                        : 'password'
                    }
                    placeholder="At least 8 characters"
                    autoFocus
                    disabled={recoveryLoading}
                    value={newPassword}
                    onChange={(event) =>
                      setNewPassword(
                        event.target.value
                      )
                    }
                    className="billing-auth-input"
                    InputProps={{
                      startAdornment: (
                        <InputAdornment position="start">
                          <LockOutlined
                            fontSize="small"
                            sx={{
                              color: '#7D6E66',
                            }}
                          />
                        </InputAdornment>
                      ),

                      endAdornment: (
                        <InputAdornment position="end">

                          <IconButton
                            type="button"
                            aria-label={showNewPassword ? "Hide new password" : "Show new password"}
                            aria-pressed={showNewPassword}
                            onMouseDown={event => event.preventDefault()}
                            onClick={() =>
                              setShowNewPassword(
                                (current) => !current
                              )
                            }
                            edge="end"
                            size="small"
                            sx={{
                              color: '#7D6E66',
                            }}
                          >
                            {showNewPassword ? (
                              <VisibilityOff
                                fontSize="small"
                              />
                            ) : (
                              <Visibility
                                fontSize="small"
                              />
                            )}
                          </IconButton>

                        </InputAdornment>
                      ),
                    }}
                  />

                </Box>

                {/* CONFIRM PASSWORD */}

                <Box>

                  <label
                    className="billing-auth-input-label"
                    htmlFor="confirm-new-password"
                  >
                    Confirm new password
                  </label>

                  <TextField
                    fullWidth
                    size="small"
                    id="confirm-new-password"
                    type={
                      showConfirmPassword
                        ? 'text'
                        : 'password'
                    }
                    placeholder="Re-enter your new password"
                    disabled={recoveryLoading}
                    value={confirmPassword}
                    onChange={(event) =>
                      setConfirmPassword(
                        event.target.value
                      )
                    }
                    className="billing-auth-input"
                    InputProps={{
                      startAdornment: (
                        <InputAdornment position="start">
                          <LockOutlined
                            fontSize="small"
                            sx={{
                              color: '#7D6E66',
                            }}
                          />
                        </InputAdornment>
                      ),

                      endAdornment: (
                        <InputAdornment position="end">

                          <IconButton
                            type="button"
                            aria-label={showConfirmPassword ? "Hide confirm password" : "Show confirm password"}
                            aria-pressed={showConfirmPassword}
                            onMouseDown={event => event.preventDefault()}
                            onClick={() =>
                              setShowConfirmPassword(
                                (current) => !current
                              )
                            }
                            edge="end"
                            size="small"
                            sx={{
                              color: '#7D6E66',
                            }}
                          >
                            {showConfirmPassword ? (
                              <VisibilityOff
                                fontSize="small"
                              />
                            ) : (
                              <Visibility
                                fontSize="small"
                              />
                            )}
                          </IconButton>

                        </InputAdornment>
                      ),
                    }}
                  />

                </Box>

                {/* RESET BUTTON */}

                <Button
                  type="submit"
                  fullWidth
                  variant="contained"
                  disabled={
                    recoveryLoading ||
                    !newPassword ||
                    !confirmPassword
                  }
                  className="billing-auth-submit-btn"
                  sx={{
                    mt: 0.5,
                  }}
                >
                  {recoveryLoading ? (
                    <CircularProgress
                      size={20}
                      color="inherit"
                    />
                  ) : (
                    'Update password & Sign in →'
                  )}
                </Button>

              </Stack>

            </Box>
          )}

        </div>
        </div>

      </Box>

    </Box>
  );
};

export default Login;
