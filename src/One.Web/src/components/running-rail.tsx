import { useState } from "react";
import { Power } from "lucide-react";
import { AppIcon } from "@/components/app-icon";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { call } from "@/lib/bridge";
import type { RunningApp, Sim } from "@/lib/types";

function RailItem({ name, icon, hint, onOpen, onClose }: { name: string; icon?: string | null; hint: string; onOpen: () => void; onClose?: () => void }) {
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <button onClick={onOpen} onContextMenu={(e) => { e.preventDefault(); onClose?.(); }}
                className="flex size-10 shrink-0 items-center justify-center rounded-lg bg-void shadow-[0_1px_2px_rgba(0,0,0,0.25)] outline-none transition-transform hover:scale-105 focus-visible:ring-2 focus-visible:ring-void/40 active:scale-95">
          <AppIcon name={name} icon={icon} className="size-6 rounded text-[9px]" />
        </button>
      </TooltipTrigger>
      <TooltipContent side="left">
        <div className="font-medium text-paper">{name}</div>
        <div className="text-fog">{hint}</div>
        <div className="text-fog">Click to open{onClose ? " · Right-click to close" : ""}</div>
      </TooltipContent>
    </Tooltip>
  );
}

/** Closes every open sim racing app at once (sims stay open). */
function KillAll({ count }: { count: number }) {
  const [busy, setBusy] = useState(false);
  const kill = async () => {
    setBusy(true);
    try { await call("closeAllApps"); } finally { setBusy(false); }
  };
  return (
    <Tooltip>
      {/* The tooltip sits on a wrapper: a disabled button gets no mouse events, so it would never show. */}
      <TooltipTrigger asChild>
        <div className="mt-auto w-full shrink-0">
        <button onClick={kill} disabled={count === 0 || busy}
                className="flex w-full shrink-0 flex-col items-center gap-1 rounded-lg bg-void px-1 py-2 text-[10px] font-semibold whitespace-nowrap text-lime shadow-[0_1px_2px_rgba(0,0,0,0.25)] outline-none transition hover:bg-[#e5484d] hover:text-white focus-visible:ring-2 focus-visible:ring-void/40 active:scale-95 disabled:pointer-events-none disabled:opacity-35">
          <Power className={busy ? "size-4 animate-pulse" : "size-4"} />
          Kill all
        </button>
        </div>
      </TooltipTrigger>
      <TooltipContent side="left">
        <div className="font-medium text-paper">Kill all</div>
        <div className="text-fog">{count === 0 ? "No sim racing apps open" : `Closes ${count} open app${count === 1 ? "" : "s"}, sims stay open`}</div>
      </TooltipContent>
    </Tooltip>
  );
}

/** Bar on the right: the sims and sim racing apps that are open right now. */
export function RunningRail({ sims, apps }: { sims: Sim[]; apps: RunningApp[] }) {
  const empty = sims.length === 0 && apps.length === 0;
  return (
    <aside className="flex w-[68px] shrink-0 flex-col items-center gap-2 overflow-y-auto bg-lime px-2 py-4 text-void">
      <div className="mb-1 text-[11px] font-medium">Active</div>
      {sims.map((s) => <RailItem key={s.id} name={s.name} icon={s.icon} hint="Game running" onOpen={() => call("focusSim", { simId: s.id })} />)}
      {sims.length > 0 && apps.length > 0 && <div className="my-0.5 h-px w-8 bg-void/20" />}
      {apps.map((a) => <RailItem key={a.key} name={a.name} icon={a.icon} hint="App is open" onOpen={() => call("openApp", { key: a.key })} onClose={() => call("closeApp", { key: a.key })} />)}
      {empty && <div className="mt-2 text-center text-[10px] leading-tight text-void/60">No apps open</div>}
      <KillAll count={apps.length} />
    </aside>
  );
}
