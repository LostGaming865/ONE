import animate from "tailwindcss-animate";

/** shadcn/ui components, themed after Linear's design language (dark only). */
const c = (v) => `hsl(var(--${v}) / <alpha-value>)`;
const v = (v) => `hsl(var(--${v}))`;

export default {
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
  theme: {
    extend: {
      fontFamily: {
        sans: ['"Inter Variable"', '"Segoe UI Variable Text"', '"Segoe UI"', "system-ui", "sans-serif"],
        mono: ['"JetBrains Mono Variable"', '"Cascadia Mono"', "ui-monospace", "Consolas", "monospace"],
      },
      fontWeight: { medium: "510", semibold: "590", bold: "590" },
      fontSize: {
        "2xs": ["11px", { lineHeight: "16px" }],
        xs: ["12px", { lineHeight: "16px" }],
        sm: ["13px", { lineHeight: "20px" }],
        base: ["14px", { lineHeight: "22px" }],
      },
      colors: {
        void: c("void"), carbon: c("carbon"), obsidian: c("obsidian"), graphite: c("graphite"), smoke: c("smoke"),
        ash: c("ash"), fog: c("fog"), mist: c("mist"), bone: c("bone"), paper: c("paper"),
        lime: c("lime"), pulse: c("pulse"), coral: c("coral"), iris: c("iris"), lavender: c("lavender"),
        border: v("border"),
        input: v("input"),
        ring: v("ring"),
        background: c("background"),
        foreground: c("foreground"),
        primary: { DEFAULT: c("primary"), foreground: c("primary-foreground") },
        secondary: { DEFAULT: v("secondary"), foreground: c("secondary-foreground") },
        destructive: { DEFAULT: c("destructive"), foreground: c("destructive-foreground") },
        muted: { DEFAULT: c("muted"), foreground: c("muted-foreground") },
        accent: { DEFAULT: v("accent"), foreground: c("accent-foreground") },
        popover: { DEFAULT: c("popover"), foreground: c("popover-foreground") },
        card: { DEFAULT: c("card"), foreground: c("card-foreground") },
        sidebar: { DEFAULT: c("sidebar"), foreground: c("sidebar-foreground") },
        success: c("success"),
      },
      borderRadius: { sm: "4px", md: "6px", lg: "8px", xl: "12px" },
      boxShadow: {
        hairline: "rgb(35, 37, 42) 0px 0px 0px 1px inset",
        pop: "rgba(255,255,255,0.03) 0 0 0 1px inset, rgba(255,255,255,0.04) 0 1px 0 0 inset, rgba(0,0,0,0.6) 0 0 0 1px, rgba(8,9,10,0.6) 0 4px 32px 0",
        lime: "rgba(0,0,0,0.08) 0 0 1px 0, rgba(0,0,0,0.07) 0 1px 1px 0, rgba(0,0,0,0.04) 0 3px 2px 0",
      },
    },
  },
  plugins: [animate],
};
