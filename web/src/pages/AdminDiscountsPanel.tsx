import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getDiscountProducts, setProductDiscount, type Product } from '../api/client';
import { ProductPrice } from '../components/ProductPrice';
import { Pagination } from '../components/ui/Pagination';
import { useToast } from '../components/ui/ToastContext';
import { discount, formatPercent } from '../utils/discount';
import { fromKyivInput, toKyivInput, formatKyivDate } from '../utils/kyivTime';

export function AdminDiscountsPanel({ apiKey, sessionVersion }: { apiKey: string; sessionVersion: number }) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [draft, setDraft] = useState('');
  const [activeOnly, setActiveOnly] = useState(true);
  const products = useQuery({ queryKey: ['admin-discounts', sessionVersion, page, search, activeOnly],
    queryFn: () => getDiscountProducts(apiKey, page, search, activeOnly), refetchInterval: 30_000 });
  return <section className="space-y-5" aria-labelledby="discount-heading"><div><h2 id="discount-heading" className="text-xl font-bold">Знижки на товари</h2><p className="mt-2 text-sm leading-6 text-muted">Відсоток рахується від звичайної ціни. Зміна знижки замінює попередню. Скасування відновлює звичайну ціну; вже оформлені замовлення зберігають свою вартість.</p></div>
    <div className="surface-card flex flex-wrap items-end gap-4 p-4"><form className="flex flex-1 flex-wrap items-end gap-2" onSubmit={(event) => { event.preventDefault(); setPage(1); setSearch(draft.trim()); }}><label className="min-w-48 flex-1 space-y-2"><span className="form-label">Назва або артикул</span><input className="field" value={draft} maxLength={200} onChange={(event) => setDraft(event.target.value)} placeholder="Знайти товар для знижки" /></label><button className="button-secondary">Знайти</button></form><label className="catalog-checkbox min-h-11"><input type="checkbox" checked={activeOnly} onChange={(event) => { setActiveOnly(event.target.checked); setPage(1); }} />Лише зі знижкою</label></div>
    {products.isPending ? <p role="status">Завантажуємо товари…</p> : products.isError ? <div role="alert"><p>Не вдалося завантажити знижки.</p><button className="button-secondary mt-3" onClick={() => void products.refetch()}>Повторити</button></div> : <>
      <p className="text-sm text-muted">Знайдено товарів: {products.data.totalCount}</p>
      {products.data.items.length === 0 ? <p className="surface-card p-8 text-center text-muted">{activeOnly ? 'Знижок не знайдено. Зніміть «Лише зі знижкою», щоб обрати товар.' : 'Товарів за цим запитом немає.'}</p> : <ul className="space-y-3">{products.data.items.map((product) => <li key={`${product.id}:${product.price}:${product.originalPrice}:${product.discountStartsAt}:${product.discountEndsAt}`}><DiscountEditor product={product} apiKey={apiKey} /></li>)}</ul>}
      <Pagination page={page} pageSize={products.data.pageSize} totalCount={products.data.totalCount} onPageChange={setPage} />
    </>}
  </section>;
}

function DiscountEditor({ product, apiKey }: { product: Product; apiKey: string }) {
  const sale = discount(product.price, product.originalPrice);
  const configured = product.discountPercent ?? sale?.percent;
  const [percent, setPercent] = useState(configured?.toString() ?? '10');
  const [scheduled, setScheduled] = useState(Boolean(product.discountStartsAt || product.discountEndsAt));
  const [starts, setStarts] = useState(toKyivInput(product.discountStartsAt));
  const [ends, setEnds] = useState(toKyivInput(product.discountEndsAt));
  const [error, setError] = useState('');
  const cache = useQueryClient();
  const toast = useToast();
  const base = product.discountBasePrice ?? product.originalPrice ?? product.price;
  const [now] = useState(() => Date.now());
  const status = !configured ? 'Без знижки' : product.discountEndsAt && Date.parse(product.discountEndsAt) <= now ? 'Завершена знижка' : product.discountStartsAt && Date.parse(product.discountStartsAt) > now ? 'Запланована знижка' : 'Активна знижка';
  const number = Number(percent);
  const preview = Math.round((base * (1 - number / 100) + Number.EPSILON) * 100) / 100;
  const valid = percent.trim() !== '' && Number.isFinite(number) && number > 0 && number <= 99.99 && preview > 0 && preview < base;
  const mutation = useMutation({ mutationFn: (value: { percent: number | null; startsAt?: string | null; endsAt?: string | null }) => setProductDiscount(apiKey, product.id, value.percent, value.startsAt, value.endsAt),
    onSuccess: async () => {
      await Promise.all(['admin-discounts', 'admin-products', 'products', 'product', 'comparison', 'semantic-search', 'cart', 'catalog-facets', 'wishlist'].map((key) => cache.invalidateQueries({ queryKey: [key] })));
      toast('Знижку збережено.', 'success');
    }, onError: () => setError('Не вдалося зберегти знижку. Перевірте значення і повторіть.') });
  return <div className="surface-card grid gap-4 p-5 lg:grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)]"><div className="min-w-0"><h3 className="font-semibold">{product.name}</h3><p className="mt-1 text-xs text-muted">{product.sku} · {product.productTypeName}</p><p className="mt-3 text-sm font-medium text-brand-strong">{status}{configured ? ` −${formatPercent(configured)}%` : ''}</p>{product.discountStartsAt && <p className="mt-2 text-xs text-muted">Початок: {formatKyivDate(product.discountStartsAt)}</p>}{product.discountEndsAt && <p className="mt-1 text-xs text-muted">Кінець: {formatKyivDate(product.discountEndsAt)} (Київ)</p>}</div><ProductPrice price={product.price} originalPrice={product.originalPrice} />
    <form className="min-w-0 space-y-3" onSubmit={(event) => {
      event.preventDefault(); setError('');
      if (!valid) { setError('Введіть знижку від 0,01 до 99,99%, яка змінює ціну щонайменше на копійку.'); return; }
      const startsAt = scheduled && starts ? fromKyivInput(starts) : null;
      const endsAt = scheduled && ends ? fromKyivInput(ends) : null;
      if (scheduled && (!startsAt || !endsAt || Date.parse(endsAt) <= Date.parse(startsAt) || Date.parse(endsAt) <= Date.now())) {
        setError('Оберіть коректні початок і кінець за київським часом. Кінець має бути пізніше початку та поточного часу.'); return;
      }
      mutation.mutate({ percent: number, startsAt, endsAt });
    }}>
      <label className="space-y-2"><span className="form-label">Знижка, %</span><input className="field" type="number" min="0.01" max="99.99" step="0.01" value={percent} aria-label={`Знижка для ${product.name}, %`} onChange={(event) => setPercent(event.target.value)} /></label>
      {valid && <p className="text-xs text-muted">Нова ціна: {new Intl.NumberFormat('uk-UA', { style: 'currency', currency: 'UAH' }).format(preview)}</p>}
      <label className="catalog-checkbox"><input type="checkbox" checked={scheduled} onChange={(event) => { setScheduled(event.target.checked); if (event.target.checked && !starts) setStarts(toKyivInput(new Date().toISOString())); }} />Обмежити термін дії</label>
      {scheduled && <fieldset className="min-w-0 space-y-3 rounded-control border border-border-soft p-3"><legend className="px-1 text-xs font-medium text-muted">Час за Києвом</legend><label className="block min-w-0 space-y-1"><span className="form-label">Початок знижки</span><input className="field min-w-0" type="datetime-local" required value={starts} onChange={(event) => setStarts(event.target.value)} /></label><label className="block min-w-0 space-y-1"><span className="form-label">Кінець знижки</span><input className="field min-w-0" type="datetime-local" required value={ends} min={starts || undefined} onChange={(event) => setEnds(event.target.value)} /></label></fieldset>}
      <div className="flex flex-wrap gap-2"><button className="button-primary" disabled={mutation.isPending}>Застосувати</button>{configured && <button type="button" className="button-secondary" disabled={mutation.isPending} onClick={() => { setError(''); mutation.mutate({ percent: null }); }}>Скасувати знижку</button>}</div>{error && <p role="alert" className="text-sm text-danger">{error}</p>}
    </form>
  </div>;
}
