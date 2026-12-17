import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useCatalogFacets, useCategories, useProducts, useProductTypes } from '../api/hooks';
import { Breadcrumbs } from '../components/ui/Breadcrumbs';
import { Button } from '../components/ui/Button';
import { Drawer } from '../components/ui/Dialog';
import { EmptyState, ErrorMessage, ProductSkeleton } from '../components/ui/Feedback';
import { IconButton } from '../components/ui/IconButton';
import { Pagination } from '../components/ui/Pagination';
import { ProductCard } from '../components/ui/ProductCard';
import { uk } from '../i18n/uk';
import { readCatalogState, writeCatalogState, type CatalogState } from './catalogUrlState';
import { List, SlidersHorizontal, Grid2X2, X } from 'lucide-react';
import { slugify } from '../utils/slugify';
import { RangeInput } from '../components/ui/RangeInput';

const pageSize = 12;
const viewKey = 'shoprag.catalogView';

export function CatalogPage() {
  const { categorySlug } = useParams();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const state = useMemo(() => readCatalogState(params), [params]);
  const categories = useCategories();
  const category = categories.data?.find((item) => slugify(item.name) === categorySlug);
  const categoryId = category?.id ?? params.get('categoryId') ?? undefined;
  const catalogEnabled = !categorySlug || Boolean(category);
  const validPriceRange = state.minPrice === undefined || state.maxPrice === undefined || state.minPrice <= state.maxPrice;
  const products = useProducts({ ...state, categoryId, pageSize }, catalogEnabled && validPriceRange);
  const facets = useCatalogFacets({ categoryId, productTypeId: state.productTypeId, minRating: state.minRating }, catalogEnabled);
  const productTypes = useProductTypes(categoryId);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [view, setView] = useState<'grid' | 'list'>(() => localStorage.getItem(viewKey) === 'list' ? 'list' : 'grid');
  const gridRef = useRef<HTMLElement>(null);
  const updateState = useCallback((patch: Partial<CatalogState>, replace = false) => {
    const nextState = { ...state, ...patch, page: patch.page ?? 1 };
    setParams(writeCatalogState(params, nextState), { replace });
  }, [params, setParams, state]);
  const resetFilters = () => {
    const next = writeCatalogState(params, { page: 1, sort: state.sort, inStock: false, attributes: {} });
    next.delete('minPrice'); next.delete('maxPrice'); next.delete('categoryId'); next.delete('productTypeId'); next.delete('minRating');
    if (categorySlug) navigate(`/catalog?${next.toString()}`); else setParams(next);
  };
  const selectCategory = (id: string) => {
    const next = writeCatalogState(params, { ...state, page: 1, productTypeId: undefined, attributes: {} });
    next.delete('categoryId'); next.delete('productTypeId');
    if (id) {
      const selected = categories.data?.find((item) => item.id === id);
      navigate(selected ? `/catalog/${slugify(selected.name)}?${next.toString()}` : `/catalog?${next.toString()}`);
    } else navigate(`/catalog?${next.toString()}`);
  };
  const changeView = (nextView: 'grid' | 'list') => { setView(nextView); localStorage.setItem(viewKey, nextView); };
  const toggleAttribute = (name: string, value: string) => {
    const selected = state.attributes[name] ?? [];
    const values = selected.includes(value) ? selected.filter((item) => item !== value) : [...selected, value];
    const attributes = { ...state.attributes, [name]: values };
    if (!values.length) delete attributes[name];
    updateState({ attributes });
  };

  const totalCount = products.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const visibleProducts = products.data?.items ?? [];
  const maxCatalogPrice = Math.max(100, Math.ceil(facets.data?.maxPrice ?? 0));

  useEffect(() => {
    if (validPriceRange && products.isSuccess && state.page > totalPages) updateState({ page: totalPages }, true);
  }, [validPriceRange, products.isSuccess, state.page, totalPages, updateState]);
  useEffect(() => { if (products.isSuccess && state.page > 1) gridRef.current?.scrollIntoView({ behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', block: 'start' }); }, [products.isSuccess, state.page]);

  if (categorySlug && categories.isSuccess && !category) return <EmptyState title={uk.common.notFound} action={<Button variant="secondary" onClick={() => navigate('/catalog')}>{uk.catalog.backCatalog}</Button>} />;

  const filters = <div className="catalog-filters">
    <label className="form-label grid gap-2"><span>{uk.catalog.category}</span><select className="field" value={categoryId ?? ''} disabled={categories.isPending || Boolean(categorySlug && !category)} onChange={(event) => selectCategory(event.target.value)}><option value="">{uk.catalog.allCategories}</option>{categories.data?.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
    <label className="form-label grid gap-2"><span>{uk.search.productType}</span><select className="field" value={state.productTypeId ?? ''} onChange={(event) => updateState({ productTypeId: event.target.value || undefined, attributes: {} })}><option value="">{uk.search.allTypes}</option>{productTypes.data?.map((type) => <option key={type.id} value={type.id}>{type.name}</option>)}</select></label>
    <fieldset className="grid gap-3"><legend className="form-label mb-2">{uk.catalog.priceRange}</legend><div className="grid grid-cols-2 gap-2">
      <label className="form-label grid gap-1"><span>{uk.catalog.minPrice}</span><input className="field" type="number" min="0" value={params.get('minPrice') ?? ''} onChange={(event) => updateState({ minPrice: parsePrice(event.target.value) })} /></label>
      <label className="form-label grid gap-1"><span>{uk.catalog.maxPrice}</span><input className="field" type="number" min="0" value={params.get('maxPrice') ?? ''} onChange={(event) => updateState({ maxPrice: parsePrice(event.target.value) })} /></label>
    </div><RangeInput label={uk.catalog.maxPrice} min={0} max={maxCatalogPrice} value={Math.min(state.maxPrice ?? maxCatalogPrice, maxCatalogPrice)} onChange={(value) => updateState({ maxPrice: value })} showValue={false} /></fieldset>
    <label className="catalog-checkbox"><input type="checkbox" checked={state.inStock} onChange={(event) => updateState({ inStock: event.target.checked })} /><span>{uk.catalog.inStockOnly}</span></label>
    <label className="form-label grid gap-2"><span>{uk.catalog.ratingFilter}</span><select className="field" value={state.minRating ?? ''} onChange={(event) => updateState({ minRating: event.target.value ? Number(event.target.value) : undefined })}><option value="">{uk.catalog.anyRating}</option>{[5, 4, 3, 2, 1].map((rating) => <option key={rating} value={rating}>{uk.catalog.ratingAtLeast(rating)}</option>)}</select></label>
    {facets.isError && <ErrorMessage message={uk.catalog.filtersLoadError} onRetry={() => void facets.refetch()} />}
    {facets.data?.attributes.map(({ name, values }) => {
      const selected = state.attributes[name] ?? [];
      const isColor = /колір|colour|color/i.test(name);
      return <details key={name} className="catalog-attribute-filter"><summary className="catalog-attribute-summary"><span>{name}</span><span className="catalog-attribute-count">{selected.length ? selected.length : uk.catalog.anyValue}</span></summary><div className="catalog-attribute-options">{[...values].sort().map((value) => <label key={value} className="catalog-attribute-option"><input type="checkbox" checked={selected.includes(value)} onChange={() => toggleAttribute(name, value)} />{isColor && <span className="catalog-color-swatch" style={{ background: colorSwatch(value) }} aria-hidden="true" />}<span>{value}</span></label>)}</div></details>;
    })}
    <Button variant="secondary" onClick={resetFilters}>{uk.catalog.reset}</Button>
  </div>;

  const activeChips = [
    ...(category ? [{ label: category.name, remove: () => selectCategory('') }] : []),
    ...(state.minPrice !== undefined || state.maxPrice !== undefined ? [{ label: `${state.minPrice ?? '0'} – ${state.maxPrice ?? '∞'} ₴`, remove: () => updateState({ minPrice: undefined, maxPrice: undefined }) }] : []),
    ...(state.productTypeId ? [{ label: productTypes.data?.find((type) => type.id === state.productTypeId)?.name ?? uk.search.productType, remove: () => updateState({ productTypeId: undefined, attributes: {} }) }] : []),
    ...(state.minRating ? [{ label: uk.catalog.ratingAtLeast(state.minRating), remove: () => updateState({ minRating: undefined }) }] : []),
    ...(state.inStock ? [{ label: uk.catalog.inStockOnly, remove: () => updateState({ inStock: false }) }] : []),
    ...Object.entries(state.attributes).flatMap(([name, values]) => values.map((value) => ({ label: `${name}: ${value}`, remove: () => toggleAttribute(name, value) }))),
  ];

  return <div className="min-w-0">
    <Breadcrumbs label={uk.catalog.catalogBreadcrumb} items={[{ label: uk.catalog.catalogBreadcrumb, to: '/catalog' }, ...(category ? [{ label: category.name }] : [])]} />
    <div className="catalog-heading"><div><p className="section-eyebrow">{uk.brand}</p><h1 className="section-title">{category?.name ?? uk.catalog.title}</h1>{products.isSuccess && validPriceRange && <p className="catalog-result-count" aria-live="polite">{uk.catalog.resultCount(totalCount)}</p>}</div>
      <div className="catalog-toolbar"><label className="catalog-sort"><span className="sr-only">{uk.catalog.sort}</span><select className="field" aria-label={uk.catalog.sort} value={state.sort} onChange={(event) => updateState({ sort: event.target.value as CatalogState['sort'] })}><option value="popular">{uk.catalog.sortPopular}</option><option value="newest">{uk.catalog.sortNewest}</option><option value="price-asc">{uk.catalog.sortPriceAsc}</option><option value="price-desc">{uk.catalog.sortPriceDesc}</option></select></label>
        <div className="catalog-view-switch" role="group" aria-label={uk.catalog.viewGrid}><IconButton label={uk.catalog.viewGrid} aria-pressed={view === 'grid'} onClick={() => changeView('grid')}><Grid2X2 size={19} /></IconButton><IconButton label={uk.catalog.viewList} aria-pressed={view === 'list'} onClick={() => changeView('list')}><List size={19} /></IconButton></div>
        <Button className="md:hidden" variant="secondary" onClick={() => setDrawerOpen(true)}><SlidersHorizontal size={18} />{uk.catalog.filters}</Button>
      </div>
    </div>
    <div className="catalog-layout">
      <aside className="catalog-sidebar" aria-label={uk.catalog.filters}>{filters}</aside>
      <div className="min-w-0">
        {activeChips.length > 0 && <div className="catalog-chips" aria-label={uk.catalog.activeFilters}>{activeChips.map((chip) => <button type="button" className="catalog-chip" key={chip.label} onClick={chip.remove}>{chip.label}<X aria-hidden="true" size={14} /></button>)}</div>}
        {products.isError || categories.isError ? <ErrorMessage message={uk.catalog.loadError} onRetry={() => { void products.refetch(); void categories.refetch(); }} /> : !validPriceRange ? <ErrorMessage message={uk.catalog.priceRangeError} /> : products.isPending || categories.isPending ? <div className={`product-grid ${view === 'list' ? 'product-grid-list' : ''}`} role="status" aria-label={uk.common.loading} aria-busy="true">{Array.from({ length: 8 }, (_, index) => <ProductSkeleton key={index} />)}</div>
          : visibleProducts.length === 0 ? <EmptyState title={uk.catalog.empty} action={<Button variant="secondary" onClick={resetFilters}>{uk.catalog.reset}</Button>} />
            : <><section ref={gridRef} className={`product-grid ${view === 'list' ? 'product-grid-list' : ''}`} aria-label={uk.catalog.title}>{visibleProducts.map((product) => <ProductCard key={product.id} product={product} view={view} />)}</section><Pagination page={state.page} pageSize={pageSize} totalCount={totalCount} onPageChange={(page) => updateState({ page })} /></>}
      </div>
    </div>
    <Drawer open={drawerOpen} onOpenChange={setDrawerOpen} title={uk.catalog.filters}><div className="mobile-filter-drawer">{filters}<Button onClick={() => setDrawerOpen(false)}>{uk.catalog.apply}</Button></div></Drawer>
  </div>;
}

function colorSwatch(value: string): string {
  const normalized = value.trim().toLocaleLowerCase('uk-UA');
  const colors: Record<string, string> = {
    'червоний': '#dc2626', 'червона': '#dc2626', 'червоне': '#dc2626', red: '#dc2626',
    'білий': '#fff', 'біла': '#fff', 'біле': '#fff', white: '#fff',
    'чорний': '#171717', 'чорна': '#171717', 'чорне': '#171717', black: '#171717',
    'синій': '#2563eb', 'синя': '#2563eb', 'синє': '#2563eb', blue: '#2563eb',
    'зелений': '#16a34a', 'зелена': '#16a34a', 'зелене': '#16a34a', green: '#16a34a',
    'жовтий': '#eab308', 'жовта': '#eab308', 'жовте': '#eab308', yellow: '#eab308',
    'сірий': '#737373', 'сіра': '#737373', 'сіре': '#737373', grey: '#737373', gray: '#737373',
    'рожевий': '#ec4899', 'рожева': '#ec4899', 'рожеве': '#ec4899', pink: '#ec4899',
  };
  return colors[normalized] ?? 'linear-gradient(135deg, #dbeafe, #fce7f3)';
}

function parsePrice(value: string): number | undefined {
  if (!value) return undefined;
  const number = Number(value);
  return Number.isFinite(number) && number >= 0 ? number : undefined;
}
