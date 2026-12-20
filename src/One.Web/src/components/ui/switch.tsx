import * as React from "react";
import * as SwitchPrimitives from "@radix-ui/react-switch";
import { cn } from "@/lib/utils";

/**
 * ONE's switch: a lime track with the knob on the left reading "ON", or a graphite track
 * with the knob on the right reading "OFF". The knob slides, the track fades between the
 * two colours and the label cross-fades on the knob.
 */
const Switch = React.forwardRef<
  React.ElementRef<typeof SwitchPrimitives.Root>,
  React.ComponentPropsWithoutRef<typeof SwitchPrimitives.Root>
>(({ className, ...props }, ref) => (
  <SwitchPrimitives.Root
    className={cn(
      "group/switch peer relative inline-flex h-7 w-[54px] shrink-0 cursor-pointer items-center rounded-full p-[2px]",
      "shadow-[inset_0_1px_3px_rgba(0,0,0,0.45),inset_0_-1px_0_rgba(255,255,255,0.06)]",
      "transition-colors duration-[400ms] ease-[cubic-bezier(0.65,0,0.35,1)]",
      "data-[state=checked]:bg-lime data-[state=unchecked]:bg-graphite",
      "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-smoke disabled:cursor-not-allowed disabled:opacity-40",
      className,
    )}
    {...props}
    ref={ref}
  >
    <SwitchPrimitives.Thumb
      className={cn(
        "pointer-events-none relative block size-6 overflow-hidden rounded-full",
        "bg-[linear-gradient(180deg,#fbfbfb_0%,#e6e7e9_100%)]",
        "shadow-[0_2px_4px_rgba(0,0,0,0.35),0_1px_1px_rgba(0,0,0,0.2),inset_0_-1px_1px_rgba(0,0,0,0.12)]",
        "transition-transform duration-[400ms] ease-[cubic-bezier(0.65,0,0.35,1)]",
        "data-[state=checked]:translate-x-0 data-[state=unchecked]:translate-x-[26px]",
        "group-active/switch:scale-95",
      )}
    >
      <span className="absolute inset-0 flex items-center justify-center text-[8px] font-semibold tracking-wide text-void transition-all duration-[400ms] group-data-[state=unchecked]/switch:translate-x-2 group-data-[state=unchecked]/switch:opacity-0">
        ON
      </span>
      <span className="absolute inset-0 flex items-center justify-center text-[8px] font-medium tracking-wide text-ash transition-all duration-[400ms] group-data-[state=checked]/switch:-translate-x-2 group-data-[state=checked]/switch:opacity-0">
        OFF
      </span>
    </SwitchPrimitives.Thumb>
  </SwitchPrimitives.Root>
));
Switch.displayName = SwitchPrimitives.Root.displayName;

export { Switch };
