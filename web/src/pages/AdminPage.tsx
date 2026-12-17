import { useEffect, useState } from 'react';
import { zodResolver } from '@hookform/resolvers/zod';
import { KeyRound, Pencil, Plus, Search, Trash2 } from 'lucide-react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { useAdminCustomers, useAdminOrders, useAdminOrderStatusMutation, useAdminOrderTrackingMutation, useAdminProducts, useAdminProductMutations, useAdminReviews, useAdminReviewReply, useCategories, useProductAttributes, useProductTypes, useReindexProductEmbeddings } from '../api/hooks';
import { ApiError, resolveImageUrl, saveAdminProductType, uploadProductImage, type AdminCustomer, type AdminReview, type Order, type Product, type ProductInput, type ProductType } from '../api/client';
import { Button } from '../components/ui/Button';
import { EmptyState, ErrorMessage } from '../components/ui/Feedback';
import { Pagination } from '../components/ui/Pagination';
import { PriceTag } from '../components/ui/PriceTag';
import { Skeleton } from '../components/ui/Skeleton';
import { useToast } from '../components/ui/ToastContext';
import { uk } from '../i18n/uk';
import { AdminReturnsPanel } from './AdminReturnsPanel';
import { AdminDiscountsPanel } from './AdminDiscountsPanel';
import { AdminAssistantPanel } from './AdminAssistantPanel';
import { ProductPrice } from '../components/ProductPrice';

type Section = 'products' | 'orders' | 'customers' | 'reviews' | 'returns' | 'discounts' | 'assistant';

export function AdminPage() {
  const [keyDraft, setKeyDraft] = useState('');
  const [apiKey, setApiKey] = useState('');
  const [section, setSection] = useState<Section>('products');
  const [page, setPage] = useState(1);
  const [reviewCustomerFilter, setReviewCustomerFilter] = useState<{ id: string; name: string } | null>(null);
  const [editingProduct, setEditingProduct] = useState<Product | null>(null);
  const [showProductForm, setShowProductForm] = useState(false);
  const [sessionVersion, setSessionVersion] = useState(0);
  const products = useAdminProducts(apiKey, page, section === 'products', sessionVersion);
  const orders = useAdminOrders(apiKey, page, section === 'orders', sessionVersion);
  const customers = useAdminCustomers(apiKey, page, section === 'customers');
  const reviews = useAdminReviews(apiKey, page, section === 'reviews', reviewCustomerFilter?.id);
  const reviewReply = useAdminReviewReply(apiKey);
  const categories = useCategories();
  const productMutations = useAdminProductMutations(apiKey);
  const embeddingReindex = useReindexProductEmbeddings(apiKey);
  const orderStatusMutation = useAdminOrderStatusMutation(apiKey);
  const orderTrackingMutation = useAdminOrderTrackingMutation(apiKey);
  const toast = useToast();

  const connect = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const candidate = keyDraft.trim();
    if (!candidate) return;
    setPage(1);
    setSessionVersion((version) => version + 1);
    setApiKey(candidate);
    setKeyDraft('');
  };

  const saveProduct = async (input: ProductInput) => {
    try {
      if (editingProduct) await productMutations.update.mutateAsync({ id: editingProduct.id, input });
      else await productMutations.create.mutateAsync(input);
      setShowProductForm(false);
      setEditingProduct(null);
      toast(uk.admin.productSaved, 'success');
    } catch {
      toast(uk.admin.saveFailed, 'danger');
    }
  };

  const deleteProduct = async (product: Product) => {
    if (!window.confirm(uk.admin.deleteConfirmation)) return;
    try {
      await productMutations.remove.mutateAsync(product.id);
      toast(uk.admin.productDeleted, 'success');
    } catch {
      toast(uk.admin.deleteFailed, 'danger');
    }
  };

  const updateStatus = async (order: Order, status: string) => {
    try {
      await orderStatusMutation.mutateAsync({ id: order.id, status });
      toast(uk.admin.statusSaved, 'success');
    } catch {
      toast(uk.admin.statusFailed, 'danger');
    }
  };

  const updateTracking = async (order: Order, input: { carrierName: string; trackingNumber: string; trackingUrl?: string }) => {
    try {
      await orderTrackingMutation.mutateAsync({ id: order.id, ...input });
      toast(uk.admin.trackingSaved, 'success');
    } catch {
      toast(uk.admin.trackingFailed, 'danger');
    }
  };

  const reindexEmbeddings = async () => {
    try {
      const count = await embeddingReindex.mutateAsync();
      toast(uk.admin.searchIndexUpdated(count), 'success');
    } catch (error) {
      const detail = error instanceof Error && error.message !== 'An unexpected error occurred' ? error.message : uk.admin.searchIndexFailed;
      toast(detail, 'danger');
    }
  };

  return <div className="mx-auto max-w-6xl space-y-7">
    <header><p className="section-eyebrow">{uk.brand}</p><h1 className="section-title">{uk.admin.title}</h1><p className="mt-2 text-muted">{uk.admin.subtitle}</p></header>
    <form className="surface-card grid gap-3 p-4 sm:grid-cols-[1fr_auto] sm:items-end sm:p-5" onSubmit={connect}>
      <div className="space-y-2"><label className="form-label" htmlFor="admin-api-key">{uk.admin.apiKey}</label><input id="admin-api-key" className="field" type="password" autoComplete="off" value={keyDraft} onChange={(event) => setKeyDraft(event.target.value)} aria-describedby="admin-key-hint" /><p id="admin-key-hint" className="text-xs text-muted">{uk.admin.apiKeyHint}</p></div>
      <Button type="submit" disabled={!keyDraft.trim()}><KeyRound aria-hidden="true" size={17} />{uk.admin.connect}</Button>
    </form>

    {apiKey && <>
      {((section === 'products' && products.isError) || (section === 'orders' && orders.isError) || (section === 'customers' && customers.isError) || (section === 'reviews' && reviews.isError)) && <ErrorMessage message={uk.admin.connectionFailed} onRetry={() => { void (section === 'products' ? products.refetch() : section === 'orders' ? orders.refetch() : section === 'customers' ? customers.refetch() : reviews.refetch()); }} />}
      <div role="tablist" aria-label={uk.admin.title} className="flex flex-wrap gap-2 border-b border-border-soft">
        <button type="button" role="tab" aria-selected={section === 'discounts'} className={`nav-link ${section === 'discounts' ? 'nav-link-active' : ''}`} onClick={() => { setSection('discounts'); setPage(1); }}>Знижки</button>
        <button type="button" role="tab" aria-selected={section === 'products'} className={`nav-link ${section === 'products' ? 'nav-link-active' : ''}`} onClick={() => { setSection('products'); setPage(1); }}>{uk.admin.products}</button>
        <button type="button" role="tab" aria-selected={section === 'orders'} className={`nav-link ${section === 'orders' ? 'nav-link-active' : ''}`} onClick={() => { setSection('orders'); setPage(1); }}>{uk.admin.orders}</button>
        <button type="button" role="tab" aria-selected={section === 'customers'} className={`nav-link ${section === 'customers' ? 'nav-link-active' : ''}`} onClick={() => { setReviewCustomerFilter(null); setSection('customers'); setPage(1); }}>{uk.admin.customers}</button>
        <button type="button" role="tab" aria-selected={section === 'reviews'} className={`nav-link ${section === 'reviews' ? 'nav-link-active' : ''}`} onClick={() => { setReviewCustomerFilter(null); setSection('reviews'); setPage(1); }}>{uk.admin.reviews}</button>
        <button type="button" role="tab" aria-selected={section === 'returns'} className={`nav-link ${section === 'returns' ? 'nav-link-active' : ''}`} onClick={() => { setSection('returns'); setPage(1); }}>{uk.returns.title}</button>
        {import.meta.env.DEV && <button type="button" role="tab" aria-selected={section === 'assistant'} className={`nav-link ${section === 'assistant' ? 'nav-link-active' : ''}`} onClick={() => setSection('assistant')}>{uk.admin.assistantTesting}</button>}
      </div>
      <div role="tabpanel" className="space-y-5">
        {section === 'discounts' && <AdminDiscountsPanel apiKey={apiKey} sessionVersion={sessionVersion} />}
        {section === 'assistant' && <AdminAssistantPanel apiKey={apiKey} sessionVersion={sessionVersion} />}
        {section === 'returns' && <AdminReturnsPanel apiKey={apiKey} sessionVersion={sessionVersion} page={page} onPageChange={setPage} />}
        {section === 'products' && <section aria-label={uk.admin.products}>
          <div className="mb-4 flex flex-wrap items-center justify-between gap-3"><p className="text-sm text-muted">{uk.admin.productsCount}: {products.data?.totalCount ?? 0}<span className="mt-1 block">{uk.admin.searchIndexHelp}</span></p>
            <div className="flex flex-wrap gap-2"><Button variant="secondary" loading={embeddingReindex.isPending} onClick={() => void reindexEmbeddings()}><Search aria-hidden="true" size={17} />{uk.admin.reindexSearch}</Button>
              {!showProductForm && <Button onClick={() => { setEditingProduct(null); setShowProductForm(true); }}><Plus aria-hidden="true" size={18} />{uk.admin.addProduct}</Button>}</div>
          </div>
          {(showProductForm || editingProduct) && <ProductEditor key={editingProduct?.id ?? 'new'} apiKey={apiKey} categories={categories.data ?? []} initial={editingProduct ?? undefined} saving={productMutations.create.isPending || productMutations.update.isPending} onCancel={() => { setShowProductForm(false); setEditingProduct(null); }} onSave={saveProduct} />}
          <ProductTypeManager apiKey={apiKey} categories={categories.data ?? []} />
          {categories.isError && <ErrorMessage onRetry={() => void categories.refetch()} />}
          {products.isPending ? <ProductListSkeleton /> : products.isError ? null : products.data.items.length === 0 ? <EmptyState title={uk.admin.noProducts} /> : <>
            <ul className="grid gap-3">{products.data.items.map((product) => <li key={product.id} className="surface-card flex flex-wrap items-center gap-3 p-4">
              <div className="min-w-0 flex-1"><h2 className="break-words font-semibold">{product.name}</h2><p className="mt-1 break-all text-xs text-muted">{uk.admin.sku}: {product.sku}</p><p className="mt-1 text-sm text-muted">{uk.admin.stock}: {product.stockQuantity}</p></div>
              <ProductPrice price={product.price} originalPrice={product.originalPrice} badge />
              <div className="flex gap-2"><Button variant="secondary" size="sm" aria-label={`${uk.admin.editProduct}: ${product.name}`} onClick={() => { setEditingProduct(product); setShowProductForm(false); }}><Pencil aria-hidden="true" size={16} />{uk.admin.editProduct}</Button><Button variant="danger" size="sm" aria-label={`${uk.admin.deleteProduct}: ${product.name}`} loading={productMutations.remove.isPending} onClick={() => void deleteProduct(product)}><Trash2 aria-hidden="true" size={16} />{uk.admin.deleteProduct}</Button></div>
            </li>)}</ul>
            <Pagination page={page} pageSize={products.data.pageSize} totalCount={products.data.totalCount} onPageChange={setPage} />
          </>}
        </section>}
        {section === 'orders' && <OrderManagement orders={orders.data?.items ?? []} totalCount={orders.data?.totalCount ?? 0} page={page} pageSize={orders.data?.pageSize ?? 20} loading={orders.isPending} onRetry={() => void orders.refetch()} onPageChange={setPage} onStatusChange={(order, status) => void updateStatus(order, status)} onTrackingChange={(order, input) => void updateTracking(order, input)} saving={orderStatusMutation.isPending || orderTrackingMutation.isPending} />}
        {section === 'customers' && <CustomerManagement customers={customers.data?.items ?? []} totalCount={customers.data?.totalCount ?? 0} page={page} pageSize={customers.data?.pageSize ?? 20} loading={customers.isPending} onPageChange={setPage} onShowReviews={(customer) => { setReviewCustomerFilter({ id: customer.id, name: customer.name }); setSection('reviews'); setPage(1); }} />}
        {section === 'reviews' && <ReviewManagement reviews={reviews.data?.items ?? []} totalCount={reviews.data?.totalCount ?? 0} page={page} pageSize={reviews.data?.pageSize ?? 20} loading={reviews.isPending} filterCustomerName={reviewCustomerFilter?.name} onClearCustomerFilter={() => { setReviewCustomerFilter(null); setPage(1); }} onPageChange={setPage} onReply={(id, reply) => reviewReply.mutateAsync({ id, reply })} saving={reviewReply.isPending} />}
      </div>
    </>}
  </div>;
}

const productSchema = z.object({
  name: z.string().trim().min(2, uk.admin.nameRequired),
  description: z.string().trim().min(1, uk.admin.descriptionRequired),
  price: z.coerce.number().positive(uk.admin.priceInvalid),
  categoryId: z.string().min(1, uk.admin.categoryRequired),
  sku: z.string().trim().min(1, uk.admin.skuRequired),
  stockQuantity: z.coerce.number().int().min(0, uk.admin.stockInvalid),
  originalPrice: z.preprocess((value) => value === '' || value === undefined ? undefined : Number(value), z.number().positive().optional()),
}).refine((product) => product.originalPrice === undefined || product.originalPrice > product.price, { path: ['originalPrice'], message: uk.admin.discountHint });
type ProductFormInput = z.input<typeof productSchema>;
type ProductFormValues = z.output<typeof productSchema>;

function ProductEditor({ apiKey, categories, initial, saving, onSave, onCancel }: {
  apiKey: string;
  categories: { id: string; name: string }[];
  initial?: Product;
  saving: boolean;
  onSave: (input: ProductInput) => Promise<void>;
  onCancel: () => void;
}) {
  const { register, handleSubmit, watch, formState: { errors, isSubmitting } } = useForm<ProductFormInput, unknown, ProductFormValues>({
    resolver: zodResolver(productSchema),
    defaultValues: initial ? { name: initial.name, description: initial.description, price: initial.price, categoryId: initial.categoryId, sku: initial.sku, stockQuantity: initial.stockQuantity, originalPrice: initial.originalPrice ?? undefined } : undefined,
  });
  const categoryId = watch('categoryId');
  const types = useProductTypes(categoryId || undefined);
  const savedAttributes = useProductAttributes(initial?.id ?? '');
  const [productTypeId, setProductTypeId] = useState(initial?.productTypeId ?? '');
  const [brand, setBrand] = useState(initial?.brand ?? '');
  const [imageUrl, setImageUrl] = useState(initial?.imageUrl ?? '');
  const [isFeatured, setIsFeatured] = useState(initial?.isFeatured ?? false);
  const [attributes, setAttributes] = useState<Record<string, string>>({});
  const [uploading, setUploading] = useState(false);
  const [uploadError, setUploadError] = useState<string>();
  const attributesUnavailable = Boolean(initial && (savedAttributes.isPending || savedAttributes.isError));
  const localImage = imageUrl.startsWith('/uploads/products/');
  const imagePreview = resolveImageUrl(imageUrl.trim());
  useEffect(() => { if (savedAttributes.data) setAttributes(Object.fromEntries(savedAttributes.data.map((item) => [item.name, item.value]))); }, [savedAttributes.data]);
  useEffect(() => { if (productTypeId && types.isSuccess && !types.data.some((item) => item.id === productTypeId)) setProductTypeId(''); }, [categoryId, types.data, types.isSuccess, productTypeId]);
  const selectedType = types.data?.find((item) => item.id === productTypeId);
  const submit = handleSubmit((values) => {
    if (uploading || attributesUnavailable) return;
    if (!selectedType) { window.alert(uk.admin.typeRequired); return; }
    const requiredMissing = selectedType?.attributes.find((item) => item.isRequired && !attributes[item.name]?.trim());
    if (requiredMissing) { window.alert(`${requiredMissing.name}: ${uk.admin.attributeRequired}`); return; }
    const allowedNames = new Set(selectedType.attributes.map((attribute) => attribute.name));
    return onSave({ ...values, productTypeId, brand: brand.trim() || null, imageUrl: imageUrl.trim() || null, isFeatured, attributes: Object.entries(attributes).filter(([name, value]) => allowedNames.has(name) && value.trim()).map(([name, value]) => ({ name, value: value.trim() })) });
  });

  const uploadImage = async (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.currentTarget.files?.[0];
    if (!file) return;
    event.currentTarget.value = '';
    setUploadError(undefined);
    if (file.size === 0 || file.size > 8 * 1024 * 1024) {
      setUploadError(uk.admin.imageTooLarge);
      return;
    }
    setUploading(true);
    try {
      setImageUrl(await uploadProductImage(apiKey, file));
    } catch (error) {
      setUploadError(error instanceof ApiError && error.status === 413 ? uk.admin.imageTooLarge
        : error instanceof ApiError && error.status === 400 ? error.message
        : uk.admin.imageUploadFailed);
    } finally {
      setUploading(false);
    }
  };

  return <form className="surface-card mb-5 grid gap-4 p-5 sm:grid-cols-2 md:p-6" noValidate onSubmit={(event) => void submit(event)}>
    <h2 className="text-lg font-bold sm:col-span-2">{initial ? uk.admin.editProduct : uk.admin.addProduct}</h2>
    <FormField id="admin-product-name" label={uk.admin.productName} error={errors.name?.message}><input id="admin-product-name" className="field" autoComplete="off" {...register('name')} /></FormField>
    <FormField id="admin-product-sku" label={uk.admin.sku} error={errors.sku?.message}><input id="admin-product-sku" className="field" autoComplete="off" {...register('sku')} /></FormField>
    <FormField id="admin-product-description" label={uk.admin.description} error={errors.description?.message}><textarea id="admin-product-description" className="field min-h-28 resize-y" {...register('description')} /></FormField>
    <FormField id="admin-product-category" label={uk.admin.category} error={errors.categoryId?.message}><select id="admin-product-category" className="field" defaultValue={initial?.categoryId ?? ''} {...register('categoryId')}><option value="">{uk.admin.chooseCategory}</option>{categories.map((category) => <option key={category.id} value={category.id}>{category.name}</option>)}</select></FormField>
    <FormField id="admin-product-type" label={uk.admin.productType}><select id="admin-product-type" className="field" value={productTypeId} disabled={!categoryId} onChange={(event) => setProductTypeId(event.target.value)}><option value="">{uk.admin.chooseProductType}</option>{types.data?.map((type) => <option key={type.id} value={type.id}>{type.name}</option>)}</select></FormField>
    <FormField id="admin-product-brand" label={uk.admin.brand}><input id="admin-product-brand" className="field" maxLength={200} value={brand} onChange={(event) => setBrand(event.target.value)} /></FormField>
    <FormField id="admin-product-image" label={uk.admin.imageUrl}>
      <input id="admin-product-image" className="field" type="url" placeholder="https://" maxLength={1000}
        value={localImage ? '' : imageUrl} disabled={uploading} onChange={(event) => { setImageUrl(event.target.value); setUploadError(undefined); }} />
    </FormField>
    <FormField id="admin-product-image-file" label={uk.admin.uploadImage} error={uploadError}>
      <input id="admin-product-image-file" className="field" type="file" accept=".jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp"
        aria-describedby="admin-product-image-hint" disabled={uploading || saving || isSubmitting} onChange={(event) => void uploadImage(event)} />
      <p id="admin-product-image-hint" className="text-xs text-muted">{uk.admin.imageUploadLimit}</p>
    </FormField>
    {uploading && <p className="text-sm text-muted sm:col-span-2" role="status">{uk.admin.imageUploading}</p>}
    {imagePreview && <div className="flex flex-wrap items-start gap-3 sm:col-span-2">
      <img className="h-40 max-w-full rounded-control object-contain" src={imagePreview} alt={uk.admin.imagePreview} />
      <Button type="button" variant="secondary" size="sm" disabled={uploading} onClick={() => { setImageUrl(''); setUploadError(undefined); }}>{uk.admin.removeImage}</Button>
    </div>}
    {localImage && imageUrl !== initial?.imageUrl && !uploading && <p className="text-sm text-muted sm:col-span-2" role="status">{uk.admin.imageUploaded}</p>}
    {initial && savedAttributes.isError && <div className="sm:col-span-2"><ErrorMessage message={uk.admin.attributesLoadFailed} onRetry={() => void savedAttributes.refetch()} /></div>}
    {selectedType?.attributes.map((attribute) => <FormField key={attribute.id} id={`attribute-${attribute.id}`} label={`${attribute.name}${attribute.isRequired ? ' *' : ''}`}><input id={`attribute-${attribute.id}`} className="field" value={attributes[attribute.name] ?? ''} required={attribute.isRequired} onChange={(event) => setAttributes((current) => ({ ...current, [attribute.name]: event.target.value }))} /></FormField>)}
    <FormField id="admin-product-price" label={uk.admin.price} error={errors.price?.message}><input id="admin-product-price" className="field" type="number" min="0.01" step="0.01" {...register('price')} /></FormField>
    <FormField id="admin-product-original-price" label={uk.admin.originalPrice} error={errors.originalPrice?.message}><input id="admin-product-original-price" className="field" type="number" min="0.01" step="0.01" aria-describedby="admin-product-discount-hint" {...register('originalPrice')} /><span id="admin-product-discount-hint" className="text-xs text-muted">{uk.admin.discountHint}</span></FormField>
    <FormField id="admin-product-stock" label={uk.admin.stock} error={errors.stockQuantity?.message}><input id="admin-product-stock" className="field" type="number" min="0" step="1" {...register('stockQuantity')} /></FormField>
    <label className="catalog-checkbox sm:col-span-2"><input type="checkbox" checked={isFeatured} onChange={(event) => setIsFeatured(event.target.checked)} /><span>{uk.admin.featuredProduct}</span></label>
    <div className="flex flex-wrap gap-3 sm:col-span-2"><Button type="submit" loading={saving || isSubmitting} disabled={uploading || attributesUnavailable}>{uk.admin.save}</Button><Button type="button" variant="secondary" onClick={onCancel}>{uk.admin.cancel}</Button></div>
  </form>;
}

function ProductTypeManager({ apiKey, categories }: { apiKey: string; categories: { id: string; name: string }[] }) {
  const [categoryId, setCategoryId] = useState('');
  const types = useProductTypes(categoryId || undefined);
  const [selectedId, setSelectedId] = useState('');
  const [name, setName] = useState('');
  const [attributes, setAttributes] = useState<{ name: string; isRequired: boolean; isFilterable: boolean }[]>([]);
  const toast = useToast();
  const selected = types.data?.find((type) => type.id === selectedId);
  useEffect(() => {
    setName(selected?.name ?? '');
    setAttributes(selected?.attributes.map(({ name: attributeName, isRequired, isFilterable }) => ({ name: attributeName, isRequired, isFilterable })) ?? []);
  }, [selectedId, selected?.name, selected?.attributes]);
  const save = async () => {
    if (!categoryId || !name.trim()) return;
    try {
      await saveAdminProductType(apiKey, { id: selectedId || undefined, categoryId, name: name.trim(), attributes: attributes.filter((attribute) => attribute.name.trim()).map((attribute) => ({ ...attribute, name: attribute.name.trim() })) });
      setSelectedId(''); setName(''); setAttributes([]); await types.refetch(); toast(uk.admin.typeSaved, 'success');
    } catch { toast(uk.admin.typeSaveFailed, 'danger'); }
  };
  return <details className="surface-card mb-5 p-5"><summary className="cursor-pointer font-bold">{uk.admin.typeManager}</summary><div className="mt-4 grid gap-4">
    <div className="grid gap-3 sm:grid-cols-2"><label className="grid gap-2"><span className="form-label">{uk.admin.category}</span><select className="field" value={categoryId} onChange={(event) => { setCategoryId(event.target.value); setSelectedId(''); }}><option value="">{uk.admin.chooseCategory}</option>{categories.map((category) => <option key={category.id} value={category.id}>{category.name}</option>)}</select></label>
      <label className="grid gap-2"><span className="form-label">{uk.admin.productType}</span><select className="field" value={selectedId} onChange={(event) => setSelectedId(event.target.value)} disabled={!categoryId}><option value="">{uk.admin.createNewType}</option>{types.data?.map((type: ProductType) => <option key={type.id} value={type.id}>{type.name}</option>)}</select></label></div>
    <label className="grid gap-2"><span className="form-label">{uk.admin.typeName}</span><input className="field" value={name} maxLength={100} onChange={(event) => setName(event.target.value)} /></label>
    <div className="grid gap-3">{attributes.map((attribute, index) => <div className="grid gap-2 rounded-control border border-border-soft p-3 sm:grid-cols-[1fr_auto_auto] sm:items-center" key={index}>
      <input className="field" aria-label={uk.admin.attributeName} placeholder={uk.admin.attributeName} value={attribute.name} maxLength={100} onChange={(event) => setAttributes((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, name: event.target.value } : item))} />
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={attribute.isRequired} onChange={(event) => setAttributes((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, isRequired: event.target.checked } : item))} />{uk.admin.requiredAttribute}</label>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={attribute.isFilterable} onChange={(event) => setAttributes((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, isFilterable: event.target.checked } : item))} />{uk.admin.filterableAttribute}</label>
    </div>)}<Button variant="secondary" onClick={() => setAttributes((current) => [...current, { name: '', isRequired: false, isFilterable: true }])}>{uk.admin.addAttribute}</Button></div>
    <div><Button onClick={() => void save()} disabled={!categoryId || !name.trim()}>{uk.admin.saveType}</Button></div>
  </div></details>;
}

function FormField({ id, label, error, children }: { id: string; label: string; error?: string; children: React.ReactNode }) {
  const errorId = `${id}-error`;
  return <div className="min-w-0 space-y-2"><label htmlFor={id} className="form-label">{label}</label>{children}{error && <p id={errorId} className="text-sm font-medium text-danger" role="alert">{error}</p>}</div>;
}

function ProductListSkeleton() {
  return <div className="grid gap-3" role="status" aria-label={uk.common.loading}>{[1, 2, 3].map((item) => <Skeleton key={item} className="h-24 w-full" />)}</div>;
}

function OrderManagement({ orders, totalCount, page, pageSize, loading, saving, onRetry, onPageChange, onStatusChange, onTrackingChange }: {
  orders: Order[];
  totalCount: number;
  page: number;
  pageSize: number;
  loading: boolean;
  saving: boolean;
  onRetry: () => void;
  onPageChange: (page: number) => void;
  onStatusChange: (order: Order, status: string) => void;
  onTrackingChange: (order: Order, input: { carrierName: string; trackingNumber: string; trackingUrl?: string }) => void;
}) {
  const [selectedStatus, setSelectedStatus] = useState<Record<string, string>>({});
  if (loading) return <div className="grid gap-3" role="status" aria-label={uk.common.loading}>{[1, 2, 3].map((item) => <Skeleton key={item} className="h-48 w-full" />)}</div>;
  if (orders.length === 0 && totalCount > 0) return <ErrorMessage onRetry={onRetry} />;
  if (orders.length === 0) return <EmptyState title={uk.admin.noOrders} />;
  return <>
    <p className="mb-3 text-sm text-muted">{uk.admin.ordersCount}: {totalCount}</p>
    <ul className="grid gap-4">{orders.map((order) => {
      const status = selectedStatus[order.id] ?? order.status;
      const hasNovaPoshtaRefs = Boolean(order.novaPoshtaCityRef || order.novaPoshtaWarehouseRef);
      return <li key={order.id} className="surface-card space-y-4 p-5 md:p-6">
        <div className="flex flex-wrap items-start justify-between gap-3"><div className="min-w-0"><h2 className="break-all font-bold">{uk.account.orderNumber} · {order.id}</h2><p className="mt-1 text-sm text-muted">{uk.admin.orderCustomer}: {order.recipientName}</p><p className="text-sm text-muted">{uk.admin.orderDate}: {formatDate(order.createdAt)}</p></div><PriceTag price={order.total} className="text-lg font-bold" /></div>
        <section className="grid gap-4 rounded-control border border-border-soft bg-page p-4 md:grid-cols-2" aria-label={uk.admin.orderDetails}>
          <div className="min-w-0 space-y-2">
            <h3 className="font-semibold">{uk.admin.orderRecipient}</h3>
            <p className="break-all text-sm">{order.recipientName}</p>
            <a className="block break-all text-sm text-brand-strong underline underline-offset-2" href={`mailto:${order.email}`}>{order.email}</a>
            <a className="block text-sm text-brand-strong underline underline-offset-2" href={`tel:${order.phone}`}>{order.phone || '—'}</a>
            <p className="break-all text-xs text-muted">{uk.admin.orderCustomerId}: {order.customerId}</p>
          </div>
          <div className="min-w-0 space-y-2">
            <h3 className="font-semibold">{uk.checkout.address}</h3>
            <p className="whitespace-pre-wrap break-words text-sm">{order.shippingAddress || '—'}</p>
            {order.paymentMethod === 'NovaPoshtaCashOnDelivery' && <p className="text-sm font-semibold">{uk.checkout.cashOnDelivery} · <PriceTag price={order.total} /></p>}
            {order.novaPoshtaCityName && <p className="break-words text-sm"><span className="text-muted">{uk.admin.novaPoshtaCity}: </span>{order.novaPoshtaCityName}</p>}
            {order.novaPoshtaWarehouseName && <p className="break-words text-sm"><span className="text-muted">{uk.admin.novaPoshtaPoint}: </span>{order.novaPoshtaWarehouseName}</p>}
            {hasNovaPoshtaRefs && <details className="pt-1"><summary className="min-h-9 cursor-pointer text-xs font-semibold text-brand-strong">{uk.admin.novaPoshtaReferences}</summary><div className="grid gap-1 break-all font-mono text-[0.7rem] text-muted">
              {order.novaPoshtaCityRef && <p>City Ref: {order.novaPoshtaCityRef}</p>}
              {order.novaPoshtaWarehouseRef && <p>Warehouse Ref: {order.novaPoshtaWarehouseRef}</p>}
            </div></details>}
          </div>
        </section>
        <section className="space-y-3" aria-label={uk.admin.orderContents}>
          <div className="flex flex-wrap items-baseline justify-between gap-2"><h3 className="font-semibold">{uk.admin.orderContents}</h3><span className="text-sm text-muted">{uk.admin.orderItemCount(order.items.reduce((sum, item) => sum + item.quantity, 0))}</span></div>
          {order.items.length > 0 ? <ul className="divide-y divide-border-soft rounded-control border border-border-soft">
            {order.items.map((item) => <li key={item.productId} className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2 p-3">
              <div className="min-w-0"><p className="break-words text-sm font-semibold">{item.productName}</p><p className="mt-1 text-xs text-muted">{uk.admin.orderUnitPrice}: <PriceTag price={item.unitPrice} /> · {uk.admin.orderQuantity}: {item.quantity}</p></div>
              <PriceTag price={item.lineTotal} className="shrink-0 text-sm font-bold" />
            </li>)}
          </ul> : <p className="text-sm text-muted">{uk.admin.noOrderItems}</p>}
          <div className="flex justify-end gap-3 border-t border-border-soft pt-3 font-bold"><span>{uk.admin.orderTotal}</span><PriceTag price={order.total} /></div>
        </section>
        <div className="grid gap-3 sm:grid-cols-[1fr_auto] sm:items-end"><div className="space-y-2"><label className="form-label" htmlFor={`order-status-${order.id}`}>{uk.admin.orderStatus}</label><select className="field" id={`order-status-${order.id}`} value={status} onChange={(event) => setSelectedStatus((previous) => ({ ...previous, [order.id]: event.target.value }))}>{Object.entries(uk.checkout.statuses).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select><p className="text-xs text-muted">{order.canBeCancelled ? uk.admin.customerCancellationAllowed : uk.admin.customerCancellationUnavailable}</p></div><Button size="sm" loading={saving} disabled={saving || status === order.status} onClick={() => onStatusChange(order, status)}>{uk.admin.save}</Button></div>
        {(order.carrierName || order.trackingNumber || order.trackingUrl) && <section className="grid gap-2 rounded-control border border-border-soft p-3 text-sm sm:grid-cols-2" aria-label={uk.account.deliveryTracking}>
          {order.carrierName && <p><span className="text-muted">{uk.admin.carrierName}: </span>{order.carrierName}</p>}
          {order.trackingNumber && <p><span className="text-muted">{uk.admin.trackingNumber}: </span>{order.trackingNumber}</p>}
          {order.trackingUrl && <a className="break-all text-brand-strong underline underline-offset-2 sm:col-span-2" href={order.trackingUrl} target="_blank" rel="noreferrer">{uk.admin.trackingUrl}</a>}
        </section>}
        {['Shipped', 'Delivered'].includes(order.status) && <form className="grid gap-3 border-t border-border-soft pt-4 sm:grid-cols-2" onSubmit={(event) => { event.preventDefault(); const values = new FormData(event.currentTarget); onTrackingChange(order, { carrierName: String(values.get('carrierName') ?? '').trim(), trackingNumber: String(values.get('trackingNumber') ?? '').trim(), trackingUrl: String(values.get('trackingUrl') ?? '').trim() || undefined }); }}>
          <label className="grid gap-2"><span className="form-label">{uk.admin.carrierName}</span><input className="field" name="carrierName" required maxLength={100} defaultValue={order.carrierName ?? ''} /></label>
          <label className="grid gap-2"><span className="form-label">{uk.admin.trackingNumber}</span><input className="field" name="trackingNumber" required maxLength={100} defaultValue={order.trackingNumber ?? ''} /></label>
          <label className="grid gap-2 sm:col-span-2"><span className="form-label">{uk.admin.trackingUrl}</span><input className="field" name="trackingUrl" type="url" pattern="https://.*" maxLength={500} placeholder="https://" defaultValue={order.trackingUrl ?? ''} /></label>
          <div><Button type="submit" size="sm" loading={saving}>{uk.admin.saveTracking}</Button></div>
        </form>}
        <details className="border-t border-border-soft pt-3"><summary className="min-h-11 cursor-pointer py-2 font-semibold text-brand-strong">{uk.admin.statusHistory}</summary><ol className="grid gap-2 pb-2">{order.statusHistory.map((entry, index) => <li key={`${entry.status}-${entry.changedAt}-${index}`} className="flex flex-wrap justify-between gap-2 text-sm"><span>{uk.checkout.statuses[entry.status as keyof typeof uk.checkout.statuses] ?? entry.status}</span><time className="text-muted" dateTime={entry.changedAt}>{formatDateTime(entry.changedAt)}</time></li>)}</ol></details>
      </li>;
    })}</ul>
    <Pagination page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={onPageChange} />
  </>;
}

function formatDate(value: string): string {
  return new Intl.DateTimeFormat('uk-UA', { dateStyle: 'medium' }).format(new Date(value));
}

function formatDateTime(value: string): string {
  return new Intl.DateTimeFormat('uk-UA', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
}

function CustomerManagement({ customers, totalCount, page, pageSize, loading, onPageChange, onShowReviews }: { customers: AdminCustomer[]; totalCount: number; page: number; pageSize: number; loading: boolean; onPageChange: (page: number) => void; onShowReviews: (customer: AdminCustomer) => void }) {
  if (loading) return <ProductListSkeleton />;
  if (!customers.length) return <EmptyState title={uk.admin.noCustomers} />;
  return <>
    <p className="mb-3 text-sm text-muted">{uk.admin.customers}: {totalCount}</p>
    <ul className="grid gap-3">{customers.map((customer) => <li key={customer.id} className="surface-card grid gap-2 p-4 sm:grid-cols-[minmax(0,1fr)_repeat(3,auto)] sm:items-center">
      <div className="min-w-0"><h2 className="font-semibold">{customer.name}</h2><p className="break-all text-sm text-muted">{customer.email}</p></div>
      <p className="text-sm">{uk.admin.customerOrders}: <strong>{customer.orderCount}</strong></p>
      <p className="text-sm">{uk.admin.successfulOrders}: <strong>{customer.deliveredOrderCount}</strong></p>
      <div className="flex flex-wrap items-center gap-2"><p className="text-sm">{uk.admin.customerReviews}: <strong>{customer.reviewCount}</strong></p><Button variant="secondary" size="sm" disabled={customer.reviewCount === 0} onClick={() => onShowReviews(customer)}>{uk.admin.showCustomerReviews}</Button></div>
    </li>)}</ul>
    <Pagination page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={onPageChange} />
  </>;
}

function ReviewManagement({ reviews, totalCount, page, pageSize, loading, saving, filterCustomerName, onClearCustomerFilter, onPageChange, onReply }: {
  reviews: AdminReview[]; totalCount: number; page: number; pageSize: number; loading: boolean; saving: boolean;
  filterCustomerName?: string; onClearCustomerFilter: () => void;
  onPageChange: (page: number) => void; onReply: (id: string, reply: string) => Promise<unknown>;
}) {
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const toast = useToast();
  if (loading) return <ProductListSkeleton />;
  return <>
    {filterCustomerName && <div className="flex flex-wrap items-center justify-between gap-3 rounded-control border border-border-soft bg-page p-3 text-sm"><span>{uk.admin.customerReviewsFor}: <strong>{filterCustomerName}</strong></span><Button variant="secondary" size="sm" onClick={onClearCustomerFilter}>{uk.admin.allReviews}</Button></div>}
    {!reviews.length && <EmptyState title={uk.admin.noReviews} />}
    {reviews.length > 0 && <>
    <ul className="grid gap-4">{reviews.map((review) => <li key={review.id} className="surface-card space-y-3 p-4 md:p-5">
      <div className="flex flex-wrap items-start justify-between gap-2"><div><h2 className="font-semibold">{review.productName}</h2><p className="text-sm text-muted">{review.customerName} · {review.customerEmail}</p></div><span className="rounded-full bg-amber-100 px-3 py-1 text-sm font-bold text-amber-900">★ {review.rating}/5</span></div>
      <p className="whitespace-pre-wrap text-sm">{review.comment}</p>
      {review.storeReply && <div className="rounded-control border border-border-soft bg-page p-3"><p className="text-xs font-bold uppercase tracking-wide text-muted">{uk.admin.merchantReply}</p><p className="mt-1 whitespace-pre-wrap text-sm">{review.storeReply}</p></div>}
      <form className="grid gap-2 border-t border-border-soft pt-3" onSubmit={(event) => { event.preventDefault(); const reply = (drafts[review.id] ?? review.storeReply ?? '').trim(); if (reply.length < 2) return; void onReply(review.id, reply).then(() => { setDrafts((current) => ({ ...current, [review.id]: reply })); toast(uk.admin.replySaved, 'success'); }).catch(() => toast(uk.admin.replyFailed, 'danger')); }}>
        <label className="form-label" htmlFor={`review-reply-${review.id}`}>{uk.admin.replyToReview}</label>
        <textarea id={`review-reply-${review.id}`} className="field min-h-20 resize-y" maxLength={2000} value={drafts[review.id] ?? review.storeReply ?? ''} onChange={(event) => setDrafts((current) => ({ ...current, [review.id]: event.target.value }))} />
        <div><Button size="sm" loading={saving}>{uk.admin.saveReply}</Button></div>
      </form>
    </li>)}</ul>
    <Pagination page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={onPageChange} />
    </>}
  </>;
}
