import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import Divider from '@mui/material/Divider';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AutorenewOutlined from '@mui/icons-material/AutorenewOutlined';
import PaymentOutlined from '@mui/icons-material/PaymentOutlined';
import { InvoiceBillingLogo } from '../../components/InvoiceBillingLogo';
import { formatCurrencyValue } from '../../services/currencyService';
import { subscriptionService } from './subscriptionService';

export function RenewSubscription() {
  const { token } = useParams();
  const navigate = useNavigate();

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [details, setDetails] = useState(null);
  const [selectedCycle, setSelectedCycle] = useState('');
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError('');
    subscriptionService
      .getRenewalDetailsByToken(token || '')
      .then((res) => {
        if (!active) return;
        const data = res?.data ?? res;
        if (res?.success === false || !data) {
          throw new Error(res?.message || 'This renewal link is invalid or has expired.');
        }
        setDetails(data);
        const defaultPlan =
          data.availablePlans?.find((p) => p.billingCycle === data.previousBillingCycle)
          || data.availablePlans?.[0];
        setSelectedCycle(defaultPlan?.billingCycle || data.previousBillingCycle || 'Monthly');
      })
      .catch((err) => {
        if (!active) return;
        setError(err?.response?.data?.message || err?.message || 'Unable to load subscription renewal details.');
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [token]);

  const chosenPlan = details?.availablePlans?.find((p) => p.billingCycle === selectedCycle) || details?.availablePlans?.[0] || null;

  const handleRenew = async (e) => {
    e.preventDefault();
    if (submitting || !token) return;
    setSubmitting(true);
    setError('');
    try {
      const res = await subscriptionService.createRenewalInvoiceByToken(token, {
        billingCycle: selectedCycle || 'Monthly',
        durationDays: chosenPlan?.durationDays || null,
        servicePlanId: chosenPlan?.servicePlanId || null,
      });
      const data = res?.data ?? res;
      if (res?.success === false || !data?.paymentPath) {
        throw new Error(res?.message || 'Unable to generate renewal invoice.');
      }
      navigate(data.paymentPath);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Unable to create renewal invoice.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Box sx={{ minHeight: '100vh', bgcolor: '#F8F1E7', py: 5, px: 2 }}>
      <Container maxWidth="sm">
        <Stack direction="row" spacing={1.5} alignItems="center" justifyContent="center" sx={{ mb: 3 }}>
          <InvoiceBillingLogo size={40} />
          <Typography variant="h5" sx={{ fontWeight: 800, color: '#5A2508' }}>
            IBMS Subscription Renewal
          </Typography>
        </Stack>

        <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 4, borderColor: '#EADFD2' }}>
          {loading ? (
            <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: 1.5, py: 5 }}>
              <CircularProgress size={24} />
              <span>Validating renewal link...</span>
            </Box>
          ) : error && !details ? (
            <Alert severity="error">{error}</Alert>
          ) : details && (
            <form onSubmit={handleRenew}>
              <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 2 }}>
                <div>
                  <Typography variant="overline" sx={{ color: '#9A4F2F', fontWeight: 800 }}>
                    {details.subscriptionCode}
                  </Typography>
                  <Typography variant="h5" sx={{ fontWeight: 800, color: '#2B2118' }}>
                    {details.softwareProductName}
                  </Typography>
                </div>
                <Chip
                  size="small"
                  label={details.subscriptionStatus}
                  color={details.subscriptionStatus === 'Expired' ? 'error' : 'primary'}
                  sx={{ fontWeight: 700 }}
                />
              </Stack>

              <Box sx={{ p: 2, borderRadius: 2.5, bgcolor: '#FAF4EC', border: '1px solid #EADFD2', mb: 2.5 }}>
                <Typography variant="body2" sx={{ mb: 0.5 }}>
                  <strong>Customer:</strong> {details.customerName}
                </Typography>
                <Typography variant="body2" sx={{ mb: 0.5 }}>
                  <strong>Previous Plan:</strong> {details.previousBillingCycle}
                </Typography>
                <Typography variant="body2">
                  <strong>Expiry Date (UTC):</strong> {new Date(details.expiryDateUtc).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' })}
                </Typography>
              </Box>

              {details.renewalInstructions && (
                <Alert severity="info" sx={{ mb: 2.5 }}>
                  {details.renewalInstructions}
                </Alert>
              )}

              {error && (
                <Alert severity="error" sx={{ mb: 2 }}>
                  {error}
                </Alert>
              )}

              <TextField
                select
                fullWidth
                required
                label="Select Renewal Plan"
                value={selectedCycle}
                onChange={(e) => setSelectedCycle(e.target.value)}
                sx={{ mb: 2.5 }}
              >
                {(details.availablePlans || []).map((plan) => (
                  <MenuItem key={plan.billingCycle} value={plan.billingCycle}>
                    {plan.billingCycle} — {formatCurrencyValue(plan.price, plan.currency)} ({plan.durationDays} days)
                  </MenuItem>
                ))}
              </TextField>

              {chosenPlan && (
                <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', mb: 2.5 }}>
                  <Typography variant="body1" sx={{ fontWeight: 600 }}>
                    Renewal Plan Total (excl. taxes)
                  </Typography>
                  <Typography variant="h6" sx={{ fontWeight: 800, color: '#5A2508' }}>
                    {formatCurrencyValue(chosenPlan.price, chosenPlan.currency)}
                  </Typography>
                </Box>
              )}

              <Divider sx={{ mb: 2.5 }} />

              <Button
                type="submit"
                fullWidth
                variant="contained"
                size="large"
                disabled={submitting}
                startIcon={submitting ? <AutorenewOutlined /> : <PaymentOutlined />}
              >
                {submitting ? 'Generating Renewal Invoice...' : 'Continue Subscription & Pay'}
              </Button>

              {(details.contactEmail || details.contactPhone) && (
                <Typography variant="caption" color="text.secondary" display="block" textAlign="center" sx={{ mt: 2 }}>
                  Need help? Contact {details.contactEmail || ''} {details.contactPhone || ''}
                </Typography>
              )}
            </form>
          )}
        </Paper>
      </Container>
    </Box>
  );
}

export default RenewSubscription;
