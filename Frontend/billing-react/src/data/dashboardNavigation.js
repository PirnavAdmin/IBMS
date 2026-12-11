export const dashboardNavigation = [
  {
    label: 'Overview',
    items: [{ id: 'dashboard', label: 'Dashboard', icon: 'dashboard', route: '/dashboard' }],
  },
  {
    label: 'Billing',
    items: [
      { id: 'invoices', label: 'Invoices', icon: 'invoice', route: '/invoices', permission: 'invoices.view' },
      { id: 'quotations', label: 'Quotations', icon: 'quotation', route: '/quotations', permission: 'quotations.view' },
      { id: 'payments', label: 'Payments', icon: 'payment', route: '/payments', permission: 'payments.view' },
      { id: 'customers', label: 'Customers', icon: 'customer', route: '/customers', permission: 'customers.view' },
      { id: 'products', label: 'Products & Services', icon: 'product', route: '/products', permission: 'products.view' },
      { id: 'credit-notes', label: 'Credit Notes', icon: 'credit', route: '/credit-notes', permission: 'creditnotes.view' },
    ],
  },
  {
    label: 'Operations',
    items: [
      { id: 'background-jobs', label: 'Background Jobs', icon: 'jobs', route: '/background-jobs', permission: ['backgroundjobs.view', 'backgroundjobs.manage', 'settings.manage', 'integrations.manage'] },
      { id: 'export-jobs', label: 'Export Jobs', icon: 'exports', route: '/export-jobs', permission: ['exportjobs.view', 'exportjobs.create', 'billing.view', 'invoices.view', 'reports.view'] },
    ],
  },
  {
    label: 'Configuration & Administration',
    items: [
      { id: 'templates', label: 'Templates & Branding', icon: 'template', route: '/templates-branding', permission: ['settings.view', 'settings.manage', 'invoices.manage'] },
      { id: 'integrations', label: 'Integrations', icon: 'integration', route: '/integrations', permission: 'integrations.manage' },
      { id: 'webhooks', label: 'Webhooks', icon: 'integration', route: '/webhooks', permission: 'integrations.manage' },
      { id: 'user-role-administration', label: 'Users & Roles', icon: 'user-role', route: '/user-role-administration', permission: ['users.view', 'roles.view', 'users.assign'] },
      { id: 'activity', label: 'Audit Log', icon: 'activity', route: '/audit-activity', permission: 'audit.view' },
      { id: 'settings', label: 'Settings', icon: 'settings', route: '/settings', permission: ['settings.view', 'settings.manage'] },
    ],
  },
];

export const customerPortalNavigation = [
  {
    label: 'Overview',
    items: [
      { id: 'portal-products', label: 'Products & Services', icon: 'product', route: '/portal/products', permission: 'products.view' },
      { id: 'portal-purchase-requests', label: 'Purchase Requests', icon: 'purchase-request', route: '/portal/purchase-requests', permission: 'purchaserequests.view' },
      { id: 'portal-credit-note-requests', label: 'My Credit Note Requests', icon: 'credit', route: '/portal/credit-note-requests', permission: 'creditnotes.view' },
      { id: 'quotations', label: 'My Quotations', icon: 'quotation', route: '/quotations', permission: 'quotations.view' },
      { id: 'invoices', label: 'My Invoices', icon: 'invoice', route: '/invoices', permission: 'invoices.view' },
      { id: 'payments', label: 'My Payments', icon: 'payment', route: '/payments', permission: 'payments.view' },
    ],
  },
];
