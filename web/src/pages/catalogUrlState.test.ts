import { describe, expect, it } from 'vitest';
import { readCatalogState, writeCatalogState } from './catalogUrlState';

describe('catalog URL state', () => {
  it('reads filters and sorting from query parameters', () => {
    const params = new URLSearchParams('page=3&sort=price-desc&minPrice=120&maxPrice=800&inStock=true&attr.color=чорний&categoryId=cat-1');
    expect(readCatalogState(params)).toEqual({
      page: 3,
      sort: 'price-desc',
      minPrice: 120,
      maxPrice: 800,
      inStock: true,
      attributes: { color: ['чорний'] },
    });
  });

  it('writes updated state, removes cleared filters and preserves unrelated parameters', () => {
    const existing = new URLSearchParams('categoryId=cat-1&ref=home&attr.size=M&minPrice=5');
    const next = writeCatalogState(existing, { page: 1, sort: 'newest', maxPrice: 400, inStock: true, attributes: { color: ['синій', 'червоний'] } });
    expect(next.get('categoryId')).toBe('cat-1');
    expect(next.get('ref')).toBe('home');
    expect(next.get('page')).toBe('1');
    expect(next.get('sort')).toBe('newest');
    expect(next.has('minPrice')).toBe(false);
    expect(next.get('maxPrice')).toBe('400');
    expect(next.get('inStock')).toBe('true');
    expect(next.getAll('attr.color')).toEqual(['синій', 'червоний']);
    expect(next.has('attr.size')).toBe(false);
  });

  it('falls back safely for invalid query values', () => {
    expect(readCatalogState(new URLSearchParams('page=-3&sort=unknown&minPrice=-2&inStock=1'))).toEqual({ page: 1, sort: 'popular', minPrice: undefined, maxPrice: undefined, inStock: false, attributes: {} });
  });
});
