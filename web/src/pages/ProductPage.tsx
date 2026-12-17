import { ArrowLeft } from 'lucide-react';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useAddToCart, useProduct, useProductAttributes } from '../api/hooks';
import { resolveImageUrl } from '../api/client';
import { ProductReviewsSection } from '../components/ProductReviewsSection';
import { ErrorMessage, DetailSkeleton, EmptyState, InlineSkeleton } from '../components/ui/Feedback';
import { ProductPrice } from '../components/ProductPrice';
import { ProductActions } from '../components/ProductActions';
import { ProductDiscountTiming } from '../components/ProductDiscountTiming';
import { QuantityInput } from '../components/ui/QuantityInput';
import { uk } from '../i18n/uk';

export function ProductPage() {
  const { id = '' } = useParams();
  const product = useProduct(id);
  const attributes = useProductAttributes(id);
  const addToCart = useAddToCart();
  const [quantity, setQuantity] = useState(1);

  if (product.isPending) return <DetailSkeleton />;
  if (product.isError) return <ErrorMessage onRetry={() => void product.refetch()} />;
  const item = product.data;
  const inStock = item.stockQuantity > 0;

  return <div className="min-w-0">
    <Link className="focus-ring mb-6 inline-flex min-h-11 items-center gap-2 rounded-control font-semibold text-teal-800 underline-offset-4 hover:underline" to="/catalog"><ArrowLeft aria-hidden="true" className="size-4" />{uk.common.backToCatalog}</Link>
    <div className="product-layout">
      <div className="surface-card overflow-hidden"><img className="product-image" src={resolveImageUrl(item.imageUrl) ?? '/placeholder-product.svg'} alt={item.name || uk.common.placeholderAlt} /></div>
      <div className="surface-card min-w-0 p-5 md:p-8">
        <p className="section-eyebrow break-all">{[item.productTypeName, item.brand, item.sku].filter(Boolean).join(' · ')}</p><h1 className="section-title break-words">{item.name}</h1>
        <div className="mt-5"><ProductPrice price={item.price} originalPrice={item.originalPrice} badge /></div>
        <ProductDiscountTiming product={item} />
        <p className={`mt-4 text-sm font-semibold ${inStock ? 'text-emerald-700' : 'text-rose-700'}`}>
          {inStock ? uk.product.inStock : uk.product.outOfStock} · {uk.common.stock}: {item.stockQuantity}
        </p>
        <h2 className="mt-8 text-lg font-bold">{uk.product.details}</h2><p className="mt-2 whitespace-pre-line leading-7 text-muted">{item.description}</p>
        {inStock && <div className="mt-7 flex flex-wrap items-center gap-4"><QuantityInput value={quantity} onChange={setQuantity} max={Math.min(item.stockQuantity, 99)} /><button type="button" className="button-primary" disabled={addToCart.isPending} onClick={() => addToCart.mutate({ productId: item.id, quantity })}>{addToCart.isPending ? uk.common.loading : uk.product.addToCart}</button></div>}
        <ProductActions product={item} />
        {addToCart.isSuccess && <p className="mt-3 text-sm font-semibold text-emerald-700" role="status">{uk.product.added}</p>}
        {addToCart.isError && <div className="mt-4"><ErrorMessage onRetry={() => addToCart.mutate({ productId: item.id, quantity })} /></div>}
        <section className="mt-9 min-w-0" aria-labelledby="attributes-heading" aria-busy={attributes.isPending}>
          <h2 id="attributes-heading" className="text-lg font-bold">{uk.product.attributes}</h2>
          {attributes.isError ? <div className="mt-3"><ErrorMessage onRetry={() => void attributes.refetch()} /></div>
            : attributes.isPending ? <InlineSkeleton />
              : attributes.data.length === 0 ? <div className="mt-3"><EmptyState title={uk.product.noAttributes} /></div>
                : <div className="mt-3 overflow-x-auto rounded-control border border-border-soft"><table className="w-full min-w-0 text-left text-sm"><thead className="bg-page"><tr><th scope="col" className="px-3 py-3 md:px-4">{uk.product.attribute}</th><th scope="col" className="px-3 py-3 md:px-4">{uk.product.value}</th></tr></thead><tbody>{attributes.data.map((attribute) => <tr className="border-t border-border-soft" key={attribute.name}><th scope="row" className="px-3 py-3 font-medium text-text md:px-4">{attribute.name}</th><td className="break-words px-3 py-3 text-muted md:px-4">{attribute.value}</td></tr>)}</tbody></table></div>}
        </section>
      </div>
    </div>
    <ProductReviewsSection productId={item.id} />
  </div>;
}
