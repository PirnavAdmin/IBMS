import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';
import { displayDate } from '../src/utils/localDate.js';
import { transform } from 'esbuild';
import { validateQuotation } from '../src/pages/Quotations/utils/quotationValidation.js';
import { quotationQuery, initialQuotationQuery, compareQuotationCreations, compareQuotationNumbers, compareQuotationUpdates, quotationUpdatedTimestamp } from '../src/pages/Quotations/utils/quotationQuery.js';
import { applyAdditionalDiscounts, applyAdditionalTaxes, currency, lineTotals, quotationTotals } from '../src/pages/Quotations/utils/quotationCalculations.js';
import { quotationPayload, normalizeQuotation } from '../../billing-api-client/quotationApi.js';

const form=()=>({customerId:'1',quotationDate:'2026-09-28',validUntil:'2026-09-29',items:[{productId:'2',description:'Service',quantity:1,unitPrice:100,discountType:'percentage',discountRate:5,taxRate:0}]});
async function load(relative,imports={}){
 const source=await readFile(new URL(relative,import.meta.url),'utf8');
 const {code}=await transform(source,{loader:relative.endsWith('jsx')?'jsx':'js',format:'cjs'});
 const module={exports:{}};
 const react={createElement:(type,props,...children)=>({type,props:{...props,children}}),useState:initial=>[typeof initial==='function'?initial():initial,()=>{}],useMemo:factory=>factory(),useEffect:()=>{},useRef:initial=>({current:initial})};
 vm.runInNewContext(code,{module,exports:module.exports,React:react,require:id=>imports[id]|| (id.endsWith('/permissionUtils')?{hasPermission:()=>true}:id.endsWith('/localDate')?{displayDate}:id.endsWith('/useExclusiveDropdown')?{useExclusiveDropdown:()=>{}}:id==='react'?react:new Proxy({},{get:(_,key)=>key}))});
 return module.exports;
}
function text(node){if(node==null||typeof node==='boolean')return '';if(typeof node!=='object')return String(node);return [node.props?.children].flat(Infinity).map(text).join(' ');}
test('date range, product, quantity and non-negative amounts are validated',()=>{
 assert.deepEqual(validateQuotation(form()),{});
 assert.deepEqual(validateQuotation({...form(),items:[{...form().items[0],description:''}]}),{});
 assert.equal(validateQuotation({...form(),validUntil:'2026-09-27'}).validUntil, 'Valid Until date must be greater than or equal to the Quotation Date.');
 for(const change of [{customerId:''},{quotationDate:''},{validUntil:'2026-09-27'},{items:[]}])assert.ok(Object.keys(validateQuotation({...form(),...change})).length);
 for(const change of [{productId:''},{quantity:-1},{quantity:1.01},{unitPrice:-1},{discountRate:-1},{taxRate:-1},{taxRate:101}])assert.ok(Object.keys(validateQuotation({...form(),items:[{...form().items[0],...change}]})).length);
 for(const quantity of [0,1,2,1000000])assert.deepEqual(validateQuotation({...form(),items:[{...form().items[0],quantity}]}),{});
});
test('server query omits unsupported validity; save carries rowVersion but no generated number',()=>{
 const query=quotationQuery({...initialQuotationQuery,search:'a',customerId:7,fromDate:'2026-09-01',validity:'Expired'});
 assert.equal(query.search,'a');assert.equal(query.customerId,7);assert.equal(query.pageNumber,1);assert.equal(query.validity,undefined);
 const payload=quotationPayload({...form(),id:1,rowVersion:'new-token',quoteNumber:'DO-NOT-SEND'});
 assert.equal(payload.rowVersion,'new-token');assert.equal(payload.quoteNumber,undefined);assert.equal(payload.items[0].discountType,'Percentage');
});
test('quotation update sorting uses last update, then creation date when update time is unavailable',()=>{
 const older={quoteNumber:'QT-2026-001',createdAtUtc:'2026-09-01T10:00:00Z'};
 const newer={quoteNumber:'QT-2026-002',createdAtUtc:'2026-09-02T10:00:00Z'};
 const recentlyUpdated={quoteNumber:'QT-2026-003',createdAtUtc:'2026-08-01T10:00:00Z',updatedAtUtc:'2026-09-03T10:00:00Z'};
 assert.equal(quotationUpdatedTimestamp(older),Date.parse(older.createdAtUtc));
 assert.deepEqual([recentlyUpdated,newer,older].sort((a,b)=>compareQuotationUpdates(a,b,'desc')).map(item=>item.quoteNumber),['QT-2026-003','QT-2026-002','QT-2026-001']);
 assert.deepEqual([older,newer,recentlyUpdated].sort((a,b)=>compareQuotationUpdates(a,b,'asc')).map(item=>item.quoteNumber),['QT-2026-001','QT-2026-002','QT-2026-003']);
 const noTimestamps=[{id:10,quoteNumber:'QT-010'},{id:12,quoteNumber:'QT-012'},{id:11,quoteNumber:'QT-011'}];
 assert.deepEqual(noTimestamps.sort((a,b)=>compareQuotationUpdates(a,b,'desc')).map(item=>item.id),[12,11,10]);
 assert.deepEqual(noTimestamps.sort((a,b)=>compareQuotationUpdates(a,b,'asc')).map(item=>item.id),[10,11,12]);
 assert.equal(quotationUpdatedTimestamp({updatedAtUtc:'invalid',createdAtUtc:'2026-09-04T10:00:00Z'}),Date.parse('2026-09-04T10:00:00Z'));
 const rowVersionFor=date=>{const bytes=Buffer.alloc(8);bytes.writeBigUInt64LE(BigInt(new Date(date).getTime())*10000n+621355968000000000n);return bytes.toString('base64');};
 const staleCreated={id:1,createdAtUtc:'2026-09-01T10:00:00Z',rowVersion:rowVersionFor('2026-09-03T10:00:00Z')};
 const moreRecentlyCreated={id:2,createdAtUtc:'2026-09-02T10:00:00Z',rowVersion:rowVersionFor('2026-09-02T10:00:00Z')};
 assert.ok(quotationUpdatedTimestamp(staleCreated)>quotationUpdatedTimestamp(moreRecentlyCreated));
 assert.deepEqual([moreRecentlyCreated,staleCreated].sort((a,b)=>compareQuotationUpdates(a,b,'desc')).map(item=>item.id),[1,2]);
});
test('recently created quotations are sorted newest first regardless of later edits to older quotations',async()=>{
 const olderEditedRecently={id:1,createdAtUtc:'2026-09-01T10:00:00Z',updatedAtUtc:'2026-10-09T10:00:00Z'};
 const newestCreated={id:2,createdAtUtc:'2026-10-10T10:00:00Z',updatedAtUtc:'2026-10-10T10:00:00Z'};
 assert.deepEqual([olderEditedRecently,newestCreated].sort((a,b)=>compareQuotationCreations(a,b,'desc')).map(item=>item.id),[2,1]);
 assert.deepEqual([olderEditedRecently,newestCreated].sort((a,b)=>compareQuotationCreations(a,b,'asc')).map(item=>item.id),[1,2]);
 const sameTimestamp=[{id:1,quoteNumber:'QT-001',createdAtUtc:'2026-09-01T10:00:00Z'},{id:2,quoteNumber:'QT-002',createdAtUtc:'2026-09-01T10:00:00Z'}];
 assert.deepEqual([...sameTimestamp].sort((a,b)=>compareQuotationCreations(a,b,'asc')).map(item=>item.id),[1,2]);
 assert.deepEqual([...sameTimestamp].sort((a,b)=>compareQuotationCreations(a,b,'desc')).map(item=>item.id),[2,1]);
 const noTimestamps=[{id:1,quoteNumber:'QT-001'},{id:2,quoteNumber:'QT-002'}];
 assert.deepEqual([...noTimestamps].sort((a,b)=>compareQuotationCreations(a,b,'asc')).map(item=>item.id),[1,2]);
 assert.deepEqual([...noTimestamps].sort((a,b)=>compareQuotationCreations(a,b,'desc')).map(item=>item.id),[2,1]);
 const list=await readFile(new URL('../src/pages/Quotations/pages/QuotationList.jsx',import.meta.url),'utf8');
 assert.match(list,/sort\.key==='createdAtUtc'\)return compareQuotationCreations\(a,b,sort\.direction\)/);
});
test('quotation filter Apply uses selected newest/oldest creation order for the quotation table',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/pages/QuotationList.jsx',import.meta.url),'utf8');
 assert.match(source,/sort\.key==='createdAtUtc'\)return compareQuotationCreations\(a,b,sort\.direction\)/);
 assert.match(source,/Object\.hasOwn\(patch, 'sortBy'\)/);
 assert.match(source,/sortBy:''/);
 assert.match(source,/useState\(initialViewState\?\.sort\|\|\{key:'createdAtUtc',direction:'desc'\}\)/);
 assert.match(source,/setSort\(\{ key: 'createdAtUtc', direction: 'desc' \}\); setPage\(1\)/);
 assert.match(source,/MenuItem value="">Sort by date<\/MenuItem>/);
});
test('quotation number sorting is numeric and starts with the earliest sequence',()=>{
 const rows=[
  {id:82,quoteNumber:'QT-2026-10-0082'},
  {id:75,quoteNumber:'QT-2026-10-000075'},
  {id:90,quoteNumber:'QT-2026-10-0090'},
  {id:1,quoteNumber:'QT-2026-10-0001'},
 ];
 assert.deepEqual(rows.sort((a,b)=>compareQuotationNumbers(a,b,'asc')).map(row=>row.id),[1,75,82,90]);
 assert.deepEqual(rows.sort((a,b)=>compareQuotationNumbers(a,b,'desc')).map(row=>row.id),[90,82,75,1]);
});
test('saved totals are preserved and absent tax does not become a default tax',()=>{
 const q=normalizeQuotation({id:1,customerId:1,subtotal:100,discountAmount:5,taxAmount:7,chargesAmount:3,totalAmount:105,items:[{quantity:1,unitPrice:100,taxAmount:7,totalAmount:102}]});
 assert.equal(q.totalAmount,105);assert.equal(q.chargesAmount,3);assert.equal(q.items[0].taxType,'');assert.equal(q.items[0].taxRate,0);
});
test('additional product tax and discount rows are included in quotation summary totals',()=>{
 const item={id:'line-1',productId:'2',quantity:1,unitPrice:50000,discountType:'percentage',discountRate:0,taxRate:18};
 const totals=quotationTotals([item],{type:'percentage',value:0},[],[{itemId:'line-1',taxAmount:'500'}],[{itemId:'line-1',discountType:'percentage',discountValue:'10'}]);
 assert.equal(totals.discountAmount,5000);
 assert.equal(totals.taxableAmount,45000);
 assert.equal(totals.taxAmount,8600);
 assert.equal(totals.totalAmount,53600);
});
test('additional product discount is included in the saved item discount payload',()=>{
 const item={id:'line-1',productId:'2',description:'Product',quantity:1,unitPrice:50000,discountType:'percentage',discountRate:5,taxRate:18};
 const items=applyAdditionalDiscounts([item],[{itemId:'line-1',discountType:'fixed',discountValue:'2500'}]);
 assert.equal(items[0].discountType,'fixed');
 assert.equal(items[0].discountAmount,5000);
 assert.equal(quotationPayload({...form(),items}).items[0].discountType,'Fixed');
 assert.equal(quotationPayload({...form(),items}).items[0].discountRate,5000);
});
test('additional product tax is included in the saved item tax rate and totals',()=>{
 const item={id:'line-1',productId:'2',description:'Product',quantity:1,unitPrice:100,discountType:'percentage',discountRate:10,taxRate:18};
 const discountedItems=applyAdditionalDiscounts([item],[{itemId:'line-1',discountType:'fixed',discountValue:'5'}]);
 const items=applyAdditionalTaxes(discountedItems,[{itemId:'line-1',taxAmount:'5'}]);
 const payload=quotationPayload({...form(),items}).items[0];
 assert.equal(payload.discountRate,15);
 assert.ok(Math.abs(lineTotals(items[0]).tax - 20.3) < 0.000001);
 assert.equal(quotationTotals(items).totalAmount,105.3);
});
test('configured quotation charges populate their configured fixed amount or percentage',async()=>{
 const {quotationChargeSelection}=await load('../src/pages/Quotations/components/QuotationForm.jsx');
 const configs=[
  {id:12,name:'Packaging',code:'PACKAGING',value:25,calculationType:'Fixed'},
  {id:13,name:'Service Fee',code:'SERVICE',value:2.5,calculationType:'Percentage'},
 ];
 const packaging=quotationChargeSelection(configs,'12');
 assert.equal(JSON.stringify(packaging),JSON.stringify({
  namePreset:'Packaging',name:'Packaging',amount:25,type:'fixed',configuredChargeId:12,configuredChargeCode:'PACKAGING',
 }));
 const percentage=quotationChargeSelection(configs,'13');
 assert.equal(percentage.amount,2.5);assert.equal(percentage.type,'percentage');assert.equal(percentage.configuredChargeId,13);
 assert.equal(quotationTotals([{id:'item',quantity:1,unitPrice:100}],undefined,[percentage]).chargesAmount,2.5);
 assert.equal(JSON.stringify(quotationChargeSelection(configs,'custom')),JSON.stringify({namePreset:'custom',name:'',amount:'0',type:'fixed'}));
});
test('selected quotation tax type and rate add to product tax and recalculate summary totals',()=>{
 const item={id:'line-1',productId:'2',quantity:1,unitPrice:1000,discountType:'percentage',discountRate:0,taxType:'GST',taxRate:18};
 for(const [taxType,taxRate,expectedTax] of [['CGST',9,270],['SGST',2.5,205],['IGST',18,360],['VAT',12,300],['Custom Tax',5,230]]){
  const items=applyAdditionalTaxes([item],[{itemId:'line-1',taxType,taxRate:String(taxRate)}]);
  assert.equal(items[0].taxType,`GST + ${taxType}`);
  assert.equal(items[0].taxRate,18+taxRate);
  const summary=quotationTotals(items);
  assert.equal(summary.taxAmount,expectedTax);
  assert.equal(summary.totalAmount,1000+expectedTax);
 }
 const combined=applyAdditionalTaxes([item],[
  {itemId:'line-1',taxType:'CGST',taxRate:'9'},
  {itemId:'line-1',taxType:'SGST',taxRate:'9'},
 ]);
 assert.equal(combined[0].taxType,'GST + CGST + SGST');
 assert.equal(combined[0].taxRate,36);
 assert.equal(quotationTotals(combined).taxAmount,360);
});
test('custom quotation tax rate is added to product tax and included in summary totals',()=>{
 const item={id:'line-1',productId:'2',quantity:1,unitPrice:2000,taxType:'GST',taxRate:18};
 const items=applyAdditionalTaxes([item],[{itemId:'line-1',taxType:'Custom Tax',taxRate:'7.5'}]);
 assert.equal(items[0].taxType,'GST + Custom Tax');
 assert.equal(items[0].taxRate,25.5);
 assert.equal(quotationTotals(items).taxAmount,510);
 assert.equal(quotationTotals(items).totalAmount,2510);
});
test('product picker excludes inactive and unknown-status products',async()=>{
 const {isSelectableProduct}=await load('../src/pages/Quotations/components/QuotationLookup.jsx');
 assert.equal(isSelectableProduct({status:'Active'}),true);assert.equal(isSelectableProduct({status:'Inactive'}),false);assert.equal(isSelectableProduct({status:'Unknown'}),false);assert.equal(isSelectableProduct({status:'Active',isActive:false}),false);
});
test('discount fixed/percentage requests use the Phase 5 contract and rejection is propagated',async()=>{
 const requests=[];
 const {discountValidationRequest,validateQuotationDiscounts}=await load('../src/pages/Quotations/utils/quotationDiscount.js',{'../../Settings/services/phase5Api':{phase5Api:{getDiscountConfiguration:async()=>({status:'Active',allowLineLevel:true}),validateMaximumDiscount:async req=>{requests.push(req);return {isValid:false,message:'Role limit exceeded'};}}}});
 assert.equal(discountValidationRequest({quantity:2,unitPrice:50,discountType:'fixed',discountAmount:4}).discountType,'Fixed');
 await assert.rejects(validateQuotationDiscounts(form().items),/Role limit exceeded/);
 assert.equal(requests[0].invoiceAmount,100);assert.equal(requests[0].role,undefined);assert.equal(requests[0].isManualOverride,false);
});
test('lifecycle actions and read-only converted quotation reference',async()=>{
 const {QuotationDetails}=await load('../src/pages/Quotations/pages/QuotationDetails.jsx',{'../utils/quotationCalculations':{currency,lineTotals,quotationTotals}});
 for(const [status,yes,no] of [['Draft','Send','Convert to Invoice'],['Sent','Approve','Edit'],['Approved','Convert to Invoice','Edit'],['Converted','Invoice reference','Cancel'],['Cancelled','Quotation details','Send']]){
  const html=text(QuotationDetails({quotation:{id:1,status,customer:{name:'Customer'},items:[],convertedInvoiceId:status==='Converted'?17:null}}));
  assert.ok(html.includes(yes),`${status}: expected ${yes}`);assert.ok(!html.includes(no),`${status}: unexpected ${no}`);assert.ok(html.includes('View quotation'));
 }
});
test('saved quotation signature hides drawing controls until the signature is cleared',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/pages/QuotationDetails.jsx',import.meta.url),'utf8');
 assert.match(source,/\{signature \? <div className="invoice-signature-controls">\s*<button[^>]*onClick=\{clearSignature\}>\s*<DeleteOutline \/> Clear/);
 assert.match(source,/: <div className="invoice-signature-editor">/);
 assert.match(source,/disabled=\{!signatureStrokes\.length\}><DeleteOutline \/> Clear/);
});
test('quotation print matches invoice sample styling and uses quotation customer, item and total data',async()=>{
 const {QuotationDetails}=await load('../src/pages/Quotations/pages/QuotationDetails.jsx',{'../utils/quotationCalculations':{currency,lineTotals,quotationTotals}});
 const html=text(QuotationDetails({quotation:{
  quoteNumber:'QT-TEST-001',status:'Approved',quotationDate:'2026-09-28',validUntil:'2026-10-28',
  customer:{name:'Northwind Traders',code:'CUST-007',email:'billing@northwind.test',mobile:'9876501234',taxId:'29ABCDE1234F1Z5',billingAddress:'7 Main Road, Bengaluru',shippingAddress:'9 Warehouse Road'},
  items:[{id:'item-1',productName:'Widget',description:'Blue widget',hsnSac:'8471',quantity:2,unitPrice:1000,discountType:'percentage',discountRate:10,discountAmount:200,taxType:'GST',taxRate:18,taxAmount:324,totalAmount:2124}],
  subtotal:2000,discountAmount:200,taxableAmount:1800,taxAmount:324,chargesAmount:0,totalAmount:2124,
  notes:'Thank you for your business.',termsAndConditions:'Payment due within 30 days.\nGoods once sold are subject to store policy.',
 }},()=>{},()=>{},()=>{}));
 assert.match(html,/Northwind Traders/);
 assert.match(html,/7 Main Road, Bengaluru/);
 assert.match(html,/Widget/);
 assert.match(html,/18%/);
 assert.match(html,/Unit Price \(₹\) Discount \(₹\) Tax \(%\) Amount \(₹\)/);
 assert.doesNotMatch(html,/Discount \(₹\) GST \(%\)/);
 assert.match(html,/CGST \(9%\)/);
 assert.match(html,/SGST \(9%\)/);
 assert.match(html,/Rupees Two Thousand One Hundred Twenty Four Only/);
 assert.match(html,/ACME ADMIN STORE/);
 assert.match(html,/Payment due within 30 days\./);
 assert.match(html,/Goods once sold are subject to store policy\./);
 assert.match(html,/Notes/);
 assert.match(html,/Thank you for your business\./);
 assert.match(html,/Authorized Signatory/);
 assert.doesNotMatch(html,/Latest sent invoice|No sent invoices found/);
 assert.doesNotMatch(html,/ACMEINV2026\/000245/);
});
test('invoice template places terms beneath payment details instead of beside totals',async()=>{
 const source=await readFile(new URL('../src/pages/InvoiceTemplates/InvoiceTemplates.jsx',import.meta.url),'utf8');
 const standardLayout=source.slice(source.indexOf('// Standard Invoice Layout'),source.indexOf('export function TemplatePreview'));
 const totals=standardLayout.indexOf('className="sample-totals"');
 const paymentDetails=standardLayout.indexOf('className="sample-payment-details"');
 const terms=standardLayout.indexOf('className="sample-terms"');
 assert.ok(totals>=0&&paymentDetails>totals&&terms>paymentDetails);
 const styles=await readFile(new URL('../src/pages/InvoiceTemplates/invoice-templates.css',import.meta.url),'utf8');
 assert.match(styles,/\.invoice-sample \.sample-bottom \{ display:flex; flex-direction:column; \}/);
 assert.match(styles,/\.sample-payment-terms \{ width:100%; min-width:0; \}/);
});
test('quotation list refreshes every 30 seconds and immediately when the app becomes visible',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/QuotationManagement.jsx',import.meta.url),'utf8');
 assert.match(source,/if\(screen!=='list'\)return undefined;/);
 assert.match(source,/document\.visibilityState==='hidden'\|\|locked\.current\|\|refreshingQuotes\.current/);
 assert.match(source,/window\.setInterval\(refreshQuotes,30000\)/);
 assert.match(source,/window\.clearInterval\(interval\)/);
 assert.match(source,/window\.addEventListener\('focus',refreshWhenVisible\)/);
 assert.match(source,/document\.addEventListener\('visibilitychange',refreshWhenVisible\)/);
 assert.match(source,/window\.removeEventListener\('focus',refreshWhenVisible\)/);
 assert.match(source,/document\.removeEventListener\('visibilitychange',refreshWhenVisible\)/);
 assert.match(source,/setQuotes\(refreshed\.map\(normalizeQuotation\)\)/);
});
test('quotation print uses compact A4 styling to fit a single page',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/styles/quotations.css',import.meta.url),'utf8');
 assert.match(source,/@page \{ size: A4 portrait; margin: 4mm; \}/);
 assert.match(source,/body:has\(\.quotation-details-page\) \* \{ visibility: hidden !important; \}/);
 assert.match(source,/body:has\(\.quotation-details-page\) \.quotation-print-sheet,\s*body:has\(\.quotation-details-page\) \.quotation-print-sheet \* \{ visibility: visible !important; \}/);
 assert.doesNotMatch(source,/body:has\(\.quotation-details-page\) \.app-layout-content > :not\(\.quotation-details-page\)/);
 assert.match(source,/\.quotation-details-page > :not\(\.quotation-print-sheet\) \{ display: none !important; \}/);
 assert.match(source,/\.quotation-print-sheet \.invoice-brand-header \{\s*min-height: 20mm;/);
 assert.match(source,/\.quotation-print-sheet \.invoice-items-table th,\s*\.quotation-print-sheet \.invoice-items-table td \{ padding: 1mm;/);
 assert.match(source,/\.quotation-print-sheet \.invoice-sign-box \{ min-height: 0 !important;/);
 assert.match(source,/\.quotation-print-sheet \.invoice-footer-strip \{ margin-top: 1\.5mm;/);
 assert.match(source,/\.quotation-print-sheet \.invoice-signature-controls \{ display: none !important; \}/);
});
test('new form has zero tax and preview contains no editing controls',async()=>{
 const {newQuotation}=await load('../src/pages/Quotations/components/QuotationForm.jsx');assert.equal(newQuotation().items[0].taxRate,0);assert.equal(newQuotation().items[0].taxType,'');
 const {QuotationPreview}=await load('../src/pages/Quotations/components/QuotationPreview.jsx',{'../utils/quotationCalculations':{currency:String}});
 const tree=QuotationPreview({quotation:{...form(),customer:{name:'QA'},totalAmount:100}});
 function controls(n){return typeof n==='object'&&n?['input','select','textarea','button'].includes(n.type)||[n.props?.children].flat(Infinity).some(controls):false;}
 assert.equal(controls(tree),false);assert.match(text(tree),/QA/);
});
test('quotation form retains the existing item controls and table layout',async()=>{
 const formImports={
  '../utils/quotationCalculations':{applyAdditionalDiscounts,applyAdditionalTaxes,currency,lineTotals,quotationTotals},
  '../utils/quotationValidation':{validateQuotation},
  './SearchablePicker':{SearchablePicker:()=>null},
  './ThemedSelect':{ThemedSelect:props=>({type:'ThemedSelect',props})},
  './ThemedDatePicker':{ThemedDatePicker:()=>null},
  '../../../context/FormDraftContext':{useFormDraft:()=>({clear:()=>{}}),useDraftState:(_key,_slot,initial)=>[typeof initial==='function'?initial():initial,()=>{}]},
  '@mui/material':{ListItemIcon:'ListItemIcon',Menu:'Menu',MenuItem:'MenuItem'},
 };
 const {QuotationForm}=await load('../src/pages/Quotations/components/QuotationForm.jsx',formImports);
 const products=[
  {id:2,name:'Product',taxCategory:'GST',taxRate:18,discountAllowed:true,discountPercentage:5},
  {id:3,name:'Apple Macbook',code:'PR-1'},
  {id:4,name:'Dell Laptop',code:'PR-2'},
 ];
 const tree=QuotationForm({products});
 const html=text(tree);
 assert.match(html,/Discount \(%\)/);
 const source=await readFile(new URL('../src/pages/Quotations/components/QuotationForm.jsx',import.meta.url),'utf8');
 assert.match(source,/<strong>Actions<\/strong><button type="button" className="quote-items-actions-trigger ibms-row-actions-trigger" aria-label="Items actions"/);
 for(const action of ['Add tax','Add discount','Add charge'])assert.ok(source.includes(action));
 assert.match(source,/<button type="button" className="quote-btn primary quote-add-item-button" onClick={handleAddItem}><Add \/> Add item<\/button>/);
 assert.doesNotMatch(source,/<button type="button" role="menuitem" onClick={handleAddItem}><Add \/> Add item<\/button>/);
 assert.match(source,/className="quote-items-actions-menu ibms-row-actions-menu" role="menu"/);
 assert.match(source,/<SearchablePicker className="quote-product-picker" ariaLabel="Product or service"/);
 assert.match(source,/placeholder="Select product"/);
 assert.doesNotMatch(source,/placeholder="Search product or code"/);
 assert.match(source,/<td className="quote-item-discount"><input aria-label="Product discount"[^>]*readOnly value=\{itemDiscountLabel\(item\)\} \/><\/td>/);
 assert.match(source,/discountAllowed = product\.discountAllowed === true \|\| product\.DiscountAllowed === true/);
 assert.match(source,/discountRate,\s*discountAmount: 0,\s*discountAllowed: discountAllowed && discountRate > 0/);
 assert.match(source,/if \(!product\) return patchItem\(index, \{ productId, quantity: productId \? 1 : 0 \}\)/);
 assert.match(source,/quantity: 1,\s*unitPrice: product\.price/);
 assert.match(source,/<td><input className="quote-item-tax" aria-label="Product tax"[^>]*readOnly value=\{itemTaxLabel\(item\)\} \/><\/td>/);
 const inputs=[];
 const selects=[];
 const pickers=[];
 const visit=node=>{if(!node||typeof node!=='object')return;if(node.type==='input')inputs.push(node.props);if(node.type?.name==='ThemedSelect')selects.push(node.props);if(node.type?.name==='SearchablePicker')pickers.push(node.props);[node.props?.children].flat(Infinity).forEach(visit);};
 visit(tree);
 for(const label of ['Product description','Unit price','Product discount','Product tax'])assert.equal(inputs.find(input=>input['aria-label']===label)?.value,'');
 const picker=pickers.find(props=>props.ariaLabel==='Product or service');
 assert.equal(picker.placeholder,'Select product');
 assert.equal(picker.showDropdownIcon,true);
 assert.deepEqual(picker.items.map(picker.getLabel).sort(),['Apple Macbook (PR-1)','Dell Laptop (PR-2)','Product']);
 assert.ok(picker.getSearchText(products[0]).includes('Product'));
 const pickerSource=await readFile(new URL('../src/pages/Quotations/components/SearchablePicker.jsx',import.meta.url),'utf8');
 assert.match(pickerSource,/return labelA.localeCompare\(labelB\)/);
});
test('quotation tax type dropdown can add an additional tax row',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/components/QuotationForm.jsx',import.meta.url),'utf8');
 assert.match(source,/const rowTaxOptions = \[\.\.\.taxTypeOptions, \{ id: addTaxOption, name: '\+ Add tax' \}\]/);
 assert.match(source,/onChange=\{taxType => taxType === addTaxOption \? addTax\(\) : updateTaxRow\(row\.id, \{ taxType \}\)\}/);
 assert.match(source,/row\.taxType === 'CGST' \|\| row\.taxType === 'SGST' \? splitTaxRates : standardTaxRates/);
 assert.match(source,/className="quote-charge-tax-rate-picker" label="Tax rate"/);
 assert.match(source,/label: 'Customize tax'/);
 assert.match(source,/row\.customTax \? <input className="quote-charge-tax-custom-rate" aria-label="Custom tax rate" type="number" min="0" max="100" step="0\.01"/);
 assert.match(source,/taxRate => taxRate === customRateOption \? updateTaxRow\(row\.id, \{ customTax: true, taxRate: '' \}\)/);
 assert.match(source,/if \(data\.taxType !== undefined\) \{\s*next\.taxRate = data\.taxType === row\.taxType \? row\.taxRate : '';\s*next\.customTax = false;/);
 assert.match(source,/const itemTaxLabel = item => \{\s*if \(!item\.productId\) return '';\s*const baseTax = `\$\{item\.taxType \|\| 'GST'\} \$\{Number\(item\.taxRate\) \|\| 0\}%`;\s*const additionalTaxes = taxRows\s*\.filter\(tax => String\(tax\.itemId\) === String\(item\.id\) && tax\.taxType && tax\.taxRate !== ''\)\s*\.map\(tax => `\$\{tax\.taxType\} \$\{Number\(tax\.taxRate\) \|\| 0\}%`\);\s*return \[baseTax, \.\.\.additionalTaxes\]\.join\(' \+ '\);\s*\}/);
 const taxCell=source.match(/<td><input className="quote-item-tax" aria-label="Product tax"[^]*?<\/td>/)?.[0];
 assert.ok(taxCell);
 assert.match(taxCell,/value=\{itemTaxLabel\(item\)\}/);
 assert.doesNotMatch(taxCell,/<ThemedSelect/);
});
test('searchable quotation dropdowns render above clipped containers and stay within the viewport',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/components/SearchablePicker.jsx',import.meta.url),'utf8');
 assert.match(source,/import \{ createPortal \} from 'react-dom'/);
 assert.match(source,/return dropdownPosition\(anchor\.getBoundingClientRect\(\)/);
 assert.match(source,/className="quote-picker-menu" role="listbox" style=\{\{ position: 'fixed', \.\.\.position \}\}/);
});
test('themed quotation dropdown options use compact text without individual borders',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/styles/quotations.css',import.meta.url),'utf8');
 assert.match(source,/.quote-items-table input,\.quote-item-select \.quote-themed-select-trigger\{box-sizing:border-box;height:38px;min-height:38px;padding:7px 10px\}/);
 assert.match(source,/.quote-items-table td\.quote-item-discount>input\{box-sizing:border-box;width:min\(100%,130px\);height:38px;min-height:38px;padding:7px 10px\}/);
 assert.match(source,/.quote-items-table td>\.quote-item-tax\{width:min\(100%,120px\)\}/);
 assert.match(source,/.quote-items-table td:nth-child\(6\)\{display:table-cell;min-width:132px\}/);
 assert.match(source,/.quote-item-select \.quote-themed-select-trigger\{font-size:\.74rem\}/);
 assert.match(source,/.quote-item-select \.quote-themed-select-trigger>span:first-child\{min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap\}/);
 assert.match(source,/.quote-items-table th:nth-child\(6\),\.quote-items-table td:nth-child\(6\)\{width:10%;min-width:100px\}/);
 assert.match(source,/.quote-items-table th:nth-child\(5\),\.quote-items-table td:nth-child\(5\)\{width:10%\}/);
 assert.doesNotMatch(source,/quote-tax-charges-layout/);
 assert.match(source,/.quote-themed-select-menu button\{min-height:28px;margin:0;padding:5px 8px;border:0;[^}]*font-size:\.72rem/);
 assert.match(source,/.quote-themed-select-menu button\.selected\{background:#f8eee8;color:var\(--primary\)\}/);
 const form=await readFile(new URL('../src/pages/Quotations/components/QuotationForm.jsx',import.meta.url),'utf8');
 assert.match(form,/<h2>Additional charges<\/h2>/);
 assert.match(form,/<Add \/> Add charge/);
 assert.match(source, /\.quotation-form-page \.quote-items-actions > \.quote-add-item-button \{ height: 28px; min-height: 28px; padding: 3px 7px; gap: 4px; font-size: \.72rem; \}/);
});

test('Save Draft stays disabled for incomplete quotations and guards direct submission',async()=>{
 let seeded;
 const saved=[];
 const imports={
  '../utils/quotationCalculations':{applyAdditionalDiscounts,applyAdditionalTaxes,currency,lineTotals,quotationTotals},
  '../utils/quotationValidation':{validateQuotation},
  '../../../context/FormDraftContext':{
   useFormDraft:()=>({clear:()=>{}}),
   useDraftState:(_key,slot,initial)=>[slot==='form' ? seeded : typeof initial==='function'?initial():initial,()=>{}],
  },
 };
 const {QuotationForm,newQuotation}=await load('../src/pages/Quotations/components/QuotationForm.jsx',imports);
 const find=(node,predicate)=>{
  if(!node || typeof node!=='object')return undefined;
  if(predicate(node))return node;
  return [node.props?.children].flat(Infinity).map(child=>find(child,predicate)).find(Boolean);
 };
 const render=()=>QuotationForm({initial:seeded,onSave:value=>saved.push(value)});
 for(const value of [newQuotation(),{...newQuotation(),notes:'Entered notes'},
  {...newQuotation(),customerId:'1'}, {...form(),customerId:''}, {...form(),items:[]},
  {...form(),validUntil:'2026-09-27'}, {...form(),items:[{...form().items[0],quantity:-1}]}]){
  seeded=value;
  const save=find(render(),n=>n.type==='button' && text(n).trim()==='Save Draft');
  assert.ok(save);
  assert.equal(save.props.disabled,true);
  save.props.onClick();
  assert.equal(saved.length,0);
 }
 seeded=form();
 let save=find(render(),n=>n.type==='button' && text(n).trim()==='Save Draft');
 assert.equal(save.props.disabled,false);
 save.props.onClick();
 assert.equal(saved.length,1);
 assert.equal(saved[0].customerId,'1');
 seeded={...form(),items:[...form().items,{productId:'',quantity:0,unitPrice:0,taxRate:0}]};
 save=find(render(),n=>n.type==='button' && text(n).trim()==='Save Draft');
 assert.equal(save.props.disabled,true);
 seeded=form();
 const readonly=QuotationForm({initial:seeded,readOnly:true,onSave:value=>saved.push(value)});
 assert.equal(find(readonly,n=>n.type==='button' && text(n).trim()==='Save Draft'),undefined);
});

test('Item actions require a selected product, while Add item stays available',async()=>{
 let seeded;
 const imports={
  '../utils/quotationCalculations':{applyAdditionalDiscounts,applyAdditionalTaxes,currency,lineTotals,quotationTotals},
  '../utils/quotationValidation':{validateQuotation},
  '../../../context/FormDraftContext':{
   useFormDraft:()=>({clear:()=>{}}),
   useDraftState:(_key,slot,initial)=>[slot==='form'?seeded:typeof initial==='function'?initial():initial,()=>{}],
  },
 };
 const {QuotationForm,newQuotation}=await load('../src/pages/Quotations/components/QuotationForm.jsx',imports);
 const nodes=n=>!n||typeof n!=='object'?[]:[n,...[n.props?.children].flat(Infinity).flatMap(nodes)];
 for(const initial of [newQuotation(),{...newQuotation(),items:[]},{...newQuotation(),items:[{...form().items[0],productId:' '}]}]){
  seeded=initial;
  const tree=nodes(QuotationForm({initial:seeded,onSave:()=>{}}));
  assert.equal(tree.find(n=>n.props?.['aria-label']==='Items actions').props.disabled,true);
  const add=tree.find(n=>n.type==='button'&&text(n).trim()==='Add item');
  assert.ok(add); assert.ok(!add.props.disabled);
  assert.match(text(tree[0]),/Select a product or service to enable/);
  assert.equal(tree.some(n=>n.props?.role==='menu'),false);
 }
 seeded=form();
 const tree=nodes(QuotationForm({initial:seeded,onSave:()=>{}}));
 assert.equal(tree.find(n=>n.props?.['aria-label']==='Items actions').props.disabled,false);
 const readonly=nodes(QuotationForm({initial:seeded,readOnly:true}));
 assert.equal(readonly.some(n=>n.props?.['aria-label']==='Items actions'),false);
});

test('QuotationForm displays auto-filled read-only HSN/SAC column from selected product',async()=>{
 const imports={
  '../utils/quotationCalculations':{applyAdditionalDiscounts,applyAdditionalTaxes,currency,lineTotals,quotationTotals},
  '../utils/quotationValidation':{validateQuotation},
  './SearchablePicker':{SearchablePicker:()=>null},
  './ThemedSelect':{ThemedSelect:props=>({type:'ThemedSelect',props})},
  './ThemedDatePicker':{ThemedDatePicker:()=>null},
  '../../../context/FormDraftContext':{useFormDraft:()=>({clear:()=>{}}),useDraftState:(_key,_slot,initial)=>[typeof initial==='function'?initial():initial,()=>{}]},
 };
 const {QuotationForm}=await load('../src/pages/Quotations/components/QuotationForm.jsx',imports);
 const collect=(node,pred,acc=[])=>{if(!node||typeof node!=='object')return acc;if(pred(node))acc.push(node);[node.props?.children].flat(Infinity).forEach(c=>collect(c,pred,acc));return acc;};
 const products=[
  {id:'2',name:'Laptop',hsnSac:'84713010',price:50000,taxCategory:'GST',taxRate:18},
  {id:'3',name:'Support',hsnSac:'',price:1000,taxCategory:'GST',taxRate:18},
 ];

 const emptyTree=QuotationForm({products});
 assert.match(text(emptyTree),/HSN\/SAC/);
 const emptyHsnInput=collect(emptyTree,n=>n.type==='input'&&n.props?.['aria-label']==='HSN/SAC')[0];
 assert.ok(emptyHsnInput);
 assert.equal(emptyHsnInput.props.readOnly,true);
 assert.equal(emptyHsnInput.props.value,'');
 assert.equal(emptyHsnInput.props.placeholder,'Auto-filled');

 const populatedTree=QuotationForm({
  products,
  initial:{
   ...form(),
   items:[
    {id:'1',productId:'2',description:'Laptop',quantity:1,unitPrice:50000,discountType:'percentage',discountRate:0,taxRate:18,hsnSac:'84713010'},
    {id:'2',productId:'3',description:'Support',quantity:1,unitPrice:1000,discountType:'percentage',discountRate:0,taxRate:18,hsnSac:''},
   ],
  },
 });
 const hsnInputs=collect(populatedTree,n=>n.type==='input'&&n.props?.['aria-label']==='HSN/SAC');
 assert.equal(hsnInputs[0].props.value,'84713010');
 assert.equal(hsnInputs[1].props.value,'');
 assert.equal(hsnInputs[1].props.placeholder,'N/A');
});
test('quotation preview company info header aligns contact rows cleanly without overlapping diagonal stripe',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/styles/quotations.css',import.meta.url),'utf8');
 assert.doesNotMatch(source,/112deg/);
 assert.match(source,/\.invoice-design-sheet,\s*\.invoice-design-sheet \* \{\s*box-sizing: border-box;\s*\}/);
 assert.match(source,/\.invoice-brand-block \{ width: 41%; flex: 0 0 41%; gap: 12px; \}/);
 assert.match(source,/\.invoice-brand-contact \{\s*width: 47%;\s*flex: 0 0 47%;\s*min-width: 0;\s*margin-left: auto;[\s\S]*?padding: 2px 0 2px 32px;\s*box-sizing: border-box;/);
 assert.match(source,/\.invoice-contact-row \{\s*display: grid;\s*grid-template-columns: 16px minmax\(0, 1fr\);\s*align-items: start;\s*column-gap: 8px;/);
 assert.match(source,/\.invoice-contact-symbol \{\s*width: 16px;\s*height: 17px;/);
 assert.match(source,/\.invoice-contact-text \{\s*min-width: 0;\s*overflow-wrap: anywhere;\s*word-break: normal;/);
 assert.match(source,/\.invoice-design-sheet \.invoice-brand-header \{\s*background: linear-gradient\(108deg, #fff 0 44\.5%, var\(--quotation-orange\) 44\.5% 48%, var\(--quotation-sample\) 48% 100%\);/);
 assert.match(source,/@media \(max-width: 760px\) \{[\s\S]*?\.invoice-brand-block \{ width: 100%; flex: none; \}[\s\S]*?\.invoice-brand-contact \{ width: 100%; flex: none; margin-left: 0; padding: 4px 0 0; \}/);
 assert.match(source,/\.quotation-print-sheet \.invoice-contact-row \{ display: grid !important; grid-template-columns: 3mm minmax\(0, 1fr\) !important; column-gap: 1\.5mm !important; align-items: start !important; \}/);
});

test('quotation discount validation enforces invoice-level setting and charge bounds apply min and max limits',async()=>{
 const {validateQuotationDiscounts}=await load('../src/pages/Quotations/utils/quotationDiscount.js',{'../../Settings/services/phase5Api':{phase5Api:{getDiscountConfiguration:async()=>({status:'Active',allowLineLevel:true,allowInvoiceLevel:false}),validateMaximumDiscount:async()=>({isValid:true})}}});
 await assert.rejects(validateQuotationDiscounts(form().items,{type:'fixed',value:15}),/Invoice-level discounts are not enabled/);

 const {quotationChargeSelection}=await load('../src/pages/Quotations/components/QuotationForm.jsx');
 const configs=[
  {id:21,name:'Handling',code:'HANDLING',value:10,calculationType:'Percentage',minInvoiceAmount:500,maxChargeAmount:40},
 ];
 const selected=quotationChargeSelection(configs,'21');
 assert.equal(selected.minInvoiceAmount,500);
 assert.equal(selected.maxChargeAmount,40);

 const smallTotals=quotationTotals([{id:'i1',quantity:1,unitPrice:200}],undefined,[selected]);
 assert.equal(smallTotals.chargesAmount,0);
 const cappedTotals=quotationTotals([{id:'i1',quantity:1,unitPrice:1000}],undefined,[selected]);
 assert.equal(cappedTotals.chargesAmount,40);

 const mgmtSource=await readFile(new URL('../src/pages/Quotations/QuotationManagement.jsx',import.meta.url),'utf8');
 assert.match(mgmtSource,/await validateQuotationDiscounts\(q\.items,\s*q\.invoiceDiscount\)/);
});

test('saved quotation edits preserve product discount percentage and restore extra discounts instead of showing N/A',async()=>{
 const savedPct=normalizeQuotation({
  id:5,customerId:2,subtotal:1000,discountAmount:100,taxAmount:162,totalAmount:1062,
  items:[{id:11,productId:7,description:'Mouse',quantity:1,unitPrice:1000,discountType:'Percentage',discountRate:10,discountAmount:100,taxType:'GST',taxRate:18,totalAmount:1062}],
 });
 assert.equal(savedPct.items[0].discountAllowed,true);

 const savedCombined=normalizeQuotation({
  id:6,customerId:2,subtotal:1000,discountAmount:150,taxAmount:153,totalAmount:1003,
  items:[{id:12,productId:7,description:'Mouse',quantity:1,unitPrice:1000,discountType:'Fixed',discountRate:150,discountAmount:150,taxType:'GST',taxRate:18,totalAmount:1003}],
 });
 assert.equal(savedCombined.items[0].discountAllowed,true);

 const formImports={
  '../utils/quotationCalculations':{applyAdditionalDiscounts,applyAdditionalTaxes,currency,lineTotals,quotationTotals},
  '../utils/quotationValidation':{validateQuotation},
  './SearchablePicker':{SearchablePicker:()=>null},
  './ThemedSelect':{ThemedSelect:props=>({type:'ThemedSelect',props})},
  './ThemedDatePicker':{ThemedDatePicker:()=>null},
  '../../../context/FormDraftContext':{useFormDraft:()=>({clear:()=>{}}),useDraftState:(_key,_slot,initial)=>[typeof initial==='function'?initial():initial,()=>{}]},
  '@mui/material':{ListItemIcon:'ListItemIcon',Menu:'Menu',MenuItem:'MenuItem'},
 };
 const {QuotationForm,buildInitialQuotationDraft}=await load('../src/pages/Quotations/components/QuotationForm.jsx',formImports);
 const products=[{id:'7',name:'Mouse',price:1000,taxCategory:'GST',taxRate:18,discountAllowed:true,discountPercentage:10}];

 const pctTree=QuotationForm({initial:savedPct,products});
 const pctInputs=[];
 const collectInputs=node=>{if(!node||typeof node!=='object')return;if(node.type==='input')pctInputs.push(node.props);[node.props?.children].flat(Infinity).forEach(collectInputs);};
 collectInputs(pctTree);
 assert.equal(pctInputs.find(input=>input['aria-label']==='Product discount')?.value,'10%');

 const draftCombined=buildInitialQuotationDraft(savedCombined,products);
 assert.equal(draftCombined.form.items[0].discountType,'percentage');
 assert.equal(draftCombined.form.items[0].discountRate,10);
 assert.equal(draftCombined.form.items[0].discountAllowed,true);
 assert.equal(draftCombined.extraDiscounts.length,1);
 assert.equal(draftCombined.extraDiscounts[0].discountType,'fixed');
 assert.equal(draftCombined.extraDiscounts[0].discountValue,'50');

 const combinedTree=QuotationForm({initial:savedCombined,products});
 const combinedInputs=[];
 (function walk(node){if(!node||typeof node!=='object')return;if(node.type==='input')combinedInputs.push(node.props);[node.props?.children].flat(Infinity).forEach(walk);})(combinedTree);
 assert.equal(combinedInputs.find(input=>input['aria-label']==='Product discount')?.value,'10%');
 assert.equal(combinedInputs.find(input=>input['aria-label']==='Discount amount')?.value,'50');
 assert.match(text(combinedTree),/₹150\.00/);
});

test('QuotationForm populates tax rate options from configuredTaxes for matching taxType',async()=>{
 const nodes=[];
 const imports={
  '../../../context/FormDraftContext':{
   useFormDraft:()=>({clear:()=>{}}),
   useDraftState:(_key,field,init)=>{
    if(field==='form')return[{customerId:'',quotationDate:'2026-12-01',validUntil:'2026-12-31',reference:'',items:[{id:'line-1',productId:'1',quantity:1,unitPrice:100,taxType:'GST',taxRate:5}],invoiceDiscount:{type:'percentage',value:0},charges:[],notes:'',termsAndConditions:''},()=>{}];
    if(field==='taxRows')return[[{id:'tx-1',itemId:'line-1',taxType:'CGST',taxRate:'',customTax:false}],()=>{}];
    return[typeof init==='function'?init():init,()=>{}];
   },
  },
  '../../../hooks/useExclusiveDropdown':{useExclusiveDropdown:()=>{}},
  '@mui/icons-material/Add':{default:'Add'},
  '@mui/icons-material/ArrowBack':{default:'ArrowBack'},
  '@mui/icons-material/DeleteOutline':{default:'DeleteOutline'},
  '@mui/icons-material/MoreVert':{default:'MoreVert'},
  '../utils/quotationCalculations':{applyAdditionalDiscounts:x=>x,applyAdditionalTaxes:x=>x,currency:String,lineTotals:()=>({total:0}),quotationTotals:()=>({subtotal:0,discountAmount:0,taxableAmount:0,taxAmount:0,chargesAmount:0,totalAmount:0})},
  '../utils/quotationValidation':{validateQuotation:()=>({})},
  './SearchablePicker':{SearchablePicker:props=>({type:'SearchablePicker',props})},
  './ThemedSelect':{ThemedSelect:props=>({type:'ThemedSelect',props})},
  './ThemedDatePicker':{ThemedDatePicker:()=>null},
 };
 const {QuotationForm}=await load('../src/pages/Quotations/components/QuotationForm.jsx',imports);
 const configuredTaxes=[
  {type:'GST',rate:0},{type:'GST',rate:40},
  {type:'CGST',rate:2.5},{type:'CGST',rate:9},{type:'CGST',rate:20},
 ];
 const tree=QuotationForm({configuredTaxes});
 const walk=n=>{if(!n||typeof n!=='object')return;if(n.props?.label==='Tax rate'&&n.props?.options)nodes.push(n.props.options);[n.props?.children].flat(Infinity).forEach(walk);};
 walk(tree);
 assert.equal(nodes.length,1);
 assert.equal(JSON.stringify(nodes[0].map(o=>o.label)),JSON.stringify(['Select rate','2.5%','9%','20%','Customize tax']));
});

test('quotationDiscountSelection applies configured percentage and capped fixed discount rules',async()=>{
 const {quotationDiscountSelection}=await load('../src/pages/Quotations/components/QuotationForm.jsx');
 const rules=[
  {id:7,name:'FESTIVAL OFFER',type:'Percentage',value:10,status:'Active'},
  {id:9,name:'Mega Cap',type:'FixedAmount',value:5000,maxDiscountAmount:210,status:'Active'},
 ];
 assert.equal(JSON.stringify(quotationDiscountSelection(rules,'7')),JSON.stringify({rulePreset:'7',configuredDiscountRuleId:7,discountType:'percentage',discountValue:'10'}));
 assert.equal(JSON.stringify(quotationDiscountSelection(rules,'9')),JSON.stringify({rulePreset:'9',configuredDiscountRuleId:9,discountType:'fixed',discountValue:'210'}));
 assert.equal(JSON.stringify(quotationDiscountSelection(rules,'custom')),JSON.stringify({rulePreset:'custom',configuredDiscountRuleId:undefined}));
});

test('QuotationForm omits static customer help line and clears Quotation Currency when customer is deselected',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/components/QuotationForm.jsx',import.meta.url),'utf8');
 const {code}=await transform(source,{loader:'jsx',format:'cjs'});
 let draftState;
 let calls=0;
 const states=[];
 const setters=[];
 const react={
  createElement:(type,props,...children)=>({type,props:{...props,children}}),
  useState:initial=>{const idx=calls++;if(!(idx in states))states[idx]=typeof initial==='function'?initial():initial;const set=v=>{states[idx]=typeof v==='function'?v(states[idx]):v;};setters[idx]=set;return[states[idx],set];},
  useMemo:factory=>factory(),
  useEffect:()=>{},
  useRef:initial=>({current:initial}),
 };
 const module={exports:{}};
 const imports={
  react,
  '../../../context/FormDraftContext':{
   useFormDraft:()=>({clear:()=>{}}),
   useDraftState:(_key,slot,initial)=>{
    if(slot==='form'){
     if(draftState===undefined)draftState=typeof initial==='function'?initial():initial;
     return[draftState,v=>{draftState=typeof v==='function'?v(draftState):v;}];
    }
    return[typeof initial==='function'?initial():initial,()=>{}];
   },
  },
  '../../../hooks/useExclusiveDropdown':{useExclusiveDropdown:()=>{}},
  '@mui/icons-material/Add':{default:'Add'},
  '@mui/icons-material/ArrowBack':{default:'ArrowBack'},
  '@mui/icons-material/DeleteOutline':{default:'DeleteOutline'},
  '@mui/icons-material/MoreVert':{default:'MoreVert'},
  '../utils/quotationCalculations':{applyAdditionalDiscounts:x=>x,applyAdditionalTaxes:x=>x,convertMoneyValue:v=>v,currency:String,currencySymbol:()=>'₹',lineTotals:()=>({total:0}),quotationTotals:()=>({subtotal:0,discountAmount:0,taxableAmount:0,taxAmount:0,chargesAmount:0,totalAmount:0})},
  '../../../services/currencyService':{currencyService:{getCompanySettings:async()=>({baseCurrencyCode:'INR'}),getCustomerCurrency:async()=>({preferredCurrencyCode:'USD',companyBaseCurrencyCode:'INR',currentExchangeRate:0.010774})}},
  '../../../utils/currencies':{CURRENCY_OPTIONS:[{value:'INR',label:'INR (₹)',searchText:'INR'},{value:'USD',label:'USD ($)',searchText:'USD'}]},
  '../utils/quotationValidation':{validateQuotation:()=>({})},
  './SearchablePicker':{SearchablePicker:props=>({type:'SearchablePicker',props})},
  './ThemedSelect':{ThemedSelect:props=>({type:'ThemedSelect',props})},
  './ThemedDatePicker':{ThemedDatePicker:()=>null},
 };
 vm.runInNewContext(code,{module,exports:module.exports,React:react,require:id=>imports[id]||new Proxy({},{get:(_,key)=>key})});
 const {QuotationForm}=module.exports;
 const customers=[{id:'26',name:'Andrew Flintoff',code:'CUST-026',currency:'USD'}];
 const renderForm=()=>{calls=0;return QuotationForm({customers,initial:{customerId:'26',currencyCode:'USD',customer:customers[0]}});};
 let tree=renderForm();
 assert.doesNotMatch(text(tree),/Required\. Select a customer from the search results\./);
 const pickers=[];
 const findPickers=n=>{if(!n||typeof n!=='object')return;if(n.props?.ariaLabel)pickers.push(n.props);[n.props?.children].flat(Infinity).forEach(findPickers);};
 findPickers(tree);
 const custPicker=pickers.find(p=>p.ariaLabel==='Customer');
 const currPicker=pickers.find(p=>p.ariaLabel==='Quotation Currency');
 assert.equal(custPicker.value,'26');
 assert.equal(currPicker.value,'USD');

 await custPicker.onChange('');
 assert.equal(draftState.customerId,'');
 assert.equal(draftState.currencyCode,'');

 pickers.length=0;
 tree=renderForm();
 findPickers(tree);
 assert.equal(pickers.find(p=>p.ariaLabel==='Quotation Currency').value,'');
});

test('QuotationForm displays available service billing plans, fetches plan price, supports Custom days/price, and serializes plan details',async()=>{
 const source=await readFile(new URL('../src/pages/Quotations/components/QuotationForm.jsx',import.meta.url),'utf8');
 const {code}=await transform(source,{loader:'jsx',format:'cjs'});
 let draftState;
 let calls=0;
 const states=[];
 const react={
  createElement:(type,props,...children)=>({type,props:{...props,children}}),
  useState:initial=>{const idx=calls++;if(!(idx in states))states[idx]=typeof initial==='function'?initial():initial;return[states[idx],v=>{states[idx]=typeof v==='function'?v(states[idx]):v;}];},
  useMemo:factory=>factory(),
  useEffect:()=>{},
  useRef:initial=>({current:initial}),
 };
 const module={exports:{}};
 const imports={
  react,
  '../../../context/FormDraftContext':{
   useFormDraft:()=>({clear:()=>{}}),
   useDraftState:(_key,slot,initial)=>{
    if(slot==='form'){
     if(draftState===undefined)draftState=typeof initial==='function'?initial():initial;
     return[draftState,v=>{draftState=typeof v==='function'?v(draftState):v;}];
    }
    return[typeof initial==='function'?initial():initial,()=>{}];
   },
  },
  '../../../hooks/useExclusiveDropdown':{useExclusiveDropdown:()=>{}},
  '@mui/icons-material/Add':{default:'Add'},
  '@mui/icons-material/ArrowBack':{default:'ArrowBack'},
  '@mui/icons-material/DeleteOutline':{default:'DeleteOutline'},
  '@mui/icons-material/MoreVert':{default:'MoreVert'},
  '../utils/quotationCalculations':{applyAdditionalDiscounts:x=>x,applyAdditionalTaxes:x=>x,convertMoneyValue:v=>v,currency:v=>`₹${Number(v||0).toFixed(2)}`,currencySymbol:()=>'₹',lineTotals:item=>({total:(Number(item.quantity||0)*Number(item.unitPrice||0))}),quotationTotals},
  '../../../services/currencyService':{currencyService:{getCompanySettings:async()=>({baseCurrencyCode:'INR'})}},
  '../../../utils/currencies':{CURRENCY_OPTIONS:[{value:'INR',label:'INR (₹)',searchText:'INR'}]},
  '../utils/quotationValidation':{validateQuotation},
  './SearchablePicker':{SearchablePicker:props=>({type:'SearchablePicker',props})},
  './ThemedSelect':{ThemedSelect:props=>({type:'ThemedSelect',props})},
  './ThemedDatePicker':{ThemedDatePicker:()=>null},
 };
 vm.runInNewContext(code,{module,exports:module.exports,React:react,require:id=>imports[id]||new Proxy({},{get:(_,key)=>key})});
 const {QuotationForm}=module.exports;
 const products=[
  {
   id:'55',name:'Managed Hosting',description:'Managed Cloud Hosting',code:'SRV-55',type:'Service',price:500,taxCategory:'GST',taxRate:18,
   pricingPlans:[
    {id:101,billingCycle:'Weekly',price:500,currencyCode:'INR',status:'Active'},
    {id:102,billingCycle:'Monthly',price:1800,currencyCode:'INR',status:'Active'},
    {id:103,billingCycle:'Quarterly',price:0,currencyCode:'INR',status:'Inactive'},
    {id:104,billingCycle:'Yearly',price:18000,currencyCode:'INR',status:'Active'},
   ],
  },
 ];
 const renderForm=()=>{calls=0;return QuotationForm({customers:[{id:'1',name:'Acme',code:'C-1'}],products,initial:{customerId:'1',currencyCode:'INR'}});};
 const findByAttr=(node,attr,val)=>{const hits=[];const walk=n=>{if(!n||typeof n!=='object')return;if(n.props?.[attr]===val)hits.push(n);[n.props?.children].flat(Infinity).forEach(walk);};walk(node);return hits;};

 let tree=renderForm();
 const prodPicker=findByAttr(tree,'ariaLabel','Product or service')[0].props;
 prodPicker.onChange('55');
 assert.equal(draftState.items[0].billingCycle,'Weekly');
 assert.equal(draftState.items[0].servicePlanId,101);
 assert.equal(draftState.items[0].unitPrice,500);

 tree=renderForm();
 const planSelect=findByAttr(tree,'aria-label','Billing plan for item 1')[0];
 const optionValues=planSelect.props.children.flat(Infinity).filter(Boolean).map(o=>o.props.value);
 assert.deepEqual(optionValues,['Weekly','Monthly','Yearly','Custom']);

 // Switch to Yearly
 planSelect.props.onChange({target:{value:'Yearly'}});
 assert.equal(draftState.items[0].billingCycle,'Yearly');
 assert.equal(draftState.items[0].servicePlanId,104);
 assert.equal(draftState.items[0].unitPrice,18000);

 // Switch to quotation-only Custom and set 45 days + custom price 7500
 planSelect.props.onChange({target:{value:'Custom'}});
 assert.equal(draftState.items[0].billingCycle,'Custom');
 assert.equal(draftState.items[0].servicePlanId,null);
 tree=renderForm();
 const daysInput=findByAttr(tree,'aria-label','Custom duration in days for item 1')[0];
 const priceInput=findByAttr(tree,'aria-label','Custom price for item 1')[0];
 daysInput.props.onChange({target:{value:'45'}});
 priceInput.props.onChange({target:{value:'7500'}});

 const payload=quotationPayload({...draftState,items:draftState.items});
 assert.equal(payload.items[0].billingCycle,'Custom');
 assert.equal(payload.items[0].customDurationDays,45);
 assert.equal(payload.items[0].unitPrice,7500);
});
