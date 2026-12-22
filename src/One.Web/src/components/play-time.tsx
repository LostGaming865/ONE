import { useEffect, useState } from "react";
import { Card } from "@/components/ui/card";
import type { PlayTime } from "@/lib/types";
import { cn } from "@/lib/utils";

/** "42 min", "12.4 h", "128 h", like Steam's library. */
export function formatHours(seconds: number): string {
  if (seconds < 60) return seconds > 0 ? "< 1 min" : "0 h";
  if (seconds < 3600) return `${Math.floor(seconds / 60)} min`;
  const h = seconds / 3600;
  return h >= 100 ? `${Math.round(h)} h` : `${(Math.floor(h * 10) / 10).toFixed(1)} h`;
}

/** "1:07" for a running session (hours:minutes). */
function formatClock(seconds: number): string {
  const m = Math.floor(seconds / 60);
  return `${Math.floor(m / 60)}:${String(m % 60).padStart(2, "0")}`;
}

/** ["Today", "19:42"], ["Yesterday", "21:05"] or ["Dec 12", "19:42"]. */
function formatLastPlayed(iso: string, now: Date): [string, string] {
  const d = new Date(iso);
  const day = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
  const diff = Math.round((day(now) - day(d)) / 86_400_000);
  const time = d.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
  if (diff === 0) return ["Today", time];
  if (diff === 1) return ["Yesterday", time];
  return [d.toLocaleDateString("en-US", {
    month: "short", day: "numeric", ...(d.getFullYear() !== now.getFullYear() ? { year: "numeric" } : {}),
  }), time];
}

/** Re-renders every 15 s while a session runs, so its clock moves. */
function useNow(active: boolean): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    setNow(new Date());
    if (!active) return;
    const id = setInterval(() => setNow(new Date()), 15_000);
    return () => clearInterval(id);
  }, [active]);
  return now;
}

function Stat({ label, value, sub, accent }: { label: string; value: string; sub?: string; accent?: boolean }) {
  return (
    <div className="min-w-0 px-5 py-4">
      <div className="text-xs text-ash">{label}</div>
      <div className={cn("mt-1 truncate text-xl font-medium tabular-nums tracking-[-0.012em]", accent ? "text-lime" : "text-paper")}>{value}</div>
      {sub && <div className="mt-0.5 truncate text-xs text-fog">{sub}</div>}
    </div>
  );
}

/**
 * The running session's play time, counted like ONE counts it: the time ONE has counted, plus the
 * few seconds since then. A longer gap (the PC slept) is not added, like in ONE's statistics.
 */
function sessionSeconds(p: PlayTime, now: Date) {
  if (p.sessionSeconds === undefined || !p.sessionCheckpoint) // older ONE: time since the start
    return Math.max(0, (now.getTime() - new Date(p.playingSince!).getTime()) / 1000);
  const since = (now.getTime() - new Date(p.sessionCheckpoint).getTime()) / 1000;
  return p.sessionSeconds + (since > 0 && since <= 120 ? since : 0);
}

export function PlayTimeCard({ playTime, simName }: { playTime?: PlayTime; simName: string }) {
  const p = playTime ?? { seconds: 0, lastTwoWeeksSeconds: 0, sessions: 0 };
  const playing = !!p.playingSince;
  const now = useNow(playing);
  const session = playing ? sessionSeconds(p, now) : 0;

  return (
    <Card className="grid grid-cols-2 divide-graphite md:grid-cols-4 md:divide-x [&>*:nth-child(n+3)]:border-t [&>*:nth-child(n+3)]:border-graphite md:[&>*:nth-child(n+3)]:border-t-0">
      <Stat label="Play time" value={formatHours(p.seconds)}
            sub={p.sessions > 0 ? `${p.sessions} session${p.sessions === 1 ? "" : "s"}` : `Counted while ${simName} runs`} />
      <Stat label="Last two weeks" value={formatHours(p.lastTwoWeeksSeconds)} />
      <Stat label="Average session" value={p.sessions > 0 ? formatHours(p.seconds / p.sessions) : "–"} />
      {playing ? (
        <Stat label="Playing now" value={formatClock(session)} sub="This session" accent />
      ) : (
        <Stat label="Last played" {...(p.lastPlayed
          ? (([value, sub]) => ({ value, sub }))(formatLastPlayed(p.lastPlayed, now))
          : { value: "Never" })} />
      )}
    </Card>
  );
}
