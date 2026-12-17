import { useState, type FormEvent } from 'react';
import type { Order, ReturnRequest } from '../api/client';
import { useCreateOrderReturn, useOrderReturns } from '../api/hooks';
import { uk } from '../i18n/uk';
import { Button } from './ui/Button';
import { ErrorMessage } from './ui/Feedback';

export function ReturnRequestDetails({ request }: { request: ReturnRequest }) {
  return <div className="grid gap-2">
    <p className="font-semibold">{uk.returns.statuses[request.status]}</p>
    <ul className="list-disc pl-5 text-sm">{request.items.map((item) => <li key={item.productId}>{item.productName} × {item.quantity}</li>)}</ul>
    <p className="whitespace-pre-line break-words text-sm text-muted">{request.reason}</p>
    {request.reviewNote && <p className="whitespace-pre-line break-words text-sm"><strong>{uk.returns.storeResponse} </strong>{request.reviewNote}</p>}
  </div>;
}

export function OrderReturns({ order, accessToken }: { order: Order; accessToken?: string }) {
  const requests = useOrderReturns(order.id, accessToken);
  const create = useCreateOrderReturn(order.id, accessToken);
  const [reason, setReason] = useState('');
  const [quantities, setQuantities] = useState<Record<string, number>>({});

  if (requests.isPending) return <p role="status">{uk.common.loading}</p>;
  if (requests.isError) return <ErrorMessage onRetry={() => void requests.refetch()} />;
  const eligible = order.items.map((item) => ({
    ...item,
    available: item.quantity - requests.data.filter((request) => request.status !== 'Rejected')
      .flatMap((request) => request.items).filter((line) => line.productId === item.productId)
      .reduce((quantity, line) => quantity + line.quantity, 0),
  })).filter((item) => item.available > 0);
  const selected = eligible.map(({ productId, available }) => ({ productId, quantity: Math.min(quantities[productId] ?? 0, available) }))
    .filter((item) => item.quantity > 0);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!reason.trim() || selected.length === 0) return;
    create.mutate({ reason: reason.trim(), items: selected }, {
      onSuccess: () => { setReason(''); setQuantities({}); },
      onError: () => void requests.refetch(),
    });
  }

  return <section className="surface-card grid gap-5 p-5 md:p-8" aria-labelledby="order-returns">
    <h2 id="order-returns" className="text-xl font-bold">{uk.returns.title}</h2>
    {requests.data.map((request) => <article key={request.id} className="rounded-control border border-border-soft p-3"><ReturnRequestDetails request={request} /></article>)}
    {eligible.length > 0 && <form className="grid gap-3" onSubmit={submit}>
      <p className="text-sm text-muted">{uk.returns.instructions}</p>
      {eligible.map((item) => <label key={item.productId} className="flex items-center justify-between gap-3">
        <span>{item.productName}</span>
        <input className="field w-20" type="number" min={0} max={item.available} step={1}
          value={Math.min(quantities[item.productId] ?? 0, item.available)}
          onChange={(event) => setQuantities((current) => ({ ...current, [item.productId]: Math.max(0, Number(event.target.value) || 0) }))} />
      </label>)}
      <label className="grid gap-2"><span className="form-label">{uk.returns.reason}</span>
        <textarea className="field min-h-24" maxLength={2000} value={reason} onChange={(event) => setReason(event.target.value)} required />
      </label>
      {create.isError && <ErrorMessage message={uk.returns.submitFailed} />}
      <Button className="justify-self-start" type="submit" loading={create.isPending} disabled={!reason.trim() || selected.length === 0}>{uk.returns.submit}</Button>
    </form>}
  </section>;
}
