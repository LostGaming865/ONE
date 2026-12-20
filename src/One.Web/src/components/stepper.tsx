import { Minus, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";

export function Stepper({ value, onChange, step = 1, min = 0, max = 120, unit = "s" }: {
  value: number;
  onChange: (v: number) => void;
  step?: number;
  min?: number;
  max?: number;
  unit?: string;
}) {
  return (
    <div className="inline-flex h-7 items-center rounded-md border border-graphite">
      <Button variant="ghost" size="icon-sm" className="h-[26px] w-7 rounded-r-none text-fog [&_svg]:size-3.5" disabled={value <= min}
              onClick={() => onChange(Math.max(min, value - step))} aria-label="Decrease">
        <Minus />
      </Button>
      <span className="w-11 text-center font-mono text-xs tabular-nums text-mist">{value} {unit}</span>
      <Button variant="ghost" size="icon-sm" className="h-[26px] w-7 rounded-l-none text-fog [&_svg]:size-3.5" disabled={value >= max}
              onClick={() => onChange(Math.min(max, value + step))} aria-label="Increase">
        <Plus />
      </Button>
    </div>
  );
}
