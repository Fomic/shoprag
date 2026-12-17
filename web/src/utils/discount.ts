export function discount(price: number, originalPrice?: number | null) {
  if (!Number.isFinite(price) || !originalPrice || !Number.isFinite(originalPrice) || price <= 0 || originalPrice <= price) return null;
  return { amount: Math.round((originalPrice - price) * 100) / 100,
    percent: Math.round((1 - price / originalPrice) * 10000) / 100 };
}

export const formatPercent = (value: number) => new Intl.NumberFormat('uk-UA', { maximumFractionDigits: 2 }).format(value);
