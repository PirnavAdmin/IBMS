import { useState } from 'react';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { customerApi } from 'billing-api-client';
import { EMAIL_REGEX, hasRecognizedEmailDomain } from '../../../utils/authValidation';

const PHONE_NUMBER_PATTERN = /^\+?[0-9\s().-]+$/;
const CUSTOMER_NAME_PATTERN = /^[\p{L}\p{M}][\p{L}\p{M}\s'-]*$/u;

export function InviteCustomerModal({ open, onClose, onInvited }) {
  const [customerName, setCustomerName] = useState('');
  const [email, setEmail] = useState('');
  const [phoneNumber, setPhoneNumber] = useState('');
  const [errors, setErrors] = useState({});
  const [apiError, setApiError] = useState('');
  const [submitting, setSubmitting] = useState(false);

  const resetForm = () => {
    setCustomerName('');
    setEmail('');
    setPhoneNumber('');
    setErrors({});
    setApiError('');
  };

  const handleClose = () => {
    if (submitting) return;
    resetForm();
    onClose();
  };

  const validate = () => {
    const nextErrors = {};
    const nameTrimmed = customerName.trim();
    const emailTrimmed = email.trim();
    const phoneTrimmed = phoneNumber.trim();

    if (!nameTrimmed || nameTrimmed.length < 2) {
      nextErrors.customerName = 'Customer name must be at least 2 characters.';
    } else if (nameTrimmed.length > 256) {
      nextErrors.customerName = 'Customer name cannot exceed 256 characters.';
    } else if (!CUSTOMER_NAME_PATTERN.test(nameTrimmed)) {
      nextErrors.customerName = 'Enter a name using letters, spaces, apostrophes, or hyphens only.';
    }

    if (!emailTrimmed) {
      nextErrors.email = 'Customer email is required.';
    } else if (!EMAIL_REGEX.test(emailTrimmed) || !hasRecognizedEmailDomain(emailTrimmed)) {
      nextErrors.email = 'Please enter a valid customer email address.';
    }

    if (phoneTrimmed && !PHONE_NUMBER_PATTERN.test(phoneTrimmed)) {
      nextErrors.phoneNumber = 'Use digits and standard phone formatting only (optional leading +).';
    } else if (phoneTrimmed && (phoneTrimmed.replace(/\D/g, '').length < 7 || phoneTrimmed.length > 20)) {
      nextErrors.phoneNumber = 'Enter a phone number with at least 7 digits, or leave it blank.';
    }

    setErrors(nextErrors);
    return Object.keys(nextErrors).length === 0;
  };

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (submitting || !validate()) return;

    setSubmitting(true);
    setApiError('');
    try {
      const response = await customerApi.createCustomerInvitation({
        customerName: customerName.trim(),
        email: email.trim(),
        phoneNumber: phoneNumber.trim() || null,
      });
      const invitedEmail = email.trim();
      resetForm();
      onInvited?.(response?.message || `Invitation sent to ${invitedEmail}.`, response?.data ?? response);
    } catch (err) {
      setApiError(err?.message || 'Unable to send customer invitation.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={handleClose}
      aria-labelledby="invite-customer-title"
      fullWidth
      maxWidth="xs"
    >
      <DialogTitle id="invite-customer-title">Invite Customer</DialogTitle>
      <form onSubmit={handleSubmit} noValidate>
        <DialogContent>
          <p className="customer-dialog-note" style={{ marginTop: 0, marginBottom: 14 }}>
            Send a single-use 48-hour invitation link so the customer can create their Customer Portal account.
          </p>
          {apiError && (
            <Alert severity="error" sx={{ mb: 2 }} onClose={() => setApiError('')}>
              {apiError}
            </Alert>
          )}
          <Stack spacing={2}>
            <TextField
              autoFocus
              fullWidth
              required
              size="small"
              label="Customer Name"
              placeholder="e.g. Priya Sharma"
              value={customerName}
              disabled={submitting}
              onChange={(e) => {
                setCustomerName(e.target.value);
                if (errors.customerName) setErrors((prev) => ({ ...prev, customerName: '' }));
              }}
              error={Boolean(errors.customerName)}
              helperText={errors.customerName}
            />
            <TextField
              fullWidth
              required
              size="small"
              type="email"
              label="Customer Email"
              placeholder="customer@example.com"
              value={email}
              disabled={submitting}
              onChange={(e) => {
                setEmail(e.target.value);
                if (errors.email) setErrors((prev) => ({ ...prev, email: '' }));
              }}
              error={Boolean(errors.email)}
              helperText={errors.email}
            />
            <TextField
              fullWidth
              size="small"
              type="tel"
              inputProps={{ inputMode: 'tel', autoComplete: 'tel' }}
              label="Phone Number (optional)"
              placeholder="+91 9876543210"
              value={phoneNumber}
              disabled={submitting}
              onChange={(e) => {
                setPhoneNumber(e.target.value);
                if (errors.phoneNumber) setErrors((prev) => ({ ...prev, phoneNumber: '' }));
              }}
              error={Boolean(errors.phoneNumber)}
              helperText={errors.phoneNumber}
            />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button type="button" onClick={handleClose} disabled={submitting}>
            Cancel
          </Button>
          <Button type="submit" variant="contained" disabled={submitting}>
            {submitting ? 'Sending...' : 'Send Invitation'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
