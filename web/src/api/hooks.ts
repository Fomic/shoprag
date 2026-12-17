import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { createOrderReturn, getCheckoutQuote, getOrderReturns, type CartItem, type QuoteDestination, type ReturnInput } from './client';
import { addCartItem, addWishlistItem, cancelCustomerOrder, createAdminProduct, createOrder, deleteAdminProduct, getAdminOrders, getAdminProducts, getAdminCustomers, getAdminReviews, replyToAdminReview, getMyOrders, getOrder, getCart, getCatalogFacets, getCategories, getProduct, getProductAttributes, getProductReviews, getMyProductReview, getProducts, getProductTypes, getBrands, getWishlist, getProductRatingSummaries, reindexProductEmbeddings, removeCartItem, removeWishlistItem, saveProductReview, searchProducts, searchNovaPoshtaCities, searchNovaPoshtaWarehouses, getNovaPoshtaLocations, updateAdminOrderStatus, updateAdminOrderTracking, updateAdminProduct, updateCartItem, type CatalogFacetFilters, type CheckoutDetails, type ProductFilters, type ProductInput } from './client';

export const queryKeys = {
  search: (query: string, filters: { categoryId?: string; productTypeId?: string; brand?: string } = {}) => ['semantic-search', query, filters] as const,
  products: (filters: ProductFilters) => ['products', filters] as const,
  product: (id: string) => ['product', id] as const,
  categories: ['categories'] as const,
  cart: ['cart'] as const,
  wishlist: ['wishlist'] as const,
  order: (id: string) => ['order', id] as const,
  myOrders: ['my-orders'] as const,
  adminProducts: (page: number, sessionVersion: number) => ['admin-products', page, sessionVersion] as const,
  adminOrders: (page: number, sessionVersion: number) => ['admin-orders', page, sessionVersion] as const,
};

export const useSemanticSearch = (query: string, filters: { categoryId?: string; productTypeId?: string; brand?: string } = {}) => useQuery({
  queryKey: queryKeys.search(query.trim(), filters),
  queryFn: () => searchProducts(query.trim(), filters),
  enabled: query.trim().length > 0,
});
export const useProductReviews = (productId: string) => useQuery({
  queryKey: ['product-reviews', productId], queryFn: () => getProductReviews(productId), enabled: Boolean(productId),
});
export const useMyProductReview = (productId: string, enabled: boolean) => useQuery({
  queryKey: ['my-product-review', productId], queryFn: () => getMyProductReview(productId), enabled: Boolean(productId) && enabled,
});
export const useSaveProductReview = (productId: string) => {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { rating: number; comment: string }) => saveProductReview(productId, input),
    onSuccess: async () => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['product-reviews', productId] }),
      queryClient.invalidateQueries({ queryKey: ['my-product-review', productId] }),
      queryClient.invalidateQueries({ queryKey: ['products'] }),
      queryClient.invalidateQueries({ queryKey: ['catalog-facets'] }),
      queryClient.invalidateQueries({ queryKey: ['product-rating-summaries'] }),
      queryClient.invalidateQueries({ queryKey: ['semantic-search'] }),
    ]),
  });
};

export const useProducts = (filters: ProductFilters, enabled = true) => useQuery({
  queryKey: queryKeys.products(filters),
  queryFn: ({ signal }) => getProducts(filters, signal),
  enabled,
});
export const useCatalogFacets = (filters: CatalogFacetFilters, enabled = true) => useQuery({
  queryKey: ['catalog-facets', filters],
  queryFn: ({ signal }) => getCatalogFacets(filters, signal),
  enabled,
});
export const useProductRatingSummaries = (ids: string[]) => useQuery({
  queryKey: ['product-rating-summaries', ...ids],
  queryFn: () => getProductRatingSummaries(ids),
  enabled: ids.length > 0,
});
export const useProduct = (id: string) => useQuery({ queryKey: queryKeys.product(id), queryFn: () => getProduct(id), enabled: Boolean(id) });
export const useCategories = () => useQuery({ queryKey: queryKeys.categories, queryFn: getCategories });
export const useProductTypes = (categoryId?: string) => useQuery({ queryKey: ['product-types', categoryId ?? 'all'], queryFn: () => getProductTypes(categoryId) });
export const useBrands = () => useQuery({ queryKey: ['brands'], queryFn: getBrands });
export const useWishlist = () => {
  const queryClient = useQueryClient();
  const wishlist = useQuery({ queryKey: queryKeys.wishlist, queryFn: getWishlist });
  const toggle = useMutation({
    mutationFn: async (productId: string) => wishlist.data?.some((product) => product.id === productId) ? removeWishlistItem(productId) : addWishlistItem(productId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: queryKeys.wishlist }),
  });
  return { ...wishlist, toggle };
};
export const useProductAttributes = (id: string) => useQuery({ queryKey: ['product-attributes', id], queryFn: () => getProductAttributes(id), enabled: Boolean(id) });
export const useNovaPoshtaCities = (search: string) => useQuery({
  queryKey: ['nova-poshta-cities', search.trim()],
  queryFn: () => searchNovaPoshtaCities(search.trim()),
  enabled: search.trim().length >= 2,
  staleTime: 5 * 60 * 1000,
});
export const useNovaPoshtaLocations = (enabled: boolean) => useQuery({
  queryKey: ['nova-poshta-locations'],
  queryFn: getNovaPoshtaLocations,
  enabled,
  staleTime: 12 * 60 * 60 * 1000,
  refetchInterval: (query) => query.state.data?.status === 'ready'
    ? false
    : query.state.data?.status === 'error' ? 30000 : 2500,
});
export const useNovaPoshtaWarehouses = (settlementRef: string, search: string, enabled: boolean) => useInfiniteQuery({
  queryKey: ['nova-poshta-warehouses', settlementRef, search.trim()],
  queryFn: ({ pageParam, signal }) => searchNovaPoshtaWarehouses(settlementRef, search.trim(), pageParam, signal),
  initialPageParam: 1,
  getNextPageParam: (page, pages, pageNumber) => {
    if (page.length < 100) return undefined;
    const previousReferences = new Set(pages.slice(0, -1).flatMap((items) => items.map((item) => item.ref)));
    return page.some((item) => !previousReferences.has(item.ref)) ? pageNumber + 1 : undefined;
  },
  enabled: enabled && Boolean(settlementRef),
  staleTime: 5 * 60 * 1000,
});
export const useCart = () => useQuery({ queryKey: queryKeys.cart, queryFn: getCart });

function useCartMutation<TVariables>(mutationFn: (variables: TVariables) => Promise<void>) {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn, onSuccess: () => queryClient.invalidateQueries({ queryKey: queryKeys.cart }) });
}

export const useAddToCart = () => useCartMutation(({ productId, quantity }: { productId: string; quantity: number }) => addCartItem(productId, quantity));
export const useUpdateCartItem = () => useCartMutation(({ id, quantity }: { id: string; quantity: number }) => updateCartItem(id, quantity));
export const useRemoveFromCart = () => useCartMutation((id: string) => removeCartItem(id));

export function useCreateOrder() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (details: CheckoutDetails) => createOrder(details),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: queryKeys.cart }),
  });
}

export const useCheckoutQuote = (destination: QuoteDestination | null, items: CartItem[]) => useQuery({
  queryKey: ['checkout-quote', destination, items.map(({ productId, quantity, unitPrice }) => ({ productId, quantity, unitPrice }))],
  queryFn: ({ signal }) => getCheckoutQuote(destination!, signal),
  enabled: destination !== null && items.length > 0 && items.every((item) => item.stockQuantity === undefined || item.quantity <= item.stockQuantity),
  retry: false,
  refetchOnWindowFocus: false,
});
export const useOrder = (id: string, accessToken?: string) => useQuery({
  queryKey: [...queryKeys.order(id), accessToken], queryFn: () => getOrder(id, accessToken), enabled: Boolean(id),
});
export const useOrderReturns = (id: string, accessToken?: string) => useQuery({
  queryKey: ['order-returns', id, accessToken], queryFn: () => getOrderReturns(id, accessToken),
});
export function useCreateOrderReturn(id: string, accessToken?: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (input: ReturnInput) => createOrderReturn(id, input, accessToken),
    onSuccess: () => client.invalidateQueries({ queryKey: ['order-returns', id] }),
  });
}
export const useMyOrders = () => useQuery({ queryKey: queryKeys.myOrders, queryFn: () => getMyOrders() });

export function useCancelOrder() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (orderId: string) => cancelCustomerOrder(orderId),
    onSuccess: async (order) => Promise.all([
      queryClient.invalidateQueries({ queryKey: queryKeys.order(order.id) }),
      queryClient.invalidateQueries({ queryKey: queryKeys.myOrders }),
      queryClient.invalidateQueries({ queryKey: ['products'] }),
      queryClient.invalidateQueries({ queryKey: ['product'] }),
      queryClient.invalidateQueries({ queryKey: ['catalog-products'] }),
    ]),
  });
}

export const useAdminProducts = (apiKey: string, page: number, enabled = true, sessionVersion = 0) => useQuery({
  queryKey: queryKeys.adminProducts(page, sessionVersion), queryFn: () => getAdminProducts(apiKey, page), enabled: apiKey.length > 0 && enabled,
});
export const useAdminOrders = (apiKey: string, page: number, enabled = true, sessionVersion = 0) => useQuery({
  queryKey: queryKeys.adminOrders(page, sessionVersion), queryFn: () => getAdminOrders(apiKey, page), enabled: apiKey.length > 0 && enabled,
});
export const useAdminCustomers = (apiKey: string, page: number, enabled = true) => useQuery({
  queryKey: ['admin-customers', page], queryFn: () => getAdminCustomers(apiKey, page), enabled: apiKey.length > 0 && enabled,
});
export const useAdminReviews = (apiKey: string, page: number, enabled = true, customerId?: string) => useQuery({
  queryKey: ['admin-reviews', page, customerId], queryFn: () => getAdminReviews(apiKey, page, customerId), enabled: apiKey.length > 0 && enabled,
});
export const useAdminReviewReply = (apiKey: string) => {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, reply }: { id: string; reply: string }) => replyToAdminReview(apiKey, id, reply),
    onSuccess: async () => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['admin-reviews'] }),
      queryClient.invalidateQueries({ queryKey: ['product-reviews'] }),
    ]),
  });
};

export function useAdminProductMutations(apiKey: string) {
  const queryClient = useQueryClient();
  const refresh = () => Promise.all([
    queryClient.invalidateQueries({ queryKey: ['admin-products'] }),
    queryClient.invalidateQueries({ queryKey: ['admin-discounts'] }),
    queryClient.invalidateQueries({ queryKey: ['comparison'] }),
    queryClient.invalidateQueries({ queryKey: ['product'] }),
    queryClient.invalidateQueries({ queryKey: ['semantic-search'] }),
    queryClient.invalidateQueries({ queryKey: ['cart'] }),
    queryClient.invalidateQueries({ queryKey: ['wishlist'] }),
    queryClient.invalidateQueries({ queryKey: ['products'] }),
    queryClient.invalidateQueries({ queryKey: ['catalog-facets'] }),
  ]);
  const create = useMutation({ mutationFn: (input: ProductInput) => createAdminProduct(apiKey, input), onSuccess: refresh });
  const update = useMutation({ mutationFn: ({ id, input }: { id: string; input: ProductInput }) => updateAdminProduct(apiKey, id, input), onSuccess: refresh });
  const remove = useMutation({ mutationFn: (id: string) => deleteAdminProduct(apiKey, id), onSuccess: refresh });
  return { create, update, remove };
}

export const useReindexProductEmbeddings = (apiKey: string) => useMutation({ mutationFn: () => reindexProductEmbeddings(apiKey) });

export function useAdminOrderStatusMutation(apiKey: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, status }: { id: string; status: string }) => updateAdminOrderStatus(apiKey, id, status),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['admin-orders'] }),
  });
}

export function useAdminOrderTrackingMutation(apiKey: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, carrierName, trackingNumber, trackingUrl }: { id: string; carrierName: string; trackingNumber: string; trackingUrl?: string }) => updateAdminOrderTracking(apiKey, id, { carrierName, trackingNumber, trackingUrl }),
    onSuccess: (order) => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['admin-orders'] }),
      queryClient.invalidateQueries({ queryKey: queryKeys.order(order.id) }),
      queryClient.invalidateQueries({ queryKey: queryKeys.myOrders }),
    ]),
  });
}


