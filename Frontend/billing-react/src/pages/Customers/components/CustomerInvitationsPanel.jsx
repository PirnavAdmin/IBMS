import { useCallback, useEffect, useState } from 'react';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import InputAdornment from '@mui/material/InputAdornment';
import MenuItem from '@mui/material/MenuItem';
import Skeleton from '@mui/material/Skeleton';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import MailOutline from '@mui/icons-material/MailOutline';
import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import BlockOutlined from '@mui/icons-material/BlockOutlined';
import Search from '@mui/icons-material/Search';
import { customerApi } from 'billing-api-client';
import { FilterSelectField } from '../../../components/FilterSelectField';
import { SearchField } from '../../../components/SearchField';
import { WorkspacePagination } from '../../../components/WorkspacePagination';

const STATUS_STYLE = {
  Pending: { bgcolor: '#FFF3E0', color: '#8C531E', borderColor: '#F3C79B' },
  Accepted: { bgcolor: '#EAF7EE', color: '#1B6E3A', borderColor: '#B8E3C6' },
  Expired: { bgcolor: '#F5EFEA', color: '#6E5E54', borderColor: '#DFD2C5' },
  Revoked: { bgcolor: '#FDECEC', color: '#9E2A2B', borderColor: '#F4B8B8' },
};

const formatDateTime = (value) => {
  if (!value) return '—';
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleString(undefined, {
    year: 'numeric',
    month: 'short',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  });
};

export function CustomerInvitationsPanel({ refreshKey, onFeedback, onInviteClick }) {
  const [searchInput, setSearchInput] = useState('');
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [data, setData] = useState({ items: [], totalCount: 0, pageNumber: 1 });
  const [busyId, setBusyId] = useState(null);

  useEffect(() => {
    const timer = setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 250);
    return () => clearTimeout(timer);
  }, [searchInput]);

  const loadInvitations = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const result = await customerApi.getCustomerInvitations({
        search: search || undefined,
        status: statusFilter || undefined,
        page,
        pageSize,
      });
      setData({
        items: result?.items || [],
        totalCount: result?.totalCount ?? 0,
        pageNumber: result?.pageNumber ?? page,
      });
    } catch (err) {
      setError(err?.message || 'Failed to load invitations.');
    } finally {
      setLoading(false);
    }
  }, [search, statusFilter, page, pageSize, refreshKey]);

  useEffect(() => {
    void loadInvitations();
  }, [loadInvitations]);

  const handleResend = async (invitation) => {
    if (busyId) return;
    setBusyId(invitation.id);
    try {
      const res = await customerApi.resendCustomerInvitation(invitation.id);
      onFeedback?.(res?.message || `Invitation resent to ${invitation.email}.`);
      await loadInvitations();
    } catch (err) {
      onFeedback?.(err?.message || 'Unable to resend invitation.');
    } finally {
      setBusyId(null);
    }
  };

  const handleRevoke = async (invitation) => {
    if (busyId) return;
    setBusyId(invitation.id);
    try {
      const res = await customerApi.revokeCustomerInvitation(invitation.id);
      onFeedback?.(res?.message || `Invitation revoked for ${invitation.email}.`);
      await loadInvitations();
    } catch (err) {
      onFeedback?.(err?.message || 'Unable to revoke invitation.');
    } finally {
      setBusyId(null);
    }
  };

  return (
    <section className="customer-panel">
      <div className="customer-panel-heading">
        <div>
          <h2>Customer invitations</h2>
          <p>Track invited customers, resend expired or pending links, and revoke unused invitations.</p>
        </div>
      </div>

      <div className="customer-filters customer-invitations-filters">
        <SearchField
          className="customer-search"
          size="small"
          value={searchInput}
          onChange={(e) => setSearchInput(e.target.value)}
          placeholder="Search by customer name or email"
          searchHint="Filter invitations by customer name, email, or phone."
          inputProps={{ 'aria-label': 'Search invitations' }}
          InputProps={{ startAdornment: <InputAdornment position="start"><Search fontSize="small" /></InputAdornment> }}
        />
        <div className="customer-filter-row customer-invitations-filter-row">
          <FilterSelectField
            select
            size="small"
            className="customer-invitations-status-select"
            inputProps={{ 'aria-label': 'Filter invitations by status' }}
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setPage(1);
            }}
          >
            <MenuItem value="">All Statuses</MenuItem>
            <MenuItem value="Pending">Pending</MenuItem>
            <MenuItem value="Accepted">Accepted</MenuItem>
            <MenuItem value="Expired">Expired</MenuItem>
            <MenuItem value="Revoked">Revoked</MenuItem>
          </FilterSelectField>
          {(searchInput || statusFilter) && (
            <Button
              onClick={() => {
                setSearchInput('');
                setSearch('');
                setStatusFilter('');
                setPage(1);
              }}
            >
              Reset filters
            </Button>
          )}
        </div>
      </div>

      {error ? (
        <Alert severity="error" sx={{ m: 2 }}>{error}</Alert>
      ) : loading ? (
        <div className="customer-skeleton">
          {Array.from({ length: 5 }, (_, i) => (
            <Skeleton key={i} height={54} />
          ))}
        </div>
      ) : !data.items.length ? (
        <div className="customer-empty">
          <MailOutline />
          <h2>{search || statusFilter ? 'No matching invitations found' : 'No customer invitations yet'}</h2>
          <p>Invite customers so they can set a password and log in to the IBMS Customer Portal.</p>
          {onInviteClick && (
            <Button variant="contained" startIcon={<MailOutline />} onClick={onInviteClick}>
              Invite Customer
            </Button>
          )}
        </div>
      ) : (
        <>
          <TableContainer className="customer-table-wrap">
            <Table className="customer-invitations-table" aria-label="Customer invitations table">
              <TableHead>
                <TableRow>
                  <TableCell>Customer Name</TableCell>
                  <TableCell>Email</TableCell>
                  <TableCell>Invitation Date</TableCell>
                  <TableCell>Expiry Date</TableCell>
                  <TableCell>Status</TableCell>
                  <TableCell align="right">Actions</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {data.items.map((item) => {
                  const statusStyle = STATUS_STYLE[item.status] || STATUS_STYLE.Pending;
                  const canResend = item.status === 'Pending' || item.status === 'Expired';
                  const canRevoke = item.status === 'Pending' || item.status === 'Expired';
                  const isBusy = busyId === item.id;

                  return (
                    <TableRow key={item.id} hover>
                      <TableCell>
                        <strong>{item.customerName}</strong>
                        {item.phoneNumber && (
                          <div style={{ fontSize: '0.78rem', color: '#7D6E66' }}>{item.phoneNumber}</div>
                        )}
                      </TableCell>
                      <TableCell>{item.email}</TableCell>
                      <TableCell>{formatDateTime(item.createdAtUtc)}</TableCell>
                      <TableCell>{formatDateTime(item.expiresAtUtc)}</TableCell>
                      <TableCell>
                        <Chip
                          size="small"
                          variant="outlined"
                          label={item.status}
                          sx={{
                            fontWeight: 600,
                            borderRadius: '8px',
                            ...statusStyle,
                          }}
                        />
                      </TableCell>
                      <TableCell align="right">
                        <div style={{ display: 'inline-flex', gap: 8 }}>
                          <Button
                            size="small"
                            variant="outlined"
                            startIcon={<RefreshOutlined fontSize="small" />}
                            disabled={!canResend || isBusy}
                            onClick={() => void handleResend(item)}
                          >
                            Resend
                          </Button>
                          <Button
                            size="small"
                            variant="outlined"
                            color="error"
                            startIcon={<BlockOutlined fontSize="small" />}
                            disabled={!canRevoke || isBusy}
                            onClick={() => void handleRevoke(item)}
                          >
                            Revoke
                          </Button>
                        </div>
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </TableContainer>
          <WorkspacePagination
            page={data.pageNumber}
            pageSize={pageSize}
            totalCount={data.totalCount}
            itemLabel="invitations"
            disabled={loading}
            onPageChange={(nextPage) => setPage(nextPage)}
            onPageSizeChange={(nextSize) => {
              setPageSize(nextSize);
              setPage(1);
            }}
          />
        </>
      )}
    </section>
  );
}
