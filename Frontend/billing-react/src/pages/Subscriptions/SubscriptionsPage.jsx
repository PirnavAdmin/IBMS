import { useCallback, useEffect, useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import LinearProgress from '@mui/material/LinearProgress';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddOutlined from '@mui/icons-material/AddOutlined';
import BoltOutlined from '@mui/icons-material/BoltOutlined';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import NotificationsActiveOutlined from '@mui/icons-material/NotificationsActiveOutlined';
import PauseCircleOutline from '@mui/icons-material/PauseCircleOutline';
import PlayArrowOutlined from '@mui/icons-material/PlayArrowOutlined';
import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import ReplayOutlined from '@mui/icons-material/ReplayOutlined';
import RestartAltOutlined from '@mui/icons-material/RestartAltOutlined';
import SubscriptionsOutlined from '@mui/icons-material/SubscriptionsOutlined';
import VisibilityOutlined from '@mui/icons-material/VisibilityOutlined';
import CancelOutlined from '@mui/icons-material/CancelOutlined';
import HourglassEmptyOutlined from '@mui/icons-material/HourglassEmptyOutlined';
import RocketLaunchOutlined from '@mui/icons-material/RocketLaunchOutlined';
import WarningAmberOutlined from '@mui/icons-material/WarningAmberOutlined';
import ErrorOutline from '@mui/icons-material/ErrorOutline';
import LayersOutlined from '@mui/icons-material/LayersOutlined';
import { subscriptionService } from './subscriptionService.js';
import { SubscriptionReminderSettingsPanel } from './SubscriptionReminderSettingsPanel.jsx';
import { SearchField } from '../../components/SearchField.jsx';
import { FilterSelectField } from '../../components/FilterSelectField.jsx';
import { WorkspacePagination } from '../../components/WorkspacePagination.jsx';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar.jsx';
import { DashboardErrorState } from '../../components/dashboard/DashboardStates.jsx';
import { useNavbarSearch } from '../../hooks/useNavbarSearch.js';
import { getCurrentUserRoles } from '../../utils/permissionUtils.js';
import './subscriptions.css';

const STATUS_BADGE = {
  Active: { bg: '#dcfce7', color: '#166534' },
  ReadyForActivation: { bg: '#dbeafe', color: '#1e40af' },
  PendingPayment: { bg: '#fef3c7', color: '#92400e' },
  RenewalPending: { bg: '#fef3c7', color: '#92400e' },
  Expired: { bg: '#fee2e2', color: '#991b1b' },
  Suspended: { bg: '#f3e8ff', color: '#6b21a8' },
  Cancelled: { bg: '#e5e7eb', color: '#374151' },
};

const ACCESS_BADGE = {
  Active: { bg: '#dcfce7', color: '#166534' },
  ActivationPending: { bg: '#dbeafe', color: '#1e40af' },
  ActivationFailed: { bg: '#fee2e2', color: '#991b1b' },
  DeactivationPending: { bg: '#fef3c7', color: '#92400e' },
  Deactivated: { bg: '#e5e7eb', color: '#374151' },
  Inactive: { bg: '#f3f4f6', color: '#4b5563' },
};

const DELIVERY_BADGE = {
  Delivered: { bg: '#dcfce7', color: '#166534' },
  Sent: { bg: '#dcfce7', color: '#166534' },
  Pending: { bg: '#fef3c7', color: '#92400e' },
  Failed: { bg: '#fee2e2', color: '#991b1b' },
  DeadLetter: { bg: '#fee2e2', color: '#991b1b' },
  Skipped: { bg: '#f3f4f6', color: '#4b5563' },
};

const EVENT_TYPES = [
  'All',
  'PaymentReceived',
  'ReadyForActivation',
  'SubscriptionActivated',
  'SubscriptionExpiryReminder',
  'SubscriptionExpired',
  'SubscriptionRenewed',
  'SubscriptionSuspended',
  'SubscriptionCancelled',
];

const formatUtcDate = (value) => {
  if (!value) return '—';
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? '—' : d.toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' });
};

const formatUtcDateTime = (value) => {
  if (!value) return '—';
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? '—' : d.toLocaleString('en-IN');
};

const StatusPill = ({ label, palette = STATUS_BADGE }) => {
  const style = palette[label] || { bg: '#e5e7eb', color: '#374151' };
  return (
    <Chip
      size="small"
      label={label || '—'}
      sx={{
        bgcolor: style.bg,
        color: style.color,
        fontWeight: 700,
        fontSize: '0.74rem',
        height: 24,
      }}
    />
  );
};

export function SubscriptionsPage() {
  const userRoles = getCurrentUserRoles().map((r) => r.toLowerCase());
  const canManageSubscriptions = userRoles.some((r) => ['tenantadmin', 'superadmin', 'admin', 'billingmanager'].includes(r));
  const canRunLifecycle = userRoles.some((r) => ['tenantadmin', 'superadmin', 'admin'].includes(r));

  const [activeTab, setActiveTab] = useState('subscriptions');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [toast, setToast] = useState('');
  const [toastSeverity, setToastSeverity] = useState('success');

  // Subscriptions list
  const [subscriptions, setSubscriptions] = useState([]);
  const [summary, setSummary] = useState(null);
  const [statusFilter, setStatusFilter] = useState('All');
  const [expiringSoonOnly, setExpiringSoonOnly] = useState(false);
  const [search, setSearch] = useState('');
  const [pageNumber, setPageNumber] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [totalCount, setTotalCount] = useState(0);

  useNavbarSearch(search, (value) => {
    setSearch(value);
    setPageNumber(1);
  }, 'Search subscriptions...');

  // Create modal
  const [showCreate, setShowCreate] = useState(false);
  const [creating, setCreating] = useState(false);
  const [createError, setCreateError] = useState('');
  const [customers, setCustomers] = useState([]);
  const [products, setProducts] = useState([]);
  const [lookupsLoading, setLookupsLoading] = useState(false);
  const [createForm, setCreateForm] = useState({
    customerId: '',
    productId: '',
    billingCycle: 'Monthly',
    durationDays: 30,
    startDateUtc: '',
    createInvoice: true,
    sendInvoice: false,
    autoActivateOnPayment: false,
    notes: '',
  });

  // Details modal
  const [selectedDetail, setSelectedDetail] = useState(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [actionBusy, setActionBusy] = useState(false);
  const [runningLifecycle, setRunningLifecycle] = useState(false);

  // Trigger logs
  const [triggers, setTriggers] = useState([]);
  const [triggerEventType, setTriggerEventType] = useState('All');
  const [triggerDeliveryStatus, setTriggerDeliveryStatus] = useState('All');
  const [triggerPage, setTriggerPage] = useState(1);
  const [triggerPageSize, setTriggerPageSize] = useState(15);
  const [triggerTotal, setTriggerTotal] = useState(0);
  const [retryingId, setRetryingId] = useState(null);

  const notify = (msg, severity = 'success') => {
    setToastSeverity(severity);
    setToast(msg);
  };

  const loadSubscriptions = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const [listRes, sumRes] = await Promise.all([
        subscriptionService.getSubscriptions({
          search: search.trim() || undefined,
          status: statusFilter,
          expiringSoonOnly,
          expiringWithinDays: 7,
          pageNumber,
          pageSize,
        }),
        subscriptionService.getSummary(7),
      ]);
      const paged = listRes?.data || listRes;
      setSubscriptions(paged?.items || []);
      setTotalCount(paged?.totalCount || 0);
      setSummary(sumRes?.data || sumRes || null);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to load subscriptions.');
    } finally {
      setLoading(false);
    }
  }, [search, statusFilter, expiringSoonOnly, pageNumber, pageSize]);

  const loadTriggers = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const res = await subscriptionService.getTriggerEvents({
        eventType: triggerEventType,
        deliveryStatus: triggerDeliveryStatus,
        pageNumber: triggerPage,
        pageSize: triggerPageSize,
      });
      const paged = res?.data || res;
      setTriggers(paged?.items || []);
      setTriggerTotal(paged?.totalCount || 0);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to load trigger logs.');
    } finally {
      setLoading(false);
    }
  }, [triggerEventType, triggerDeliveryStatus, triggerPage, triggerPageSize]);

  useEffect(() => {
    if (activeTab === 'subscriptions') loadSubscriptions();
    if (activeTab === 'triggers') loadTriggers();
  }, [activeTab, loadSubscriptions, loadTriggers]);

  const openCreateModal = async () => {
    setCreateError('');
    setShowCreate(true);
    setLookupsLoading(true);
    try {
      const [custRes, prodRes] = await Promise.all([
        subscriptionService.getCustomers(),
        subscriptionService.getProducts(),
      ]);
      const custItems = custRes?.data?.items || custRes?.items || custRes?.data || [];
      const prodItems = prodRes?.data?.items || prodRes?.items || prodRes?.data || [];
      setCustomers(Array.isArray(custItems) ? custItems : []);
      setProducts(Array.isArray(prodItems) ? prodItems : []);
    } catch {
      setCreateError('Unable to load customers or products. Please try again.');
    } finally {
      setLookupsLoading(false);
    }
  };

  const handleCreateSubmit = async (e) => {
    e.preventDefault();
    if (creating) return;
    setCreating(true);
    setCreateError('');
    try {
      await subscriptionService.createSubscription({
        customerId: Number(createForm.customerId),
        productId: Number(createForm.productId),
        billingCycle: createForm.billingCycle,
        durationDays: createForm.billingCycle === 'Custom' ? Number(createForm.durationDays) : null,
        startDateUtc: createForm.startDateUtc ? new Date(createForm.startDateUtc).toISOString() : null,
        createInvoice: true,
        sendInvoice: true,
        autoActivateOnPayment: false,
        notes: createForm.notes || null,
      });
      setShowCreate(false);
      setCreateForm({
        customerId: '',
        productId: '',
        billingCycle: 'Monthly',
        durationDays: 30,
        startDateUtc: '',
        createInvoice: true,
        sendInvoice: false,
        autoActivateOnPayment: false,
        notes: '',
      });
      notify('Software subscription created successfully.');
      loadSubscriptions();
    } catch (err) {
      setCreateError(err?.response?.data?.message || err?.message || 'Failed to create subscription.');
    } finally {
      setCreating(false);
    }
  };

  const openDetails = async (id) => {
    setDetailLoading(true);
    setError('');
    try {
      const res = await subscriptionService.getById(id);
      setSelectedDetail(res?.data || res);
    } catch (err) {
      notify(err?.response?.data?.message || err?.message || 'Failed to load subscription details.', 'error');
    } finally {
      setDetailLoading(false);
    }
  };

  const handleLifecycleAction = async (id, action) => {
    if (actionBusy) return;
    setActionBusy(true);
    try {
      if (action === 'activate') await subscriptionService.activateSubscription(id, 'Activated by admin');
      if (action === 'confirm-activation') await subscriptionService.confirmActivation(id, { success: true, notes: 'Access activation confirmed' });
      if (action === 'confirm-deactivation') await subscriptionService.confirmDeactivation(id, { success: true, notes: 'Access deactivation confirmed' });
      if (action === 'suspend') await subscriptionService.suspendSubscription(id, 'Suspended by admin');
      if (action === 'cancel') await subscriptionService.cancelSubscription(id, 'Cancelled by admin');
      if (action === 'renew') await subscriptionService.renewSubscription(id, { createInvoice: true });
      notify(`Subscription ${action} action completed.`);
      await openDetails(id);
      loadSubscriptions();
    } catch (err) {
      notify(err?.response?.data?.message || err?.message || `Failed to ${action} subscription.`, 'error');
    } finally {
      setActionBusy(false);
    }
  };

  const handleRunLifecycleNow = async () => {
    if (runningLifecycle) return;
    setRunningLifecycle(true);
    try {
      const res = await subscriptionService.runLifecycleNow();
      notify(res?.message || 'Subscription lifecycle check completed.');
      if (activeTab === 'subscriptions') loadSubscriptions();
      if (activeTab === 'triggers') loadTriggers();
    } catch (err) {
      notify(err?.response?.data?.message || err?.message || 'Failed to run lifecycle check.', 'error');
    } finally {
      setRunningLifecycle(false);
    }
  };

  const handleRetryTrigger = async (id) => {
    setRetryingId(id);
    try {
      await subscriptionService.retryTriggerEvent(id);
      notify('Trigger event retry dispatched.');
      loadTriggers();
    } catch (err) {
      notify(err?.response?.data?.message || err?.message || 'Failed to retry trigger event.', 'error');
    } finally {
      setRetryingId(null);
    }
  };

  const kpiCards = summary ? [
    { key: 'All', label: 'Total', value: summary.totalCount, expiring: false, tone: 'total', icon: <LayersOutlined fontSize="small" /> },
    { key: 'Active', label: 'Active', value: summary.activeCount, expiring: false, tone: 'active', icon: <CheckCircleOutline fontSize="small" /> },
    { key: 'PendingPayment', label: 'Pending Payment', value: summary.pendingPaymentCount, expiring: false, tone: 'pending', icon: <HourglassEmptyOutlined fontSize="small" /> },
    { key: 'ReadyForActivation', label: 'Ready to Activate', value: summary.readyForActivationCount, expiring: false, tone: 'ready', icon: <RocketLaunchOutlined fontSize="small" /> },
    { key: 'ExpiringSoon', label: 'Expiring (7d)', value: summary.expiringSoonCount, expiring: true, tone: 'expiring', icon: <WarningAmberOutlined fontSize="small" /> },
    { key: 'Expired', label: 'Expired', value: summary.expiredCount, expiring: false, tone: 'expired', icon: <ErrorOutline fontSize="small" /> },
    { key: 'Suspended', label: 'Suspended', value: summary.suspendedCount, expiring: false, tone: 'suspended', icon: <PauseCircleOutline fontSize="small" /> },
  ] : [];

  const handleKpiClick = (kpi) => {
    if (kpi.expiring) {
      setExpiringSoonOnly(true);
      setStatusFilter('Active');
    } else {
      setExpiringSoonOnly(false);
      setStatusFilter(kpi.key);
    }
    setPageNumber(1);
  };

  const hasSubFilters = Boolean(search.trim() || statusFilter !== 'All' || expiringSoonOnly);
  const selectedCustomer = customers.find((c) => String(c.id) === String(createForm.customerId)) || null;
  const serviceItems = products.filter((p) => String(p.type || '').toLowerCase() === 'service');
  const subscriptionServices = serviceItems.filter((p) => p.isSubscriptionEnabled);
  const selectableProducts = subscriptionServices.length > 0 ? subscriptionServices : serviceItems;
  const selectedProduct = selectableProducts.find((p) => String(p.id) === String(createForm.productId)) || null;

  return (
    <main className="subscriptions-page">
      <div className="subscriptions-shell">
        <header className="subscriptions-header">
          <div>
            <span className="subscriptions-eyebrow">Billing &amp; Licensing</span>
            <h1>Software Subscriptions</h1>
            <p>Manage software product subscriptions, configurable expiry reminders, renewals, and event triggers.</p>
          </div>
          <div className="subscriptions-header-actions">
            {activeTab !== 'reminders' && (
              <Button
                variant="outlined"
                startIcon={<RefreshOutlined />}
                disabled={loading}
                onClick={() => (activeTab === 'subscriptions' ? loadSubscriptions() : loadTriggers())}
              >
                Refresh
              </Button>
            )}
            {canRunLifecycle && (
              <Button
                variant="outlined"
                startIcon={<PlayArrowOutlined />}
                disabled={runningLifecycle}
                onClick={handleRunLifecycleNow}
              >
                {runningLifecycle ? 'Running...' : 'Run Lifecycle Check'}
              </Button>
            )}
            {canManageSubscriptions && (
              <Button
                variant="contained"
                startIcon={<AddOutlined />}
                onClick={openCreateModal}
              >
                New Subscription
              </Button>
            )}
          </div>
        </header>

        <Box sx={{ borderBottom: 1, borderColor: 'divider' }}>
          <Tabs
            value={activeTab}
            onChange={(_, val) => setActiveTab(val)}
            aria-label="Subscription workspace sections"
          >
            <Tab
              value="subscriptions"
              icon={<SubscriptionsOutlined fontSize="small" />}
              iconPosition="start"
              label="Subscriptions"
            />
            <Tab
              value="reminders"
              icon={<NotificationsActiveOutlined fontSize="small" />}
              iconPosition="start"
              label="Reminder Settings"
            />
            <Tab
              value="triggers"
              icon={<BoltOutlined fontSize="small" />}
              iconPosition="start"
              label="Trigger & Event Logs"
            />
          </Tabs>
        </Box>

        {activeTab === 'subscriptions' && (
          <>
            {kpiCards.length > 0 && (
              <div className="subscriptions-kpi-grid">
                {kpiCards.map((kpi) => {
                  const isActive = kpi.expiring
                    ? expiringSoonOnly
                    : (!expiringSoonOnly && statusFilter === kpi.key);
                  return (
                    <button
                      key={kpi.label}
                      type="button"
                      className={`subscriptions-kpi-card tone-${kpi.tone}${isActive ? ' is-active' : ''}`}
                      onClick={() => handleKpiClick(kpi)}
                    >
                      <div className="subscriptions-kpi-top">
                        <span className="subscriptions-kpi-label">{kpi.label}</span>
                        <span className="subscriptions-kpi-icon" aria-hidden="true">{kpi.icon}</span>
                      </div>
                      <div className="subscriptions-kpi-value">{kpi.value}</div>
                    </button>
                  );
                })}
              </div>
            )}

            {error ? (
              <DashboardErrorState title="Unable to load subscriptions" message={error} onRetry={loadSubscriptions} />
            ) : (
              <div className="subscriptions-panel">
                <div className="subscriptions-toolbar">
                  <div className="subscriptions-toolbar-search">
                    <SearchField
                      fullWidth
                      size="small"
                      label="Search subscriptions"
                      placeholder="Search code, customer, or software..."
                      value={search}
                      onChange={(val) => {
                        setSearch(val);
                        setPageNumber(1);
                      }}
                    />
                  </div>

                  <FilterSelectField
                    select
                    size="small"
                    label="Status"
                    value={expiringSoonOnly ? 'ExpiringSoon' : statusFilter}
                    onChange={(e) => {
                      const v = e.target.value;
                      if (v === 'ExpiringSoon') {
                        setExpiringSoonOnly(true);
                        setStatusFilter('Active');
                      } else {
                        setExpiringSoonOnly(false);
                        setStatusFilter(v);
                      }
                      setPageNumber(1);
                    }}
                    sx={{ minWidth: 210 }}
                  >
                    <MenuItem value="All">All Statuses</MenuItem>
                    <MenuItem value="Active">Active</MenuItem>
                    <MenuItem value="ExpiringSoon">Expiring Soon (7 days)</MenuItem>
                    <MenuItem value="ReadyForActivation">Ready for Activation</MenuItem>
                    <MenuItem value="PendingPayment">Pending Payment</MenuItem>
                    <MenuItem value="RenewalPending">Renewal Pending</MenuItem>
                    <MenuItem value="Expired">Expired</MenuItem>
                    <MenuItem value="Suspended">Suspended</MenuItem>
                    <MenuItem value="Cancelled">Cancelled</MenuItem>
                  </FilterSelectField>

                  {hasSubFilters && (
                    <Button
                      type="button"
                      variant="text"
                      startIcon={<RestartAltOutlined />}
                      onClick={() => {
                        setSearch('');
                        setStatusFilter('All');
                        setExpiringSoonOnly(false);
                        setPageNumber(1);
                      }}
                    >
                      Reset
                    </Button>
                  )}
                </div>

                {loading && <LinearProgress />}
                <TableContainer className="subscriptions-table-wrap">
                  <Table size="small" aria-label="Software subscriptions">
                    <TableHead>
                      <TableRow>
                        <TableCell>Code</TableCell>
                        <TableCell>Customer</TableCell>
                        <TableCell>Software Product</TableCell>
                        <TableCell>Cycle</TableCell>
                        <TableCell>Expiry (UTC)</TableCell>
                        <TableCell>Payment</TableCell>
                        <TableCell>Subscription</TableCell>
                        <TableCell>Access</TableCell>
                        <TableCell align="right">Actions</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {!loading && subscriptions.length === 0 ? (
                        <TableRow>
                          <TableCell colSpan={9} align="center" sx={{ py: 5, color: 'text.secondary' }}>
                            No subscriptions found.
                          </TableCell>
                        </TableRow>
                      ) : (
                        subscriptions.map((sub) => (
                          <TableRow key={sub.id} hover>
                            <TableCell className="subscriptions-code-cell">{sub.subscriptionCode}</TableCell>
                            <TableCell sx={{ fontWeight: 600 }}>{sub.customerName}</TableCell>
                            <TableCell>{sub.softwareProductName}</TableCell>
                            <TableCell>{sub.billingCycle}</TableCell>
                            <TableCell>
                              <Stack direction="row" spacing={1} alignItems="center">
                                <span>{formatUtcDate(sub.expiryDateUtc)}</span>
                                {sub.isExpiringSoon && (
                                  <Chip
                                    size="small"
                                    label={`${sub.daysRemaining}d left`}
                                    sx={{ bgcolor: '#fef3c7', color: '#92400e', fontWeight: 700, height: 20, fontSize: '0.7rem' }}
                                  />
                                )}
                              </Stack>
                            </TableCell>
                            <TableCell>{sub.paymentStatus}</TableCell>
                            <TableCell>
                              <StatusPill label={sub.subscriptionStatus} />
                            </TableCell>
                            <TableCell>
                              <StatusPill label={sub.accessStatus || 'Inactive'} palette={ACCESS_BADGE} />
                            </TableCell>
                            <TableCell align="right">
                              <Button
                                size="small"
                                variant="outlined"
                                startIcon={<VisibilityOutlined fontSize="small" />}
                                onClick={() => openDetails(sub.id)}
                                sx={{ borderRadius: 2, textTransform: 'none', fontWeight: 600, py: 0.35 }}
                              >
                                View
                              </Button>
                            </TableCell>
                          </TableRow>
                        ))
                      )}
                    </TableBody>
                  </Table>
                </TableContainer>
                <div className="subscriptions-pagination">
                  <WorkspacePagination
                    page={pageNumber}
                    pageSize={pageSize}
                    totalCount={totalCount}
                    itemLabel="subscriptions"
                    disabled={loading}
                    onPageChange={setPageNumber}
                    onPageSizeChange={(size) => {
                      setPageSize(size);
                      setPageNumber(1);
                    }}
                  />
                </div>
              </div>
            )}
          </>
        )}

        {activeTab === 'reminders' && (
          <SubscriptionReminderSettingsPanel
            showHeader
            onSaved={(msg) => notify(msg, 'success')}
          />
        )}

        {activeTab === 'triggers' && (
          <>
            {error ? (
              <DashboardErrorState title="Unable to load trigger logs" message={error} onRetry={loadTriggers} />
            ) : (
              <div className="subscriptions-panel">
                <div className="subscriptions-toolbar">
                  <FilterSelectField
                    select
                    size="small"
                    label="Event Type"
                    value={triggerEventType}
                    onChange={(e) => {
                      setTriggerEventType(e.target.value);
                      setTriggerPage(1);
                    }}
                    sx={{ minWidth: 230 }}
                  >
                    {EVENT_TYPES.map((et) => (
                      <MenuItem key={et} value={et}>{et === 'All' ? 'All Event Types' : et}</MenuItem>
                    ))}
                  </FilterSelectField>

                  <FilterSelectField
                    select
                    size="small"
                    label="Delivery Status"
                    value={triggerDeliveryStatus}
                    onChange={(e) => {
                      setTriggerDeliveryStatus(e.target.value);
                      setTriggerPage(1);
                    }}
                    sx={{ minWidth: 200 }}
                  >
                    <MenuItem value="All">All Delivery Statuses</MenuItem>
                    <MenuItem value="Delivered">Delivered</MenuItem>
                    <MenuItem value="Pending">Pending</MenuItem>
                    <MenuItem value="Failed">Failed</MenuItem>
                    <MenuItem value="DeadLetter">DeadLetter</MenuItem>
                  </FilterSelectField>
                </div>

                {loading && <LinearProgress />}
                <TableContainer className="subscriptions-table-wrap">
                  <Table size="small" aria-label="Subscription trigger logs">
                    <TableHead>
                      <TableRow>
                        <TableCell>Event Date (UTC)</TableCell>
                        <TableCell>Event Type</TableCell>
                        <TableCell>Subscription</TableCell>
                        <TableCell>Software</TableCell>
                        <TableCell>Webhook Delivery</TableCell>
                        <TableCell>Email Delivery</TableCell>
                        <TableCell>Retries</TableCell>
                        <TableCell align="right">Action</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {!loading && triggers.length === 0 ? (
                        <TableRow>
                          <TableCell colSpan={8} align="center" sx={{ py: 5, color: 'text.secondary' }}>
                            No trigger events logged yet.
                          </TableCell>
                        </TableRow>
                      ) : (
                        triggers.map((t) => (
                          <TableRow key={t.id} hover>
                            <TableCell>{formatUtcDateTime(t.eventDateUtc)}</TableCell>
                            <TableCell sx={{ fontWeight: 700 }}>{t.EventType || t.eventType}</TableCell>
                            <TableCell className="subscriptions-code-cell">{t.subscriptionCode || `#${t.subscriptionId}`}</TableCell>
                            <TableCell>{t.softwareProductName}</TableCell>
                            <TableCell>
                              <StatusPill label={t.deliveryStatus} palette={DELIVERY_BADGE} />
                            </TableCell>
                            <TableCell>
                              <StatusPill label={t.emailDeliveryStatus} palette={DELIVERY_BADGE} />
                            </TableCell>
                            <TableCell>{t.retryCount}</TableCell>
                            <TableCell align="right">
                              {canManageSubscriptions && (t.deliveryStatus === 'Failed' || t.deliveryStatus === 'DeadLetter' || t.emailDeliveryStatus === 'Failed') && (
                                <Button
                                  size="small"
                                  variant="outlined"
                                  startIcon={<ReplayOutlined fontSize="small" />}
                                  disabled={retryingId === t.id}
                                  onClick={() => handleRetryTrigger(t.id)}
                                  sx={{ borderRadius: 2, textTransform: 'none', fontWeight: 600, py: 0.35 }}
                                >
                                  {retryingId === t.id ? 'Retrying...' : 'Retry'}
                                </Button>
                              )}
                            </TableCell>
                          </TableRow>
                        ))
                      )}
                    </TableBody>
                  </Table>
                </TableContainer>
                <div className="subscriptions-pagination">
                  <WorkspacePagination
                    page={triggerPage}
                    pageSize={triggerPageSize}
                    totalCount={triggerTotal}
                    itemLabel="events"
                    disabled={loading}
                    onPageChange={setTriggerPage}
                    onPageSizeChange={(size) => {
                      setTriggerPageSize(size);
                      setTriggerPage(1);
                    }}
                  />
                </div>
              </div>
            )}
          </>
        )}
      </div>

      {/* Create Subscription Dialog */}
      <Dialog
        open={showCreate}
        onClose={() => !creating && setShowCreate(false)}
        fullWidth
        maxWidth="sm"
        aria-labelledby="create-subscription-title"
      >
        <form onSubmit={handleCreateSubmit}>
          <DialogTitle id="create-subscription-title">Create Software Subscription</DialogTitle>
          <DialogContent dividers>
            {createError && <Alert severity="error" sx={{ mb: 2 }}>{createError}</Alert>}
            {lookupsLoading && <LinearProgress sx={{ mb: 2 }} />}
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Autocomplete
                options={customers}
                value={selectedCustomer}
                getOptionLabel={(option) => `${option.name || ''}${option.email ? ` (${option.email})` : ''}`}
                isOptionEqualToValue={(option, value) => option.id === value.id}
                onChange={(_, value) => setCreateForm((f) => ({ ...f, customerId: value ? String(value.id) : '' }))}
                renderInput={(params) => (
                  <TextField {...params} required label="Customer" placeholder="Search customer..." />
                )}
              />

              <Autocomplete
                options={selectableProducts}
                value={selectedProduct}
                noOptionsText="No services found. Create a Service in Products & Services first."
                getOptionLabel={(option) => `${option.name || ''}${option.productCode ? ` (${option.productCode})` : ''}${option.isSubscriptionEnabled ? ' [Subscription]' : ''}`}
                isOptionEqualToValue={(option, value) => option.id === value.id}
                onChange={(_, value) => setCreateForm((f) => ({ ...f, productId: value ? String(value.id) : '' }))}
                renderInput={(params) => (
                  <TextField {...params} required label="Software Service" placeholder="Search services..." />
                )}
              />

              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                <TextField
                  select
                  fullWidth
                  required
                  label="Billing Cycle"
                  value={createForm.billingCycle}
                  onChange={(e) => setCreateForm((f) => ({ ...f, billingCycle: e.target.value }))}
                >
                  <MenuItem value="Weekly">Weekly</MenuItem>
                  <MenuItem value="Monthly">Monthly</MenuItem>
                  <MenuItem value="Quarterly">Quarterly</MenuItem>
                  <MenuItem value="Half-Yearly">Half-Yearly</MenuItem>
                  <MenuItem value="Yearly">Yearly</MenuItem>
                  <MenuItem value="Custom">Custom Days</MenuItem>
                </TextField>

                {createForm.billingCycle === 'Custom' ? (
                  <TextField
                    fullWidth
                    required
                    type="number"
                    label="Duration (Days)"
                    inputProps={{ min: 1 }}
                    value={createForm.durationDays}
                    onChange={(e) => setCreateForm((f) => ({ ...f, durationDays: e.target.value }))}
                  />
                ) : (
                  <TextField
                    fullWidth
                    type="date"
                    label="Start Date (Optional)"
                    InputLabelProps={{ shrink: true }}
                    value={createForm.startDateUtc}
                    onChange={(e) => setCreateForm((f) => ({ ...f, startDateUtc: e.target.value }))}
                  />
                )}
              </Stack>

              {createForm.billingCycle === 'Custom' && (
                <TextField
                  fullWidth
                  type="date"
                  label="Start Date (Optional)"
                  InputLabelProps={{ shrink: true }}
                  value={createForm.startDateUtc}
                  onChange={(e) => setCreateForm((f) => ({ ...f, startDateUtc: e.target.value }))}
                />
              )}

              <Alert severity="info" sx={{ borderRadius: 2 }}>
                An invoice with the online payment link will be automatically created, issued, and emailed to the customer. External software access remains inactive until payment is verified and confirmed by the service admin.
              </Alert>

              <TextField
                fullWidth
                multiline
                minRows={2}
                label="Notes (Optional)"
                placeholder="Optional internal or renewal notes..."
                value={createForm.notes}
                onChange={(e) => setCreateForm((f) => ({ ...f, notes: e.target.value }))}
              />
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button type="button" disabled={creating} onClick={() => setShowCreate(false)}>
              Cancel
            </Button>
            <Button type="submit" variant="contained" disabled={creating || !createForm.customerId || !createForm.productId}>
              {creating ? 'Creating...' : 'Create Subscription'}
            </Button>
          </DialogActions>
        </form>
      </Dialog>

      {/* Details & History Dialog */}
      <Dialog
        open={Boolean(selectedDetail || detailLoading)}
        onClose={() => !actionBusy && setSelectedDetail(null)}
        fullWidth
        maxWidth="md"
        aria-labelledby="subscription-detail-title"
      >
        <DialogTitle id="subscription-detail-title">
          {selectedDetail ? `${selectedDetail.subscriptionCode} — ${selectedDetail.softwareProductName}` : 'Subscription Details'}
        </DialogTitle>
        <DialogContent dividers>
          {detailLoading ? (
            <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: 1.5, py: 4 }}>
              <CircularProgress size={22} />
              <span>Loading subscription details...</span>
            </Box>
          ) : selectedDetail && (
            <>
              <div className="subscriptions-detail-grid">
                <div className="subscriptions-detail-item">
                  <span>Customer</span>
                  <strong>{selectedDetail.customerName}</strong>
                </div>
                <div className="subscriptions-detail-item">
                  <span>Billing Cycle</span>
                  <strong>{selectedDetail.billingCycle}</strong>
                </div>
                <div className="subscriptions-detail-item">
                  <span>Subscription Status</span>
                  <Box sx={{ mt: 0.5 }}><StatusPill label={selectedDetail.subscriptionStatus} /></Box>
                </div>
                <div className="subscriptions-detail-item">
                  <span>External Access Status</span>
                  <Box sx={{ mt: 0.5 }}><StatusPill label={selectedDetail.accessStatus || 'Inactive'} palette={ACCESS_BADGE} /></Box>
                </div>
                <div className="subscriptions-detail-item">
                  <span>Payment Status</span>
                  <strong>{selectedDetail.paymentStatus}</strong>
                </div>
                <div className="subscriptions-detail-item">
                  <span>External Reference</span>
                  <strong>{selectedDetail.externalReference || '—'}</strong>
                </div>
                <div className="subscriptions-detail-item">
                  <span>Start Date (UTC)</span>
                  <strong>{formatUtcDateTime(selectedDetail.startDateUtc)}</strong>
                </div>
                <div className="subscriptions-detail-item">
                  <span>Expiry Date (UTC)</span>
                  <strong>{formatUtcDateTime(selectedDetail.expiryDateUtc)}</strong>
                </div>
              </div>

              {(selectedDetail.latestInvoiceId || selectedDetail.invoiceId) && (
                <Box sx={{ mb: 2 }}>
                  <Button
                    component={RouterLink}
                    to={`/invoices/${selectedDetail.latestInvoiceId || selectedDetail.invoiceId}`}
                    size="small"
                    variant="outlined"
                  >
                    View Linked Invoice #{selectedDetail.latestInvoiceId || selectedDetail.invoiceId}
                  </Button>
                </Box>
              )}

              {canManageSubscriptions && (
                <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 2.5 }}>
                  {(selectedDetail.subscriptionStatus === 'ReadyForActivation' || selectedDetail.accessStatus === 'ActivationPending') && (
                    <Button
                      variant="contained"
                      startIcon={<CheckCircleOutline />}
                      disabled={actionBusy}
                      onClick={() => handleLifecycleAction(selectedDetail.id, 'confirm-activation')}
                    >
                      Confirm Access Activation
                    </Button>
                  )}
                  {selectedDetail.accessStatus === 'DeactivationPending' && (
                    <Button
                      variant="outlined"
                      color="warning"
                      startIcon={<PauseCircleOutline />}
                      disabled={actionBusy}
                      onClick={() => handleLifecycleAction(selectedDetail.id, 'confirm-deactivation')}
                    >
                      Confirm Access Deactivation
                    </Button>
                  )}
                  {selectedDetail.subscriptionStatus !== 'Cancelled' && (
                    <Button
                      variant="outlined"
                      startIcon={<ReplayOutlined />}
                      disabled={actionBusy}
                      onClick={() => handleLifecycleAction(selectedDetail.id, 'renew')}
                    >
                      Renew (Create Invoice)
                    </Button>
                  )}
                  {selectedDetail.subscriptionStatus === 'Active' && (
                    <Button
                      variant="outlined"
                      color="warning"
                      startIcon={<PauseCircleOutline />}
                      disabled={actionBusy}
                      onClick={() => handleLifecycleAction(selectedDetail.id, 'suspend')}
                    >
                      Suspend
                    </Button>
                  )}
                  {selectedDetail.subscriptionStatus !== 'Cancelled' && (
                    <Button
                      variant="outlined"
                      color="error"
                      startIcon={<CancelOutlined />}
                      disabled={actionBusy}
                      onClick={() => handleLifecycleAction(selectedDetail.id, 'cancel')}
                    >
                      Cancel
                    </Button>
                  )}
                </Stack>
              )}

              <Typography variant="subtitle1" sx={{ fontWeight: 700, mb: 1 }}>
                Subscription &amp; Renewal History
              </Typography>
              {(selectedDetail.history || []).length === 0 ? (
                <Typography variant="body2" color="text.secondary">No history entries recorded yet.</Typography>
              ) : (
                <TableContainer component={Paper} variant="outlined">
                  <Table size="small">
                    <TableHead>
                      <TableRow>
                        <TableCell>Action</TableCell>
                        <TableCell>Transition</TableCell>
                        <TableCell>Date (UTC)</TableCell>
                        <TableCell>Notes</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {selectedDetail.history.map((h) => (
                        <TableRow key={h.id}>
                          <TableCell sx={{ fontWeight: 600 }}>{h.action}</TableCell>
                          <TableCell>{h.previousStatus || 'None'} &rarr; {h.NewStatus || h.newStatus}</TableCell>
                          <TableCell>{formatUtcDateTime(h.createdAtUtc)}</TableCell>
                          <TableCell>{h.notes || '—'}</TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </TableContainer>
              )}
            </>
          )}
        </DialogContent>
        <DialogActions>
          <Button disabled={actionBusy} onClick={() => setSelectedDetail(null)}>Close</Button>
        </DialogActions>
      </Dialog>

      <FeedbackSnackbar message={toast} severity={toastSeverity} onClose={() => setToast('')} />
    </main>
  );
}
export default SubscriptionsPage;
