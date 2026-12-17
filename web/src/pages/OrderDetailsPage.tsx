import { useState } from 'react';
import { Check, Circle } from 'lucide-react';
import { Link, Navigate, useLocation, useParams } from 'react-router-dom';
import { useCancelOrder, useOrder } from '../api/hooks';
import { useAuth } from '../components/AuthContext';
import { OrderReturns } from '../components/OrderReturns';
import { PaymentBreakdown } from '../components/PaymentBreakdown';
import { Badge } from '../components/ui/Badge';
import { Button } from '../components/ui/Button';
import { Modal } from '../components/ui/Dialog';
import { ErrorMessage } from '../components/ui/Feedback';
import { PriceTag } from '../components/ui/PriceTag';
import { Skeleton } from '../components/ui/Skeleton';
import { useToast } from '../components/ui/ToastContext';
import { uk } from '../i18n/uk';

const fulfillmentSteps = ['Confirmed', 'Processing', 'Shipped', 'Delivered'] as const;

export function OrderDetailsPage() {
  const { id = '' } = useParams();
  const { hash } = useLocation();
  const accessToken = new URLSearchParams(hash.slice(1)).get('access') ?? undefined;
  const order = useOrder(id, accessToken);
  const auth = useAuth();
  const cancelOrder = useCancelOrder();
  const toast = useToast();
  const [cancelDialogOpen, setCancelDialogOpen] = useState(false);

  const confirmCancellation = async () => {
    try {
      await cancelOrder.mutateAsync(id);
      setCancelDialogOpen(false);
      toast(uk.account.cancelOrderSuccess, 'success');
    } catch {
      toast(uk.account.cancelOrderFailed, 'danger');
    }
  };

  if (!id) return <Navigate to="/account" replace />;
  if (order.isPending) return <div className="mx-auto max-w-4xl space-y-4" role="status" aria-label={uk.common.loading}><Skeleton className="h-12 w-2/3" /><Skeleton className="h-48 w-full" /><Skeleton className="h-64 w-full" /></div>;
  if (order.isError || !order.data) return <div className="mx-auto max-w-2xl"><ErrorMessage message={uk.account.orderNotFound} onRetry={() => void order.refetch()} /></div>;

  const currentIndex = fulfillmentSteps.indexOf(order.data.status as typeof fulfillmentSteps[number]);
  const cancelled = order.data.status === 'Cancelled';
  return <div className="mx-auto max-w-4xl space-y-6">
    <div className="flex flex-wrap items-start justify-between gap-3">
      <div><p className="section-eyebrow">{uk.account.trackingTitle}</p><h1 className="break-all text-2xl font-extrabold tracking-tight text-text md:text-3xl">{uk.account.orderNumber} · {order.data.id}</h1><p className="mt-2 text-sm text-muted">{uk.account.orderDate}: {formatDate(order.data.createdAt)}</p></div>
      <div className="flex flex-wrap items-center gap-3"><Badge variant={cancelled ? 'danger' : order.data.status === 'Delivered' ? 'success' : 'info'}>{localizedStatus(order.data.status)}</Badge>{auth.profile && order.data.canBeCancelled && <Button type="button" variant="danger" size="sm" onClick={() => setCancelDialogOpen(true)}>{uk.account.cancelOrder}</Button>}</div>
    </div>

    <Modal open={cancelDialogOpen} onOpenChange={setCancelDialogOpen} title={uk.account.cancelOrder} description={uk.account.cancelOrderDescription}>
      <p className="text-sm text-muted">{uk.account.cancelOrderPrompt}</p>
      <div className="mt-5 flex flex-wrap justify-end gap-3"><Button type="button" variant="secondary" onClick={() => setCancelDialogOpen(false)}>{uk.account.keepOrder}</Button><Button type="button" variant="danger" loading={cancelOrder.isPending} onClick={() => void confirmCancellation()}>{uk.account.cancelOrderConfirm}</Button></div>
    </Modal>

    <section className="surface-card p-5 md:p-8" aria-labelledby="tracking-progress-title">
      <h2 id="tracking-progress-title" className="mb-7 text-xl font-bold">{uk.account.trackingProgress}</h2>
      {cancelled ? <p className="rounded-control border border-danger-soft bg-danger-soft p-4 font-medium text-danger">{uk.account.cancellationNotice}</p> : <ol className="grid grid-cols-4 gap-2" aria-label={uk.account.trackingProgress}>
        {fulfillmentSteps.map((step, index) => {
          const complete = index <= currentIndex;
          const current = index === currentIndex;
          return <li key={step} className="min-w-0 text-center" aria-current={current ? 'step' : undefined}>
            <span className={`mx-auto mb-3 grid size-9 place-items-center rounded-full ${complete ? 'bg-brand text-on-brand' : 'border border-border-soft bg-page text-subtle'}`} aria-hidden="true">
              {complete ? <Check size={17} strokeWidth={3} /> : <Circle size={15} />}
            </span>
            <span className={`block break-words text-xs sm:text-sm ${complete ? 'font-semibold text-text' : 'text-muted'}`}>{localizedStatus(step)}</span>
          </li>;
        })}
      </ol>}
    </section>

    <section className="surface-card p-5 md:p-8" aria-labelledby="status-history-title">
      <h2 id="status-history-title" className="mb-5 text-xl font-bold">{uk.account.statusHistory}</h2>
      <ol className="grid gap-4">{order.data.statusHistory.map((entry, index) => <li key={`${entry.status}-${entry.changedAt}-${index}`} className="flex items-start gap-3">
        <span className={`mt-1 size-2.5 shrink-0 rounded-full ${index === order.data.statusHistory.length - 1 ? 'bg-brand' : 'bg-subtle'}`} aria-hidden="true" />
        <div className="min-w-0 flex-1"><p className="font-semibold text-text">{localizedStatus(entry.status)}</p><time className="text-sm text-muted" dateTime={entry.changedAt}>{formatDateTime(entry.changedAt)}</time></div>
      </li>)}</ol>
    </section>

    <section className="surface-card p-5 md:p-8" aria-labelledby="order-items-title">
      <h2 id="order-items-title" className="mb-5 text-xl font-bold">{uk.account.orderItems}</h2>
      <ul className="divide-y divide-border-soft">{order.data.items.map((item) => <li key={item.productId} className="flex flex-wrap items-center justify-between gap-3 py-4 first:pt-0 last:pb-0">
        <div className="min-w-0 flex-1"><p className="break-words font-semibold">{item.productName}</p><p className="mt-1 text-sm text-muted">{formatPrice(item.unitPrice)} × {item.quantity}</p>{order.data.status === 'Delivered' && auth.profile && <Link className="focus-ring mt-2 inline-flex min-h-9 items-center font-semibold text-brand-strong underline" to={`/product/${item.productId}#reviews`}>{uk.product.leaveReview}</Link>}</div><PriceTag price={item.lineTotal} />
      </li>)}</ul>
      <div className="mt-5 border-t border-border-soft pt-5">
        {order.data.paymentMethod === 'NovaPoshtaCashOnDelivery' ? <PaymentBreakdown goodsTotal={order.data.total}
          deliveryCost={order.data.deliveryCost} fee={order.data.cashOnDeliveryFee} /> :
          <div className="flex justify-between gap-3"><span className="font-bold">{uk.cart.total}</span><PriceTag price={order.data.total} className="text-lg font-bold" /></div>}
      </div>
    </section>

    <section className="surface-card grid gap-5 p-5 sm:grid-cols-2 md:p-8">
      <div><h2 className="mb-3 font-bold">{uk.account.contactDetails}</h2><p>{order.data.recipientName}</p><p className="break-all text-muted">{order.data.email}</p><p className="text-muted">{order.data.phone}</p></div>
      <div><h2 className="mb-3 font-bold">{uk.account.shippingAddress}</h2><p className="break-words text-muted">{order.data.shippingAddress}</p></div>
    </section>
    {order.data.carrierName && order.data.trackingNumber && <section className="surface-card p-5 md:p-8" aria-labelledby="shipment-tracking-title">
      <h2 id="shipment-tracking-title" className="mb-3 text-xl font-bold">{uk.account.deliveryTracking}</h2>
      <p>{uk.account.carrier}: <span className="font-semibold">{order.data.carrierName}</span></p>
      <p className="mt-1">{uk.account.trackingNumber}: <span className="font-semibold">{order.data.trackingNumber}</span></p>
      {order.data.trackingUrl && <a className="focus-ring mt-3 inline-flex min-h-11 items-center rounded-control font-semibold text-brand-strong underline" href={order.data.trackingUrl} target="_blank" rel="noopener noreferrer">{uk.account.openTracking}</a>}
    </section>}
    {order.data.status === 'Delivered' && <OrderReturns order={order.data} accessToken={accessToken} />}
    {auth.profile && <Link to="/account" className="focus-ring inline-flex min-h-11 items-center rounded-control px-3 font-semibold text-brand-strong underline">{uk.account.orders}</Link>}
  </div>;
}

function localizedStatus(status: string): string {
  return uk.checkout.statuses[status as keyof typeof uk.checkout.statuses] ?? status;
}

function formatDate(value: string): string {
  return new Intl.DateTimeFormat('uk-UA', { dateStyle: 'medium' }).format(new Date(value));
}

function formatDateTime(value: string): string {
  return new Intl.DateTimeFormat('uk-UA', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
}

function formatPrice(value: number): string {
  return new Intl.NumberFormat('uk-UA', { style: 'currency', currency: 'UAH' }).format(value);
}
