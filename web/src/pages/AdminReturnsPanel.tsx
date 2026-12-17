import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getAdminReturns, reviewAdminReturn, type ReturnRequest, type ReturnStatus } from '../api/client';
import { ReturnRequestDetails } from '../components/OrderReturns';
import { Button } from '../components/ui/Button';
import { EmptyState, ErrorMessage } from '../components/ui/Feedback';
import { Pagination } from '../components/ui/Pagination';
import { uk } from '../i18n/uk';

export function AdminReturnsPanel({ apiKey, sessionVersion, page, onPageChange }: {
  apiKey: string; sessionVersion: number; page: number; onPageChange: (page: number) => void;
}) {
  const query = useQuery({
    queryKey: ['admin-returns', sessionVersion, page],
    queryFn: () => getAdminReturns(apiKey, page),
  });
  if (query.isPending) return <p role="status">{uk.common.loading}</p>;
  if (query.isError) return <ErrorMessage onRetry={() => void query.refetch()} />;
  if (query.data.items.length === 0) return <EmptyState title={uk.returns.noRequests} />;

  return <section className="space-y-4" aria-label={uk.returns.title}>
    {query.data.items.map((request) => <article className="surface-card space-y-3 p-5" key={request.id}>
      <h2 className="break-all font-bold">{uk.account.orderNumber} · {request.orderId}</h2>
      <ReturnRequestDetails request={request} />
      {request.status === 'Pending' && <ReturnDecisionForm apiKey={apiKey} requestId={request.id} />}
    </article>)}
    <Pagination page={page} pageSize={query.data.pageSize} totalCount={query.data.totalCount} onPageChange={onPageChange} />
  </section>;
}

function ReturnDecisionForm({ apiKey, requestId }: { apiKey: string; requestId: ReturnRequest['id'] }) {
  const client = useQueryClient();
  const decision = useMutation({
    mutationFn: ({ status, note }: { status: Exclude<ReturnStatus, 'Pending'>; note: string }) =>
      reviewAdminReturn(apiKey, requestId, status, note),
    onSuccess: () => Promise.all([
      client.invalidateQueries({ queryKey: ['admin-returns'] }),
      client.invalidateQueries({ queryKey: ['order-returns'] }),
    ]),
  });

  return <form className="grid gap-3 border-t border-border-soft pt-3" onSubmit={(event) => {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    const status = values.get('status') === 'Rejected' ? 'Rejected' : 'Approved';
    const note = String(values.get('note') ?? '').trim();
    if (note) decision.mutate({ status, note });
  }}>
    <select className="field max-w-xs" name="status" aria-label={uk.returns.saveDecision}>
      <option value="Approved">{uk.returns.approve}</option>
      <option value="Rejected">{uk.returns.reject}</option>
    </select>
    <label className="grid gap-2"><span className="form-label">{uk.returns.storeResponse}</span>
      <textarea className="field min-h-24" name="note" maxLength={2000} required />
    </label>
    {decision.isError && <ErrorMessage />}
    <Button type="submit" className="justify-self-start" loading={decision.isPending}>{uk.returns.saveDecision}</Button>
  </form>;
}
