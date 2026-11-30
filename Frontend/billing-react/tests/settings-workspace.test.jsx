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
import { Taxes } from '../src/pages/Taxes/Taxes';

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
