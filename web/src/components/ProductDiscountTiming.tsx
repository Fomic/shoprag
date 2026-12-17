import { useEffect, useRef, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Clock3 } from 'lucide-react';
import type { Product } from '../api/client';
import { formatKyivDate } from '../utils/kyivTime';

export function ProductDiscountTiming({ product }: { product: Product }) {
  const [now, setNow] = useState(() => Date.now());
  const cache = useQueryClient();
  const lastRefresh = useRef('');
  const start = product.discountStartsAt ? Date.parse(product.discountStartsAt) : 0;
  const end = product.discountEndsAt ? Date.parse(product.discountEndsAt) : Infinity;
  const phase = now < start ? 'scheduled' : now >= end ? 'expired' : 'active';
  useEffect(() => {
    if (!product.discountStartsAt && !product.discountEndsAt) return;
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [product.discountStartsAt, product.discountEndsAt]);
  useEffect(() => {
    const key = `${product.id}:${product.discountStartsAt}:${product.discountEndsAt}:${phase}`;
    const mismatch = (phase === 'active' && product.discountPercent && !product.originalPrice) ||
      (phase !== 'active' && product.originalPrice);
    if (!mismatch || lastRefresh.current === key) return;
    lastRefresh.current = key;
    for (const queryKey of ['product', 'products', 'cart', 'wishlist', 'comparison', 'semantic-search'])
      void cache.invalidateQueries({ queryKey: [queryKey] });
  }, [phase, product.id, product.discountPercent, product.originalPrice, product.discountStartsAt, product.discountEndsAt, cache]);
  if (!product.discountPercent || phase === 'expired') return null;
  if (phase === 'scheduled') return <p className="mt-3 text-sm text-muted">Знижка почнеться {formatKyivDate(product.discountStartsAt!)} за Києвом.</p>;
  if (!product.discountEndsAt) return null;
  const seconds = Math.max(0, Math.ceil((end - now) / 1000));
  const days = Math.floor(seconds / 86400);
  const clock = [Math.floor(seconds % 86400 / 3600), Math.floor(seconds % 3600 / 60), seconds % 60].map((value) => String(value).padStart(2, '0')).join(':');
  return <div className="mt-3 rounded-control border border-border-soft bg-page px-4 py-3 text-sm"><p className="flex items-center gap-2 font-semibold text-brand-strong"><Clock3 size={17} aria-hidden="true" />До кінця знижки: <span className="tabular-nums">{days > 0 ? `${days} дн. ` : ''}{clock}</span></p><p className="mt-1 text-xs text-muted">Діє до {formatKyivDate(product.discountEndsAt)} за Києвом</p></div>;
}
