import { Heart } from 'lucide-react';
import type { Product } from '../api/client';
import { useWishlist } from '../api/hooks';
import { useToast } from './ui/ToastContext';
import { CompareButton } from './CompareButton';

export function ProductActions({ product }: { product: Product }) {
  const wishlist = useWishlist();
  const toast = useToast();
  const wished = wishlist.data?.some((item) => item.id === product.id) ?? false;
  return <div className="mt-4 flex flex-wrap items-center gap-x-4 gap-y-1 border-t border-border-soft pt-3" aria-label="Зберегти товар">
    <button type="button" className="focus-ring inline-flex min-h-11 items-center gap-2 rounded-control px-2 text-sm font-medium text-brand-strong hover:bg-page" aria-pressed={wished} disabled={wishlist.isPending || wishlist.toggle.isPending} onClick={async () => {
      try { await wishlist.toggle.mutateAsync(product.id); toast(wished ? 'Товар прибрано з бажаного.' : 'Товар додано до бажаного.', 'success'); }
      catch { toast('Не вдалося оновити список бажань.', 'danger'); }
    }}><Heart size={18} aria-hidden="true" className={wished ? 'fill-current text-danger' : ''} />{wished ? 'У бажаному' : 'До бажаного'}</button>
    <CompareButton product={product} />
  </div>;
}
