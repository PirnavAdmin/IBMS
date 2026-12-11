import { displayDate } from '../../utils/localDate';
import { useMemo, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { authApi } from 'billing-api-client';
import Add from '@mui/icons-material/Add';
import PaymentsOutlined from '@mui/icons-material/PaymentsOutlined';
import PersonAddAlt from '@mui/icons-material/PersonAddAlt';
import Inventory2Outlined from '@mui/icons-material/Inventory2Outlined';
import AssignmentReturnOutlined from '@mui/icons-material/AssignmentReturnOutlined';
import ArrowForward from '@mui/icons-material/ArrowForward';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import { DashboardHeader } from '../../components/dashboard/DashboardHeader';
import { DashboardFilters } from '../../components/dashboard/DashboardFilters';
import { StatCard } from '../../components/dashboard/StatCard';
import { RevenueChart, OutstandingAging } from '../../components/dashboard/DashboardCharts';
import { DashboardSkeleton } from '../../components/dashboard/DashboardStates';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { useDashboard } from '../../hooks/useDashboard';
import { hasPermission } from '../../utils/permissionUtils';
import { billingInsights, defaultDashboardFilters, defaultDashboardFiltersWithCurrency, filterDashboardRecords, money, recentDashboardRecords } from './dashboardModel';
import { searchInputError } from '../../utils/search';
import { CURRENCY_CODES, isCurrencyEnabled } from '../../utils/currencies';
import { getBillingCurrencyPreference, setBillingCurrencyPreference } from '../../utils/billingCurrencyPreference';
import '../../styles/Dashboard.css';
import '../../styles/DashboardPremium.css';
const Notice = ({ children, retry, retryLabel = 'Retry' }) => <div className="premium-notice" role="alert"><span>{children}</span>{retry && <button type="button" onClick={retry}>{retryLabel}</button>}</div>;
export const DashboardRecords = ({ title, query, allowed, rows, type, searchQuery = '', recent = true, currency = '' }) => {
  const term = searchQuery.trim().toLocaleLowerCase();
  const error = searchInputError(searchQuery);
  const visibleRows = filterDashboardRecords(rows, searchQuery);
  const recordLabel = `${recent ? 'recent ' : ''}${type}`;
  const RecordIcon = type === 'payments' ? PaymentsOutlined : ReceiptLongOutlined;
  const listRoute = currency ? `/${type}?currency=${encodeURIComponent(currency)}` : `/${type}`;
  return <article className={`premium-panel premium-records premium-records-${type}${recent ? ' premium-records-recent' : ''}`}><header><div><h2><span className="premium-record-icon" aria-hidden="true"><RecordIcon /></span>{title}</h2></div>{allowed && <Link to={listRoute}>View all <ArrowForward fontSize="small" /></Link>}</header>
  {!allowed ? <Notice>Your role does not have access to this module.</Notice> : query.isPending ? <div className="premium-empty" role="status">Loading records...</div> : query.isError ? <Notice retry={query.refetch}>{query.error.message}</Notice> : !visibleRows.length ? <div className="premium-empty" role="status">{error || (term ? `No ${recordLabel} match your search.` : `No ${recordLabel} found.`)}</div> : <div className={`premium-table-scroll ibms-table-frame${recent ? ' premium-recent-table-scroll' : ''}`}><table className={recent ? 'premium-recent-table' : undefined}>{recent && <colgroup><col /><col /><col /><col /></colgroup>}<thead><tr><th>Record / Customer</th><th>Date</th><th>Amount</th><th>Status</th></tr></thead><tbody>{visibleRows.map(row => <tr key={row.id}><td><Link to={`/${type}/${row.id}`}>{(type === 'payments' ? row.paymentNumber : row.invoiceNumber) || `#${row.id}`}</Link><small>{row.customerName || row.customer?.name || 'Customer name unavailable'}</small></td><td>{displayDate(row.invoiceDate || row.paymentDate)}</td><td>{money(type === 'invoices' ? row.totalAmount : row.amount, row.currency)}</td><td><span className={`premium-status status-${row.status?.toLowerCase().replaceAll(' ', '-')}`} title={row.status || ''}>{row.status}</span></td></tr>)}</tbody></table></div>}
</article>;
};
export const DashboardSearchResults = ({ invoices, payments, invoicesAllowed, paymentsAllowed, currency, searchQuery, onClear }) => {
  const error = searchInputError(searchQuery);
  const invoiceRows = invoicesAllowed && !invoices.isError ? (currency ? (invoices.data || []).filter(row => row.currency === currency) : (invoices.data || [])) : [];
  const paymentRows = paymentsAllowed && !payments.isError ? (currency ? (payments.data || []).filter(row => row.currency === currency) : (payments.data || [])) : [];
  const pending = (invoicesAllowed && invoices.isPending) || (paymentsAllowed && payments.isPending);
  const invoiceCount = filterDashboardRecords(invoiceRows, searchQuery).length;
  const paymentCount = filterDashboardRecords(paymentRows, searchQuery).length;
  const noMatches = !pending && !error && (invoicesAllowed || paymentsAllowed) && !(invoicesAllowed && invoices.isError) && !(paymentsAllowed && payments.isError) && invoiceCount === 0 && paymentCount === 0;
  return <section id="dashboard-search-results" className="premium-search-results" aria-label="Search results">
    {noMatches && <p className="premium-search-no-matches" role="status">No invoices or payments match “{searchQuery.trim()}” in the selected date range{currency ? ' and currency' : ''}.</p>}
    <header className="premium-search-heading"><div><h2>Search results</h2><p role="status">{error || (pending ? 'Searching records…' : `${invoiceCount} ${invoiceCount === 1 ? 'invoice' : 'invoices'} · ${paymentCount} ${paymentCount === 1 ? 'payment' : 'payments'}`)}{!error && !pending && (currency ? ' in the selected date range and currency.' : ' in the selected date range.')}</p></div><button type="button" onClick={onClear}>Clear search</button></header>
    {!error && <div className="premium-details"><DashboardRecords title="Invoices" query={invoices} allowed={invoicesAllowed} rows={invoiceRows} type="invoices" searchQuery={searchQuery} recent={false} currency={currency} /><DashboardRecords title="Payments" query={payments} allowed={paymentsAllowed} rows={paymentRows} type="payments" searchQuery={searchQuery} recent={false} currency={currency} /></div>}
  </section>;
};
export const Dashboard = () => {
  const navigate = useNavigate();
  const [recordsSearch, setRecordsSearch] = useState('');
  const mainRef = useRef(null);
  const updateRecordsSearch = value => { setRecordsSearch(value); mainRef.current?.scrollTo({ top: 0 }); };
  const [filters, setFilters] = useState(() => ({ ...defaultDashboardFiltersWithCurrency(), currency: getBillingCurrencyPreference('INR') }));
  const changeFilters = nextFilters => {
    setFilters(nextFilters);
    setBillingCurrencyPreference(nextFilters.currency);
  };
  const { invoices, payments, invoicesAllowed, paymentsAllowed, isDateRangeInverted, refresh } = useDashboard(filters);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [refreshNotice, setRefreshNotice] = useState('');
  const [refreshCount, setRefreshCount] = useState(0);

  const handleRefresh = async () => {
    if (isRefreshing) return;
    setIsRefreshing(true);
    setRefreshNotice('');
    const startTime = Date.now();
    try {
      await refresh();
      const elapsed = Date.now() - startTime;
      if (elapsed < 600) {
        await new Promise(resolve => setTimeout(resolve, 600 - elapsed));
      }
      setRefreshCount(c => c + 1);
      setRefreshNotice('Dashboard data refreshed successfully.');
    } catch (err) {
      setRefreshNotice(err?.message || 'Unable to refresh dashboard. Please try again.');
    } finally {
      setIsRefreshing(false);
    }
  };

  const user = authApi.getCurrentUser();
  const currencies = CURRENCY_CODES.filter(isCurrencyEnabled);
  const currency = currencies.includes(filters.currency) ? filters.currency : '';
  const result = useMemo(() => {
    if (!currency) return { data: null };
    try { return { data: billingInsights(invoices.isError ? [] : invoices.data || [], payments.isError ? [] : payments.data || [], currency) }; }
    catch (error) { return { error }; }
  }, [invoices.data, payments.data, invoices.isError, payments.isError, currency]);
  const recentPayments = useMemo(
    () => (paymentsAllowed && !payments.isError ? (result.data?.payments || recentDashboardRecords(payments.data || [], currency, 'paymentDate')) : []),
    [paymentsAllowed, payments.isError, payments.data, result.data, currency]
  );
  const recentInvoices = useMemo(
    () => (invoicesAllowed && !invoices.isError ? (result.data?.invoices || recentDashboardRecords(invoices.data || [], currency, 'invoiceDate')) : []),
    [invoicesAllowed, invoices.isError, invoices.data, result.data, currency]
  );
  const loading = (invoicesAllowed && invoices.isPending) || (paymentsAllowed && payments.isPending);
  const invoiceReady = invoicesAllowed && invoices.isSuccess;
  const paymentReady = paymentsAllowed && payments.isSuccess;
  const hasAnyBillingRecords = Boolean((invoiceReady && invoices.data?.length) || (paymentReady && payments.data?.length));
  const actions = [
    { title: 'Create Invoice', route: '/invoices/new', icon: Add, tone: 'invoice', permission: 'invoices.create' },
    { title: 'Record Payment', route: '/payments/new', icon: PaymentsOutlined, tone: 'payment', permission: 'payments.create' },
    { title: 'Add Customer', route: '/customers/create', icon: PersonAddAlt, tone: 'customer', permission: 'customers.create' },
    { title: 'Add Product / Service', route: '/products/new', icon: Inventory2Outlined, tone: 'product', permission: 'products.create' },
    { title: 'Create Credit Note', route: '/credit-notes/new', icon: AssignmentReturnOutlined, tone: 'credit', permission: 'creditnotes.create' },
  ].filter(action => hasPermission(action.permission, user));
  return <div className="bd-shell premium-dashboard"><DashboardHeader searchQuery={recordsSearch} onSearch={updateRecordsSearch} searchPlaceholder="Search billing records..." searchLabel="Search invoices, payments or customers" searchResultsId="dashboard-search-results" onSignOut={() => { authApi.logout(); navigate('/login'); }} /><main ref={mainRef} className="premium-main">
    <div className="premium-title"><div><span className="premium-eyebrow">BILLING OVERVIEW</span><h1>Billing Dashboard</h1><p>Invoiced, collected, outstanding and overdue amounts at a glance.</p></div></div>
    <DashboardFilters currencies={currencies} currency={currency} values={filters} onChange={changeFilters} onRefresh={handleRefresh} isRefreshing={isRefreshing || invoices.isFetching || payments.isFetching} />
    {isDateRangeInverted ? <Notice retry={() => changeFilters(defaultDashboardFiltersWithCurrency())} retryLabel="Reset dates">The selected date range is invalid: From Date ({filters.start}) cannot be later than To Date ({filters.end}). Please adjust your dates or reset the filter.</Notice> : recordsSearch.trim() ? <DashboardSearchResults invoices={invoices} payments={payments} invoicesAllowed={invoicesAllowed} paymentsAllowed={paymentsAllowed} currency={currency} searchQuery={recordsSearch} onClear={() => updateRecordsSearch('')} /> : <>
    {loading ? <DashboardSkeleton /> : <>
      {!invoicesAllowed ? <Notice>Invoice analytics are unavailable for your role.</Notice> : invoices.isError && <Notice retry={invoices.refetch}>Invoice data could not be loaded. {invoices.error.message}</Notice>}
      {!paymentsAllowed ? <Notice>Payment analytics are unavailable for your role.</Notice> : payments.isError && <Notice retry={payments.refetch}>Payment data could not be loaded. {payments.error.message}</Notice>}
      {result.error && <Notice retry={handleRefresh}>{result.error.message}</Notice>}
      {result.data && !result.error && <section className="premium-kpis" aria-label="Billing summary">{result.data.summary.map(stat => <StatCard key={stat.id} filters={filters} data={(stat.id === 'paid' ? paymentReady : invoiceReady) ? stat : { ...stat, value: null, meta: 'Source unavailable - retry above' }} />)}</section>}
      {!currency && (invoiceReady || paymentReady) && <div className="premium-empty premium-panel">{hasAnyBillingRecords ? 'Select a billing currency to view dashboard totals and analytics.' : 'No billing activity in this date range. Choose another range or create your first record.'}</div>}
    </>}
    {actions.length > 0 && <section className="premium-actions"><header><h2>Quick Actions</h2></header><div>{actions.map(action => { const Icon = action.icon; return <Link key={action.route} className={`dashboard-clickable-card premium-action-${action.tone}`} to={action.route}><i aria-hidden="true"><Icon /></i><strong>{action.title}</strong></Link>; })}</div></section>}
    {!loading && result.data && !result.error && <><section className="premium-analytics">{invoiceReady && paymentReady ? <RevenueChart data={result.data.revenue} currency={currency} summary={result.data.summary} invoices={invoices.data} /> : <article className="premium-panel"><header><h2>Revenue Trend</h2></header><div className="premium-empty">Both invoice and payment sources are required for this comparison. Retry the unavailable source above.</div></article>}{invoiceReady ? <OutstandingAging key={`${currency}:${filters.start}:${filters.end}:${refreshCount}`} data={result.data.aging} currency={currency} invoices={invoices.data} /> : <article className="premium-panel"><header><h2>Outstanding Aging</h2></header><div className="premium-empty">Invoice balances are unavailable. Retry the invoice source above.</div></article>}</section></>}
    {!loading && <section className="premium-details"><DashboardRecords title="Recent Payments" query={payments} allowed={paymentsAllowed} rows={recentPayments} type="payments" searchQuery={recordsSearch} currency={currency} /><DashboardRecords title="Recent Invoices" query={invoices} allowed={invoicesAllowed} rows={recentInvoices} type="invoices" searchQuery={recordsSearch} currency={currency} /></section>}
    </>}
    <FeedbackSnackbar message={refreshNotice} onClose={() => setRefreshNotice('')} />
  </main></div>;
};
export default Dashboard;
