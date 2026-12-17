import { AlertCircle, RotateCcw } from 'lucide-react';
import type { ReactNode } from 'react';
import { uk } from '../../i18n/uk';

export function Spinner() {
  return <span className="spinner" role="status" aria-label={uk.common.loading} />;
}

export function ProductSkeleton() {
  return <div className="surface-card overflow-hidden" aria-hidden="true">
    <div className="skeleton product-card-media" />
    <div className="space-y-3 p-4 md:p-5"><div className="skeleton h-5 w-3/4 rounded-control" /><div className="skeleton h-4 w-full rounded-control" /><div className="skeleton h-6 w-1/3 rounded-control" /></div>
  </div>;
}

export function CartSkeleton() {
  return <div className="space-y-3" role="status" aria-label={uk.common.loading}>
    {Array.from({ length: 2 }, (_, index) => <div className="surface-card cart-row" key={index} aria-hidden="true">
      <div className="flex items-center gap-4"><div className="skeleton size-20 shrink-0 rounded-control" /><div className="w-full space-y-2"><div className="skeleton h-5 w-2/3 rounded-control" /><div className="skeleton h-4 w-1/3 rounded-control" /></div></div>
      <div className="skeleton h-11 w-32 rounded-control" /><div className="skeleton h-7 w-28 rounded-control" />
    </div>)}
  </div>;
}

export function DetailSkeleton() {
  return <div className="product-layout" role="status" aria-label={uk.common.loading}>
    <div className="surface-card overflow-hidden"><div className="skeleton product-card-media" /></div>
    <div className="surface-card space-y-5 p-5 md:p-8" aria-hidden="true"><div className="skeleton h-4 w-1/3 rounded-control" /><div className="skeleton h-10 w-4/5 rounded-control" /><div className="skeleton h-7 w-1/3 rounded-control" /><div className="skeleton h-24 w-full rounded-control" /><div className="skeleton h-12 w-2/3 rounded-control" /></div>
  </div>;
}

export function InlineSkeleton() {
  return <div className="space-y-2 py-2" role="status" aria-label={uk.common.loading}><div className="skeleton h-4 w-3/4 rounded-control" /><div className="skeleton h-4 w-1/2 rounded-control" /></div>;
}

export function ErrorMessage({ onRetry, message = uk.common.error }: { onRetry?: () => void; message?: string }) {
  return <div className="rounded-card border border-danger-soft bg-danger-soft p-4 text-danger md:p-5" role="alert">
    <div className="flex items-start gap-3"><AlertCircle aria-hidden="true" className="mt-0.5 size-5 shrink-0" /><p>{message}</p></div>
    {onRetry && <button type="button" className="focus-ring mt-3 inline-flex min-h-11 items-center gap-2 rounded-control px-2 font-semibold underline underline-offset-4" onClick={onRetry}><RotateCcw aria-hidden="true" className="size-4" />{uk.common.retry}</button>}
  </div>;
}

export function EmptyState({ title, description, action }: { title: string; description?: string; action?: ReactNode }) {
  return <section className="surface-card mx-auto max-w-xl p-6 text-center md:p-10" aria-live="polite">
    <h2 className="text-lg font-bold text-text">{title}</h2>
    {description && <p className="mt-2 text-muted">{description}</p>}
    {action && <div className="mt-5">{action}</div>}
  </section>;
}
