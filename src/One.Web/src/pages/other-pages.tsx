import { useEffect, useState } from "react";
import { Check, ExternalLink, FolderOpen, Search, Sparkles } from "lucide-react";
import { AppIcon } from "@/components/app-icon";
import { Page, PageHeader } from "@/components/page";
import { Stepper } from "@/components/stepper";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Switch } from "@/components/ui/switch";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { call } from "@/lib/bridge";
import { useSaving } from "@/lib/use-saving";
import { UpdateSettings } from "@/components/update";
import type { AppSettings, AutostartState, DetectedApp, DownloadApp, LogLine, UpdateState } from "@/lib/types";

export function AppsPage({ detected }: { detected: DetectedApp[] }) {
  // Autostart can change outside ONE (Task Manager, the app's own settings): read it again when the page opens.
  useEffect(() => { call("refreshAutostart").catch(() => {}); }, []);
  return (
    <Page>
      <PageHeader title="Detected apps"
                  description="ONE found these sim racing apps on your PC. Add them to any sim with “Add app”, and choose which ones start with Windows." />
      <Card>
        {detected.length === 0 && <div className="px-5 py-14 text-center text-sm text-fog">No sim racing apps found yet.</div>}
        {detected.length > 0 && (
          <div className="flex items-center gap-3 px-5 py-2 text-xs text-ash">
            <span className="flex-1">App</span>
            <span className="w-[54px] text-center leading-tight">Windows<br />autostart</span>
            <span className="w-7" />
          </div>
        )}
        {detected.map((d) => <DetectedRow key={d.catalogId} d={d} />)}
      </Card>
    </Page>
  );
}

function autostartHint(a: AutostartState | null | undefined, name: string) {
  const where = a?.where.length ? ` (${a.where.join(", ")})` : "";
  const admin = a?.needsAdmin ? " Changing it asks for admin rights once." : "";
  if (!a?.found) return `${name} doesn't start with Windows. Turn it on and ONE adds it to your Windows autostart.`;
  if (a.addedByOne) return a.enabled
    ? `${name} starts with Windows (added by ONE). Turn it off and ONE removes it again.`
    : `ONE's autostart entry for ${name} is turned off in Task Manager. Turn it on to allow it again.`;
  return a.enabled
    ? `${name} starts with Windows${where}. Turning it off works like Task Manager: nothing is deleted.${admin}`
    : `${name}'s autostart is turned off${where}. Turn it on to allow it again.${admin}`;
}

function DetectedRow({ d }: { d: DetectedApp }) {
  // While ONE switches it (maybe behind an admin prompt), show the new position; afterwards ONE's answer counts,
  // so a "No" in the admin prompt flips the switch back.
  const [busy, setBusy] = useState<boolean | null>(null);
  const on = busy ?? d.autostart?.enabled ?? false;
  const toggle = (next: boolean) => {
    setBusy(next);
    call("setAutostart", { catalogId: d.catalogId, on: next }).catch(() => {}).finally(() => setBusy(null));
  };
  return (
    <div className="flex items-center gap-3 border-t border-graphite px-5 py-2.5">
      <AppIcon name={d.name} icon={d.icon} />
      <div className="min-w-0 flex-1">
        <div className="flex items-center gap-2 text-sm font-medium text-paper">{d.name}<Badge variant="secondary">{d.category}</Badge></div>
        <div className="truncate font-mono text-2xs text-ash" title={d.exePath}>{d.exePath} · {d.source}</div>
      </div>
      <Tooltip>
        <TooltipTrigger asChild>
          <span className="inline-flex">
            <Switch checked={on} disabled={busy !== null} aria-label={`Start ${d.name} with Windows`} onCheckedChange={toggle} />
          </span>
        </TooltipTrigger>
        <TooltipContent className="max-w-xs">{autostartHint(d.autostart, d.name)}</TooltipContent>
      </Tooltip>
      <Tooltip>
        <TooltipTrigger asChild>
          <Button variant="ghost" size="icon-sm" className="text-fog" onClick={() => call("showInFolder", { path: d.exePath })}>
            <FolderOpen />
          </Button>
        </TooltipTrigger>
        <TooltipContent>Show in Explorer</TooltipContent>
      </Tooltip>
    </div>
  );
}

function hostOf(url: string) {
  try { return new URL(url).hostname.replace(/^www\./, ""); } catch { return url; }
}

function DownloadRow({ d, first }: { d: DownloadApp; first: boolean }) {
  return (
    <div className={`flex items-center gap-3 px-5 py-2.5 ${first ? "" : "border-t border-graphite"}`}>
      <AppIcon name={d.name} icon={d.icon} />
      <div className="min-w-0 flex-1">
        <div className="text-sm font-medium text-paper">{d.name}</div>
        <div className="text-xs text-fog">{d.recommended ?? d.description}</div>
      </div>
      {d.isInstalled && <Badge variant="success"><Check />Installed</Badge>}
      <Tooltip>
        <TooltipTrigger asChild>
          <Button size="sm" onClick={() => call("openDownload", { id: d.id })}>
            {d.buttonText === "Search" ? <Search /> : <ExternalLink />}
            {d.buttonText}
          </Button>
        </TooltipTrigger>
        <TooltipContent>{d.buttonText === "Search" ? "Search the web for it" : `Opens ${hostOf(d.url)} in your browser`}</TooltipContent>
      </Tooltip>
    </div>
  );
}

export function DownloadsPage({ downloads }: { downloads: DownloadApp[] }) {
  // Apps for the wheel and pedals plugged into this PC come first, the rest by category.
  const recommended = downloads.filter((d) => d.recommended);
  const groups = new Map<string, DownloadApp[]>();
  downloads.filter((d) => !d.recommended)
           .forEach((d) => groups.set(d.category, [...(groups.get(d.category) ?? []), d]));
  return (
    <Page>
      <PageHeader title="Downloads" description="Each button opens the publisher’s own website in your browser. You download and install the app there. ONE never downloads anything for you." />
      {recommended.length > 0 && (
        <section className="space-y-2">
          <h2 className="flex items-center gap-1.5 px-1 text-xs font-medium text-lime">
            <Sparkles className="size-3.5" />Recommended based on your hardware
          </h2>
          <Card>
            {recommended.map((d, i) => <DownloadRow key={d.id} d={d} first={i === 0} />)}
          </Card>
        </section>
      )}
      {[...groups].map(([category, items]) => (
        <section key={category} className="space-y-2">
          <h2 className="px-1 text-xs text-fog">{category}</h2>
          <Card>
            {items.map((d, i) => <DownloadRow key={d.id} d={d} first={i === 0} />)}
          </Card>
        </section>
      ))}
    </Page>
  );
}

function SettingRow({ title, description, children, first }: { title: string; description: string; children: React.ReactNode; first?: boolean }) {
  return (
    <div className={`flex items-center justify-between gap-6 px-5 py-3.5 ${first ? "" : "border-t border-graphite"}`}>
      <div className="space-y-0.5">
        <div className="text-sm font-medium text-paper">{title}</div>
        <div className="text-sm text-fog">{description}</div>
      </div>
      {children}
    </div>
  );
}

export function SettingsPage({ settings: saved, update }: { settings: AppSettings; update?: UpdateState }) {
  // Quick clicks (e.g. on the timeout stepper) build on each other while ONE saves them.
  const [settings, save] = useSaving(saved);
  const set = (patch: Partial<AppSettings>) => save({ ...settings, ...patch }, () => call("setSettings", patch));
  return (
    <Page>
      <PageHeader title="Settings" />
      <Card className="max-w-2xl">
        <SettingRow first title="Start with Windows" description="ONE runs quietly in the notification area next to the clock.">
          <Switch checked={settings.startWithWindows} onCheckedChange={(v) => set({ startWithWindows: v })} />
        </SettingRow>
        <SettingRow title="Start minimized" description="When ONE starts with Windows, only its icon appears in the notification area.">
          <Switch checked={settings.startMinimized} onCheckedChange={(v) => set({ startMinimized: v })} />
        </SettingRow>
        <SettingRow title="Notifications" description="Show a short notification when a sim is detected and its apps start.">
          <Switch checked={settings.showNotifications} onCheckedChange={(v) => set({ showNotifications: v })} />
        </SettingRow>
        <SettingRow title="Also close apps that were already open" description="If an app from the profile is already running when the sim starts, ONE still closes it when you quit the sim.">
          <Switch checked={settings.closeAlreadyRunning} onCheckedChange={(v) => set({ closeAlreadyRunning: v })} />
        </SettingRow>
        <SettingRow title="Animated background" description="Flowing lines behind the pages. They stop moving while a sim is running.">
          <Switch checked={settings.animatedBackground} onCheckedChange={(v) => set({ animatedBackground: v })} />
        </SettingRow>
        <SettingRow title="Close timeout" description="How long an app gets to quit on its own before ONE closes it.">
          <Stepper value={settings.closeGraceSeconds} min={1} max={60} onChange={(v) => set({ closeGraceSeconds: v })} />
        </SettingRow>
      </Card>
      <div className="max-w-2xl space-y-2">
        <div className="px-1 text-xs text-ash">Updates</div>
        <Card>
          <UpdateSettings update={update} />
          <SettingRow title="Check for updates automatically" description="When ONE starts and every 6 hours. You decide when to install them.">
            <Switch checked={settings.checkForUpdates} onCheckedChange={(v) => set({ checkForUpdates: v })} />
          </SettingRow>
        </Card>
      </div>
      <p className="max-w-2xl px-1 text-xs text-fog">
        Settings and log are stored in <span className="font-mono text-ash">{settings.settingsFolder}</span>.{" "}
        <button className="text-mist underline underline-offset-2 hover:text-paper" onClick={() => call("openSettingsFolder")}>Open folder</button>
      </p>
    </Page>
  );
}

export function LogPage({ log }: { log: LogLine[] }) {
  return (
    <Page>
      <PageHeader title="Log" description="What ONE recently detected, started and closed." />
      <Card className="overflow-hidden">
        {log.length === 0 && <div className="px-5 py-14 text-center text-sm text-fog">No entries yet.</div>}
        <div className="divide-y divide-graphite font-mono text-xs">
          {log.map((l, i) => (
            <div key={i} className="flex gap-4 px-5 py-2">
              <span className="shrink-0 tabular-nums text-ash">{l.time}</span>
              <span className="select-text break-words text-mist">{l.text}</span>
            </div>
          ))}
        </div>
      </Card>
    </Page>
  );
}
