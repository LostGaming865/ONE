import { useEffect, useState } from "react";
import { FilePlus2, FlaskConical, Play, Plus, ShieldCheck, Shield, Square, Trash2, Puzzle } from "lucide-react";
import { AppIcon } from "@/components/app-icon";
import { Page, PageHeader } from "@/components/page";
import { PlayTimeCard } from "@/components/play-time";
import { Stepper } from "@/components/stepper";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Switch } from "@/components/ui/switch";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { call } from "@/lib/bridge";
import { useSaving } from "@/lib/use-saving";
import type { DetectedApp, ProfileApp, Sim } from "@/lib/types";
import { cn } from "@/lib/utils";

// Narrow fixed columns, so app names stay readable in the smallest window too.
const COLS = "grid grid-cols-[minmax(0,1fr)_104px_76px_64px_64px_32px] items-center gap-2";

/** Removes a custom game. The first click only asks, so nobody loses a profile by accident. */
function RemoveGame({ sim }: { sim: Sim }) {
  const [asking, setAsking] = useState(false);
  useEffect(() => {
    if (!asking) return;
    const id = setTimeout(() => setAsking(false), 4000);
    return () => clearTimeout(id);
  }, [asking]);
  const click = () => {
    if (!asking) { setAsking(true); return; }
    setAsking(false);
    call("removeCustomSim", { simId: sim.id }).catch(() => {});
  };
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <Button variant={asking ? "destructive" : "outline"} disabled={sim.isRunning || sim.isTesting} onClick={click}>
          <Trash2 />{asking ? "Really remove?" : "Remove"}
        </Button>
      </TooltipTrigger>
      <TooltipContent>Removes {sim.name} and its profile from ONE. The game stays on your PC.</TooltipContent>
    </Tooltip>
  );
}

export function SimPage({ sim, apps: saved, detected }: { sim: Sim; apps: ProfileApp[]; detected: DetectedApp[] }) {
  // Two quick clicks must not undo one another while ONE is still saving the first.
  const [apps, saveApps] = useSaving(saved);
  const save = (next: ProfileApp[]) => saveApps(next, (list) => call("setProfile", { simId: sim.id, apps: list }));
  const update = (i: number, patch: Partial<ProfileApp>) => save(apps.map((a, j) => (j === i ? { ...a, ...patch } : a)));
  const inProfile = new Set(apps.map((a) => a.exePath.toLowerCase()));

  const status = sim.isRunning ? (
    <Badge variant="success"><span className="size-1.5 rounded-full bg-pulse" />Running</Badge>
  ) : sim.isTesting ? (
    <Badge variant="secondary">Test running</Badge>
  ) : sim.isCustom ? (
    <Badge variant="secondary">Custom game</Badge>
  ) : sim.isInstalled ? (
    <Badge variant="secondary">Installed · {sim.source}</Badge>
  ) : (
    <Badge variant="outline">Not found</Badge>
  );

  return (
    <Page>
      <PageHeader
        leading={<AppIcon name={sim.name} icon={sim.icon} className="size-11 rounded-lg text-sm" />}
        title={sim.name}
        description={<div className="mt-1.5 flex items-center gap-2">{status}
          {!sim.isInstalled && !sim.isCustom && <span>The profile still works once the sim is running.</span>}</div>}
      >
        {(sim.isInstalled || sim.isRunning) && (
          <Button variant="outline" onClick={() => call(sim.isRunning ? "focusSim" : "launchSim", { simId: sim.id })}>
            <Play className="fill-current" />
            {sim.isRunning ? "Show" : "Launch"}
          </Button>
        )}
        <Button variant="outline" disabled={sim.isRunning || apps.length === 0} onClick={() => call("toggleTest", { simId: sim.id })}>
          {sim.isTesting ? <Square /> : <FlaskConical />}
          {sim.isTesting ? "Stop test" : "Test profile"}
        </Button>
        {sim.isCustom && <RemoveGame sim={sim} />}
      </PageHeader>

      <PlayTimeCard playTime={sim.playTime} simName={sim.name} />

      <Card>
        <CardHeader className="flex-row items-start justify-between gap-6 space-y-0 pb-4">
          <div className="space-y-1">
            <CardTitle>Apps on start</CardTitle>
            <CardDescription>
              ONE starts these apps with {sim.name} and closes them again when you quit {sim.name}.
            </CardDescription>
          </div>
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button size="sm"><Plus />Add app</Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end" className="w-72">
              <DropdownMenuLabel>Found on your PC</DropdownMenuLabel>
              {detected.length === 0 && <DropdownMenuItem disabled>No sim racing apps found</DropdownMenuItem>}
              {detected.map((d) => {
                const added = inProfile.has(d.exePath.toLowerCase());
                return (
                  <DropdownMenuItem key={d.catalogId} disabled={added}
                                    onSelect={() => call("addDetected", { simId: sim.id, catalogId: d.catalogId })}>
                    <AppIcon name={d.name} icon={d.icon} className="size-6 text-[9px]" />
                    <div className="min-w-0">
                      <div className="truncate">{d.name}</div>
                      <div className="truncate text-xs text-fog">{added ? "Already in profile" : d.category}</div>
                    </div>
                  </DropdownMenuItem>
                );
              })}
              <DropdownMenuSeparator />
              <DropdownMenuItem onSelect={() => call("addExe", { simId: sim.id })}>
                <FilePlus2 />Choose another app …
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
        </CardHeader>

        {apps.length === 0 ? (
          <div className="flex flex-col items-center gap-2 border-t border-graphite px-6 py-14 text-center">
            <div className="flex size-10 items-center justify-center rounded-lg bg-obsidian shadow-hairline"><Puzzle className="size-[18px] text-fog" /></div>
            <div className="mt-1 font-medium text-paper">No apps yet</div>
            <div className="max-w-sm text-sm text-fog">Add apps that should start together with {sim.name}.</div>
          </div>
        ) : (
          <div className="border-t border-graphite">
            <div className={cn(COLS, "px-5 py-2 text-xs text-ash")}>
              <span>App</span>
              <span className="text-center">Delay</span>
              <span className="text-center">Close after</span>
              <span className="text-center">Enabled</span>
              <span className="text-center">As admin</span>
              <span />
            </div>
            {apps.map((app, i) => (
              <div key={app.exePath} className={cn(COLS, "border-t border-graphite px-5 py-2.5 transition-colors hover:bg-white/[0.02]")}>
                <div className={cn("flex min-w-0 items-center gap-3", !app.enabled && "opacity-50")}>
                  <AppIcon name={app.name} icon={app.icon} />
                  <div className="min-w-0">
                    <div className="truncate text-sm font-medium text-paper">{app.name}</div>
                    <div className="truncate font-mono text-2xs text-ash" title={app.exePath}>{app.exePath}</div>
                  </div>
                </div>
                <div className="flex justify-center">
                  <Stepper value={app.delaySeconds} step={5} onChange={(v) => update(i, { delaySeconds: v })} />
                </div>
                <div className="flex justify-center">
                  <Switch checked={app.closeOnExit} onCheckedChange={(v) => update(i, { closeOnExit: v })} />
                </div>
                <div className="flex justify-center">
                  <Switch checked={app.enabled} onCheckedChange={(v) => update(i, { enabled: v })} />
                </div>
                <div className="flex justify-center">
                  <Tooltip>
                    <TooltipTrigger asChild>
                      <Button variant="ghost" size="icon-sm"
                              className={cn(app.runElevated ? "text-lavender hover:text-lavender" : "text-ash")}
                              onClick={() => call("toggleElevated", { simId: sim.id, exePath: app.exePath })}>
                        {app.runElevated ? <ShieldCheck /> : <Shield />}
                      </Button>
                    </TooltipTrigger>
                    <TooltipContent>
                      {app.runElevated
                        ? "Starts with admin rights without a prompt. Click to turn off."
                        : "Click to start it with admin rights without a prompt each time (you confirm once)."}
                    </TooltipContent>
                  </Tooltip>
                </div>
                <div className="flex justify-end">
                  <Tooltip>
                    <TooltipTrigger asChild>
                      <Button variant="ghost" size="icon-sm" className="text-ash hover:bg-coral/10 hover:text-coral"
                              onClick={() => save(apps.filter((_, j) => j !== i))}>
                        <Trash2 />
                      </Button>
                    </TooltipTrigger>
                    <TooltipContent>Remove from profile</TooltipContent>
                  </Tooltip>
                </div>
              </div>
            ))}
          </div>
        )}
      </Card>
    </Page>
  );
}
