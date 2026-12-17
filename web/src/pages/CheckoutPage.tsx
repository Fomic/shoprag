import { Check } from 'lucide-react';
import { useState } from 'react';
import { Link, Navigate, useLocation, useParams } from 'react-router-dom';
import { ApiError, type QuoteDestination } from '../api/client';
import { useCart, useCheckoutQuote, useCreateOrder, useOrder } from '../api/hooks';
import { PaymentBreakdown } from '../components/PaymentBreakdown';
import { CartSkeleton, ErrorMessage } from '../components/ui/Feedback';
import { PriceTag } from '../components/ui/PriceTag';
import { uk } from '../i18n/uk';
import { CheckoutForm, type CheckoutValues } from './CheckoutForm';

export function CheckoutPage() {
  const cart = useCart();
  const createOrder = useCreateOrder();
  const [destination, setDestination] = useState<QuoteDestination | null>(null);
  const [needsReview, setNeedsReview] = useState(false);
  const items = cart.data?.items ?? [];
  const quote = useCheckoutQuote(destination, items);
  const quoteMatchesCart = quote.data?.lines?.length === items.length && quote.data.lines.every((line) =>
    items.some((item) => item.productId === line.productId && item.quantity === line.quantity && item.unitPrice === line.unitPrice));

  const submit = (values: CheckoutValues) => {
    if (!quote.data || !quoteMatchesCart || quote.isFetching || createOrder.isPending) return;
    if (new Date(quote.data.expiresAt).getTime() <= Date.now()) {
      setNeedsReview(true);
      void quote.refetch();
      return;
    }
    setNeedsReview(false);
    createOrder.mutate({
      recipientName: values.fullName,
      email: values.email,
      phone: values.phone,
      shippingAddress: `${uk.checkout.novaPoshtaName} · ${values.cityName} · ${values.warehouseName}`,
      novaPoshtaCityRef: values.cityRef,
      novaPoshtaCityName: values.cityName,
      novaPoshtaWarehouseRef: values.warehouseRef,
      novaPoshtaWarehouseName: values.warehouseName,
      quoteToken: quote.data.token,
    }, {
      onError: (error) => {
        if (error instanceof ApiError && error.status === 409) {
          setNeedsReview(true);
          void cart.refetch();
          void quote.refetch();
        }
      },
    });
  };

  if (createOrder.isSuccess) {
    const token = createOrder.data.guestAccessToken;
    return <Navigate to={`/checkout/confirmation/${createOrder.data.id}${token ? `#access=${encodeURIComponent(token)}` : ''}`} replace />;
  }
  if (cart.isPending) return <CartSkeleton />;
  if (cart.isError) return <ErrorMessage onRetry={() => void cart.refetch()} />;
  if (cart.data.items.length === 0 && !createOrder.isPending) return <Navigate to="/cart" replace />;

  const stockChanged = cart.data.items.some((item) => item.stockQuantity !== undefined && item.quantity > item.stockQuantity);
  return <div className="checkout-layout">
    <section className="surface-card min-w-0 p-5 md:p-8">
      <p className="section-eyebrow">{uk.cart.title}</p><h1 className="section-title mb-7">{uk.checkout.title}</h1>
      <CheckoutForm onSubmit={submit} onDestinationChange={setDestination} submitting={createOrder.isPending}
        disabled={stockChanged || (destination !== null && (!quoteMatchesCart || quote.isFetching || quote.isError))} />
      {stockChanged && <div className="mt-5"><ErrorMessage message={uk.cart.stockChanged} /><Link className="button-secondary mt-3" to="/cart">{uk.cart.viewCart}</Link></div>}
      {(needsReview || (quote.data && !quoteMatchesCart && !createOrder.isPending)) && <div className="mt-5">
        <ErrorMessage message={uk.checkout.reviewUpdatedTotals} onRetry={!quoteMatchesCart ? () => void cart.refetch() : undefined} />
      </div>}
      {createOrder.isError && !needsReview && <div className="mt-5"><ErrorMessage message={uk.checkout.orderFailed} /></div>}
    </section>
    <aside className="surface-card h-fit p-5 md:p-6">
      <h2 className="text-lg font-bold">{uk.cart.total}</h2>
      <ul className="my-5 space-y-3">{items.map((item) => <li key={item.id} className="flex justify-between gap-3 text-sm">
        <span className="min-w-0 break-words text-muted">{item.productName} × {item.quantity}
          {item.previousUnitPrice != null && <span className="block font-semibold text-text">{uk.cart.priceChanged} <PriceTag price={item.previousUnitPrice} /> → <PriceTag price={item.unitPrice} /></span>}
        </span><PriceTag price={item.lineTotal} />
      </li>)}</ul>
      <div className="border-t border-border-soft pt-4" aria-live="polite">
        {quote.data && !quote.isError ? <PaymentBreakdown goodsTotal={quote.data.goodsTotal} deliveryCost={quote.data.deliveryCost} fee={quote.data.cashOnDeliveryFee} /> : <>
          <div className="flex justify-between gap-3"><span className="font-bold">{uk.checkout.goodsTotal}</span><PriceTag price={cart.data.total} className="text-lg" /></div>
          {quote.isError && !stockChanged ? <ErrorMessage message={uk.checkout.quoteFailed} onRetry={() => { void cart.refetch(); void quote.refetch(); }} />
            : <p className="mt-2 text-sm text-muted">{destination && !stockChanged ? uk.checkout.quoteLoading : uk.checkout.quoteChoosePoint}</p>}
        </>}
      </div>
    </aside>
  </div>;
}

export function OrderConfirmationPage() {
  const { orderId = '' } = useParams();
  const { hash } = useLocation();
  const token = new URLSearchParams(hash.slice(1)).get('access') ?? undefined;
  const order = useOrder(orderId, token);

  if (!orderId) return <Navigate to="/" replace />;
  if (order.isPending) return <section className="surface-card mx-auto max-w-2xl p-8 text-center" aria-busy="true">{uk.common.loading}</section>;
  if (order.isError || !order.data) return <section className="surface-card mx-auto max-w-2xl p-8 text-center"><ErrorMessage onRetry={() => void order.refetch()} /></section>;

  return <section className="surface-card mx-auto max-w-2xl p-6 text-center md:p-12">
    <span className="mx-auto grid size-16 place-items-center rounded-full bg-emerald-100 text-emerald-800" aria-hidden="true"><Check className="size-8" /></span>
    <h1 className="mt-5 text-3xl font-extrabold tracking-tight text-text">{uk.checkout.confirmation}</h1>
    <p className="mt-4 text-muted">{uk.checkout.orderNumber}: <span className="break-all font-mono font-semibold text-text">{order.data.id}</span></p>
    <p className="mt-2 text-sm text-muted">{order.data.recipientName} · {order.data.email}</p>
    <p className="mt-1 text-sm text-muted">{uk.checkout.status}: {uk.checkout.statuses[order.data.status as keyof typeof uk.checkout.statuses] ?? order.data.status}</p>
    <p className="mt-1 text-sm text-muted">{order.data.shippingAddress}</p>
    {order.data.paymentMethod === 'NovaPoshtaCashOnDelivery' && <div className="mt-5 rounded-control bg-page p-4 text-left">
      <PaymentBreakdown goodsTotal={order.data.total} deliveryCost={order.data.deliveryCost} fee={order.data.cashOnDeliveryFee} />
    </div>}
    <Link className="button-secondary mt-6" to={`/orders/${order.data.id}${token ? `#access=${encodeURIComponent(token)}` : ''}`}>{uk.account.viewOrder}</Link>
    <Link className="button-primary mt-8" to="/">{uk.checkout.backHome}</Link>
  </section>;
}
