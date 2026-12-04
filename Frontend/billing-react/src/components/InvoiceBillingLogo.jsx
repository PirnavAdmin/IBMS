import React, { useId } from 'react';
import Box from '@mui/material/Box';
import { useTheme } from '@mui/material/styles';
import { useAppBranding } from '../hooks/useAppBranding';
import './InvoiceBillingLogo.css';

const DEFAULT_LOGO = '/branding/ibms-brand.png';

export const InvoiceBillingLogo = ({ size = 24, tone = 'brand', variant = 'crest', src }) => {
  const full = variant === 'full';
  const theme = useTheme();
  const appBranding = useAppBranding();
  const onDark = tone === 'on-dark' || theme.palette.mode === 'dark';
  const clipId = 'ibms-logo-' + useId().replace(/:/g, '');
  const customUrl = src !== undefined
    ? src
    : (full ? appBranding.portalLogoUrl : appBranding.sidebarLogoUrl);
  const hasCustomLogo = Boolean(customUrl);
  const resolvedSrc = customUrl || DEFAULT_LOGO;

  return (
    <Box
      component="span"
      className={`ibms-logo ibms-logo--${full ? 'full' : 'crest'}`}
      aria-hidden={full ? undefined : true}
      data-tone={tone}
      data-contrast={onDark ? 'light' : 'original'}
      data-custom={hasCustomLogo ? 'true' : undefined}
      sx={{
        display: full ? 'block' : 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        width: full ? '100%' : size + 16,
        height: full ? 'auto' : size + 16,
        flexShrink: 0,
        background: 'transparent',
        borderRadius: 0,
        boxShadow: 'none',
      }}
    >
      {full ? (
        <Box
          component="img"
          src={resolvedSrc}
          alt="IBMS — Invoice & Business Management"
          width={hasCustomLogo ? undefined : 1448}
          height={hasCustomLogo ? undefined : 1086}
          decoding="async"
          draggable={false}
          sx={{ display: 'block', width: '100%', maxHeight: hasCustomLogo ? 120 : undefined, height: 'auto', objectFit: 'contain' }}
        />
      ) : hasCustomLogo ? (
        <Box
          component="img"
          src={resolvedSrc}
          alt="Workspace Logo"
          decoding="async"
          draggable={false}
          sx={{ display: 'block', width: '100%', height: '100%', objectFit: 'contain', borderRadius: '6px' }}
        />
      ) : (
        <Box
          component="svg"
          viewBox="340 40 730 680"
          focusable="false"
          aria-hidden="true"
          sx={{ display: 'block', width: '100%', height: '100%', overflow: 'hidden' }}
        >
          {/* Show the supplied monogram clearly at compact sizes; the source stays intact. */}
          <defs><clipPath id={clipId} clipPathUnits="userSpaceOnUse"><rect x="340" y="40" width="730" height="680" /></clipPath></defs>
          <g clipPath={`url(#${clipId})`}><image href={DEFAULT_LOGO} width="1448" height="1086" /></g>
        </Box>
      )}
    </Box>
  );
};
