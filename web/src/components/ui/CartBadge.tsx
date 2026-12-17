import { uk } from '../../i18n/uk';

export function CartBadge({ count }: { count: number }) {
  return <span className="inline-flex min-w-6 items-center justify-center rounded-full bg-teal-700 px-1.5 py-0.5 text-xs font-bold text-white" aria-label={`${uk.navigation.cart}: ${count}`}>
    {count > 99 ? '99+' : count}
  </span>;
}
