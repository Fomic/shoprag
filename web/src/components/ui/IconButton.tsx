import type { ButtonHTMLAttributes, ReactNode } from 'react';

type Props = ButtonHTMLAttributes<HTMLButtonElement> & { label: string; children: ReactNode };
export function IconButton({ label, children, className = '', ...props }: Props) {
  return <button type="button" aria-label={label} className={`ui-icon-button ${className}`} {...props}>{children}</button>;
}
