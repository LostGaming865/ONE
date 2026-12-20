/** Same palette and type as the ONE app (Linear design language, dark only). */
export default {
  future: { hoverOnlyWhenSupported: true },
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
  theme: {
    extend: {
      fontFamily: {
        sans: ['"Inter Variable"', '"Segoe UI Variable Text"', '"Segoe UI"', "system-ui", "sans-serif"],
        mono: ['"JetBrains Mono Variable"', "ui-monospace", "Consolas", "monospace"],
      },
      fontWeight: { medium: "510", semibold: "590", bold: "590" },
      colors: {
        void: "#08090a", carbon: "#0f1011", obsidian: "#161718", graphite: "#23252a", smoke: "#383b3f",
        ash: "#62666d", fog: "#8a8f98", mist: "#d0d6e0", bone: "#e5e5e6", paper: "#ffffff",
        lime: "#e4f222", pulse: "#27a644", coral: "#eb5757",
      },
      borderRadius: { sm: "4px", md: "6px", lg: "8px", xl: "12px" },
      boxShadow: {
        hairline: "rgb(35, 37, 42) 0px 0px 0px 1px inset",
        frame: "rgb(35, 37, 42) 0px 0px 0px 1px inset, rgba(0,0,0,.55) 0 30px 80px -20px",
      },
      letterSpacing: { display: "-0.022em", tight2: "-0.011em" },
      maxWidth: { page: "1200px" },
    },
  },
  plugins: [],
};
