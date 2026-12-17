import { discount, formatPercent } from '../utils/discount';
import { PriceTag } from './ui/PriceTag';

export function ProductPrice({ price, originalPrice, badge = false }: { price: number; originalPrice?: number | null; badge?: boolean }) {
  const sale = discount(price, originalPrice);
  return <div className="space-y-1">
    {sale && <div className="flex flex-wrap items-center gap-2 text-sm"><span className="text-muted"><span className="sr-only">Звичайна ціна: </span><del><PriceTag price={originalPrice!} /></del></span>{badge && <span className="rounded-full bg-danger-soft px-2 py-0.5 font-bold text-danger">−{formatPercent(sale.percent)}%</span>}</div>}
    <PriceTag price={price} className="text-xl font-extrabold text-text" />
    {sale && <p className="text-xs font-medium text-brand-strong">Економія <PriceTag price={sale.amount} /></p>}
  </div>;
}
