import { CheckCircle2, Info, TriangleAlert, X } from 'lucide-react';
import { useCallback, useMemo, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { IconButton } from './IconButton';
import { uk } from '../../i18n/uk';
import { ToastContext, type ToastAction } from './ToastContext';

export type ToastVariant = 'success' | 'warning' | 'danger' | 'info';
type ToastEntry = { id: number; message: string; variant: ToastVariant; action?: ToastAction };

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<ToastEntry[]>([]);
  const showToast = useCallback((message: string, variant: ToastVariant = 'info', action?: ToastAction) => {
    const id = Date.now() + Math.random();
    setToasts((items) => [...items, { id, message, variant, action }]);
    window.setTimeout(() => setToasts((items) => items.filter((item) => item.id !== id)), 5000);
  }, []);
  const dismiss = (id: number) => setToasts((items) => items.filter((item) => item.id !== id));
  const value = useMemo(() => ({ showToast }), [showToast]);
  return <ToastContext.Provider value={value}>{children}<div className="ui-toast-viewport" aria-label={uk.ui.toastRegion} aria-live="polite">
    {toasts.map((toast) => <div key={toast.id} className={`ui-toast ui-badge-${toast.variant}`} role={toast.variant === 'danger' ? 'alert' : 'status'}>
      <span className="flex min-w-0 items-start gap-2">{toast.variant === 'success' ? <CheckCircle2 aria-hidden="true" size={18} /> : <Info aria-hidden="true" size={18} />}{toast.message}{toast.action && <Link className="shrink-0 font-semibold underline underline-offset-2" to={toast.action.to}>{toast.action.label}</Link>}</span>
      <IconButton label={uk.ui.closeToast} onClick={() => dismiss(toast.id)}><X aria-hidden="true" size={16} /></IconButton>
    </div>)}
  </div></ToastContext.Provider>;
}

export function ToastDemoIcon({ variant }: { variant: ToastVariant }) {
  return variant === 'warning' || variant === 'danger' ? <TriangleAlert aria-hidden="true" size={18} /> : <CheckCircle2 aria-hidden="true" size={18} />;
}
