import { uk } from '../../i18n/uk';
import { ChevronLeft, ChevronRight } from 'lucide-react';

export function Pagination({ page, pageSize, totalCount, onPageChange }: {
  page: number;
  pageSize: number;
  totalCount: number;
  onPageChange: (page: number) => void;
}) {
  const pageCount = Math.max(1, Math.ceil(totalCount / pageSize));
  if (pageCount <= 1) return null;
  return (
    <nav className="mt-8 flex flex-wrap items-center justify-center gap-3" aria-label={uk.catalog.pagination}>
      <button type="button" className="button-secondary" disabled={page <= 1} onClick={() => onPageChange(page - 1)}><ChevronLeft aria-hidden="true" className="size-4" />{uk.common.previous}</button>
      <span className="px-1 text-sm text-muted" aria-live="polite">{uk.common.page} {page} / {pageCount}</span>
      <button type="button" className="button-secondary" disabled={page >= pageCount} onClick={() => onPageChange(page + 1)}>{uk.common.next}<ChevronRight aria-hidden="true" className="size-4" /></button>
    </nav>
  );
}
