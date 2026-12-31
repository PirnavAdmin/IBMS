import { useEffect, useMemo, useState } from 'react';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AssignmentOutlined from '@mui/icons-material/AssignmentOutlined';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import Inventory2Outlined from '@mui/icons-material/Inventory2Outlined';
import LocalOfferOutlined from '@mui/icons-material/LocalOfferOutlined';
import ShoppingCartCheckoutOutlined from '@mui/icons-material/ShoppingCartCheckoutOutlined';
import SearchOutlined from '@mui/icons-material/SearchOutlined';
import RestartAltOutlined from '@mui/icons-material/RestartAltOutlined';
import { productApi, purchaseRequestApi } from 'billing-api-client';
import { formatCurrencyValue } from '../../services/currencyService';
import { SearchField } from '../../components/SearchField';
import { FilterSelectField } from '../../components/FilterSelectField';
import { WorkspacePagination } from '../../components/WorkspacePagination';
import { useNavbarSearch } from '../../hooks/useNavbarSearch';
import { isCustomerPortalRole } from '../../utils/permissionUtils';
import '../Products/styles/product-list.css';

const PLAN_LABELS = {
  Weekly: 'Weekly',
  Monthly: 'Monthly',
  Quarterly: 'Quarterly',
  HalfYearly: 'Half-Yearly',
  Yearly: 'Yearly',
};

function getServicePlans(item) {
  const rawPlans = Array.isArray(item?.pricingPlans)
    ? item.pricingPlans
    : Array.isArray(item?.PricingPlans)
      ? item.PricingPlans
      : [];
  const active = rawPlans.filter(
    (p) => String(p.status ?? p.Status ?? 'Active').toLowerCase() === 'active' && Number(p.price ?? p.Price ?? 0) > 0,
  );
  if (active.length > 0) {
    return active.map((p) => ({
      id: p.id ?? p.Id ?? null,
      billingCycle: p.billingCycle ?? p.BillingCycle,
      price: Number(p.price ?? p.Price ?? 0),
      currencyCode: p.currencyCode ?? p.CurrencyCode ?? item.currency ?? 'INR',
      taxCategory: p.taxCategory ?? p.TaxCategory ?? item.taxCategory,
    }));
  }
  const fallback = [
    ['Weekly', item?.weeklyPrice],
    ['Monthly', item?.monthlyPrice],
    ['Quarterly', item?.quarterlyPrice],
    ['HalfYearly', item?.halfYearlyPrice],
    ['Yearly', item?.yearlyPrice],
  ];
  return fallback
    .filter(([, price]) => price != null && price !== '' && Number(price) > 0)
    .map(([billingCycle, price]) => ({
      id: null,
      billingCycle,
      price: Number(price),
      currencyCode: item?.currency || 'INR',
      taxCategory: item?.taxCategory,
    }));
}

export function CustomerProducts() {
  const navigate = useNavigate();
  const isCustomer = isCustomerPortalRole();
  const [search, setSearch] = useState('');
  const [typeFilter, setTypeFilter] = useState('All');
  const [pageNumber, setPageNumber] = useState(1);
  const [pageSize, setPageSize] = useState(12);
  const [items, setItems] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  // Request dialog state
  const [selectedItem, setSelectedItem] = useState(null);
  const [quantity, setQuantity] = useState('1');
  const [selectedPlanKey, setSelectedPlanKey] = useState('');
  const [customerMessage, setCustomerMessage] = useState('');
  const [step, setStep] = useState('configure'); // 'configure' | 'review' | 'success'
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState('');
  const [createdRequest, setCreatedRequest] = useState(null);

  useNavbarSearch(search, setSearch, 'Search products & services...');

  useEffect(() => {
    setPageNumber(1);
  }, [search, typeFilter, pageSize]);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError('');
    productApi
      .getCustomerCatalog({
        pageNumber,
        pageSize,
        search: search.trim() || undefined,
        type: typeFilter === 'All' ? undefined : typeFilter,
      })
      .then((res) => {
        if (!active) return;
        const list = res?.items ?? res?.products ?? [];
        setItems(Array.isArray(list) ? list : []);
        setTotalCount(Number(res?.totalCount ?? list.length ?? 0));
      })
      .catch((err) => {
        if (!active) return;
        setError(err?.message || 'Unable to load products & services catalog.');
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [pageNumber, pageSize, search, typeFilter]);

  const selectedPlans = useMemo(() => getServicePlans(selectedItem), [selectedItem]);
  const chosenPlan = useMemo(
    () =>
      selectedPlans.find(
        (p) => String(p.id ?? p.billingCycle) === String(selectedPlanKey) || p.billingCycle === selectedPlanKey,
      ) || null,
    [selectedPlans, selectedPlanKey],
  );

  const openRequestDialog = (product) => {
    const plans = getServicePlans(product);
    setSelectedItem(product);
    setQuantity('1');
    setSelectedPlanKey(plans.length > 0 ? String(plans[0].id ?? plans[0].billingCycle) : '');
    setCustomerMessage('');
    setSubmitError('');
    setCreatedRequest(null);
    setStep('configure');
  };

  const closeRequestDialog = () => {
    if (submitting) return;
    setSelectedItem(null);
    setCreatedRequest(null);
  };

  const validateConfigure = () => {
    const qtyNum = Number(quantity);
    if (!Number.isFinite(qtyNum) || qtyNum <= 0) {
      setSubmitError('Please enter a quantity greater than zero.');
      return false;
    }
    if (String(selectedItem?.type || '').toLowerCase() === 'service' && selectedPlans.length > 0 && !chosenPlan) {
      setSubmitError('Please select a billing plan for this service.');
      return false;
    }
    setSubmitError('');
    return true;
  };

  const handleReview = () => {
    if (validateConfigure()) {
      setStep('review');
    }
  };

  const handleSubmitRequest = async () => {
    if (submitting || !selectedItem) return;
    if (!validateConfigure()) return;
    setSubmitting(true);
    setSubmitError('');
    try {
      const created = await purchaseRequestApi.createRequest({
        productId: Number(selectedItem.id),
        quantity: Number(quantity),
        servicePlanId: chosenPlan?.id ? Number(chosenPlan.id) : null,
        billingPlan: chosenPlan?.billingCycle || null,
        customerMessage: customerMessage.trim() || null,
      });
      setCreatedRequest(created);
      setStep('success');
    } catch (err) {
      setSubmitError(
        err?.response?.data?.message || err?.message || 'Unable to submit purchase request.',
      );
    } finally {
      setSubmitting(false);
    }
  };

  const displayUnitPrice = chosenPlan ? chosenPlan.price : Number(selectedItem?.price ?? 0);
  const displayCurrency = chosenPlan?.currencyCode || selectedItem?.currency || 'INR';

  return (
    <Box className="product-list-page" sx={{ p: { xs: 2, md: 3 }, maxWidth: 1360, mx: 'auto' }}>
      <Box
        sx={{
          display: 'flex',
          flexWrap: 'wrap',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 2,
          mb: 3,
        }}
      >
        <Box>
          <Typography
            variant="caption"
            sx={{ color: '#8A7362', fontWeight: 700, letterSpacing: '0.08em', textTransform: 'uppercase' }}
          >
            CUSTOMER PORTAL
          </Typography>
          <Typography variant="h4" sx={{ fontWeight: 700, color: '#231914', mt: 0.25 }}>
            Products &amp; Services
          </Typography>
          <Typography variant="body2" sx={{ color: '#6F5848', mt: 0.5 }}>
            Browse available offerings from your provider and submit a request to receive a tailored quotation.
          </Typography>
        </Box>
        {isCustomer && (
          <Button
            component={RouterLink}
            to="/portal/purchase-requests"
            variant="outlined"
            startIcon={<AssignmentOutlined />}
            sx={{
              textTransform: 'none',
              borderColor: '#D6C5B3',
              color: '#65442E',
              fontWeight: 600,
              borderRadius: '10px',
            }}
          >
            View My Purchase Requests
          </Button>
        )}
      </Box>

      {/* Filter Bar */}
      <Paper
        elevation={0}
        sx={{
          p: 2,
          mb: 3,
          borderRadius: '14px',
          border: '1px solid #E7DBCD',
          backgroundColor: '#FFFFFF',
          display: 'flex',
          flexWrap: 'wrap',
          gap: 2,
          alignItems: 'center',
        }}
      >
        <SearchField
          size="small"
          label="Search catalog"
          placeholder="Search products or services..."
          value={search}
          onChange={setSearch}
          sx={{ flex: '1 1 260px' }}
        />
        <FilterSelectField
          select
          size="small"
          label="Type"
          value={typeFilter}
          onChange={(e) => setTypeFilter(e.target.value)}
          sx={{ minWidth: 160 }}
        >
          <MenuItem value="All">All Types</MenuItem>
          <MenuItem value="Product">Products</MenuItem>
          <MenuItem value="Service">Services</MenuItem>
        </FilterSelectField>
        {(search || typeFilter !== 'All') && (
          <Button
            size="small"
            startIcon={<RestartAltOutlined />}
            onClick={() => {
              setSearch('');
              setTypeFilter('All');
            }}
            sx={{ textTransform: 'none', color: '#65442E' }}
          >
            Reset Filters
          </Button>
        )}
      </Paper>

      {error && (
        <Alert severity="error" sx={{ mb: 3, borderRadius: '12px' }}>
          {error}
        </Alert>
      )}

      {loading ? (
        <Box sx={{ display: 'flex', justifyContent: 'center', py: 8 }}>
          <CircularProgress sx={{ color: '#65442E' }} />
        </Box>
      ) : items.length === 0 ? (
        <Paper
          elevation={0}
          sx={{
            p: 6,
            textAlign: 'center',
            borderRadius: '14px',
            border: '1px dashed #D6C5B3',
            backgroundColor: '#FBF7F2',
          }}
        >
          <Inventory2Outlined sx={{ fontSize: 44, color: '#8A7362', mb: 1 }} />
          <Typography variant="h6" sx={{ color: '#231914', fontWeight: 600 }}>
            No matching products or services
          </Typography>
          <Typography variant="body2" sx={{ color: '#6F5848', mt: 0.5 }}>
            No customer-visible catalog items matched your current search criteria.
          </Typography>
        </Paper>
      ) : (
        <>
          <Box
            sx={{
              display: 'grid',
              gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, 1fr)', lg: 'repeat(3, 1fr)' },
              gap: 2.5,
            }}
          >
            {items.map((product) => {
              const isService = String(product.type || '').toLowerCase() === 'service';
              const plans = isService ? getServicePlans(product) : [];
              const hasImage = Boolean(product.imageUrl);
              return (
                <Paper
                  key={product.id}
                  elevation={0}
                  sx={{
                    borderRadius: '14px',
                    border: '1px solid #E7DBCD',
                    backgroundColor: '#FFFFFF',
                    display: 'flex',
                    flexDirection: 'column',
                    overflow: 'hidden',
                    transition: 'box-shadow 0.2s ease, transform 0.2s ease',
                    '&:hover': { boxShadow: '0 8px 24px rgba(101, 68, 46, 0.08)' },
                  }}
                >
                  <Box
                    sx={{
                      height: 160,
                      backgroundColor: '#F7F0E7',
                      display: 'flex',
                      alignItems: 'center',
                      justifyContent: 'center',
                      position: 'relative',
                      borderBottom: '1px solid #EFE4D6',
                      overflow: 'hidden',
                    }}
                  >
                    {hasImage ? (
                      <Box
                        component="img"
                        src={product.imageUrl}
                        alt={product.name}
                        sx={{ width: '100%', height: '100%', objectFit: 'cover' }}
                      />
                    ) : (
                      <Box sx={{ textAlign: 'center', color: '#8A7362' }}>
                        <Inventory2Outlined sx={{ fontSize: 44, opacity: 0.7 }} />
                        <Typography variant="caption" display="block" sx={{ fontWeight: 600 }}>
                          {product.productCode || product.type}
                        </Typography>
                      </Box>
                    )}
                    <Chip
                      size="small"
                      label={product.type || 'Product'}
                      sx={{
                        position: 'absolute',
                        top: 12,
                        left: 12,
                        backgroundColor: isService ? '#EEF2FF' : '#FAF0E6',
                        color: isService ? '#3730A3' : '#65442E',
                        fontWeight: 700,
                      }}
                    />
                    <Chip
                      size="small"
                      label={product.isActive ? 'Available' : 'Unavailable'}
                      sx={{
                        position: 'absolute',
                        top: 12,
                        right: 12,
                        backgroundColor: '#ECFDF5',
                        color: '#166534',
                        fontWeight: 600,
                      }}
                    />
                  </Box>

                  <Box sx={{ p: 2.25, flex: 1, display: 'flex', flexDirection: 'column', gap: 1.25 }}>
                    <Box>
                      <Typography variant="caption" sx={{ color: '#8A7362', fontWeight: 600 }}>
                        {product.productCode}
                        {product.categoryName || product.category ? ` • ${product.categoryName || product.category}` : ''}
                      </Typography>
                      <Typography variant="h6" sx={{ fontWeight: 700, color: '#231914', lineHeight: 1.3, mt: 0.25 }}>
                        {product.name}
                      </Typography>
                    </Box>

                    <Typography
                      variant="body2"
                      sx={{
                        color: '#6F5848',
                        minHeight: 40,
                        display: '-webkit-box',
                        WebkitLineClamp: 2,
                        WebkitBoxOrient: 'vertical',
                        overflow: 'hidden',
                      }}
                    >
                      {product.description || 'Standard catalog offering available on request.'}
                    </Typography>

                    {isService && plans.length > 0 ? (
                      <Box sx={{ backgroundColor: '#FAF4EC', borderRadius: '10px', p: 1.25, border: '1px solid #EDE1D2' }}>
                        <Typography variant="caption" sx={{ fontWeight: 700, color: '#65442E', display: 'block', mb: 0.75 }}>
                          Available Billing Plans
                        </Typography>
                        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 0.75 }}>
                          {plans.map((p) => (
                            <Chip
                              key={p.billingCycle}
                              size="small"
                              label={`${PLAN_LABELS[p.billingCycle] || p.billingCycle}: ${formatCurrencyValue(p.price, p.currencyCode)}`}
                              sx={{ backgroundColor: '#FFFFFF', border: '1px solid #DFCFC0', fontWeight: 600, color: '#231914' }}
                            />
                          ))}
                        </Box>
                      </Box>
                    ) : (
                      <Box sx={{ display: 'flex', alignItems: 'baseline', gap: 1, pt: 0.5 }}>
                        <Typography variant="h5" sx={{ fontWeight: 700, color: '#65442E' }}>
                          {formatCurrencyValue(product.price, product.currency || 'INR')}
                        </Typography>
                        {product.unit && (
                          <Typography variant="caption" sx={{ color: '#8A7362' }}>
                            / {product.unit}
                          </Typography>
                        )}
                      </Box>
                    )}

                    <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 0.75, mt: 'auto', pt: 0.5 }}>
                      <Chip
                        size="small"
                        variant="outlined"
                        icon={<LocalOfferOutlined sx={{ fontSize: 14 }} />}
                        label={product.taxCategory || 'Tax Exempt'}
                        sx={{ borderColor: '#E0D2C2', color: '#6F5848' }}
                      />
                      <Chip
                        size="small"
                        variant="outlined"
                        label={`Currency: ${product.currency || 'INR'}`}
                        sx={{ borderColor: '#E0D2C2', color: '#6F5848' }}
                      />
                    </Box>
                  </Box>

                  <Box sx={{ p: 2, pt: 0 }}>
                    <Button
                      fullWidth
                      variant="contained"
                      startIcon={<ShoppingCartCheckoutOutlined />}
                      disabled={!isCustomer}
                      onClick={() => openRequestDialog(product)}
                      sx={{
                        textTransform: 'none',
                        borderRadius: '10px',
                        backgroundColor: '#65442E',
                        fontWeight: 600,
                        py: 1,
                        '&:hover': { backgroundColor: '#523624' },
                      }}
                    >
                      Request to Purchase
                    </Button>
                  </Box>
                </Paper>
              );
            })}
          </Box>

          <Box sx={{ mt: 3 }}>
            <WorkspacePagination
              page={pageNumber}
              pageSize={pageSize}
              totalCount={totalCount}
              onPageChange={setPageNumber}
              onPageSizeChange={setPageSize}
              pageSizeOptions={[12, 24, 48]}
              itemLabel="catalog items"
            />
          </Box>
        </>
      )}

      {/* Request to Purchase Modal */}
      <Dialog open={Boolean(selectedItem)} onClose={closeRequestDialog} maxWidth="sm" fullWidth>
        <DialogTitle sx={{ fontWeight: 700, color: '#231914', borderBottom: '1px solid #EFE4D6' }}>
          {step === 'success'
            ? 'Purchase Request Submitted'
            : step === 'review'
              ? 'Review Purchase Request'
              : 'Request to Purchase'}
        </DialogTitle>
        <DialogContent sx={{ pt: 2.5 }}>
          {step === 'success' && createdRequest ? (
            <Box sx={{ textAlign: 'center', py: 2 }}>
              <CheckCircleOutline sx={{ fontSize: 54, color: '#15803D', mb: 1 }} />
              <Typography variant="h6" sx={{ fontWeight: 700, color: '#231914' }}>
                Request #{createdRequest.requestNumber} Confirmed
              </Typography>
              <Typography variant="body2" sx={{ color: '#6F5848', mt: 1 }}>
                Your request for <strong>{createdRequest.primaryItemName}</strong> (Qty: {createdRequest.primaryQuantity})
                has been sent to the billing team. Once reviewed, you will receive an official quotation.
              </Typography>
            </Box>
          ) : (
            <Box sx={{ display: 'flex', flexDirection: 'column', gap: 2, mt: 1 }}>
              {submitError && <Alert severity="error">{submitError}</Alert>}

              <Paper
                elevation={0}
                sx={{ p: 1.75, borderRadius: '10px', backgroundColor: '#FAF4EC', border: '1px solid #E7DBCD' }}
              >
                <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#231914' }}>
                  {selectedItem?.name}
                </Typography>
                <Typography variant="caption" sx={{ color: '#6F5848' }}>
                  {selectedItem?.productCode} • {selectedItem?.type}
                  {selectedItem?.taxCategory ? ` • ${selectedItem.taxCategory}` : ''}
                </Typography>
              </Paper>

              {step === 'configure' ? (
                <>
                  {selectedPlans.length > 0 && (
                    <TextField
                      select
                      fullWidth
                      label="Service Billing Plan"
                      value={selectedPlanKey}
                      onChange={(e) => setSelectedPlanKey(e.target.value)}
                      required
                    >
                      {selectedPlans.map((plan) => (
                        <MenuItem
                          key={String(plan.id ?? plan.billingCycle)}
                          value={String(plan.id ?? plan.billingCycle)}
                        >
                          {PLAN_LABELS[plan.billingCycle] || plan.billingCycle} —{' '}
                          {formatCurrencyValue(plan.price, plan.currencyCode)}
                        </MenuItem>
                      ))}
                    </TextField>
                  )}

                  <TextField
                    fullWidth
                    required
                    type="number"
                    label={selectedPlans.length > 0 ? 'Number of Billing Cycles / Quantity' : 'Quantity'}
                    value={quantity}
                    onChange={(e) => setQuantity(e.target.value)}
                    inputProps={{ min: 1, step: '1' }}
                  />

                  <TextField
                    fullWidth
                    multiline
                    minRows={3}
                    label="Additional Requirements or Message (Optional)"
                    placeholder="Add delivery instructions, timeline notes, or special requirements..."
                    value={customerMessage}
                    onChange={(e) => setCustomerMessage(e.target.value)}
                    inputProps={{ maxLength: 2000 }}
                  />
                </>
              ) : (
                <Paper
                  elevation={0}
                  sx={{ p: 2, borderRadius: '10px', border: '1px solid #E7DBCD', backgroundColor: '#FFFFFF' }}
                >
                  <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#65442E', mb: 1.5 }}>
                    Request Summary
                  </Typography>
                  <Box sx={{ display: 'grid', gridTemplateColumns: '1fr auto', rowGap: 1, fontSize: 14 }}>
                    <Typography variant="body2" color="text.secondary">Item</Typography>
                    <Typography variant="body2" fontWeight={600}>{selectedItem?.name}</Typography>
                    {chosenPlan && (
                      <>
                        <Typography variant="body2" color="text.secondary">Billing Plan</Typography>
                        <Typography variant="body2" fontWeight={600}>
                          {PLAN_LABELS[chosenPlan.billingCycle] || chosenPlan.billingCycle}
                        </Typography>
                      </>
                    )}
                    <Typography variant="body2" color="text.secondary">Quantity</Typography>
                    <Typography variant="body2" fontWeight={600}>{quantity}</Typography>
                    <Typography variant="body2" color="text.secondary">Catalog Unit Price</Typography>
                    <Typography variant="body2" fontWeight={600}>
                      {formatCurrencyValue(displayUnitPrice, displayCurrency)}
                    </Typography>
                  </Box>
                  {customerMessage.trim() && (
                    <Box sx={{ mt: 1.5, pt: 1.25, borderTop: '1px solid #EFE4D6' }}>
                      <Typography variant="caption" color="text.secondary">Your Note:</Typography>
                      <Typography variant="body2" sx={{ mt: 0.25 }}>{customerMessage.trim()}</Typography>
                    </Box>
                  )}
                  <Typography variant="caption" sx={{ display: 'block', mt: 1.5, color: '#8A7362' }}>
                    Applicable taxes, discounts, and currency conversion will be finalized on the quotation issued by the billing team.
                  </Typography>
                </Paper>
              )}
            </Box>
          )}
        </DialogContent>
        <DialogActions sx={{ px: 3, py: 2, borderTop: '1px solid #EFE4D6' }}>
          {step === 'success' ? (
            <>
              <Button onClick={closeRequestDialog} sx={{ textTransform: 'none', color: '#65442E' }}>
                Continue Browsing
              </Button>
              <Button
                variant="contained"
                onClick={() => navigate('/portal/purchase-requests')}
                sx={{ textTransform: 'none', backgroundColor: '#65442E', '&:hover': { backgroundColor: '#523624' } }}
              >
                Track Purchase Requests
              </Button>
            </>
          ) : step === 'review' ? (
            <>
              <Button onClick={() => setStep('configure')} disabled={submitting} sx={{ textTransform: 'none', color: '#65442E' }}>
                Back
              </Button>
              <Button
                variant="contained"
                onClick={handleSubmitRequest}
                disabled={submitting}
                sx={{ textTransform: 'none', backgroundColor: '#65442E', '&:hover': { backgroundColor: '#523624' } }}
              >
                {submitting ? 'Submitting...' : 'Confirm & Submit Request'}
              </Button>
            </>
          ) : (
            <>
              <Button onClick={closeRequestDialog} sx={{ textTransform: 'none', color: '#65442E' }}>
                Cancel
              </Button>
              <Button
                variant="contained"
                onClick={handleReview}
                sx={{ textTransform: 'none', backgroundColor: '#65442E', '&:hover': { backgroundColor: '#523624' } }}
              >
                Review Request
              </Button>
            </>
          )}
        </DialogActions>
      </Dialog>
    </Box>
  );
}

export default CustomerProducts;
