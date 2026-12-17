import { useMemo, useSyncExternalStore } from 'react';
import type { Product } from '../api/client';

const key = 'shoprag.comparison.v1';
export const comparisonLimit = 4;
export type SelectedProduct = { id: string; productTypeId: string; productTypeName: string; name: string };
const listeners = new Set<() => void>();
let fallback = '[]';
function snapshot() { try { return localStorage.getItem(key) ?? '[]'; } catch { return fallback; } }
function subscribe(listener: () => void) {
  listeners.add(listener);
  const storage = (event: StorageEvent) => { if (event.key === key || event.key === null) listener(); };
  window.addEventListener('storage', storage);
  return () => { listeners.delete(listener); window.removeEventListener('storage', storage); };
}
export function parseSelection(raw: string): SelectedProduct[] {
  try {
    const values: unknown = JSON.parse(raw);
    if (!Array.isArray(values)) return [];
    const items = values.filter((item): item is SelectedProduct => !!item && typeof item === 'object' &&
      ['id', 'productTypeId', 'productTypeName', 'name'].every((field) => typeof item[field] === 'string'));
    const unique = [...new Map(items.map((item) => [item.id, item])).values()].slice(0, comparisonLimit);
    return unique.filter((item) => item.productTypeId === unique[0]?.productTypeId);
  } catch { return []; }
}
function write(items: SelectedProduct[]) {
  fallback = JSON.stringify(items);
  try { localStorage.setItem(key, fallback); } catch { /* Keep the selection for this tab when storage is unavailable. */ }
  listeners.forEach((listener) => listener());
}
export function selectionError(items: SelectedProduct[], product: Pick<Product, 'id' | 'productTypeId' | 'productTypeName'>) {
  if (items.some((item) => item.id === product.id)) return null;
  if (!product.productTypeId || product.productTypeName === 'Інше') return 'Для цього товару ще не вказано конкретний тип. Порівняння недоступне.';
  if (items.length && items[0].productTypeId !== product.productTypeId) return 'Оберіть товар того самого типу або очистіть поточне порівняння.';
  if (items.length >= comparisonLimit) return 'У порівнянні може бути щонайбільше 4 товари.';
  return null;
}
export function useComparison() {
  const raw = useSyncExternalStore(subscribe, snapshot, () => '[]');
  const items = useMemo(() => parseSelection(raw), [raw]);
  return { items,
    toggle: (product: Product) => {
      const current = parseSelection(snapshot());
      const error = selectionError(current, product);
      if (error) return error;
      write(current.some((item) => item.id === product.id) ? current.filter((item) => item.id !== product.id) :
        [...current, { id: product.id, name: product.name, productTypeId: product.productTypeId!, productTypeName: product.productTypeName ?? 'Товари' }]);
      return null;
    },
    remove: (id: string) => write(parseSelection(snapshot()).filter((item) => item.id !== id)),
    clear: () => write([])
  };
}
