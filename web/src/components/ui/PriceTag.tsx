export function PriceTag({ price, className = '' }: { price: number; className?: string }) {
  const formattedPrice = new Intl.NumberFormat('uk-UA', { style: 'currency', currency: 'UAH' }).format(price);
  return <span className={`font-semibold tabular-nums text-text ${className}`}>{formattedPrice}</span>;
}
