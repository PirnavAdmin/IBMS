import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import test from 'node:test';

const repoRoot = path.resolve(import.meta.dirname, '..', '..', '..');

test('AppRoutes registers /accept-invitation/:token as a public route', () => {
  const routesSource = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/routes/AppRoutes.jsx'),
    'utf8'
  );
  assert.match(routesSource, /AcceptInvitation/);
  assert.match(routesSource, /path="\/accept-invitation\/:token"/);
});

test('customerApi exposes invitation management and public acceptance endpoints', () => {
  const endpointsSource = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-api-client/endpoints.js'),
    'utf8'
  );
  const apiSource = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-api-client/customerApi.js'),
    'utf8'
  );

  for (const needle of ['INVITATIONS:', 'RESEND_INVITATION:', 'REVOKE_INVITATION:', 'PUBLIC_INVITATION:', 'ACCEPT_INVITATION:']) {
    assert.ok(endpointsSource.includes(needle), `Missing ${needle} in endpoints.js`);
  }

  for (const method of [
    'getCustomerInvitations',
    'createCustomerInvitation',
    'resendCustomerInvitation',
    'revokeCustomerInvitation',
    'validateCustomerInvitation',
    'acceptCustomerInvitation',
  ]) {
    assert.ok(apiSource.includes(`${method}:`), `Missing ${method} in customerApi.js`);
  }
});

test('CustomerListPage integrates Invite Customer modal and Invitations tracking panel', () => {
  const pageSource = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/pages/Customers/pages/CustomerListPage.jsx'),
    'utf8'
  );
  assert.ok(pageSource.includes('InviteCustomerModal'));
  assert.ok(pageSource.includes('CustomerInvitationsPanel'));
  assert.ok(pageSource.includes('Invite Customer'));
});

test('loginDestination routes Customer portal users directly to /portal/products and preserves TenantAdmin /dashboard', () => {
  const accessSource = fs.readFileSync(
    path.join(repoRoot, 'Frontend/billing-react/src/pages/Platform/platformAccess.js'),
    'utf8'
  );
  assert.ok(accessSource.includes("isCustomerPortalRole(user) ? '/portal/products' : '/dashboard'"));
});
