import React, { useEffect, useMemo, useState } from 'react';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import CurrencyExchangeOutlined from '@mui/icons-material/CurrencyExchangeOutlined';
import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import { SettingsPageHeader } from './SettingsPageHeader';
import { currencyService, formatCurrencyValue } from '../../services/currencyService';
import { CURRENCY_OPTIONS } from '../../utils/currencies';
import './settings.css';

export function CurrencyConfiguration() {
  const [settings, setSettings] = useState(null);
  const [baseCurrency, setBaseCurrency] = useState('INR');
  const [rates, setRates] = useState([]);
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const [convertAmount, setConvertAmount] = useState('10000');
  const [convertTo, setConvertTo] = useState('USD');
  const [convertResult, setConvertResult] = useState(null);

  const loadData = async () => {
    setLoading(true);
    setError('');
    try {
      const cfg = await currencyService.getCompanySettings();
      setSettings(cfg);
      const code = cfg?.baseCurrencyCode || 'INR';
      setBaseCurrency(code);
      const list = await currencyService.getExchangeRates(code);
      setRates(Array.isArray(list) ? list : []);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Unable to load currency configuration.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const handleSaveBaseCurrency = async () => {
    setSaving(true);
    setError('');
    setNotice('');
    try {
      const updated = await currencyService.updateCompanyBaseCurrency(baseCurrency);
      setSettings(updated);
      setNotice(`Company base currency updated to ${updated.baseCurrencyCode}.`);
      const list = await currencyService.getExchangeRates(updated.baseCurrencyCode);
      setRates(Array.isArray(list) ? list : []);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to update base currency.');
    } finally {
      setSaving(false);
    }
  };

  const handleRefreshRates = async () => {
    setRefreshing(true);
    setError('');
    setNotice('');
    try {
      const updated = await currencyService.refreshExchangeRates({ baseCurrency });
      setRates(Array.isArray(updated) ? updated : []);
      setNotice(`Refreshed ${Array.isArray(updated) ? updated.length : 0} live exchange rates for ${baseCurrency}.`);
    } catch (err) {
      setError(err?.response?.data?.message || err?.message || 'Failed to refresh exchange rates from provider.');
    } finally {
      setRefreshing(false);
    }
  };

  const handleConvertTest = async () => {
    setError('');
    try {
      const res = await currencyService.convertAmount({
        fromCurrency: baseCurrency,
        toCurrency: convertTo,
        amount: Number(convertAmount || 0),
      });
      setConvertResult(res);
    } catch (err) {
      setConvertResult(null);
      setError(err?.response?.data?.message || err?.message || 'Unable to convert amount.');
    }
  };

  const filteredRates = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return rates;
    return rates.filter((r) =>
      String(r.targetCurrency || '').toLowerCase().includes(q) ||
      String(r.provider || '').toLowerCase().includes(q)
    );
  }, [rates, search]);

  return (
    <div className="settings-page-shell">
      <SettingsPageHeader
        icon={<CurrencyExchangeOutlined />}
        title="Currency & Exchange Rates"
        description="Configure your organization base currency and manage cached foreign exchange rates."
        actions={
          <Button
            variant="outlined"
            startIcon={<RefreshOutlined />}
            onClick={handleRefreshRates}
            disabled={loading || refreshing}
          >
            {refreshing ? 'Refreshing...' : 'Refresh Live Rates'}
          </Button>
        }
      />

      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
      {notice && <Alert severity="success" sx={{ mb: 2 }}>{notice}</Alert>}

      <div className="settings-card" style={{ padding: 20, marginBottom: 20 }}>
        <h3 style={{ marginTop: 0 }}>Company Base Currency</h3>
        <p style={{ color: '#64748b', fontSize: 13 }}>
          Products and default customer profiles use your base currency unless overridden.
          Provider: <strong>{settings?.exchangeRateProvider || 'Configurable API'}</strong> &bull;
          Cache TTL: <strong>{settings?.cacheDurationMinutes || 60} mins</strong>
        </p>
        <div style={{ display: 'flex', gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
          <TextField
            select
            size="small"
            label="Base Currency"
            value={baseCurrency}
            onChange={(e) => setBaseCurrency(e.target.value)}
            sx={{ minWidth: 260 }}
            disabled={loading || saving}
          >
            {CURRENCY_OPTIONS.map((opt) => (
              <MenuItem key={opt.value} value={opt.value}>{opt.label}</MenuItem>
            ))}
          </TextField>
          <Button
            variant="contained"
            startIcon={<SaveOutlined />}
            onClick={handleSaveBaseCurrency}
            disabled={loading || saving}
          >
            {saving ? 'Saving...' : 'Save Base Currency'}
          </Button>
        </div>
      </div>

      <div className="settings-card" style={{ padding: 20, marginBottom: 20 }}>
        <h3 style={{ marginTop: 0 }}>Quick Currency Converter Preview</h3>
        <div style={{ display: 'flex', gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
          <TextField
            size="small"
            type="number"
            label={`Amount (${baseCurrency})`}
            value={convertAmount}
            onChange={(e) => setConvertAmount(e.target.value)}
            sx={{ width: 180 }}
          />
          <TextField
            select
            size="small"
            label="Target Currency"
            value={convertTo}
            onChange={(e) => setConvertTo(e.target.value)}
            sx={{ width: 220 }}
          >
            {CURRENCY_OPTIONS.map((opt) => (
              <MenuItem key={opt.value} value={opt.value}>{opt.label}</MenuItem>
            ))}
          </TextField>
          <Button variant="outlined" onClick={handleConvertTest}>Convert</Button>
          {convertResult && (
            <Chip
              color="primary"
              label={`${formatCurrencyValue(convertResult.originalAmount, convertResult.fromCurrency)} = ${formatCurrencyValue(convertResult.convertedAmount, convertResult.toCurrency)} (1 ${convertResult.fromCurrency} = ${convertResult.exchangeRate} ${convertResult.toCurrency})`}
            />
          )}
        </div>
      </div>

      <div className="settings-card" style={{ padding: 20 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12, flexWrap: 'wrap', gap: 12 }}>
          <h3 style={{ margin: 0 }}>Cached Exchange Rates (Base: {baseCurrency})</h3>
          <TextField
            size="small"
            placeholder="Filter currency code..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
        </div>
        {filteredRates.length === 0 ? (
          <p style={{ color: '#64748b' }}>No cached exchange rates for {baseCurrency}. Click "Refresh Live Rates" above to fetch live rates.</p>
        ) : (
          <div style={{ overflowX: 'auto' }}>
            <table className="quote-list-table" style={{ width: '100%' }}>
              <thead>
                <tr>
                  <th>Target Currency</th>
                  <th>Rate (1 {baseCurrency})</th>
                  <th>Reverse Rate</th>
                  <th>Provider</th>
                  <th>Last Updated (UTC)</th>
                  <th>Status</th>
                </tr>
              </thead>
              <tbody>
                {filteredRates.map((r) => (
                  <tr key={`${r.baseCurrency}-${r.targetCurrency}`}>
                    <td><strong>{r.targetCurrency}</strong></td>
                    <td>{Number(r.rate).toFixed(6)}</td>
                    <td>{Number(r.reverseRate).toFixed(6)}</td>
                    <td>{r.provider}</td>
                    <td>{r.lastUpdatedAtUtc ? new Date(r.lastUpdatedAtUtc).toLocaleString() : '—'}</td>
                    <td>
                      <Chip
                        size="small"
                        color={r.isCached ? 'success' : 'warning'}
                        label={r.isCached ? 'Fresh' : 'Expired'}
                      />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}

export default CurrencyConfiguration;
