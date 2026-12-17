import { uk } from '../../i18n/uk';
export function Spinner({ label = uk.common.loading, size = 'md' }: { label?: string; size?: 'sm' | 'md' | 'lg' }) {
  return <span className={`spinner spinner-${size}`} role="status" aria-label={label} />;
}
