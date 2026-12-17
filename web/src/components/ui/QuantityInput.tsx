import { Minus, Plus } from 'lucide-react';
import { uk } from '../../i18n/uk';

export function QuantityInput({ value, onChange, label = uk.cart.quantity, min = 1, max = 99 }: {
  value: number;
  onChange: (value: number) => void;
  label?: string;
  min?: number;
  max?: number;
}) {
  return (
    <div className="inline-flex items-center rounded-control border border-border bg-surface">
      <button type="button" className="focus-ring grid size-11 place-items-center rounded-l-control text-text" aria-label={uk.common.decrease} disabled={value <= min} onClick={() => onChange(value - 1)}><Minus aria-hidden="true" className="size-4" /></button>
      <output className="min-w-11 text-center text-sm font-semibold text-text" aria-label={label}>{value}</output>
      <button type="button" className="focus-ring grid size-11 place-items-center rounded-r-control text-text" aria-label={uk.common.increase} disabled={value >= max} onClick={() => onChange(value + 1)}><Plus aria-hidden="true" className="size-4" /></button>
    </div>
  );
}
