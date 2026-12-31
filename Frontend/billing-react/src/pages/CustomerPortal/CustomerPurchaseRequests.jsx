import { useCallback, useEffect, useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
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
import CancelOutlined from '@mui/icons-material/CancelOutlined';
import Inventory2Outlined from '@mui/icons-material/Inventory2Outlined';
import OpenInNewOutlined from '@mui/icons-material/OpenInNewOutlined';
import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import RestartAltOutlined from '@mui/icons-material/RestartAltOutlined';
import VisibilityOutlined from '@mui/icons-material/VisibilityOutlined';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import { purchaseRequestApi } from 'billing-api-client';
import { formatCurrencyValue } from '../../services/currencyService';
import { displayDate } from '../../utils/localDate';
import { SearchField } from '../../components/SearchField';
import { FilterSelectField } from '../../components/FilterSelectField';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { WorkspacePagination } from '../../components/WorkspacePagination';
import { useNavbarSearch } from '../../hooks/useNavbarSearch';

const STATUS_STYLE = {
  Pending: { bg: '#FEF3C7', color: '#92400E' },
  'Under Review': { bg: '#E0F2FE', color: '#075985' },
  Accepted: { bg: '#DCFCE7', color: '#166534' },
  Quoted: { bg: '#EDE9FE', color: '#5B21B6' },
  Rejected: { bg: '#FEE2E2', color: '#991B1B' },
  Cancelled: { bg: '#F3F4F6', color: '#4B5563' },
};

const formatPlan = (plan) => (plan === 'HalfYearly' ? 'Half-Yearly' : plan || '—');

export function CustomerPurchaseRequests() {
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('All');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [pageNumber, setPageNumber] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [rows, setRows] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [selected, setSelected] = useState(null);
  const [cancelTarget, setCancelTarget] = useState(null);
  const [cancelling, setCancelling] = useState(false);

  useNavbarSearch(search, setSearch, 'Search purchase requests...');

  useEffect(() => {
    setPageNumber(1);
  }, [search, status, fromDate, toDate, pageSize]);

  const loadRequests = useCallback(() => {
    setLoading(true);
    setError('');
    purchaseRequestApi
      .getMyRequests({
        pageNumber,
        pageSize,
        search: search.trim() || undefined,
        status: status === 'All' ? undefined : status,
        fromDate: fromDate || undefined,
        toDate: toDate || undefined,
      })
      .then((res) => {
        setRows(Array.isArray(res?.items) ? res.items : []);
        setTotalCount(Number(res?.totalCount ?? 0));
      })
      .catch((err) => setError(err?.message || 'Unable to load purchase requests.'))
      .finally(() => setLoading(false));
  }, [pageNumber, pageSize, search, status, fromDate, toDate]);

  useEffect(() => {
    loadRequests();
  }, [loadRequests]);

  const handleOpenDetails = async (row) => {
    setSelected(row);
    try {
      const fresh = await purchaseRequestApi.getMyRequestById(row.id);
      if (fresh) setSelected(fresh);
    } catch {}
  };

  const handleConfirmCancel = async () => {
    if (!cancelTarget || cancelling) return;
    setCancelling(true);
    setError('');
    try {
      const updated = await purchaseRequestApi.cancelMyRequest(cancelTarget.id);
      setNotice(`Purchase request ${cancelTarget.requestNumber} was cancelled.`);
      setCancelTarget(null);
      if (selected?.id === updated?.id) setSelected(updated);
      loadRequests();
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Unable to cancel request.');
    } finally {
      setCancelling(false);
    }
  };

  return (
    <Box sx={{ p: { xs: 2, md: 3 }, maxWidth: 1360, mx: 'auto' }}>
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
            Purchase Requests
          </Typography>
          <Typography variant="body2" sx={{ color: '#6F5848', mt: 0.5 }}>
            Track your product &amp; service purchase requests, view responses, and access linked quotations.
          </Typography>
        </Box>
        <Box sx={{ display: 'flex', gap: 1.25, flexWrap: 'wrap' }}>
          <Button
            variant="outlined"
            startIcon={<RefreshOutlined />}
            disabled={loading}
            onClick={loadRequests}
            sx={{ textTransform: 'none', borderRadius: '10px', borderColor: '#D6C5B3', color: '#65442E', fontWeight: 600 }}
          >
            Refresh
          </Button>
          <Button
            component={RouterLink}
            to="/portal/products"
            variant="contained"
            startIcon={<Inventory2Outlined />}
            sx={{
              textTransform: 'none',
              borderRadius: '10px',
              backgroundColor: '#65442E',
              fontWeight: 600,
              '&:hover': { backgroundColor: '#523624' },
            }}
          >
            Browse Products &amp; Services
          </Button>
        </Box>
      </Box>

      <FeedbackSnackbar message={notice} onClose={() => setNotice('')} />
      {error && (
        <Alert severity="error" onClose={() => setError('')} sx={{ mb: 2, borderRadius: '12px' }}>
          {error}
        </Alert>
      )}

      {/* Filters */}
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
          label="Search requests"
          placeholder="Search request # or item..."
          value={search}
          onChange={setSearch}
          sx={{ flex: '1 1 220px' }}
        />
        <FilterSelectField
          select
          size="small"
          label="Status"
          value={status}
          onChange={(e) => setStatus(e.target.value)}
          sx={{ minWidth: 165 }}
        >
          {['All', 'Pending', 'Under Review', 'Accepted', 'Quoted', 'Rejected', 'Cancelled'].map((s) => (
            <MenuItem key={s} value={s}>{s === 'All' ? 'All Statuses' : s}</MenuItem>
          ))}
        </FilterSelectField>
        <TextField
          type="date"
          size="small"
          label="From"
          InputLabelProps={{ shrink: true }}
          value={fromDate}
          onChange={(e) => setFromDate(e.target.value)}
        />
        <TextField
          type="date"
          size="small"
          label="To"
          InputLabelProps={{ shrink: true }}
          value={toDate}
          onChange={(e) => setToDate(e.target.value)}
        />
        {(search || status !== 'All' || fromDate || toDate) && (
          <Button
            size="small"
            startIcon={<RestartAltOutlined />}
            onClick={() => {
              setSearch('');
              setStatus('All');
              setFromDate('');
              setToDate('');
            }}
            sx={{ textTransform: 'none', color: '#65442E' }}
          >
            Reset
          </Button>
        )}
      </Paper>

      <Paper
        elevation={0}
        className="ibms-table-frame"
        sx={{ borderRadius: '14px', border: '1px solid #E7DBCD', overflow: 'hidden', backgroundColor: '#FFFFFF' }}
      >
        {loading ? (
          <Box sx={{ display: 'flex', justifyContent: 'center', py: 6 }}>
            <CircularProgress sx={{ color: '#65442E' }} />
          </Box>
        ) : rows.length === 0 ? (
          <Box sx={{ p: 5, textAlign: 'center' }}>
            <Typography variant="h6" sx={{ color: '#231914', fontWeight: 600 }}>
              No purchase requests found
            </Typography>
            <Typography variant="body2" sx={{ color: '#6F5848', mt: 0.5, mb: 2 }}>
              Start by selecting an item from Products &amp; Services.
            </Typography>
            <Button
              component={RouterLink}
              to="/portal/products"
              variant="contained"
              sx={{ textTransform: 'none', backgroundColor: '#65442E' }}
            >
              Browse Catalog
            </Button>
          </Box>
        ) : (
          <TableContainer>
            <Table size="small" aria-label="Purchase requests">
              <TableHead>
                <TableRow>
                  <TableCell>Request #</TableCell>
                  <TableCell>Product / Service</TableCell>
                  <TableCell>Type</TableCell>
                  <TableCell>Qty</TableCell>
                  <TableCell>Billing Plan</TableCell>
                  <TableCell>Requested Date</TableCell>
                  <TableCell>Status</TableCell>
                  <TableCell>Linked Quotation</TableCell>
                  <TableCell align="right">Actions</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {rows.map((row) => {
                  const badge = STATUS_STYLE[row.status] || { bg: '#F3F4F6', color: '#374151' };
                  const canCancel = ['Pending', 'Under Review'].includes(row.status) && !row.quotationId;
                  return (
                    <TableRow key={row.id} hover>
                      <TableCell sx={{ fontWeight: 700, color: '#231914' }}>{row.requestNumber}</TableCell>
                      <TableCell>
                        <Typography variant="body2" fontWeight={600}>{row.primaryItemName}</Typography>
                        {row.tenantResponseReason && (
                          <Typography variant="caption" color="error" display="block">
                            Reason: {row.tenantResponseReason}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell>{row.primaryItemType}</TableCell>
                      <TableCell>{row.primaryQuantity}</TableCell>
                      <TableCell>{formatPlan(row.primaryBillingPlan)}</TableCell>
                      <TableCell>{displayDate(row.createdAtUtc)}</TableCell>
                      <TableCell>
                        <Chip
                          size="small"
                          label={row.status}
                          sx={{ backgroundColor: badge.bg, color: badge.color, fontWeight: 700 }}
                        />
                      </TableCell>
                      <TableCell>
                        {row.quotationNumber ? (
                          <Button
                            component={RouterLink}
                            to={row.quotationId ? `/quotations?quotationId=${row.quotationId}` : '/quotations'}
                            size="small"
                            endIcon={<OpenInNewOutlined sx={{ fontSize: 14 }} />}
                            sx={{ textTransform: 'none', fontWeight: 600, color: '#65442E' }}
                          >
                            {row.quotationNumber}
                          </Button>
                        ) : (
                          '—'
                        )}
                      </TableCell>
                      <TableCell align="right">
                        <Box sx={{ display: 'inline-flex', gap: 1, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
                          <Button
                            size="small"
                            variant="outlined"
                            startIcon={<VisibilityOutlined />}
                            onClick={() => handleOpenDetails(row)}
                            sx={{ textTransform: 'none', borderColor: '#D6C5B3', color: '#65442E' }}
                          >
                            Details
                          </Button>
                          {canCancel && (
                            <Button
                              size="small"
                              variant="outlined"
                              color="error"
                              startIcon={<CancelOutlined />}
                              onClick={() => setCancelTarget(row)}
                              sx={{ textTransform: 'none' }}
                            >
                              Cancel
                            </Button>
                          )}
                        </Box>
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </TableContainer>
        )}
      </Paper>

      <Box sx={{ mt: 2.5 }}>
        <WorkspacePagination
          page={pageNumber}
          pageSize={pageSize}
          totalCount={totalCount}
          onPageChange={setPageNumber}
          onPageSizeChange={setPageSize}
          itemLabel="purchase requests"
        />
      </Box>

      {/* Details Modal */}
      <Dialog open={Boolean(selected)} onClose={() => setSelected(null)} maxWidth="sm" fullWidth>
        <DialogTitle sx={{ fontWeight: 700, color: '#231914', borderBottom: '1px solid #EFE4D6' }}>
          Purchase Request {selected?.requestNumber}
        </DialogTitle>
        <DialogContent sx={{ pt: 2.5 }}>
          {selected && (
            <Box sx={{ display: 'flex', flexDirection: 'column', gap: 2, mt: 1 }}>
              <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <Typography variant="body2" color="text.secondary">
                  Submitted on {displayDate(selected.createdAtUtc)}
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
                  <strong>Provider Note / Rejection Reason:</strong> {selected.tenantResponseReason}
                </Alert>
              )}

              {selected.quotationNumber && (
                <Alert severity="info" sx={{ borderRadius: '10px' }}>
                  Linked Quotation: <strong>{selected.quotationNumber}</strong> — open{' '}
                  <RouterLink
                    to={selected.quotationId ? `/quotations?quotationId=${selected.quotationId}` : '/quotations'}
                    style={{ color: '#65442E', fontWeight: 700 }}
                  >
                    Open Quotation
                  </RouterLink>{' '}
                  to review, approve, or decline it.
                </Alert>
              )}

              <Paper elevation={0} sx={{ p: 2, borderRadius: '10px', border: '1px solid #E7DBCD', backgroundColor: '#FAF4EC' }}>
                <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#65442E', mb: 1 }}>
                  Requested Items
                </Typography>
                {(selected.items || []).map((item) => (
                  <Box key={item.id} sx={{ display: 'flex', justifyContent: 'space-between', py: 0.75 }}>
                    <Box>
                      <Typography variant="body2" fontWeight={700}>{item.itemNameSnapshot}</Typography>
                      <Typography variant="caption" color="text.secondary">
                        {item.itemType}
                        {item.billingPlan ? ` • ${formatPlan(item.billingPlan)} Plan` : ''}
                        {' • '}Qty: {item.quantity}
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
                  <Typography variant="caption" color="text.secondary">Your Message</Typography>
                  <Paper elevation={0} sx={{ p: 1.5, mt: 0.5, borderRadius: '8px', border: '1px solid #E7DBCD' }}>
                    <Typography variant="body2">{selected.customerMessage}</Typography>
                  </Paper>
                </Box>
              )}
            </Box>
          )}
        </DialogContent>
        <DialogActions sx={{ px: 3, py: 2, borderTop: '1px solid #EFE4D6' }}>
          {selected && ['Pending', 'Under Review'].includes(selected.status) && !selected.quotationId && (
            <Button
              color="error"
              onClick={() => setCancelTarget(selected)}
              sx={{ textTransform: 'none', mr: 'auto' }}
            >
              Cancel Request
            </Button>
          )}
          <Button onClick={() => setSelected(null)} sx={{ textTransform: 'none', color: '#65442E' }}>
            Close
          </Button>
        </DialogActions>
      </Dialog>

      {/* Cancel Confirmation */}
      <Dialog open={Boolean(cancelTarget)} onClose={() => !cancelling && setCancelTarget(null)} maxWidth="xs" fullWidth>
        <DialogTitle sx={{ fontWeight: 700 }}>Cancel Purchase Request</DialogTitle>
        <DialogContent>
          <Typography variant="body2" color="text.secondary">
            Are you sure you want to cancel request <strong>{cancelTarget?.requestNumber}</strong>? This cannot be undone.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setCancelTarget(null)} disabled={cancelling} sx={{ textTransform: 'none' }}>
            Keep Request
          </Button>
          <Button
            variant="contained"
            color="error"
            disabled={cancelling}
            onClick={handleConfirmCancel}
            sx={{ textTransform: 'none' }}
          >
            {cancelling ? 'Cancelling...' : 'Confirm Cancel'}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

export default CustomerPurchaseRequests;
