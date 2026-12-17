import type { components } from './schema';

type RequiredValues<T> = { [Key in keyof T]-?: NonNullable<T[Key]> };
export type Product = RequiredValues<Omit<components['schemas']['ProductDto'], 'productTypeId' | 'productTypeName' | 'brand' | 'imageUrl' | 'originalPrice' | 'isFeatured' | 'averageRating' | 'reviewCount' | 'discountStartsAt' | 'discountEndsAt' | 'discountPercent' | 'discountBasePrice'>> & {
  productTypeId?: string; productTypeName?: string; brand?: string; imageUrl?: string;
  originalPrice?: number; isFeatured?: boolean; averageRating?: number; reviewCount?: number;
  discountStartsAt?: string | null; discountEndsAt?: string | null; discountPercent?: number | null; discountBasePrice?: number | null;
};
export type ProductPage = Omit<RequiredValues<components['schemas']['ProductPage']>, 'items'> & { items: Product[] };
export type CartItem = RequiredValues<Omit<components['schemas']['CartItemDto'], 'stockQuantity' | 'previousUnitPrice'>> & {
  stockQuantity?: number; previousUnitPrice?: number | null;
};
export type Cart = Omit<RequiredValues<components['schemas']['CartDto']>, 'items'> & { items: CartItem[] };
export type Category = RequiredValues<components['schemas']['CategoryResponse']>;
export type ProductAttribute = RequiredValues<components['schemas']['ProductAttributeResponse']>;
export type Order = RequiredValues<Omit<components['schemas']['OrderDto'], 'items' | 'novaPoshtaCityRef' | 'novaPoshtaCityName' | 'novaPoshtaWarehouseRef' | 'novaPoshtaWarehouseName' | 'paymentMethod' | 'deliveryCost' | 'cashOnDeliveryFee' | 'guestAccessToken'>> & {
  items: RequiredValues<components['schemas']['OrderItemDto']>[];
  novaPoshtaCityRef?: string | null; novaPoshtaCityName?: string | null;
  novaPoshtaWarehouseRef?: string | null; novaPoshtaWarehouseName?: string | null;
  paymentMethod?: string | null; deliveryCost?: number | null; cashOnDeliveryFee?: number | null; guestAccessToken?: string | null;
};
export type OrderStatusHistory = RequiredValues<components['schemas']['OrderStatusHistoryDto']>;
export type CheckoutDetails = {
  recipientName: string; email: string; phone: string; shippingAddress: string;
  novaPoshtaCityRef?: string; novaPoshtaCityName?: string;
  novaPoshtaWarehouseRef?: string; novaPoshtaWarehouseName?: string;
  quoteToken?: string;
};
export type QuoteDestination = { cityRef: string; warehouseRef: string; warehouseNumber?: string };
export type CheckoutQuote = {
  goodsTotal: number; deliveryCost: number | null; cashOnDeliveryFee: number; estimatedTotal: number | null;
  lines: Pick<CartItem, 'productId' | 'quantity' | 'unitPrice'>[]; token: string; expiresAt: string;
};
export type ReturnStatus = 'Pending' | 'Approved' | 'Rejected';
export type ReturnInput = { reason: string; items: { productId: string; quantity: number }[] };
export type ReturnRequest = {
  id: string; orderId: string; status: ReturnStatus; reason: string; reviewNote?: string | null;
  createdAt: string; reviewedAt?: string | null; items: { productId: string; productName: string; quantity: number }[];
};
export type NovaPoshtaCity = { ref: string; name: string; fullName: string; area?: string; region?: string };
export type NovaPoshtaWarehouse = {
  ref: string; name: string; shortAddress?: string; number?: string;
  latitude?: number; longitude?: number; typeOfWarehouse?: string; cityDescription?: string; settlementRef?: string;
};
export type NovaPoshtaLocationDirectory = { status: 'loading' | 'refreshing' | 'ready' | 'error'; warehouses: NovaPoshtaWarehouse[]; refreshedAt?: string | null };
export type AccountProfile = { customerId: string; name: string; email: string };
export type OrderPage = { items: Order[]; page: number; pageSize: number; totalCount: number };

export type CatalogSort = 'popular' | 'newest' | 'price-asc' | 'price-desc';
export type ProductFilters = {
  page: number;
  pageSize: number;
  categoryId?: string;
  minPrice?: number;
  maxPrice?: number;
  productTypeId?: string;
  brand?: string;
  minRating?: number;
  featuredOnly?: boolean;
  inStock?: boolean;
  sort?: CatalogSort;
  attributes?: Record<string, string[]>;
};
export type CatalogFacetFilters = Pick<ProductFilters, 'categoryId' | 'productTypeId' | 'minRating'>;
type CatalogFacets = { maxPrice?: number | null; attributes: { name: string; values: string[] }[] };
export type ProductInput = Pick<Product, 'name' | 'description' | 'price' | 'categoryId' | 'sku' | 'stockQuantity'> & {
  productTypeId?: string | null; brand?: string | null; imageUrl?: string | null; attributes?: { name: string; value: string }[];
  originalPrice?: number | null; isFeatured?: boolean;
};
export type ProductTypeAttribute = { id: string; name: string; isRequired: boolean; isFilterable: boolean };
export type ProductType = { id: string; categoryId: string; name: string; attributes: ProductTypeAttribute[] };
export type WishlistProduct = Product;
export type SearchResult = {
  productId: string;
  name: string;
  description: string;
  price: number;
  categoryId: string;
  sku: string;
  stockQuantity: number;
  score: number;
  productTypeId?: string;
  productTypeName?: string;
  brand?: string;
  imageUrl?: string;
  averageRating?: number;
  reviewCount?: number;
  originalPrice?: number;
  isFeatured?: boolean;
};

export type ProductReview = {
  id: string;
  customerName: string;
  rating: number;
  comment: string;
  createdAt: string;
  updatedAt: string;
  verifiedPurchase: boolean;
  storeReply?: string;
  storeReplyAt?: string;
};
export type ProductReviews = { averageRating: number; reviewCount: number; reviews: ProductReview[] };
export type MyProductReview = { canReview: boolean; hasReviewed: boolean; review: ProductReview | null };

export const getProductReviews = (productId: string) =>
  request<ProductReviews>(`/api/products/${encodeURIComponent(productId)}/reviews`);
export const getMyProductReview = (productId: string) =>
  request<MyProductReview>(`/api/products/${encodeURIComponent(productId)}/reviews/mine`);
export const saveProductReview = (productId: string, input: { rating: number; comment: string }) =>
  request<ProductReview>(`/api/products/${encodeURIComponent(productId)}/reviews`, {
    method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input),
  });

export const searchNovaPoshtaCities = (search: string) =>
  request<NovaPoshtaCity[]>(`/api/delivery/novaposhta/cities?search=${encodeURIComponent(search)}`);
export const getNovaPoshtaLocations = () =>
  request<NovaPoshtaLocationDirectory>('/api/delivery/novaposhta/locations');
export const searchNovaPoshtaWarehouses = (settlementRef: string, search: string, page: number, signal?: AbortSignal) => {
  const params = new URLSearchParams({ page: String(page) });
  if (search.trim()) params.set('search', search.trim());
  return request<NovaPoshtaWarehouse[]>(`/api/delivery/novaposhta/settlements/${encodeURIComponent(settlementRef)}/warehouses?${params}`, { signal });
};

export async function searchProducts(query: string, filters: { categoryId?: string; productTypeId?: string; brand?: string } = {}, topK = 24): Promise<SearchResult[]> {
  const params = new URLSearchParams({ query, engine: 'semantic', topK: String(topK) });
  if (filters.categoryId) params.set('categoryId', filters.categoryId);
  if (filters.productTypeId) params.set('productTypeId', filters.productTypeId);
  if (filters.brand) params.set('brand', filters.brand);
  const results = await request<components['schemas']['SearchResult'][]>(`/api/search?${params}`);
  return (results ?? []).map((result) => ({
    productId: result.productId ?? '',
    name: result.name ?? '',
    description: result.description ?? '',
    price: result.price ?? 0,
    categoryId: result.categoryId ?? '',
    sku: result.sku ?? '',
    stockQuantity: result.stockQuantity ?? 0,
    score: result.score ?? 0,
    productTypeId: result.productTypeId ?? undefined,
    productTypeName: result.productTypeName ?? undefined,
    brand: result.brand ?? undefined,
    imageUrl: result.imageUrl ?? undefined,
    originalPrice: result.originalPrice ?? undefined,
    isFeatured: result.isFeatured ?? false,
  }));
}

export function searchResultToProduct(result: SearchResult): Product {
  return {
    id: result.productId,
    name: result.name,
    description: result.description,
    price: result.price,
    categoryId: result.categoryId,
    sku: result.sku,
    stockQuantity: result.stockQuantity,
    createdAt: '',
    productTypeId: result.productTypeId ?? '',
    productTypeName: result.productTypeName ?? '',
    brand: result.brand ?? '',
    imageUrl: result.imageUrl ?? '',
    originalPrice: result.originalPrice ?? undefined,
    isFeatured: result.isFeatured ?? false,
  };
}

type ProblemDetails = { title?: string; detail?: string; status?: number };

export class ApiError extends Error {
  readonly status: number;
  readonly problem?: ProblemDetails;

  constructor(
    message: string,
    status: number,
    problem?: ProblemDetails,
  ) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
  }
}

const apiBaseUrl = (import.meta.env.VITE_API_URL ?? 'http://localhost:5067').replace(/\/$/, '');
export const resolveImageUrl = (imageUrl?: string | null) => !imageUrl ? undefined : imageUrl.startsWith('/') ? `${apiBaseUrl}${imageUrl}` : imageUrl;

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const response = await fetch(`${apiBaseUrl}${path}`, {
    ...init,
    credentials: 'include',
    headers: { Accept: 'application/json', ...init.headers },
  });

  if (!response.ok) {
    let problem: ProblemDetails | undefined;
    try {
      problem = (await response.json()) as ProblemDetails;
    } catch {
      problem = undefined;
    }
    throw new ApiError(problem?.detail ?? problem?.title ?? 'API request failed', response.status, problem);
  }

  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}

export function getCustomerId(): string {
  const key = 'shoprag.cartId';
  let id = window.localStorage.getItem(key);
  if (!id) {
    id = crypto.randomUUID();
    window.localStorage.setItem(key, id);
  }
  return id;
}

export function setCustomerId(id: string): void {
  window.localStorage.setItem('shoprag.cartId', id);
}

function cartHeaders(): HeadersInit {
  return { 'X-Customer-Id': getCustomerId() };
}

function orderHeaders(accessToken?: string): HeadersInit {
  return { ...cartHeaders(), ...(accessToken ? { 'X-Order-Access': accessToken } : {}) };
}

const cartInitializations = new Map<string, Promise<void>>();

function ensureAnonymousCart(): Promise<void> {
  const id = getCustomerId();
  const existing = cartInitializations.get(id);
  if (existing) return existing;

  const initialization = request<Cart>('/api/cart/anonymous', {
    method: 'POST',
    headers: { 'X-Customer-Id': id, 'Content-Type': 'application/json' },
    body: JSON.stringify({ customerId: id }),
  }).then(() => undefined).catch((error: unknown) => {
    cartInitializations.delete(id);
    throw error;
  });
  cartInitializations.set(id, initialization);
  return initialization;
}

export async function getProducts(filters: ProductFilters, signal?: AbortSignal): Promise<ProductPage> {
  const params = new URLSearchParams({ page: String(filters.page), pageSize: String(filters.pageSize) });
  if (filters.categoryId) params.set('categoryId', filters.categoryId);
  if (filters.minPrice !== undefined) params.set('minPrice', String(filters.minPrice));
  if (filters.maxPrice !== undefined) params.set('maxPrice', String(filters.maxPrice));
  if (filters.productTypeId) params.set('productTypeId', filters.productTypeId);
  if (filters.brand) params.set('brand', filters.brand);
  if (filters.minRating !== undefined) params.set('minRating', String(filters.minRating));
  if (filters.featuredOnly) params.set('featuredOnly', 'true');
  if (filters.inStock) params.set('inStock', 'true');
  if (filters.sort) params.set('sort', filters.sort);
  if (filters.attributes && Object.keys(filters.attributes).length) params.set('attributes', JSON.stringify(filters.attributes));
  const result = await request<components['schemas']['ProductPage']>(`/api/products?${params}`, { signal });
  return { page: result.page ?? filters.page, pageSize: result.pageSize ?? filters.pageSize, totalCount: result.totalCount ?? 0, items: (result.items ?? []) as Product[] };
}

export async function getCatalogFacets(filters: CatalogFacetFilters, signal?: AbortSignal): Promise<CatalogFacets> {
  const params = new URLSearchParams();
  if (filters.categoryId) params.set('categoryId', filters.categoryId);
  if (filters.productTypeId) params.set('productTypeId', filters.productTypeId);
  if (filters.minRating !== undefined) params.set('minRating', String(filters.minRating));
  const result = await request<components['schemas']['CatalogFacets']>(`/api/products/facets?${params}`, { signal });
  return { maxPrice: result.maxPrice, attributes: (result.attributes ?? []).map(({ name, values }) => ({ name: name ?? '', values: values ?? [] })) };
}
export const getProductRatingSummaries = (productIds: string[]) => {
  const params = new URLSearchParams();
  for (const productId of productIds) params.append('productIds', productId);
  return productIds.length ? request<{ productId: string; averageRating: number; reviewCount: number }[]>(`/api/products/ratings?${params}`) : Promise.resolve([]);
};
export type AdminCustomer = { id: string; name: string; email: string; orderCount: number; deliveredOrderCount: number; reviewCount: number };
export type AdminReview = { id: string; productId: string; productName: string; customerId: string; customerName: string; customerEmail: string; rating: number; comment: string; createdAt: string; updatedAt: string; storeReply?: string; storeReplyAt?: string };
export type AdminPage<T> = { items: T[]; page: number; pageSize: number; totalCount: number };
export const getAdminCustomers = (apiKey: string, page: number) => request<AdminPage<AdminCustomer>>(`/api/admin/customers?page=${page}&pageSize=20`, { headers: adminHeaders(apiKey) });
export const getAdminReviews = (apiKey: string, page: number, customerId?: string) => request<AdminPage<AdminReview>>(`/api/admin/reviews?page=${page}&pageSize=20${customerId ? `&customerId=${encodeURIComponent(customerId)}` : ''}`, { headers: adminHeaders(apiKey) });
export const replyToAdminReview = (apiKey: string, id: string, reply: string) => request<AdminReview>(`/api/admin/reviews/${encodeURIComponent(id)}/reply`, { method: 'PUT', headers: adminHeaders(apiKey, true), body: JSON.stringify({ reply }) });

export const getProduct = (id: string) => request<Product>(`/api/products/${encodeURIComponent(id)}`);
export const getCategories = async () => (await request<components['schemas']['CategoryResponse'][]>('/api/categories')).map((category) => category as Category);
export const getProductTypes = (categoryId?: string) => request<ProductType[]>(`/api/product-types${categoryId ? `?categoryId=${encodeURIComponent(categoryId)}` : ''}`);
export const getBrands = () => request<string[]>('/api/brands');
export const getWishlist = () => request<WishlistProduct[]>('/api/wishlist', { headers: cartHeaders() });
export const addWishlistItem = (productId: string) => request<void>(`/api/wishlist/items/${encodeURIComponent(productId)}`, { method: 'POST', headers: cartHeaders() });
export const removeWishlistItem = (productId: string) => request<void>(`/api/wishlist/items/${encodeURIComponent(productId)}`, { method: 'DELETE', headers: cartHeaders() });
export const mergeAnonymousWishlist = (sourceCustomerId: string) => request<void>('/api/wishlist/merge', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ sourceCustomerId }) });
export const saveAdminProductType = (apiKey: string, type: Omit<ProductType, 'id' | 'attributes'> & { id?: string; attributes: Omit<ProductTypeAttribute, 'id'>[] }) => request<ProductType>(type.id ? `/api/admin/product-types/${encodeURIComponent(type.id)}` : '/api/admin/product-types', { method: type.id ? 'PUT' : 'POST', headers: adminHeaders(apiKey, true), body: JSON.stringify({ categoryId: type.categoryId, name: type.name, attributes: type.attributes }) });
export async function uploadProductImage(apiKey: string, file: File): Promise<string> {
  const form = new FormData();
  form.append('file', file);
  const result = await request<{ imageUrl: string }>('/api/admin/product-images', { method: 'POST', headers: adminHeaders(apiKey), body: form });
  return result.imageUrl;
}
export const getProductAttributes = async (productId: string) =>
  (await request<components['schemas']['ProductAttributeResponse'][]>(`/api/products/${encodeURIComponent(productId)}/attributes`)).map((attribute) => attribute as ProductAttribute);

export async function getCart(): Promise<Cart> {
  await ensureAnonymousCart();
  const cart = await request<components['schemas']['CartDto']>('/api/cart', { headers: cartHeaders() });
  return { ...cart, id: cart.id ?? '', customerId: cart.customerId ?? getCustomerId(), items: (cart.items ?? []) as CartItem[], total: cart.total ?? 0 };
}

export async function addCartItem(productId: string, quantity: number): Promise<void> {
  await ensureAnonymousCart();
  await request('/api/cart/items', {
    method: 'POST',
    headers: { ...cartHeaders(), 'Content-Type': 'application/json' },
    body: JSON.stringify({ productId, quantity }),
  });
}

export async function updateCartItem(id: string, quantity: number): Promise<void> {
  await ensureAnonymousCart();
  await request(`/api/cart/items/${encodeURIComponent(id)}`, {
    method: 'PUT',
    headers: { ...cartHeaders(), 'Content-Type': 'application/json' },
    body: JSON.stringify({ quantity }),
  });
}

export async function removeCartItem(id: string): Promise<void> {
  await ensureAnonymousCart();
  await request(`/api/cart/items/${encodeURIComponent(id)}`, { method: 'DELETE', headers: cartHeaders() });
}

export async function createOrder(details: CheckoutDetails): Promise<Order> {
  await ensureAnonymousCart();
  const order = await request<components['schemas']['OrderDto']>('/api/orders', {
    method: 'POST',
    headers: { ...cartHeaders(), 'Content-Type': 'application/json' },
    body: JSON.stringify(details),
  });
  return { ...order, id: order.id ?? '', customerId: order.customerId ?? getCustomerId(), createdAt: order.createdAt ?? new Date().toISOString(), status: order.status ?? 'Confirmed', recipientName: order.recipientName ?? '', email: order.email ?? '', phone: order.phone ?? '', shippingAddress: order.shippingAddress ?? '', items: (order.items ?? []) as Order['items'], total: order.total ?? 0, statusHistory: (order.statusHistory ?? []).map((entry) => ({ status: entry.status ?? 'Confirmed', changedAt: entry.changedAt ?? '' })), canBeCancelled: order.canBeCancelled ?? false, carrierName: order.carrierName ?? null, trackingNumber: order.trackingNumber ?? null, trackingUrl: order.trackingUrl ?? null };
}

export function getCheckoutQuote(destination: QuoteDestination, signal?: AbortSignal) {
  return request<CheckoutQuote>('/api/orders/quote', {
    method: 'POST', headers: { ...cartHeaders(), 'Content-Type': 'application/json' }, body: JSON.stringify(destination), signal,
  });
}

export async function getOrder(id: string, accessToken?: string): Promise<Order> {
  const order = await request<components['schemas']['OrderDto']>(`/api/orders/${encodeURIComponent(id)}`, { headers: orderHeaders(accessToken) });
  return { ...order, id: order.id ?? id, customerId: order.customerId ?? getCustomerId(), createdAt: order.createdAt ?? '', status: order.status ?? 'Confirmed', recipientName: order.recipientName ?? '', email: order.email ?? '', phone: order.phone ?? '', shippingAddress: order.shippingAddress ?? '', items: (order.items ?? []) as Order['items'], total: order.total ?? 0, statusHistory: (order.statusHistory ?? []).map((entry) => ({ status: entry.status ?? 'Confirmed', changedAt: entry.changedAt ?? '' })), canBeCancelled: order.canBeCancelled ?? false, carrierName: order.carrierName ?? null, trackingNumber: order.trackingNumber ?? null, trackingUrl: order.trackingUrl ?? null };
}

export const getOrderReturns = (id: string, accessToken?: string) =>
  request<ReturnRequest[]>(`/api/orders/${encodeURIComponent(id)}/returns`, { headers: orderHeaders(accessToken) });

export const createOrderReturn = (id: string, input: ReturnInput, accessToken?: string) =>
  request<ReturnRequest>(`/api/orders/${encodeURIComponent(id)}/returns`, {
    method: 'POST', headers: { ...orderHeaders(accessToken), 'Content-Type': 'application/json' }, body: JSON.stringify(input),
  });

export const getAdminReturns = (apiKey: string, page: number) =>
  request<AdminPage<ReturnRequest>>(`/api/admin/returns?page=${page}&pageSize=20`, { headers: adminHeaders(apiKey) });

export const reviewAdminReturn = (apiKey: string, id: string, status: Exclude<ReturnStatus, 'Pending'>, note: string) =>
  request<ReturnRequest>(`/api/admin/returns/${encodeURIComponent(id)}/decision`, {
    method: 'PUT', headers: adminHeaders(apiKey, true), body: JSON.stringify({ status, note }),
  });

export async function cancelCustomerOrder(id: string): Promise<Order> {
  const order = await request<components['schemas']['OrderDto']>(`/api/orders/${encodeURIComponent(id)}/cancel`, { method: 'POST' });
  return { ...order, id: order.id ?? id, customerId: order.customerId ?? getCustomerId(), createdAt: order.createdAt ?? '', status: order.status ?? 'Cancelled', recipientName: order.recipientName ?? '', email: order.email ?? '', phone: order.phone ?? '', shippingAddress: order.shippingAddress ?? '', items: (order.items ?? []) as Order['items'], total: order.total ?? 0, statusHistory: (order.statusHistory ?? []).map((entry) => ({ status: entry.status ?? 'Confirmed', changedAt: entry.changedAt ?? '' })), canBeCancelled: order.canBeCancelled ?? false, carrierName: order.carrierName ?? null, trackingNumber: order.trackingNumber ?? null, trackingUrl: order.trackingUrl ?? null };
}

export const registerAccount = (input: { name: string; email: string; password: string }) =>
  request<AccountProfile>('/api/account/register', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input) });
export const loginAccount = (input: { email: string; password: string }) =>
  request<AccountProfile>('/api/account/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input) });
export const getCurrentAccount = () => request<AccountProfile>('/api/account/me');
export const updateAccountProfile = (input: { currentPassword: string; name: string; newPassword?: string }) =>
  request<AccountProfile>('/api/account/profile', { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input) });
export const logoutAccount = () => request<void>('/api/account/logout', { method: 'POST' });
export const mergeAnonymousCart = (sourceCustomerId: string) => request<Cart>('/api/cart/merge', {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ sourceCustomerId }),
});
export const getMyOrders = async (page = 1, pageSize = 20): Promise<OrderPage> => {
  const result = await request<components['schemas']['OrderPage']>(`/api/orders?page=${page}&pageSize=${pageSize}`);
  return { items: (result.items ?? []) as Order[], page: result.page ?? page, pageSize: result.pageSize ?? pageSize, totalCount: result.totalCount ?? 0 };
};

function adminHeaders(apiKey: string, json = false): HeadersInit {
  return { 'X-Api-Key': apiKey, ...(json ? { 'Content-Type': 'application/json' } : {}) };
}

export type AssistantProvider = 'Ollama' | 'Gemini';
type AssistantProviderStatus = { provider: AssistantProvider; canUseGemini: boolean };

export const getAssistantProvider = (apiKey: string, signal?: AbortSignal) =>
  request<AssistantProviderStatus>('/api/admin/assistant/provider', { headers: adminHeaders(apiKey), signal });

export const setAssistantProvider = (apiKey: string, provider: AssistantProvider) =>
  request<AssistantProviderStatus>('/api/admin/assistant/provider', {
    method: 'PUT', headers: adminHeaders(apiKey, true), body: JSON.stringify({ provider }),
  });

export async function getAdminProducts(apiKey: string, page = 1, pageSize = 25): Promise<ProductPage> {
  const result = await request<components['schemas']['ProductPage']>(`/api/admin/products?page=${page}&pageSize=${pageSize}`, { headers: adminHeaders(apiKey) });
  return { items: (result.items ?? []) as Product[], page: result.page ?? page, pageSize: result.pageSize ?? pageSize, totalCount: result.totalCount ?? 0 };
}

export async function createAdminProduct(apiKey: string, input: ProductInput): Promise<Product> {
  return request<Product>('/api/admin/products', { method: 'POST', headers: adminHeaders(apiKey, true), body: JSON.stringify(input) });
}

export async function updateAdminProduct(apiKey: string, id: string, input: ProductInput): Promise<Product> {
  return request<Product>(`/api/admin/products/${encodeURIComponent(id)}`, { method: 'PUT', headers: adminHeaders(apiKey, true), body: JSON.stringify(input) });
}

export async function deleteAdminProduct(apiKey: string, id: string): Promise<void> {
  return request<void>(`/api/admin/products/${encodeURIComponent(id)}`, { method: 'DELETE', headers: adminHeaders(apiKey) });
}

export async function reindexProductEmbeddings(apiKey: string): Promise<number> {
  const result = await request<components['schemas']['ReindexEmbeddingsResponse']>('/api/admin/reindex-embeddings', {
    method: 'POST', headers: adminHeaders(apiKey),
  });
  return result.updatedCount ?? 0;
}

export async function getAdminOrders(apiKey: string, page = 1, pageSize = 20): Promise<OrderPage> {
  const result = await request<components['schemas']['OrderPage']>(`/api/admin/orders?page=${page}&pageSize=${pageSize}`, { headers: adminHeaders(apiKey) });
  return { items: (result.items ?? []) as Order[], page: result.page ?? page, pageSize: result.pageSize ?? pageSize, totalCount: result.totalCount ?? 0 };
}

export async function updateAdminOrderStatus(apiKey: string, id: string, status: string): Promise<Order> {
  const order = await request<components['schemas']['OrderDto']>(`/api/admin/orders/${encodeURIComponent(id)}/status`, {
    method: 'PUT', headers: adminHeaders(apiKey, true), body: JSON.stringify({ status }),
  });
  return mapOrder(order, id, status);
}

export async function updateAdminOrderTracking(apiKey: string, id: string, input: { carrierName: string; trackingNumber: string; trackingUrl?: string }): Promise<Order> {
  const order = await request<components['schemas']['OrderDto']>(`/api/admin/orders/${encodeURIComponent(id)}/tracking`, {
    method: 'PUT', headers: adminHeaders(apiKey, true), body: JSON.stringify(input),
  });
  return mapOrder(order, id);
}

function mapOrder(order: components['schemas']['OrderDto'], fallbackId: string, fallbackStatus?: string): Order {
  return { ...order, id: order.id ?? fallbackId, customerId: order.customerId ?? '', createdAt: order.createdAt ?? '', status: order.status ?? fallbackStatus ?? 'Confirmed', recipientName: order.recipientName ?? '', email: order.email ?? '', phone: order.phone ?? '', shippingAddress: order.shippingAddress ?? '', items: (order.items ?? []) as Order['items'], total: order.total ?? 0, statusHistory: (order.statusHistory ?? []).map((entry) => ({ status: entry.status ?? 'Confirmed', changedAt: entry.changedAt ?? '' })), canBeCancelled: order.canBeCancelled ?? false, carrierName: order.carrierName ?? null, trackingNumber: order.trackingNumber ?? null, trackingUrl: order.trackingUrl ?? null, novaPoshtaCityRef: order.novaPoshtaCityRef, novaPoshtaCityName: order.novaPoshtaCityName, novaPoshtaWarehouseRef: order.novaPoshtaWarehouseRef, novaPoshtaWarehouseName: order.novaPoshtaWarehouseName };
}

export type Comparison = { productTypeId: string; productTypeName: string; items: { product: Product; attributes: ProductAttribute[] }[] };
export const getComparison = (ids: string[], signal?: AbortSignal) =>
  request<Comparison>(`/api/comparison?${ids.map((id) => `ids=${encodeURIComponent(id)}`).join('&')}`, { signal });
export const askComparison = (productIds: string[], question: string) => request<{ answer: string; referencedProductIds: string[] }>('/api/comparison/ask', {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ productIds, question }),
});
export const getDiscountProducts = (apiKey: string, page: number, search: string, discountedOnly: boolean) =>
  request<ProductPage>(`/api/admin/products?${new URLSearchParams({ page: String(page), pageSize: '12', search, discountedOnly: String(discountedOnly) })}`, { headers: adminHeaders(apiKey) });
export const setProductDiscount = (apiKey: string, id: string, percent: number | null, startsAt?: string | null, endsAt?: string | null) =>
  request<Product>(`/api/admin/products/${encodeURIComponent(id)}/discount`, { method: 'PUT', headers: adminHeaders(apiKey, true), body: JSON.stringify({ percent, startsAt, endsAt }) });

export type AssistantProductLink = { productId: string; name: string };
export type AssistantMessage = {
  id: string;
  role: 'user' | 'assistant';
  content: string;
  createdAt: string;
  products: AssistantProductLink[];
};
export type AssistantHistory = { conversationId: string | null; messages: AssistantMessage[]; isGuest: boolean };
export type AssistantAskRequest = { conversationId: string; requestId: string; userMessage: string };
export type AssistantAskResponse = {
  conversationId: string;
  exchange: { question: AssistantMessage; reply: AssistantMessage };
};

export const getAssistantHistory = (signal?: AbortSignal) =>
  request<AssistantHistory>('/api/assistant/conversation', { signal });

export const openAssistantConversation = (signal?: AbortSignal) =>
  request<AssistantHistory>('/api/assistant/conversation', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: '{}',
    signal,
  });

export const deleteAssistantConversation = (id: string) =>
  request<void>(`/api/assistant/conversation/${encodeURIComponent(id)}`, { method: 'DELETE' });

export const askAssistant = (input: AssistantAskRequest, signal?: AbortSignal) =>
  request<AssistantAskResponse>('/api/assistant/ask', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
    signal,
  });
