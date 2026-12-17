import type { CatalogSort } from '../api/client';

export type CatalogState = {
  page: number;
  sort: CatalogSort;
  minPrice?: number;
  maxPrice?: number;
  productTypeId?: string;
  minRating?: number;
  inStock: boolean;
  attributes: Record<string, string[]>;
};

export function readCatalogState(params: URLSearchParams): CatalogState {
  const pageValue = Number(params.get('page'));
  const sortValue = params.get('sort');
  const sort = sortValue === 'newest' || sortValue === 'price-asc' || sortValue === 'price-desc' ? sortValue : 'popular';
  const attributes = Object.create(null) as Record<string, string[]>;
  params.forEach((value, key) => {
    const name = key.slice(5);
    if (key.startsWith('attr.') && name.trim() && value) (attributes[name] ??= []).push(value);
  });
  return {
    page: Number.isInteger(pageValue) && pageValue > 0 ? pageValue : 1,
    sort,
    minPrice: parsePrice(params.get('minPrice')),
    maxPrice: parsePrice(params.get('maxPrice')),
    productTypeId: params.get('productTypeId') || undefined,
    minRating: parseRating(params.get('minRating')),
    inStock: params.get('inStock') === 'true',
    attributes,
  };
}

export function writeCatalogState(params: URLSearchParams, state: CatalogState): URLSearchParams {
  const next = new URLSearchParams(params);
  next.set('page', String(state.page));
  next.set('sort', state.sort);
  if (state.minPrice === undefined) next.delete('minPrice'); else next.set('minPrice', String(state.minPrice));
  if (state.maxPrice === undefined) next.delete('maxPrice'); else next.set('maxPrice', String(state.maxPrice));
  if (state.productTypeId) next.set('productTypeId', state.productTypeId); else next.delete('productTypeId');
  if (state.minRating === undefined) next.delete('minRating'); else next.set('minRating', String(state.minRating));
  if (state.inStock) next.set('inStock', 'true'); else next.delete('inStock');
  const oldAttributes: string[] = [];
  next.forEach((_value, key) => { if (key.startsWith('attr.')) oldAttributes.push(key); });
  for (const key of oldAttributes) next.delete(key);
  for (const [name, values] of Object.entries(state.attributes)) for (const value of values) next.append(`attr.${name}`, value);
  return next;
}

function parseRating(value: string | null): number | undefined {
  if (!value) return undefined;
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed >= 1 && parsed <= 5 ? parsed : undefined;
}

function parsePrice(value: string | null): number | undefined {
  if (!value) return undefined;
  const parsed = Number(value);
  return Number.isFinite(parsed) && parsed >= 0 ? parsed : undefined;
}
