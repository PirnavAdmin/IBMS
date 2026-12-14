import { useNavbarSearch } from '../../hooks/useNavbarSearch';
import { hasPermission } from "../../utils/permissionUtils";
import { printDocument } from '../../utils/printDocument';
import { buildProductListReport } from './utils/productListReport';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { useEffect, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import Chip from '@mui/material/Chip';
import { purchaseRequestApi } from 'billing-api-client';
import Breadcrumbs from '@mui/material/Breadcrumbs';
import Button from '@mui/material/Button';
import Add from '@mui/icons-material/Add';
import Inventory2Outlined from '@mui/icons-material/Inventory2Outlined';
import PrintOutlined from '@mui/icons-material/PrintOutlined';
import { productService } from './services/productService';
import { ProductFilters } from './components/ProductFilters';
import { ProductTable } from './components/ProductTable';
import { ProductPagination } from './components/ProductPagination';
import { ProductSummaryCards } from './components/ProductSummaryCards';
import './styles/products.css';
import './styles/product-list.css';
import { useCategories } from './services/categoryService';

import { useSearchCommit } from '../../hooks/useSearchDebounce';
import { searchParams, searchInputError } from '../../utils/search';
import { getProductPageSize, saveProductPageSize } from './utils/productPageSize';

const initialParams = { search: '', category: '', status: '', type: '', pageNumber: 1, pageSize: 10, sortBy: '', sortOrder: '' };

export function ProductList() {
  const location = useLocation();
  const navigate = useNavigate();
  const [notice, setNotice] = useState(location.state?.productNotice || '');

  useEffect(() => {
    if (location.state?.productNotice) {
      setNotice(location.state.productNotice);
      navigate(location.pathname, { replace: true, state: {} });
    }
  }, [location.state, location.pathname, navigate]);

  const categoriesQuery = useCategories();
  const categories = categoriesQuery.data || [];
  const [search, setSearch] = useState('');
  useNavbarSearch(search, setSearch, 'Search products and services');
  const [params, setParams] = useState(() => ({ ...initialParams, pageSize: getProductPageSize() }));
  const [exporting, setExporting] = useState(false);
  const [exportError, setExportError] = useState('');
  useSearchCommit(search, value => setParams(previous => searchParams(previous, value)));
  const catalog = useQuery({ queryKey: ['products', 'metadata'], queryFn: ({ signal }) => productService.getCatalogMetadata({ signal }), staleTime: 60000 });
  const pendingPrQuery = useQuery({ queryKey: ['purchase-requests', 'pending-count'], queryFn: () => purchaseRequestApi.getPendingCount(), staleTime: 30000 });
  const query = useQuery({ queryKey: ['products', 'list', params], queryFn: ({ signal }) => productService.getProducts(params, { signal }), placeholderData: keepPreviousData });
  const change = patch => setParams(previous => ({ ...previous, ...patch, pageNumber: 1 }));
  const clear = () => { setSearch(''); setParams(previous => ({ ...initialParams, pageSize: previous.pageSize })); };
  const selectedCard = params.type === 'Service' ? 'services' : params.status === 'Active' && !params.type ? 'active' : params.status === 'Inactive' && !params.type ? 'inactive' : !params.status && !params.type ? 'total' : '';
  const selectCard = key => setParams(previous => ({ ...previous, status: key === 'active' ? 'Active' : key === 'inactive' ? 'Inactive' : '', type: key === 'services' ? 'Service' : '', pageNumber: 1 }));
  const active = Boolean(search || params.search || params.category || params.status || params.type || params.sortBy || params.sortOrder);
  const loading = query.isPending || catalog.isPending;
  const updating = (!searchInputError(search) && search.trim() !== params.search) || query.isFetching;
  const error = query.error || catalog.error || categoriesQuery.error;

  const exportPdf = async () => {
    if (exporting) return;
    setExporting(true); setExportError('');
    try {
      const first = await productService.getProducts({ ...params, pageNumber: 1, pageSize: 100 });
      const all = [...first.items];
      for (let pageNumber = 2; pageNumber <= Math.ceil(first.totalCount / 100); pageNumber += 1) {
        const page = await productService.getProducts({ ...params, pageNumber, pageSize: 100 });
        all.push(...page.items);
      }
      if (all.length !== first.totalCount) throw new Error('The complete filtered result set could not be retrieved.');
      const report = buildProductListReport(all, categories);
      printDocument(report);
    } catch (err) { setExportError(err?.message || 'Unable to generate the filtered report.'); }
    finally { setExporting(false); }
  };

  return <main className="product-page product-list-page">
    <Breadcrumbs aria-label="Breadcrumb"><span>Billing</span><span>Products &amp; Services</span></Breadcrumbs>
    <div style={{ display: 'flex', gap: 8, marginBottom: 14, flexWrap: 'wrap' }}>
      <Button component={Link} to="/products" variant="contained" size="small" style={{ textTransform: 'none' }}>Catalog Items</Button>
      <Button component={Link} to="/products/purchase-requests" variant="outlined" size="small" style={{ textTransform: 'none' }}>
        Product Purchase Requests
        {Number(pendingPrQuery.data) > 0 && <Chip size="small" label={pendingPrQuery.data} sx={{ ml: 1, height: 18, fontSize: 11, fontWeight: 700, bgcolor: '#FEF3C7', color: '#92400E' }} />}
      </Button>
    </div>
    <header className="product-heading"><div><span className="product-eyebrow">YOUR BILLING CATALOG</span><h1>Products &amp; Services</h1><p>Manage products and services used for billing and invoicing.</p></div><div className="product-row-actions"><Button component={Link} to="/products/categories" variant="outlined">Categories</Button><Button variant="outlined" className="billing-pdf-button" startIcon={<PrintOutlined />} disabled={exporting || loading || Boolean(error)} onClick={exportPdf}>{exporting ? 'Preparing Print...' : 'Print'}</Button>{(hasPermission('products.create') || hasPermission('products.manage')) && <Button component={Link} to="/products/new" variant="contained" startIcon={<Add />}>Add Product</Button>}</div></header>
    <FeedbackSnackbar message={notice} onClose={() => setNotice('')} />
    <ProductSummaryCards summary={catalog.data?.summary} selected={selectedCard} onSelect={selectCard} />
    {exportError && <FeedbackSnackbar message={exportError} onClose={() => setExportError('')} severity="error" />}
    <section className="product-panel" aria-label="Product list">
      <div className="product-panel-heading"><div className="product-panel-title"><span className="product-panel-icon"><Inventory2Outlined fontSize="small" /></span><div><h2>Product catalog</h2><p>Everything you bill, organized in one place.</p></div></div></div>
      <ProductFilters search={search} onSearch={setSearch} params={params} onChange={change} categories={categories} categoriesLoading={categoriesQuery.isPending || categoriesQuery.isError} active={active} onClear={clear} />
      <ProductTable items={(query.data?.items || []).map(product => ({ ...product, category: categories.find(category => String(category.id) === String(product.categoryId))?.name || product.category || '-' }))} loading={loading} error={error} params={params} onSort={sortBy => change({ sortBy, sortOrder: params.sortBy === sortBy && params.sortOrder === 'asc' ? 'desc' : 'asc' })} filtered={Boolean(params.search || params.category || params.status || params.type)} onClear={clear} onRetry={() => { query.refetch(); catalog.refetch(); categoriesQuery.refetch(); }} />
      {!loading && !error && query.data && <ProductPagination data={query.data} disabled={updating} onPage={pageNumber => setParams(previous => ({ ...previous, pageNumber }))} onPageSize={pageSize => { saveProductPageSize(pageSize); change({ pageSize }); }} />}
    </section>
  </main>;
}
