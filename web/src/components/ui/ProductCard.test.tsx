import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import type { Product } from '../../api/client';
import { uk } from '../../i18n/uk';
import { ProductCard } from './ProductCard';

const mocks = vi.hoisted(() => ({ addMock: vi.fn(), getWishlist: vi.fn(), addWishlistItem: vi.fn(), toastMock: vi.fn() }));
vi.mock('../../api/client', async (importOriginal) => ({
  ...await importOriginal<typeof import('../../api/client')>(),
  addCartItem: mocks.addMock,
  getWishlist: mocks.getWishlist,
  addWishlistItem: mocks.addWishlistItem,
}));
vi.mock('./ToastContext', () => ({ useToast: () => mocks.toastMock }));

const product: Product = {
  id: 'product-1', name: 'Керамічна чашка', description: 'Чашка для щоденних напоїв.',
  price: 329, categoryId: 'category-1', sku: 'CUP-1', stockQuantity: 5, createdAt: '2026-01-01T00:00:00Z',
};

function renderCard(item = product) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  mocks.getWishlist.mockResolvedValue([]);
  return render(<QueryClientProvider client={client}><MemoryRouter><ProductCard product={item} /></MemoryRouter></QueryClientProvider>);
}

describe('ProductCard', () => {
  it('shows product information and links to its details', () => {
    renderCard();
    expect(screen.getByRole('heading', { name: product.name })).toBeInTheDocument();
    expect(screen.getByRole('img', { name: product.name })).toBeInTheDocument();
    expect(screen.getAllByRole('link').every((link) => link.getAttribute('href') === '/product/product-1')).toBe(true);
    const formattedPrice = new Intl.NumberFormat('uk-UA', { style: 'currency', currency: 'UAH' }).format(product.price);
    expect(screen.getByText((text) => text.replaceAll('\u00a0', ' ') === formattedPrice.replaceAll('\u00a0', ' '))).toBeInTheDocument();
  });

  it('shows five empty stars and a zero count before the first review', () => {
    renderCard();
    const rating = screen.getByRole('img', { name: `${uk.product.ratingLabel}: 0 з 5` });
    expect(rating.querySelectorAll('svg[fill="none"]')).toHaveLength(5);
    expect(screen.getByText('(0)')).toBeVisible();
    expect(screen.queryByText('0.0')).not.toBeInTheDocument();
  });

  it('shows the average, filled stars and count for reviewed products', () => {
    renderCard({ ...product, averageRating: 4.2, reviewCount: 7 });
    const rating = screen.getByRole('img', { name: `${uk.product.ratingLabel}: 4.2 з 5` });
    expect(rating.querySelectorAll('svg[fill="currentColor"]')).toHaveLength(4);
    expect(screen.getByText('4.2')).toBeVisible();
    expect(screen.getByText('(7)')).toBeVisible();
  });

  it('shows stock and supports wishlist and add-to-cart feedback', async () => {
    const { userEvent } = await import('@testing-library/user-event');
    const user = userEvent.setup();
    renderCard();
    mocks.addWishlistItem.mockImplementation(async () => {
      mocks.getWishlist.mockResolvedValue([product]);
    });
    expect(screen.getByText('В наявності')).toBeInTheDocument();
    const wishButton = screen.getByRole('button', { name: 'Додати до бажаного' });
    await user.click(wishButton);
    await waitFor(() => expect(wishButton).toHaveAttribute('aria-pressed', 'true'));
    expect(mocks.addWishlistItem).toHaveBeenCalledWith(product.id);
    await user.click(screen.getByRole('button', { name: `Додати в кошик: ${product.name}` }));
    expect(mocks.addMock).toHaveBeenCalledWith(product.id, 1);
    await waitFor(() => expect(mocks.toastMock).toHaveBeenCalledWith(uk.product.added, 'success', { label: uk.cart.viewCart, to: '/cart' }));
  });
});
