import * as DialogPrimitive from '@radix-ui/react-dialog';
import { X } from 'lucide-react';
import { useRef, type ReactNode } from 'react';
import { IconButton } from './IconButton';
import { uk } from '../../i18n/uk';

type OverlayProps = { open: boolean; onOpenChange: (open: boolean) => void; title: string; description?: string; children: ReactNode };
export function Modal({ open, onOpenChange, title, description, children, size = 'default' }: OverlayProps & { size?: 'default' | 'wide' }) {
  const restoreFocusTo = useRef<HTMLElement | null>(null);
  return <DialogPrimitive.Root open={open} onOpenChange={onOpenChange}><DialogPrimitive.Portal>
    <DialogPrimitive.Overlay className="ui-dialog-overlay" />
    <DialogPrimitive.Content className={`ui-dialog-content ${size === 'wide' ? 'ui-dialog-content-wide' : ''}`} onOpenAutoFocus={() => { restoreFocusTo.current = document.activeElement instanceof HTMLElement ? document.activeElement : null; }} onCloseAutoFocus={(event) => { event.preventDefault(); restoreFocusTo.current?.focus(); }}>
      <div className="mb-4 flex items-start justify-between gap-4"><div><DialogPrimitive.Title className="text-lg font-bold text-text">{title}</DialogPrimitive.Title>{description && <DialogPrimitive.Description className="mt-1 text-sm text-muted">{description}</DialogPrimitive.Description>}</div><DialogPrimitive.Close asChild><IconButton label={uk.ui.close}><X aria-hidden="true" size={20} /></IconButton></DialogPrimitive.Close></div>
      {children}
    </DialogPrimitive.Content>
  </DialogPrimitive.Portal></DialogPrimitive.Root>;
}

export function Drawer({ open, onOpenChange, title, description, children, side = 'right' }: OverlayProps & { side?: 'left' | 'right' }) {
  const restoreFocusTo = useRef<HTMLElement | null>(null);
  return <DialogPrimitive.Root open={open} onOpenChange={onOpenChange}><DialogPrimitive.Portal>
    <DialogPrimitive.Overlay className="ui-dialog-overlay" />
    <DialogPrimitive.Content className={`ui-drawer-content ${side === 'left' ? 'left-0 right-auto border-l-0 border-r' : ''}`} onOpenAutoFocus={() => { restoreFocusTo.current = document.activeElement instanceof HTMLElement ? document.activeElement : null; }} onCloseAutoFocus={(event) => { event.preventDefault(); restoreFocusTo.current?.focus(); }}>
      <div className="mb-5 flex items-start justify-between gap-4"><div><DialogPrimitive.Title className="text-lg font-bold text-text">{title}</DialogPrimitive.Title>{description && <DialogPrimitive.Description className="mt-1 text-sm text-muted">{description}</DialogPrimitive.Description>}</div><DialogPrimitive.Close asChild><IconButton label={uk.ui.close}><X aria-hidden="true" size={20} /></IconButton></DialogPrimitive.Close></div>
      {children}
    </DialogPrimitive.Content>
  </DialogPrimitive.Portal></DialogPrimitive.Root>;
}
