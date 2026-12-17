import type { HTMLAttributes } from 'react';
type Props = HTMLAttributes<HTMLSpanElement> & { width?: string; height?: string; rounded?: boolean };
export function Skeleton({ width, height, rounded = true, className = '', style, ...props }: Props) {
  return <span aria-hidden="true" className={`skeleton inline-block ${rounded ? 'rounded-control' : ''} ${className}`} style={{ width, height, ...style }} {...props} />;
}
