import { ChevronRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import type { ReactNode } from 'react';
type Breadcrumb = { label: string; to?: string };
export function Breadcrumbs({ items, label }: { items: Breadcrumb[]; label: string; children?: ReactNode }) {
  return <nav aria-label={label}><ol className="flex flex-wrap items-center gap-2 text-sm text-muted">{items.map((item, index) => <li key={`${item.label}-${index}`} className="inline-flex items-center gap-2">{index > 0 && <ChevronRight aria-hidden="true" size={14} />}{item.to && index < items.length - 1 ? <Link className="rounded underline-offset-4 hover:text-brand-strong hover:underline" to={item.to}>{item.label}</Link> : <span aria-current={index === items.length - 1 ? 'page' : undefined}>{item.label}</span>}</li>)}</ol></nav>;
}
