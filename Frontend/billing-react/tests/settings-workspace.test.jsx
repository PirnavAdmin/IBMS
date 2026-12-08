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
import { apiClient, templateApi } from 'billing-api-client';
import { Taxes } from '../src/pages/Taxes/Taxes';
import { DiscountConfiguration } from '../src/pages/Settings/DiscountConfiguration';
import { DiscountRules } from '../src/pages/Settings/DiscountRules';
import { validateDiscountRule } from '../src/pages/Settings/services/phase5Api';
import { ChargesConfiguration } from '../src/pages/Settings/ChargesConfiguration';
import { BrandingSettings } from '../src/pages/InvoiceTemplates/InvoiceTemplates';
import { validateTemplateName } from '../src/pages/InvoiceTemplates/templateValidation';

function setInputValue(el, value) {
  const proto = el.ownerDocument?.defaultView?.HTMLInputElement?.prototype || globalThis.HTMLInputElement?.prototype;
  const setter = proto ? Object.getOwnPropertyDescriptor(proto, 'value')?.set : null;
  if (setter) {
    setter.call(el, value);
  } else {
    el.value = value;
  }
  Simulate.change(el, { target: { value } });
}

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
    assert.ok(!renderedTabs.includes('Currency & FX'), 'Currency & FX tab must not be shown');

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

test('ProfileSettings requires current password and OTP when changing sign-in email', async () => {
  const mockUser = {
    userId: 42,
    name: 'Acme Admin',
    email: 'admin@acme.com',
    role: 'TenantAdmin',
    tenantName: 'Acme Technologies',
  };
  localStorage.setItem('billing_auth_user', JSON.stringify(mockUser));

  const origPost = apiClient.post;
  let requestOtpCalls = 0;
  let confirmCalls = 0;
  let capturedRequestPayload = null;
  let capturedConfirmPayload = null;

  apiClient.post = async (url, payload) => {
    if (url === '/api/auth/profile/email-change/request-otp') {
      requestOtpCalls += 1;
      capturedRequestPayload = payload;
      return {
        success: true,
        message: `A 6-digit verification OTP has been sent to ${payload.newEmail}.`,
      };
    }
    if (url === '/api/auth/profile/email-change/confirm') {
      confirmCalls += 1;
      capturedConfirmPayload = payload;
      return {
        success: true,
        message: 'Profile email updated and verified successfully.',
        data: { userId: 42, name: payload.name, email: payload.newEmail },
      };
    }
    return origPost.call(apiClient, url, payload);
  };

  const v = await mount(<ProfileSettings />);

  try {
    const editBtn = [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Edit Profile'));
    assert.ok(editBtn, 'Edit Profile button must exist');
    await act(async () => {
      editBtn.click();
    });

    // Unchanged email -> no Current Password field shown
    assert.equal(v.host.querySelector('input[aria-label="Current Password"]'), null);

    // Changing email reveals Current Password & changes submit CTA
    const emailInput = v.host.querySelector('input[type="email"]');
    assert.ok(emailInput, 'Email input must exist');
    await act(async () => {
      setInputValue(emailInput, 'new.owner@acme.com');
    });

    const passwordInput = v.host.querySelector('input[aria-label="Current Password"]');
    assert.ok(passwordInput, 'Current Password input must appear when changing sign-in email');
    assert.ok(v.host.textContent.includes('Verify Password & Send OTP'));

    await act(async () => {
      setInputValue(passwordInput, 'CurrentSecret@123');
    });

    const form = v.host.querySelector('form.profile-edit-form');
    await act(async () => {
      Simulate.submit(form);
      await new Promise((r) => setTimeout(r, 20));
    });

    assert.equal(requestOtpCalls, 1, 'Should request email change OTP with current password');
    assert.equal(capturedRequestPayload.newEmail, 'new.owner@acme.com');
    assert.equal(capturedRequestPayload.currentPassword, 'CurrentSecret@123');

    const otpInput = v.host.querySelector('input[aria-label="Email Change OTP"]');
    assert.ok(otpInput, 'OTP input should appear after password verification');
    await act(async () => {
      setInputValue(otpInput, '654321');
    });

    await act(async () => {
      Simulate.submit(form);
      await new Promise((r) => setTimeout(r, 20));
    });

    assert.equal(confirmCalls, 1, 'Should confirm OTP and update profile email');
    assert.equal(capturedConfirmPayload.otp, '654321');
    assert.equal(capturedConfirmPayload.newEmail, 'new.owner@acme.com');
    assert.ok(v.host.textContent.includes('new.owner@acme.com'));
  } finally {
    apiClient.post = origPost;
    await v.close();
    localStorage.clear();
  }
});

test('ProfileSettings supports modifying sidebar and portal logos without changing invoice logo', async () => {
  localStorage.setItem('billing_auth_user', JSON.stringify({
    userId: 2,
    name: 'Acme Admin',
    email: 'admin@acme.com',
    role: 'TenantAdmin',
    tenantId: 2,
    tenantName: 'Acme Technologies',
  }));

  const origGetBranding = templateApi.getCompanyBranding;
  const origUploadLogo = templateApi.uploadLogo;
  const origUpdateBranding = templateApi.updateCompanyBranding;

  let currentBranding = {
    logoUrl: '/template-assets/pirnav.png',
    logoName: 'pirnav.png',
    logoPosition: 'right',
    logoWidth: 132,
    sidebarLogoUrl: '',
    sidebarLogoName: '',
    portalLogoUrl: '',
    portalLogoName: '',
  };
  let lastPatch = null;

  templateApi.getCompanyBranding = async () => ({ branding: currentBranding });
  templateApi.uploadLogo = async (file) => ({
    logoUrl: `data:image/png;base64,${file.name === 'sidebar.png' ? 'U0lERUJBUn==' : 'UE9SVEFM'}`,
    fileName: file.name,
  });
  templateApi.updateCompanyBranding = async (payload) => {
    lastPatch = payload.branding;
    currentBranding = { ...currentBranding, ...payload.branding };
    return { branding: currentBranding };
  };

  const v = await mount(<ProfileSettings />);
  await act(async () => {
    await new Promise((r) => setTimeout(r, 20));
  });

  try {
    assert.ok(!v.host.textContent.includes('Upload Official Company Logo'), 'Invoice logo section must not appear in ProfileSettings');
    assert.ok(!v.host.textContent.includes('Save Display Settings'), 'Invoice logo display settings must not appear in ProfileSettings');
    assert.ok(v.host.textContent.includes('Sidebar & Navigation Logo'), 'Should render Sidebar Logo control');
    assert.ok(v.host.textContent.includes('Full Brand & Payment Portal Logo'), 'Should render Portal Logo control');

    const sidebarInput = v.host.querySelector('input[aria-label="Upload Sidebar Logo"]');
    const portalInput = v.host.querySelector('input[aria-label="Upload Portal Logo"]');
    assert.ok(sidebarInput && portalInput, 'Upload inputs for sidebar and portal logos must exist');

    await act(async () => {
      Simulate.change(sidebarInput, { target: { files: [new window.File(['a'], 'sidebar.png', { type: 'image/png' })] } });
      await new Promise((r) => setTimeout(r, 20));
    });
    assert.equal(lastPatch.sidebarLogoName, 'sidebar.png');
    assert.equal(lastPatch.logoUrl, undefined, 'Sidebar upload must not overwrite invoice logo');
    assert.equal(currentBranding.logoUrl, '/template-assets/pirnav.png');

    await act(async () => {
      Simulate.change(portalInput, { target: { files: [new window.File(['b'], 'portal.png', { type: 'image/png' })] } });
      await new Promise((r) => setTimeout(r, 20));
    });
    assert.equal(lastPatch.portalLogoName, 'portal.png');
    assert.equal(lastPatch.logoUrl, undefined, 'Portal upload must not overwrite invoice logo');
    assert.equal(currentBranding.logoUrl, '/template-assets/pirnav.png');

    // Existing brand name & subtitle are shown in read mode before clicking Edit Brand Name
    assert.equal(v.host.querySelector('[data-testid="active-brand-name"]')?.textContent, 'IBMS');
    assert.equal(
      v.host.querySelector('[data-testid="active-brand-subtitle"]')?.textContent,
      'INVOICE BILLING MANAGEMENT SYSTEM'
    );
    assert.equal(v.host.querySelector('input[aria-label="App Brand Name"]'), null, 'Inputs should stay hidden until Edit Brand Name is clicked');

    const editBrandBtn = [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Edit Brand Name'));
    assert.ok(editBrandBtn, 'Edit Brand Name button must exist');
    await act(async () => {
      editBrandBtn.click();
    });

    // Updating Sidebar Brand Name & Subtitle (pre-filled with existing active values) persists cleanly without touching invoice logo
    const brandNameInput = v.host.querySelector('input[aria-label="App Brand Name"]');
    const brandSubtitleInput = v.host.querySelector('input[aria-label="App Brand Subtitle"]');
    assert.ok(brandNameInput && brandSubtitleInput, 'App Brand Name and Subtitle inputs must exist after clicking Edit Brand Name');
    assert.equal(brandNameInput.value, 'IBMS');
    assert.equal(brandSubtitleInput.value, 'INVOICE BILLING MANAGEMENT SYSTEM');
    await act(async () => {
      setInputValue(brandNameInput, 'ACME');
      setInputValue(brandSubtitleInput, 'ACME BILLING SUITE');
    });
    const saveBrandBtn = [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Save Brand Name'));
    assert.ok(saveBrandBtn, 'Save Brand Name button must exist');
    await act(async () => {
      saveBrandBtn.click();
      await new Promise((r) => setTimeout(r, 20));
    });
    assert.equal(lastPatch.appBrandName, 'ACME');
    assert.equal(lastPatch.appBrandSubtitle, 'ACME BILLING SUITE');
    assert.equal(lastPatch.logoUrl, undefined, 'Brand name update must not overwrite invoice logo');
    assert.equal(v.host.querySelector('input[aria-label="App Brand Name"]'), null, 'Should return to display mode after saving');
    assert.equal(v.host.querySelector('[data-testid="active-brand-name"]')?.textContent, 'ACME');
    assert.equal(v.host.querySelector('[data-testid="active-brand-subtitle"]')?.textContent, 'ACME BILLING SUITE');

    const cachedAppBranding = JSON.parse(localStorage.getItem('ibms_app_branding'));
    assert.equal(cachedAppBranding.sidebarLogoName, 'sidebar.png');
    assert.equal(cachedAppBranding.portalLogoName, 'portal.png');
    assert.equal(cachedAppBranding.appBrandName, 'ACME');
    assert.equal(cachedAppBranding.appBrandSubtitle, 'ACME BILLING SUITE');
  } finally {
    templateApi.getCompanyBranding = origGetBranding;
    templateApi.uploadLogo = origUploadLogo;
    templateApi.updateCompanyBranding = origUpdateBranding;
    await v.close();
    localStorage.clear();
  }
});

test('EmailConfiguration loads, saves without OTP on registered email, verifies OTP on custom email, and toggles sender mode', async () => {
  localStorage.setItem('billing_auth_user', JSON.stringify({
    name: 'Acme Admin',
    email: 'info@acmetech.com',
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
    username: 'info@acmetech.com',
    fromEmail: 'info@acmetech.com',
    fromName: 'ACME Tech',
    encryptionMode: 'StartTls',
    isEnabled: true,
    useRegisteredEmail: true,
    registeredEmail: 'info@acmetech.com',
    isVerified: true,
    hasPasswordConfigured: false,
  };

  let putCalls = 0;
  let sendOtpCalls = 0;
  let verifyOtpCalls = 0;
  let statusToggleCalls = 0;
  let testCalls = 0;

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
    if (url === '/api/v1/settings/email') {
      putCalls += 1;
      savedState = {
        ...savedState,
        fromName: payload.fromName,
        fromEmail: payload.fromEmail,
        isEnabled: payload.isEnabled ?? true,
        useRegisteredEmail: payload.useRegisteredEmail ?? true,
        hasPasswordConfigured: savedState.hasPasswordConfigured || Boolean(payload.password),
      };
      return { success: true, message: 'Email configuration updated successfully.', data: savedState };
    }
    if (url === '/api/v1/settings/email/status') {
      statusToggleCalls += 1;
      savedState = {
        ...savedState,
        useRegisteredEmail: Boolean(payload.useRegisteredEmail),
      };
      return { success: true, message: 'Sender mode updated.', data: savedState };
    }
    throw new Error(`Unexpected PUT ${url}`);
  };

  apiClient.post = async (url, payload) => {
    if (url === '/api/v1/settings/email/send-otp') {
      sendOtpCalls += 1;
      return {
        success: true,
        message: `Verification OTP sent to ${payload.fromEmail}.`,
        data: { otpRequired: true, targetEmail: payload.fromEmail, detectedProvider: 'Outlook / Microsoft', message: `OTP sent to ${payload.fromEmail}` },
      };
    }
    if (url === '/api/v1/settings/email/verify-otp') {
      verifyOtpCalls += 1;
      savedState = {
        ...savedState,
        fromName: payload.fromName,
        fromEmail: payload.fromEmail,
        useRegisteredEmail: Boolean(payload.useRegisteredEmail),
        isVerified: true,
      };
      return { success: true, message: 'Sender email verified and saved successfully.', data: savedState };
    }
    if (url === '/api/v1/settings/email/test') {
      testCalls += 1;
      savedState = {
        ...savedState,
        isVerified: true,
        lastTestStatus: 'Success',
        lastTestedAtUtc: new Date().toISOString(),
      };
      return {
        success: true,
        message: 'Test completed.',
        data: { success: true, message: `Test email verified for ${payload.recipientEmail}.` },
      };
    }
    throw new Error(`Unexpected POST ${url}`);
  };

  const v = await mount(<EmailConfiguration />);
  await act(async () => {
    await new Promise((r) => setTimeout(r, 20));
  });

  try {
    assert.ok(v.host.textContent.includes('ACME Tech'), 'Should display loaded sender name');
    assert.ok(v.host.textContent.includes('info@acmetech.com'), 'Should display registered email');
    assert.ok(!v.host.textContent.includes('smtp.gmail.com'), 'Should not show raw SMTP Host');
    assert.ok(!v.host.textContent.includes('STARTTLS'), 'Should not show Transport Security Mode');

    const changeSenderBtn = [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Change Sender'));
    assert.ok(changeSenderBtn, 'Change Sender button must exist');
    await act(async () => {
      changeSenderBtn.click();
    });

    // Should NOT render SMTP Host, Email Provider dropdown, Email Username, or Transport Security Mode
    assert.ok(!document.body.textContent.includes('SMTP Host'), 'Must not show SMTP Host in modal');
    assert.ok(!document.body.textContent.includes('Email Provider'), 'Must not show Email Provider dropdown in modal');
    assert.ok(!document.body.textContent.includes('Email Username'), 'Must not show Email Username in modal');
    assert.ok(!document.body.textContent.includes('Transport Security Mode'), 'Must not show Transport Security Mode in modal');

    // Default credentials email matches -> saves Display Name directly without App Password
    const saveBtn = [...document.body.querySelectorAll('button')].find((b) => b.textContent.includes('Save Configuration'));
    assert.ok(saveBtn, 'Save Configuration button must exist');
    await act(async () => {
      saveBtn.click();
      await new Promise((r) => setTimeout(r, 20));
    });
    assert.equal(putCalls, 1, 'Should save directly via PUT /api/v1/settings/email when email matches default credentials');

    // Now open modal, enter a different @outlook.com email -> detects Outlook and prompts for App Password
    await act(async () => {
      [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Change Sender')).click();
    });
    const emailInput = document.body.querySelector('[role="dialog"] input[type="email"]');
    assert.ok(emailInput, 'Sender Email Address input must exist');
    await act(async () => {
      setInputValue(emailInput, 'billing@outlook.com');
      await new Promise((r) => setTimeout(r, 10));
    });
    assert.ok(document.body.textContent.includes('Outlook / Microsoft'), 'Should detect Outlook address');

    const appPwdInput = document.body.querySelector('[role="dialog"] input[aria-label="App Password"]');
    assert.ok(appPwdInput, 'App Password input must appear when registering a different sender email');
    assert.ok(
      document.body.textContent.includes('How to get an Outlook / Microsoft App Password'),
      'Should show provider-specific instructions on how to get an App Password'
    );
    const infoToggleBtn = document.body.querySelector('[role="dialog"] button[aria-label="App Password Info"]');
    assert.ok(infoToggleBtn, 'App Password Info button must exist');
    await act(async () => {
      infoToggleBtn.click();
    });
    assert.ok(
      !document.body.textContent.includes('How to get an Outlook / Microsoft App Password'),
      'Clicking info button should collapse the App Password guide'
    );
    await act(async () => {
      infoToggleBtn.click();
    });
    assert.ok(
      document.body.textContent.includes('How to get an Outlook / Microsoft App Password'),
      'Clicking info button again should expand the App Password guide'
    );
    await act(async () => {
      setInputValue(appPwdInput, 'outlook-app-password-123');
      await new Promise((r) => setTimeout(r, 10));
    });

    const saveCustomBtn = [...document.body.querySelectorAll('[role="dialog"] button')].find((b) => b.textContent.includes('Save Configuration'));
    assert.ok(saveCustomBtn, 'Save Configuration button must appear');
    await act(async () => {
      saveCustomBtn.click();
      await new Promise((r) => setTimeout(r, 20));
    });
    assert.equal(putCalls, 2, 'Should save custom email with App Password via PUT /api/v1/settings/email');
    assert.equal(savedState.fromEmail, 'billing@outlook.com', 'Should persist new custom sender email');
    assert.equal(savedState.hasPasswordConfigured, true, 'Should mark App Password configured');

    // Custom email stays active (toggle ON), and toggling OFF switches to default credentials email
    assert.equal(savedState.useRegisteredEmail, true, 'Saving custom sender should enable configured-sender mode');
    const modeSwitch = v.host.querySelector('input[aria-label="Send emails from registered email"]');
    assert.ok(modeSwitch, 'Sender mode switch must exist');
    await act(async () => {
      modeSwitch.click();
      await new Promise((r) => setTimeout(r, 20));
    });
    assert.equal(statusToggleCalls, 1, 'Should invoke PUT /api/v1/settings/email/status');
    assert.equal(savedState.useRegisteredEmail, false, 'Disabling toggle should switch to default credentials email');

    // Test mail modal still works
    const testMailBtn = [...v.host.querySelectorAll('button')].find((b) => b.textContent.includes('Send Test Mail'));
    assert.ok(testMailBtn && !testMailBtn.disabled, 'Send Test Mail button must be enabled');
    await act(async () => {
      testMailBtn.click();
    });
    const confirmTestBtn = [...document.body.querySelectorAll('[role="dialog"] button')].find((b) => b.textContent.includes('Send Test Mail'));
    await act(async () => {
      confirmTestBtn.click();
      await new Promise((r) => setTimeout(r, 20));
    });
    assert.equal(testCalls, 1, 'Should invoke POST /api/v1/settings/email/test once');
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
    assert.ok([...host.querySelectorAll('label')].some((el) => el.textContent.trim() === 'Maximum Discount Value'));
    assert.ok([...host.querySelectorAll('label')].some((el) => el.textContent.trim() === 'Discount validation preview'));
    assert.doesNotMatch(host.textContent, /Maximum Discount Value \(%\)|Maximum Discount Value \(₹\)/);
    assert.doesNotMatch(host.textContent, /Discount validation preview \(%\)|Discount validation preview \(₹\)/);
    assert.ok(host.querySelectorAll('.MuiInputBase-sizeSmall').length >= 8);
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
    assert.doesNotMatch(host.textContent, /Maximum Discount Value \(%\)|Maximum Discount Value \(₹\)/);
    assert.doesNotMatch(host.textContent, /Discount validation preview \(%\)|Discount validation preview \(₹\)/);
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

test('DiscountConfiguration rejects excessively large Maximum Discount Value', async () => {
  const origGet = apiClient.get;
  apiClient.get = async (url) => {
    if (url === '/api/v1/settings/discounts') {
      return { success: true, data: { id: 1, status: 'Active', maximumType: 'Fixed Amount', maximumValue: 500, discountType: 'Fixed', applicationLevel: 'Line Level', allowLineLevel: true, allowInvoiceLevel: true, enforceMaximum: true, allowManualOverride: true, requireOverrideReason: true, minimumReasonLength: 10, rowVersion: 'v1' } };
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
    const maxInput = [...host.querySelectorAll('input[type="number"]')].find((el) => el.value === '500');
    assert.ok(maxInput);
    assert.equal(maxInput.getAttribute('max'), '999999999.99');
    await act(async () => {
      setInputValue(maxInput, '21555554222');
      Simulate.change(maxInput, { target: { value: '21555554222' } });
    });
    assert.match(host.textContent, /cannot exceed 999,999,999\.99/);
    const saveBtn = [...host.querySelectorAll('button')].find((b) => /Save Changes/i.test(b.textContent));
    assert.equal(saveBtn.disabled, true);
  } finally {
    apiClient.get = origGet;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
    client.clear();
  }
});

test('DiscountRules validation rejects unsupported special characters in Rule Name', () => {
  const base = { name: 'Festival Offer 20%', code: 'FEST20', type: 'Percentage', scope: 'Invoice', value: '20', minInvoiceAmount: '', maxDiscountAmount: '', startDateUtc: '', endDateUtc: '', applicableRole: '', description: '' };
  assert.deepEqual(validateDiscountRule(base), {});
  const invalid = validateDiscountRule({ ...base, name: 'sdahbsda*&(**54545466' });
  assert.match(invalid.name || '', /Rule Name can only contain letters, numbers, spaces/i);
});

test('DiscountRules Add Rule dialog restricts Rule Code input to 64 characters', async () => {
  const origGet = apiClient.get;
  apiClient.get = async (url) => {
    if (url === '/api/v1/discounts/rules') return { success: true, data: { totalPages: 1, items: [] } };
    return { success: true, data: {} };
  };
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  try {
    await act(async () => root.render(
      <FormDraftProvider>
        <MemoryRouter initialEntries={['/settings/discounts']}>
          <DiscountRules />
        </MemoryRouter>
      </FormDraftProvider>
    ));
    await act(async () => new Promise((r) => setTimeout(r, 40)));
    const addBtn = [...host.querySelectorAll('button')].find((b) => /Add Rule/i.test(b.textContent));
    assert.ok(addBtn);
    await act(async () => addBtn.click());
    const codeInput = [...document.querySelectorAll('input')].find((el) => el.getAttribute('maxlength') === '64');
    assert.ok(codeInput);
    const overLimit = '2'.repeat(80);
    await act(async () => {
      setInputValue(codeInput, overLimit);
      Simulate.change(codeInput, { target: { value: overLimit } });
    });
    assert.equal(codeInput.value.length, 64);
  } finally {
    apiClient.get = origGet;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
  }
});

test('ChargesConfiguration rejects unsupported special characters in Charge Name', async () => {
  const origGet = apiClient.get;
  const origPost = apiClient.post;
  let posted = 0;
  apiClient.get = async () => ({ success: true, data: [] });
  apiClient.post = async () => { posted++; return { success: true, data: {} }; };
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  try {
    await act(async () => root.render(
      <FormDraftProvider>
        <MemoryRouter initialEntries={['/settings/charges']}>
          <ChargesConfiguration />
        </MemoryRouter>
      </FormDraftProvider>
    ));
    await act(async () => new Promise((r) => setTimeout(r, 40)));
    const addBtn = [...host.querySelectorAll('button')].find((b) => /Add Charge/i.test(b.textContent));
    assert.ok(addBtn);
    await act(async () => addBtn.click());
    const inputs = [...document.querySelectorAll('.MuiDialog-root input')];
    const nameInput = inputs.find((el) => el.getAttribute('maxlength') === '128');
    const codeInput = inputs.find((el) => el.getAttribute('maxlength') === '64');
    const valueInput = document.querySelector('#charge-value');
    assert.ok(nameInput && codeInput && valueInput);
    await act(async () => {
      setInputValue(nameInput, 'Shipping charge @#68766<>()');
      Simulate.change(nameInput, { target: { value: 'Shipping charge @#68766<>()' } });
      setInputValue(codeInput, 'SHIP01');
      Simulate.change(codeInput, { target: { value: 'SHIP01' } });
      setInputValue(valueInput, '50');
      Simulate.change(valueInput, { target: { value: '50' } });
    });
    const submitBtn = [...document.querySelectorAll('.MuiDialog-root button')].find((b) => /Add Charge/i.test(b.textContent));
    await act(async () => submitBtn.click());
    assert.equal(posted, 0);
    assert.match(document.body.textContent, /Charge name can only contain letters, numbers, spaces/i);

    await act(async () => {
      setInputValue(nameInput, 'Shipping charges');
      Simulate.change(nameInput, { target: { value: 'Shipping charges' } });
      setInputValue(codeInput, 'CHRG1234%^**$^&<>');
      Simulate.change(codeInput, { target: { value: 'CHRG1234%^**$^&<>' } });
    });
    await act(async () => submitBtn.click());
    assert.equal(posted, 0);
    assert.match(document.body.textContent, /Charge code can only contain letters, numbers, hyphens/i);

    await act(async () => {
      setInputValue(codeInput, 'SHIP01');
      Simulate.change(codeInput, { target: { value: 'SHIP01' } });
      setInputValue(valueInput, '0');
      Simulate.change(valueInput, { target: { value: '0' } });
    });
    await act(async () => submitBtn.click());
    assert.equal(posted, 0);
    assert.match(document.body.textContent, /greater than 0/i);
  } finally {
    apiClient.get = origGet;
    apiClient.post = origPost;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
  }
});

test('ChargesConfiguration highlights Charge Code and shows message on duplicate code', async () => {
  const origGet = apiClient.get;
  const origPost = apiClient.post;
  let posted = 0;
  apiClient.get = async () => ({
    success: true,
    data: [
      { id: 1, name: 'Packing', code: 'PK01', chargeType: 'Custom', calculationType: 'Fixed', amount: 100, isTaxable: true, status: 'Active' },
    ],
  });
  apiClient.post = async () => { posted++; return { success: true, data: {} }; };
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  try {
    await act(async () => root.render(
      <FormDraftProvider>
        <MemoryRouter initialEntries={['/settings/charges']}>
          <ChargesConfiguration />
        </MemoryRouter>
      </FormDraftProvider>
    ));
    await act(async () => new Promise((r) => setTimeout(r, 40)));
    const addBtn = [...host.querySelectorAll('button')].find((b) => /Add Charge/i.test(b.textContent));
    await act(async () => addBtn.click());
    const inputs = [...document.querySelectorAll('.MuiDialog-root input')];
    const nameInput = inputs.find((el) => el.getAttribute('maxlength') === '128');
    const codeInput = inputs.find((el) => el.getAttribute('maxlength') === '64');
    const valueInput = document.querySelector('#charge-value');
    await act(async () => {
      setInputValue(nameInput, 'Pack');
      Simulate.change(nameInput, { target: { value: 'Pack' } });
      setInputValue(codeInput, 'pk01');
      Simulate.change(codeInput, { target: { value: 'pk01' } });
      setInputValue(valueInput, '5000');
      Simulate.change(valueInput, { target: { value: '5000' } });
    });
    const submitBtn = [...document.querySelectorAll('.MuiDialog-root button')].find((b) => /Add Charge/i.test(b.textContent));
    await act(async () => submitBtn.click());
    assert.equal(posted, 0);
    assert.equal(codeInput.getAttribute('aria-invalid'), 'true');
    assert.match(document.body.textContent, /Charge Code already exists\. Please enter a unique Charge Code\./);
  } finally {
    apiClient.get = origGet;
    apiClient.post = origPost;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
  }
});

test('InvoiceTemplates validateTemplateName rejects unsupported special characters', () => {
  assert.equal(validateTemplateName('Standard Invoice 07-12-2026'), '');
  assert.equal(validateTemplateName('Corporate (V1.2) & Co.'), '');
  assert.match(
    validateTemplateName('Standard Invoice@$%^ 07-12-2026'),
    /Template name can only contain letters, numbers, spaces/i,
  );
});

test('ChargesConfiguration Add Charge dialog omits Minimum Invoice Amount, Maximum Charge Amount and Tax Category', async () => {
  const origGet = apiClient.get;
  apiClient.get = async () => ({
    success: true,
    data: [
      { id: 1, name: 'Express Delivery', code: 'XDLV', chargeType: 'Shipping', calculationType: 'Percentage', amount: 4, isTaxable: false, status: 'Active' },
      { id: 2, name: 'Standard Delivery', code: 'SDLV', chargeType: 'Shipping', calculationType: 'Fixed', amount: 50, isTaxable: true, status: 'Active' },
    ],
  });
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
    assert.match(host.textContent, /₹\s*50\.00/);
    assert.doesNotMatch(host.textContent, /Currency not provided/);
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

test('BrandingSettings activates the updated template version when Save branding is clicked', async () => {
  const origFileReader = globalThis.FileReader;
  if (!globalThis.FileReader && window.FileReader) globalThis.FileReader = window.FileReader;
  const origGetBranding = templateApi.getCompanyBranding;
  const origGet = templateApi.get;
  const origUploadLogo = templateApi.uploadLogo;
  const origUpdate = templateApi.update;
  const origActivate = templateApi.activate;
  let updatedPayload = null;
  let activatedArgs = null;

  const origGetSelections = templateApi.getSelections;
  const origSelectDocument = templateApi.selectDocumentTemplate;

  templateApi.getSelections = async () => ({
    invoiceTemplateId: 25,
    invoiceUseProtectedDefault: false,
    quotationTemplateId: null,
    quotationUsesDefault: true,
  });
  templateApi.selectDocumentTemplate = async () => ({
    invoiceTemplateId: 25,
    invoiceUseProtectedDefault: false,
    quotationTemplateId: null,
    quotationUsesDefault: true,
  });
  templateApi.getCompanyBranding = async () => ({
    templateId: 25,
    templateName: 'Custom Modern Brand',
    style: 'Professional',
  });
  templateApi.get = async () => ({
    id: 25,
    name: 'Custom Modern Brand',
    style: 'Professional',
    status: 2,
    isProtectedDefault: false,
    createdBy: 'TenantAdmin',
    activeVersion: {
      id: 146,
      versionNumber: 24,
      branding: { logoUrl: '', logoName: '', logoPosition: 'right', logoWidth: 96, primaryColor: '#70472f', secondaryColor: '#e9dfd5' },
      companyDetails: { companyName: 'Pirnav', addressLine1: 'Hyderabad', email: 'pradeep@pirnav.com', phone: '+91 8121076485', website: 'https://www.pirnav.com/' },
      layout: { templateDesign: 'GalleryStandard', usePirnavStandardLayout: false, showLogo: true },
      paymentInstructions: {},
      terms: {},
    },
    versions: [],
  });
  templateApi.uploadLogo = async () => ({
    logoUrl: 'data:image/png;base64,dXBkYXRlZGxvZ28=',
    fileName: 'updated-logo.png',
  });
  templateApi.update = async (id, payload) => {
    updatedPayload = payload;
    return {
      id,
      versions: [{ versionNumber: 25 }],
    };
  };
  templateApi.activate = async (id, version) => {
    activatedArgs = { id, version };
    return { id, status: 'Active' };
  };

  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  try {
    await act(async () => root.render(
      <FormDraftProvider>
        <MemoryRouter initialEntries={['/templates-branding/branding']}>
          <Routes>
            <Route path="/templates-branding/branding" element={<BrandingSettings />} />
            <Route path="/templates-branding" element={<div data-testid="template-list-route">Saved</div>} />
          </Routes>
        </MemoryRouter>
      </FormDraftProvider>
    ));
    await act(async () => new Promise((r) => setTimeout(r, 40)));

    const fileInput = host.querySelector('input[type="file"][aria-label="Upload company logo"]');
    assert.ok(fileInput, 'Logo upload input must exist in BrandingSettings');
    await act(async () => {
      Simulate.change(fileInput, {
        target: { files: [new window.File(['pngdata'], 'updated-logo.png', { type: 'image/png' })] },
      });
      await new Promise((r) => setTimeout(r, 30));
    });

    const saveBtn = [...host.querySelectorAll('button')].find((b) => b.textContent.includes('Save Changes'));
    assert.ok(saveBtn, 'Save Changes button must exist');
    await act(async () => {
      saveBtn.click();
      await new Promise((r) => setTimeout(r, 40));
    });

    assert.equal(updatedPayload.branding.logoUrl, 'data:image/png;base64,dXBkYXRlZGxvZ28=');
    assert.equal(updatedPayload.layout.showLogo, true);
    assert.deepEqual(activatedArgs, { id: 25, version: 25 });
  } finally {
    globalThis.FileReader = origFileReader;
    templateApi.getSelections = origGetSelections;
    templateApi.selectDocumentTemplate = origSelectDocument;
    templateApi.getCompanyBranding = origGetBranding;
    templateApi.get = origGet;
    templateApi.uploadLogo = origUploadLogo;
    templateApi.update = origUpdate;
    templateApi.activate = origActivate;
    await act(async () => root.unmount());
    host.remove();
    localStorage.clear();
  }
});

test('ProfileSettings Reset Default buttons reset only target branding without triggering profile validation and persist across reload', async () => {
  localStorage.setItem('billing_auth_user', JSON.stringify({
    userId: 99,
    name: 'Acme Admin new',
    email: 'admin@acme.com',
    role: 'TenantAdmin',
    tenantName: 'Acme Technologies',
    tenantId: 12,
  }));

  let serverBranding = {
    sidebarLogoUrl: 'data:image/png;base64,c2lkZWJhcg==',
    sidebarLogoName: 'pirnav.png',
    portalLogoUrl: 'data:image/png;base64,cG9ydGFs',
    portalLogoName: 'portal-custom.png',
    appBrandName: 'IBMSMS',
    appBrandSubtitle: 'INVOICE BILLING MANAGEMENT SYSTEM',
  };
  const updateCalls = [];
  let profilePostCalls = 0;

  const origGetBranding = templateApi.getCompanyBranding;
  const origUpdateBranding = templateApi.updateCompanyBranding;
  const origApiPost = apiClient.post;

  templateApi.getCompanyBranding = async () => ({
    templateId: 1,
    templateName: 'Pirnav Standard Invoice',
    branding: { ...serverBranding },
    companyDetails: { companyName: 'Pirnav Software Solutions Pvt. Ltd.', phone: '+91 8121076485' },
  });
  templateApi.updateCompanyBranding = async (payload) => {
    updateCalls.push(payload);
    serverBranding = { ...serverBranding, ...(payload?.branding || {}) };
    return {
      templateId: 1,
      templateName: 'Pirnav Standard Invoice',
      branding: { ...serverBranding },
      companyDetails: { companyName: 'Pirnav Software Solutions Pvt. Ltd.', phone: '+91 8121076485' },
    };
  };
  apiClient.post = async () => {
    profilePostCalls++;
    return { success: true };
  };

  let mounted = await mount(<ProfileSettings />);
  try {
    await act(async () => new Promise((r) => setTimeout(r, 40)));

    const resetButtons = () => [...mounted.host.querySelectorAll('button')].filter(
      (b) => b.textContent.trim() === 'Reset Default'
    );
    const initialButtons = resetButtons();
    assert.equal(initialButtons.length, 3, 'Expected Sidebar Logo, Portal Logo, and Brand Name Reset Default buttons');
    for (const btn of initialButtons) {
      assert.equal(btn.getAttribute('type'), 'button', 'Reset Default button must explicitly use type="button"');
    }

    // 1. Click Sidebar Logo Reset Default
    await act(async () => {
      initialButtons[0].click();
      await new Promise((r) => setTimeout(r, 30));
    });
    assert.deepEqual(updateCalls[0], { branding: { sidebarLogoUrl: '', sidebarLogoName: '' } });
    assert.doesNotMatch(mounted.host.textContent, /10-digit Indian mobile number/);
    assert.match(mounted.host.textContent, /Sidebar & navigation logo reset to default IBMS crest\./);
    assert.equal(profilePostCalls, 0);

    // 2. Click Portal Logo Reset Default
    await act(async () => {
      resetButtons()[0].click();
      await new Promise((r) => setTimeout(r, 30));
    });
    assert.deepEqual(updateCalls[1], { branding: { portalLogoUrl: '', portalLogoName: '' } });
    assert.doesNotMatch(mounted.host.textContent, /10-digit Indian mobile number/);
    assert.match(mounted.host.textContent, /Full portal brand logo reset to default IBMS emblem\./);

    // 3. Click Application & Sidebar Brand Name Reset Default
    await act(async () => {
      resetButtons()[0].click();
      await new Promise((r) => setTimeout(r, 30));
    });
    assert.deepEqual(updateCalls[2], { branding: { appBrandName: '', appBrandSubtitle: '' } });
    assert.doesNotMatch(mounted.host.textContent, /10-digit Indian mobile number/);
    assert.match(mounted.host.textContent, /Application brand name reset to default IBMS naming\./);

    // 4. Simulate page refresh / remount and verify default sidebar logo & reset values persist from backend
    await mounted.close();
    mounted = await mount(<ProfileSettings />);
    await act(async () => new Promise((r) => setTimeout(r, 40)));

    assert.equal(resetButtons().length, 0, 'All Reset Default buttons should remain hidden after refresh');
    assert.equal(serverBranding.sidebarLogoUrl, '');
    assert.equal(mounted.host.querySelector('[data-testid="active-brand-name"]')?.textContent.trim(), 'IBMS');
    assert.equal(profilePostCalls, 0);
  } finally {
    templateApi.getCompanyBranding = origGetBranding;
    templateApi.updateCompanyBranding = origUpdateBranding;
    apiClient.post = origApiPost;
    await mounted.close();
    localStorage.clear();
  }
});
