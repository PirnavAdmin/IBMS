import React, { act } from 'react';
import test from 'node:test';
import assert from 'node:assert/strict';
import { createRoot } from 'react-dom/client';
import { Simulate } from 'react-dom/test-utils';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { FormDraftProvider } from '../src/context/FormDraftContext';
import { SettingsWorkspace } from '../src/pages/Settings/SettingsWorkspace';
import { ProfileSettings } from '../src/pages/Settings/ProfileSettings';
import { EmailConfiguration } from '../src/pages/Settings/EmailConfiguration';
import { apiClient } from 'billing-api-client';
import { Taxes } from '../src/pages/Taxes/Taxes';
import { DiscountConfiguration } from '../src/pages/Settings/DiscountConfiguration';
import { ChargesConfiguration } from '../src/pages/Settings/ChargesConfiguration';

async function mount(component) {
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  await act(async () => root.render(<MemoryRouter initialEntries={['/settings/profile']}>{component}</MemoryRouter>));
  return {
    host,
    close: async () => {
      await act(async () => root.unmount());
      host.remove();
    },
  };
}

test('SettingsWorkspace renders all tabs including Profile Settings', async () => {
  const v = await mount(
    <SettingsWorkspace>
      <div>Content</div>
    </SettingsWorkspace>
  );

  try {
    const tabs = [
      'Taxes & GST',
      'Discounts',
      'Charges',
      'Invoice Numbering',
      'Notifications',
      'Reminders',
      'Countries',
      'Profile Settings',
    ];

    const renderedTabs = [...v.host.querySelectorAll('[role="tab"]')].map(t => t.textContent.trim());
    for (const label of tabs) {
      assert.ok(renderedTabs.includes(label), `Tab ${label} should be present in ${renderedTabs.join(', ')}`);
    }

    const profileTab = [...v.host.querySelectorAll('[role="tab"]')].find(t => t.textContent.trim() === 'Profile Settings');
    assert.ok(profileTab, 'Profile Settings tab must exist');
    assert.equal(profileTab.getAttribute('aria-selected'), 'true');
    assert.equal(profileTab.getAttribute('href'), '/settings/profile');
  } finally {
    await v.close();
  }
});

test('ProfileSettings renders user profile details', async () => {
  const mockUser = {
    userId: 'usr-12345',
    name: 'Sumanth Lanka',
    email: 'sumanth@example.com',
    role: 'TenantAdmin',
    tenantName: 'Acme Corp',
  };
  localStorage.setItem('billing_auth_user', JSON.stringify(mockUser));

  const v = await mount(<ProfileSettings />);

  try {
    assert.ok(v.host.textContent.includes('Profile Settings'));
    assert.ok(v.host.textContent.includes('Manage your personal profile, email, and workspace account preferences.'));
    assert.ok(v.host.textContent.includes('Sumanth Lanka'));
    assert.ok(v.host.textContent.includes('sumanth@example.com'));
    assert.ok(v.host.textContent.includes('TenantAdmin'));
    assert.ok(v.host.textContent.includes('usr-12345'));
    assert.ok(v.host.textContent.includes('Active'));
  } finally {
    await v.close();
    localStorage.clear();
  }
});

test('EmailConfiguration loads, saves, and tests unwrapped apiClient responses without false failure', async () => {
  localStorage.setItem('billing_auth_user', JSON.stringify({
    name: 'Acme Admin',
    email: 'admin@acme.com',
    role: 'TenantAdmin',
    tenantId: 2,
  }));

  const origGet = apiClient.get;
  const origPut = apiClient.put;
  const origPost = apiClient.post;

  let savedState = {
    id: 2,
    tenantId: 2,
    provider: 'Gmail',
    smtpHost: 'smtp.gmail.com',
    smtpPort: 587,
    username: 'acmetech.test@gmail.com',
    fromEmail: 'acmetech.test@gmail.com',
    fromName: 'ACME Tech',
    encryptionMode: 'StartTls',
    isEnabled: true,
    isVerified: false,
    hasPasswordConfigured: true,
  };

  let putCalls = 0;
  let postCalls = 0;

  apiClient.get = async (url) => {
    if (url === '/api/v1/settings/email') {
      return { success: true, message: 'Email configuration retrieved successfully.', data: savedState };
    }
    if (url === '/api/v1/settings/email/status') {
      return { success: true, message: 'Email settings status retrieved.', data: { isConfigured: true, ...savedState } };
    }
    throw new Error(`Unexpected GET ${url}`);
  };

  apiClient.put = async (url, payload) => {
    assert.equal(url, '/api/v1/settings/email');
    putCalls += 1;
    savedState = {
      ...savedState,
      provider: payload.provider,
      smtpHost: payload.smtpHost,
      smtpPort: payload.smtpPort,
      username: payload.username,
      fromName: payload.fromName,
      fromEmail: payload.fromEmail,
      encryptionMode: payload.encryptionMode,
      isEnabled: payload.isEnabled,
    };
    return { success: true, message: 'Email configuration updated successfully.', data: savedState };
  };

  apiClient.post = async (url, payload) => {
    assert.equal(url, '/api/v1/settings/email/test');
    postCalls += 1;
    savedState = {
      ...savedState,
      isVerified: true,
      lastTestStatus: 'Success',
      lastTestedAtUtc: new Date().toISOString(),
    };
    return {
      success: true,
      message: 'SMTP test completed successfully.',
      data: { success: true, message: `SMTP connection verified for ${payload.recipientEmail}.` },
    };
  };

  const v = await mount(<EmailConfiguration />);
  await act(async () => {
    await new Promise((r) => setTimeout(r, 20));
  });

  try {
    assert.ok(v.host.textContent.includes('ACME Tech'), 'Should display loaded sender name');
    assert.ok(v.host.textContent.includes('smtp.gmail.com'), 'Should display loaded SMTP host');
    assert.ok(v.host.textContent.includes('SMTP Configured'), 'Should show SMTP Configured badge');

    const changeSenderBtn = [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Change Sender'));
    assert.ok(changeSenderBtn, 'Change Sender button must exist');
    await act(async () => {
      changeSenderBtn.click();
    });

    const appPasswordInfoBtn = document.body.querySelector('button[aria-label="How to get an App Password"]');
    assert.ok(appPasswordInfoBtn, 'App Password info icon button must exist inside Password field');

    const saveBtn = [...document.body.querySelectorAll('button')].find((b) => b.textContent.includes('Save Configuration'));
    assert.ok(saveBtn, 'Save Configuration button must exist in dialog');
    await act(async () => {
      saveBtn.click();
      await new Promise((r) => setTimeout(r, 20));
    });

    assert.equal(putCalls, 1, 'Should invoke PUT /api/v1/settings/email once');
    assert.ok(!document.body.textContent.includes('Failed to save email settings.'), 'Must not show false save failure');

    const testMailBtn = [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Send Test Mail'));
    assert.ok(testMailBtn && !testMailBtn.disabled, 'Send Test Mail button must be enabled');
    await act(async () => {
      testMailBtn.click();
    });

    const confirmTestBtn = [...document.body.querySelectorAll('[role="dialog"] button')].find((b) => b.textContent.includes('Send Test Mail'));
    assert.ok(confirmTestBtn, 'Dialog Send Test Mail button must exist');
    await act(async () => {
      confirmTestBtn.click();
      await new Promise((r) => setTimeout(r, 20));
    });

    assert.equal(postCalls, 1, 'Should invoke POST /api/v1/settings/email/test once');
    assert.ok(document.body.textContent.includes('SMTP connection verified'), 'Should display test success message');
  } finally {
    apiClient.get = origGet;
    apiClient.put = origPut;
    apiClient.post = origPost;
    await v.close();
    localStorage.clear();
  }
});

test('Add Tax date inputs enforce 1900-9999 bounds and display validation errors on blur and invalid input', async () => {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  await act(async () => root.render(
    <QueryClientProvider client={client}>
      <FormDraftProvider>
        <MemoryRouter initialEntries={['/settings/taxes/new']}>
          <Routes>
            <Route path="/settings/taxes/*" element={<Taxes embedded />} />
          </Routes>
        </MemoryRouter>
      </FormDraftProvider>
    </QueryClientProvider>
  ));

  try {
    const fromInput = host.querySelector('#tax-effectiveFrom');
    const toInput = host.querySelector('#tax-effectiveTo');
    assert.ok(fromInput && toInput);
    assert.equal(fromInput.getAttribute('min'), '1900-01-01');
    assert.equal(fromInput.getAttribute('max'), '9999-12-31');
    assert.equal(toInput.getAttribute('min'), '1900-01-01');
    assert.equal(toInput.getAttribute('max'), '9999-12-31');

    // Moving focus away after entering a 4-digit year < 1900 triggers blur validation.
    await act(async () => {
      Simulate.change(fromInput, { target: { value: '0022-11-09', validity: { badInput: false } } });
    });
    await act(async () => {
      Simulate.blur(fromInput, { target: { value: '0022-11-09', validity: { badInput: false } } });
    });
    assert.match(host.querySelector('#tax-effectiveFrom-error')?.textContent || '', /4 digits between 1900 and 9999/);

    // Invalid >4-digit year input flags Effective To immediately and clear comparison stays accurate.
    await act(async () => {
      Simulate.change(fromInput, { target: { value: '2026-11-30', validity: { badInput: false } } });
      Simulate.change(toInput, { target: { value: '275760-12-03', validity: { badInput: false } } });
    });
    assert.equal(host.querySelector('#tax-effectiveFrom-error'), null);
    assert.match(host.querySelector('#tax-effectiveTo-error')?.textContent || '', /4 digits between 1900 and 9999/);

    // Browser badInput (e.g. unparseable visual date leaving value="") displays error on blur and save.
    await act(async () => {
      Simulate.change(toInput, { target: { value: '', validity: { badInput: true } } });
      Simulate.blur(toInput, { target: { value: '', validity: { badInput: true } } });
    });
    assert.match(host.querySelector('#tax-effectiveTo-error')?.textContent || '', /valid date with a 4-digit year/);

    await act(async () => {
      Simulate.submit(host.querySelector('form'));
    });
    assert.match(host.querySelector('#tax-effectiveTo-error')?.textContent || '', /valid date with a 4-digit year/);
  } finally {
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
    client.clear();
  }
});

test('DiscountConfiguration and DiscountRules show % for percentage limits and ₹ for rupee values', async () => {
  const origGet = apiClient.get;
  const origPost = apiClient.post;
  apiClient.get = async (url) => {
    if (url === '/api/v1/settings/discounts') {
      return {
        success: true,
        data: {
          id: 1,
          status: 'Active',
          maximumType: 'Percentage',
          maximumValue: 50,
          discountType: 'Percentage',
          applicationLevel: 'Invoice Level',
          allowLineLevel: true,
          allowInvoiceLevel: true,
          enforceMaximum: true,
          allowManualOverride: true,
          requireOverrideReason: true,
          minimumReasonLength: 10,
          rowVersion: 'v1',
        },
      };
    }
    if (url === '/api/v1/settings/discounts/roles') {
      return {
        success: true,
        data: [
          { id: '12', role: 'Store Cashier', canApply: true, maximum: 15, canOverride: false, requiresReason: false, status: 'Active' },
        ],
      };
    }
    if (url === '/api/v1/discounts/rules') {
      return {
        success: true,
        data: {
          totalPages: 1,
          items: [
            { id: 1, name: 'Percent Promo', code: 'PCT10', type: 'Percentage', scope: 'Invoice', value: 10, maxDiscountAmount: 500, status: 'Active' },
            { id: 2, name: 'Flat Promo', code: 'FLAT250', type: 'FixedAmount', scope: 'Invoice', value: 250, maxDiscountAmount: null, status: 'Active' },
          ],
        },
      };
    }
    return { success: true, data: {} };
  };
  apiClient.post = async () => ({ success: true, data: { isValid: true, message: 'Within limit.' } });

  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);

  try {
    await act(async () => root.render(
      <QueryClientProvider client={client}>
        <FormDraftProvider>
          <MemoryRouter initialEntries={['/settings/discounts']}>
            <DiscountConfiguration />
          </MemoryRouter>
        </FormDraftProvider>
      </QueryClientProvider>
    ));
    await act(async () => new Promise((r) => setTimeout(r, 40)));

    assert.match(host.textContent, /Store Cashier/);
    assert.match(host.textContent, /Maximum Allowed \(%\)/);
    assert.ok([...host.querySelectorAll('.MuiInputAdornment-root')].some((el) => el.textContent.trim() === '%'));
    assert.match(host.textContent, /10%/);
    assert.match(host.textContent, /₹500/);
    assert.match(host.textContent, /₹250/);

    const typeCombo = host.querySelector('[role="combobox"]');
    await act(async () => {
      typeCombo.dispatchEvent(new window.MouseEvent('mousedown', { bubbles: true, button: 0 }));
    });
    await act(async () => new Promise((r) => setTimeout(r, 20)));
    const fixedOption = [...document.querySelectorAll('[role="option"]')].find((opt) => opt.textContent.trim() === 'Fixed Amount');
    assert.ok(fixedOption);
    await act(async () => {
      fixedOption.click();
    });

    assert.match(host.textContent, /Maximum Allowed \(₹\)/);
    assert.ok([...host.querySelectorAll('.MuiInputAdornment-root')].some((el) => el.textContent.trim() === '₹'));
  } finally {
    apiClient.get = origGet;
    apiClient.post = origPost;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
    client.clear();
  }
});

test('DiscountConfiguration shows guidance when no custom roles have been created yet', async () => {
  const origGet = apiClient.get;
  apiClient.get = async (url) => {
    if (url === '/api/v1/settings/discounts') {
      return { success: true, data: { id: 1, status: 'Active', maximumType: 'Percentage', maximumValue: 50, discountType: 'Percentage', applicationLevel: 'Invoice Level', allowLineLevel: true, allowInvoiceLevel: true, enforceMaximum: true, allowManualOverride: true, requireOverrideReason: true, minimumReasonLength: 10, rowVersion: 'v1' } };
    }
    if (url === '/api/v1/settings/discounts/roles') return { success: true, data: [] };
    if (url === '/api/v1/discounts/rules') return { success: true, data: { totalPages: 0, items: [] } };
    return { success: true, data: {} };
  };
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  try {
    await act(async () => root.render(
      <QueryClientProvider client={client}>
        <FormDraftProvider>
          <MemoryRouter initialEntries={['/settings/discounts']}>
            <DiscountConfiguration />
          </MemoryRouter>
        </FormDraftProvider>
      </QueryClientProvider>
    ));
    await act(async () => new Promise((r) => setTimeout(r, 40)));
    assert.match(host.textContent, /No custom roles created yet/);
    assert.ok(host.querySelector('a[href="/user-role-administration?tab=roles"]'));
  } finally {
    apiClient.get = origGet;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
    client.clear();
  }
});

test('ChargesConfiguration Add Charge dialog omits Minimum Invoice Amount, Maximum Charge Amount and Tax Category', async () => {
  const origGet = apiClient.get;
  apiClient.get = async () => ({ success: true, data: [] });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  try {
    await act(async () => root.render(
      <QueryClientProvider client={client}>
        <FormDraftProvider>
          <MemoryRouter initialEntries={['/settings/charges']}>
            <ChargesConfiguration />
          </MemoryRouter>
        </FormDraftProvider>
      </QueryClientProvider>
    ));
    await act(async () => new Promise((r) => setTimeout(r, 30)));
    const addBtn = [...host.querySelectorAll('button')].find((b) => b.textContent.includes('Add Charge'));
    assert.ok(addBtn);
    await act(async () => { addBtn.click(); });
    const dialog = document.querySelector('[role="dialog"]');
    assert.ok(dialog);
    assert.match(dialog.textContent, /Charge Name/);
    assert.doesNotMatch(dialog.textContent, /Minimum Invoice Amount|Maximum Charge Amount|Tax Category/);
  } finally {
    apiClient.get = origGet;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
    client.clear();
  }
});
