import { useEffect, useState } from 'react';
import type { FormEvent } from 'react';
import { Helmet } from 'react-helmet-async';
import { Link, NavLink, Outlet, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { ChevronDown, Heart, Menu, Moon, Scale, Search, ShoppingBag, ShoppingCart, Sun, UserRound, X } from 'lucide-react';
import { useCart, useCategories, useWishlist } from '../api/hooks';
import { uk } from '../i18n/uk';
import { AssistantWidget } from './AssistantWidget';
import { useTheme } from './ThemeContext';
import { useAuth } from './AuthContext';
import { CartBadge } from './ui/CartBadge';
import { Drawer } from './ui/Dialog';
import { ErrorMessage } from './ui/Feedback';
import { IconButton } from './ui/IconButton';
import { Skeleton } from './ui/Skeleton';
import { TooltipProvider } from './ui/Tooltip';
import { slugify } from '../utils/slugify';
import { useComparison } from '../comparison/store';
import { storeContact } from '../content/store';

function PageMeta() {
  const { pathname } = useLocation();
  const isAccount = pathname.startsWith('/account');
  const isOrder = pathname.startsWith('/orders/');
  const isAdmin = pathname === '/admin';
  const isCatalog = pathname.startsWith('/catalog');
  const isSearch = pathname === '/search';
  const isProduct = pathname.startsWith('/product/');
  const isCart = pathname === '/cart';
  const isWishlist = pathname === '/wishlist';
  const isCheckout = pathname.startsWith('/checkout');
  const isMissing = pathname !== '/' && !isCatalog && !isProduct && !isCart && !isWishlist && !isCheckout && pathname !== '/styleguide';
  const title = pathname === '/' ? uk.shell.homeTitle : isCatalog ? uk.shell.catalogTitle : isSearch ? uk.search.title : isProduct ? uk.shell.productTitle : isWishlist ? uk.navigation.wishlist : isCart ? uk.shell.cartTitle : isCheckout ? uk.shell.checkoutTitle : isOrder ? uk.account.trackingTitle : isAdmin ? uk.admin.title : isAccount ? uk.account.title : isMissing ? uk.shell.notFoundTitle : uk.shell.styleguideTitle;
  const description = pathname === '/' ? uk.shell.homeDescription : isCatalog ? uk.shell.catalogDescription : isSearch ? uk.search.description : isProduct ? uk.shell.productDescription : isWishlist ? uk.wishlist.description : isCart ? uk.shell.cartDescription : isCheckout ? uk.shell.checkoutDescription : isOrder ? uk.account.trackingTitle : isAdmin ? uk.admin.subtitle : isAccount ? uk.account.title : isMissing ? uk.shell.notFoundDescription : uk.shell.styleguideDescription;
  const info: Record<string, { title: string; description: string }> = {
    '/about': { title: 'Про нас — Крамниця', description: 'Наша ідея, принципи та допомога у виборі товарів для щоденного життя.' },
    '/contacts': { title: 'Контакти — Крамниця', description: 'Контакти підтримки, графік роботи та допомога із замовленнями.' },
    '/blog': { title: 'Блог — Крамниця', description: 'Поради покупцям: порівняння товарів, ціни, доставка й оплата.' },
    '/comparison': { title: 'Порівняння товарів — Крамниця', description: 'Порівняйте ціни та характеристики до чотирьох товарів одного типу з допомогою асистента.' },
    '/delivery-payment': { title: 'Доставка й оплата — Крамниця', description: 'Умови доставки Новою поштою та післяплати.' },
    '/returns-policy': { title: 'Обмін і повернення — Крамниця', description: 'Як подати заявку на повернення товарів.' },
  };
  return <Helmet><title>{info[pathname]?.title ?? title}</title><meta name="description" content={info[pathname]?.description ?? description} />{(isAdmin || isAccount || isOrder || isCheckout || isCart || isWishlist || pathname === '/comparison') && <meta name="robots" content="noindex,nofollow" />}</Helmet>;
}

function ThemeToggle() {
  const { theme, toggleTheme } = useTheme();
  const nextThemeLabel = theme === 'dark' ? uk.navigation.themeLight : uk.navigation.themeDark;
  return <IconButton label={nextThemeLabel} onClick={toggleTheme}>
    {theme === 'dark' ? <Sun aria-hidden="true" size={20} /> : <Moon aria-hidden="true" size={20} />}
  </IconButton>;
}

function CategoryLinks({ onSelect }: { onSelect?: () => void }) {
  const categories = useCategories();
  if (categories.isPending) return <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3" role="status" aria-label={uk.common.loading}>{Array.from({ length: 6 }, (_, index) => <Skeleton key={index} className="h-12 w-full" />)}</div>;
  if (categories.isError) return <ErrorMessage onRetry={() => void categories.refetch()} />;
  if (categories.data.length === 0) return <p className="text-sm text-muted">{uk.home.empty}</p>;
  return <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-3">{categories.data.map((category) => <Link key={category.id} onClick={onSelect} className="flex min-h-11 items-center rounded-control px-3 font-medium text-text hover:bg-page" to={`/catalog/${slugify(category.name)}`}>{category.name}</Link>)}</div>;
}

function MobileNavigation() {
  const [open, setOpen] = useState(false);
  return <>
    <div className="md:hidden"><IconButton label={uk.navigation.menu} aria-expanded={open} onClick={() => setOpen(true)}><Menu aria-hidden="true" size={21} /></IconButton></div>
    <Drawer open={open} onOpenChange={setOpen} side="left" title={uk.navigation.menu}>
      <nav aria-label={uk.navigation.menu} className="grid gap-2">
        <Link onClick={() => setOpen(false)} className="nav-link" to="/catalog">{uk.navigation.catalog}</Link>
        <Link onClick={() => setOpen(false)} className="nav-link" to="/blog">Блог</Link>
        <Link onClick={() => setOpen(false)} className="nav-link" to="/comparison">Порівняння</Link>
      </nav>
      <h3 className="mb-3 mt-8 font-bold">{uk.navigation.categories}</h3><CategoryLinks onSelect={() => setOpen(false)} />
      <div className="mt-6 flex items-center gap-3 text-sm text-muted"><ThemeToggle /><span>Світла / темна тема</span></div>
    </Drawer>
  </>;
}

function CategoryMegaMenu() {
  const [open, setOpen] = useState(false);
  return <div className="relative hidden md:block">
    <button type="button" className="nav-link" aria-expanded={open} aria-controls="category-mega-menu" onClick={() => setOpen((value) => !value)} onKeyDown={(event) => { if (event.key === 'Escape') setOpen(false); }}>
      {uk.navigation.categories}<ChevronDown aria-hidden="true" className="ml-1" size={16} />
    </button>
    {open && <div id="category-mega-menu" className="mega-menu"><div className="mb-4 flex items-center justify-between"><h2 className="text-lg font-bold">{uk.navigation.categories}</h2><IconButton label={uk.ui.close} onClick={() => setOpen(false)}><X aria-hidden="true" size={18} /></IconButton></div><CategoryLinks onSelect={() => setOpen(false)} /></div>}
  </div>;
}

function HeaderSearch() {
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const [query, setQuery] = useState(() => params.get('q') ?? '');
  useEffect(() => setQuery(params.get('q') ?? ''), [params]);
  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const value = query.trim();
    if (value) navigate(`/search?q=${encodeURIComponent(value)}`);
  };
  return <div className="relative order-last w-full min-w-0 md:order-none md:flex-1 md:max-w-lg">
    <form role="search" onSubmit={submit}>
      <label className="sr-only" htmlFor="header-search">{uk.navigation.searchPlaceholder}</label>
      <Search aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-subtle" size={18} />
      <input id="header-search" className="ui-control header-search-input w-full" type="search" placeholder={uk.navigation.searchPlaceholder} value={query} onChange={(event) => setQuery(event.target.value)} />
      <button className="absolute right-2 top-1/2 -translate-y-1/2 rounded-full p-2 text-muted hover:bg-page focus-ring" type="submit" aria-label={uk.search.submit} disabled={!query.trim()}><Search aria-hidden="true" size={18} /></button>
    </form>
  </div>;
}

function WishlistButton() {
  const wishlist = useWishlist();
  const count = wishlist.data?.length ?? 0;
  return <Link to="/wishlist" aria-label={`${uk.navigation.wishlist}: ${count}`} className="focus-ring relative inline-flex size-11 items-center justify-center rounded-full text-text hover:bg-page"><Heart aria-hidden="true" size={20} />{count > 0 && <span className="cart-badge">{count > 99 ? '99+' : count}</span>}</Link>;
}

function CartActions() {
  const [open, setOpen] = useState(false);
  const cart = useCart();
  const count = cart.data?.items.reduce((total, item) => total + item.quantity, 0) ?? 0;
  return <>
    <Link to="/cart" aria-label={`${uk.navigation.cart}: ${count}`} className="cart-desktop-link focus-ring min-h-11 items-center gap-2 rounded-full px-2 text-text hover:bg-page">
      <ShoppingCart aria-hidden="true" size={20} /><span className="hidden xl:inline">{uk.navigation.cart}</span><CartBadge count={count} />
    </Link>
    <div className="cart-mobile-action"><IconButton aria-expanded={open} label={`${uk.navigation.cart}: ${count}`} onClick={() => setOpen(true)}><ShoppingCart aria-hidden="true" size={20} /><CartBadge count={count} /></IconButton></div>
    <Drawer open={open} onOpenChange={setOpen} title={uk.cart.drawerTitle}>
      {cart.isPending ? <div className="grid gap-3" role="status" aria-label={uk.common.loading}><Skeleton className="h-16 w-full" /><Skeleton className="h-16 w-full" /></div>
        : cart.isError ? <ErrorMessage onRetry={() => void cart.refetch()} />
          : cart.data.items.length === 0 ? <p className="text-sm text-muted">{uk.cart.cartEmptyShort}</p>
            : <ul className="grid gap-3">{cart.data.items.map((item) => <li className="flex items-center gap-3 rounded-control border border-border-soft p-3" key={item.id}><img className="size-12 rounded-control object-cover" src="/placeholder-product.svg" alt={item.productName || uk.common.placeholderAlt} /><span className="min-w-0 flex-1 break-words text-sm font-semibold">{item.productName}</span><span className="text-sm text-muted">× {item.quantity}</span></li>)}</ul>}
      <Link className="button-primary mt-6 w-full" onClick={() => setOpen(false)} to="/cart">{uk.cart.viewCart}<ShoppingBag aria-hidden="true" size={18} /></Link>
    </Drawer>
  </>;
}

function StoreHeader() {
  const auth = useAuth();
  const comparison = useComparison();
  return <header className="header-surface sticky top-0 z-30 border-b">
    <div className="page-shell header-inner">
      <Link to="/" aria-label={`${uk.brand} — на головну`} className="store-logo focus-ring flex min-h-11 shrink-0 items-center gap-2 rounded-control text-lg font-extrabold tracking-tight text-brand-strong">
        <span className="grid size-10 place-items-center rounded-control bg-brand text-lg text-on-brand" aria-hidden="true">S</span>{uk.brand}
      </Link>
      <nav className="header-nav hidden md:flex" aria-label={uk.brand}>
        <NavLink to="/catalog" className={({ isActive }) => `nav-link ${isActive ? 'nav-link-active' : ''}`}>{uk.navigation.catalog}</NavLink>
        <CategoryMegaMenu />
        <NavLink to="/blog" className={({ isActive }) => `nav-link ${isActive ? 'nav-link-active' : ''}`}>Блог</NavLink>
      </nav>
      <HeaderSearch />
      <div className="header-controls"><MobileNavigation /><Link to="/comparison" aria-label={`Порівняння: ${comparison.items.length}`} className="focus-ring relative inline-flex size-11 shrink-0 items-center justify-center rounded-full text-text hover:bg-page"><Scale size={20} aria-hidden="true" />{comparison.items.length > 0 && <span className="absolute right-0 top-0 min-w-4 rounded-full bg-brand px-1 text-center text-[10px] font-bold text-on-brand">{comparison.items.length}</span>}</Link><WishlistButton /><Link to={auth.profile ? '/account' : '/account/login'} className="focus-ring inline-flex min-h-11 items-center gap-2 rounded-control px-2 text-text hover:bg-page" aria-label={uk.navigation.account}><UserRound aria-hidden="true" size={20} /><span className="hidden xl:inline">{uk.navigation.account}</span></Link><CartActions /><div className="hidden md:block"><ThemeToggle /></div></div>
    </div>
  </header>;
}

function StoreFooter() {
  const contactEmail = storeContact.email;
  return <footer className="mt-12 border-t border-border-soft bg-surface">
    <div className="page-shell grid gap-8 py-10 text-sm text-muted sm:grid-cols-2 lg:grid-cols-4">
      <section><h2 className="mb-3 font-bold text-text">{uk.footer.about}</h2><p className="max-w-xs leading-6">{uk.footer.aboutText}</p><ul className="mt-4 grid gap-2"><li><Link className="hover:text-brand-strong" to="/about">Про нас</Link></li><li><Link className="hover:text-brand-strong" to="/blog">Блог і поради</Link></li></ul></section>
      <section><h2 className="mb-3 font-bold text-text">{uk.footer.customerService}</h2><ul className="grid gap-2"><li><Link className="hover:text-brand-strong" to="/catalog">{uk.navigation.catalog}</Link></li><li><Link className="hover:text-brand-strong" to="/admin">{uk.admin.title}</Link></li><li><Link className="hover:text-brand-strong" to="/delivery-payment">{uk.footer.delivery}</Link></li><li><Link className="hover:text-brand-strong" to="/returns-policy">{uk.footer.returns}</Link></li></ul></section>
      <section><h2 className="mb-3 font-bold text-text">{uk.footer.contacts}</h2><a className="break-all underline" href={`mailto:${contactEmail}`}>{contactEmail}</a><p className="mt-3">{storeContact.hours}</p><Link className="mt-3 inline-block font-semibold text-brand-strong" to="/contacts">Усі контакти →</Link></section>
      <section><h2 className="mb-3 font-bold text-text">Ваш вибір</h2><ul className="grid gap-2"><li><Link className="hover:text-brand-strong" to="/comparison">Порівняння товарів</Link></li><li><Link className="hover:text-brand-strong" to="/wishlist">Список бажань</Link></li><li><Link className="hover:text-brand-strong" to="/delivery-payment">{uk.checkout.cashOnDelivery}</Link></li></ul></section>
    </div>
    <div className="border-t border-border-soft"><div className="page-shell flex flex-col gap-2 py-4 text-xs text-subtle sm:flex-row sm:justify-between"><span>© {uk.brand}. {uk.footer.copyright}</span><span>{uk.common.footer}</span>{import.meta.env.DEV && <Link className="hover:text-brand-strong" to="/styleguide">{uk.styleguide.title}</Link>}</div></div>
  </footer>;
}

export function Layout() {
  const { pathname } = useLocation();
  const { profile, loading } = useAuth();
  const chatViewer = profile?.customerId ?? 'guest';
  return <TooltipProvider><div className="flex min-h-screen flex-col">
    <a className="skip-link" href="#main-content">{uk.shell.skipToContent}</a>
    <PageMeta />
    <StoreHeader />
    <ComparisonSummary />
    <main id="main-content" tabIndex={-1} className="page-shell flex-1 py-8 md:py-12"><Outlet /></main>
    <StoreFooter />
    {!loading && pathname !== '/comparison' && <AssistantWidget key={chatViewer} viewer={chatViewer} />}
  </div></TooltipProvider>;
}

function ComparisonSummary() {
  const comparison = useComparison();
  const { pathname } = useLocation();
  if (!comparison.items.length || pathname === '/comparison' || pathname === '/admin') return null;
  return <div className="border-b border-border-soft bg-brand-soft"><div className="page-shell flex flex-wrap items-center justify-between gap-2 py-2 text-sm"><p className="flex items-center gap-2"><Scale size={16} aria-hidden="true" /><strong>{comparison.items.length} / 4</strong><span>{comparison.items[0].productTypeName}</span></p><div className="flex items-center gap-4"><Link className="focus-ring rounded py-2 font-semibold text-brand-strong underline" to="/comparison">До порівняння →</Link><button className="focus-ring rounded p-2 text-muted" aria-label="Очистити порівняння" onClick={comparison.clear}><X size={17} /></button></div></div></div>;
}
