import { Heart } from 'lucide-react';
import { Breadcrumbs } from '../components/ui/Breadcrumbs';
import { Button } from '../components/ui/Button';
import { EmptyState, ErrorMessage, ProductSkeleton } from '../components/ui/Feedback';
import { ProductCard } from '../components/ui/ProductCard';
import { useWishlist } from '../api/hooks';
import { uk } from '../i18n/uk';
import { useNavigate } from 'react-router-dom';

export function WishlistPage() {
  const wishlist = useWishlist();
  const navigate = useNavigate();
  return <div className="min-w-0">
    <Breadcrumbs label={uk.navigation.wishlist} items={[{ label: uk.catalog.catalogBreadcrumb, to: '/catalog' }, { label: uk.navigation.wishlist }]} />
    <div className="catalog-heading"><div><p className="section-eyebrow">{uk.brand}</p><h1 className="section-title">{uk.navigation.wishlist}</h1>{wishlist.data && <p className="catalog-result-count">{wishlist.data.length} {uk.wishlist.countSuffix}</p>}</div></div>
    {wishlist.isError ? <ErrorMessage message={uk.wishlist.loadError} onRetry={() => void wishlist.refetch()} />
      : wishlist.isPending ? <div className="product-grid" role="status" aria-busy="true">{Array.from({ length: 4 }, (_, index) => <ProductSkeleton key={index} />)}</div>
        : wishlist.data.length === 0 ? <EmptyState title={uk.wishlist.empty} action={<Button variant="secondary" onClick={() => navigate('/catalog')}><Heart size={17} />{uk.catalog.backCatalog}</Button>} />
          : <section className="product-grid" aria-label={uk.navigation.wishlist}>{wishlist.data.map((product) => <ProductCard key={product.id} product={product} />)}</section>}
  </div>;
}
