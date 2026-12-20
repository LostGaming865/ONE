import { useEffect, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { ArrowUpCircle, ExternalLink, Loader2, PartyPopper, RefreshCw, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { call } from "@/lib/bridge";
import type { UpdateState } from "@/lib/types";
import { cn } from "@/lib/utils";

const busy = (u: UpdateState) => u.status === "downloading" || u.status === "installing";

function ProgressBar({ value }: { value: number }) {
  return (
    <div className="h-1 overflow-hidden rounded-full bg-graphite">
      <div className="h-full rounded-full bg-lime transition-[width] duration-300 ease-out" style={{ width: `${Math.max(3, value)}%` }} />
    </div>
  );
}

function progressText(u: UpdateState) {
  return u.status === "installing" ? "Installing … ONE restarts by itself." : `Downloading … ${u.progress} %`;
}

/** Sidebar card: shows up when a newer ONE is out. "Later" hides it until the next version. */
export function UpdateCard({ update }: { update?: UpdateState }) {
  const [hidden, setHidden] = useState<string | null>(null);
  const [open, setOpen] = useState(false);
  if (!update?.available || !(update.status === "available" || busy(update))) return null;
  if (hidden === update.available && !busy(update)) return null;

  return (
    <div className="mx-3 mb-0 mt-3 animate-in rounded-xl bg-carbon p-3.5 shadow-hairline ring-1 ring-lime/40">
      <div className="flex items-center gap-2 text-sm font-medium text-paper">
        <ArrowUpCircle className="size-4 text-lime" />Update available
      </div>
      <div className="mt-0.5 text-xs text-fog">
        ONE <span className="font-mono text-mist">{update.available}</span> is ready.{" "}
        <button className="text-mist underline underline-offset-2 hover:text-paper" onClick={() => setOpen(true)}>What's new</button>
      </div>
      {open && (
        <WhatsNewDialog title={`What's new in ${update.available}`} notes={update.notes} published={update.published}
                        onClose={() => setOpen(false)}>
          <Button variant="ghost" onClick={() => setOpen(false)}>Later</Button>
          <Button onClick={() => { setOpen(false); call("installUpdate"); }}><ArrowUpCircle />Update now</Button>
        </WhatsNewDialog>
      )}
      {busy(update) ? (
        <div className="mt-3 space-y-1.5">
          <ProgressBar value={update.status === "installing" ? 100 : update.progress} />
          <div className="text-2xs text-fog">{progressText(update)}</div>
        </div>
      ) : (
        <div className="mt-3 flex gap-2">
          <Button size="sm" className="flex-1" onClick={() => call("installUpdate")}>Update now</Button>
          <Button size="sm" variant="ghost" onClick={() => setHidden(update.available ?? null)}>Later</Button>
        </div>
      )}
      {update.error && !busy(update) && <div className="mt-2 text-2xs text-coral">{update.error}</div>}
    </div>
  );
}

function when(iso?: string | null) {
  if (!iso) return "";
  const d = new Date(iso);
  const today = new Date().toDateString() === d.toDateString();
  return today
    ? d.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", hourCycle: "h23" })
    : d.toLocaleDateString("en-US", { month: "short", day: "numeric" });
}

/** GitHub release notes (Markdown) as plain lines: headings bold, list items with a dot. */
function Notes({ text }: { text: string }) {
  const lines = text.split(/\r?\n/).map((l) => l.trimEnd()).filter((l, i, all) => l || (i > 0 && all[i - 1]));
  return (
    <div className="space-y-1 text-sm text-mist">
      {lines.map((line, i) => {
        const heading = /^#{1,6}\s+(.*)/.exec(line);
        const item = /^\s*[-*]\s+(.*)/.exec(line);
        const clean = (t: string) => t.replace(/\*\*(.+?)\*\*/g, "$1").replace(/`(.+?)`/g, "$1");
        if (heading) return <div key={i} className="pt-1 font-medium text-paper">{clean(heading[1])}</div>;
        if (item) return <div key={i} className="flex gap-2"><span className="text-lime">•</span><span>{clean(item[1])}</span></div>;
        return line ? <div key={i}>{clean(line)}</div> : <div key={i} className="h-1" />;
      })}
    </div>
  );
}

/** Centered window with release notes. Esc or a click next to it closes it. */
export function WhatsNewDialog({ title, notes, published, icon, onClose, children }: {
  title: string; notes?: string | null; published?: string | null; icon?: ReactNode; onClose: () => void; children?: ReactNode;
}) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && onClose();
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);
  // Rendered into <body>: inside an animated (transformed) card, "fixed" would stay inside that card.
  return createPortal(
    <div className="fixed inset-0 z-50 flex animate-fade items-center justify-center bg-black/60 p-6 backdrop-blur-[2px]" onMouseDown={onClose}>
      <div role="dialog" aria-label={title} onMouseDown={(e) => e.stopPropagation()}
           className="flex max-h-[80vh] w-full max-w-md animate-in flex-col rounded-xl bg-carbon shadow-hairline ring-1 ring-white/[0.06]">
        <div className="flex items-start gap-3 px-5 pb-3 pt-5">
          <div className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-lime text-void">{icon ?? <ArrowUpCircle className="size-[18px]" />}</div>
          <div className="min-w-0 flex-1">
            <div className="text-base font-medium text-paper">{title}</div>
            {published && <div className="text-xs text-ash">Released {when(published)}</div>}
          </div>
          <Button variant="ghost" size="icon-sm" className="-mr-1 -mt-1 text-fog" onClick={onClose} aria-label="Close"><X /></Button>
        </div>
        <div className="min-h-0 flex-1 overflow-y-auto border-t border-graphite px-5 py-4">
          {notes ? <Notes text={notes} /> : <div className="text-sm text-fog">No notes for this version.</div>}
        </div>
        <div className="flex justify-between gap-2 border-t border-graphite px-5 py-3">
          <button className="flex items-center gap-1 text-xs text-mist hover:text-paper" onClick={() => call("openUpdatePage")}>
            Release page<ExternalLink className="size-3" />
          </button>
          <div className="flex gap-2">{children ?? <Button onClick={onClose}>Got it</Button>}</div>
        </div>
      </div>
    </div>,
    document.body,
  );
}

/** Shown once when ONE starts after an update: what the new version brought. */
export function AfterUpdate({ update }: { update?: UpdateState }) {
  if (!update?.showWhatsNew || update.currentNotes == null) return null;
  return (
    <WhatsNewDialog title={`ONE ${update.current} is installed`} notes={update.currentNotes}
                    icon={<PartyPopper className="size-[18px]" />} onClose={() => call("dismissWhatsNew")} />
  );
}

/** "Version" row of the Settings page, with the release notes when a newer ONE is out. */
export function UpdateSettings({ update }: { update?: UpdateState }) {
  const u = update ?? { status: "idle", current: "?", progress: 0 } as UpdateState;
  const [notesOpen, setNotesOpen] = useState(false);
  const status =
    u.status === "checking" ? "Checking for updates …"
    : u.status === "uptodate" ? `Up to date · checked ${when(u.lastChecked)}`
    : u.status === "available" ? `ONE ${u.available} is available`
    : busy(u) ? progressText(u)
    : u.status === "failed" ? "Could not check for updates"
    : "Not checked yet";

  return (
    <>
      <div className="flex items-center justify-between gap-6 px-5 py-3.5">
        <div className="min-w-0 space-y-0.5">
          <div className="text-sm font-medium text-paper">ONE <span className="font-mono">{u.current}</span></div>
          <div className={cn("text-sm", u.status === "available" ? "text-lime" : "text-fog")}>
            {status}
            {u.currentNotes != null && u.status !== "available" && !busy(u) && <>
              {" · "}
              <button className="text-mist underline underline-offset-2 hover:text-paper" onClick={() => setNotesOpen(true)}>What's new in {u.current}</button>
            </>}
          </div>
          {notesOpen && <WhatsNewDialog title={`What's new in ${u.current}`} notes={u.currentNotes} onClose={() => setNotesOpen(false)} />}
        </div>
        {u.status === "available" ? (
          <Button onClick={() => call("installUpdate")}><ArrowUpCircle />Update to {u.available}</Button>
        ) : (
          <Button variant="outline" disabled={u.status === "checking" || busy(u)} onClick={() => call("checkUpdate")}>
            {u.status === "checking" ? <Loader2 className="animate-spin" /> : <RefreshCw />}Check now
          </Button>
        )}
      </div>
      {busy(u) && <div className="px-5 pb-4"><ProgressBar value={u.status === "installing" ? 100 : u.progress} /></div>}
      {u.error && !busy(u) && <div className="px-5 pb-3.5 text-sm text-coral">{u.error}</div>}
      {u.available && (u.status === "available" || busy(u)) && (
        <div className="border-t border-graphite px-5 py-4">
          <div className="mb-2 flex items-center justify-between gap-4">
            <div className="text-xs text-ash">What's new in {u.available}{u.published ? ` · ${when(u.published)}` : ""}</div>
            <button className="flex items-center gap-1 text-xs text-mist hover:text-paper" onClick={() => call("openUpdatePage")}>
              Release page<ExternalLink className="size-3" />
            </button>
          </div>
          {u.notes ? <Notes text={u.notes} /> : <div className="text-sm text-fog">No notes for this version.</div>}
        </div>
      )}
    </>
  );
}
