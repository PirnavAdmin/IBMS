import { DateRangeFilter } from '../../components/DateRangeFilter';
import { useEffect, useState } from 'react';
import { useOutletContext } from 'react-router-dom';
import Alert from '@mui/material/Alert';
import Chip from '@mui/material/Chip';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Skeleton from '@mui/material/Skeleton';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import HistoryOutlined from '@mui/icons-material/HistoryOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import Refresh from '@mui/icons-material/Refresh';
import RestartAlt from '@mui/icons-material/RestartAlt';
import { DashboardErrorState } from '../../components/dashboard/DashboardStates';
import { WorkspacePagination } from '../../components/WorkspacePagination';
import { errorPresentation } from '../../utils/errorPresentation';
import { getAuditActivity, getAuditFilterOptions } from './auditApi.js';
import { AuditEventDetailsDialog } from './AuditEventDetailsDialog.jsx';
import { auditEventLabel, auditDate, auditQuery, emptyAuditFilters, formatAuditChanges, searchAuditPage } from './auditModel.js';
import './audit-activity.css';

export function AuditActivity() {
  const { searchQuery = '' } = useOutletContext() || {};
  const [draft, setDraft] = useState({ ...emptyAuditFilters });
  const [filters, setFilters] = useState({ ...emptyAuditFilters });
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);
  const [data, setData] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [validation, setValidation] = useState('');
  const [refresh, setRefresh] = useState(0);
  const [selected, setSelected] = useState(null);
  const [options, setOptions] = useState({ entityNames: [], actions: [], userNames: [] });
  const [optionsLoading, setOptionsLoading] = useState(true);
  const [optionsError, setOptionsError] = useState(null);
  const [auditMenuPosition, setAuditMenuPosition] = useState({ openAbove: false, maxHeight: 320 });

  useEffect(() => {
    const controller = new AbortController();
    let active = true;
    setOptionsLoading(true); setOptionsError(null);
    getAuditFilterOptions(controller.signal).then(result => {
      if (active) setOptions(result);
    }).catch(requestError => {
      if (active && !controller.signal.aborted) setOptionsError(requestError);
    }).finally(() => { if (active) setOptionsLoading(false); });
    return () => { active = false; controller.abort(); };
  }, [refresh]);

  useEffect(() => {
    const controller = new AbortController();
    let active = true;
    setLoading(true); setError(null); setData(null);
    getAuditActivity(filters, page, pageSize, controller.signal).then(result => {
      if (!active) return;
      if (page > Math.max(1, result.totalPages)) { setPage(Math.max(1, result.totalPages)); return; }
      setData(result);
    }).catch(requestError => {
      if (active && !controller.signal.aborted) setError(requestError);
    }).finally(() => { if (active) setLoading(false); });
    return () => { active = false; controller.abort(); };
  }, [filters, page, pageSize, refresh]);

  const updateFilters = nextFilters => {
    try { auditQuery(nextFilters, 1, pageSize); }
    catch (invalid) {
      setValidation(invalid.message);
      return;
    }
    setValidation('');
    setDraft(nextFilters);
    setFilters(nextFilters);
    setPage(1);
  };
  const reset = () => updateFilters({ ...emptyAuditFilters });
  const field = key => ({ value: draft[key], onChange: event => updateFilters({ ...draft, [key]: event.target.value }) });
  const renderSelect = (key, label, optionKey, allLabel) => (
    <TextField key={key} select size="small" label={label}
      disabled={optionsLoading || Boolean(optionsError)} InputLabelProps={{ shrink: true }} SelectProps={{ displayEmpty: true,
      onOpen: event => {
        const bounds = event.currentTarget.getBoundingClientRect();
        const viewport = window.visualViewport;
        const viewportTop = viewport?.offsetTop || 0;
        const viewportHeight = viewport?.height || window.innerHeight;
        const viewportBottom = viewportTop + viewportHeight;
        const margin = 8;
        const availableBelow = Math.max(0, viewportBottom - bounds.bottom - margin);
        const availableAbove = Math.max(0, bounds.top - viewportTop - margin);
        const extraValue = draft[key] && !options[optionKey].includes(draft[key]) ? 1 : 0;
        const desiredHeight = Math.min((options[optionKey].length + extraValue + 1) * 48 + 16, viewportHeight - margin * 2);
        const openAbove = availableBelow < desiredHeight && availableAbove > availableBelow && availableAbove >= 96;
        const available = openAbove ? availableAbove : availableBelow;
        setAuditMenuPosition({ openAbove, maxHeight: Math.max(48, Math.min(available, viewportHeight - margin * 2)) });
      },
      MenuProps: {
        anchorOrigin: { vertical: auditMenuPosition.openAbove ? 'top' : 'bottom', horizontal: 'left' },
        transformOrigin: { vertical: auditMenuPosition.openAbove ? 'bottom' : 'top', horizontal: 'left' },
        marginThreshold: 8,
        PaperProps: { sx: { maxHeight: `${auditMenuPosition.maxHeight}px`, overflowY: 'auto', overscrollBehavior: 'contain' } },
      } }}
      helperText={optionsLoading ? 'Loading options...' : optionsError ? 'Options unavailable' : !options[optionKey].length ? 'No options recorded yet' : undefined} {...field(key)}>
      <MenuItem value="">{allLabel}</MenuItem>
      {draft[key] && !options[optionKey].includes(draft[key]) && <MenuItem value={draft[key]}>{key === 'action' ? auditEventLabel(draft[key]) : draft[key]}</MenuItem>}
      {options[optionKey].map(value => <MenuItem key={value} value={value}>{key === 'action' ? auditEventLabel(value) : value}</MenuItem>)}
    </TextField>
  );
  const rows = searchAuditPage(data?.items || [], searchQuery);
  const forbidden = error?.response?.status === 403;
  const unauthorized = error?.response?.status === 401;
  const filtered = Object.values(filters).some(Boolean);
  return <main className="audit-page">
    <section className="audit-card" aria-labelledby="audit-page-title">
      <header className="audit-heading">
        <div className="audit-heading-title"><span className="audit-heading-icon"><HistoryOutlined /></span><div>
          <h1 id="audit-page-title">Audit Activity</h1><p>Review organization activity. Dates and times are shown in IST.</p>
        </div></div>
        <div className="audit-heading-actions">{data && <Chip label={`${data.totalCount.toLocaleString('en-IN')} ${filtered ? 'matching' : 'total'} records`} variant="outlined" />}</div>
      </header>
      <form className="audit-filters" aria-label="Filter audit activity" onSubmit={event => event.preventDefault()}>
        {validation && <Alert severity="error" className="audit-validation-alert">{validation}</Alert>}
        <div className="audit-filter-grid">
          {renderSelect('action', 'Event name', 'actions', 'All events')}
          {renderSelect('userName', 'Performed by', 'userNames', 'All actors')}
          {renderSelect('entityName', 'Module / entity', 'entityNames', 'All modules')}
          <div className="audit-filter-icon-actions">
            <DateRangeFilter iconOnly className="audit-date-range-control" popoverClassName="audit-activity-date-range-popover" startDate={draft.startDate} endDate={draft.endDate} onApply={range => updateFilters({ ...draft, ...range })} />
            <Tooltip title="Refresh audit activity">
              <span><IconButton className="audit-refresh-button" aria-label="Refresh audit activity" disabled={loading} onClick={() => setRefresh(value => value + 1)}><Refresh /></IconButton></span>
            </Tooltip>
            <IconButton type="button" className="audit-clear-filters" aria-label="Clear filters" title="Clear filters" onClick={reset}><RestartAlt /></IconButton>
          </div>
        </div>
      </form>
      <div className="audit-results" aria-label="Activity history" aria-busy={loading}>
      {searchQuery.trim() && <Alert severity="info">Header search shows matches on the current page only. Use the filters above to search the full history.</Alert>}
      {error ? <DashboardErrorState title={forbidden ? 'Access denied' : unauthorized ? 'Sign-in required' : 'Unable to load audit activity'}
        message={forbidden ? 'Your account does not have access to this tenant’s audit history.' : unauthorized ? 'Please sign in again to view audit activity.' : errorPresentation(error.userMessage || error.message)}
        onRetry={forbidden || unauthorized ? undefined : () => setRefresh(value => value + 1)} /> : <>
        <TableContainer className="ibms-table-frame"><Table className="audit-activity-table" aria-label="Audit activity history">
          <TableHead><TableRow>{['Event', 'Date and time (IST)', 'Performed by', 'Module / entity', 'Changes / result', 'Actions'].map(label => <TableCell key={label}>{label}</TableCell>)}</TableRow></TableHead>
          <TableBody>{loading ? Array.from({ length: 6 }, (_, index) => <TableRow key={index}>{Array.from({ length: 6 }, (_, cell) => <TableCell key={cell}><Skeleton /></TableCell>)}</TableRow>)
            : rows.map(row => { const changeText = row.changes ? formatAuditChanges(row.changes) : 'No description recorded'; return <TableRow key={row.id} hover><TableCell><Chip size="small" label={auditEventLabel(row.action)} className="audit-event" /></TableCell>
              <TableCell className="audit-date">{auditDate(row.timestamp)}</TableCell><TableCell>{row.userName || '—'}</TableCell>
              <TableCell><strong>{row.entityName || '—'}</strong>{row.entityId && <span className="audit-entity-id">Record #{row.entityId}</span>}</TableCell>
              <TableCell><Tooltip title={changeText} placement="top-start" enterDelay={300} slotProps={{ tooltip: { sx: { maxWidth: 520, whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', fontSize: 12, lineHeight: 1.5 } } }}><span className="audit-changes" tabIndex={0}>{changeText}</span></Tooltip></TableCell>
              <TableCell className="audit-actions-cell"><IconButton size="small" aria-label={`View audit event ${row.id}`} onClick={() => setSelected(row)}><MoreVert fontSize="small" /></IconButton></TableCell></TableRow>; })}
            {!loading && !rows.length && <TableRow><TableCell colSpan={6}><div className="audit-empty"><HistoryOutlined /><h3>{searchQuery.trim() ? 'No matches on this page' : filtered ? 'No matching activity' : 'No audit activity yet'}</h3>
              <p>{searchQuery.trim() ? 'Try another header search or move to another page.' : filtered ? 'Adjust or clear the filters to see more activity.' : 'Recorded activity will appear here when available.'}</p></div></TableCell></TableRow>}
          </TableBody>
        </Table></TableContainer>
        {data && <WorkspacePagination page={page} pageSize={pageSize} totalCount={data.totalCount} itemLabel="records" disabled={loading} onPageChange={setPage} onPageSizeChange={value => { setPageSize(value); setPage(1); }} />}
        {loading && <span className="sr-only" role="status">Loading audit activity…</span>}
      </>}
      </div>
    </section>
    <AuditEventDetailsDialog selected={selected} onClose={() => setSelected(null)} />
  </main>;
}
