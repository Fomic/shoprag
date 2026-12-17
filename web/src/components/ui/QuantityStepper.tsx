import { Minus, Plus } from 'lucide-react';
import { IconButton } from './IconButton';
import { uk } from '../../i18n/uk';
export function QuantityStepper({ value, onChange, min = 1, max = 99, label = uk.cart.quantity }: { value: number; onChange: (value: number) => void; min?: number; max?: number; label?: string }) {
  return <div className="inline-flex min-h-11 items-center gap-2 rounded-control border border-border-soft p-1" aria-label={label}><IconButton label={uk.common.decrease} disabled={value <= min} onClick={() => onChange(Math.max(min, value - 1))}><Minus aria-hidden="true" size={16} /></IconButton><output className="min-w-8 text-center font-semibold" aria-live="polite">{value}</output><IconButton label={uk.common.increase} disabled={value >= max} onClick={() => onChange(Math.min(max, value + 1))}><Plus aria-hidden="true" size={16} /></IconButton></div>;
}
