import { zodResolver } from '@hookform/resolvers/zod';
import { ArrowLeft, ArrowRight, ArrowUpRight, Armchair, Baby, BedDouble, Blender, CarFront, CookingPot, Dumbbell, Footprints, Gem, Headphones, HeartPulse, House, Lamp, Laptop, Monitor, PackageCheck, RotateCcw, Shirt, Smartphone, Sparkles, Sprout, Truck, type LucideIcon } from 'lucide-react';
import { useRef } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { Link } from 'react-router-dom';
import { useCategories, useProducts } from '../api/hooks';
import { slugify } from '../utils/slugify';
import { Button } from '../components/ui/Button';
import { ErrorMessage, EmptyState, ProductSkeleton } from '../components/ui/Feedback';
import { IconButton } from '../components/ui/IconButton';
import { ProductCard } from '../components/ui/ProductCard';
import { uk } from '../i18n/uk';
import { useToast } from '../components/ui/ToastContext';

const newsletterSchema = z.object({ email: z.string().trim().email() });
type NewsletterValues = z.infer<typeof newsletterSchema>;

export function HomePage() {
  const products = useProducts({ page: 1, pageSize: 24 });
  const featured = useProducts({ page: 1, pageSize: 12, featuredOnly: true });
  const categories = useCategories();
  const showToast = useToast();
  const arrivalsRail = useRef<HTMLDivElement>(null);
  const popularRail = useRef<HTMLDivElement>(null);
  const featuredRail = useRef<HTMLDivElement>(null);
  const newsletter = useForm<NewsletterValues>({ resolver: zodResolver(newsletterSchema) });
  const items = products.data?.items ?? [];
  const arrivals = [...items].sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt)).slice(0, 12);

  const submitNewsletter = newsletter.handleSubmit(() => {
    showToast(uk.home.newsletterSuccess, 'success');
    newsletter.reset();
  });

  return <div className="home-page">
    <section className="home-hero hero-panel">
      <div className="home-hero-copy">
        <span className="hero-eyebrow"><Sparkles aria-hidden="true" size={16} />{uk.home.eyebrow}</span>
        <h1>{uk.home.title}</h1>
        <p>{uk.home.description}</p>
        <Link to="/catalog" className="hero-cta focus-ring">{uk.home.browse}<ArrowUpRight aria-hidden="true" size={20} /></Link>
      </div>
      <img className="hero-decoration" src="/images/hero-decoration.svg" alt="" aria-hidden="true" />
    </section>

    <section className="home-section" aria-labelledby="home-categories-title">
      <div className="home-section-heading"><div><p className="section-eyebrow">{uk.brand}</p><h2 id="home-categories-title" className="section-title">{uk.home.categories}</h2></div><Link className="text-link" to="/catalog">{uk.catalog.backCatalog}<ArrowUpRight aria-hidden="true" size={17} /></Link></div>
      {categories.isError ? <ErrorMessage onRetry={() => void categories.refetch()} /> : categories.isPending ? <div className="category-tile-grid" role="status" aria-label={uk.common.loading}>{Array.from({ length: 6 }, (_, i) => <div key={i} className="skeleton category-tile-skeleton" />)}</div>
        : categories.data.length === 0 ? <EmptyState title={uk.home.empty} /> : <div className="category-tile-grid">{categories.data.map((category) => {
          const CategoryIcon = categoryIcon(category.name);
          return <Link key={category.id} className="category-tile" to={`/catalog/${slugify(category.name)}`}><span className="category-tile-icon"><CategoryIcon aria-hidden="true" size={23} /></span><span className="category-tile-name">{category.name}</span><ArrowUpRight aria-hidden="true" className="category-tile-arrow" size={18} /></Link>;
        })}</div>}
    </section>

    <ProductCarousel title={uk.home.newArrivals} products={arrivals} loading={products.isPending} error={products.isError} retry={() => void products.refetch()} rail={arrivalsRail} />
    {(featured.isPending || featured.isError || (featured.data?.items.length ?? 0) > 0) && <ProductCarousel title={uk.home.featuredProducts} products={featured.data?.items ?? []} loading={featured.isPending} error={featured.isError} retry={() => void featured.refetch()} rail={featuredRail} />}
    <ProductCarousel title={uk.home.popular} products={items.slice(0, 12)} loading={products.isPending} error={products.isError} retry={() => void products.refetch()} rail={popularRail} />

    <section className="benefits-strip" aria-label={uk.home.benefitsTitle}>
      <div className="benefit-item"><span><Truck aria-hidden="true" size={22} /></span><div><h3>{uk.home.deliveryBenefit}</h3><p>{uk.home.deliveryText}</p></div></div>
      <div className="benefit-item"><span><RotateCcw aria-hidden="true" size={22} /></span><div><h3>{uk.home.returnsBenefit}</h3><p>{uk.home.returnsText}</p></div></div>
      <div className="benefit-item"><span><Headphones aria-hidden="true" size={22} /></span><div><h3>{uk.home.supportBenefit}</h3><p>{uk.home.supportText}</p></div></div>
    </section>

    <section className="newsletter-panel" aria-labelledby="newsletter-title">
      <div><p className="section-eyebrow">{uk.brand}</p><h2 id="newsletter-title" className="section-title">{uk.home.newsletterTitle}</h2><p className="mt-2 text-muted">{uk.home.newsletterText}</p></div>
      <form className="newsletter-form" noValidate onSubmit={(event) => void submitNewsletter(event)}>
        <label htmlFor="newsletter-email" className="sr-only">{uk.home.newsletterEmail}</label>
        <input id="newsletter-email" className="field" type="email" autoComplete="email" placeholder={uk.home.newsletterEmail} aria-invalid={Boolean(newsletter.formState.errors.email)} aria-describedby={newsletter.formState.errors.email ? 'newsletter-error' : undefined} {...newsletter.register('email')} />
        <Button type="submit">{uk.home.newsletterSubmit}<ArrowRight aria-hidden="true" size={18} /></Button>
        {newsletter.formState.errors.email && <p className="ui-error-text newsletter-error" id="newsletter-error" role="alert">{uk.home.newsletterInvalid}</p>}
      </form>
    </section>
  </div>;
}

function categoryIcon(name: string): LucideIcon {
  const value = name.toLocaleLowerCase('uk-UA');
  const choices: Array<[string, LucideIcon]> = [
    ['авто', CarFront], ['аксесуар', Gem], ['взут', Footprints], ['дім', House], ['електрон', Monitor],
    ['комп', Laptop], ['одяг', Shirt], ['сад', Sprout], ['текст', BedDouble], ['здоров', HeartPulse],
    ['кухон', CookingPot], ['освіт', Lamp], ['смартфон', Smartphone], ['дит', Baby], ['крас', Sparkles],
    ['побут', Blender], ['мебл', Armchair], ['спорт', Dumbbell],
  ];
  return choices.find(([fragment]) => value.includes(fragment))?.[1] ?? PackageCheck;
}

function ProductCarousel({ title, products, loading, error, retry, rail }: {
  title: string; products: import('../api/client').Product[]; loading: boolean; error: boolean; retry: () => void; rail: React.RefObject<HTMLDivElement | null>;
}) {
  const scroll = (direction: -1 | 1) => rail.current?.scrollBy({ left: direction * Math.max(280, rail.current.clientWidth * 0.8), behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth' });
  return <section className="home-section" aria-label={title}>
    <div className="home-section-heading"><div><p className="section-eyebrow">{uk.brand}</p><h2 className="section-title">{title}</h2></div><div className="carousel-controls"><IconButton label={uk.home.previousProducts} onClick={() => scroll(-1)}><ArrowLeft aria-hidden="true" size={19} /></IconButton><IconButton label={uk.home.nextProducts} onClick={() => scroll(1)}><ArrowRight aria-hidden="true" size={19} /></IconButton></div></div>
    {error ? <ErrorMessage onRetry={retry} /> : loading ? <div className="carousel-rail" role="status" aria-label={uk.common.loading}>{Array.from({ length: 4 }, (_, i) => <div className="carousel-item" key={i}><ProductSkeleton /></div>)}</div>
      : products.length === 0 ? <EmptyState title={uk.catalog.empty} /> : <div className="carousel-rail" ref={rail} tabIndex={0} aria-label={title}>{products.map((product) => <div className="carousel-item" key={product.id}><ProductCard product={product} /></div>)}</div>}
  </section>;
}
