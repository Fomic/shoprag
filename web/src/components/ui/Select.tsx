import * as SelectPrimitive from '@radix-ui/react-select';
import { Check, ChevronDown } from 'lucide-react';
import type { ReactNode } from 'react';

export function Select({ value, onValueChange, placeholder, label, children, disabled }: { value?: string; onValueChange: (value: string) => void; placeholder: string; label: string; children: ReactNode; disabled?: boolean }) {
  return <div className="ui-field"><span className="ui-field-label">{label}</span><SelectPrimitive.Root value={value} onValueChange={onValueChange} disabled={disabled}>
    <SelectPrimitive.Trigger className="ui-select-trigger" aria-label={label}><SelectPrimitive.Value placeholder={placeholder} /><SelectPrimitive.Icon><ChevronDown aria-hidden="true" size={18} /></SelectPrimitive.Icon></SelectPrimitive.Trigger>
    <SelectPrimitive.Portal><SelectPrimitive.Content className="ui-select-content" position="popper"><SelectPrimitive.Viewport>{children}</SelectPrimitive.Viewport></SelectPrimitive.Content></SelectPrimitive.Portal>
  </SelectPrimitive.Root></div>;
}

export function SelectItem({ value, children }: { value: string; children: ReactNode }) {
  return <SelectPrimitive.Item value={value} className="ui-select-item"><SelectPrimitive.ItemText>{children}</SelectPrimitive.ItemText><SelectPrimitive.ItemIndicator className="ml-auto"><Check aria-hidden="true" size={16} /></SelectPrimitive.ItemIndicator></SelectPrimitive.Item>;
}
