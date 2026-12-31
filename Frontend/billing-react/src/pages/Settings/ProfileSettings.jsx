import { useEffect, useRef, useState } from 'react';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import TextField from '@mui/material/TextField';
import EditOutlined from '@mui/icons-material/EditOutlined';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import CloseOutlined from '@mui/icons-material/CloseOutlined';
import MarkEmailReadOutlined from '@mui/icons-material/MarkEmailReadOutlined';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import CloudUploadOutlined from '@mui/icons-material/CloudUploadOutlined';
import DeleteOutline from '@mui/icons-material/DeleteOutline';
import BusinessOutlined from '@mui/icons-material/BusinessOutlined';
import OpenInNewOutlined from '@mui/icons-material/OpenInNewOutlined';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import { Link } from 'react-router-dom';
import { apiClient, authApi, templateApi } from 'billing-api-client';
import { queryClient } from '../../queryClient';
import { userRoleAdministrationService } from '../UserRoleAdministration/userRoleAdministrationService';
import { getCurrentUserRoles } from '../../utils/permissionUtils';
import { getCompanyDisplayName, getDisplayName, getInitials } from '../../utils/userDisplay';
import { useCurrentUser, publishProfile } from '../../hooks/useCurrentUser';
import { publishAppBranding } from '../../hooks/useAppBranding';
import { BrandName, BRAND_FULL_NAME } from '../../components/BrandName';
import { InvoiceBillingLogo } from '../../components/InvoiceBillingLogo';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { SettingsPageHeader } from './SettingsPageHeader';
import './settings.css';

const GSTIN_PATTERN = /^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z]{1}[1-9A-Z]{1}Z[0-9A-Z]{1}$/;
const COMPANY_NAME_PATTERN = /^[\p{L}\p{M}0-9\s\-'.,()&]+$/u;

export function normalizeAndValidateCompanyName(value) {
  const normalized = String(value || '').trim();
  if (!normalized) return { normalized: '', error: 'Company / Organization name is required.' };
  if (normalized.length < 2) return { normalized, error: 'Company / Organization name must be at least 2 characters.' };
  if (normalized.length > 150) return { normalized, error: 'Company / Organization name cannot exceed 150 characters.' };
  if (!COMPANY_NAME_PATTERN.test(normalized)) {
    return { normalized, error: 'Company / Organization name contains unsupported characters.' };
  }
  return { normalized, error: '' };
}

export function normalizeAndValidateGstin(value) {
  const normalized = String(value || '').trim().toUpperCase();
  if (!normalized) return { normalized: '', error: '' };
  if (!GSTIN_PATTERN.test(normalized)) {
    return {
      normalized,
      error: 'Enter a valid 15-character GSTIN (e.g., 27AAPFU0939F1ZV).',
    };
  }
  return { normalized, error: '' };
}

function sanitizeCompanyDetailsForSave(details = {}, overrides = {}) {
  const merged = { ...(details || {}), ...(overrides || {}) };
  delete merged.company;
  delete merged.contact;
  delete merged.address;
  delete merged.registration;
  const rawPhone = String(merged.phone ?? merged.Phone ?? '').trim();
  if (rawPhone) {
    const compact = rawPhone.replace(/[\s()-]+/g, '');
    merged.phone = /^(?:\+91)?[6-9]\d{9}$/.test(compact) ? compact : '';
  }
  return merged;
}

export function ProfileSettings() {
  const user = useCurrentUser();
  const id = user?.userId ?? user?.UserId ?? user?.id ?? user?.Id;
  const [editing, setEditing] = useState(false);
  const [name, setName] = useState(user?.name || user?.Name || getDisplayName(user) || '');
  const [username, setUsername] = useState(user?.username || user?.Username || '');
  const [email, setEmail] = useState(user?.email || user?.Email || '');
  const [currentPassword, setCurrentPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [otpSent, setOtpSent] = useState(false);
  const [otp, setOtp] = useState('');
  const [otpNotice, setOtpNotice] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const locked = useRef(false);

  const savedEmail = (user?.email || user?.Email || '').trim().toLowerCase();
  const isEmailDifferent = email.trim().toLowerCase() !== savedEmail;

  useEffect(() => {
    if (!editing) {
      setName(user?.name || user?.Name || getDisplayName(user) || '');
      setUsername(user?.username || user?.Username || '');
      setEmail(user?.email || user?.Email || '');
      setCurrentPassword('');
      setOtpSent(false);
      setOtp('');
      setOtpNotice('');
    }
  }, [user, editing]);

  const canEdit = Boolean(id) && getCurrentUserRoles(user).some(value => ['admin', 'tenantadmin', 'superadmin'].includes(value.toLowerCase()));
  const role = (Array.isArray(user?.roles) ? user.roles.join(', ') : user?.role) || 'User';
  const company = getCompanyDisplayName(user);
  const [companyNameInput, setCompanyNameInput] = useState(company);
  const [draftCompanyName, setDraftCompanyName] = useState(company);
  const displayName = getDisplayName(user);
  const initials = getInitials(displayName || name);

  useEffect(() => {
    if (!editing) {
      setCompanyNameInput(company || '');
    }
  }, [company, editing]);

  const { normalized: normalizedCompanyInput, error: companyInputError } = companyNameInput.trim()
    ? normalizeAndValidateCompanyName(companyNameInput)
    : { normalized: '', error: '' };
  const trimmedUsername = username.trim().toLowerCase();
  const isUsernameValid =
    !trimmedUsername ||
    trimmedUsername === savedEmail ||
    trimmedUsername === email.trim().toLowerCase() ||
    /^[a-zA-Z0-9][a-zA-Z0-9._-]{2,49}$/.test(trimmedUsername);
  const usernameError = !isUsernameValid
    ? 'Username must be 3–50 characters (letters, numbers, dots, underscores, or hyphens) and start with a letter or number.'
    : '';

  const valid =
    name.trim().length > 0 &&
    name.trim().length <= 100 &&
    isUsernameValid &&
    /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim()) &&
    (!company || (!companyInputError && Boolean(normalizedCompanyInput)));

  const startEdit = () => {
    setName(user?.name || user?.Name || getDisplayName(user) || '');
    setUsername(user?.username || user?.Username || '');
    setEmail(user?.email || user?.Email || '');
    setCompanyNameInput(company || '');
    setCurrentPassword('');
    setShowPassword(false);
    setOtpSent(false);
    setOtp('');
    setOtpNotice('');
    setError('');
    setSaved(false);
    setEditing(true);
  };

  const cancelEdit = () => {
    setName(user?.name || user?.Name || getDisplayName(user) || '');
    setUsername(user?.username || user?.Username || '');
    setEmail(user?.email || user?.Email || '');
    setCurrentPassword('');
    setShowPassword(false);
    setOtpSent(false);
    setOtp('');
    setOtpNotice('');
    setError('');
    setEditing(false);
  };

  const handleEmailChange = (nextEmail) => {
    setEmail(nextEmail);
    setOtpSent(false);
    setOtp('');
    setOtpNotice('');
    setError('');
  };

  const handleRequestEmailChangeOtp = async () => {
    if (!currentPassword) {
      setError('Enter your current account password before verifying your new email.');
      return;
    }

    const res = await apiClient.post('/api/auth/profile/email-change/request-otp', {
      newEmail: email.trim(),
      currentPassword,
    });
    const payload = res?.data && typeof res.success !== 'boolean' ? res.data : res;
    if (!payload?.success) {
      throw new Error(payload?.message || 'Unable to verify password or send OTP.');
    }

    setOtpSent(true);
    setOtpNotice(payload.message || `A 6-digit verification OTP has been sent to ${email.trim()}.`);
  };

  const handleSave = async (e) => {
    e?.preventDefault();
    if (!canEdit || !valid || locked.current) return;
    locked.current = true;
    setBusy(true);
    setError('');
    setSaved(false);

    try {
      if (isEmailDifferent) {
        if (!otpSent) {
          await handleRequestEmailChangeOtp();
          return;
        }

        if (otp.trim().length < 6) {
          throw new Error('Enter the 6-digit verification OTP sent to your new email address.');
        }

        const confirmRes = await apiClient.post('/api/auth/profile/email-change/confirm', {
          name: name.trim(),
          username: trimmedUsername || undefined,
          newEmail: email.trim(),
          otp: otp.trim(),
        });
        const payload = confirmRes?.data && typeof confirmRes.success !== 'boolean' ? confirmRes.data : confirmRes;
        if (!payload?.success) {
          throw new Error(payload?.message || 'OTP verification failed.');
        }

        const current = authApi.getCurrentUser();
        const updatedProfile = payload.data || {};
        const updatedName = updatedProfile.name ?? updatedProfile.Name ?? name.trim();
        const updatedUsername = updatedProfile.username ?? updatedProfile.Username ?? (trimmedUsername || current?.username || '');
        const updatedEmail = updatedProfile.email ?? updatedProfile.Email ?? email.trim().toLowerCase();
        publishProfile({ ...current, name: updatedName, username: updatedUsername, email: updatedEmail });
        const updatedCompany = await persistTenantCompanyNameIfChanged(normalizedCompanyInput || company);
        publishProfile({
          ...current,
          name: updatedName,
          username: updatedUsername,
          email: updatedEmail,
          ...(updatedCompany ? { companyName: updatedCompany, tenantName: updatedCompany } : {}),
        });
        setCurrentPassword('');
        setOtpSent(false);
        setOtp('');
        setOtpNotice('');
        setEditing(false);
        setSaved(true);
        return;
      }

      if (!isEmailDifferent && !currentPassword) {
        throw new Error('Enter your current account password before saving profile changes.');
      }

      if (!isEmailDifferent) {
        const verifyRes = await apiClient.post('/api/auth/profile/verify-password', {
          currentPassword,
        });
        const verifyPayload = verifyRes?.data && typeof verifyRes.success !== 'boolean' ? verifyRes.data : verifyRes;
        if (!verifyPayload?.success) {
          throw new Error(verifyPayload?.message || 'Incorrect current password.');
        }
      }

      const account = await userRoleAdministrationService.getUser(id);
      const applicationId = account?.applicationId ?? account?.ApplicationId;
      if (typeof applicationId !== 'string' || !applicationId.trim()) {
        throw new Error('Your account application could not be loaded. Please try again.');
      }
      const result = await userRoleAdministrationService.updateUser(id, {
        name: name.trim(),
        username: trimmedUsername || undefined,
        email: email.trim(),
        applicationId,
      });
      const current = authApi.getCurrentUser();
      const updatedName = result.data?.name ?? result.data?.Name ?? name.trim();
      const updatedUsername = result.data?.username ?? result.data?.Username ?? (trimmedUsername || current?.username || '');
      const updatedEmail = result.data?.email ?? result.data?.Email ?? email.trim();
      publishProfile({ ...current, name: updatedName, username: updatedUsername, email: updatedEmail });
      const updatedCompany = await persistTenantCompanyNameIfChanged(normalizedCompanyInput || company);
      publishProfile({
        ...current,
        name: updatedName,
        username: updatedUsername,
        email: updatedEmail,
        ...(updatedCompany ? { companyName: updatedCompany, tenantName: updatedCompany } : {}),
      });
      setEditing(false);
      setSaved(true);
    } catch (failure) {
      const errors = failure.response?.data?.errors;
      const details = errors && typeof errors === 'object'
        ? Object.values(errors).flat().filter(v => typeof v === 'string' && v.trim()).join(' ')
        : '';
      const responseMsg = failure.response?.data?.message;
      setError(details || responseMsg || failure.message || 'Unable to update your profile. Please try again.');
    } finally {
      locked.current = false;
      setBusy(false);
    }
  };

  const [appLogoBusy, setAppLogoBusy] = useState('');
  const [logoNotice, setLogoNotice] = useState('');
  const [logoError, setLogoError] = useState('');
  const [sidebarLogoUrl, setSidebarLogoUrl] = useState('');
  const [sidebarLogoName, setSidebarLogoName] = useState('');
  const [portalLogoUrl, setPortalLogoUrl] = useState('');
  const [portalLogoName, setPortalLogoName] = useState('');
  const [appBrandName, setAppBrandName] = useState('');
  const [appBrandSubtitle, setAppBrandSubtitle] = useState('');
  const [editingBrandName, setEditingBrandName] = useState(false);
  const [draftBrandName, setDraftBrandName] = useState('');
  const [draftBrandSubtitle, setDraftBrandSubtitle] = useState('');
  const [companyDetails, setCompanyDetails] = useState(null);
  const [editingCompanyDetails, setEditingCompanyDetails] = useState(false);
  const [draftGstin, setDraftGstin] = useState('');
  const [companyBusy, setCompanyBusy] = useState(false);
  const [companyError, setCompanyError] = useState('');
  const [companyNotice, setCompanyNotice] = useState('');
  const [companyPassword, setCompanyPassword] = useState('');
  const [showCompanyPassword, setShowCompanyPassword] = useState(false);

  const activeBrandName = (appBrandName || '').trim() || 'IBMS';
  const activeBrandSubtitle = (appBrandSubtitle || '').trim() || BRAND_FULL_NAME;
  const isCustomBrandName = Boolean((appBrandName || '').trim() || (appBrandSubtitle || '').trim());

  const tenantKey = user?.tenantId ?? user?.tenant_id ?? user?.TenantId ?? 'current';

  const syncAppBrandingState = (nextValues) => {
    const merged = {
      sidebarLogoUrl: nextValues.sidebarLogoUrl !== undefined ? nextValues.sidebarLogoUrl : sidebarLogoUrl,
      sidebarLogoName: nextValues.sidebarLogoName !== undefined ? nextValues.sidebarLogoName : sidebarLogoName,
      portalLogoUrl: nextValues.portalLogoUrl !== undefined ? nextValues.portalLogoUrl : portalLogoUrl,
      portalLogoName: nextValues.portalLogoName !== undefined ? nextValues.portalLogoName : portalLogoName,
      appBrandName: nextValues.appBrandName !== undefined ? nextValues.appBrandName : appBrandName,
      appBrandSubtitle: nextValues.appBrandSubtitle !== undefined ? nextValues.appBrandSubtitle : appBrandSubtitle,
    };
    setSidebarLogoUrl(merged.sidebarLogoUrl);
    setSidebarLogoName(merged.sidebarLogoName);
    setPortalLogoUrl(merged.portalLogoUrl);
    setPortalLogoName(merged.portalLogoName);
    setAppBrandName(merged.appBrandName);
    setAppBrandSubtitle(merged.appBrandSubtitle);
    publishAppBranding(merged);
  };

  const applyBrandingSnapshot = (branding, nextCompanyDetails = null) => {
    if (branding) {
      syncAppBrandingState({
        sidebarLogoUrl: branding.sidebarLogoUrl ?? branding.SidebarLogoUrl ?? '',
        sidebarLogoName: branding.sidebarLogoName ?? branding.SidebarLogoName ?? '',
        portalLogoUrl: branding.portalLogoUrl ?? branding.PortalLogoUrl ?? '',
        portalLogoName: branding.portalLogoName ?? branding.PortalLogoName ?? '',
        appBrandName: branding.appBrandName ?? branding.AppBrandName ?? '',
        appBrandSubtitle: branding.appBrandSubtitle ?? branding.AppBrandSubtitle ?? '',
      });
    }
    if (nextCompanyDetails) {
      setCompanyDetails(nextCompanyDetails);
    }
  };

  useEffect(() => {
    let active = true;
    apiClient.get('/api/Auth/me', { skipAuthRedirect: true })
      .then(res => {
        if (!active) return;
        const fresh = res?.data ?? res;
        if (fresh && typeof fresh === 'object' && (fresh.userId ?? fresh.UserId)) {
          const current = authApi.getCurrentUser() || {};
          publishProfile({ ...current, ...fresh });
        }
      })
      .catch(() => {});

    const cached = queryClient.getQueryData(['company-branding', tenantKey]);
    if (cached?.branding || cached?.companyDetails) {
      applyBrandingSnapshot(cached.branding, cached.companyDetails);
    }

    templateApi.getCompanyBranding()
      .then(data => {
        if (!active) return;
        queryClient.setQueryData(['company-branding', tenantKey], data);
        if (data?.branding || data?.companyDetails) {
          applyBrandingSnapshot(data.branding, data.companyDetails);
        }
      })
      .catch(() => {});
    return () => { active = false; };
  }, [tenantKey]);

  const savedGstin = String(companyDetails?.taxId ?? companyDetails?.TaxId ?? '').trim().toUpperCase();
  const savedCompanyName = String(companyDetails?.companyName ?? company ?? '').trim();
  const { normalized: normalizedDraftGstin, error: gstinError } = normalizeAndValidateGstin(draftGstin);
  const { normalized: normalizedDraftCompanyName, error: draftCompanyError } = normalizeAndValidateCompanyName(draftCompanyName);

  const persistTenantCompanyNameIfChanged = async (nextCompanyName) => {
    const trimmed = String(nextCompanyName || '').trim();
    if (!trimmed || (trimmed === savedCompanyName && trimmed === company)) {
      return savedCompanyName || company;
    }
    const updated = await templateApi.updateCompanyBranding({
      companyDetails: sanitizeCompanyDetailsForSave(companyDetails, {
        companyName: trimmed,
      }),
    });
    const resolvedCompany = updated?.companyDetails?.companyName || trimmed;
    if (updated?.companyDetails) {
      setCompanyDetails(updated.companyDetails);
    }
    if (updated) {
      queryClient.setQueryData(['company-branding', tenantKey], updated);
    }
    queryClient.invalidateQueries({ queryKey: ['company-branding'] });
    queryClient.invalidateQueries({ queryKey: ['template-selections'] });
    queryClient.invalidateQueries({ queryKey: ['invoice'] });
    queryClient.invalidateQueries({ queryKey: ['platform-tenants'] });
    queryClient.invalidateQueries({ queryKey: ['tenants'] });
    return resolvedCompany;
  };

  const startEditCompanyDetails = () => {
    setDraftCompanyName(savedCompanyName);
    setDraftGstin(savedGstin);
    setCompanyPassword('');
    setShowCompanyPassword(false);
    setCompanyError('');
    setCompanyNotice('');
    setEditingCompanyDetails(true);
  };

  const cancelEditCompanyDetails = () => {
    setDraftCompanyName(savedCompanyName);
    setDraftGstin(savedGstin);
    setCompanyPassword('');
    setShowCompanyPassword(false);
    setCompanyError('');
    setEditingCompanyDetails(false);
  };

  const handleSaveCompanyDetails = async () => {
    if (!canEdit || companyBusy || gstinError || draftCompanyError) return;
    if (!companyPassword) {
      setCompanyError('Enter your current account password before updating company details.');
      return;
    }
    setCompanyBusy(true);
    setCompanyError('');
    setCompanyNotice('');
    try {
      const verifyRes = await apiClient.post('/api/auth/profile/verify-password', {
        currentPassword: companyPassword,
      });
      const verifyPayload = verifyRes?.data && typeof verifyRes.success !== 'boolean' ? verifyRes.data : verifyRes;
      if (!verifyPayload?.success) {
        throw new Error(verifyPayload?.message || 'Incorrect current password.');
      }
      const payloadDetails = sanitizeCompanyDetailsForSave(companyDetails, {
        companyName: normalizedDraftCompanyName,
        taxId: normalizedDraftGstin || null,
      });
      const updated = await templateApi.updateCompanyBranding({ companyDetails: payloadDetails });
      const resolvedCompany = updated?.companyDetails?.companyName || normalizedDraftCompanyName;
      if (updated?.companyDetails) {
        setCompanyDetails(updated.companyDetails);
      } else {
        setCompanyDetails(payloadDetails);
      }
      if (updated) {
        queryClient.setQueryData(['company-branding', tenantKey], updated);
      }
      const current = authApi.getCurrentUser();
      if (current && resolvedCompany) {
        publishProfile({ ...current, companyName: resolvedCompany, tenantName: resolvedCompany });
      }
      queryClient.invalidateQueries({ queryKey: ['company-branding'] });
      queryClient.invalidateQueries({ queryKey: ['template-selections'] });
      queryClient.invalidateQueries({ queryKey: ['invoice'] });
      queryClient.invalidateQueries({ queryKey: ['platform-tenants'] });
      queryClient.invalidateQueries({ queryKey: ['tenants'] });
      setEditingCompanyDetails(false);
      setCompanyNotice(
        normalizedDraftGstin
          ? `Company details updated for ${resolvedCompany} (GSTIN: ${normalizedDraftGstin}).`
          : `Company details updated for ${resolvedCompany}.`
      );
    } catch (err) {
      setCompanyError(err.message || 'Unable to update company details.');
    } finally {
      setCompanyBusy(false);
    }
  };

  const validateLogoFile = (file) => {
    if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type) && !/\.(png|jpe?g|webp)$/i.test(file.name)) {
      return 'Supported formats: PNG, JPG, JPEG, and WebP.';
    }
    if (file.size > 2 * 1024 * 1024) {
      return 'Image size exceeds the 2 MB limit.';
    }
    return '';
  };

  const handleAppLogoUpload = async (event, target) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) return;
    setLogoError('');
    setLogoNotice('');

    const fileError = validateLogoFile(file);
    if (fileError) {
      setLogoError(fileError);
      return;
    }

    setAppLogoBusy(target);
    try {
      const uploadRes = await templateApi.uploadLogo(file);
      const uploadedUrl = uploadRes?.logoUrl || uploadRes?.LogoUrl || '';
      const uploadedName = uploadRes?.fileName || uploadRes?.FileName || file.name;
      const brandingPatch = target === 'sidebar'
        ? { sidebarLogoUrl: uploadedUrl, sidebarLogoName: uploadedName }
        : { portalLogoUrl: uploadedUrl, portalLogoName: uploadedName };

      const updated = await templateApi.updateCompanyBranding({ branding: brandingPatch });
      const resolvedBranding = updated?.branding;
      if (target === 'sidebar') {
        syncAppBrandingState({
          sidebarLogoUrl: resolvedBranding?.sidebarLogoUrl || uploadedUrl,
          sidebarLogoName: resolvedBranding?.sidebarLogoName || uploadedName,
        });
      } else {
        syncAppBrandingState({
          portalLogoUrl: resolvedBranding?.portalLogoUrl || uploadedUrl,
          portalLogoName: resolvedBranding?.portalLogoName || uploadedName,
        });
      }
      if (updated?.branding) {
        queryClient.setQueryData(['company-branding', tenantKey], updated);
      }
      queryClient.invalidateQueries({ queryKey: ['company-branding'] });
      setLogoNotice(
        target === 'sidebar'
          ? 'Sidebar & navigation logo updated without modifying your invoice logo.'
          : 'Full portal brand logo updated without modifying your invoice logo.'
      );
    } catch (err) {
      setLogoError(err.message || 'Failed to update application logo.');
    } finally {
      setAppLogoBusy('');
    }
  };

  const handleResetAppLogo = async (target) => {
    setAppLogoBusy(target);
    setLogoError('');
    setLogoNotice('');
    try {
      const brandingPatch = target === 'sidebar'
        ? { sidebarLogoUrl: '', sidebarLogoName: '' }
        : { portalLogoUrl: '', portalLogoName: '' };

      const updated = await templateApi.updateCompanyBranding({ branding: brandingPatch });
      if (updated?.branding) {
        applyBrandingSnapshot(updated.branding);
        queryClient.setQueryData(['company-branding', tenantKey], updated);
      } else {
        syncAppBrandingState(brandingPatch);
      }
      queryClient.invalidateQueries({ queryKey: ['company-branding'] });
      setLogoNotice(
        target === 'sidebar'
          ? 'Sidebar & navigation logo reset to default IBMS crest.'
          : 'Full portal brand logo reset to default IBMS emblem.'
      );
    } catch (err) {
      setLogoError(err.message || 'Failed to reset application logo.');
    } finally {
      setAppLogoBusy('');
    }
  };

  const startEditBrandName = () => {
    setLogoError('');
    setLogoNotice('');
    setDraftBrandName(activeBrandName);
    setDraftBrandSubtitle(activeBrandSubtitle);
    setEditingBrandName(true);
  };

  const cancelEditBrandName = () => {
    setDraftBrandName(activeBrandName);
    setDraftBrandSubtitle(activeBrandSubtitle);
    setEditingBrandName(false);
    setLogoError('');
  };

  const handleSaveBrandName = async (resetToDefault = false) => {
    setAppLogoBusy('brand-name');
    setLogoError('');
    setLogoNotice('');
    try {
      const nextName = resetToDefault ? '' : draftBrandName.trim();
      const nextSubtitle = resetToDefault ? '' : draftBrandSubtitle.trim();
      const updated = await templateApi.updateCompanyBranding({
        branding: {
          appBrandName: nextName,
          appBrandSubtitle: nextSubtitle,
        },
      });
      if (updated?.branding) {
        applyBrandingSnapshot(updated.branding);
        queryClient.setQueryData(['company-branding', tenantKey], updated);
      } else {
        syncAppBrandingState({
          appBrandName: nextName,
          appBrandSubtitle: nextSubtitle,
        });
      }
      setEditingBrandName(false);
      queryClient.invalidateQueries({ queryKey: ['company-branding'] });
      setLogoNotice(
        resetToDefault
          ? 'Application brand name reset to default IBMS naming.'
          : 'Application brand name updated without modifying your invoice logo.'
      );
    } catch (err) {
      setLogoError(err.message || 'Failed to update application brand name.');
    } finally {
      setAppLogoBusy('');
    }
  };

  return (
    <main className="settings-page profile-settings-page">
      <SettingsPageHeader
        title="Profile Settings"
        description="Manage your personal profile, email, and workspace account preferences."
      >
        {!editing && canEdit && (
          <Button
            variant="contained"
            startIcon={<EditOutlined />}
            onClick={startEdit}
            className="profile-edit-btn"
          >
            Edit Profile
          </Button>
        )}
      </SettingsPageHeader>

      <FeedbackSnackbar
        message={saved ? 'Profile updated successfully.' : ''}
        onClose={() => setSaved(false)}
      />
      <FeedbackSnackbar
        message={companyNotice}
        onClose={() => setCompanyNotice('')}
      />
      <FeedbackSnackbar
        message={logoNotice}
        onClose={() => setLogoNotice('')}
      />
      {error && (
        <Alert severity="error" sx={{ mb: 2.5, borderRadius: 2 }} onClose={() => setError('')}>
          {error}
        </Alert>
      )}

      <div className="profile-settings-card">
        <div className="profile-card-header">
          <div className="profile-avatar-large" aria-hidden="true">
            {initials}
          </div>
          <div className="profile-identity">
            <h2 className="profile-identity-name">{displayName}</h2>
            <div className="profile-identity-tags">
              <span className="profile-role-badge">{role}</span>
              {company && <span className="profile-company-tag">{company}</span>}
              <span className="profile-status-badge">
                <CheckCircleOutline fontSize="small" /> Active
              </span>
            </div>
          </div>
        </div>

        {editing ? (
          <form onSubmit={handleSave} className="profile-edit-form">
            <div className="profile-form-grid">
              <div className="profile-form-field">
                <TextField
                  autoFocus
                  required
                  fullWidth
                  label="Full Name"
                  value={name}
                  disabled={busy}
                  inputProps={{ maxLength: 100 }}
                  onChange={event => setName(event.target.value)}
                  helperText="Enter your official name as shown on invoices and audit records."
                />
              </div>
              <div className="profile-form-field">
                <TextField
                  fullWidth
                  label="Username"
                  value={username}
                  disabled={busy || otpSent}
                  error={Boolean(usernameError)}
                  placeholder="e.g. sumanth.admin"
                  inputProps={{ maxLength: 50, 'aria-label': 'Username' }}
                  onChange={event => {
                    setUsername(event.target.value.replace(/\s/g, ''));
                    setError('');
                  }}
                  helperText={usernameError || 'You can sign in using either your email or username with the same password.'}
                />
              </div>
              <div className="profile-form-field">
                <TextField
                  required
                  fullWidth
                  label="Email Address"
                  type="email"
                  value={email}
                  disabled={busy || otpSent}
                  inputProps={{ maxLength: 254 }}
                  onChange={event => handleEmailChange(event.target.value)}
                  helperText={
                    isEmailDifferent
                      ? 'Changing your sign-in email requires your current password and OTP verification.'
                      : 'Primary email used for billing notifications and sign in.'
                  }
                />
              </div>
              <div className="profile-form-field">
                <TextField
                  required
                  fullWidth
                  label="Current Password"
                  type={showPassword ? 'text' : 'password'}
                  value={currentPassword}
                  disabled={busy || otpSent}
                  inputProps={{ 'aria-label': 'Current Password' }}
                  onChange={event => {
                    setCurrentPassword(event.target.value);
                    setError('');
                  }}
                  helperText={
                    isEmailDifferent
                      ? 'Enter your current account password to verify ownership before changing your email.'
                      : 'Enter your current account password to save profile changes.'
                  }
                  InputProps={{
                    endAdornment: (
                      <InputAdornment position="end">
                        <IconButton
                          size="small"
                          edge="end"
                          onClick={() => setShowPassword(prev => !prev)}
                          aria-label={showPassword ? 'Hide current password' : 'Show current password'}
                        >
                          {showPassword ? <VisibilityOff fontSize="small" /> : <Visibility fontSize="small" />}
                        </IconButton>
                      </InputAdornment>
                    ),
                  }}
                />
              </div>
              {isEmailDifferent && otpSent && (
                <div className="profile-form-field" style={{ gridColumn: '1 / -1' }}>
                  {otpNotice && (
                    <Alert severity="info" icon={<MarkEmailReadOutlined />} sx={{ mb: 1.5, borderRadius: 2 }}>
                      {otpNotice}
                    </Alert>
                  )}
                  <TextField
                    required
                    fullWidth
                    label="Verification OTP"
                    value={otp}
                    disabled={busy}
                    placeholder="Enter 6-digit OTP"
                    inputProps={{ maxLength: 6, inputMode: 'numeric', 'aria-label': 'Email Change OTP' }}
                    onChange={event => {
                      setOtp(event.target.value.replace(/\D/g, '').slice(0, 6));
                      setError('');
                    }}
                    helperText={`Enter the 6-digit code sent to ${email.trim()}.`}
                  />
                  <div style={{ display: 'flex', justifyContent: 'flex-end', marginTop: 6 }}>
                    <Button
                      type="button"
                      size="small"
                      disabled={busy}
                      onClick={async () => {
                        setBusy(true);
                        setError('');
                        try {
                          await handleRequestEmailChangeOtp();
                        } catch (failure) {
                          const responseMsg = failure.response?.data?.message;
                          setError(responseMsg || failure.message || 'Unable to resend OTP.');
                        } finally {
                          setBusy(false);
                        }
                      }}
                      sx={{ textTransform: 'none' }}
                    >
                      Resend OTP
                    </Button>
                  </div>
                </div>
              )}
              {(company || companyNameInput) && (
                <div className="profile-form-field">
                  <TextField
                    required
                    fullWidth
                    label="Company / Organization"
                    value={companyNameInput}
                    disabled={busy || otpSent}
                    error={Boolean(companyInputError)}
                    inputProps={{ maxLength: 150, 'aria-label': 'Company Organization' }}
                    onChange={event => {
                      setCompanyNameInput(event.target.value);
                      setError('');
                    }}
                    helperText={companyInputError || 'Updates your organization name across invoices, quotations, emails, and SuperAdmin Tenant Management.'}
                  />
                </div>
              )}
              <div className="profile-form-field">
                <TextField
                  fullWidth
                  disabled
                  label="Role"
                  value={role}
                  helperText="Role permissions are managed under Users & Roles."
                />
              </div>
            </div>

            <div className="profile-form-actions">
              <Button
                type="submit"
                variant="contained"
                disabled={
                  busy ||
                  !valid ||
                  (!otpSent && !currentPassword) ||
                  (isEmailDifferent && otpSent && otp.trim().length < 6)
                }
                startIcon={<SaveOutlined />}
                className="profile-save-btn"
              >
                {busy
                  ? (isEmailDifferent && !otpSent ? 'Sending OTP…' : 'Verifying…')
                  : (isEmailDifferent && !otpSent
                      ? 'Verify Password & Send OTP'
                      : (isEmailDifferent && otpSent ? 'Verify OTP & Save Changes' : 'Save Changes'))}
              </Button>
              <Button
                type="button"
                variant="outlined"
                disabled={busy}
                startIcon={<CloseOutlined />}
                onClick={cancelEdit}
                className="profile-cancel-btn"
              >
                Cancel
              </Button>
            </div>
          </form>
        ) : (
          <div className="profile-details-grid">
            <div className="profile-detail-item">
              <span className="profile-detail-label">Full Name</span>
              <strong className="profile-detail-value">{displayName}</strong>
            </div>
            <div className="profile-detail-item">
              <span className="profile-detail-label">Username</span>
              <strong className="profile-detail-value">{user?.username || user?.Username || 'Not set'}</strong>
            </div>
            <div className="profile-detail-item">
              <span className="profile-detail-label">Email Address</span>
              <strong className="profile-detail-value">{user?.email || user?.Email || 'Not available'}</strong>
            </div>
            {company && (
              <div className="profile-detail-item">
                <span className="profile-detail-label">Company / Organization</span>
                <strong className="profile-detail-value">{company}</strong>
              </div>
            )}
            <div className="profile-detail-item">
              <span className="profile-detail-label">Assigned Role</span>
              <strong className="profile-detail-value">{role}</strong>
            </div>
            <div className="profile-detail-item">
              <span className="profile-detail-label">User ID</span>
              <code className="profile-detail-code">{id || '—'}</code>
            </div>
            <div className="profile-detail-item">
              <span className="profile-detail-label">Account Status</span>
              <span className="profile-status-pill active">Active</span>
            </div>
          </div>
        )}
      </div>

      {/* Company Details (Tenant GSTIN) */}
      <div className="profile-settings-card" style={{ marginTop: 24 }}>
        <div className="profile-card-header" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 16 }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 16 }}>
            <div className="profile-avatar-large" style={{ background: '#5b3c28' }} aria-hidden="true">
              <BusinessOutlined />
            </div>
            <div>
              <h2 className="profile-identity-name" style={{ marginBottom: 4 }}>Company Details</h2>
              <p style={{ margin: 0, fontSize: '0.875rem', color: '#64748b' }}>
                Configure tenant tax registration details displayed on newly created invoices, previews, PDFs, printouts, and emails.
              </p>
            </div>
          </div>
          {!editingCompanyDetails && canEdit && (
            <Button
              type="button"
              variant="outlined"
              size="small"
              startIcon={<EditOutlined />}
              onClick={startEditCompanyDetails}
              className="profile-edit-btn"
            >
              Edit Company Details
            </Button>
          )}
        </div>

        {companyError && (
          <Alert severity="error" sx={{ mb: 2.5, borderRadius: 2 }} onClose={() => setCompanyError('')}>
            {companyError}
          </Alert>
        )}

        {editingCompanyDetails ? (
          <div>
            <div className="profile-form-grid">
              <div className="profile-form-field">
                <TextField
                  required
                  fullWidth
                  label="Company / Organization"
                  value={draftCompanyName}
                  disabled={companyBusy}
                  error={Boolean(draftCompanyError)}
                  inputProps={{ maxLength: 150, 'aria-label': 'Company Details Organization Name' }}
                  onChange={event => {
                    setDraftCompanyName(event.target.value);
                    setCompanyError('');
                  }}
                  helperText={draftCompanyError || 'Updates your organization name across invoices, templates, emails, and SuperAdmin.'}
                />
              </div>
              <div className="profile-form-field">
                <TextField
                  fullWidth
                  label="GSTIN"
                  placeholder="27AAPFU0939F1ZV"
                  value={draftGstin}
                  disabled={companyBusy}
                  error={Boolean(gstinError)}
                  inputProps={{ maxLength: 15, 'aria-label': 'Company GSTIN', style: { textTransform: 'uppercase' } }}
                  onChange={event => {
                    setDraftGstin(event.target.value.toUpperCase().replace(/[^0-9A-Z]/g, '').slice(0, 15));
                    setCompanyError('');
                  }}
                  helperText={gstinError || 'Optional. 15-character GSTIN shown on newly created invoices. Leave blank to hide.'}
                />
              </div>
              <div className="profile-form-field">
                <TextField
                  required
                  fullWidth
                  label="Current Password"
                  type={showCompanyPassword ? 'text' : 'password'}
                  value={companyPassword}
                  disabled={companyBusy}
                  inputProps={{ 'aria-label': 'Company Details Current Password' }}
                  onChange={event => {
                    setCompanyPassword(event.target.value);
                    setCompanyError('');
                  }}
                  helperText="Enter your current account password to save company details."
                  InputProps={{
                    endAdornment: (
                      <InputAdornment position="end">
                        <IconButton
                          size="small"
                          edge="end"
                          onClick={() => setShowCompanyPassword(prev => !prev)}
                          aria-label={showCompanyPassword ? 'Hide current password' : 'Show current password'}
                        >
                          {showCompanyPassword ? <VisibilityOff fontSize="small" /> : <Visibility fontSize="small" />}
                        </IconButton>
                      </InputAdornment>
                    ),
                  }}
                />
              </div>
            </div>
            <div className="profile-form-actions">
              <Button
                type="button"
                variant="contained"
                disabled={companyBusy || !companyPassword || Boolean(gstinError) || Boolean(draftCompanyError)}
                startIcon={<SaveOutlined />}
                onClick={handleSaveCompanyDetails}
                className="profile-save-btn"
              >
                {companyBusy ? 'Saving…' : 'Save Changes'}
              </Button>
              <Button
                type="button"
                variant="outlined"
                disabled={companyBusy}
                startIcon={<CloseOutlined />}
                onClick={cancelEditCompanyDetails}
                className="profile-cancel-btn"
              >
                Cancel
              </Button>
            </div>
          </div>
        ) : (
          <div className="profile-details-grid">
            {(companyDetails?.companyName || company) && (
              <div className="profile-detail-item">
                <span className="profile-detail-label">Company / Organization</span>
                <strong className="profile-detail-value">{companyDetails?.companyName || company}</strong>
              </div>
            )}
            <div className="profile-detail-item">
              <span className="profile-detail-label">GSTIN</span>
              <strong className="profile-detail-value" data-testid="tenant-company-gstin">
                {savedGstin || 'Not provided'}
              </strong>
            </div>
          </div>
        )}
      </div>

      {/* Company Logo & Branding Configuration */}
      <div className="profile-settings-card" style={{ marginTop: 24 }}>
        <div className="profile-card-header" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 16 }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 16 }}>
            <div className="profile-avatar-large" style={{ background: '#35271f' }} aria-hidden="true">
              <BusinessOutlined />
            </div>
            <div>
              <h2 className="profile-identity-name" style={{ marginBottom: 4 }}>Application &amp; Portal Logos</h2>
              <p style={{ margin: 0, fontSize: '0.875rem', color: '#64748b' }}>
                Customize the sidebar navigation crest and full portal emblem without changing your invoice logo (managed under All Branding Settings).
              </p>
            </div>
          </div>
          <Button
            variant="outlined"
            component={Link}
            to="/templates-branding/branding"
            endIcon={<OpenInNewOutlined />}
            size="small"
          >
            All Branding Settings
          </Button>
        </div>

        {logoError && (
          <Alert severity="error" sx={{ mb: 2.5, borderRadius: 2 }} onClose={() => setLogoError('')}>
            {logoError}
          </Alert>
        )}

        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: 20 }}>
          {[
            {
              key: 'sidebar',
              title: 'Sidebar & Navigation Logo',
              description: 'Appears in the top-left app sidebar and navigation headers.',
              url: sidebarLogoUrl,
              name: sidebarLogoName,
              variant: 'crest',
              tone: 'on-dark',
              previewBg: '#35231C',
              previewColor: '#FAF8F5',
              ariaLabel: 'Upload Sidebar Logo',
            },
            {
              key: 'portal',
              title: 'Full Brand & Payment Portal Logo',
              description: 'Appears on the payment portal, landing screens, and full brand headers.',
              url: portalLogoUrl,
              name: portalLogoName,
              variant: 'full',
              tone: 'brand',
              previewBg: '#F8F1E7',
              previewColor: '#35231C',
              ariaLabel: 'Upload Portal Logo',
            },
          ].map((slot) => {
            const busyThisSlot = appLogoBusy === slot.key;
            return (
              <div
                key={slot.key}
                style={{
                  border: '1px solid #e7dcd0',
                  borderRadius: 12,
                  padding: 16,
                  backgroundColor: '#fffdf9',
                  display: 'flex',
                  flexDirection: 'column',
                  gap: 12,
                }}
              >
                <div
                  style={{
                    borderRadius: 10,
                    padding: 14,
                    backgroundColor: slot.previewBg,
                    color: slot.previewColor,
                    minHeight: 84,
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                  }}
                >
                  <div style={{ maxWidth: slot.variant === 'full' ? 160 : undefined, display: 'flex', alignItems: 'center', gap: 10 }}>
                    <InvoiceBillingLogo
                      size={slot.variant === 'crest' ? 36 : undefined}
                      tone={slot.tone}
                      variant={slot.variant}
                      src={slot.url || undefined}
                    />
                    {slot.variant === 'crest' && (
                      <BrandName
                        name={editingBrandName ? draftBrandName : appBrandName}
                        subtitle={editingBrandName ? draftBrandSubtitle : appBrandSubtitle}
                      />
                    )}
                  </div>
                </div>

                <div>
                  <strong style={{ fontSize: '0.9rem', color: '#35271f', display: 'block' }}>{slot.title}</strong>
                  <p style={{ margin: '2px 0 0', fontSize: '0.8rem', color: '#64748b' }}>{slot.description}</p>
                  {slot.name && (
                    <span style={{ fontSize: '0.75rem', color: '#736252', wordBreak: 'break-all' }}>
                      {slot.name}
                    </span>
                  )}
                </div>

                <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginTop: 'auto' }}>
                  <Button
                    variant="outlined"
                    size="small"
                    component="label"
                    disabled={Boolean(appLogoBusy) || !canEdit}
                    startIcon={<CloudUploadOutlined />}
                  >
                    {busyThisSlot ? 'Uploading…' : slot.url ? 'Change Logo' : 'Upload Logo'}
                    <input
                      type="file"
                      hidden
                      aria-label={slot.ariaLabel}
                      accept=".png,.jpg,.jpeg,.webp,image/png,image/jpeg,image/webp"
                      onChange={(e) => handleAppLogoUpload(e, slot.key)}
                    />
                  </Button>
                  {slot.url && (
                    <Button
                      type="button"
                      variant="text"
                      size="small"
                      color="error"
                      disabled={Boolean(appLogoBusy) || !canEdit}
                      startIcon={<DeleteOutline />}
                      onClick={() => handleResetAppLogo(slot.key)}
                    >
                      Reset Default
                    </Button>
                  )}
                </div>
              </div>
            );
          })}
        </div>

        <hr style={{ border: 0, borderTop: '1px solid #eadfd4', margin: '24px 0 20px' }} />

        <div>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 12, flexWrap: 'wrap', marginBottom: 14 }}>
            <div>
              <strong style={{ fontSize: '0.95rem', color: '#35271f', display: 'block' }}>
                Application &amp; Sidebar Brand Name
              </strong>
              <p style={{ margin: '4px 0 0', fontSize: '0.825rem', color: '#64748b' }}>
                Customize the title and subtitle shown next to your sidebar logo and headers without affecting your invoice logo.
              </p>
            </div>
            {!editingBrandName && (
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                <Button
                  type="button"
                  variant="outlined"
                  size="small"
                  startIcon={<EditOutlined />}
                  disabled={Boolean(appLogoBusy) || !canEdit}
                  onClick={startEditBrandName}
                >
                  Edit Brand Name
                </Button>
                {isCustomBrandName && (
                  <Button
                    type="button"
                    variant="text"
                    size="small"
                    color="error"
                    disabled={Boolean(appLogoBusy) || !canEdit}
                    onClick={() => handleSaveBrandName(true)}
                  >
                    Reset Default
                  </Button>
                )}
              </div>
            )}
          </div>

          {!editingBrandName ? (
            <div className="profile-details-grid">
              <div className="profile-detail-item">
                <span className="profile-detail-label">Sidebar Brand Name</span>
                <span className="profile-detail-value" data-testid="active-brand-name">
                  {activeBrandName}
                </span>
              </div>
              <div className="profile-detail-item">
                <span className="profile-detail-label">Sidebar Tagline / Subtitle</span>
                <span className="profile-detail-value" data-testid="active-brand-subtitle">
                  {activeBrandSubtitle}
                </span>
              </div>
            </div>
          ) : (
            <>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 16, alignItems: 'start' }}>
                <TextField
                  size="small"
                  label="Sidebar Brand Name"
                  placeholder="IBMS"
                  value={draftBrandName}
                  onChange={(e) => setDraftBrandName(e.target.value)}
                  inputProps={{ maxLength: 40, 'aria-label': 'App Brand Name' }}
                  helperText="Short name displayed in the sidebar (e.g., ACME)."
                  disabled={Boolean(appLogoBusy) || !canEdit}
                  fullWidth
                />
                <TextField
                  size="small"
                  label="Sidebar Tagline / Subtitle"
                  placeholder={BRAND_FULL_NAME}
                  value={draftBrandSubtitle}
                  onChange={(e) => setDraftBrandSubtitle(e.target.value)}
                  inputProps={{ maxLength: 80, 'aria-label': 'App Brand Subtitle' }}
                  helperText="Subtitle shown beneath the brand name."
                  disabled={Boolean(appLogoBusy) || !canEdit}
                  fullWidth
                />
              </div>

              <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginTop: 14 }}>
                <Button
                  type="button"
                  variant="contained"
                  size="small"
                  startIcon={<SaveOutlined />}
                  disabled={Boolean(appLogoBusy) || !canEdit}
                  onClick={() => handleSaveBrandName(false)}
                  style={{ background: '#795137' }}
                >
                  {appLogoBusy === 'brand-name' ? 'Saving…' : 'Save Brand Name'}
                </Button>
                <Button
                  type="button"
                  variant="outlined"
                  size="small"
                  startIcon={<CloseOutlined />}
                  disabled={Boolean(appLogoBusy)}
                  onClick={cancelEditBrandName}
                >
                  Cancel
                </Button>
                {isCustomBrandName && (
                  <Button
                    type="button"
                    variant="text"
                    size="small"
                    color="error"
                    disabled={Boolean(appLogoBusy) || !canEdit}
                    onClick={() => handleSaveBrandName(true)}
                  >
                    Reset Default
                  </Button>
                )}
              </div>
            </>
          )}
        </div>
      </div>
    </main>
  );
}

export default ProfileSettings;

