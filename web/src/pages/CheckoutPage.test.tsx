import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { expect, it, vi } from 'vitest';
import type { Cart, Order, QuoteDestination } from '../api/client';
import { queryKeys } from '../api/hooks';
import { uk } from '../i18n/uk';
import type { CheckoutValues } from './CheckoutForm';
import { CheckoutPage, OrderConfirmationPage } from './CheckoutPage';

const mocks = vi.hoisted(() => ({ getCart: vi.fn(), createOrder: vi.fn(), getOrder: vi.fn(), getCheckoutQuote: vi.fn() }));
vi.mock('../api/client', async (importOriginal) => ({ ...await importOriginal<typeof import('../api/client')>(), ...mocks }));
vi.mock('./CheckoutForm', () => ({
  CheckoutForm: ({ onSubmit, onDestinationChange, submitting, disabled }: {
    onSubmit: (values: CheckoutValues) => void; onDestinationChange: (destination: QuoteDestination) => void; submitting: boolean; disabled: boolean;
  }) => <>
    <button type="button" onClick={() => onDestinationChange({ cityRef: 'city-1', warehouseRef: 'warehouse-1' })}>{uk.checkout.chooseDeliveryPoint}</button>
    <button type="button" disabled={submitting || disabled} onClick={() => onSubmit({
      fullName: 'Покупець', email: 'buyer@example.test', phone: '+380501234567',
      cityRef: 'city-1', cityName: 'Київ', warehouseRef: 'warehouse-1', warehouseName: 'Відділення 1',
    })}>{uk.checkout.submit}</button></>,
}));

it('keeps the shopper in checkout until confirmation even if the cart refreshes empty first', async () => {
  const user = userEvent.setup();
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const cart: Cart = {
    id: 'cart-1', customerId: 'customer-1', total: 250,
    items: [{ id: 'item-1', productId: 'product-1', productName: 'Чашка', unitPrice: 250, quantity: 1, lineTotal: 250 }],
  };
  const emptyCart = { ...cart, items: [], total: 0 };
  const order: Order = {
    id: 'order-1', customerId: cart.customerId, recipientName: 'Покупець', email: 'buyer@example.test',
    phone: '+380501234567', shippingAddress: 'Київ · Відділення 1', status: 'Confirmed', createdAt: '2026-12-05T10:00:00Z',
    items: cart.items, total: cart.total, statusHistory: [], canBeCancelled: false,
    carrierName: '', trackingNumber: '', trackingUrl: '',
  };
  let completeOrder!: (result: Order) => void;
  mocks.createOrder.mockReturnValue(new Promise<Order>((resolve) => { completeOrder = resolve; }));
  mocks.getCart.mockResolvedValue(cart);
  mocks.getOrder.mockResolvedValue(order);
  mocks.getCheckoutQuote.mockResolvedValue({ goodsTotal: 250, deliveryCost: 90, cashOnDeliveryFee: 25, estimatedTotal: 365,
    lines: cart.items, token: 'test-quote', expiresAt: new Date(Date.now() + 60000).toISOString() });

  render(<QueryClientProvider client={client}><MemoryRouter initialEntries={['/checkout']}><Routes>
    <Route path="/checkout" element={<CheckoutPage />} />
    <Route path="/checkout/confirmation/:orderId" element={<OrderConfirmationPage />} />
    <Route path="/cart" element={<h1>{uk.cart.title}</h1>} />
  </Routes></MemoryRouter></QueryClientProvider>);

  await user.click(await screen.findByRole('button', { name: uk.checkout.chooseDeliveryPoint }));
  expect(await screen.findByText(uk.checkout.cashOnDelivery)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: uk.checkout.submit }));
  await waitFor(() => expect(mocks.createOrder).toHaveBeenCalledWith(expect.objectContaining({ quoteToken: 'test-quote' })));
  mocks.getCart.mockResolvedValue(emptyCart);
  await act(async () => { await client.invalidateQueries({ queryKey: queryKeys.cart }); });
  expect(screen.getByRole('heading', { name: uk.checkout.title })).toBeInTheDocument();
  completeOrder(order);

  expect(await screen.findByRole('heading', { name: uk.checkout.confirmation })).toBeInTheDocument();
  expect(screen.getByText(order.id)).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: uk.cart.title })).not.toBeInTheDocument();
});
