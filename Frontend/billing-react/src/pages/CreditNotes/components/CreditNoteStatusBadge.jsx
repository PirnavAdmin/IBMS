const statusClasses = {
  Draft: 'draft',
  'Pending Approval': 'pending',
  Approved: 'approved',
  Issued: 'issued',
  'Partially Refunded': 'partial',
  Refunded: 'refunded',
  Rejected: 'rejected',
  Cancelled: 'cancelled',
};

export function CreditNoteStatusBadge({ status }) {
  const label = status || 'Draft';
  return <span className={`cn-status cn-status-${statusClasses[status] || 'draft'}`} title={label}><i /><span className="cn-status-label">{label}</span></span>;
}
