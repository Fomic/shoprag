import * as TabsPrimitive from '@radix-ui/react-tabs';
import type { ReactNode } from 'react';
export function Tabs({ defaultValue, children, label }: { defaultValue: string; children: ReactNode; label: string }) {
  return <TabsPrimitive.Root defaultValue={defaultValue} aria-label={label}>{children}</TabsPrimitive.Root>;
}
export function TabsList({ children }: { children: ReactNode }) {
  return <TabsPrimitive.List className="ui-tabs-list">{children}</TabsPrimitive.List>;
}
export function TabsTrigger({ value, children }: { value: string; children: ReactNode }) {
  return <TabsPrimitive.Trigger className="ui-tabs-trigger" value={value}>{children}</TabsPrimitive.Trigger>;
}
export function TabsContent({ value, children }: { value: string; children: ReactNode }) {
  return <TabsPrimitive.Content className="py-4 text-sm text-muted" value={value}>{children}</TabsPrimitive.Content>;
}
