import { Link, useNavigate } from 'react-router-dom';
import { useCart, useRemoveFromCart, useUpdateCartItem } from '../api/hooks';
import { CartSkeleton, EmptyState, ErrorMessage } from '../components/ui/Feedback';
import { PriceTag } from '../components/ui/PriceTag';
import { QuantityInput } from '../components/ui/QuantityInput';
import { uk } from '../i18n/uk';

export function CartPage() {
  const cart = useCart();
  const update = useUpdateCartItem();
  const remove = useRemoveFromCart();
  const navigate = useNavigate();

  if (cart.isPending) return <CartSkeleton />;
  if (cart.isError) return <ErrorMessage onRetry={() => void cart.refetch()} />;
  if (cart.data.items.length === 0) return <EmptyState title={uk.cart.empty} action={<Link className="button-primary" to="/catalog">{uk.cart.continueShopping}</Link>} />;
  const stockChanged = cart.data.items.some((item) => item.stockQuantity !== undefined && item.quantity > item.stockQuantity);

  return <div className="mx-auto max-w-4xl">
    <h1 className="section-title mb-7">{uk.cart.title}</h1>
    <section className="surface-card divide-y divide-border-soft overflow-hidden" aria-label={uk.cart.title}>
      {cart.data.items.map((item) => <article key={item.id} className="cart-row">
        <div className="flex min-w-0 items-center gap-4">
          <img className="size-20 shrink-0 rounded-control bg-page object-cover" src="/placeholder-product.svg" alt={item.productName || uk.common.placeholderAlt} />
          <div className="min-w-0"><Link to={`/product/${item.productId}`} className="focus-ring rounded-control font-semibold text-text hover:text-teal-800">{item.productName}</Link>
            <p className="mt-1 text-sm text-muted"><PriceTag price={item.unitPrice} /></p>
            {item.previousUnitPrice != null && <p className="text-sm">{uk.cart.priceChanged} <s><PriceTag price={item.previousUnitPrice} /></s></p>}
            {item.stockQuantity !== undefined && item.quantity > item.stockQuantity && <p className="text-sm text-danger">{uk.cart.stockRemaining(item.stockQuantity)}</p>}
          </div>
        </div>
        <QuantityInput value={item.quantity} min={item.stockQuantity === 0 ? item.quantity : 1}
          max={Math.min(99, item.stockQuantity ?? 99)}
          onChange={(quantity) => update.mutate({ id: item.id, quantity: Math.min(quantity, item.stockQuantity ?? quantity) })} />
        <div className="flex items-center justify-between gap-4 md:justify-end"><PriceTag price={item.lineTotal} className="text-lg" /><button type="button" className="focus-ring min-h-11 rounded-control px-2 text-sm font-semibold text-rose-700 underline-offset-4 hover:underline" onClick={() => remove.mutate(item.id)}>{uk.cart.remove}</button></div>
      </article>)}
    </section>
    {stockChanged && <div className="mt-4"><ErrorMessage message={uk.cart.stockChanged} /></div>}
    {update.isError && <div className="mt-4"><ErrorMessage message={uk.cart.updateError} onRetry={update.variables ? () => update.mutate(update.variables!) : undefined} /></div>}
    {remove.isError && <div className="mt-4"><ErrorMessage message={uk.cart.removeError} onRetry={remove.variables ? () => remove.mutate(remove.variables!) : undefined} /></div>}
    <div className="surface-card mt-6 flex flex-col items-stretch gap-4 p-5 md:flex-row md:items-center md:justify-between md:p-6">
      <Link to="/catalog" className="focus-ring min-h-11 self-start rounded-control py-2 font-semibold text-teal-800 underline-offset-4 hover:underline">{uk.cart.continueShopping}</Link>
      <div className="flex flex-wrap items-center justify-between gap-4 md:justify-end"><span className="font-semibold text-muted">{uk.cart.total}</span><PriceTag price={cart.data.total} className="text-2xl" /><button className="button-primary w-full md:w-auto" disabled={stockChanged || update.isPending || remove.isPending} onClick={() => navigate('/checkout')}>{uk.cart.checkout}</button></div>
    </div>
  </div>;
}
