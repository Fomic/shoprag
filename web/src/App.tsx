import { lazy, Suspense } from 'react';
import { Route, Routes } from 'react-router-dom';
import { Layout } from './components/Layout';
import { Spinner } from './components/ui/Spinner';
import { uk } from './i18n/uk';

const HomePage = lazy(() => import('./pages/HomePage').then((module) => ({ default: module.HomePage })));
const CatalogPage = lazy(() => import('./pages/CatalogPage').then((module) => ({ default: module.CatalogPage })));
const SearchPage = lazy(() => import('./pages/SearchPage').then((module) => ({ default: module.SearchPage })));
const ProductPage = lazy(() => import('./pages/ProductPage').then((module) => ({ default: module.ProductPage })));
const CartPage = lazy(() => import('./pages/CartPage').then((module) => ({ default: module.CartPage })));
const WishlistPage = lazy(() => import('./pages/WishlistPage').then((module) => ({ default: module.WishlistPage })));
const CheckoutPage = lazy(() => import('./pages/CheckoutPage').then((module) => ({ default: module.CheckoutPage })));
const OrderConfirmationPage = lazy(() => import('./pages/CheckoutPage').then((module) => ({ default: module.OrderConfirmationPage })));
const NotFoundPage = lazy(() => import('./pages/NotFoundPage').then((module) => ({ default: module.NotFoundPage })));
const StyleguidePage = lazy(() => import('./pages/StyleguidePage').then((module) => ({ default: module.StyleguidePage })));
const LoginPage = lazy(() => import('./pages/AccountAccessPage').then((module) => ({ default: module.LoginPage })));
const RegisterPage = lazy(() => import('./pages/AccountAccessPage').then((module) => ({ default: module.RegisterPage })));
const AccountPage = lazy(() => import('./pages/AccountPage').then((module) => ({ default: module.AccountPage })));
const OrderDetailsPage = lazy(() => import('./pages/OrderDetailsPage').then((module) => ({ default: module.OrderDetailsPage })));
const AdminPage = lazy(() => import('./pages/AdminPage').then((module) => ({ default: module.AdminPage })));
const StoreTermsPage = lazy(() => import('./pages/StoreTermsPage').then((module) => ({ default: module.StoreTermsPage })));
const AboutPage = lazy(() => import('./pages/AboutPage').then((module) => ({ default: module.AboutPage })));
const ContactsPage = lazy(() => import('./pages/ContactsPage').then((module) => ({ default: module.ContactsPage })));
const BlogPage = lazy(() => import('./pages/BlogPage').then((module) => ({ default: module.BlogPage })));
const BlogArticlePage = lazy(() => import('./pages/BlogPage').then((module) => ({ default: module.BlogArticlePage })));
const ComparisonPage = lazy(() => import('./pages/ComparisonPage').then((module) => ({ default: module.ComparisonPage })));

function PageLoader() {
  return <div className="flex min-h-64 items-center justify-center" role="status"><Spinner label={uk.shell.loading} /></div>;
}

function App() {
  return <Suspense fallback={<PageLoader />}><Routes><Route element={<Layout />}>
    <Route index element={<HomePage />} />
    <Route path="catalog" element={<CatalogPage />} />
    <Route path="search" element={<SearchPage />} />
    <Route path="catalog/:categorySlug" element={<CatalogPage />} />
    <Route path="product/:id" element={<ProductPage />} />
    <Route path="cart" element={<CartPage />} />
    <Route path="wishlist" element={<WishlistPage />} />
    <Route path="about" element={<AboutPage />} />
    <Route path="contacts" element={<ContactsPage />} />
    <Route path="blog" element={<BlogPage />} />
    <Route path="blog/:slug" element={<BlogArticlePage />} />
    <Route path="comparison" element={<ComparisonPage />} />
    <Route path="checkout" element={<CheckoutPage />} />
    <Route path="checkout/confirmation/:orderId" element={<OrderConfirmationPage />} />
    <Route path="account/login" element={<LoginPage />} />
    <Route path="account/register" element={<RegisterPage />} />
    <Route path="account" element={<AccountPage />} />
    <Route path="orders/:id" element={<OrderDetailsPage />} />
    <Route path="delivery-payment" element={<StoreTermsPage topic="delivery" />} />
    <Route path="returns-policy" element={<StoreTermsPage topic="returns" />} />
    <Route path="admin" element={<AdminPage />} />
    {import.meta.env.DEV && <Route path="styleguide" element={<StyleguidePage />} />}
    <Route path="*" element={<NotFoundPage />} />
  </Route></Routes></Suspense>;
}

export default App;
