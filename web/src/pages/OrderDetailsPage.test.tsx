import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { Order } from '../api/client';
import { uk } from '../i18n/uk';
import { OrderDetailsPage } from './OrderDetailsPage';

const mocks = vi.hoisted(() => ({ useOrder: vi.fn(), cancelOrder: vi.fn(), toast: vi.fn() }));
vi.mock('../api/hooks', () => ({ useOrder: mocks.useOrder, useCancelOrder: () => ({ mutateAsync: mocks.cancelOrder, isPending: false }) }));
vi.mock('../components/AuthContext', () => ({ useAuth: () => ({ profile: { customerId: 'customer-1', name: 'Buyer', email: 'buyer@example.test' } }) }));
vi.mock('../components/ui/ToastContext', () => ({ useToast: () => mocks.toast }));

const order: Order = {
  id: 'order-1', customerId: 'customer-1', createdAt: '2026-11-24T10:00:00Z', status: 'Shipped',
  recipientName: 'Покупець Тестовий', email: 'buyer@example.test', phone: '+380501234567', shippingAddress: 'Київ',
  items: [{ productId: 'product-1', productName: 'Чашка', unitPrice: 250, quantity: 2, lineTotal: 500 }],
  total: 500,
  canBeCancelled: false,
  carrierName: 'Нова пошта',
  trackingNumber: 'NP-123456',
  trackingUrl: 'https://tracking.example.test/NP-123456',
  statusHistory: [
    { status: 'Confirmed', changedAt: '2026-11-24T10:00:00Z' },
    { status: 'Processing', changedAt: '2026-11-24T11:00:00Z' },
    { status: 'Shipped', changedAt: '2026-11-24T12:00:00Z' },
  ],
};

describe('OrderDetailsPage', () => {
  beforeEach(() => {
    mocks.cancelOrder.mockResolvedValue({});
    mocks.useOrder.mockReturnValue({ isPending: false, isError: false, data: order, refetch: vi.fn() });
  });

  it('shows shipment progress, saved status history, and order contents', () => {
    render(<MemoryRouter initialEntries={['/orders/order-1']}><Routes><Route path="/orders/:id" element={<OrderDetailsPage />} /></Routes></MemoryRouter>);

    expect(screen.getByRole('heading', { name: `${uk.account.orderNumber} · order-1` })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: uk.account.statusHistory })).toBeInTheDocument();
    expect(screen.getAllByText(uk.checkout.statuses.Shipped)).toHaveLength(3);
    expect(screen.getByText('Чашка')).toBeInTheDocument();
    expect(screen.getByText(uk.account.shippingAddress)).toBeInTheDocument();
    expect(screen.getByText('NP-123456')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: uk.account.openTracking })).toHaveAttribute('href', 'https://tracking.example.test/NP-123456');
    expect(screen.getByRole('link', { name: uk.account.orders })).toHaveAttribute('href', '/account');
  });

  it('asks for confirmation and sends a cancellation request for an eligible order', async () => {
    const user = userEvent.setup();
    mocks.useOrder.mockReturnValue({ isPending: false, isError: false, data: { ...order, status: 'Processing', canBeCancelled: true }, refetch: vi.fn() });
    render(<MemoryRouter initialEntries={['/orders/order-1']}><Routes><Route path="/orders/:id" element={<OrderDetailsPage />} /></Routes></MemoryRouter>);

    await user.click(screen.getByRole('button', { name: uk.account.cancelOrder }));
    expect(screen.getByText(uk.account.cancelOrderPrompt)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: uk.account.cancelOrderConfirm }));

    await waitFor(() => expect(mocks.cancelOrder).toHaveBeenCalledWith('order-1'));
    expect(mocks.toast).toHaveBeenCalledWith(uk.account.cancelOrderSuccess, 'success');
  });
});
