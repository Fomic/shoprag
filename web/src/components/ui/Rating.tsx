import { Star } from 'lucide-react';
export function Rating({ value, label, max = 5 }: { value: number; label: string; max?: number }) {
  const rating = Math.max(0, Math.min(max, value));
  return <span className="ui-rating" aria-label={`${label}: ${rating} з ${max}`} role="img">{Array.from({ length: max }, (_, index) => <Star key={index} aria-hidden="true" size={18} fill={index < Math.round(rating) ? 'currentColor' : 'none'} />)}</span>;
}
