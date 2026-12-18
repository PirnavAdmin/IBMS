import Select from '@mui/material/Select';
import MenuItem from '@mui/material/MenuItem';
import ListSubheader from '@mui/material/ListSubheader';
import { DateRangeFilter } from '../DateRangeFilter';
import { useId, useRef, useState } from 'react';
import Refresh from '@mui/icons-material/Refresh';
import RestartAlt from '@mui/icons-material/RestartAlt';
import KeyboardArrowDown from '@mui/icons-material/KeyboardArrowDown';
import Search from '@mui/icons-material/Search';
import PublicOutlined from '@mui/icons-material/PublicOutlined';
import { defaultDashboardFiltersWithCurrency } from '../../pages/Dashboard/dashboardModel';
import { dashboardPeriods } from '../../pages/Dashboard/dashboardPeriods';
import { CountryFlag } from '../CountryFlag';
import countries from '../../data/countries195.json';

const countryByCurrency = new Map();
countries.forEach(country => {
  if (!countryByCurrency.has(country.currency)) countryByCurrency.set(country.currency, country);
});
const preferredCurrencyCountries = {
  EUR: { code: 'EU', name: 'European Union' },
  USD: { code: 'US', name: 'United States' },
  XAF: { code: 'CM', name: 'Central African CFA franc area' },
  XOF: { code: 'SN', name: 'West African CFA franc area' },
};
const CurrencyFlag = ({ code }) => {
  const country = preferredCurrencyCountries[code] || countryByCurrency.get(code);
  return country
    ? <CountryFlag code={country.code} name={country.name} width={18} height={14} />
    : <PublicOutlined className="premium-currency-globe" aria-label="International currency" />;
};
const currencyDisplayNames = typeof Intl.DisplayNames === 'function'
  ? new Intl.DisplayNames(['en'], { type: 'currency' })
  : null;

export const DashboardFilters = ({ values, onChange, onRefresh, isRefreshing, currencies = [], currency = '' }) => {
  const currencyLabelId = useId();
  const periodLabelId = useId();
  const [currencySearch, setCurrencySearch] = useState('');
  const currencySearchRef = useRef(null);
  const normalizedCurrencySearch = currencySearch.trim().toLocaleLowerCase();
  const visibleCurrencies = currencies.filter(code => {
    if (!normalizedCurrencySearch) return true;
    const countryName = preferredCurrencyCountries[code]?.name || countryByCurrency.get(code)?.name || '';
    const currencyName = currencyDisplayNames?.of(code) || '';
    return [code, currencyName, countryName].some(value => value.toLocaleLowerCase().includes(normalizedCurrencySearch));
  });
  const periods = dashboardPeriods();
  const selectedPeriod = periods.find(period => period.start === values.start && period.end === values.end)?.id || 'custom';
  const selectPeriod = id => {
    const period = periods.find(option => option.id === id);
    if (period) onChange({ ...values, start: period.start, end: period.end });
  };

  const reset = () => { onChange(defaultDashboardFiltersWithCurrency()); };

  return <section className="premium-filters" aria-label="Dashboard filters">
    <div className="premium-filter-field"><span>Date Range</span><DateRangeFilter startDate={values.start} endDate={values.end} onApply={({ startDate, endDate }) => onChange({ ...values, start: startDate, end: endDate })} dropdownIcon={<KeyboardArrowDown fontSize="small" />} modal lockScroll /></div>

    <div className="premium-filter-field premium-period-field">
      <span id={periodLabelId}>Period</span>
      <Select
        className="premium-currency-select"
        labelId={periodLabelId}
        inputProps={{ 'aria-label': 'Period' }}
        value={selectedPeriod}
        fullWidth
        size="small"
        IconComponent={KeyboardArrowDown}
        onChange={event => selectPeriod(event.target.value)}
        MenuProps={{ PaperProps: { className: 'premium-currency-menu' }, MenuListProps: { 'aria-label': 'Period options' }, marginThreshold: 8 }}
      >
        {periods.map(period => <MenuItem key={period.id} value={period.id}>{period.label}</MenuItem>)}
        {selectedPeriod === 'custom' && <MenuItem value="custom" disabled>Custom dates</MenuItem>}
      </Select>
    </div>

    <div className="premium-filter-field premium-currency-field">
      <span id={currencyLabelId}>Billing Currency</span>
      <div className="premium-currency-control">
        <Select
          className="premium-currency-select"
          labelId={currencyLabelId}
          inputProps={{ 'aria-label': 'Billing Currency' }}
          value={currency || ''}
          disabled={!currencies.length}
          displayEmpty
          fullWidth
          size="small"
          renderValue={value => value || (!currencies.length ? (isRefreshing ? 'Loading currencies...' : 'No currencies available') : <span className="premium-currency-placeholder">Select currency</span>)}
          IconComponent={KeyboardArrowDown}
          onChange={event => onChange({ ...values, currency: event.target.value })}
          onOpen={() => {
            window.setTimeout(() => currencySearchRef.current?.focus(), 0);
          }}
          MenuProps={{
            autoFocus: false,
            disableAutoFocusItem: true,
            anchorOrigin: { vertical: 'bottom', horizontal: 'left' },
            transformOrigin: { vertical: 'top', horizontal: 'left' },
            PaperProps: { className: 'premium-currency-menu' },
            MenuListProps: { 'aria-label': 'Billing Currency options' },
            marginThreshold: 8,
          }}
        >
          {currencies.length > 0 && (
            <ListSubheader className="premium-currency-search" onClick={event => event.stopPropagation()}>
              <div className="premium-currency-search-field">
                <Search aria-hidden="true" />
                <input
                  ref={currencySearchRef}
                  type="search"
                  placeholder="Search currencies..."
                  aria-label="Search billing currencies"
                  value={currencySearch}
                  onChange={event => setCurrencySearch(event.target.value)}
                  onKeyDown={event => { if (event.key !== 'Escape') event.stopPropagation(); }}
                />
              </div>
            </ListSubheader>
          )}
          {currencies.length > 0 && <MenuItem value="" disabled>Select currency</MenuItem>}
          {!currencies.length && <MenuItem value="" disabled>{isRefreshing ? 'Loading currencies...' : 'No currencies available'}</MenuItem>}
          {visibleCurrencies.map(code => <MenuItem key={code} value={code} className="premium-currency-option"><CurrencyFlag code={code} /><span>{code}</span></MenuItem>)}
          {currencies.length > 0 && visibleCurrencies.length === 0 && <MenuItem disabled>No matching currencies</MenuItem>}
        </Select>
      </div>
    </div>

    <div className="premium-filter-actions">
    <button type="button" onClick={reset}><RestartAlt fontSize="small" />Reset</button>
    <button
      type="button"
      className="primary"
      onClick={onRefresh}
      disabled={isRefreshing}
      aria-busy={isRefreshing}
      aria-label={isRefreshing ? 'Refreshing dashboard data' : 'Refresh dashboard data'}
    >
      <Refresh fontSize="small" className={isRefreshing ? 'bd-spin' : ''} />
      {isRefreshing ? 'Refreshing...' : 'Refresh'}
    </button>
    </div>
  </section>;
};
