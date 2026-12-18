import { useNavbarSearch } from '../../../hooks/useNavbarSearch';
import { FilterSelectField } from '../../../components/FilterSelectField';
import { DateRangeFilter } from '../../../components/DateRangeFilter';
import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import Add from '@mui/icons-material/Add';
import ArrowDownward from '@mui/icons-material/ArrowDownward';
import ArrowUpward from '@mui/icons-material/ArrowUpward';
import LocalPrintshopOutlined from '@mui/icons-material/LocalPrintshopOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import PictureAsPdfOutlined from '@mui/icons-material/PictureAsPdfOutlined';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import Search from '@mui/icons-material/Search';
import SavingsOutlined from '@mui/icons-material/SavingsOutlined';
import ScheduleOutlined from '@mui/icons-material/ScheduleOutlined';
import Autorenew from '@mui/icons-material/Autorenew';
import VisibilityOutlined from '@mui/icons-material/VisibilityOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import PaymentsOutlined from '@mui/icons-material/PaymentsOutlined';
import RestartAlt from '@mui/icons-material/RestartAlt';
import Breadcrumbs from '@mui/material/Breadcrumbs';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import { creditNoteService } from '../services/creditNoteService';
import { CreditNoteStatusBadge } from '../components/CreditNoteStatusBadge';
import { DashboardErrorState } from '../../../components/dashboard/DashboardStates';
import { WorkspacePagination } from '../../../components/WorkspacePagination';
import { formatDate, money } from '../utils/creditNoteCalculations';
import '../styles/credit-notes.css';

const statuses = ['', 'Draft', 'Pending Approval', 'Approved', 'Issued', 'Partially Refunded', 'Refunded', 'Rejected', 'Cancelled'];
const sortable = { number: 'CreditNoteNumber', total: 'TotalAmount', status: 'Status', date: 'CreatedAt' };

export function CreditNoteList() {
  const navigate = useNavigate();
  const [searchInput, setSearchInput] = useState('');
  useNavbarSearch(searchInput, setSearchInput, 'Search credit notes');
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [filterMenusOpenUpward, setFilterMenusOpenUpward] = useState(true);
  const [type, setType] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [sort, setSort] = useState({ key: 'date', direction: 'desc' });
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(10);
  const [customerRequestsOnly, setCustomerRequestsOnly] = useState(false);
  const [menuAnchor, setMenuAnchor] = useState(null);
  const [menuNote, setMenuNote] = useState(null);

  useEffect(() => {
    const timer = setTimeout(() => { setSearch(searchInput.trim()); setPage(0); }, 250);
    return () => clearTimeout(timer);
  }, [searchInput]);

  const params = { page: page + 1, pageSize, search, status, type, fromDate, toDate, sortBy: sortable[sort.key] || 'CreatedAt', sortDescending: sort.direction === 'desc' };
  const query = useQuery({ queryKey: ['creditNotes', 'list', customerRequestsOnly, params], queryFn: () => customerRequestsOnly ? creditNoteService.listCustomerRequests(params) : creditNoteService.list(params), placeholderData: (previousData) => previousData });
  const summaryQuery = useQuery({
    queryKey: ['creditNotes', 'summary', customerRequestsOnly],
    queryFn: async () => {
      const list = customerRequestsOnly ? creditNoteService.listCustomerRequests.bind(creditNoteService) : creditNoteService.list.bind(creditNoteService);
      const firstPage = await list({ page: 1, pageSize: 100 });
      const remainingPages = await Promise.all(
        Array.from({ length: Math.max(0, firstPage.totalPages - 1) }, (_, index) =>
          list({ page: index + 2, pageSize: 100 }),
        ),
      );
      const pages = [firstPage, ...remainingPages];
      return { totalCount: firstPage.totalCount, items: pages.flatMap((result) => result.items) };
    },
    enabled: true,
  });
  const draftQuery = useQuery({ queryKey: ['creditNotes', 'count', 'Draft'], queryFn: () => creditNoteService.list({ status: 'Draft', page: 1, pageSize: 1 }), enabled: !customerRequestsOnly });
  const pendingQuery = useQuery({ queryKey: ['creditNotes', 'count', 'PendingApproval', customerRequestsOnly], queryFn: () => customerRequestsOnly ? creditNoteService.listCustomerRequests({ status: 'Pending Approval', page: 1, pageSize: 1 }) : creditNoteService.list({ status: 'Pending Approval', page: 1, pageSize: 1 }) });
  const items = query.data?.items || [];
  const totalCount = query.data?.totalCount || 0;
  const summaryItems = summaryQuery.data?.items || [];
  const totalCreditValue = summaryItems.reduce((sum, note) => sum + Number(note.total || 0), 0);
  const totalRefunded = summaryItems.reduce((sum, note) => sum + Number(note.refunded || 0), 0);
  const requestPendingCount = summaryItems.filter(note => note.status === 'Pending Approval').length;
  const requestApprovedCount = summaryItems.filter(note => note.status === 'Approved').length;
  const requestRejectedCount = summaryItems.filter(note => note.status === 'Rejected').length;
  const requestAmount = summaryItems.reduce((sum, note) => sum + Number(note.total || 0), 0);
  const selectedSummaryItems = status ? summaryItems.filter((note) => note.status === status) : summaryItems;
  const selectedCreditValue = selectedSummaryItems.reduce((sum, note) => sum + Number(note.total || 0), 0);
  const selectedRefunded = selectedSummaryItems.reduce((sum, note) => sum + Number(note.refunded || 0), 0);
  const hasFilters = Boolean(searchInput || status || type || fromDate || toDate);
  const openFilterMenu = (event) => {
    const scrollViewport = event.currentTarget.closest('.app-layout-content');
    const hasScrollableContent = scrollViewport && scrollViewport.scrollHeight > scrollViewport.clientHeight + 1;
    const scrollTop = hasScrollableContent
      ? scrollViewport.scrollTop
      : Math.max(window.scrollY, document.documentElement.scrollTop, document.body.scrollTop);
    setFilterMenusOpenUpward(scrollTop <= 0);
  };
  const filterMenuProps = {
    variant: 'menu',
    anchorOrigin: filterMenusOpenUpward
      ? { vertical: 'top', horizontal: 'left' }
      : { vertical: 'bottom', horizontal: 'left' },
    transformOrigin: filterMenusOpenUpward
      ? { vertical: 'bottom', horizontal: 'left' }
      : { vertical: 'top', horizontal: 'left' },
    marginThreshold: 8,
    PaperProps: { className: 'cn-status-options-menu', sx: { maxHeight: 240 } },
  };

  const changeSort = (key) => {
    if (!sortable[key]) return;
    setSort((old) => ({ key, direction: old.key === key && old.direction === 'desc' ? 'asc' : 'desc' }));
    setPage(0);
  };

  const openMenu = (event, note) => { setMenuAnchor(event.currentTarget); setMenuNote(note); };
  const closeMenu = () => { setMenuAnchor(null); setMenuNote(null); };
  const clearFilters = () => { setStatus(''); setType(''); setSearchInput(''); setSearch(''); setFromDate(''); setToDate(''); setPage(0); };
  const selectStatusCard = (nextStatus) => {
    const selectedStatus = status === nextStatus ? '' : nextStatus;
    setStatus(selectedStatus);
    setType('');
    setSearchInput('');
    setSearch('');
    setFromDate('');
    setToDate('');
    setPage(0);
  };
  const scrollToRegister = () => window.requestAnimationFrame(() => document.getElementById('credit-note-register')?.scrollIntoView({ behavior: 'smooth', block: 'start' }));
  const goToRegister = () => {
    clearFilters();
    scrollToRegister();
  };

  return (
    <main className="cn-page cn-list-page">
      <Breadcrumbs className="cn-breadcrumbs" aria-label="Breadcrumb"><span>Billing</span><span>Credit Notes</span></Breadcrumbs>
      <header className="cn-page-heading">
        <div><span className="cn-eyebrow">CREDITS &amp; REFUNDS</span><h1>Credit Notes</h1><p>Manage invoice credits, approvals and customer refunds.</p></div>
        <div className="cn-heading-actions"><Button className="cn-list-print-button" variant="outlined" startIcon={<LocalPrintshopOutlined />} onClick={() => window.print()}>Print</Button><Button className="cn-create-note-button" variant="contained" startIcon={<Add />} onClick={() => navigate('/credit-notes/new')}>Create Credit Note</Button></div>
      </header>


      {!customerRequestsOnly && <section className="cn-summary-grid" aria-label="Credit note summary">
        <button type="button" className="cn-summary-card cn-summary-all" onClick={goToRegister}><span className="cn-summary-icon"><ReceiptLongOutlined /></span><span className="cn-summary-label">Credit notes</span><strong>{summaryQuery.isPending || summaryQuery.isError ? '—' : summaryQuery.data.totalCount}</strong><small>All pages · backend count</small></button>
        <button type="button" className={`cn-summary-card cn-summary-draft ${status === 'Draft' ? 'selected' : ''}`} onClick={() => selectStatusCard('Draft')}><span className="cn-summary-icon"><ScheduleOutlined /></span><span className="cn-summary-label">Drafts</span><strong>{draftQuery.data?.totalCount ?? '—'}</strong><small>All pages · backend count</small></button>
        <button type="button" className={`cn-summary-card cn-summary-pending ${status === 'Pending Approval' ? 'selected' : ''}`} onClick={() => selectStatusCard('Pending Approval')}><span className="cn-summary-icon"><Autorenew /></span><span className="cn-summary-label">Pending approval</span><strong>{pendingQuery.data?.totalCount ?? '—'}</strong><small>All pages · backend count</small></button>
        <button type="button" className="cn-summary-card cn-summary-value" aria-label={`Show ${status || 'all'} credit notes in the register`} onClick={scrollToRegister}><span className="cn-summary-icon"><SavingsOutlined /></span><span className="cn-summary-label">{status ? `${status} credit value` : 'Total credit value'}</span><strong>{summaryQuery.isPending || summaryQuery.isError ? '—' : money(status ? selectedCreditValue : totalCreditValue)}</strong><small>{summaryQuery.isPending || summaryQuery.isError ? (status || 'All records') : `${money(status ? selectedRefunded : totalRefunded)} refunded · ${status || 'all'} records`}</small></button>
      </section>}

      {customerRequestsOnly && <section className="cn-summary-grid cn-customer-request-summary" aria-label="Customer credit request summary">
        <div className="cn-summary-card cn-summary-all"><span className="cn-summary-label">Total customer requests</span><strong>{summaryQuery.isPending || summaryQuery.isError ? '—' : summaryQuery.data.totalCount}</strong><small>All submitted requests</small></div>
        <div className="cn-summary-card cn-summary-pending"><span className="cn-summary-label">Pending approval</span><strong>{requestPendingCount}</strong><small>Awaiting tenant review</small></div>
        <div className="cn-summary-card cn-summary-value"><span className="cn-summary-label">Approved</span><strong>{requestApprovedCount}</strong><small>Available for credit issuance</small></div>
        <div className="cn-summary-card cn-summary-draft"><span className="cn-summary-label">Rejected</span><strong>{requestRejectedCount}</strong><small>Decision recorded</small></div>
        <div className="cn-summary-card cn-summary-value"><span className="cn-summary-label">Requested credit</span><strong>{money(requestAmount)}</strong><small>Amount requested by customers</small></div>
      </section>}

      <section className="cn-list-panel" id="credit-note-register" tabIndex={-1}>
        <div className="cn-list-heading"><div><h2>{customerRequestsOnly ? 'Customer credit note requests' : 'Credit note register'}</h2><p>{customerRequestsOnly ? 'Review customer requests before approval and issuance.' : 'Search and review credits linked to issued invoices.'}</p></div><div className="cn-request-tabs"><Button variant={!customerRequestsOnly ? 'contained' : 'outlined'} onClick={() => { setCustomerRequestsOnly(false); setPage(0); }}>All Credit Notes</Button><Button variant={customerRequestsOnly ? 'contained' : 'outlined'} onClick={() => { setCustomerRequestsOnly(true); setPage(0); }}>Customer Requests</Button></div></div>
        <div className="cn-filter-bar">
          <TextField className="cn-search" size="small" placeholder="Search note number, customer, invoice, or reason" value={searchInput} onFocus={() => { if (searchInput) { setSearchInput(''); setSearch(''); setPage(0); } }} onChange={(event) => { setSearchInput(event.target.value); setPage(0); }} InputProps={{ startAdornment: <Search className="cn-search-icon" /> }} inputProps={{ 'aria-label': 'Search note number, customer, invoice, or reason', autoComplete: 'off', name: 'credit-note-register-search' }} />
          <FilterSelectField select size="small" value={status} inputProps={{ 'aria-label': 'Filter credit notes by status' }} onChange={(event) => { setStatus(event.target.value); setPage(0); }} className="cn-status-filter" SelectProps={{ onOpen: openFilterMenu, MenuProps: filterMenuProps }}><MenuItem value="">All Statuses</MenuItem>{statuses.slice(1).map((item) => <MenuItem key={item} value={item}>{item}</MenuItem>)}</FilterSelectField>
          <FilterSelectField select size="small" value={type} inputProps={{ 'aria-label': 'Filter credit notes by type' }} onChange={(event) => { setType(event.target.value); setPage(0); }} className="cn-status-filter" SelectProps={{ onOpen: openFilterMenu, MenuProps: filterMenuProps }}><MenuItem value="">All types</MenuItem><MenuItem value="Full">Full</MenuItem><MenuItem value="Partial">Partial</MenuItem></FilterSelectField>
          <DateRangeFilter iconOnly placement="bottomRight" popoverClassName="cn-date-range-popover" lockScroll scrollBasedPlacement startDate={fromDate} endDate={toDate} onApply={({ startDate, endDate }) => { setFromDate(startDate); setToDate(endDate); setPage(0); }} />
          {hasFilters && <IconButton className="cn-clear-filter" aria-label="Clear filters" title="Clear filters" onClick={clearFilters}><RestartAlt /></IconButton>}
        </div>
        {!query.isPending && !query.isFetching && !query.isError && items.length === 0 ? (
          <div className="cn-empty-state">
            <span className="cn-empty-state-icon"><ReceiptLongOutlined /></span>
            <h3>No credit notes found</h3>
            <p>{hasFilters ? 'No credit notes match your current filters.' : 'Create your first credit note to manage customer credits and refunds.'}</p>
            {hasFilters ? (
              <Button variant="outlined" onClick={clearFilters}>Clear Filters</Button>
            ) : (
              <Button component={Link} to="/credit-notes/new" variant="outlined">Create Credit Note</Button>
            )}
          </div>
        ) : <TableContainer className="ibms-table-frame cn-table-wrap">
          <Table stickyHeader aria-label="Credit note register">
            <TableHead><TableRow>
              {[['number', 'Credit note'], ['customer', 'Customer / invoice'], ['type', 'Type'], ['total', 'Credit amount'], ['refunded', 'Refunded'], ['remainingRefundable', 'Remaining refundable'], ['status', 'Status'], ['date', 'Created']].map(([key, label]) => <TableCell key={key}><button className="cn-sort-button" disabled={!sortable[key]} onClick={() => changeSort(key)}>{label}{sort.key === key && (sort.direction === 'asc' ? <ArrowUpward /> : <ArrowDownward />)}</button></TableCell>)}
              <TableCell align="center">Actions</TableCell>
            </TableRow></TableHead>
            <TableBody>
              {query.isPending && <TableRow><TableCell colSpan={9}><div className="cn-table-state"><span className="cn-spinner" />Loading credit notes…</div></TableCell></TableRow>}
              {query.isError && <TableRow><TableCell colSpan={9}><DashboardErrorState title="Unable to load credit notes" message={query.error?.message} onRetry={() => query.refetch()} /></TableCell></TableRow>}
              {!query.isPending && !query.isError && items.map((note) => <TableRow hover key={note.id} className="cn-data-row" onClick={() => navigate(`/credit-notes/${note.id}`)}>
                <TableCell><span className="cn-number-cell" title={note.number}>{note.number}</span><span className="cn-sub-cell">{formatDate(note.date)}</span></TableCell>
                <TableCell><strong className="cn-customer-cell" title={note.customer || ''}>{note.customer}</strong><span className="cn-sub-cell cn-customer-invoice-cell" title={note.invoiceNumber}>{note.invoiceNumber}</span></TableCell>
                <TableCell><span className={`cn-type-pill ${String(note.type).toLowerCase()}`}>{note.type}</span></TableCell>
                <TableCell><strong className="cn-money-cell">{money(note.total, note.currency)}</strong></TableCell>
                <TableCell><span className="cn-refunded-cell">{money(note.refunded, note.currency)}</span></TableCell>
                <TableCell><span className="cn-refunded-cell">{money(note.remainingRefundable, note.currency)}</span></TableCell>
                <TableCell><CreditNoteStatusBadge status={note.status} /></TableCell>
                <TableCell>{formatDate(note.createdAt || note.date)}</TableCell>
                <TableCell align="center"><IconButton className="ibms-row-actions-trigger" aria-haspopup="menu" aria-expanded={Boolean(menuAnchor) && menuNote?.id === note.id} size="small" onClick={(event) => { event.stopPropagation(); openMenu(event, note); }} aria-label={`Actions for ${note.number}`}><MoreVert /></IconButton></TableCell>
              </TableRow>)}
            </TableBody>
          </Table>
        </TableContainer>}
        {totalCount > 0 && <WorkspacePagination page={page + 1} pageSize={pageSize} totalCount={totalCount} itemLabel="credit notes" disabledPageHint={totalCount <= pageSize ? 'All credit notes fit on this page.' : undefined} className="cn-pagination" onPageChange={(value) => setPage(value - 1)} onPageSizeChange={(value) => { setPageSize(value); setPage(0); }} />}
      </section>

      <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu} PaperProps={{ className: 'ibms-row-actions-menu' }} anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }} transformOrigin={{ vertical: 'top', horizontal: 'right' }}>
        <MenuItem component={Link} to={`/credit-notes/${menuNote?.id}`} onClick={closeMenu}><ListItemIcon><VisibilityOutlined fontSize="small" /></ListItemIcon>View details</MenuItem>
        {menuNote?.status === 'Draft' && <MenuItem component={Link} to={`/credit-notes/${menuNote.id}/edit`} onClick={closeMenu}><ListItemIcon><EditOutlined fontSize="small" /></ListItemIcon>Edit draft</MenuItem>}
        {['Issued', 'Partially Refunded'].includes(menuNote?.status) && Number(menuNote?.remainingRefundable || 0) > 0 && (
          <MenuItem component={Link} to={`/credit-notes/${menuNote?.id}/refund`} onClick={closeMenu}>
            <ListItemIcon><PaymentsOutlined fontSize="small" /></ListItemIcon>Record refund
          </MenuItem>
        )}
        <MenuItem onClick={() => { closeMenu(); navigate(`/credit-notes/${menuNote?.id}/preview`); }}><ListItemIcon><LocalPrintshopOutlined fontSize="small" /></ListItemIcon>Preview / print</MenuItem>
        <MenuItem onClick={() => { closeMenu(); navigate(`/credit-notes/${menuNote?.id}/export`); }}><ListItemIcon><PictureAsPdfOutlined fontSize="small" /></ListItemIcon>Export PDF</MenuItem>
      </Menu>
    </main>
  );
}

export default CreditNoteList;
