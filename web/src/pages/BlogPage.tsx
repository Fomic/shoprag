import { ArrowLeft, ArrowRight, BadgePercent, Scale, Truck } from 'lucide-react';
import { Link, useParams } from 'react-router-dom';
import { Helmet } from 'react-helmet-async';
import { articles } from '../content/store';
import { NotFoundPage } from './NotFoundPage';

const icons = { compare: Scale, delivery: Truck, discount: BadgePercent };
const date = (value: string) => new Date(`${value}T12:00:00`).toLocaleDateString('uk-UA', { day: 'numeric', month: 'long', year: 'numeric' });

export function BlogPage() {
  return <div className="space-y-8"><header className="max-w-2xl"><p className="section-eyebrow">Журнал Крамниці</p><h1 className="section-title">Блог для вдалих покупок</h1><p className="mt-4 text-lg leading-8 text-muted">Пояснюємо характеристики, допомагаємо порівнювати й відповідаємо на повсякденні питання про замовлення.</p></header>
    <div className="grid gap-6 md:grid-cols-3">{articles.map((article) => { const Icon = icons[article.icon as keyof typeof icons]; return <article className="surface-card flex flex-col overflow-hidden" key={article.slug}><Link className={`focus-ring grid h-52 place-items-center ${article.color}`} tabIndex={-1} aria-hidden="true" to={`/blog/${article.slug}`}><Icon className="text-brand-strong" size={72} strokeWidth={1} /></Link><div className="flex flex-1 flex-col p-6"><p className="text-xs font-semibold text-brand-strong">{article.category} · {article.time}</p><h2 className="mt-3 text-xl font-bold leading-7"><Link className="hover:text-brand-strong" to={`/blog/${article.slug}`}>{article.title}</Link></h2><p className="mt-3 flex-1 text-sm leading-7 text-muted">{article.excerpt}</p><div className="mt-6 flex items-center justify-between gap-2 text-xs text-muted"><time dateTime={article.date}>{date(article.date)}</time><Link className="focus-ring inline-flex min-h-11 items-center gap-1 rounded font-semibold text-brand-strong" to={`/blog/${article.slug}`} aria-label={`Читати: ${article.title}`}>Читати<ArrowRight size={16} /></Link></div></div></article>; })}</div>
    <div className="surface-card flex flex-wrap items-center justify-between gap-4 p-6"><p className="max-w-xl text-muted">Хочете застосувати поради на практиці? Поставте кілька моделей поруч і знайдіть свою.</p><Link className="button-primary" to="/catalog">Перейти до каталогу<ArrowRight size={17} /></Link></div>
  </div>;
}

export function BlogArticlePage() {
  const { slug } = useParams();
  const article = articles.find((article) => article.slug === slug);
  if (!article) return <NotFoundPage />;
  return <article className="mx-auto max-w-3xl"><Helmet><title>{article.title} — Блог Крамниці</title><meta name="description" content={article.excerpt} /></Helmet><Link className="focus-ring mb-7 inline-flex min-h-11 items-center gap-2 rounded text-sm font-semibold text-brand-strong" to="/blog"><ArrowLeft size={17} />Усі статті</Link>
    <header className="border-b border-border-soft pb-8"><p className="section-eyebrow">{article.category}</p><h1 className="mt-3 text-3xl font-extrabold leading-tight md:text-4xl">{article.title}</h1><p className="mt-5 text-lg leading-8 text-muted">{article.excerpt}</p><p className="mt-5 text-xs text-muted">Редакція Крамниці · <time dateTime={article.date}>{date(article.date)}</time> · {article.time} читання</p></header>
    <div className="space-y-8 py-8">{article.sections.map((section) => <section key={section.title}><h2 className="text-xl font-bold">{section.title}</h2><p className="mt-3 leading-8 text-muted">{section.text}</p></section>)}</div><aside className="surface-card flex flex-wrap items-center justify-between gap-4 p-6"><span className="font-semibold">Готові обирати?</span><Link className="button-primary" to={article.icon === 'compare' ? '/comparison' : '/catalog'}>До {article.icon === 'compare' ? 'порівняння' : 'каталогу'}<ArrowRight size={17} /></Link></aside>
  </article>;
}
