import type { InputHTMLAttributes } from 'react';
type Props = Omit<InputHTMLAttributes<HTMLInputElement>, 'type'> & { label: string };
export function Checkbox({ label, id, ...props }: Props) {
  const controlId = id ?? props.name;
  return <label className="inline-flex min-h-11 items-center gap-3 text-sm text-text" htmlFor={controlId}><input id={controlId} type="checkbox" className="size-4 accent-brand" {...props} /><span>{label}</span></label>;
}
