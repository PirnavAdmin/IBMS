import { useNavbarSearch } from '../../../hooks/useNavbarSearch';
import { searchInputError } from '../../../utils/search';
import { hasPermission, isCustomerPortalRole } from "../../../utils/permissionUtils";
import { useEffect, useMemo, useRef, useState } from 'react';
import Autocomplete from '@mui/material/Autocomplete';
import ListItemIcon from '@mui/material/ListItemIcon';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import Add from '@mui/icons-material/Add';
import ArrowBack from '@mui/icons-material/ArrowBack';
import CancelOutlined from '@mui/icons-material/CancelOutlined';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import EditOutlined from '@mui/icons-material/EditOutlined';
import History from '@mui/icons-material/History';
import MoreVert from '@mui/icons-material/MoreVert';
import RestartAlt from '@mui/icons-material/RestartAlt';
import Search from '@mui/icons-material/Search';
import SendOutlined from '@mui/icons-material/SendOutlined';
import SwapHorizOutlined from '@mui/icons-material/SwapHorizOutlined';
import VisibilityOutlined from '@mui/icons-material/VisibilityOutlined';
import { DashboardErrorState } from '../../../components/dashboard/DashboardStates';
import { displayDate } from '../../../utils/localDate';
import { currency } from '../utils/quotationCalculations';
import { QuotationStatusBadge } from '../components/QuotationStatusBadge';
import { FilterSelectField } from '../../../components/FilterSelectField';
import { DateRangeFilter } from '../../../components/DateRangeFilter';
import { WorkspacePagination } from '../../../components/WorkspacePagination';
import { compareQuotationCreations, compareQuotationNumbers, compareQuotationUpdates } from '../utils/quotationQuery';
import { useExclusiveDropdown } from '../../../hooks/useExclusiveDropdown';
const columns = [['quoteNumber','Quote Number'],['customer','Customer'],['quotationDate','Quote Date'],['validUntil','Valid Until'],['status','Status'],['totalAmount','Amount']];
const auditCategories = ['All categories', 'Created', 'Edited', 'Sent', 'Approved', 'Cancelled', 'Converted', 'Discount Override', 'Status Changes'];
const isExpired = quote => quote.validUntil < new Date().toISOString().slice(0, 10);
const quoteStatusCategory = quote => {
 const status = String(quote?.status || '').trim();
 const mapping = { Draft: 'Created', Sent: 'Sent', Approved: 'Approved', Declined: 'Cancelled', Cancelled: 'Cancelled', Converted: 'Converted' };
 return mapping[status] || 'Created';
};
const labelFromAction = value => {
 const text = String(value || '').trim();
 if (!text) return '';
 const key = text.toLowerCase();
 if (['created','created record','quotation created','draft created','new quotation'].includes(key) || key.includes('creat')) return 'Created';
 if (['edited','updated','changed','modified','amended'].includes(key) || key.includes('edit') || key.includes('updat')) return 'Edited';
 if (['sent','send','emailed','shared'].includes(key) || key.includes('sent')) return 'Sent';
 if (['approved','approval','accepted'].includes(key) || key.includes('approv')) return 'Approved';
 if (['cancelled','canceled','cancelled quotation','rejected'].includes(key) || key.includes('cancel')) return 'Cancelled';
 if (['converted','invoice created','converted to invoice'].includes(key) || key.includes('convert')) return 'Converted';
 if (['discount override','discountoverride','manual discount override'].includes(key) || key.includes('discount')) return 'Discount Override';
 if (['status changes','status changed','status update','status updated'].includes(key) || key.includes('status')) return 'Status Changes';
 return '';
};
const matchesAuditCategory = (quote, category) => {
 if (category === 'All categories' || category === 'All') return true;
 const logs = (Array.isArray(quote.auditLogs) ? quote.auditLogs : [])
   .map(entry => labelFromAction(entry.action || entry.label || entry.type || entry.changes || entry.description))
   .filter(Boolean);
 const stageCategories = ['Created', 'Sent', 'Approved', 'Cancelled', 'Converted'];
 if (stageCategories.includes(category)) return quoteStatusCategory(quote) === category;
 if (category === 'Edited') {
   if (quote.status !== 'Draft') return false;
   const createdAt = Date.parse(quote.createdAtUtc || '');
   const updatedAt = Date.parse(quote.updatedAtUtc || quote.updatedAt || '');
   return logs.includes('Edited') || (!Number.isNaN(updatedAt) && (Number.isNaN(createdAt) || updatedAt > createdAt));
 }
 if (category === 'Discount Override') return logs.includes('Discount Override');
 if (category === 'Status Changes') return logs.includes('Status Changes') || ['Sent', 'Approved', 'Cancelled', 'Converted'].includes(quote.status);
 return false;
};
export function QuotationList({ quotations, customers, onCreate, onView, onEdit, onAction, loading = false, loadFailed = false, error = '', onRetry, initialViewState = null, onViewStateChange }) {
 const isCustomer = isCustomerPortalRole();
 const canManageQuotes = !isCustomer && (typeof hasPermission === 'function' ? hasPermission('quotations.manage') : true);
 const canApproveQuotes = !isCustomer && (typeof hasPermission === 'function' ? hasPermission('quotations.approve') || canManageQuotes : true);
 const canEditQuotes = !isCustomer && (typeof hasPermission === 'function' ? hasPermission('quotations.edit') || canManageQuotes : true);
 const canCreateQuotes = !isCustomer && (typeof hasPermission === 'function' ? hasPermission('quotations.create') || canManageQuotes : true);
 const [search,setSearch]=useState(initialViewState?.search||''); const searchError=searchInputError(search); const [filters,setFilters]=useState(initialViewState?.filters||{status:'All',customer:'',from:'',to:'',validity:'All',sortBy:''}); const [applied,setApplied]=useState(initialViewState?.applied||filters); const [auditOpen,setAuditOpen]=useState(false); const [auditCategory,setAuditCategory]=useState(initialViewState?.auditCategory||auditCategories[0]); const [quotationsOpen,setQuotationsOpen]=useState(initialViewState?.quotationsOpen||false); const [sort,setSort]=useState(initialViewState?.sort||{key:'createdAtUtc',direction:'desc'}); const [page,setPage]=useState(initialViewState?.page||1); const [pageSize,setPageSize]=useState(initialViewState?.pageSize||5); const [actionAnchor,setActionAnchor]=useState(null); const [actionQuote,setActionQuote]=useState(null);
 useNavbarSearch(search, setSearch, 'Search quotations');
 const auditMenuRef=useRef(null);
 useExclusiveDropdown(auditOpen, setAuditOpen);
 useEffect(()=>{
   if(!auditOpen)return undefined;
   const closeOutside=event=>{if(!auditMenuRef.current?.contains(event.target))setAuditOpen(false);};
   document.addEventListener('pointerdown',closeOutside);
   return()=>document.removeEventListener('pointerdown',closeOutside);
 },[auditOpen]);
 const previousFilters=useRef({search,applied,auditCategory,pageSize});
 useEffect(()=>{const previous=previousFilters.current;if(previous.search!==search||previous.applied!==applied||previous.auditCategory!==auditCategory||previous.pageSize!==pageSize)setPage(1);previousFilters.current={search,applied,auditCategory,pageSize};},[search,applied,auditCategory,pageSize]);
 useEffect(()=>{onViewStateChange?.({search,filters,applied,auditCategory,quotationsOpen,sort,page,pageSize});},[search,filters,applied,auditCategory,quotationsOpen,sort,page,pageSize,onViewStateChange]);
 const updateFilter = patch => {
  const next = { ...filters, ...patch };
  setFilters(next);
  setApplied(next);
  setPage(1);
  if (Object.hasOwn(patch, 'sortBy')) {
   setSort({ key: 'createdAtUtc', direction: patch.sortBy === 'oldest' ? 'asc' : 'desc' });
  }
 };
 const resetFilters = () => {
  const reset = { status: 'All', customer: '', from: '', to: '', validity: 'All', sortBy: '' };
  setFilters(reset); setApplied(reset); setSearch(''); setAuditCategory(auditCategories[0]);
  setSort({ key: 'createdAtUtc', direction: 'desc' }); setPage(1);
 };
 const customerFilterOptions = useMemo(() => [{ id: '', name: 'All Customers' }, ...customers], [customers]);
 const filtered=useMemo(()=>quotations.filter(q=>{const query=search.trim().toLowerCase(); const customer=q.customer||{}; const found=!query || [q.quoteNumber,customer.name,customer.code,customer.email,customer.mobile].some(value=>String(value || '').toLowerCase().includes(query)); const validity=applied.validity==='All'||(applied.validity==='Expired'&&isExpired(q))||(applied.validity==='Active'&&!isExpired(q)&&q.validUntil>new Date(Date.now()+7*864e5).toISOString().slice(0,10))||(applied.validity==='Expiring Soon'&&!isExpired(q)&&q.validUntil<=new Date(Date.now()+7*864e5).toISOString().slice(0,10)); return found&&(applied.status==='All'||q.status===applied.status)&&(!applied.customer||String(q.customerId)===String(applied.customer))&&(!applied.from||q.quotationDate>=applied.from)&&(!applied.to||q.quotationDate<=applied.to)&&validity&&matchesAuditCategory(q,auditCategory);}),[quotations,search,applied,auditCategory]);
 const sorted=useMemo(()=>[...filtered].sort((a,b)=>{if(sort.key==='totalAmount')return (Number(a.totalAmount)-Number(b.totalAmount))*(sort.direction==='asc'?1:-1);if(sort.key==='createdAtUtc')return compareQuotationCreations(a,b,sort.direction);if(sort.key==='updatedAtUtc')return compareQuotationUpdates(a,b,sort.direction);if(sort.key==='quoteNumber')return compareQuotationNumbers(a,b,sort.direction);const av=sort.key==='customer'?a.customer?.name||a.customerName||'':a[sort.key]; const bv=sort.key==='customer'?b.customer?.name||b.customerName||'':b[sort.key];return String(av).localeCompare(String(bv),undefined,{numeric:true,sensitivity:'base'})*(sort.direction==='asc'?1:-1)}),[filtered,sort]); const currentPage=Math.min(page,Math.max(1,Math.ceil(sorted.length/pageSize))); const paged=sorted.slice((currentPage-1)*pageSize,currentPage*pageSize);
 useEffect(()=>{if(page!==currentPage)setPage(currentPage);},[page,currentPage]);
 const closeActionMenu=()=>{setActionAnchor(null);setActionQuote(null);};
 const performAction=(action)=>{const quote=actionQuote;closeActionMenu();if(!quote)return;if(action==='view')onView(quote);else if(action==='edit')onEdit(quote);else onAction(action,quote);};
 const actionButtons=q=><><button type="button" className="quote-action-icon quote-row-actions-trigger ibms-row-actions-trigger"  aria-label={`Actions for ${q.quoteNumber}`} aria-haspopup="menu" aria-expanded={actionQuote?.id===q.id&&Boolean(actionAnchor)} onClick={event=>{setActionAnchor(event.currentTarget);setActionQuote(q);}}><MoreVert /></button> <Menu anchorEl={actionQuote?.id===q.id?actionAnchor:null} PaperProps={{className:'ibms-row-actions-menu'}} anchorOrigin={{vertical:'bottom',horizontal:'right'}} transformOrigin={{vertical:'top',horizontal:'right'}} open={actionQuote?.id===q.id&&Boolean(actionAnchor)} onClose={closeActionMenu}><MenuItem onClick={()=>performAction('view')}><ListItemIcon><VisibilityOutlined fontSize="small" /></ListItemIcon>View quotation</MenuItem>{!isCustomer && q.status==='Draft'&&<>{canEditQuotes && <MenuItem onClick={()=>performAction('edit')}><ListItemIcon><EditOutlined fontSize="small" /></ListItemIcon>Edit draft</MenuItem>}<MenuItem onClick={()=>performAction('send')}><ListItemIcon><SendOutlined fontSize="small" /></ListItemIcon>Send quotation</MenuItem><MenuItem className="is-destructive" onClick={()=>performAction('cancel')}><ListItemIcon><CancelOutlined fontSize="small" /></ListItemIcon>Cancel quotation</MenuItem></>}{q.status==='Sent'&&(isCustomer?<><MenuItem onClick={()=>performAction('customer-approve')}><ListItemIcon><CheckCircleOutline fontSize="small" /></ListItemIcon>Approve quotation</MenuItem><MenuItem className="is-destructive" onClick={()=>performAction('customer-decline')}><ListItemIcon><CancelOutlined fontSize="small" /></ListItemIcon>Decline quotation</MenuItem></>:<>{canApproveQuotes && <MenuItem onClick={()=>performAction('approve')}><ListItemIcon><CheckCircleOutline fontSize="small" /></ListItemIcon>Approve quotation</MenuItem>}<MenuItem className="is-destructive" onClick={()=>performAction('cancel')}><ListItemIcon><CancelOutlined fontSize="small" /></ListItemIcon>Cancel quotation</MenuItem></>)}{!isCustomer && q.status==='Approved'&&<><MenuItem onClick={()=>performAction('convert')}><ListItemIcon><SwapHorizOutlined fontSize="small" /></ListItemIcon>Convert to invoice</MenuItem><MenuItem className="is-destructive" onClick={()=>performAction('cancel')}><ListItemIcon><CancelOutlined fontSize="small" /></ListItemIcon>Cancel quotation</MenuItem></>}</Menu></>; if (loadFailed && !loading) return <main className="quotation-page"><header className="quotation-header quotation-list-header"><div><span className="quote-eyebrow">SALES WORKSPACE</span><h1>Quotation Management</h1><p>Create, manage, send, approve and convert customer quotations.</p></div></header><DashboardErrorState title="Unable to load quotations" message={error} onRetry={onRetry} /></main>;
 return <main className="quotation-page">
  <header className="quotation-header quotation-list-header"><div><span className="quote-eyebrow">{isCustomer ? 'CUSTOMER PORTAL' : 'SALES WORKSPACE'}</span><h1>{isCustomer ? 'My Quotations' : 'Quotation Management'}</h1><p>{isCustomer ? 'Review, approve, or decline quotations shared with your account.' : 'Create, manage, send, approve and convert customer quotations.'}</p></div>{canCreateQuotes && <button className="quote-btn primary" onClick={onCreate}><Add /> Create Quotation</button>}</header>
  <section className="quote-card quote-list-card">
   <div className={`quote-list-toolbar quote-inline-filters${isCustomer ? ' quote-inline-filters-customer' : ''}`} role="search" aria-label="Quotation filters">
    <div className="quote-search-group"><label className="quote-search"><Search/><input aria-label="Search quotations" aria-invalid={Boolean(searchError)} placeholder="Search quotations" value={search} onChange={e=>setSearch(e.target.value)}/></label>{searchError && <small className="quote-error" role="alert">{searchError}</small>}</div>
    {!isCustomer && <Autocomplete className="quote-inline-select quote-inline-customer" options={customerFilterOptions} getOptionLabel={customer=>customer.name||''} isOptionEqualToValue={(option,value)=>String(option.id)===String(value.id)} value={customerFilterOptions.find(customer=>String(customer.id)===String(filters.customer))||customerFilterOptions[0]} onChange={(_,customer)=>updateFilter({customer:customer?.id?String(customer.id):''})} openOnFocus autoHighlight disableClearable classes={{popper:'quote-customer-popper'}} renderInput={params=><TextField {...params} size="small" placeholder="All Customers" inputProps={{...params.inputProps,'aria-label':'Filter quotations by customer'}} />} />}
    <FilterSelectField select size="small" className="quote-inline-select quote-inline-status" inputProps={{'aria-label':'Filter quotations by status'}} value={filters.status==='All'?'':filters.status} onChange={event=>updateFilter({status:event.target.value||'All'})}><MenuItem value="">All Statuses</MenuItem>{['Draft','Sent','Approved','Declined','Cancelled','Converted'].map(value=><MenuItem key={value} value={value}>{value}</MenuItem>)}</FilterSelectField>
    <FilterSelectField select size="small" className="quote-inline-select" inputProps={{'aria-label':'Filter quotations by validity'}} value={filters.validity==='All'?'':filters.validity} onChange={event=>updateFilter({validity:event.target.value||'All'})}><MenuItem value="">All Validity</MenuItem>{['Active','Expiring Soon','Expired'].map(value=><MenuItem key={value} value={value}>{value}</MenuItem>)}</FilterSelectField>
    <FilterSelectField select size="small" className="quote-inline-select quote-inline-sort" inputProps={{'aria-label':'Sort quotations'}} value={filters.sortBy} onChange={event=>updateFilter({sortBy:event.target.value})}><MenuItem value="">Sort by date</MenuItem><MenuItem value="newest">Newest First</MenuItem><MenuItem value="oldest">Oldest First</MenuItem></FilterSelectField>
    <div className="quote-inline-actions">
     <DateRangeFilter iconOnly startDate={filters.from} endDate={filters.to} onApply={({startDate,endDate})=>updateFilter({from:startDate,to:endDate})} />
     <button className="quote-filter-reset" type="button" aria-label="Clear quotation filters" title="Clear filters" onClick={resetFilters}><RestartAlt /></button>
     {!isCustomer && <div className="quote-audit-menu" ref={auditMenuRef}><button className="quote-btn secondary" aria-expanded={auditOpen} onClick={()=>setAuditOpen(open=>!open)}><History /> Audit</button>{auditOpen&&<div className="quote-audit-dropdown">{auditCategories.map(category=><button key={category} type="button" className={auditCategory===category?'active':''} onClick={()=>{setAuditCategory(category);setAuditOpen(false);}}><span>{category}</span></button>)}</div>}</div>}
    </div>
   </div>

   <div className="quote-table-wrap ibms-table-frame"><table className="quote-list-table"><thead><tr>{columns.map(([key,label])=><th key={key}><button onClick={()=>{setSort({key,direction:sort.key===key&&sort.direction==='asc'?'desc':'asc'});setPage(1);}}>{label} {sort.key===key?(sort.direction==='asc'?'↑':'↓'):''}</button></th>)}<th>Actions</th></tr></thead><tbody>{loading?<tr><td colSpan="7" className="quote-state">Loading quotations…</td></tr>:loadFailed?<tr><td colSpan="7" className="quote-state"><DashboardErrorState title="Unable to load quotations" message={error} onRetry={onRetry} /></td></tr>:!paged.length?<tr><td colSpan="7" className="quote-state">{quotations.length?'No quotations match your search or filters.':(isCustomer?'No quotations have been shared with your account yet.':'No quotations yet. Create your first quotation.')}</td></tr>:paged.map(q=>{return <tr key={q.id}><td><button className="quote-link" onClick={()=>onView(q)}>{q.quoteNumber}</button></td><td><strong>{q.customer?.name||q.customerName||'—'}</strong><small>{q.customer?.code||''}</small></td><td>{displayDate(q.quotationDate)}</td><td>{displayDate(q.validUntil)}</td><td><QuotationStatusBadge status={q.status} expired={q.status==='Draft'&&isExpired(q)}/></td><td><strong>{currency(q.totalAmount, q.currencyCode || 'INR')}</strong></td><td>{actionButtons(q)}</td></tr>})}</tbody></table></div>
   <WorkspacePagination page={currentPage} pageSize={pageSize} totalCount={sorted.length} itemLabel="quotations" onPageChange={setPage} onPageSizeChange={value => { setPageSize(value); setPage(1); }} />
  </section>
 </main>;
}
