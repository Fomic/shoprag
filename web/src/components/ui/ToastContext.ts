import { createContext, useContext } from 'react';
import type { ToastVariant } from './Toast';

export type ToastAction = { label: string; to: string };
export type ToastContextValue = { showToast: (message: string, variant?: ToastVariant, action?: ToastAction) => void };
export const ToastContext = createContext<ToastContextValue | null>(null);
export function useToast() {
  const value = useContext(ToastContext);
  if (!value) throw new Error('useToast must be used inside ToastProvider.');
  return value.showToast;
}
