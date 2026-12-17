type Props = { label: string; min?: number; max?: number; step?: number; value: number; onChange: (value: number) => void; showValue?: boolean };
export function RangeInput({ label, min = 0, max = 100, step = 1, value, onChange, showValue = true }: Props) {
  return <label className="grid gap-2 text-sm font-semibold text-text"><span className="flex justify-between gap-3">{label}{showValue && <output>{value}</output>}</span><input className="ui-range" type="range" min={min} max={max} step={step} value={value} onChange={(event) => onChange(Number(event.target.value))} /></label>;
}
