import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ComparisonPage } from './ComparisonPage';

const mocks = vi.hoisted(() => ({ get: vi.fn(), ask: vi.fn(), toast: vi.fn() }));
vi.mock('../api/client', async (original) => ({ ...await original<typeof import('../api/client')>(), getComparison: mocks.get, askComparison: mocks.ask }));
vi.mock('../components/ui/ToastContext', () => ({ useToast: () => mocks.toast }));
const products = ['one', 'two'].map((id, i) => ({ id, productTypeId: 'cup', productTypeName: 'Чашки', name: `Чашка ${id}`, price: 100 + i * 50, stockQuantity: 2, sku: id, categoryId: 'category', description: '', createdAt: '' }));
function openPage() {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={cache}><MemoryRouter><ComparisonPage /></MemoryRouter></QueryClientProvider>);
}
beforeEach(() => {
  localStorage.setItem('shoprag.comparison.v1', JSON.stringify(products));
  mocks.get.mockResolvedValue({ productTypeId: 'cup', productTypeName: 'Чашки', items: products.map((product, i) => ({ product, attributes: [{ name: 'Матеріал', value: 'Кераміка' }, { name: 'Об’єм', value: `${300 + i * 50} мл` }] })) });
  mocks.ask.mockResolvedValue({ answer: 'Друга чашка має більший об’єм.', referencedProductIds: ['one', 'two'] });
});
describe('comparison page', () => {
  it('aligns characteristics, hides equal rows and sends selected IDs to assistant', async () => {
    const user = userEvent.setup();
    openPage();
    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'Матеріал' })).toBeInTheDocument();
    await user.click(screen.getByLabelText('Лише відмінності'));
    expect(screen.queryByRole('rowheader', { name: 'Матеріал' })).not.toBeInTheDocument();
    expect(screen.getByRole('rowheader', { name: 'Об’єм' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Запитати асистента' }));
    await waitFor(() => expect(mocks.ask).toHaveBeenCalledWith(['one', 'two'], expect.any(String)));
    expect(await screen.findByText('Друга чашка має більший об’єм.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Очистити' }));
    expect(screen.getByText('Що будемо порівнювати?')).toBeInTheDocument();
  });
});
