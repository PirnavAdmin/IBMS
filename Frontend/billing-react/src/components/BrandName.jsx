import { useAppBranding } from '../hooks/useAppBranding';
import './BrandName.css';

export const BRAND_FULL_NAME = 'INVOICE BILLING MANAGEMENT SYSTEM';

export function BrandName({ name, subtitle }) {
  const appBranding = useAppBranding();
  const displayTitle = (name ?? appBranding.appBrandName ?? '').trim() || 'IBMS';
  const displaySubtitle = (subtitle ?? appBranding.appBrandSubtitle ?? '').trim() || BRAND_FULL_NAME;

  return <span className="ibms-brand-name">
    <strong>{displayTitle}</strong>
    <span className="ibms-brand-full-name" title={displaySubtitle}>{displaySubtitle}</span>
  </span>;
}
