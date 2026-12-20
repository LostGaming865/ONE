import { useEffect } from "react";

/**
 * Fades in every .reveal element once it scrolls into view.
 * Nothing is hidden until this script runs (class reveal-ready), so the page stays readable if the bundle fails to load.
 * Whatever is on screen or above it at that moment stays as it is; only what is still below the fold fades in later.
 */
export function useReveal() {
  useEffect(() => {
    if (!("IntersectionObserver" in window)) return;
    const items = [...document.querySelectorAll<HTMLElement>(".reveal")];
    for (const el of items) if (el.getBoundingClientRect().top < window.innerHeight) el.classList.add("is-in");
    document.documentElement.classList.add("reveal-ready");
    const io = new IntersectionObserver(
      (entries) => {
        for (const e of entries) {
          if (!e.isIntersecting) continue;
          e.target.classList.add("is-in");
          io.unobserve(e.target);
        }
      },
      { rootMargin: "0px 0px -8% 0px", threshold: 0.08 },
    );
    items.forEach((el) => {
      if (!el.classList.contains("is-in")) io.observe(el);
    });
    return () => io.disconnect();
  }, []);
}
