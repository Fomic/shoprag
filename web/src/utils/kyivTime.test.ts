import { describe, expect, it } from 'vitest';
import { fromKyivInput, toKyivInput } from './kyivTime';

describe('Kyiv discount times', () => {
  it('round trips winter and summer local dates independently of browser timezone', () => {
    expect(fromKyivInput('2026-12-05T14:30')).toBe('2026-12-05T12:30:00.000Z');
    expect(fromKyivInput('2026-07-05T14:30')).toBe('2026-07-05T11:30:00.000Z');
    expect(toKyivInput('2026-12-05T12:30:00Z')).toBe('2026-12-05T14:30');
  });
  it('rejects malformed and nonexistent local times', () => {
    expect(fromKyivInput('2026-03-29T03:30')).toBeNull();
    expect(fromKyivInput('2026-02-30T12:30')).toBeNull();
    expect(fromKyivInput('invalid')).toBeNull();
  });
});
