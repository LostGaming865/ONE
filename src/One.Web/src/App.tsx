import { useEffect, useState, type ReactNode } from "react";
import { Download, LayoutGrid, Play, Plus, RefreshCw, ScrollText, Settings } from "lucide-react";
import { AppIcon } from "@/components/app-icon";
import { Button } from "@/components/ui/button";
import { ScrollArea } from "@/components/ui/scroll-area";
import { TooltipProvider } from "@/components/ui/tooltip";
import { call, onState } from "@/lib/bridge";
import type { OneState, ProfileApp } from "@/lib/types";
import { cn } from "@/lib/utils";
import { AppsPage, DownloadsPage, LogPage, SettingsPage } from "@/pages/other-pages";
import { RunningRail } from "@/components/running-rail";
import { AfterUpdate, UpdateCard } from "@/components/update";
import Threads from "@/components/react-bits/Threads";
import { SimPage } from "@/pages/sim-page";

type View = { kind: "sim"; id: string } | { kind: "apps" | "downloads" | "settings" | "log" };

const NO_APPS: ProfileApp[] = [];

const PAGES = [
  { kind: "apps", title: "Detected apps", icon: LayoutGrid },
  { kind: "downloads", title: "Downloads", icon: Download },
  { kind: "settings", title: "Settings", icon: Settings },
  { kind: "log", title: "Log", icon: ScrollText },
] as const;

/** Sidebar entry: quiet grey text, the active one lifts to white with a thin lime marker; hover turns it lime. */
function NavButton({ active, muted, onClick, children }: { active: boolean; muted?: boolean; onClick: () => void; children: ReactNode }) {
  return (
    <button onClick={onClick}
            className={cn("group/nav relative flex h-8 items-center gap-2.5 rounded-md px-2 text-left text-sm transition-colors hover:bg-lime hover:text-void",
              active ? "bg-white/[0.06] text-paper" : "text-mist",
              muted && !active && "text-ash")}>
      {active && <span className="absolute left-0 top-2 h-4 w-[2px] rounded-r-full bg-lime" />}
      {children}
    </button>
  );
}

/**
 * One block of the sidebar: a carbon panel with a hairline edge on the darker sidebar canvas,
 * a header strip (lime marker, label, optional count) and its entries below.
 */
function SidebarGroup({ title, count, children }: { title: string; count?: number; children: ReactNode }) {
  return (
    <section className="overflow-hidden rounded-xl bg-carbon shadow-hairline">
      <header className="flex h-8 items-center gap-2 border-b border-graphite bg-obsidian px-3">
        <span className="h-3 w-[3px] rounded-full bg-lime" />
        <span className="text-2xs font-semibold uppercase tracking-[0.08em] text-bone">{title}</span>
        {count !== undefined && (
          <span className="ml-auto rounded bg-void px-1.5 font-mono text-2xs leading-[18px] text-lime shadow-hairline">{count}</span>
        )}
      </header>
      {children}
    </section>
  );
}

export default function App() {
  const [state, setState] = useState<OneState | null>(null);
  const [view, setView] = useState<View | null>(null);

  const [error, setError] = useState<string | null>(null);
  useEffect(() => onState(setState, (e) => setError(e.message)), []);
  useEffect(() => {
    // "#downloads" etc. opens a page directly (handy for checking the UI in a browser).
    const hash = window.location.hash.slice(1);
    if (!view && PAGES.some((p) => p.kind === hash)) { setView({ kind: hash as View["kind"] } as View); return; }
    if (!state || state.scanning) return;
    // Also when the open game is gone, because the user just removed it.
    if (view && (view.kind !== "sim" || state.sims.some((s) => s.id === view.id))) return;
    const first = state.sims.find((s) => s.isInstalled || s.isCustom);
    setView(first ? { kind: "sim", id: first.id } : { kind: "apps" });
  }, [state, view]);

  if (!state)
    return (
      <div className="flex h-full flex-col items-center justify-center gap-2 text-sm text-fog">
        <div>{error ? "ONE could not load its data." : "ONE is loading …"}</div>
        {error && <div className="max-w-md select-text text-center text-xs">{error}</div>}
      </div>
    );

  const sim = view?.kind === "sim" ? state.sims.find((s) => s.id === view.id) : undefined;
  const installed = state.sims.filter((s) => s.isInstalled).length;
  // Only sims found on this PC (plus own ones and any that is running right now).
  const shownSims = state.sims.filter((s) => s.isInstalled || s.isCustom || s.isRunning);

  return (
    <TooltipProvider delayDuration={300}>
      {/* Lime behind everything, so the content's round corner blends into the title bar and the right bar. */}
      <div className="flex h-full bg-lime">
        {/* Sidebar */}
        <aside className="flex w-60 shrink-0 flex-col border-r border-graphite bg-void text-sidebar-foreground">
          <div className="flex items-center gap-2.5 px-5 pb-2 pt-5">
            <svg viewBox="0 0 64 64" className="size-6 shrink-0" aria-hidden="true">
              {/* ONE logo: race number "1" on an acid-lime tile */}
              <rect width="64" height="64" rx="12" fill="#e4f222" />
              <g transform="translate(32 32) scale(1.22) translate(-33.5 -32)">
                <g transform="translate(7.4 0) skewX(-12)"><path d="M30 15h8v34h-8V24.5l-7.5 3v-7.2z" fill="#08090a" /></g>
              </g>
            </svg>
            <span className="text-base font-medium tracking-[-0.011em] text-paper">ONE</span>
            <span className="ml-auto font-mono text-2xs text-ash">v{state.version}</span>
          </div>

          <ScrollArea className="flex-1 px-3">
            <div className="flex flex-col gap-3 pb-3 pt-3">
            <SidebarGroup title="Games" count={shownSims.length}>
            <nav className="flex flex-col gap-0.5 p-1.5">
              {shownSims.length === 0 && !state.scanning && (
                <div className="px-2 py-1.5 text-xs text-ash">No games found.</div>
              )}
              {shownSims.map((s) => {
                const active = view?.kind === "sim" && view.id === s.id;
                return (
                  <div key={s.id} className="group relative flex flex-col [&:has(.play:hover)_.group\/nav]:bg-lime [&:has(.play:hover)_.group\/nav]:text-void">
                    <NavButton active={active} onClick={() => setView({ kind: "sim", id: s.id })}>
                      <AppIcon name={s.name} icon={s.icon} className="size-[18px] rounded text-[7px]" />
                      <span className="flex-1 truncate pr-6">{s.name}</span>
                      {s.isRunning && <span className="absolute right-3 size-1.5 rounded-full bg-pulse shadow-[0_0_0_3px_rgba(39,166,68,0.18)]" title="running" />}
                    </NavButton>
                    {!s.isRunning && s.isInstalled && (
                      <button onClick={() => call("launchSim", { simId: s.id })} title={`Launch ${s.name}`}
                              className="play absolute right-1 top-1 flex size-6 items-center justify-center rounded-md text-void opacity-0 transition hover:bg-void hover:text-lime focus-visible:opacity-100 group-hover:opacity-100">
                        <Play className="size-3.5 fill-current" />
                      </button>
                    )}
                  </div>
                );
              })}
            </nav>
            <div className="border-t border-graphite p-1.5">
              <button onClick={() => call("addCustomSim")}
                      className="flex h-8 w-full items-center gap-2.5 rounded-md px-2 text-left text-sm text-fog transition-colors hover:bg-lime hover:text-void">
                <Plus className="size-[18px] p-px" /><span>Add custom game</span>
              </button>
            </div>
            </SidebarGroup>

            <SidebarGroup title="General">
            <nav className="flex flex-col gap-0.5 p-1.5">
              {PAGES.map((p) => {
                const active = view?.kind === p.kind;
                return (
                  <NavButton key={p.kind} active={active} onClick={() => setView({ kind: p.kind })}>
                    <p.icon className={cn("size-[18px] p-px group-hover/nav:text-void", active ? "text-paper" : "text-fog")} /><span>{p.title}</span>
                  </NavButton>
                );
              })}
            </nav>
            </SidebarGroup>
            </div>
          </ScrollArea>

          <UpdateCard update={state.update} />
          <div className="m-3 rounded-xl bg-lime px-4 py-3 text-void">
            <div className="flex items-center justify-between gap-2">
              <div className="text-xs leading-5 text-void/70">
                {state.scanning ? "Scanning …" : <>
                  <span className="font-mono font-medium text-void">{installed}</span> Games · <span className="font-mono font-medium text-void">{state.detected.length}</span> Apps<br />
                  <span className="inline-flex items-center gap-1.5 font-medium text-void"><span className="size-2 rounded-full border-[1.5px] border-void bg-pulse" />Monitoring active</span>
                </>}
              </div>
              <Button variant="ghost" size="icon-sm" className="text-void hover:bg-void/10 hover:text-void" disabled={state.scanning} onClick={() => call("rescan")} title="Scan again">
                <RefreshCw className={cn(state.scanning && "animate-spin")} />
              </Button>
            </div>
          </div>
        </aside>

        {/* Content */}
        {/* Content: Threads (React Bits) flow behind the pages and stay put while they scroll. */}
        <div className="relative min-w-0 flex-1 overflow-hidden rounded-tr-[14px] bg-void">
        {state.settings.animatedBackground !== false && (
          <div className="pointer-events-none absolute inset-0">
            <Threads
              color="#23252a"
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
              maxFps={30}
              opacity={1}
              // Stands still while a sim runs, so racing gets every frame.
              paused={state.sims.some((s) => s.isRunning)}
            />
          </div>
        )}
        <main className="relative h-full overflow-y-auto">
          {sim && <SimPage key={sim.id} sim={sim} apps={state.profiles[sim.id] ?? NO_APPS} detected={state.detected} />}
          {view?.kind === "apps" && <AppsPage detected={state.detected} />}
          {view?.kind === "downloads" && <DownloadsPage downloads={state.downloads} />}
          {view?.kind === "settings" && <SettingsPage settings={state.settings} update={state.update} />}
          {view?.kind === "log" && <LogPage log={state.log} />}
        </main>
        </div>

        <RunningRail sims={state.sims.filter((s) => s.isRunning)} apps={state.running ?? []} />
        <AfterUpdate update={state.update} />
      </div>
    </TooltipProvider>
  );
}
