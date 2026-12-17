import { Check, Heart, ShoppingBag } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useAddToCart, useWishlist } from '../../api/hooks';
import { resolveImageUrl, type Product } from '../../api/client';
import { uk } from '../../i18n/uk';
import { productPlaceholder } from '../../utils/productPlaceholder';
import { useToast } from './ToastContext';
import { ProductPrice } from '../ProductPrice';
import { CompareButton } from '../CompareButton';
import { discount, formatPercent } from '../../utils/discount';
import { Spinner } from './Spinner';
import { IconButton } from './IconButton';
import { Rating } from './Rating';

type Props = { product: Product; oldPrice?: number; view?: 'grid' | 'list' };

export function ProductCard({ product, oldPrice, view = 'grid' }: Props) {
  const addToCart = useAddToCart();
  const showToast = useToast();
  const wishlist = useWishlist();
  const wished = wishlist.data?.some((item) => item.id === product.id) ?? false;
  const [added, setAdded] = useState(false);
  const inStock = product.stockQuantity > 0;
  const imageUrl = resolveImageUrl(product.imageUrl);
  const sale = discount(product.price, product.originalPrice ?? oldPrice);
  const reviewCount = product.reviewCount ?? 0;
  const averageRating = reviewCount > 0 ? (product.averageRating ?? 0) : 0;

  const toggleWishlist = async () => {
    try { await wishlist.toggle.mutateAsync(product.id); }
    catch { showToast(uk.common.error, 'danger'); }
  };

  const add = async () => {
    try {
      await addToCart.mutateAsync({ productId: product.id, quantity: 1 });
      setAdded(true);
      window.setTimeout(() => setAdded(false), 1800);
      showToast(uk.product.added, 'success', { label: uk.cart.viewCart, to: '/cart' });
    } catch {
      showToast(uk.common.error, 'danger');
    }
  };

  return <article className={`product-card-v2 surface-card group ${view === 'list' ? 'product-card-list' : ''}`}>
    <div className="product-card-v2-media">
      <Link to={`/product/${product.id}`} aria-label={product.name} className="focus-ring product-image-link">
        <img className="product-image-primary" src={imageUrl ?? productPlaceholder(product.name, product.categoryId)} alt={product.name || uk.common.placeholderAlt} loading="lazy" decoding="async" />
        <img className="product-image-secondary" src={imageUrl ?? productPlaceholder(product.name, product.categoryId, 'secondary')} alt="" aria-hidden="true" loading="lazy" decoding="async" />
        <span className={`product-stock-badge ${inStock ? 'is-stocked' : 'is-empty'}`}>{inStock ? uk.catalog.stockBadge : uk.catalog.outOfStockBadge}</span>
        {sale && <span className="product-discount-badge">−{formatPercent(sale.percent)}%</span>}
      </Link>
      <IconButton className="product-wishlist" label={wished ? uk.catalog.wishlistRemove : uk.catalog.wishlistAdd} aria-pressed={wished} disabled={wishlist.toggle.isPending} onClick={() => void toggleWishlist()}><Heart aria-hidden="true" className={wished ? 'fill-current text-danger' : ''} size={19} /></IconButton>
      <CompareButton product={product} compact className="product-compare" />
    </div>
    <div className="product-card-v2-body">
      <Link to={`/product/${product.id}`} className="product-card-title-link focus-ring"><h3 className="product-card-title">{product.name}</h3></Link>
      {(product.productTypeName || product.brand) && <p className="text-xs font-medium text-muted">{[product.productTypeName, product.brand].filter(Boolean).join(' · ')}</p>}
      <div className="product-card-rating">
        <Rating value={averageRating} label={uk.product.ratingLabel} />
        {reviewCount > 0 && <span>{averageRating.toFixed(1)}</span>}
        <span className="text-muted" aria-hidden="true">({reviewCount})</span>
        <span className="sr-only">{uk.product.reviewCount(reviewCount)}</span>
      </div>
      {product.description && <p className="product-card-description">{product.description}</p>}
      <div className="product-card-bottom">
        <div className="product-price-row">
          <ProductPrice price={product.price} originalPrice={product.originalPrice ?? oldPrice} />
        </div>
        <button className="button-primary product-add-button" type="button" onClick={() => void add()} disabled={!inStock || addToCart.isPending} aria-label={`${uk.product.addToCart}: ${product.name}`}>
          {addToCart.isPending ? <Spinner label={uk.common.loading} /> : added ? <Check aria-hidden="true" size={18} /> : <ShoppingBag aria-hidden="true" size={18} />}
          <span>{added ? uk.product.added : uk.product.addToCart}</span>
        </button>
      </div>
    </div>
  </article>;
}
