import { SearchField } from '../../../components/SearchField';
import { FilterSelectField } from '../../../components/FilterSelectField';
import { useProductSelectProps } from './ProductSelect';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import Close from '@mui/icons-material/Close';
import Search from '@mui/icons-material/Search';

const ALL_CATEGORIES = '';
const ALL_STATUSES = '';
const ALL_TYPES = '';

const SORT_OPTIONS = [
  { label: 'Recently Added', sortBy: 'createdAt', sortOrder: 'desc' },
  { label: 'Alphabetical (A – Z)', sortBy: 'name', sortOrder: 'asc' },
  { label: 'Alphabetical (Z – A)', sortBy: 'name', sortOrder: 'desc' },
  { label: 'Price: Low to High', sortBy: 'price', sortOrder: 'asc' },
  { label: 'Price: High to Low', sortBy: 'price', sortOrder: 'desc' },
  { label: 'First Added', sortBy: 'id', sortOrder: 'asc' },
  { label: 'Last Added', sortBy: 'id', sortOrder: 'desc' },
];

function getSortValue(sortBy, sortOrder) {
  const match = SORT_OPTIONS.find(o => o.sortBy === sortBy && o.sortOrder === sortOrder);
  return match ? `${match.sortBy}:${match.sortOrder}` : '';
}

export function ProductFilters({ search, onSearch, params, onChange, categories, categoriesLoading, active, onClear }) {
  const categorySelectProps = useProductSelectProps();
  const statusSelectProps = useProductSelectProps();
  const typeSelectProps = useProductSelectProps();
  const sortSelectProps = useProductSelectProps();

  const sortValue = getSortValue(params.sortBy, params.sortOrder);
  const selectedCategory = categories.find(category => String(category.id) === String(params.category));

  const handleSortChange = (value) => {
    if (!value) {
      onChange({ sortBy: '', sortOrder: '' });
      return;
    }
    const option = SORT_OPTIONS.find(o => `${o.sortBy}:${o.sortOrder}` === value);
    if (option) onChange({ sortBy: option.sortBy, sortOrder: option.sortOrder });
  };

  return <div className="product-filters">
    <SearchField className="product-search" placeholder="Name or code" size="small" inputProps={{ 'aria-label': 'Search products' }} value={search} onChange={event => onSearch(event.target.value)} InputProps={{
      startAdornment: <InputAdornment position="start"><Search fontSize="small" /></InputAdornment>,
      endAdornment: search ? <InputAdornment position="end"><IconButton size="small" aria-label="Clear search" onClick={() => onSearch('')}><Close fontSize="small" /></IconButton></InputAdornment> : null,
    }} />
    <FilterSelectField
      select
      SelectProps={{ ...sortSelectProps, displayEmpty: true }}
      inputProps={{ 'aria-label': 'Sort products' }}
      size="small"
      value={sortValue}
      onChange={event => handleSortChange(event.target.value)}
      className="product-sort-select"
    >
      <MenuItem value="">Sort By</MenuItem>
      {SORT_OPTIONS.map(o => (
        <MenuItem key={`${o.sortBy}:${o.sortOrder}`} value={`${o.sortBy}:${o.sortOrder}`}>{o.label}</MenuItem>
      ))}
    </FilterSelectField>
    <FilterSelectField select SelectProps={typeSelectProps} size="small" inputProps={{ 'aria-label': 'Filter products by type' }} value={params.type || ALL_TYPES} onChange={event => onChange({ type: event.target.value === ALL_TYPES ? '' : event.target.value })}>
      <MenuItem value={ALL_TYPES}>All Types</MenuItem><MenuItem value="Product">Products</MenuItem><MenuItem value="Service">Services</MenuItem>
    </FilterSelectField>
    <FilterSelectField className="product-category-filter" disabled={categoriesLoading} select SelectProps={{ ...categorySelectProps, SelectDisplayProps: { title: selectedCategory?.name || 'All Categories' } }} size="small" inputProps={{ 'aria-label': 'Filter products by category' }} value={params.category || ALL_CATEGORIES} onChange={event => onChange({ category: event.target.value === ALL_CATEGORIES ? '' : event.target.value })}>
      <MenuItem value={ALL_CATEGORIES}>All Categories</MenuItem>{categories.map(category => <MenuItem key={category.id} value={String(category.id)}>{category.name}</MenuItem>)}
    </FilterSelectField>
    <FilterSelectField select SelectProps={statusSelectProps} size="small" inputProps={{ 'aria-label': 'Filter products by status' }} value={params.status || ALL_STATUSES} onChange={event => onChange({ status: event.target.value === ALL_STATUSES ? '' : event.target.value })}>
      <MenuItem value={ALL_STATUSES}>All Status</MenuItem><MenuItem value="Active">Active</MenuItem><MenuItem value="Inactive">Inactive</MenuItem>
    </FilterSelectField>
    <Button disabled={!active} onClick={onClear}>Clear Filters</Button>
  </div>;
}
