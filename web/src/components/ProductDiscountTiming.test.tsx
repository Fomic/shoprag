import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import type { Product } from '../api/client';
import { ProductDiscountTiming } from './ProductDiscountTiming';

afterEach(() => vi.useRealTimers());
it('shows time remaining and refreshes prices when a discount ends', () => {
  vi.useFakeTimers();
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
  const cache = new QueryClient();
  const refresh = vi.spyOn(cache, 'invalidateQueries');
  const product = { id: 'product', price: 80, originalPrice: 100, discountPercent: 20, discountEndsAt: '2026-12-05T10:00:02Z' } as Product;
  render(<QueryClientProvider client={cache}><ProductDiscountTiming product={product} /></QueryClientProvider>);
  expect(screen.getByText('00:00:02')).toBeInTheDocument();
  act(() => vi.advanceTimersByTime(2000));
  expect(screen.queryByText(/До кінця знижки/)).not.toBeInTheDocument();
  expect(refresh).toHaveBeenCalledWith({ queryKey: ['product'] });
});
