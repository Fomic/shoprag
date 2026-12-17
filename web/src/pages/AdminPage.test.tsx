import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { uk } from '../i18n/uk';
import { AdminPage } from './AdminPage';

const mocks = vi.hoisted(() => ({ createProduct: vi.fn(), updateProduct: vi.fn(), deleteProduct: vi.fn(), updateStatus: vi.fn(), updateTracking: vi.fn(), toast: vi.fn(), uploadProductImage: vi.fn() }));
vi.mock('../api/client', async (load) => ({
  ...await load<typeof import('../api/client')>(),
  uploadProductImage: mocks.uploadProductImage,
}));
vi.mock('../api/hooks', () => ({
  useAdminProducts: () => ({ isPending: false, isError: false, data: { items: [], page: 1, pageSize: 25, totalCount: 0 }, refetch: vi.fn() }),
  useAdminOrders: () => ({ isPending: false, isError: false, data: { items: [], page: 1, pageSize: 20, totalCount: 0 }, refetch: vi.fn() }),
  useAdminCustomers: () => ({ isPending: false, isError: false, data: { items: [], page: 1, pageSize: 20, totalCount: 0 } }),
  useAdminReviews: () => ({ isPending: false, isError: false, data: { items: [], page: 1, pageSize: 20, totalCount: 0 } }),
  useAdminReviewReply: () => ({ isPending: false, mutateAsync: vi.fn() }),
  useReindexProductEmbeddings: () => ({ isPending: false, mutateAsync: vi.fn() }),
  useProductAttributes: () => ({ data: undefined }),
  useProductTypes: () => ({ isSuccess: true, data: [{ id: 'type-1', categoryId: 'category-1', name: 'Посуд', attributes: [] }] }),
  useCategories: () => ({ isPending: false, isError: false, data: [{ id: 'category-1', name: 'Категорія' }], refetch: vi.fn() }),
  useAdminProductMutations: () => ({ create: { mutateAsync: mocks.createProduct, isPending: false }, update: { mutateAsync: mocks.updateProduct, isPending: false }, remove: { mutateAsync: mocks.deleteProduct, isPending: false } }),
  useAdminOrderStatusMutation: () => ({ mutateAsync: mocks.updateStatus, isPending: false }),
  useAdminOrderTrackingMutation: () => ({ mutateAsync: mocks.updateTracking, isPending: false }),
}));
vi.mock('../components/ui/ToastContext', () => ({ useToast: () => mocks.toast }));

describe('AdminPage', () => {
  beforeEach(() => {
    mocks.createProduct.mockResolvedValue({});
    mocks.updateProduct.mockResolvedValue({});
    mocks.deleteProduct.mockResolvedValue(undefined);
    mocks.updateStatus.mockResolvedValue({});
    mocks.updateTracking.mockResolvedValue({});
  });

  it('validates and submits a product while keeping the admin key out of local storage', async () => {
    const user = userEvent.setup();
    render(<AdminPage />);

    await user.type(screen.getByLabelText(uk.admin.apiKey), 'test-admin-key');
    await user.click(screen.getByRole('button', { name: uk.admin.connect }));
    expect(window.localStorage.getItem('adminApiKey')).toBeNull();

    await user.click(screen.getByRole('button', { name: uk.admin.addProduct }));
    const editor = within(screen.getByRole('heading', { name: uk.admin.addProduct }).closest('form')!);
    await user.click(editor.getByRole('button', { name: uk.admin.save }));
    expect(await screen.findByText(uk.admin.nameRequired)).toBeInTheDocument();
    expect(mocks.createProduct).not.toHaveBeenCalled();

    let finishUpload!: (url: string) => void;
    mocks.uploadProductImage.mockReturnValueOnce(new Promise<string>((resolve) => { finishUpload = resolve; }));
    const image = new File(['test'], 'cup.png', { type: 'image/png' });
    await user.upload(editor.getByLabelText(uk.admin.uploadImage), image);
    expect(mocks.uploadProductImage).toHaveBeenCalledWith('test-admin-key', image);
    expect(editor.getByRole('button', { name: uk.admin.save })).toBeDisabled();
    finishUpload('/uploads/products/cup.png');
    expect(await editor.findByAltText(uk.admin.imagePreview)).toHaveAttribute('src', expect.stringContaining('/uploads/products/cup.png'));

    await user.type(screen.getByLabelText(uk.admin.productName), 'Чашка');
    await user.type(screen.getByLabelText(uk.admin.sku), 'CUP-42');
    await user.type(screen.getByLabelText(uk.admin.description), 'Керамічна чашка');
    await user.selectOptions(editor.getByLabelText(uk.admin.category), 'category-1');
    await user.selectOptions(editor.getByLabelText(uk.admin.productType), 'type-1');
    await user.type(screen.getByLabelText(uk.admin.price), '125');
    await user.type(screen.getByLabelText(uk.admin.stock), '8');
    await user.click(editor.getByRole('button', { name: uk.admin.save }));

    await waitFor(() => expect(mocks.createProduct).toHaveBeenCalledWith(expect.objectContaining({
      name: 'Чашка', description: 'Керамічна чашка', categoryId: 'category-1', price: 125, sku: 'CUP-42', stockQuantity: 8,
      productTypeId: 'type-1', attributes: [], brand: null, imageUrl: '/uploads/products/cup.png', isFeatured: false,
    })));
  });
});
