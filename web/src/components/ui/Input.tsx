import { forwardRef, useId, type InputHTMLAttributes, type ReactNode } from 'react';
type Props = InputHTMLAttributes<HTMLInputElement> & { label?: string; error?: string; hint?: string; leading?: ReactNode; trailing?: ReactNode };

export const Input = forwardRef<HTMLInputElement, Props>(function Input({ label, error, hint, leading, trailing, id, className = '', ...props }, ref) {
  const generatedId = useId();
  const controlId = id ?? props.name ?? generatedId;
  return <label className="ui-field" htmlFor={controlId}>
    {label && <span className="ui-field-label">{label}</span>}
    <span className="relative flex items-center">
      {leading && <span className="absolute left-3 text-subtle">{leading}</span>}
      <input ref={ref} id={controlId} className={`ui-control ${leading ? 'pl-10' : ''} ${trailing ? 'pr-10' : ''} ${className}`} aria-invalid={Boolean(error) || undefined} aria-describedby={error ? `${controlId}-error` : hint ? `${controlId}-hint` : undefined} {...props} />
      {trailing && <span className="absolute right-3 text-subtle">{trailing}</span>}
    </span>
    {hint && !error && <span id={`${controlId}-hint`} className="ui-helper">{hint}</span>}
    {error && <span id={`${controlId}-error`} className="ui-error-text" role="alert">{error}</span>}
  </label>;
});
