import React,{act,useState} from 'react';
import test from 'node:test';
import assert from 'node:assert/strict';
import {createRoot} from 'react-dom/client';
import {Simulate} from 'react-dom/test-utils';
import {MemoryRouter} from 'react-router-dom';
import {QueryClient,QueryClientProvider} from '@tanstack/react-query';
import {apiClient} from 'billing-api-client';
import {invoiceService} from '../src/pages/Invoices/services/invoiceService';
import {paymentService} from '../src/pages/Payments/paymentService';
import {Dashboard,DashboardRecords} from '../src/pages/Dashboard/Dashboard';
import {DashboardFilters} from '../src/components/dashboard/DashboardFilters';
import {dashboardPeriods} from '../src/pages/Dashboard/dashboardPeriods';
async function mount(component,permissions=[]){localStorage.setItem('billing_auth_user',JSON.stringify({id:1,tenantId:1,roles:['Viewer'],permissions}));const get=apiClient.get;apiClient.get=async()=>({data:{unreadCount:0}});const host=document.createElement('div');document.body.append(host);const root=createRoot(host);const client=new QueryClient({defaultOptions:{queries:{retry:false,gcTime:0}}});await act(async()=>root.render(<QueryClientProvider client={client}><MemoryRouter>{component}</MemoryRouter></QueryClientProvider>));return{host,close:async()=>{await act(async()=>root.unmount());host.remove();client.clear();apiClient.get=get;localStorage.clear();}};}
test('quick actions match each target route permission without depending on invoice management',async()=>{for(const [permission,route]of [['invoices.create','/invoices/new'],['payments.create','/payments/new'],['customers.create','/customers/create'],['products.create','/products/new'],['creditnotes.create','/credit-notes/new']]){const v=await mount(<Dashboard/>,[permission]);try{assert.deepEqual([...v.host.querySelectorAll('.premium-actions a')].map(e=>e.getAttribute('href')),[route]);}finally{await v.close();}}});
test('read-only roles do not see an empty Quick Actions section or unauthorized creation links',async()=>{const v=await mount(<Dashboard/>);try{assert.equal(v.host.querySelector('.premium-actions'),null);assert.equal(v.host.querySelectorAll('.premium-actions a').length,0);}finally{await v.close();}});
test('period dropdown selects the real calendar preset and preserves currency',async()=>{let observed;function Filters(){const[values,setValues]=useState({start:'',end:'',currency:'USD'});return <DashboardFilters values={values} currencies={['INR','USD']} currency={values.currency} onChange={v=>{observed=v;setValues(v);}} onRefresh={()=>{}}/>;}const v=await mount(<Filters/>);try{await act(async()=>Simulate.mouseDown(v.host.querySelector('[aria-label="Period"][role="combobox"]'),{button:0}));const option=[...document.querySelectorAll('[role="option"]')].find(e=>e.textContent==='Last 30 days');assert.ok(option);await act(async()=>Simulate.click(option));const p=dashboardPeriods().find(e=>e.id==='30days');assert.deepEqual(observed,{start:p.start,end:p.end,currency:'USD'});assert.equal(v.host.querySelector('[aria-label="Period"]').textContent,'Last 30 days');}finally{await v.close();}});
test('record panel distinguishes pending, failure and search-empty states',async()=>{for(const [query,message]of [[{isPending:true},'Loading records'],[{isError:true,error:Error('Source unavailable'),refetch:()=>{}},'Source unavailable'],[{},'No recent invoices match your search']]){const v=await mount(<DashboardRecords title="Invoices" type="invoices" allowed rows={[]} query={query} searchQuery="missing"/>);try{assert.ok(v.host.textContent.includes(message));}finally{await v.close();}}});
test('Dashboard displays recent payments and recent invoices even before a billing currency is selected',async()=>{
  const origList=invoiceService.list,origPayments=paymentService.getPayments;
  invoiceService.list=async()=>({items:[{id:72,invoiceNumber:'INV-2026-12-000072',customerName:'pirnav',invoiceDate:'2026-12-03',currency:'INR',totalAmount:20400,balanceAmount:0,status:'Paid'}],totalCount:1,pageSize:100});
  paymentService.getPayments=async()=>({items:[{id:69,paymentNumber:'PAY-2026-0069',customerName:'pirnav',paymentDate:'2026-12-03',currency:'INR',amount:20000,status:'Reversed',allocations:[]}],totalCount:1,pageSize:100});
  const v=await mount(<Dashboard/>,['invoices.view','payments.view']);
  try{
    await act(async()=>new Promise(r=>setTimeout(r,30)));
    assert.match(v.host.textContent,/Select a billing currency to view dashboard totals and analytics/);
    const panels=[...v.host.querySelectorAll('.premium-records')];
    const recentPayments=panels.find(node=>node.querySelector('h2')?.textContent==='Recent Payments');
    const recentInvoices=panels.find(node=>node.querySelector('h2')?.textContent==='Recent Invoices');
    assert.ok(recentPayments);
    assert.ok(recentInvoices);
    assert.match(recentPayments.textContent,/PAY-2026-0069/);
    assert.doesNotMatch(recentPayments.textContent,/No recent payments found/);
    assert.match(recentInvoices.textContent,/INV-2026-12-000072/);
    assert.doesNotMatch(recentInvoices.textContent,/No recent invoices found/);
  }finally{invoiceService.list=origList;paymentService.getPayments=origPayments;await v.close();}
});