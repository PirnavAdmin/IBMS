import React, { act, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { Simulate } from 'react-dom/test-utils';
import test from 'node:test';
import assert from 'node:assert/strict';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { ProductForm } from '../src/pages/Products/components/ProductForm';
import { CategoryList } from '../src/pages/Products/pages/CategoryList';
import { ProductList } from '../src/pages/Products/ProductList';
import { ProductFilters } from '../src/pages/Products/components/ProductFilters';
import { ProductPagination } from '../src/pages/Products/components/ProductPagination';
import { ProductSelect } from '../src/pages/Products/components/ProductSelect';
import { apiClient } from 'billing-api-client';
import { MemoryRouter } from 'react-router-dom';

const flush = () => act(async () => { await new Promise(resolve => setTimeout(resolve, 40)); });
const input = async (element, value) => { await act(async () => Simulate.change(element, { target: { value } })); await flush(); };
const choose = async text => {
  const option = [...document.querySelectorAll('.ant-select-item-option')].find(item => item.textContent.includes(text));
  assert.ok(option, `Option ${text} is available`);
  await act(async () => option.dispatchEvent(new MouseEvent('click', { bubbles: true })));
  await flush();
};

test('Category and Status keep All selections visible after dismissal and reset', async () => {
  function Filters() {
    const [params, setParams] = useState({ category: '', status: '' });
    return <ProductFilters search="" onSearch={() => {}} params={params} onChange={patch => setParams(previous => ({ ...previous, ...patch }))} categories={[{ id: 1, name: 'Electronics' }]} onClear={() => {}} />;
  }
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host);
  try {
    await act(async () => root.render(<Filters />)); await flush();
    for (const [label, choice, all] of [['Category', 'Electronics', 'All Categories'], ['Status', 'Active', 'All Status']]) {
      const field = [...host.querySelectorAll('.MuiTextField-root')].find(element => element.querySelector('label')?.textContent === label);
      const open = async () => { await act(async () => Simulate.mouseDown(field.querySelector('[role="combobox"]'), { button: 0 })); await flush(); };
      const select = async text => { await open(); await act(async () => [...document.querySelectorAll('[role="option"]')].find(option => option.textContent === text).click()); await flush(); };
      await open();
      await act(async () => Simulate.keyDown(document.querySelector('[role="listbox"]'), { key: 'Escape' })); await flush();
      assert.equal(field.querySelector('label').getAttribute('data-shrink'), 'true');
      assert.equal(field.querySelector('[role="combobox"]').getAttribute('aria-expanded'), 'false');
      await select(choice);
      assert.equal(field.querySelector('label').getAttribute('data-shrink'), 'true');
      await select(all);
      assert.equal(field.querySelector('[role="combobox"]').textContent.trim(), all);
      assert.equal(field.querySelector('label').getAttribute('data-shrink'), 'true');
    }
  } finally { await act(async () => root.unmount()); host.remove(); }
});

test('Rows per page exposes every size and forwards the selected size', async () => {
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host); const selected = [];
  try {
    await act(async () => root.render(<ProductPagination data={{ pageNumber: 1, pageSize: 50, totalCount: 100, totalPages: 2 }} onPage={() => {}} onPageSize={value => selected.push(value)} />)); await flush();
    const control = host.querySelector('.MuiInputBase-root');
    control.getBoundingClientRect = () => ({ x: 20, y: window.innerHeight - 60, top: window.innerHeight - 60, bottom: window.innerHeight - 20, left: 20, right: 160, width: 140, height: 40 });
    await act(async () => Simulate.mouseDown(control.querySelector('[role="combobox"]'), { button: 0 })); await flush();
    const menu = document.querySelector('.workspace-pagination-menu');
    assert.ok(menu);
    const options = [...document.querySelectorAll('[role="option"]')];
    assert.deepEqual(options.map(option => option.textContent), ['5', '10', '20', '50']);
    await act(async () => options[1].click()); await flush();
    assert.deepEqual(selected, [10]);
  } finally { await act(async () => root.unmount()); host.remove(); }
});

test('Product Type menu sizes to its three options without a forced minimum height', async () => {
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host);
  try {
    await act(async () => root.render(<ProductSelect value="Service" onChange={() => {}} ariaLabel="Product Type" options={[{ value: '', label: 'Select Type' }, { value: 'Product', label: 'Product' }, { value: 'Service', label: 'Service' }]} />)); await flush();
    await act(async () => Simulate.mouseDown(host.querySelector('[role="combobox"]'), { button: 0 })); await flush();
    const menu = document.querySelector('.product-select-menu');
    assert.equal(menu.style.height, 'auto');
    assert.equal(menu.style.minHeight, '0');
    assert.deepEqual([...document.querySelectorAll('[role="option"]')].map(option => option.textContent), ['Select Type', 'Product', 'Service']);
  } finally { await act(async () => root.unmount()); host.remove(); }
});

// Isolated test fixtures exercise controls; no live records are created.
for (const mode of ['create', 'edit']) for (const type of ['Product', 'Service']) {
  test(`${mode} ${type}: editable tax, currency search, and submission use one control per field`, async () => {
    const cache = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity, gcTime: Infinity, retry: false } } });
    cache.setQueryData(['categories', 'list'], [{ id: 1, name: 'Test category', status: 'Active' }]);
    const host = document.createElement('div'); document.body.append(host);
    const root = createRoot(host); const submissions = [];
    const initialValues = { id: 1, name: 'Test product', productCode: 'PRD-1', type, categoryId: 1, unit: 'Piece', price: 100, currency: 'AED', taxCategory: 'GST 7.5%', discountAllowed: false, status: 'Active' };
    try {
      await act(async () => root.render(<QueryClientProvider client={cache}><ProductForm mode={mode} initialValues={initialValues} onSubmit={value => submissions.push(value)} /></QueryClientProvider>));
      await flush();
      let tax = host.querySelector('#productTaxCategory');
      assert.equal(tax.value, 'GST 7.5%');
      assert.equal(host.querySelectorAll('#productTaxCategory').length, 1);
      assert.equal(host.querySelector('#productCustomTax'), null);
      assert.ok(host.querySelector('#productCurrency').closest('.ant-select').textContent.includes('AED'));

      await input(tax, 'Local levy');
      await act(async () => Simulate.submit(host.querySelector('form'))); await flush();
      assert.equal(submissions.at(-1).taxCategory, 'Local levy');
      assert.equal(submissions.at(-1).currency, 'AED');
      assert.ok(!('customTaxPercentage' in submissions.at(-1)));

      await input(tax, 'GST');
      await choose('GST 12%');
      assert.equal(tax.value, 'GST 12%');
      await input(tax, 'Other');
      for (const label of ['Not Applicable','GST 5%','GST 12%','GST 18%','GST 28%','Other / type custom tax']) {
        assert.ok([...document.querySelectorAll('.ant-select-item-option')].some(item=>item.textContent.includes(label)), `Same complete tax list includes ${label}`);
      }
      await choose('Other / type custom tax');
      assert.equal(tax.value, '');
      await input(tax, '6.25');
      await act(async () => Simulate.blur(tax)); await flush();
      assert.equal(tax.value, 'GST 6.25%');

      const currency = host.querySelector('#productCurrency');
      await act(async () => Simulate.focus(currency));
      await input(currency, 'Japan');
      await choose('JPY');
      await act(async () => Simulate.submit(host.querySelector('form'))); await flush();
      assert.equal(submissions.at(-1).currency, 'JPY');
      assert.equal(submissions.at(-1).taxCategory, 'GST 6.25%');
      assert.ok(host.textContent.includes(type === 'Service' ? 'Monthly Price (¥)' : 'Unit Price (¥)'));

      await input(tax, 'GST'); await choose('GST 18%');
      await act(async () => Simulate.submit(host.querySelector('form'))); await flush();
      assert.equal(submissions.at(-1).taxCategory, 'GST 18%');
      assert.ok(!('customTaxPercentage' in submissions.at(-1)));
    } finally {
      await act(async () => root.unmount()); host.remove(); cache.clear();
    }
  });
}


test('Catalog All Categories and All Status independently clear filters and reset pagination', async () => {
  const cache = new QueryClient({ defaultOptions: { queries: { staleTime: 0, gcTime: Infinity, retry: false } } });
  cache.setQueryDefaults(['categories'], { staleTime: Infinity });
  cache.setQueryData(['categories', 'list'], [{ id: 1, name: 'Electronics', status: 'Active' }, { id: 2, name: 'Furniture', status: 'Active' }]);
  cache.setQueryDefaults(['products', 'metadata'], { staleTime: Infinity });
  cache.setQueryData(['products', 'metadata'], { summary: { total: 30, active: 25, inactive: 5, services: 2 } });
  const original = apiClient.get; const calls = [];
  apiClient.get = async (url, { params }) => {
    assert.equal(url, '/api/v1/products'); calls.push({ ...params });
    const categories = params.categoryId ? [Number(params.categoryId)] : [1, 2];
    const statuses = params.status ? [params.status] : ['Active', 'Inactive'];
    return { success: true, data: { items: categories.flatMap(id => statuses.map(status => ({ id: id * 10 + (status === 'Active' ? 1 : 2), name: `${id === 1 ? 'Catalog Electronics Item' : 'Catalog Furniture Item'} ${status}`, productCode: `PRD-${id}-${status}`, categoryId: id, type: 'Product', unit: 'Box', price: 100, currency: 'INR', status }))), totalCount: 30, pageSize: params.pageSize, pageNumber: params.pageNumber } };
  };
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host);
  const filter = label => [...host.querySelectorAll('.product-filters .MuiTextField-root')].find(node => node.querySelector('label')?.textContent === label);
  const selectOption = async (label, text) => {
    await act(async () => Simulate.mouseDown(filter(label).querySelector('[role="combobox"]'), { button: 0 }));
    const option = [...document.querySelectorAll('[role="option"]')].find(node => node.textContent === text); assert.ok(option, text);
    await act(async () => option.dispatchEvent(new MouseEvent('click', { bubbles: true }))); await flush();
  };
  try {
    await act(async () => root.render(<QueryClientProvider client={cache}><MemoryRouter><ProductList /></MemoryRouter></QueryClientProvider>)); await flush();
    assert.equal(filter('Category').querySelector('label').getAttribute('data-shrink'), 'true');
    assert.equal('categoryId' in calls.at(-1), false);
    assert.equal(filter('Status').querySelector('label').getAttribute('data-shrink'), 'true');
    await input(host.querySelector('.product-search input'), 'Catalog');
    await act(async () => { await new Promise(resolve => setTimeout(resolve, 330)); }); await flush();
    await selectOption('Status', 'Active');
    await selectOption('Sort By', 'Price: Low to High');
    await selectOption('Category', 'Electronics');
    assert.equal(calls.at(-1).categoryId, 1);
    assert.match(host.querySelector('.product-table').textContent, /Catalog Electronics Item/);
    assert.doesNotMatch(host.querySelector('.product-table').textContent, /Catalog Furniture Item/);
    await act(async () => host.querySelector('[aria-label="Go to page 2"]').dispatchEvent(new MouseEvent('click', { bubbles: true }))); await flush();
    assert.equal(calls.at(-1).pageNumber, 2);
    await selectOption('Category', 'All Categories');
    assert.equal(filter('Category').querySelector('[role="combobox"]').textContent.trim(), 'All Categories');
    const request = calls.at(-1);
    assert.equal('categoryId' in request, false); assert.equal('category' in request, false);
    assert.equal(request.pageNumber, 1); assert.equal(request.search, 'Catalog');
    assert.equal(request.status, 'Active'); assert.equal(request.sortBy, 'price'); assert.equal(request.sortOrder, 'asc');
    assert.equal(filter('Category').querySelector('label').getAttribute('data-shrink'), 'true');
    assert.match(host.querySelector('.product-table').textContent, /Catalog Electronics Item/);
    assert.match(host.querySelector('.product-table').textContent, /Catalog Furniture Item/);
    await selectOption('Category', 'Furniture'); assert.equal(calls.at(-1).categoryId, 2);
    await selectOption('Category', 'All Categories'); assert.equal('categoryId' in calls.at(-1), false);
    await selectOption('Category', 'Electronics');
    await act(async () => host.querySelector('[aria-label="Go to page 2"]').dispatchEvent(new MouseEvent('click', { bubbles: true }))); await flush();
    assert.equal(calls.at(-1).pageNumber, 2);
    await selectOption('Status', 'All Status');
    assert.equal(calls.at(-1).status, ''); assert.equal(calls.at(-1).pageNumber, 1);
    assert.equal(calls.at(-1).categoryId, 1); assert.equal(calls.at(-1).search, 'Catalog');
    assert.equal(calls.at(-1).sortBy, 'price'); assert.equal(calls.at(-1).sortOrder, 'asc');
    assert.equal(filter('Status').querySelector('label').getAttribute('data-shrink'), 'true');
    assert.match(host.querySelector('.product-table').textContent, /Catalog Electronics Item Active/);
    assert.match(host.querySelector('.product-table').textContent, /Catalog Electronics Item Inactive/);
    await selectOption('Status', 'Inactive'); assert.equal(calls.at(-1).status, 'Inactive');
    assert.doesNotMatch(host.querySelector('.product-table').textContent, /Catalog Electronics Item Active/);
    await selectOption('Status', 'All Status'); assert.equal(calls.at(-1).status, '');
    const clear = [...host.querySelectorAll('button')].find(node => node.textContent === 'Clear Filters');
    await act(async () => clear.dispatchEvent(new MouseEvent('click', { bubbles: true }))); await flush();
    assert.equal(filter('Category').querySelector('label').getAttribute('data-shrink'), 'true');
    assert.equal(filter('Status').querySelector('label').getAttribute('data-shrink'), 'true');
    assert.equal(calls.at(-1).status, ''); assert.equal('categoryId' in calls.at(-1), false);

  } finally { await act(async () => root.unmount()); host.remove(); cache.clear(); apiClient.get = original; }
});


test('Category overflow retains edit routes and both status actions when opened', async () => {
  const cache = new QueryClient({defaultOptions: {queries: {retry: false, staleTime: Infinity, gcTime: 0}}});
  cache.setQueryData(['categories', 'list'], [{id: 1, name: 'Active category', status: 'Active'}, {id: 2, name: 'Inactive category', status: 'Inactive'}]);
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host);
  try {
    await act(async () => root.render(<QueryClientProvider client={cache}><MemoryRouter><CategoryList /></MemoryRouter></QueryClientProvider>)); await flush();
    for (const [name, id, action] of [['Active category', 1, 'Deactivate'], ['Inactive category', 2, 'Activate']]) {
      await act(async () => host.querySelector(`[aria-label="Actions for ${name}"]`).click()); await flush();
      const menu = document.querySelector('[role="menu"]');
      assert.equal(menu.querySelector('a').getAttribute('href'), `/products/categories/${id}/edit`);
      assert.ok([...menu.querySelectorAll('[role="menuitem"]')].some(item => item.textContent.trim() === action));
      await act(async () => Simulate.keyDown(menu, {key: 'Escape'})); await flush();
    }
  } finally { await act(async () => root.unmount()); host.remove(); cache.clear(); }
});

test('ProductForm populates Tax Category options from active configured tax settings', async () => {
  const cache = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity, gcTime: Infinity, retry: false } } });
  cache.setQueryData(['categories', 'list'], [{ id: 1, name: 'Services', status: 'Active' }]);
  cache.setQueryData(['tax-settings'], [
    { id: 110, name: 'GST Nil', code: 'GST000', type: 'GST', rate: 0, priority: 1, status: 'Active' },
    { id: 113, name: 'GST 40%', code: 'GST040', type: 'GST', rate: 40, priority: 4, status: 'Active' },
    { id: 114, name: 'CGST 2.5%', code: 'CGST_2.5', type: 'CGST', rate: 2.5, priority: 5, status: 'Active' },
    { id: 124, name: 'Custom Tax 1%', code: 'CUSTOM_1', type: 'Custom Tax', rate: 1, priority: 15, status: 'Active' },
    { id: 125, name: 'Old Inactive 99%', code: 'OLD_99', type: 'GST', rate: 99, priority: 16, status: 'Inactive' },
  ]);
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host);
  try {
    await act(async () => root.render(<QueryClientProvider client={cache}><ProductForm mode="create" onSubmit={() => {}} /></QueryClientProvider>));
    await flush();
    const tax = host.querySelector('#productTaxCategory');
    await act(async () => Simulate.focus(tax)); await flush();
    await input(tax, 'GST');
    const labels = [...document.querySelectorAll('.ant-select-item-option')].map(item => item.textContent);
    for (const expected of ['Not Applicable', 'GST Nil', 'GST 40%', 'CGST 2.5%', 'Custom Tax 1%', 'Other / type custom tax']) {
      assert.ok(labels.includes(expected), `Expected configured tax option ${expected} in ${JSON.stringify(labels)}`);
    }
    assert.ok(!labels.includes('Old Inactive 99%'), 'Inactive tax rates should not appear in ProductForm');
  } finally { await act(async () => root.unmount()); host.remove(); cache.clear(); }
});

test('ProductForm populates configured percentage discount rules and limit guidance', async () => {
  const cache = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity, gcTime: Infinity, retry: false } } });
  cache.setQueryData(['categories', 'list'], [{ id: 1, name: 'Services', status: 'Active' }]);
  cache.setQueryData(['discount-settings'], { status: 'Active', allowLineLevel: true, enforceMaximum: true, maximumType: 'Percentage', maximumValue: 15 });
  cache.setQueryData(['discount-rules'], [
    { id: 7, code: 'DIWALI20', name: 'FESTIVAL OFFER', type: 'Percentage', value: 10, status: 'Active' },
    { id: 9, code: 'FLAT', name: 'Flat Rule', type: 'FixedAmount', value: 500, status: 'Active' },
  ]);
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host);
  try {
    await act(async () => root.render(<QueryClientProvider client={cache}><ProductForm mode="create" initialValues={{ discountAllowed: true, discountPercentage: 0 }} onSubmit={() => {}} /></QueryClientProvider>));
    await flush();
    const ruleSelect = host.querySelector('#productDiscountRule');
    assert.ok(ruleSelect, 'Expected #productDiscountRule selector');
    assert.match(ruleSelect.textContent, /FESTIVAL OFFER \(DIWALI20\) — 10%/);
    assert.doesNotMatch(ruleSelect.textContent, /Flat Rule/);
    await act(async () => Simulate.change(ruleSelect, { target: { value: '7' } })); await flush();
    assert.equal(host.querySelector('#productCustomDiscount').value, '10');
    assert.match(host.querySelector('#product-discount-note').textContent, /Configured discount limit: 15%/);
  } finally { await act(async () => root.unmount()); host.remove(); cache.clear(); }
});

test('ProductForm renders Service Pricing & Plans for Service without Custom, validates non-negative prices, saves and reloads plans', async () => {
  const cache = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity, gcTime: Infinity, retry: false } } });
  cache.setQueryData(['categories', 'list'], [{ id: 1, name: 'Cloud Services', status: 'Active' }]);
  const host = document.createElement('div'); document.body.append(host); const root = createRoot(host);
  const submissions = [];
  try {
    // 1. Create Service: verify Service Pricing & Plans replaces Unit/Unit Price and no Custom plan field exists
    await act(async () => root.render(
      <QueryClientProvider client={cache}>
        <ProductForm mode="create" initialValues={{ productCode: 'SRV-1', type: 'Service', categoryId: 1, name: 'Managed Hosting', currency: 'INR', taxCategory: 'GST 18%' }} onSubmit={value => submissions.push(value)} />
      </QueryClientProvider>
    ));
    await flush();

    assert.ok(host.textContent.includes('Service Pricing & Plans'));
    assert.equal(host.querySelector('#productUnit'), null);
    assert.equal(host.querySelector('#productPrice'), null);
    for (const id of ['service-weeklyPrice', 'service-monthlyPrice', 'service-quarterlyPrice', 'service-halfYearlyPrice', 'service-yearlyPrice']) {
      assert.ok(host.querySelector(`#${id}`), `Expected #${id} in Service Pricing & Plans`);
    }
    assert.ok(host.querySelector('#productCurrency'));
    assert.ok(host.querySelector('#productTaxCategory'));
    assert.doesNotMatch(host.textContent, /Custom Duration|Custom Plan Price/);

    const setNativeVal = async (el, val) => {
      const setter = Object.getOwnPropertyDescriptor(el.ownerDocument.defaultView.HTMLInputElement.prototype, 'value')?.set;
      if (setter) setter.call(el, val);
      else el.value = val;
      await act(async () => {
        Simulate.change(el, { target: el });
        Simulate.blur(el);
      });
      await flush();
    };

    // Negative price validation error
    await setNativeVal(host.querySelector('#service-monthlyPrice'), '-50');
    assert.match(host.textContent, /Monthly price cannot be negative/);

    // Valid values with zero/empty unoffered plans
    await setNativeVal(host.querySelector('#service-weeklyPrice'), '500');
    await setNativeVal(host.querySelector('#service-monthlyPrice'), '1800');
    await setNativeVal(host.querySelector('#service-quarterlyPrice'), '0');
    await setNativeVal(host.querySelector('#service-yearlyPrice'), '18000');
    await act(async () => Simulate.submit(host.querySelector('form'))); await flush();

    const submitted = submissions.at(-1);
    assert.ok(submitted, 'Expected valid Service form to submit');
    assert.equal(submitted.type, 'Service');
    assert.equal(submitted.weeklyPrice, 500);
    assert.equal(submitted.monthlyPrice, 1800);
    assert.equal(submitted.quarterlyPrice, 0);
    assert.equal(submitted.halfYearlyPrice, null);
    assert.equal(submitted.yearlyPrice, 18000);
    assert.equal(submitted.pricingPlans.length, 4);

    // 2. Edit Service: saved plans populate cleanly
    await act(async () => root.render(
      <QueryClientProvider client={cache}>
        <ProductForm
          mode="edit"
          initialValues={{
            id: 42,
            productCode: 'SRV-42',
            name: 'Managed Hosting',
            type: 'Service',
            categoryId: 1,
            currency: 'USD',
            taxCategory: 'GST 18%',
            pricingPlans: [
              { id: 1, billingCycle: 'Weekly', price: 25, currencyCode: 'USD', status: 'Active' },
              { id: 2, billingCycle: 'Monthly', price: 90, currencyCode: 'USD', status: 'Active' },
              { id: 3, billingCycle: 'HalfYearly', price: 480, currencyCode: 'USD', status: 'Active' },
            ],
          }}
          onSubmit={() => {}}
        />
      </QueryClientProvider>
    ));
    await flush();
    assert.equal(host.querySelector('#service-weeklyPrice').value, '25');
    assert.equal(host.querySelector('#service-monthlyPrice').value, '90');
    assert.equal(host.querySelector('#service-quarterlyPrice').value, '');
    assert.equal(host.querySelector('#service-halfYearlyPrice').value, '480');
    assert.equal(host.querySelector('#service-yearlyPrice').value, '');
  } finally { await act(async () => root.unmount()); host.remove(); cache.clear(); }
});
