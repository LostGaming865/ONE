import * as React from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "@/lib/utils";

const badgeVariants = cva(
  "inline-flex h-5 items-center gap-1 whitespace-nowrap rounded-sm px-1.5 text-xs font-normal transition-colors [&_svg]:size-3",
  {
    variants: {
      variant: {
        default: "bg-white/[0.08] text-mist",
        // Opaque (not see-through), so they stay readable over the light rays behind the pages.
        secondary: "bg-obsidian text-fog",
        outline: "bg-carbon text-fog shadow-[inset_0_0_0_1px_rgb(35,37,42)]",
        success: "bg-[#0c1c11] text-pulse",
        iris: "bg-iris/[0.15] text-[#a5a7f7]",
      },
    },
    defaultVariants: { variant: "default" },
  },
);

export interface BadgeProps extends React.HTMLAttributes<HTMLDivElement>, VariantProps<typeof badgeVariants> {}

function Badge({ className, variant, ...props }: BadgeProps) {
  return <div className={cn(badgeVariants({ variant }), className)} {...props} />;
}

// eslint-disable-next-line react-refresh/only-export-components
export { Badge, badgeVariants };
