import { Search } from 'lucide-react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useBrands, useCategories, useProductRatingSummaries, useProductTypes, useSemanticSearch } from '../api/hooks';
import { Breadcrumbs } from '../components/ui/Breadcrumbs';
import { Button } from '../components/ui/Button';
import { EmptyState, ErrorMessage, ProductSkeleton } from '../components/ui/Feedback';
import { ProductCard } from '../components/ui/ProductCard';
import { uk } from '../i18n/uk';
import { searchResultToProduct } from '../api/client';

export function SearchPage() {
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const query = params.get('q')?.trim() ?? '';
  const categoryId = params.get('categoryId') ?? undefined;
  const productTypeId = params.get('productTypeId') ?? undefined;
  const brand = params.get('brand') ?? undefined;
  const categories = useCategories();
  const types = useProductTypes(categoryId);
  const brands = useBrands();
  const search = useSemanticSearch(query, { categoryId, productTypeId, brand });
  const ratingSummaries = useProductRatingSummaries(search.data?.map((result) => result.productId) ?? []);
  const ratingMap = new Map((ratingSummaries.data ?? []).map((summary) => [summary.productId, summary]));
  const updateFilter = (name: string, value: string) => setParams((previous) => { const next = new URLSearchParams(previous); if (value) next.set(name, value); else next.delete(name); if (name === 'categoryId') next.delete('productTypeId'); return next; });

  return <div className="min-w-0">
    <Breadcrumbs label={uk.search.title} items={[{ label: uk.catalog.catalogBreadcrumb, to: '/catalog' }, { label: uk.search.title }]} />
    <div className="catalog-heading">
      <div>
        <p className="section-eyebrow">{uk.search.eyebrow}</p>
        <h1 className="section-title">{query ? uk.search.resultsTitle(query) : uk.search.title}</h1>
        {query && <p className="catalog-result-count" aria-live="polite">{search.isSuccess ? uk.search.resultCount(search.data.length) : uk.search.semanticHint}</p>}
      </div>
    </div>

    {query && <div className="surface-card mb-6 grid gap-3 p-4 sm:grid-cols-3">
      <label className="form-label grid gap-2"><span>{uk.catalog.category}</span><select className="field" value={categoryId ?? ''} onChange={(event) => updateFilter('categoryId', event.target.value)}><option value="">{uk.catalog.allCategories}</option>{categories.data?.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
      <label className="form-label grid gap-2"><span>{uk.search.productType}</span><select className="field" value={productTypeId ?? ''} onChange={(event) => updateFilter('productTypeId', event.target.value)}><option value="">{uk.search.allTypes}</option>{types.data?.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
      <label className="form-label grid gap-2"><span>{uk.search.brand}</span><select className="field" value={brand ?? ''} onChange={(event) => updateFilter('brand', event.target.value)}><option value="">{uk.search.allBrands}</option>{brands.data?.map((item) => <option key={item} value={item}>{item}</option>)}</select></label>
    </div>}

    {!query ? <EmptyState title={uk.search.enterQuery} action={<Button variant="secondary" onClick={() => navigate('/catalog')}><Search size={17} />{uk.catalog.backCatalog}</Button>} />
      : search.isError ? <ErrorMessage message={uk.search.loadError} onRetry={() => void search.refetch()} />
        : search.isPending ? <div className="product-grid" role="status" aria-label={uk.common.loading} aria-busy="true">{Array.from({ length: 8 }, (_, index) => <ProductSkeleton key={index} />)}</div>
          : search.data.length === 0 ? <EmptyState title={uk.search.noResults} action={<Button variant="secondary" onClick={() => navigate('/catalog')}>{uk.catalog.backCatalog}</Button>} />
            : <section className="product-grid" aria-label={uk.search.resultsTitle(query)}>{search.data.map((result) => { const rating = ratingMap.get(result.productId); return <ProductCard key={result.productId} product={{ ...searchResultToProduct(result), averageRating: rating?.averageRating ?? 0, reviewCount: rating?.reviewCount ?? 0 }} />; })}</section>}
  </div>;
}
