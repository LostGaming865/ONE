import { useEffect, useRef, useState } from "react";
import { ArrowRight } from "lucide-react";
import Threads from "@/components/react-bits/Threads";
import { AppLogo, DownloadButton, GitHubMark, Logo, ReleaseLine } from "@/components/brand";
import { REPO_URL, type Release } from "@/lib/release";
import catalog from "@/data/catalog.json";

const LINKS = [
  { href: "#features", label: "Features" },
  { href: "#how", label: "How it works" },
  { href: "#apps", label: "Apps" },
  { href: "#faq", label: "FAQ" },
];

export function Nav({ release }: { release: Release }) {
  const [scrolled, setScrolled] = useState(false);
  useEffect(() => {
    const on = () => setScrolled(window.scrollY > 8);
    on();
    window.addEventListener("scroll", on, { passive: true });
    return () => window.removeEventListener("scroll", on);
  }, []);
  return (
    <header
      className={`fixed inset-x-0 top-0 z-50 transition-[background-color,box-shadow] duration-200 ${
        scrolled ? "bg-void/80 shadow-[0_1px_0_0_#23252a] backdrop-blur-md" : "bg-transparent"
      }`}
    >
      <nav className="page flex h-16 items-center gap-6" aria-label="Main">
        <a href="#top" className="flex items-center gap-2.5 text-[16px] font-medium text-paper">
          <Logo size={26} lines={false} />
          ONE
        </a>
        <ul className="hidden items-center gap-1 md:flex">
          {LINKS.map((l) => (
            <li key={l.href}>
              <a href={l.href} className="rounded-md px-3 py-2 text-[13px] text-mist transition-colors hover:text-paper">
                {l.label}
              </a>
            </li>
          ))}
        </ul>
        <div className="ml-auto flex items-center gap-2">
          <a
            href={REPO_URL}
            className="hidden h-9 w-9 items-center justify-center rounded-md text-fog transition-colors hover:bg-obsidian hover:text-paper sm:flex"
            aria-label="ONE on GitHub"
          >
            <GitHubMark className="h-[18px] w-[18px]" />
          </a>
          <a
            href={release.url}
            className="rounded-full bg-paper px-4 py-2 text-[13px] font-medium text-void transition-colors hover:bg-bone"
            data-download
          >
            Download
          </a>
        </div>
      </nav>
    </header>
  );
}

/** Runs once the page has loaded and the browser is idle, so extras never compete with the first paint. */
export function useWhenIdle(delay = 0) {
  const [ready, setReady] = useState(false);
  useEffect(() => {
    const w = window as Window & {
      requestIdleCallback?: (cb: () => void, o?: { timeout: number }) => number;
      cancelIdleCallback?: (id: number) => void;
    };
    let timer = 0;
    let idleId = 0;
    const run = () => setReady(true);
    const go = () => {
      timer = window.setTimeout(() => {
        if (w.requestIdleCallback) idleId = w.requestIdleCallback(run, { timeout: 2000 });
        else run();
      }, delay);
    };
    if (document.readyState === "complete") go();
    else window.addEventListener("load", go, { once: true });
    return () => {
      window.removeEventListener("load", go);
      window.clearTimeout(timer);
      if (idleId) w.cancelIdleCallback?.(idleId);
    };
  }, [delay]);
  return ready;
}

export function Hero({ release }: { release: Release }) {
  const ref = useRef<HTMLElement>(null);
  const [visible, setVisible] = useState(true);
  const [still, setStill] = useState(false);
  const ready = useWhenIdle(150);
  useEffect(() => {
    // The threads move only while the hero is on screen. On phones and for reduced motion they stand still
    // (one drawn frame), which saves battery and keeps scrolling smooth.
    const mq = window.matchMedia("(prefers-reduced-motion: reduce), (max-width: 767px)");
    const onChange = () => setStill(mq.matches);
    onChange();
    mq.addEventListener("change", onChange);
    const io = new IntersectionObserver(([e]) => setVisible(e.isIntersecting));
    if (ref.current) io.observe(ref.current);
    return () => {
      io.disconnect();
      mq.removeEventListener("change", onChange);
    };
  }, []);

  return (
    <section id="top" ref={ref} className="relative overflow-hidden pt-32 sm:pt-40">
      <div
        className={`pointer-events-none absolute inset-x-0 top-0 h-[760px] transition-opacity duration-1000 ${ready ? "opacity-40 md:opacity-90" : "opacity-0"}`}
        aria-hidden="true"
      >
        {ready && (
        <Threads
          color="#e4f222"
          lineCount={90}
          thickness={0.6}
          softness={1.3}
          amplitude={1.7}
          distance={0.4}
          waves={1.05}
          speed={0.1}
          split={0.04}
          fray={0.5}
          angle={25}
          taper={0.85}
          brightness={1.4}
          parting={0}
          enableMouseInteraction={false}
          fade={0}
          opacity={1}
          paused={!visible || still}
        />
        )}
        <div className="absolute inset-x-0 bottom-0 h-64 bg-gradient-to-b from-transparent to-void" />
      </div>

      <div className="page relative">
        <p className="eyebrow max-[359px]:text-[11px] max-[359px]:tracking-[0.04em]">
          <span className="h-1.5 w-1.5 shrink-0 rounded-full bg-lime" />
          Free sim racing launcher for Windows
        </p>
        <h1 className="mt-6 text-[clamp(26px,8.6vw,44px)] leading-[1.04] tracking-display sm:text-[64px] lg:text-[72px]">
          Start your sim. <span className="block text-fog">ONE starts the rest.</span>
        </h1>
        <p className="mt-6 max-w-[600px] text-[17px] leading-relaxed text-fog sm:text-[18px]">
          The moment iRacing, ACC or Le Mans Ultimate starts, ONE opens Garage&nbsp;61, SimHub, Trading Paints, Crew Chief and
          whatever else you race with. When you quit, it closes them again.
        </p>
        <div className="mt-9 flex flex-wrap items-center gap-x-6 gap-y-4">
          <DownloadButton release={release} large />
          <a href="#how" className="group inline-flex items-center gap-1.5 text-[14px] text-mist transition-colors hover:text-paper">
            See how it works
            <ArrowRight size={15} className="transition-transform group-hover:translate-x-0.5" />
          </a>
        </div>
        <ReleaseLine release={release} className="mt-5" />
        <p className="mt-3 text-[13px] text-fog sm:hidden">ONE runs on Windows PCs. Open this page on your PC to install it.</p>
      </div>

      <div className="relative mx-auto mt-16 w-full max-w-[1280px] px-3 sm:mt-20 sm:px-6">
        {/* Hero gradient floor (DESIGN.md): a faint light wash that grounds the screenshot. */}
        <div
          className="pointer-events-none absolute left-1/2 top-[35%] h-[80%] w-[120%] -translate-x-1/2"
          style={{ background: "radial-gradient(50% 50% at 50% 55%, rgba(208,214,224,0.09), rgba(8,9,10,0) 72%)" }}
          aria-hidden="true"
        />
        <Gallery />
      </div>
    </section>
  );
}

const VIEWS = [
  {
    key: "sim",
    label: "Sim profile",
    short: "Profile",
    alt: "ONE with iRacing running: its profile starts Garage 61, Trading Paints, SimHub, Crew Chief and Simagic SimPro Manager, play time 128 hours, open apps in the lime bar on the right.",
  },
  {
    key: "apps",
    label: "Detected apps",
    short: "Apps",
    alt: "Detected apps page: the sim racing apps ONE found on the PC, with category, path and where they were found.",
  },
  {
    key: "downloads",
    label: "Downloads",
    short: "Downloads",
    alt: "Downloads page: software for the connected Simagic and DC Simracing hardware recommended on top, then overlays and other apps with Download buttons.",
  },
  {
    key: "settings",
    label: "Settings",
    short: "Settings",
    alt: "Settings page: start with Windows, notifications, closing apps that were already open, animated background, close timeout and updates.",
  },
];

const GALLERY_SIZES = "(min-width: 1280px) 1232px, calc(100vw - 24px)";

/** Big screenshot of the app with tabs to look at its other pages (ARIA tabs: arrow keys, Home, End). */
function Gallery() {
  const [view, setView] = useState(0);
  // The other three screenshots load only after the page is done, or as soon as someone reaches for the tabs.
  const idle = useWhenIdle(1500);
  const [wanted, setWanted] = useState(false);
  const warm = idle || wanted;
  const tabs = useRef<(HTMLButtonElement | null)[]>([]);
  // The picture on screen changes only once the chosen one has loaded, so a slow connection never shows an empty frame.
  const imgs = useRef<(HTMLImageElement | null)[]>([]);
  const [shown, setShown] = useState(0);
  useEffect(() => {
    const img = imgs.current[view];
    if (!img) return;
    if (img.complete) {
      setShown(view);
      return;
    }
    const done = () => setShown(view);
    img.addEventListener("load", done);
    img.addEventListener("error", done);
    return () => {
      img.removeEventListener("load", done);
      img.removeEventListener("error", done);
    };
  }, [view, warm]);

  const select = (i: number, focus = false) => {
    const next = (i + VIEWS.length) % VIEWS.length;
    setWanted(true);
    setView(next);
    if (focus) tabs.current[next]?.focus();
  };
  const onKey = (e: React.KeyboardEvent) => {
    const keys: Record<string, number> = { ArrowRight: view + 1, ArrowLeft: view - 1, Home: 0, End: VIEWS.length - 1 };
    if (!(e.key in keys)) return;
    e.preventDefault();
    select(keys[e.key], true);
  };

  return (
    <div className="relative">
      <div id="gallery-panel" role="tabpanel" aria-labelledby={`gallery-tab-${VIEWS[view].key}`} className="frame relative">
        {VIEWS.map((v, i) =>
          i === 0 || warm ? (
            <img
              key={v.key}
              ref={(el) => {
                imgs.current[i] = el;
              }}
              src={`./shots/${v.key}-1280.webp`}
              srcSet={`./shots/${v.key}-1280.webp 1280w, ./shots/${v.key}.webp 2560w`}
              sizes={GALLERY_SIZES}
              width={2560}
              height={1600}
              alt={i === view ? v.alt : ""}
              aria-hidden={i !== view}
              decoding="async"
              {...(i === 0 ? { fetchpriority: "high" } : {})}
              className={`${i === 0 ? "" : "!absolute inset-1.5 !w-[calc(100%-12px)] sm:inset-2 sm:!w-[calc(100%-16px)]"} transition-opacity duration-300 ${
                i === shown ? "opacity-100" : "opacity-0"
              }`}
            />
          ) : null,
        )}
      </div>
      <div className="mt-5 flex justify-center">
        <div
          role="tablist"
          aria-label="Pages of ONE"
          onKeyDown={onKey}
          onPointerEnter={() => setWanted(true)}
          onFocus={() => setWanted(true)}
          className="inline-flex max-w-full gap-0.5 overflow-x-auto rounded-lg bg-carbon p-1 shadow-hairline sm:gap-1"
        >
          {VIEWS.map((v, i) => (
            <button
              key={v.key}
              ref={(el) => {
                tabs.current[i] = el;
              }}
              id={`gallery-tab-${v.key}`}
              role="tab"
              type="button"
              aria-selected={i === view}
              aria-controls="gallery-panel"
              tabIndex={i === view ? 0 : -1}
              onClick={() => select(i)}
              className={`shrink-0 whitespace-nowrap rounded-md px-2.5 py-1.5 text-[12.5px] transition-colors sm:px-3 sm:text-[13px] ${
                i === view ? "bg-obsidian text-paper shadow-hairline" : "text-fog hover:text-mist"
              }`}
            >
              {/* Phones (under 400 px) get short names so all four tabs fit. */}
              <span className="min-[400px]:hidden">{v.short}</span>
              <span className="hidden min-[400px]:inline">{v.label}</span>
            </button>
          ))}
        </div>
      </div>
    </div>
  );
}

export function SimStrip() {
  return (
    <section className="page mt-20 sm:mt-24" aria-labelledby="sims-title">
      <h2 id="sims-title" className="text-center text-[13px] font-normal text-fog">
        Finds these sims on its own. Any other game you can add yourself.
      </h2>
      <ul className="mx-auto mt-6 flex max-w-[980px] flex-wrap items-center justify-center gap-x-8 gap-y-3">
        {catalog.sims.map((s) => (
          <li key={s.id} className="flex items-center gap-2 text-[15px] font-medium tracking-tight2 text-fog transition-colors hover:text-paper">
            <AppLogo id={s.id} name={s.name} size={20} className="opacity-90" />
            {s.name}
          </li>
        ))}
      </ul>
    </section>
  );
}
