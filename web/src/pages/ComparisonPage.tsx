import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { ArrowRight, Plus, Scale, ShoppingBag, Sparkles, Trash2, X } from 'lucide-react';
import { askComparison, getComparison, resolveImageUrl, type Product } from '../api/client';
import { useAddToCart } from '../api/hooks';
import { useComparison } from '../comparison/store';
import { ProductPrice } from '../components/ProductPrice';
import { AssistantAnswerText } from '../components/AssistantAnswerText';
import { productPlaceholder } from '../utils/productPlaceholder';
import { useToast } from '../components/ui/ToastContext';

export function ComparisonPage() {
  const selection = useComparison();
  const ids = selection.items.map((item) => item.id);
  const result = useQuery({ queryKey: ['comparison', ...ids], queryFn: ({ signal }) => getComparison(ids, signal), enabled: ids.length > 0 });
  const [differences, setDifferences] = useState(false);
  const items = result.data?.items ?? [];
  const values = (field: (product: Product) => string) => items.map((item) => field(item.product));
  const rows = [
    { name: 'Бренд', values: values((item) => item.brand || '—') },
    { name: 'Наявність', values: values((item) => item.stockQuantity > 0 ? 'Є в наявності' : 'Немає в наявності') },
    { name: 'Артикул', values: values((item) => item.sku) },
    ...[...new Set(items.flatMap((item) => item.attributes.map((attribute) => attribute.name.trim().toLocaleLowerCase('uk-UA'))))].map((name) => ({
      name: items.flatMap((item) => item.attributes).find((attribute) => attribute.name.trim().toLocaleLowerCase('uk-UA') === name)!.name,
      values: items.map((item) => item.attributes.find((attribute) => attribute.name.trim().toLocaleLowerCase('uk-UA') === name)?.value || '—')
    }))
  ];
  const shown = rows.filter((row) => !differences || new Set(row.values.map((value) => value.trim().toLocaleLowerCase('uk-UA'))).size > 1);
  const catalogLink = result.data ? `/catalog?productTypeId=${result.data.productTypeId}` : '/catalog';
  return <div className="space-y-7">
    <header className="flex flex-wrap items-start justify-between gap-4"><div><p className="section-eyebrow">Обирайте усвідомлено</p><h1 className="section-title">Порівняння товарів</h1><p className="mt-2 max-w-2xl text-muted">До 4 товарів одного типу. Порівняйте характеристики поруч або попросіть асистента пояснити відмінності.</p></div>
      {ids.length > 0 && <button className="button-secondary" type="button" onClick={selection.clear}><Trash2 size={16} />Очистити</button>}</header>
    {!ids.length ? <div className="surface-card flex flex-col items-center gap-4 px-5 py-16 text-center"><Scale className="text-brand" size={42} aria-hidden="true" /><h2 className="text-xl font-bold">Що будемо порівнювати?</h2><p className="max-w-md text-muted">Натисніть «Порівняти» на картках товарів у каталозі. Після першого товару додавайте моделі того самого типу.</p><Link className="button-primary" to="/catalog">Обрати товари<ArrowRight size={17} /></Link></div>
      : <>
        <div className="flex flex-wrap items-center justify-between gap-4"><p className="font-semibold">{result.data?.productTypeName ?? selection.items[0].productTypeName} <span className="text-muted">· {ids.length} / 4</span></p><label className="catalog-checkbox"><input type="checkbox" checked={differences} disabled={items.length < 2} onChange={(event) => setDifferences(event.target.checked)} /><span>Лише відмінності</span></label><Link className="button-secondary" to={catalogLink}><Plus size={17} />Додати товар</Link></div>
        {result.isPending ? <p className="surface-card p-8" role="status">Завантажуємо актуальні ціни й характеристики…</p> : result.isError ? <div className="surface-card space-y-4 p-6" role="alert"><p>Не вдалося завантажити порівняння. Можливо, товар видалений або його тип змінився.</p><button className="button-secondary" onClick={() => void result.refetch()}>Спробувати ще раз</button><ul className="space-y-2">{selection.items.map((item) => <li key={item.id} className="flex items-center justify-between gap-3"><span>{item.name}</span><button className="button-secondary" onClick={() => selection.remove(item.id)}>Прибрати</button></li>)}</ul></div>
          : <>
            <p className="text-sm text-muted">{items.length === 1 ? 'Додайте ще один товар цього типу, щоб побачити відмінності.' : 'На вузькому екрані гортайте таблицю горизонтально. «—» означає, що параметр не вказаний.'}</p>
            <div className="comparison-scroll surface-card overflow-x-auto" role="region" aria-label="Таблиця порівняння" tabIndex={0}>
              <table className="comparison-table w-full text-left text-sm"><caption className="sr-only">Ціни та характеристики вибраних товарів типу {result.data?.productTypeName}</caption>
                <thead><tr><th scope="col" className="comparison-label align-bottom">Товар</th>{items.map(({ product }) => <th key={product.id} scope="col" className="align-top font-normal"><div className="relative p-4"><button type="button" className="focus-ring absolute right-3 top-3 rounded-full bg-surface p-2" aria-label={`Прибрати ${product.name}`} onClick={() => selection.remove(product.id)}><X size={18} /></button><Link to={`/product/${product.id}`}><img src={resolveImageUrl(product.imageUrl) ?? productPlaceholder(product.name, product.categoryId)} alt={product.name} className="mb-4 h-40 w-full object-contain" /><span className="mb-3 block min-h-12 font-bold text-text hover:text-brand-strong">{product.name}</span></Link><ProductPrice price={product.price} originalPrice={product.originalPrice} badge /><ComparisonCart product={product} /></div></th>)}</tr></thead>
                <tbody>{shown.map((row) => <tr key={row.name} className={new Set(row.values).size > 1 ? 'bg-page/50' : ''}><th className="comparison-label" scope="row">{row.name}</th>{row.values.map((value, index) => <td key={items[index].product.id} className="break-words px-4 py-4 text-muted">{value}</td>)}</tr>)}</tbody>
              </table>
              {differences && shown.length === 0 && <p className="p-5 text-muted">У заповнених характеристиках відмінностей немає.</p>}
            </div>
            <ComparisonAssistant key={ids.join(',')} ids={ids} names={items.map((item) => item.product.name)} />
          </>}
      </>}
  </div>;
}

function ComparisonCart({ product }: { product: Product }) {
  const add = useAddToCart();
  const toast = useToast();
  return <button type="button" className="button-primary mt-4 w-full" disabled={product.stockQuantity < 1 || add.isPending} onClick={async () => {
    try { await add.mutateAsync({ productId: product.id, quantity: 1 }); toast('Товар додано до кошика.', 'success', { label: 'До кошика', to: '/cart' }); }
    catch { toast('Не вдалося додати товар до кошика.', 'danger'); }
  }}><ShoppingBag size={17} />{product.stockQuantity > 0 ? 'У кошик' : 'Немає в наявності'}</button>;
}

function ComparisonAssistant({ ids, names }: { ids: string[]; names: string[] }) {
  const [question, setQuestion] = useState('Порівняй ці товари: які головні відмінності та кому який варіант підійде?');
  const [answeredQuestion, setAnsweredQuestion] = useState('');
  const mutation = useMutation({ mutationFn: (text: string) => askComparison(ids, text) });
  return <section className="surface-card overflow-hidden" aria-labelledby="comparison-assistant-heading">
    <div className="border-b border-border-soft bg-page p-5 md:p-6"><p className="section-eyebrow">Потрібна порада?</p><h2 id="comparison-assistant-heading" className="mt-1 flex items-center gap-2 text-xl font-bold"><Sparkles size={22} className="text-brand" />Порівняти з асистентом</h2><p className="mt-2 text-sm text-muted">Асистент розгляне саме ці товари. Додайте ваш бюджет або вимоги, щоб отримати кориснішу пораду.</p></div>
    <form className="space-y-3 p-5 md:p-6" onSubmit={(event) => { event.preventDefault(); if (ids.length >= 2 && question.trim()) { setAnsweredQuestion(question.trim()); mutation.mutate(question.trim()); } }}>
      <label className="form-label" htmlFor="comparison-question">Що для вас важливо?</label><textarea id="comparison-question" className="field min-h-24" maxLength={2000} value={question} onChange={(event) => setQuestion(event.target.value)} />
      <button className="button-primary" disabled={ids.length < 2 || !question.trim() || mutation.isPending}><Sparkles size={17} />{mutation.isPending ? 'Порівнюємо…' : 'Запитати асистента'}</button>{ids.length < 2 && <p className="text-sm text-muted">Для поради додайте щонайменше два товари.</p>}
      {mutation.isPending && <p role="status" className="text-sm text-muted">Вивчаємо характеристики вибраних моделей…</p>}
      {mutation.isError && <p role="alert" className="text-sm text-danger">Асистент зараз недоступний. Повторіть запит пізніше; таблицею можна користуватися далі.</p>}
      {mutation.isSuccess && <div className="mt-4 space-y-3 rounded-control border border-border-soft bg-page p-4" aria-live="polite"><p className="text-xs font-semibold text-muted">{answeredQuestion}</p><AssistantAnswerText text={mutation.data.answer} /><p className="text-xs text-muted">Порівняно: {names.join(' · ')}. Дані взято з каталогу; відсутні параметри потребують уточнення.</p></div>}
    </form>
  </section>;
}
