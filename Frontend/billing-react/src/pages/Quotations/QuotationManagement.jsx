import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import Alert from '@mui/material/Alert';
import { PageLoading } from '../../components/PageLoading';
import { useLocation } from 'react-router-dom';
import { apiClient } from 'billing-api-client/apiClient.js';
import { authApi } from 'billing-api-client/authApi.js';
import { templateApi } from 'billing-api-client/templateApi.js';
import { quotationApi, normalizeQuotation, normalizeQuotationProduct, normalizeCommunication, unwrap, fetchAllPages } from 'billing-api-client/quotationApi.js';
import { purchaseRequestApi } from 'billing-api-client/purchaseRequestApi.js';
import { isCustomerPortalRole } from '../../utils/permissionUtils';
import { parseCustomerResponse } from 'billing-contracts/customer.contracts.js';
import { phase5Api } from '../Settings/services/phase5Api';
import { validateQuotationDiscounts } from './utils/quotationDiscount';
import { QuotationList } from './pages/QuotationList';
import { QuotationForm, newQuotation } from './components/QuotationForm';
import { QuotationDetails } from './pages/QuotationDetails';
import { QuotationDialog } from './components/QuotationDialogs';
import './styles/quotations.css';
import { useFormDraft } from '../../context/FormDraftContext';
const address = value => typeof value === 'string' ? value : Object.values(value || {}).filter(v => typeof v === 'string' && v).join(', ');
const tenantProfileFrom = user => ({
  name:user.tenantName||user.TenantName||'',
  address:address(user.tenantAddress||user.TenantAddress||''),
  companyEmail:user.tenantCompanyEmail||user.TenantCompanyEmail||'',
  phone:user.tenantPhone||user.TenantPhone||'',
  taxId:user.tenantTaxId||user.TenantTaxId||'',
  website:user.tenantWebsite||user.TenantWebsite||'',
});
const tenantProfileFromTemplate = template => {
  const payload=template?.data||template||{};
  const version=payload.activeVersion||payload.ActiveVersion||{};
  const company=version.companyDetails||version.CompanyDetails||{};
  const addressParts=[
    company.addressLine1||company.AddressLine1||company.address||company.Address,
    company.addressLine2||company.AddressLine2,
    company.city||company.City,
    company.state||company.State,
    company.postalCode||company.PostalCode,
  ].filter(Boolean);
  const country=company.country||company.Country;
  return {
    name:company.companyName||company.CompanyName||company.company||company.Company||'',
    address:[...addressParts,...(addressParts.length&&country?[country]:[])].join(', '),
    companyEmail:company.email||company.Email||'',
    phone:company.phone||company.Phone||'',
    taxId:company.taxId||company.TaxId||company.registrationNumber||company.RegistrationNumber||'',
    website:company.website||company.Website||'',
  };
};
const loadTenantProfile = async () => {
  const cachedUser = typeof authApi?.getCurrentUser === 'function' ? authApi.getCurrentUser() : null;
  const userPromise = (cachedUser && typeof cachedUser === 'object' && (cachedUser.userId || cachedUser.UserId))
    ? Promise.resolve(cachedUser)
    : apiClient.get('/api/Auth/me');
  const [userResponse,templatesResponse]=await Promise.all([
    userPromise,
    templateApi.list({Status:'Active',PageNumber:1,PageSize:20}),
  ]);
  const userProfile=tenantProfileFrom(unwrap(userResponse));
  const templatePayload=templatesResponse?.data||templatesResponse||{};
  const templates=Array.isArray(templatePayload)
    ?templatePayload
    :templatePayload.items||templatePayload.Items||[];
  const activeTemplate=templates.find(template=>template.status===2||template.status==='Active'||template.Status===2||template.Status==='Active');
  if(!activeTemplate)return userProfile;
  const templateId=activeTemplate.id||activeTemplate.Id;
  if(!templateId)return userProfile;
  const templateProfile=tenantProfileFromTemplate(await templateApi.get(templateId));
  return Object.fromEntries(Object.keys(userProfile).map(key=>[key,userProfile[key]||templateProfile[key]||'']));
};
const message = e => e.response?.status === 401 ? 'Please sign in to load quotations.' : e.response?.status === 403 ? 'Your account does not have access to these quotations.' : e.message;
const normalizeConfiguredTaxes = response => {
  const payload = response?.data ?? response;
  const raw = Array.isArray(payload) ? payload : (payload?.taxRates ?? payload?.TaxRates ?? []);
  if (!Array.isArray(raw)) return [];
  return raw
    .filter(r => r && r.isActive !== false && String(r.status ?? 'Active').toLowerCase() === 'active' && !r.isCompound && (!r.applicationLevel || ['Item', 'Both'].includes(r.applicationLevel)))
    .map(r => {
      const rawType = r.taxType ?? r.type ?? '';
      return {
        ...r,
        type: rawType === 'Custom' ? 'Custom Tax' : rawType,
        taxType: rawType === 'Custom' ? 'Custom Tax' : rawType,
        rate: Number(r.rate ?? 0),
      };
    });
};

export function QuotationManagement() {
  const location=useLocation();
  const isCustomer = isCustomerPortalRole();
  const [tenantProfile,setTenantProfile]=useState(()=>tenantProfileFrom(authApi.getCurrentUser()||{}));
  const [quotes,setQuotes]=useState([]), [customers,setCustomers]=useState([]), [products,setProducts]=useState([]), [configuredCharges,setConfiguredCharges]=useState([]), [configuredTaxes,setConfiguredTaxes]=useState([]), [configuredDiscounts,setConfiguredDiscounts]=useState([]), [discountConfiguration,setDiscountConfiguration]=useState(null);
  const [screen,setScreen]=useState('list'), [current,setCurrent]=useState(null), [dialog,setDialog]=useState(null);
  const [loading,setLoading]=useState(true), [busy,setBusy]=useState(false), [error,setError]=useState(''), [notice,setNotice]=useState('');
  const [listFailed,setListFailed]=useState(false);
  const locked=useRef(false), generation=useRef(0);
  const refreshingQuotes=useRef(false);
  const listViewState=useRef(null);
  const screenRoot=useRef(null), listScroll=useRef(0), previousScreen=useRef({screen:'list',id:null});
  useLayoutEffect(()=>{
    const container=screenRoot.current?.closest('.app-layout-content');
    const previous=previousScreen.current;
    const id=current?.id ?? null;
    previousScreen.current={screen,id};
    const transition=previous.screen!==screen || (screen==='details' && previous.id!==id);
    if(container && transition) {
      const top=screen==='list' ? listScroll.current : 0;
      container.scrollTop=top;
      // Reapply once after layout so browser scroll anchoring cannot undo the transition.
      const frame=requestAnimationFrame(()=>{container.scrollTop=top;});
      return ()=>cancelAnimationFrame(frame);
    }
  },[screen,current?.id]);
  useEffect(()=>{
    if(!location?.state?.quotationManagementReset)return;
    setScreen('list');setCurrent(null);setDialog(null);setError('');
  },[location?.state?.quotationManagementReset]);
  const load=async()=>{
    const version=++generation.current; setLoading(true); setError('');
    if (isCustomer) {
      const results = await Promise.allSettled([
        fetchAllPages(quotationApi.list),
        loadTenantProfile(),
      ]);
      if (version !== generation.current) return;
      try {
        const [q, profile] = results;
        setListFailed(q.status === 'rejected');
        if (q.status === 'fulfilled') setQuotes(q.value.map(normalizeQuotation));
        if (profile.status === 'fulfilled') setTenantProfile(profile.value);
        // Tenant profile/template data is optional in the customer portal. A 403
        // from that background request must not be reported as quotation access
        // failure when the customer's quotation list loaded successfully.
        setError(q.status === 'rejected' ? message(q.reason) : '');
      } catch (e) { setListFailed(true); setError(message(e)); } finally { setLoading(false); }
      return;
    }
    const results=await Promise.allSettled([
      fetchAllPages(quotationApi.list),
      fetchAllPages(async params=>unwrap(await apiClient.get('/api/v1/customers',{params}))),
      fetchAllPages(async params=>unwrap(await apiClient.get('/api/v1/products',{params}))),
      loadTenantProfile(),
      phase5Api.getCharges(),
      apiClient.get('/api/v1/settings/taxes', { params: { status: 'Active' } }),
      typeof phase5Api.getDiscountRules === 'function' ? phase5Api.getDiscountRules(1, 100) : Promise.resolve(null),
      typeof phase5Api.getDiscountConfiguration === 'function' ? phase5Api.getDiscountConfiguration() : Promise.resolve(null),
    ]);
    if(version!==generation.current)return;
    try {
      const [q,c,p,profile,charges,taxesRes,discountRulesRes,discountConfigRes]=results; setListFailed(q.status==='rejected');
      if(q.status==='fulfilled')setQuotes(q.value.map(normalizeQuotation));
      if(c.status==='fulfilled')setCustomers(c.value.map(parseCustomerResponse).filter(Boolean).map(row=>({...row,id:String(row.id),code:row.customerCode,mobile:row.phone,billingAddress:address(row.billingAddress),shippingAddress:address(row.shippingAddress),taxInfo:row.taxId||''})));
      if(p.status==='fulfilled')setProducts(p.value.filter(row=>row.isActive!==false&&row.status!=='Inactive').map(normalizeQuotationProduct));
      if(profile.status==='fulfilled')setTenantProfile(profile.value);
      if(charges.status==='fulfilled')setConfiguredCharges(charges.value.filter(charge=>charge.status==='Active'));
      if(taxesRes.status==='fulfilled')setConfiguredTaxes(normalizeConfiguredTaxes(taxesRes.value));
      if(discountRulesRes.status==='fulfilled' && discountRulesRes.value) {
        const items = Array.isArray(discountRulesRes.value) ? discountRulesRes.value : (discountRulesRes.value?.items || []);
        setConfiguredDiscounts(items.filter(r => r && r.isActive !== false && String(r.status ?? 'Active').toLowerCase() === 'active'));
      }
      if(discountConfigRes.status==='fulfilled' && discountConfigRes.value) setDiscountConfiguration(discountConfigRes.value);
      const failures=[...new Set(results.filter(r=>r.status==='rejected').map(r=>message(r.reason)))];
      setError(failures.join(' '));
    }catch(e){setListFailed(true);setError(message(e));}finally{setLoading(false);}
  };
  const handledPrRef = useRef(null);
  const handledQuoteIdRef = useRef(null);
  useEffect(()=>{load();return()=>{generation.current++;};},[]);
  useEffect(()=>{
    if (loading || !quotes.length) return;
    const params = new URLSearchParams(location.search || '');
    const rawQuoteId = params.get('quotationId');
    const qId = Number(rawQuoteId);
    if (!Number.isInteger(qId) || qId <= 0 || handledQuoteIdRef.current === qId) return;
    const match = quotes.find(q => Number(q.id) === qId);
    if (!match) return;
    handledQuoteIdRef.current = qId;
    setCurrent(match);
    setScreen('details');
  }, [loading, quotes, location.search]);
  useEffect(()=>{
    if (isCustomer || loading) return;
    const params = new URLSearchParams(location.search || '');
    const rawPrId = params.get('purchaseRequestId') || location.state?.purchaseRequestId;
    const prId = Number(rawPrId);
    if (!Number.isInteger(prId) || prId <= 0 || handledPrRef.current === prId) return;
    handledPrRef.current = prId;
    run(async () => {
      await refreshConfiguredCharges();
      const prefill = await purchaseRequestApi.getQuotationPrefill(prId);
      const baseQuote = newQuotation();
      const mappedItems = (prefill?.items || []).map((item, idx) => {
        const matchedProd = products.find(p => String(p.id) === String(item.productId));
        return {
          id: `pr-${prId}-${idx}-${Date.now()}`,
          productId: String(item.productId),
          productName: item.productName || matchedProd?.name || '',
          productType: item.productType || matchedProd?.type || 'Product',
          description: item.description || item.productName || '',
          quantity: Number(item.quantity || 1),
          unitPrice: Number(item.unitPrice ?? matchedProd?.price ?? 0),
          discountType: 'percentage',
          discountRate: item.discountAllowed ? Number(item.discountPercent || 0) : 0,
          discountAmount: 0,
          discountAllowed: Boolean(item.discountAllowed),
          taxType: item.taxType || matchedProd?.taxCategory || '',
          taxRate: Number(item.taxRate ?? matchedProd?.taxRate ?? 0),
          hsnSac: item.hsnSac || matchedProd?.hsnSac || '',
          billingCycle: item.billingCycle || '',
          servicePlanId: item.servicePlanId ?? null,
        };
      });
      setCurrent({
        ...baseQuote,
        purchaseRequestId: prefill.purchaseRequestId,
        customerId: String(prefill.customerId),
        currencyCode: prefill.customerCurrencyCode || '',
        reference: prefill.requestNumber || '',
        notes: prefill.customerMessage
          ? `Prepared for Purchase Request ${prefill.requestNumber}: ${prefill.customerMessage}`
          : `Prepared for Purchase Request ${prefill.requestNumber}`,
        items: mappedItems.length ? mappedItems : baseQuote.items,
      });
      setScreen('create');
      setNotice(`Quotation prefilled from Purchase Request ${prefill.requestNumber}.`);
    });
  }, [loading, isCustomer, location.search, location.state, products]);
  useEffect(()=>{
    if(screen!=='list')return undefined;
    let active=true;
    const refreshQuotes=async()=>{
      if(!active||document.visibilityState==='hidden'||locked.current||refreshingQuotes.current)return;
      refreshingQuotes.current=true;
      try{
        const refreshed=await fetchAllPages(quotationApi.list);
        if(active){setQuotes(refreshed.map(normalizeQuotation));setListFailed(false);setError(current=>current.startsWith('Quotations could not be refreshed.')?'':current);}
      }catch(e){
        if(active)setError(current=>current.startsWith('Quotations could not be refreshed.')
          ?`Quotations could not be refreshed. ${message(e)}`
          :current||`Quotations could not be refreshed. ${message(e)}`);
      }finally{refreshingQuotes.current=false;}
    };
    const refreshWhenVisible=()=>{
      if(document.visibilityState==='visible')void refreshQuotes();
    };
    if (typeof window === 'undefined' || typeof document === 'undefined') return undefined;
    window.addEventListener('focus',refreshWhenVisible);
    document.addEventListener('visibilitychange',refreshWhenVisible);
    const interval=window.setInterval(refreshQuotes,30000);
    return()=>{
      active=false;
      window.clearInterval(interval);
      window.removeEventListener('focus',refreshWhenVisible);
      document.removeEventListener('visibilitychange',refreshWhenVisible);
    };
  },[screen]);
  const enrich=q=>({...q,customer:{...q.customer,...(customers.find(c=>c.id===q.customerId)||{})}});
  const replace=q=>{setQuotes(rows=>[q,...rows.filter(row=>row.id!==q.id)]);setCurrent(q);};
  const refreshDetails=async id=>{
    const detail=await quotationApi.get(id);
    if (isCustomer) {
      const commRes = await Promise.allSettled([quotationApi.communication(id)]);
      const comm = commRes[0];
      const refreshed = {
        ...detail,
        communications: comm.status === 'fulfilled' && Array.isArray(comm.value) ? comm.value.map(normalizeCommunication) : detail.communications,
        auditLogs: [],
      };
      replace(refreshed);
      return refreshed;
    }
    const [communication,audit]=await Promise.allSettled([quotationApi.communication(id),quotationApi.audit(id)]);
    const refreshed={
      ...detail,
      communications:communication.status==='fulfilled'&&Array.isArray(communication.value)?communication.value.map(normalizeCommunication):detail.communications,
      auditLogs:audit.status==='fulfilled'&&Array.isArray(audit.value)?audit.value:detail.auditLogs||[],
    };
    replace(refreshed);
    const failures=[communication,audit].filter(result=>result.status==='rejected');
    if(failures.length)setError(`History could not be loaded. ${[...new Set(failures.map(result=>message(result.reason)))].join(' ')}`);
    return refreshed;
  };
  const run=async task=>{
    if(locked.current)return;locked.current=true;setBusy(true);setError('');
    try{await task();}catch(e){setError(message(e));}finally{locked.current=false;setBusy(false);}
  };
  const refreshConfiguredCharges=async()=>{
    try{
      const [charges, taxesRes, discountRulesRes, discountConfigRes] = await Promise.all([
        phase5Api.getCharges(),
        apiClient.get('/api/v1/settings/taxes', { params: { status: 'Active' } }).catch(() => null),
        typeof phase5Api.getDiscountRules === 'function' ? phase5Api.getDiscountRules(1, 100).catch(() => null) : Promise.resolve(null),
        typeof phase5Api.getDiscountConfiguration === 'function' ? phase5Api.getDiscountConfiguration().catch(() => null) : Promise.resolve(null),
      ]);
      setConfiguredCharges(charges.filter(charge=>String(charge.status).toLowerCase()==='active'));
      if (taxesRes) setConfiguredTaxes(normalizeConfiguredTaxes(taxesRes));
      if (discountRulesRes) {
        const items = Array.isArray(discountRulesRes) ? discountRulesRes : (discountRulesRes?.items || []);
        setConfiguredDiscounts(items.filter(r => r && r.isActive !== false && String(r.status ?? 'Active').toLowerCase() === 'active'));
      }
      if (discountConfigRes) setDiscountConfiguration(discountConfigRes);
    }catch(e){
      setError(`Configured charges could not be loaded. ${message(e)}`);
    }
  };
  const open=(mode,q)=>{
    if(screen==='list')listScroll.current=screenRoot.current?.closest('.app-layout-content')?.scrollTop || 0;
    return run(async()=>{
    if(mode==='edit')await refreshConfiguredCharges();
    const detail=await quotationApi.get(q.id);
    if(mode==='edit'&&detail.status!=='Draft')throw new Error('Only Draft quotations can be edited.');
    setCurrent(detail);setScreen(mode);
    if(mode==='details')await refreshDetails(q.id);
    });
  };
  const quotationDraft = useFormDraft(`quotation:${current?.id || (current?.purchaseRequestId ? `pr-${current.purchaseRequestId}` : 'new')}`);
  const save=q=>run(async()=>{
    await validateQuotationDiscounts(q.items, q.invoiceDiscount);
    const payload = current?.purchaseRequestId && !q.id ? { ...q, purchaseRequestId: current.purchaseRequestId } : q;
    const saved=await quotationApi.save(payload);quotationDraft.clear();replace(saved);setScreen('details');
    try{await refreshDetails(saved.id);setNotice('Quotation draft saved.');}
    catch(e){setError(`Quotation saved, but details could not be refreshed. ${message(e)}`);}
  });
  const action=(type,q)=>run(async()=>{
    const detail=await quotationApi.get(q.id);
    const allowed={send:['Draft'],approve:['Sent'],cancel:['Draft','Sent','Approved'],convert:['Approved'],'customer-approve':['Sent'],'customer-decline':['Sent']};
    if(!allowed[type]?.includes(detail.status))throw new Error(`This quotation is ${detail.status}. The requested action is no longer available.`);
    replace({
      ...detail,
      communications:current?.id===detail.id?current.communications:detail.communications,
      auditLogs:current?.id===detail.id?current.auditLogs:detail.auditLogs,
    });
    setDialog(type);
  });
  const transition=reason=>run(async()=>{
    if (dialog === 'customer-approve' || dialog === 'customer-decline') {
      await quotationApi.customerDecision(current.id, dialog === 'customer-approve' ? 'Approve' : 'Decline', reason);
      const completed = dialog;
      setDialog(null);
      setNotice(completed === 'customer-approve' ? 'Quotation approved. The billing team has been notified.' : 'Quotation declined and your reason has been recorded.');
      try { await refreshDetails(current.id); } catch (e) { setScreen('list'); await load(); }
      return;
    }
    await quotationApi.action(current.id,dialog,reason);const completed=dialog;setDialog(null);
    setNotice({send:'Quotation emailed to the customer.',approve:'Quotation approved.',cancel:'Quotation cancelled.',convert:'Quotation converted to invoice.'}[completed]);
    try{await refreshDetails(current.id);}catch(e){setScreen('list');await load();setError(`Action completed, but details could not be refreshed. ${message(e)}`);}
  });
  const cancelEdit=()=>current?run(()=>refreshDetails(current.id).then(()=>setScreen('details'))):setScreen('list');
  const retry=()=>screen==='details'&&current
    ?run(()=>refreshDetails(current.id))
    :load();
  return <>
    {loading&&<PageLoading/>}
    {busy&&<div className="quotation-operation-loading"><PageLoading/></div>}
    {error&&!listFailed&&<Alert severity="error" action={<button disabled={loading||busy} onClick={retry}>Retry</button>}>{error}</Alert>}
    <fieldset ref={screenRoot} hidden={loading} disabled={busy||loading} style={{border:0,padding:0,margin:0,minWidth:0}} aria-busy={busy||loading}>
      {screen==='create'||screen==='edit'
        ?<QuotationForm key={current?.id||(current?.purchaseRequestId?`pr-${current.purchaseRequestId}`:'new')} initial={screen==='edit'||current?.purchaseRequestId?enrich(current):newQuotation()} customers={customers.filter(c=>c.isActive!==false||c.id===current?.customerId)} products={products} configuredCharges={configuredCharges} configuredTaxes={configuredTaxes} configuredDiscounts={configuredDiscounts} discountConfiguration={discountConfiguration} onSave={save} onCancel={cancelEdit} onBack={()=>setScreen('list')} onNotice={setNotice}/>
        :screen==='details'&&current
          ?<QuotationDetails quotation={enrich(current)} tenantProfile={tenantProfile} onBack={()=>setScreen('list')} onEdit={q=>open('edit',q)} onAction={action}/>
          :<QuotationList initialViewState={listViewState.current} onViewStateChange={value=>{listViewState.current=value;}} quotations={quotes.map(enrich)} customers={customers} loading={loading} loadFailed={listFailed} error={error} onRetry={load} onCreate={()=>run(async()=>{await refreshConfiguredCharges();setCurrent(null);setScreen('create');})} onView={q=>open('details',q)} onEdit={q=>open('edit',q)} onAction={action}/>}
      <QuotationDialog key={dialog||'closed'} type={dialog} quotation={current&&enrich(current)} error={error} onClose={()=>setDialog(null)} onConfirm={transition}/>
    </fieldset>
    <FeedbackSnackbar message={notice} onClose={() => setNotice('')} />
  </>;
}
