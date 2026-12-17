import * as AccordionPrimitive from '@radix-ui/react-accordion';
import { ChevronDown } from 'lucide-react';
import type { ReactNode } from 'react';
export function Accordion({ children, type = 'single' }: { children: ReactNode; type?: 'single' | 'multiple' }) {
  if (type === 'multiple') return <AccordionPrimitive.Root type="multiple" className="w-full">{children}</AccordionPrimitive.Root>;
  return <AccordionPrimitive.Root type="single" collapsible className="w-full">{children}</AccordionPrimitive.Root>;
}
export function AccordionItem({ value, title, children }: { value: string; title: string; children: ReactNode }) {
  return <AccordionPrimitive.Item value={value} className="ui-accordion-item"><AccordionPrimitive.Header><AccordionPrimitive.Trigger className="ui-accordion-trigger">{title}<ChevronDown aria-hidden="true" className="transition-transform data-[state=open]:rotate-180" size={18} /></AccordionPrimitive.Trigger></AccordionPrimitive.Header><AccordionPrimitive.Content className="ui-accordion-content">{children}</AccordionPrimitive.Content></AccordionPrimitive.Item>;
}
