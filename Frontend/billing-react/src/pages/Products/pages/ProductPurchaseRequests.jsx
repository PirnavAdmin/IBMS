import { useCallback, useEffect, useState } from 'react';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import IconButton from '@mui/material/IconButton';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import ArrowBack from '@mui/icons-material/ArrowBack';
import BlockOutlined from '@mui/icons-material/BlockOutlined';
import HourglassTopOutlined from '@mui/icons-material/HourglassTopOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import RequestQuoteOutlined from '@mui/icons-material/RequestQuoteOutlined';
import RestartAlt from '@mui/icons-material/RestartAlt';
import SearchOutlined from '@mui/icons-material/SearchOutlined';
import VisibilityOutlined from '@mui/icons-material/VisibilityOutlined';
import MuiCircularProgress from '@mui/material/CircularProgress';
import { purchaseRequestApi } from 'billing-api-client';
import { formatCurrencyValue } from '../../../services/currencyService';
import { displayDate } from '../../../utils/localDate';
import { DateRangeFilter } from '../../../components/DateRangeFilter';
import { WorkspacePagination } from '../../../components/WorkspacePagination';
import { useNavbarSearch } from '../../../hooks/useNavbarSearch';
import { hasPermission } from '../../../utils/permissionUtils';
import '../styles/product-list.css';
import '../styles/purchase-requests.css';

const STATUS_STYLE = {
  Pending: { bg: '#FEF3C7', color: '#92400E' },
  'Under Review': { bg: '#E0F2FE', color: '#075985' },
  Accepted: { bg: '#DCFCE7', color: '#166534' },
  Quoted: { bg: '#EDE9FE', color: '#5B21B6' },
  Rejected: { bg: '#FEE2E2', color: '#991B1B' },
  Cancelled: { bg: '#F3F4F6', color: '#4B5563' },
};

const formatPlan = (plan) => (plan === 'HalfYearly' ? 'Half-Yearly' : plan || '—');

export function ProductPurchaseRequests() {
  const navigate = useNavigate();
  const canCreateQuote = hasPermission('quotations.create') || hasPermission('quotations.manage');
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('All');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [sortBy, setSortBy] = useState('createdAt');
  const [sortOrder, setSortOrder] = useState('desc');
  const [pageNumber, setPageNumber] = useState(1);
  const [pageSize, setPageSize] = useState(10);

  const [rows, setRows] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [pendingCount, setPendingCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const [selected, setSelected] = useState(null);
  const [actionsMenu, setActionsMenu] = useState(null);
  const [actionBusy, setActionBusy] = useState(false);
  const [rejectOpen, setRejectOpen] = useState(false);
  const [rejectReason, setRejectReason] = useState('');
  const [rejectError, setRejectError] = useState('');

  useNavbarSearch(search, setSearch, 'Search request #, customer, or product...');

  useEffect(() => {
    setPageNumber(1);
  }, [search, status, fromDate, toDate, sortBy, sortOrder, pageSize]);

  const loadData = useCallback(() => {
    setLoading(true);
    setError('');
    Promise.all([
      purchaseRequestApi.getTenantRequests({
        pageNumber,
        pageSize,
        search: search.trim() || undefined,
        status: status === 'All' ? undefined : status,
        fromDate: fromDate || undefined,
        toDate: toDate || undefined,
        sortBy,
        sortOrder,
      }),
      purchaseRequestApi.getPendingCount().catch(() => 0),
    ])
      .then(([paged, pending]) => {
        setRows(Array.isArray(paged?.items) ? paged.items : []);
        setTotalCount(Number(paged?.totalCount ?? 0));
        setPendingCount(Number(pending ?? 0));
      })
      .catch((err) => setError(err?.message || 'Unable to load product purchase requests.'))
      .finally(() => setLoading(false));
  }, [pageNumber, pageSize, search, status, fromDate, toDate, sortBy, sortOrder]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const handleOpenDetails = async (row) => {
    setSelected(row);
    try {
      const fresh = await purchaseRequestApi.getTenantRequestById(row.id);
      if (fresh) setSelected(fresh);
    } catch {}
  };

  const handleMarkUnderReview = async (row) => {
    if (actionBusy) return;
    setActionBusy(true);
    setError('');
    try {
      const updated = await purchaseRequestApi.markUnderReview(row.id);
      setNotice(`Purchase request ${row.requestNumber} marked Under Review.`);
      if (selected?.id === updated?.id) setSelected(updated);
      loadData();
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Could not update request status.');
    } finally {
      setActionBusy(false);
    }
  };

  const handleRejectSubmit = async () => {
    if (!selected || actionBusy) return;
    if (!rejectReason.trim() || rejectReason.trim().length < 3) {
      setRejectError('Please provide a rejection reason (at least 3 characters).');
      return;
    }
    setActionBusy(true);
    setRejectError('');
    try {
      const updated = await purchaseRequestApi.rejectRequest(selected.id, rejectReason.trim());
      setNotice(`Purchase request ${selected.requestNumber} rejected.`);
      setRejectOpen(false);
      setRejectReason('');
      setSelected(updated);
      loadData();
    } catch (err) {
      setRejectError(err?.response?.data?.message || err?.message || 'Could not reject request.');
    } finally {
      setActionBusy(false);
    }
  };

  const handleCreateQuotation = (row) => {
    navigate(`/quotations?purchaseRequestId=${encodeURIComponent(row.id)}`, {
      state: { purchaseRequestId: row.id },
    });
  };

  const isEligibleForQuote = (row) =>
    row &&
    canCreateQuote &&
    ['Pending', 'Under Review', 'Accepted'].includes(row.status) &&
    !row.quotationId;

  return (
    <Box className="product-list-page pr-page">
      <Box className="pr-back-row">
        <Button
          component={RouterLink}
          to="/products"
          size="small"
          startIcon={<ArrowBack />}
          sx={{ textTransform: 'none', color: '#65442E', fontWeight: 600 }}
        >
          Back to Products &amp; Services
        </Button>
      </Box>

      {/* Sub-navigation Tabs inside Products & Services */}
      <Box className="pr-tabs">
        <Button
          component={RouterLink}
          to="/products"
          variant="outlined"
          sx={{ textTransform: 'none', borderRadius: '10px', borderColor: '#D6C5B3', color: '#65442E', fontWeight: 600 }}
        >
          Catalog Items
        </Button>
        <Button
          component={RouterLink}
          to="/products/purchase-requests"
          variant="contained"
          sx={{
            textTransform: 'none',
            borderRadius: '10px',
            backgroundColor: '#65442E',
            fontWeight: 600,
            '&:hover': { backgroundColor: '#523624' },
          }}
        >
          Product Purchase Requests
          {pendingCount > 0 && (
            <Chip
              size="small"
              label={pendingCount}
              sx={{ ml: 1, height: 20, backgroundColor: '#FEF3C7', color: '#92400E', fontWeight: 700 }}
            />
          )}
        </Button>
      </Box>

      <Box className="pr-header">
        <Box>
          <span className="pr-eyebrow">PRODUCTS &amp; SERVICES</span>
          <h1 className="pr-title">Product Purchase Requests</h1>
          <p className="pr-subtitle">
            Review customer product requests and convert them directly into quotations.
          </p>
        </Box>
        {pendingCount > 0 && (
          <Chip
            icon={<HourglassTopOutlined />}
            label={`${pendingCount} Open Request${pendingCount === 1 ? '' : 's'} Pending Action`}
            sx={{ backgroundColor: '#FEF3C7', color: '#92400E', fontWeight: 700, px: 1 }}
          />
        )}
      </Box>

      {notice && (
        <Alert severity="success" onClose={() => setNotice('')} sx={{ mb: 2, borderRadius: '12px' }}>
          {notice}
        </Alert>
      )}
      {error && (
        <Alert severity="error" onClose={() => setError('')} sx={{ mb: 2, borderRadius: '12px' }}>
          {error}
        </Alert>
      )}

      {/* Single Card: Filter Toolbar + Table + Pagination */}
      <Paper elevation={0} className="pr-table-card">
        <Box className="pr-toolbar">
          <TextField
            className="pr-toolbar-search"
            size="small"
            placeholder="Search request #, customer, or product..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            InputProps={{
              startAdornment: <SearchOutlined fontSize="small" sx={{ color: '#8A7362', mr: 1 }} />,
            }}
          />
          <TextField
            select
            size="small"
            label="Status"
            value={status}
            onChange={(e) => setStatus(e.target.value)}
            className="pr-toolbar-select"
          >
            {['All', 'Pending', 'Under Review', 'Accepted', 'Quoted', 'Rejected', 'Cancelled'].map((s) => (
              <MenuItem key={s} value={s}>{s === 'All' ? 'All Statuses' : s}</MenuItem>
            ))}
          </TextField>
          <TextField
            select
            size="small"
            label="Sort"
            value={`${sortBy}:${sortOrder}`}
            onChange={(e) => {
              const [field, dir] = e.target.value.split(':');
              setSortBy(field);
              setSortOrder(dir);
            }}
            className="pr-toolbar-select"
          >
            <MenuItem value="createdAt:desc">Newest First</MenuItem>
            <MenuItem value="createdAt:asc">Oldest First</MenuItem>
            <MenuItem value="customer:asc">Customer (A-Z)</MenuItem>
            <MenuItem value="status:asc">Status</MenuItem>
            <MenuItem value="quantity:desc">Quantity (High-Low)</MenuItem>
          </TextField>
          <Box className="pr-toolbar-icon-actions">
            <DateRangeFilter
              iconOnly
              startDate={fromDate}
              endDate={toDate}
              onApply={({ startDate, endDate }) => {
                setFromDate(startDate || '');
                setToDate(endDate || '');
              }}
            />
            <Tooltip title="Clear filters">
              <IconButton
                size="small"
                className="pr-filter-reset-btn"
                aria-label="Clear purchase request filters"
                onClick={() => {
                  setSearch('');
                  setStatus('All');
                  setFromDate('');
                  setToDate('');
                  setSortBy('createdAt');
                  setSortOrder('desc');
                }}
              >
                <RestartAlt fontSize="small" />
              </IconButton>
            </Tooltip>
          </Box>
        </Box>
        {loading ? (
          <Box className="pr-loading-state">
            <MuiCircularProgress sx={{ color: '#65442E' }} />
          </Box>
        ) : rows.length === 0 ? (
          <Box className="pr-empty-state">
            <Typography variant="h6" sx={{ color: '#231914', fontWeight: 600 }}>
              No product purchase requests found
            </Typography>
            <Typography variant="body2" sx={{ color: '#6F5848', mt: 0.5 }}>
              Customer purchase requests for your tenant will appear here.
            </Typography>
          </Box>
        ) : (
          <TableContainer className="ibms-table-frame product-table pr-table-wrap" tabIndex={0} aria-label="Scrollable product purchase requests">
            <Table className="pr-table" aria-label="Product purchase requests" size="small">
              <TableHead>
                <TableRow>
                  <TableCell align="left" className="pr-col-request">Request #</TableCell>
                  <TableCell align="left" className="pr-col-customer">Customer</TableCell>
                  <TableCell align="left" className="pr-col-product">Product / Service</TableCell>
                  <TableCell align="center" className="pr-col-qty">Qty</TableCell>
                  <TableCell align="left" className="pr-col-plan">Billing Plan</TableCell>
                  <TableCell align="left" className="pr-col-date">Request Date</TableCell>
                  <TableCell align="center" className="pr-col-status">Status</TableCell>
                  <TableCell align="center" className="pr-col-actions">Actions</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {rows.map((row) => {
                  const badge = STATUS_STYLE[row.status] || { bg: '#F3F4F6', color: '#374151' };
                  const isOpen = actionsMenu?.row?.id === row.id;
                  return (
                    <TableRow hover key={row.id}>
                      <TableCell align="left" className="pr-col-request">
                        <span className="pr-cell-primary">{row.requestNumber}</span>
                        {row.quotationNumber && (
                          <span className="pr-cell-secondary" style={{ color: '#65442E' }}>
                            Quote: {row.quotationNumber}
                          </span>
                        )}
                      </TableCell>
                      <TableCell align="left" className="pr-col-customer">
                        <span className="pr-cell-primary">{row.customerName}</span>
                        <span className="pr-cell-secondary" title={`${row.customerCode ? `${row.customerCode} • ` : ''}${row.customerEmail || ''}`}>
                          {row.customerCode ? `${row.customerCode} • ` : ''}{row.customerEmail}
                        </span>
                      </TableCell>
                      <TableCell align="left" className="pr-col-product">
                        <span className="pr-cell-primary">{row.primaryItemName}</span>
                        <span className="pr-cell-secondary">{row.primaryItemType}</span>
                      </TableCell>
                      <TableCell align="center" className="pr-col-qty">{row.primaryQuantity}</TableCell>
                      <TableCell align="left" className="pr-col-plan">{formatPlan(row.primaryBillingPlan)}</TableCell>
                      <TableCell align="left" className="pr-col-date">{displayDate(row.createdAtUtc)}</TableCell>
                      <TableCell align="center" className="pr-col-status">
                        <Chip
                          className="pr-status-chip"
                          size="small"
                          label={row.status}
                          sx={{ backgroundColor: badge.bg, color: badge.color }}
                        />
                      </TableCell>
                      <TableCell align="center" className="pr-col-actions">
                        <IconButton
                          size="small"
                          className="product-action-overflow ibms-row-actions-trigger"
                          aria-label={`Actions for ${row.requestNumber}`}
                          aria-haspopup="menu"
                          aria-expanded={isOpen}
                          onClick={(event) => setActionsMenu({ anchor: event.currentTarget, row })}
                        >
                          <MoreVert fontSize="small" />
                        </IconButton>
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </TableContainer>
        )}
        <Menu
          anchorEl={actionsMenu?.anchor}
          open={Boolean(actionsMenu)}
          onClose={() => setActionsMenu(null)}
          anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
          transformOrigin={{ vertical: 'top', horizontal: 'right' }}
          PaperProps={{ className: 'product-actions-menu ibms-row-actions-menu pr-icon-actions-menu' }}
        >
          {actionsMenu && (
            <MenuItem
              aria-label="View"
              onClick={() => {
                const target = actionsMenu.row;
                setActionsMenu(null);
                handleOpenDetails(target);
              }}
            >
              <Tooltip title="View" placement="left">
                <VisibilityOutlined fontSize="small" />
              </Tooltip>
            </MenuItem>
          )}
          {actionsMenu && isEligibleForQuote(actionsMenu.row) && (
            <MenuItem
              aria-label="Create Quotation"
              onClick={() => {
                const target = actionsMenu.row;
                setActionsMenu(null);
                handleCreateQuotation(target);
              }}
            >
              <Tooltip title="Create Quotation" placement="left">
                <RequestQuoteOutlined fontSize="small" />
              </Tooltip>
            </MenuItem>
          )}
        </Menu>
        <Box className="pr-pagination-footer">
          <WorkspacePagination
            page={pageNumber}
            pageSize={pageSize}
            totalCount={totalCount}
            onPageChange={setPageNumber}
            onPageSizeChange={setPageSize}
            itemLabel="purchase requests"
          />
        </Box>
      </Paper>

      {/* Request Details Modal */}
      <Dialog open={Boolean(selected)} onClose={() => setSelected(null)} maxWidth="md" fullWidth>
        <DialogTitle sx={{ fontWeight: 700, color: '#231914', borderBottom: '1px solid #EFE4D6' }}>
          Purchase Request Details — {selected?.requestNumber}
        </DialogTitle>
        <DialogContent sx={{ pt: 2.5 }}>
          {selected && (
            <Box sx={{ display: 'flex', flexDirection: 'column', gap: 2, mt: 1 }}>
              <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
                <Typography variant="body2" color="text.secondary">
                  Requested on {displayDate(selected.createdAtUtc)}
                  {selected.reviewedAtUtc ? ` • Reviewed ${displayDate(selected.reviewedAtUtc)}` : ''}
                  {selected.quotedAtUtc ? ` • Quoted ${displayDate(selected.quotedAtUtc)}` : ''}
                </Typography>
                <Chip
                  size="small"
                  label={selected.status}
                  sx={{
                    backgroundColor: (STATUS_STYLE[selected.status] || {}).bg || '#F3F4F6',
                    color: (STATUS_STYLE[selected.status] || {}).color || '#374151',
                    fontWeight: 700,
                  }}
                />
              </Box>

              {selected.tenantResponseReason && (
                <Alert severity="warning" sx={{ borderRadius: '10px' }}>
                  <strong>Response / Rejection Note:</strong> {selected.tenantResponseReason}
                </Alert>
              )}

              <Paper elevation={0} sx={{ p: 2, borderRadius: '10px', border: '1px solid #E7DBCD', backgroundColor: '#FAF4EC' }}>
                <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#65442E', mb: 1 }}>
                  Customer Information
                </Typography>
                <Typography variant="body2" fontWeight={700}>
                  {selected.customerName} {selected.customerCode ? `(${selected.customerCode})` : ''}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {selected.customerEmail || '—'} {selected.customerPhone ? `• ${selected.customerPhone}` : ''}
                </Typography>
                <Typography variant="caption" color="text.secondary">
                  Preferred Currency: {selected.customerCurrency || 'INR'}
                </Typography>
              </Paper>

              <Paper elevation={0} sx={{ p: 2, borderRadius: '10px', border: '1px solid #E7DBCD' }}>
                <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#65442E', mb: 1 }}>
                  Requested Product / Service
                </Typography>
                {(selected.items || []).map((item) => (
                  <Box
                    key={item.id}
                    sx={{
                      display: 'flex',
                      justifyContent: 'space-between',
                      alignItems: 'center',
                      py: 1,
                      borderBottom: '1px solid #F3EAE0',
                      '&:last-child': { borderBottom: 'none' },
                    }}
                  >
                    <Box>
                      <Typography variant="body2" fontWeight={700}>
                        {item.itemNameSnapshot} {item.productCode ? `(${item.productCode})` : ''}
                      </Typography>
                      <Typography variant="caption" color="text.secondary">
                        Type: {item.itemType} • Quantity: {item.quantity} {item.unitSnapshot || ''}
                        {item.billingPlan ? ` • Plan: ${formatPlan(item.billingPlan)}` : ''}
                      </Typography>
                    </Box>
                    <Typography variant="body2" fontWeight={700} color="#65442E">
                      {formatCurrencyValue(item.requestedUnitPriceSnapshot, item.currencyCode)}
                    </Typography>
                  </Box>
                ))}
              </Paper>

              {selected.customerMessage && (
                <Box>
                  <Typography variant="caption" color="text.secondary">Customer Message</Typography>
                  <Paper elevation={0} sx={{ p: 1.5, mt: 0.5, borderRadius: '8px', border: '1px solid #E7DBCD', backgroundColor: '#FFFCF9' }}>
                    <Typography variant="body2">{selected.customerMessage}</Typography>
                  </Paper>
                </Box>
              )}
            </Box>
          )}
        </DialogContent>
        <DialogActions sx={{ px: 3, py: 2, borderTop: '1px solid #EFE4D6', flexWrap: 'wrap', gap: 1 }}>
          {selected?.status === 'Pending' && (
            <Button
              variant="outlined"
              disabled={actionBusy}
              onClick={() => handleMarkUnderReview(selected)}
              sx={{ textTransform: 'none', borderColor: '#D6C5B3', color: '#65442E' }}
            >
              Mark Under Review
            </Button>
          )}
          {selected && ['Pending', 'Under Review', 'Accepted'].includes(selected.status) && !selected.quotationId && (
            <Button
              variant="outlined"
              color="error"
              disabled={actionBusy}
              startIcon={<BlockOutlined />}
              onClick={() => {
                setRejectReason('');
                setRejectError('');
                setRejectOpen(true);
              }}
              sx={{ textTransform: 'none' }}
            >
              Reject Request
            </Button>
          )}
          {isEligibleForQuote(selected) && (
            <Button
              variant="contained"
              disabled={actionBusy}
              startIcon={<RequestQuoteOutlined />}
              onClick={() => handleCreateQuotation(selected)}
              sx={{
                textTransform: 'none',
                backgroundColor: '#65442E',
                '&:hover': { backgroundColor: '#523624' },
              }}
            >
              Create Quotation
            </Button>
          )}
          <Button onClick={() => setSelected(null)} sx={{ textTransform: 'none', ml: 'auto', color: '#65442E' }}>
            Close
          </Button>
        </DialogActions>
      </Dialog>

      {/* Reject Reason Dialog */}
      <Dialog open={rejectOpen} onClose={() => !actionBusy && setRejectOpen(false)} maxWidth="xs" fullWidth>
        <DialogTitle sx={{ fontWeight: 700 }}>Reject Purchase Request</DialogTitle>
        <DialogContent>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
            Provide a reason for rejecting <strong>{selected?.requestNumber}</strong>. This will be visible to the customer.
          </Typography>
          {rejectError && <Alert severity="error" sx={{ mb: 1.5 }}>{rejectError}</Alert>}
          <TextField
            autoFocus
            fullWidth
            required
            multiline
            minRows={3}
            label="Rejection Reason"
            value={rejectReason}
            onChange={(e) => setRejectReason(e.target.value)}
            placeholder="Explain why this request cannot be fulfilled..."
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRejectOpen(false)} disabled={actionBusy} sx={{ textTransform: 'none' }}>
            Cancel
          </Button>
          <Button
            variant="contained"
            color="error"
            disabled={actionBusy}
            onClick={handleRejectSubmit}
            sx={{ textTransform: 'none' }}
          >
            {actionBusy ? 'Rejecting...' : 'Reject Request'}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

export default ProductPurchaseRequests;
