import { Check, Scale } from 'lucide-react';
import type { Product } from '../api/client';
import { useComparison } from '../comparison/store';
import { useToast } from './ui/ToastContext';
import { IconButton } from './ui/IconButton';

export function CompareButton({ product, compact = false, className = '' }: { product: Product; compact?: boolean; className?: string }) {
  const comparison = useComparison();
  const toast = useToast();
  const selected = comparison.items.some((item) => item.id === product.id);
  const label = `${selected ? 'Прибрати з порівняння' : 'Додати до порівняння'}: ${product.name}`;
  const toggle = () => { const error = comparison.toggle(product); if (error) toast(error, 'danger', { label: 'До порівняння', to: '/comparison' });
    else if (!selected) toast('Товар додано до порівняння.', 'success', { label: 'Порівняти', to: '/comparison' }); };
  if (compact) return <IconButton className={className} label={label} title={selected ? 'У порівнянні' : 'Порівняти'} aria-pressed={selected} onClick={toggle}><Scale size={19} aria-hidden="true" className={selected ? 'text-brand-strong' : ''} /></IconButton>;
  return <button type="button" className="focus-ring inline-flex min-h-11 items-center justify-center gap-2 rounded-control px-2 text-sm font-medium text-brand-strong hover:bg-page"
    aria-pressed={selected} aria-label={`${selected ? 'Прибрати з порівняння' : 'Додати до порівняння'}: ${product.name}`}
    onClick={toggle}>
    {selected ? <Check size={16} aria-hidden="true" /> : <Scale size={16} aria-hidden="true" />}{selected ? 'У порівнянні' : 'Порівняти'}
  </button>;
}
