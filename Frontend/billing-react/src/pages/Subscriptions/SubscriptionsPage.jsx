import React, { useCallback, useEffect, useState } from 'react';
import { subscriptionService } from './subscriptionService.js';
import { getCurrentUserRoles } from '../../utils/permissionUtils.js';

const STATUS_BADGE = {
  Active: { bg: '#dcfce7', color: '#166534' },
  ReadyForActivation: { bg: '#dbeafe', color: '#1e40af' },
  PendingPayment: { bg: '#fef3c7', color: '#92400e' },
  Expired: { bg: '#fee2e2', color: '#991b1b' },
  Suspended: { bg: '#f3e8ff', color: '#6b21a8' },
  Cancelled: { bg: '#e5e7eb', color: '#374151' },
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

export function SubscriptionsPage() {
  const userRoles = getCurrentUserRoles().map((r) => r.toLowerCase());
  const canManageSubscriptions = userRoles.some((r) => ['tenantadmin', 'superadmin', 'admin', 'billingmanager'].includes(r));
  const canRunLifecycle = userRoles.some((r) => ['tenantadmin', 'superadmin', 'admin'].includes(r));

  const [activeTab, setActiveTab] = useState('subscriptions');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [toast, setToast] = useState('');

  // Subscriptions list
  const [subscriptions, setSubscriptions] = useState([]);
  const [summary, setSummary] = useState(null);
  const [statusFilter, setStatusFilter] = useState('All');
  const [expiringSoonOnly, setExpiringSoonOnly] = useState(false);
  const [search, setSearch] = useState('');
  const [pageNumber, setPageNumber] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const pageSize = 10;

  // Create modal
  const [showCreate, setShowCreate] = useState(false);
  const [customers, setCustomers] = useState([]);
  const [products, setProducts] = useState([]);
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

  // Reminder settings
  const [reminderSettings, setReminderSettings] = useState({
    remindersEnabled: true,
    reminderDays: [3, 2, 1],
    emailDeliveryEnabled: true,
    webhookDeliveryEnabled: true,
    contactEmail: '',
    contactPhone: '',
    renewalInstructions: '',
  });
  const [newReminderDay, setNewReminderDay] = useState('');

  // Trigger logs
  const [triggers, setTriggers] = useState([]);
  const [triggerEventType, setTriggerEventType] = useState('All');
  const [triggerDeliveryStatus, setTriggerDeliveryStatus] = useState('All');
  const [triggerPage, setTriggerPage] = useState(1);
  const [triggerTotal, setTriggerTotal] = useState(0);

  const showSuccess = (msg) => {
    setToast(msg);
    setTimeout(() => setToast(''), 4000);
  };

  const loadSubscriptions = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const [listRes, sumRes] = await Promise.all([
        subscriptionService.getSubscriptions({
          search: search || undefined,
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
  }, [search, statusFilter, expiringSoonOnly, pageNumber]);

  const loadReminderSettings = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const res = await subscriptionService.getReminderSettings();
      const data = res?.data || res;
      if (data) {
        setReminderSettings({
          remindersEnabled: Boolean(data.remindersEnabled),
          reminderDays: Array.isArray(data.reminderDays) && data.reminderDays.length ? data.reminderDays : [3, 2, 1],
          emailDeliveryEnabled: Boolean(data.emailDeliveryEnabled),
          webhookDeliveryEnabled: Boolean(data.webhookDeliveryEnabled),
          contactEmail: data.contactEmail || '',
          contactPhone: data.contactPhone || '',
          renewalInstructions: data.renewalInstructions || '',
        });
      }
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to load reminder settings.');
    } finally {
      setLoading(false);
    }
  }, []);

  const loadTriggers = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const res = await subscriptionService.getTriggerEvents({
        eventType: triggerEventType,
        deliveryStatus: triggerDeliveryStatus,
        pageNumber: triggerPage,
        pageSize: 15,
      });
      const paged = res?.data || res;
      setTriggers(paged?.items || []);
      setTriggerTotal(paged?.totalCount || 0);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to load trigger logs.');
    } finally {
      setLoading(false);
    }
  }, [triggerEventType, triggerDeliveryStatus, triggerPage]);

  useEffect(() => {
    if (activeTab === 'subscriptions') loadSubscriptions();
    if (activeTab === 'reminders') loadReminderSettings();
    if (activeTab === 'triggers') loadTriggers();
  }, [activeTab, loadSubscriptions, loadReminderSettings, loadTriggers]);

  const openCreateModal = async () => {
    setShowCreate(true);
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
      // Ignore secondary lookup error; user can retry
    }
  };

  const handleCreateSubmit = async (e) => {
    e.preventDefault();
    setError('');
    try {
      await subscriptionService.createSubscription({
        customerId: Number(createForm.customerId),
        productId: Number(createForm.productId),
        billingCycle: createForm.billingCycle,
        durationDays: createForm.billingCycle === 'Custom' ? Number(createForm.durationDays) : null,
        startDateUtc: createForm.startDateUtc ? new Date(createForm.startDateUtc).toISOString() : null,
        createInvoice: createForm.createInvoice,
        sendInvoice: createForm.sendInvoice,
        autoActivateOnPayment: createForm.autoActivateOnPayment,
        notes: createForm.notes || null,
      });
      setShowCreate(false);
      showSuccess('Software subscription created.');
      loadSubscriptions();
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to create subscription.');
    }
  };

  const openDetails = async (id) => {
    setDetailLoading(true);
    setError('');
    try {
      const res = await subscriptionService.getById(id);
      setSelectedDetail(res?.data || res);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to load subscription details.');
    } finally {
      setDetailLoading(false);
    }
  };

  const handleLifecycleAction = async (id, action) => {
    setError('');
    try {
      if (action === 'activate') await subscriptionService.activateSubscription(id, 'Activated by admin');
      if (action === 'suspend') await subscriptionService.suspendSubscription(id, 'Suspended by admin');
      if (action === 'cancel') await subscriptionService.cancelSubscription(id, 'Cancelled by admin');
      if (action === 'renew') await subscriptionService.renewSubscription(id, { createInvoice: true });
      showSuccess(`Subscription ${action} action completed.`);
      await openDetails(id);
      loadSubscriptions();
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || `Failed to ${action} subscription.`);
    }
  };

  const handleSaveReminderSettings = async (e) => {
    e.preventDefault();
    setError('');
    try {
      await subscriptionService.updateReminderSettings(reminderSettings);
      showSuccess('Subscription reminder settings saved.');
      loadReminderSettings();
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to save reminder settings.');
    }
  };

  const addReminderDay = () => {
    const val = Number(newReminderDay);
    if (!Number.isInteger(val) || val <= 0 || val > 365) return;
    if (!reminderSettings.reminderDays.includes(val)) {
      const updated = [...reminderSettings.reminderDays, val].sort((a, b) => b - a);
      setReminderSettings({ ...reminderSettings, reminderDays: updated });
    }
    setNewReminderDay('');
  };

  const removeReminderDay = (day) => {
    const updated = reminderSettings.reminderDays.filter((d) => d !== day);
    setReminderSettings({ ...reminderSettings, reminderDays: updated });
  };

  const handleRunLifecycleNow = async () => {
    setError('');
    try {
      const res = await subscriptionService.runLifecycleNow();
      showSuccess(res?.message || 'Subscription lifecycle job executed.');
      if (activeTab === 'subscriptions') loadSubscriptions();
      if (activeTab === 'triggers') loadTriggers();
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to run lifecycle check.');
    }
  };

  const handleRetryTrigger = async (id) => {
    setError('');
    try {
      await subscriptionService.retryTriggerEvent(id);
      showSuccess('Trigger event retry dispatched.');
      loadTriggers();
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to retry trigger event.');
    }
  };

  const cardStyle = {
    background: '#ffffff',
    border: '1px solid #e7dfd4',
    borderRadius: '12px',
    padding: '16px',
  };

  const primaryBtn = {
    background: '#6f4222',
    color: '#ffffff',
    border: 'none',
    borderRadius: '8px',
    padding: '8px 16px',
    fontWeight: 600,
    cursor: 'pointer',
  };

  const secondaryBtn = {
    background: '#faf6f0',
    color: '#4a3525',
    border: '1px solid #d7c9b8',
    borderRadius: '8px',
    padding: '8px 14px',
    fontWeight: 600,
    cursor: 'pointer',
  };

  return (
    <div style={{ padding: '24px', color: '#2b2118' }}>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '20px', flexWrap: 'wrap', gap: '12px' }}>
        <div>
          <h1 style={{ margin: 0, fontSize: '24px', fontWeight: 700, color: '#2b2118' }}>Software Subscriptions</h1>
          <p style={{ margin: '4px 0 0', color: '#786655', fontSize: '14px' }}>
            Manage software product subscriptions, configurable expiry reminders, renewals, and event triggers.
          </p>
        </div>
        <div style={{ display: 'flex', gap: '10px' }}>
          {canRunLifecycle && (
            <button type="button" style={secondaryBtn} onClick={handleRunLifecycleNow}>
              Run Lifecycle Check
            </button>
          )}
          {canManageSubscriptions && (
            <button type="button" style={primaryBtn} onClick={openCreateModal}>
              + New Subscription
            </button>
          )}
        </div>
      </div>

      {toast && (
        <div style={{ marginBottom: '16px', padding: '12px 16px', borderRadius: '8px', background: '#dcfce7', color: '#166534', fontWeight: 600 }}>
          {toast}
        </div>
      )}
      {error && (
        <div style={{ marginBottom: '16px', padding: '12px 16px', borderRadius: '8px', background: '#fee2e2', color: '#991b1b', fontWeight: 600 }}>
          {error}
        </div>
      )}

      {/* Tabs */}
      <div style={{ display: 'flex', gap: '8px', marginBottom: '20px', borderBottom: '1px solid #e7dfd4', paddingBottom: '10px' }}>
        {[
          { key: 'subscriptions', label: 'Subscriptions' },
          { key: 'reminders', label: 'Reminder Settings' },
          { key: 'triggers', label: 'Trigger & Event Logs' },
        ].map((tab) => (
          <button
            key={tab.key}
            type="button"
            onClick={() => setActiveTab(tab.key)}
            style={{
              padding: '8px 16px',
              borderRadius: '8px',
              border: 'none',
              cursor: 'pointer',
              fontWeight: 600,
              background: activeTab === tab.key ? '#6f4222' : 'transparent',
              color: activeTab === tab.key ? '#ffffff' : '#5e4938',
            }}
          >
            {tab.label}
          </button>
        ))}
      </div>

      {activeTab === 'subscriptions' && (
        <>
          {summary && (
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(160px, 1fr))', gap: '12px', marginBottom: '20px' }}>
              {[
                { label: 'Total', value: summary.totalCount },
                { label: 'Active', value: summary.activeCount },
                { label: 'Pending Payment', value: summary.pendingPaymentCount },
                { label: 'Ready for Activation', value: summary.readyForActivationCount },
                { label: 'Expiring Soon (7d)', value: summary.expiringSoonCount },
                { label: 'Expired', value: summary.expiredCount },
                { label: 'Suspended', value: summary.suspendedCount },
              ].map((kpi) => (
                <div key={kpi.label} style={cardStyle}>
                  <div style={{ fontSize: '12px', color: '#786655', fontWeight: 600 }}>{kpi.label}</div>
                  <div style={{ fontSize: '24px', fontWeight: 700, marginTop: '4px', color: '#2b2118' }}>{kpi.value}</div>
                </div>
              ))}
            </div>
          )}

          {/* Filters */}
          <div style={{ ...cardStyle, marginBottom: '16px', display: 'flex', gap: '12px', flexWrap: 'wrap', alignItems: 'center' }}>
            <input
              type="text"
              placeholder="Search code, customer, or software..."
              value={search}
              onChange={(e) => { setSearch(e.target.value); setPageNumber(1); }}
              style={{ flex: '1 1 240px', padding: '8px 12px', borderRadius: '8px', border: '1px solid #d7c9b8' }}
            />
            <select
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
              style={{ padding: '8px 12px', borderRadius: '8px', border: '1px solid #d7c9b8' }}
            >
              <option value="All">All Statuses</option>
              <option value="Active">Active</option>
              <option value="ExpiringSoon">Expiring Soon (7 days)</option>
              <option value="ReadyForActivation">Ready for Activation</option>
              <option value="PendingPayment">Pending Payment</option>
              <option value="Expired">Expired</option>
              <option value="Suspended">Suspended</option>
              <option value="Cancelled">Cancelled</option>
            </select>
          </div>

          {/* Table */}
          <div style={{ ...cardStyle, overflowX: 'auto' }}>
            {loading ? (
              <div style={{ padding: '24px', textAlign: 'center', color: '#786655' }}>Loading subscriptions...</div>
            ) : subscriptions.length === 0 ? (
              <div style={{ padding: '24px', textAlign: 'center', color: '#786655' }}>No subscriptions found.</div>
            ) : (
              <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '14px' }}>
                <thead>
                  <tr style={{ textAlign: 'left', borderBottom: '1px solid #e7dfd4', color: '#786655' }}>
                    <th style={{ padding: '10px' }}>Code</th>
                    <th style={{ padding: '10px' }}>Customer</th>
                    <th style={{ padding: '10px' }}>Software Product</th>
                    <th style={{ padding: '10px' }}>Cycle</th>
                    <th style={{ padding: '10px' }}>Expiry (UTC)</th>
                    <th style={{ padding: '10px' }}>Payment</th>
                    <th style={{ padding: '10px' }}>Status</th>
                    <th style={{ padding: '10px' }}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {subscriptions.map((sub) => {
                    const badge = STATUS_BADGE[sub.subscriptionStatus] || { bg: '#e5e7eb', color: '#374151' };
                    return (
                      <tr key={sub.id} style={{ borderBottom: '1px solid #f3ede4' }}>
                        <td style={{ padding: '10px', fontWeight: 600 }}>{sub.subscriptionCode}</td>
                        <td style={{ padding: '10px' }}>{sub.customerName}</td>
                        <td style={{ padding: '10px' }}>{sub.softwareProductName}</td>
                        <td style={{ padding: '10px' }}>{sub.billingCycle}</td>
                        <td style={{ padding: '10px' }}>
                          {formatUtcDate(sub.expiryDateUtc)}
                          {sub.isExpiringSoon && (
                            <span style={{ marginLeft: '6px', fontSize: '11px', color: '#b45309', fontWeight: 700 }}>
                              ({sub.daysRemaining}d left)
                            </span>
                          )}
                        </td>
                        <td style={{ padding: '10px' }}>{sub.paymentStatus}</td>
                        <td style={{ padding: '10px' }}>
                          <span style={{ padding: '4px 10px', borderRadius: '999px', fontSize: '12px', fontWeight: 600, background: badge.bg, color: badge.color }}>
                            {sub.subscriptionStatus}
                          </span>
                        </td>
                        <td style={{ padding: '10px' }}>
                          <button type="button" style={secondaryBtn} onClick={() => openDetails(sub.id)}>
                            View
                          </button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            )}
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: '12px' }}>
              <span style={{ fontSize: '13px', color: '#786655' }}>Total: {totalCount}</span>
              <div style={{ display: 'flex', gap: '8px' }}>
                <button type="button" style={secondaryBtn} disabled={pageNumber <= 1} onClick={() => setPageNumber((p) => p - 1)}>Prev</button>
                <button type="button" style={secondaryBtn} disabled={pageNumber * pageSize >= totalCount} onClick={() => setPageNumber((p) => p + 1)}>Next</button>
              </div>
            </div>
          </div>
        </>
      )}

      {activeTab === 'reminders' && (
        loading ? (
          <div style={{ ...cardStyle, maxWidth: '680px', padding: '24px', textAlign: 'center', color: '#786655' }}>Loading reminder settings...</div>
        ) : (
        <form onSubmit={handleSaveReminderSettings} style={{ ...cardStyle, maxWidth: '680px' }}>
          <h2 style={{ marginTop: 0, fontSize: '18px' }}>Configurable Subscription Expiry Reminders</h2>
          <div style={{ display: 'flex', flexDirection: 'column', gap: '14px' }}>
            <label style={{ display: 'flex', alignItems: 'center', gap: '8px', fontWeight: 600 }}>
              <input
                type="checkbox"
                checked={reminderSettings.remindersEnabled}
                onChange={(e) => setReminderSettings({ ...reminderSettings, remindersEnabled: e.target.checked })}
              />
              Enable Automatic Expiry Reminders
            </label>

            <div>
              <div style={{ fontWeight: 600, marginBottom: '6px' }}>Reminder Schedule (Days Before Expiry)</div>
              <div style={{ display: 'flex', gap: '8px', flexWrap: 'wrap', marginBottom: '8px' }}>
                {reminderSettings.reminderDays.map((day) => (
                  <span key={day} style={{ display: 'inline-flex', alignItems: 'center', gap: '6px', background: '#faf6f0', border: '1px solid #d7c9b8', borderRadius: '999px', padding: '4px 12px', fontWeight: 600 }}>
                    {day} day{day > 1 ? 's' : ''} before
                    <button type="button" onClick={() => removeReminderDay(day)} style={{ border: 'none', background: 'transparent', cursor: 'pointer', color: '#991b1b', fontWeight: 700 }}>
                      ×
                    </button>
                  </span>
                ))}
              </div>
              <div style={{ display: 'flex', gap: '8px' }}>
                <input
                  type="number"
                  min="1"
                  max="365"
                  placeholder="Add days (e.g., 7)"
                  value={newReminderDay}
                  onChange={(e) => setNewReminderDay(e.target.value)}
                  style={{ width: '180px', padding: '8px 10px', borderRadius: '8px', border: '1px solid #d7c9b8' }}
                />
                <button type="button" style={secondaryBtn} onClick={addReminderDay}>Add Interval</button>
              </div>
            </div>

            <label style={{ display: 'flex', alignItems: 'center', gap: '8px', fontWeight: 600 }}>
              <input
                type="checkbox"
                checked={reminderSettings.emailDeliveryEnabled}
                onChange={(e) => setReminderSettings({ ...reminderSettings, emailDeliveryEnabled: e.target.checked })}
              />
              Send Customer Reminder Emails
            </label>

            <label style={{ display: 'flex', alignItems: 'center', gap: '8px', fontWeight: 600 }}>
              <input
                type="checkbox"
                checked={reminderSettings.webhookDeliveryEnabled}
                onChange={(e) => setReminderSettings({ ...reminderSettings, webhookDeliveryEnabled: e.target.checked })}
              />
              Publish Outbox / Webhook Trigger Events
            </label>

            <div>
              <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Support Contact Email</label>
              <input
                type="email"
                value={reminderSettings.contactEmail}
                onChange={(e) => setReminderSettings({ ...reminderSettings, contactEmail: e.target.value })}
                style={{ width: '100%', padding: '8px 12px', borderRadius: '8px', border: '1px solid #d7c9b8' }}
              />
            </div>

            <div>
              <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Support Contact Phone</label>
              <input
                type="text"
                value={reminderSettings.contactPhone}
                onChange={(e) => setReminderSettings({ ...reminderSettings, contactPhone: e.target.value })}
                style={{ width: '100%', padding: '8px 12px', borderRadius: '8px', border: '1px solid #d7c9b8' }}
              />
            </div>

            <div>
              <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Renewal Instructions</label>
              <textarea
                rows={3}
                value={reminderSettings.renewalInstructions}
                onChange={(e) => setReminderSettings({ ...reminderSettings, renewalInstructions: e.target.value })}
                style={{ width: '100%', padding: '8px 12px', borderRadius: '8px', border: '1px solid #d7c9b8' }}
              />
            </div>

            {canManageSubscriptions && (
              <div>
                <button type="submit" style={primaryBtn}>Save Reminder Settings</button>
              </div>
            )}
          </div>
        </form>
        )
      )}

      {activeTab === 'triggers' && (
        <div style={cardStyle}>
          <div style={{ display: 'flex', gap: '12px', marginBottom: '16px', flexWrap: 'wrap' }}>
            <select value={triggerEventType} onChange={(e) => { setTriggerEventType(e.target.value); setTriggerPage(1); }} style={{ padding: '8px 12px', borderRadius: '8px', border: '1px solid #d7c9b8' }}>
              {EVENT_TYPES.map((et) => <option key={et} value={et}>{et}</option>)}
            </select>
            <select value={triggerDeliveryStatus} onChange={(e) => { setTriggerDeliveryStatus(e.target.value); setTriggerPage(1); }} style={{ padding: '8px 12px', borderRadius: '8px', border: '1px solid #d7c9b8' }}>
              <option value="All">All Delivery Statuses</option>
              <option value="Delivered">Delivered</option>
              <option value="Pending">Pending</option>
              <option value="Failed">Failed</option>
              <option value="DeadLetter">DeadLetter</option>
            </select>
          </div>
          <div style={{ overflowX: 'auto' }}>
            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '13px' }}>
              <thead>
                <tr style={{ textAlign: 'left', borderBottom: '1px solid #e7dfd4', color: '#786655' }}>
                  <th style={{ padding: '8px' }}>Event Date (UTC)</th>
                  <th style={{ padding: '8px' }}>Event Type</th>
                  <th style={{ padding: '8px' }}>Subscription</th>
                  <th style={{ padding: '8px' }}>Software</th>
                  <th style={{ padding: '8px' }}>Delivery</th>
                  <th style={{ padding: '8px' }}>Email</th>
                  <th style={{ padding: '8px' }}>Retries</th>
                  <th style={{ padding: '8px' }}>Action</th>
                </tr>
              </thead>
              <tbody>
                {triggers.map((t) => (
                  <tr key={t.id} style={{ borderBottom: '1px solid #f3ede4' }}>
                    <td style={{ padding: '8px' }}>{formatUtcDateTime(t.eventDateUtc)}</td>
                    <td style={{ padding: '8px', fontWeight: 600 }}>{t.EventType || t.eventType}</td>
                    <td style={{ padding: '8px' }}>{t.subscriptionCode || `#${t.subscriptionId}`}</td>
                    <td style={{ padding: '8px' }}>{t.softwareProductName}</td>
                    <td style={{ padding: '8px' }}>{t.deliveryStatus}</td>
                    <td style={{ padding: '8px' }}>{t.emailDeliveryStatus}</td>
                    <td style={{ padding: '8px' }}>{t.retryCount}</td>
                    <td style={{ padding: '8px' }}>
                      {canManageSubscriptions && (t.deliveryStatus === 'Failed' || t.deliveryStatus === 'DeadLetter' || t.emailDeliveryStatus === 'Failed') && (
                        <button type="button" style={secondaryBtn} onClick={() => handleRetryTrigger(t.id)}>Retry</button>
                      )}
                    </td>
                  </tr>
                ))}
                {triggers.length === 0 && (
                  <tr><td colSpan={8} style={{ padding: '20px', textAlign: 'center', color: '#786655' }}>No trigger events logged yet.</td></tr>
                )}
              </tbody>
            </table>
          </div>
          <div style={{ display: 'flex', justifyContent: 'space-between', marginTop: '12px' }}>
            <span style={{ fontSize: '13px', color: '#786655' }}>Total: {triggerTotal}</span>
            <div style={{ display: 'flex', gap: '8px' }}>
              <button type="button" style={secondaryBtn} disabled={triggerPage <= 1} onClick={() => setTriggerPage((p) => p - 1)}>Prev</button>
              <button type="button" style={secondaryBtn} disabled={triggerPage * 15 >= triggerTotal} onClick={() => setTriggerPage((p) => p + 1)}>Next</button>
            </div>
          </div>
        </div>
      )}

      {/* Create Subscription Modal */}
      {showCreate && (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(0,0,0,0.45)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1200, padding: '16px' }}>
          <form onSubmit={handleCreateSubmit} style={{ ...cardStyle, width: '100%', maxWidth: '520px', maxHeight: '90vh', overflowY: 'auto' }}>
            <h2 style={{ marginTop: 0 }}>Create Software Subscription</h2>
            <div style={{ display: 'flex', flexDirection: 'column', gap: '12px' }}>
              <div>
                <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Customer *</label>
                <select required value={createForm.customerId} onChange={(e) => setCreateForm({ ...createForm, customerId: e.target.value })} style={{ width: '100%', padding: '8px', borderRadius: '8px', border: '1px solid #d7c9b8' }}>
                  <option value="">Select customer...</option>
                  {customers.map((c) => <option key={c.id} value={c.id}>{c.name} ({c.email || 'no email'})</option>)}
                </select>
              </div>
              <div>
                <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Software Product *</label>
                <select required value={createForm.productId} onChange={(e) => setCreateForm({ ...createForm, productId: e.target.value })} style={{ width: '100%', padding: '8px', borderRadius: '8px', border: '1px solid #d7c9b8' }}>
                  <option value="">Select product/service...</option>
                  {products.map((p) => <option key={p.id} value={p.id}>{p.name} ({p.productCode})</option>)}
                </select>
              </div>
              <div>
                <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Billing Cycle *</label>
                <select value={createForm.billingCycle} onChange={(e) => setCreateForm({ ...createForm, billingCycle: e.target.value })} style={{ width: '100%', padding: '8px', borderRadius: '8px', border: '1px solid #d7c9b8' }}>
                  <option value="Weekly">Weekly</option>
                  <option value="Monthly">Monthly</option>
                  <option value="Quarterly">Quarterly</option>
                  <option value="Half-Yearly">Half-Yearly</option>
                  <option value="Yearly">Yearly</option>
                  <option value="Custom">Custom Days</option>
                </select>
              </div>
              {createForm.billingCycle === 'Custom' && (
                <div>
                  <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Duration (Days) *</label>
                  <input type="number" min="1" value={createForm.durationDays} onChange={(e) => setCreateForm({ ...createForm, durationDays: e.target.value })} style={{ width: '100%', padding: '8px', borderRadius: '8px', border: '1px solid #d7c9b8' }} />
                </div>
              )}
              <div>
                <label style={{ display: 'block', fontWeight: 600, marginBottom: '4px' }}>Start Date (Optional)</label>
                <input type="date" value={createForm.startDateUtc} onChange={(e) => setCreateForm({ ...createForm, startDateUtc: e.target.value })} style={{ width: '100%', padding: '8px', borderRadius: '8px', border: '1px solid #d7c9b8' }} />
              </div>
              <label style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
                <input type="checkbox" checked={createForm.createInvoice} onChange={(e) => setCreateForm({ ...createForm, createInvoice: e.target.checked })} />
                Automatically create & issue invoice
              </label>
              {createForm.createInvoice && (
                <label style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
                  <input type="checkbox" checked={createForm.sendInvoice} onChange={(e) => setCreateForm({ ...createForm, sendInvoice: e.target.checked })} />
                  Send invoice email to customer immediately
                </label>
              )}
              <label style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
                <input type="checkbox" checked={createForm.autoActivateOnPayment} onChange={(e) => setCreateForm({ ...createForm, autoActivateOnPayment: e.target.checked })} />
                Auto-activate immediately when payment succeeds
              </label>
              <textarea rows={2} placeholder="Optional notes..." value={createForm.notes} onChange={(e) => setCreateForm({ ...createForm, notes: e.target.value })} style={{ width: '100%', padding: '8px', borderRadius: '8px', border: '1px solid #d7c9b8' }} />
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '8px', marginTop: '16px' }}>
              <button type="button" style={secondaryBtn} onClick={() => setShowCreate(false)}>Cancel</button>
              <button type="submit" style={primaryBtn}>Create Subscription</button>
            </div>
          </form>
        </div>
      )}

      {/* Details & History Modal */}
      {(selectedDetail || detailLoading) && (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(0,0,0,0.45)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1200, padding: '16px' }}>
          <div style={{ ...cardStyle, width: '100%', maxWidth: '720px', maxHeight: '85vh', overflowY: 'auto' }}>
            {detailLoading ? (
              <div style={{ padding: '24px', textAlign: 'center' }}>Loading details...</div>
            ) : selectedDetail && (
              <>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '12px' }}>
                  <h2 style={{ margin: 0 }}>{selectedDetail.subscriptionCode} — {selectedDetail.softwareProductName}</h2>
                  <button type="button" style={secondaryBtn} onClick={() => setSelectedDetail(null)}>Close</button>
                </div>
                <p style={{ margin: '4px 0', color: '#5e4938' }}>
                  <strong>Customer:</strong> {selectedDetail.customerName} | <strong>Status:</strong> {selectedDetail.subscriptionStatus} | <strong>Payment:</strong> {selectedDetail.paymentStatus}
                </p>
                <p style={{ margin: '4px 0 12px', color: '#5e4938' }}>
                  <strong>Start:</strong> {formatUtcDateTime(selectedDetail.startDateUtc)} | <strong>Expiry:</strong> {formatUtcDateTime(selectedDetail.expiryDateUtc)}
                </p>

                {canManageSubscriptions && (
                  <div style={{ display: 'flex', gap: '8px', flexWrap: 'wrap', marginBottom: '16px' }}>
                    {selectedDetail.subscriptionStatus === 'ReadyForActivation' && (
                      <button type="button" style={primaryBtn} onClick={() => handleLifecycleAction(selectedDetail.id, 'activate')}>Activate</button>
                    )}
                    {selectedDetail.subscriptionStatus !== 'Cancelled' && (
                      <button type="button" style={secondaryBtn} onClick={() => handleLifecycleAction(selectedDetail.id, 'renew')}>Renew (Create Invoice)</button>
                    )}
                    {selectedDetail.subscriptionStatus === 'Active' && (
                      <button type="button" style={secondaryBtn} onClick={() => handleLifecycleAction(selectedDetail.id, 'suspend')}>Suspend</button>
                    )}
                    {selectedDetail.subscriptionStatus !== 'Cancelled' && (
                      <button type="button" style={secondaryBtn} onClick={() => handleLifecycleAction(selectedDetail.id, 'cancel')}>Cancel</button>
                    )}
                  </div>
                )}

                <h3 style={{ margin: '12px 0 8px', fontSize: '15px' }}>Subscription & Renewal History</h3>
                <ul style={{ margin: 0, paddingLeft: '18px', fontSize: '13px', color: '#4a3525' }}>
                  {(selectedDetail.history || []).map((h) => (
                    <li key={h.id} style={{ marginBottom: '6px' }}>
                      <strong>{h.action}</strong> ({h.previousStatus || 'None'} → {h.NewStatus || h.newStatus}) — {formatUtcDateTime(h.createdAtUtc)} {h.notes ? `• ${h.notes}` : ''}
                    </li>
                  ))}
                </ul>
              </>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
