import { useMemo, useSyncExternalStore } from 'react';

const KEY = 'ibms_app_branding';
const EVENT_NAME = 'ibms-app-branding-updated';
const EMPTY_BRANDING = {
  sidebarLogoUrl: '',
  sidebarLogoName: '',
  portalLogoUrl: '',
  portalLogoName: '',
  appBrandName: '',
  appBrandSubtitle: '',
};

function subscribe(listener) {
  if (typeof window === 'undefined') return () => {};
  window.addEventListener('storage', listener);
  window.addEventListener(EVENT_NAME, listener);
  return () => {
    window.removeEventListener('storage', listener);
    window.removeEventListener(EVENT_NAME, listener);
  };
}

function readSnapshot() {
  if (typeof localStorage === 'undefined') return null;
  try {
    return localStorage.getItem(KEY);
  } catch {
    return null;
  }
}

export function useAppBranding() {
  const raw = useSyncExternalStore(subscribe, readSnapshot, () => null);
  return useMemo(() => {
    if (!raw) return EMPTY_BRANDING;
    try {
      const parsed = JSON.parse(raw);
      return {
        sidebarLogoUrl: parsed?.sidebarLogoUrl || '',
        sidebarLogoName: parsed?.sidebarLogoName || '',
        portalLogoUrl: parsed?.portalLogoUrl || '',
        portalLogoName: parsed?.portalLogoName || '',
        appBrandName: parsed?.appBrandName || '',
        appBrandSubtitle: parsed?.appBrandSubtitle || '',
      };
    } catch {
      return EMPTY_BRANDING;
    }
  }, [raw]);
}

export function publishAppBranding(nextBranding) {
  if (typeof localStorage === 'undefined' || typeof window === 'undefined') return;
  const payload = {
    sidebarLogoUrl: nextBranding?.sidebarLogoUrl || '',
    sidebarLogoName: nextBranding?.sidebarLogoName || '',
    portalLogoUrl: nextBranding?.portalLogoUrl || '',
    portalLogoName: nextBranding?.portalLogoName || '',
    appBrandName: nextBranding?.appBrandName || '',
    appBrandSubtitle: nextBranding?.appBrandSubtitle || '',
  };
  try {
    localStorage.setItem(KEY, JSON.stringify(payload));
  } catch {
    // Ignore storage quota errors cleanly
  }
  window.dispatchEvent(new Event(EVENT_NAME));
}
