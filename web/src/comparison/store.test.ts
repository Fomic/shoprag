import { describe, expect, it } from 'vitest';
import { parseSelection, selectionError } from './store';

describe('comparison selection', () => {
  const selected = { id: 'one', productTypeId: 'cup', productTypeName: 'Чашки', name: 'Чашка' };
  it('blocks another type, untyped products and a fifth product', () => {
    expect(selectionError([selected], { id: 'two', productTypeId: 'lamp' })).toBeTruthy();
    expect(selectionError([], { id: 'two', productTypeId: undefined })).toBeTruthy();
    expect(selectionError([], { id: 'two', productTypeId: 'generic', productTypeName: 'Інше' })).toBeTruthy();
    expect(selectionError([selected], { id: 'two', productTypeId: 'cup' })).toBeNull();
    const full = [1, 2, 3, 4].map((id) => ({ ...selected, id: String(id) }));
    expect(selectionError(full, { id: 'five', productTypeId: 'cup' })).toBeTruthy();
    expect(selectionError(full, { id: '1', productTypeId: 'cup' })).toBeNull();
  });
  it('recovers malformed storage and removes duplicates and mixed types', () => {
    expect(parseSelection('broken')).toEqual([]);
    expect(parseSelection(JSON.stringify([selected, selected, null, { id: 'invalid' }, { ...selected, id: 'two', productTypeId: 'lamp' }]))).toEqual([selected]);
  });
});
