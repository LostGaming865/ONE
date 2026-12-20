import type { ReactNode } from "react";
import { Bell, Check, Cpu, HardDrive, Power, RefreshCw, ScrollText } from "lucide-react";
import catalog from "@/data/catalog.json";

function Feature({
  index,
  label,
  title,
  children,
  points,
  visual,
  flip = false,
}: {
  index: string;
  label: string;
  title: string;
  children: ReactNode;
  points?: string[];
  visual: ReactNode;
  flip?: boolean;
}) {
  return (
    <div className="reveal grid items-center gap-10 lg:grid-cols-12 lg:gap-14">
      <div className={`lg:col-span-5 ${flip ? "lg:order-2" : ""}`}>
        <p className="eyebrow">
          <span className="text-lime">{index}</span>
          {label}
        </p>
        <h3 className="mt-4 text-[30px] leading-[1.13] tracking-[-0.022em] sm:text-[36px]">{title}</h3>
        <div className="mt-4 text-[16px] leading-relaxed text-fog">{children}</div>
        {points && (
          <ul className="mt-6 space-y-3">
            {points.map((p) => (
              <li key={p} className="flex gap-3 text-[15px] leading-snug text-mist">
                <Check size={16} className="mt-0.5 shrink-0 text-lime" strokeWidth={2.25} />
                {p}
              </li>
            ))}
          </ul>
        )}
      </div>
      <div className={`lg:col-span-7 ${flip ? "lg:order-1" : ""}`}>{visual}</div>
    </div>
  );
}

/** A feature screenshot; `name` is the file in public/shots (feature-<name>.webp, half size as -672). */
function Shot({ name, w, h, alt, fade = false }: { name: string; w: number; h: number; alt: string; fade?: boolean }) {
  // The crops already carry ONE's own card edge and a bit of the dark window around it.
  const mask = "linear-gradient(to bottom, #000 72%, transparent)";
  return (
    <img
      src={`./shots/feature-${name}-672.webp`}
      srcSet={`./shots/feature-${name}-672.webp 672w, ./shots/feature-${name}.webp 1344w`}
      sizes="(min-width: 1200px) 640px, (min-width: 1024px) 54vw, calc(100vw - 40px)"
      width={w}
      height={h}
      alt={alt}
      loading="lazy"
      decoding="async"
      className="block h-auto w-full"
      style={fade ? { maskImage: mask, WebkitMaskImage: mask } : undefined}
    />
  );
}

/** Same rows as the window that opens over the CPU/RAM pill in ONE's title bar. */
const USAGE_APPS: [string, string, string][] = [
  ["SimHub", "1.6 %", "612 MB"],
  ["Garage 61", "0.8 %", "438 MB"],
  ["Crew Chief", "0.6 %", "356 MB"],
  ["Trading Paints", "0.3 %", "141 MB"],
  ["Simagic SimPro Manager", "0.2 %", "96 MB"],
  ["ONE", "0.3 %", "302 MB"],
];

function UsageVisual() {
  return (
    <div className="frame overflow-hidden !p-0">
      <div className="flex gap-0">
        <div className="relative min-w-0 flex-1">
          {/* Title bar: graphite to lime, with the usage pill in the middle. */}
          <div className="relative flex h-10 items-center px-4" style={{ background: "linear-gradient(90deg,#23252a 0%,#e4f222 100%)" }}>
            <span className="hidden text-[12px] font-semibold text-paper min-[400px]:inline">ONE</span>
            <div className="absolute left-1/2 top-1/2 flex h-[24px] -translate-x-1/2 -translate-y-1/2 items-center whitespace-nowrap rounded-full bg-void/90 px-3 text-[11.5px] tabular-nums text-fog">
              CPU<span className="ml-1.5 min-w-[34px] font-semibold text-lime">3.8 %</span>
              <span className="mx-2 h-[11px] w-px bg-[#3e4048]" />
              RAM<span className="ml-1.5 font-semibold text-lime">1.9 GB</span>
              <span className="mx-2 h-[11px] w-px bg-[#3e4048]" />
              6 apps
            </div>
          </div>
          <div className="bg-void px-3 pb-6 pt-3 sm:px-8">
            <div className="tip-in mx-auto max-w-[360px] rounded-lg border border-[#2a2c31] bg-carbon px-3 sm:px-4 pb-3.5 pt-3 text-[12.5px] tabular-nums shadow-[0_16px_40px_rgba(0,0,0,.55)]">
              <div className="grid grid-cols-[1fr_auto_auto] gap-x-3 gap-y-1 sm:gap-x-5">
                <span className="text-fog">Sim racing apps</span>
                <span className="text-right text-fog">CPU</span>
                <span className="text-right text-fog">RAM</span>
                <span className="col-span-3 my-1.5 h-px bg-graphite" />
                {USAGE_APPS.map(([n, c, r]) => (
                  <Row key={n} n={n} c={c} r={r} />
                ))}
                <span className="col-span-3 my-1.5 h-px bg-graphite" />
                <span className="font-semibold text-lime">Total</span>
                <span className="text-right font-semibold text-lime">3.8 %</span>
                <span className="text-right font-semibold text-lime">1.9 GB</span>
                <span className="col-span-3 mt-3 text-fog">Sims (not in the total)</span>
                <span className="col-span-3 my-1.5 h-px bg-graphite" />
                <Row n="iRacing" c="18 %" r="3.4 GB" />
              </div>
              <p className="mt-3 text-[11.5px] leading-snug text-fog">
                CPU = share of the whole processor, RAM = private memory, both like Task Manager. Updated every 2 seconds.
              </p>
            </div>
          </div>
        </div>
        {/* The lime bar on the right of ONE's window: every open sim and app. */}
        <div
          role="img"
          aria-label="ONE's lime side bar with the open sim and apps"
          className="hidden w-[60px] shrink-0 bg-lime bg-no-repeat sm:block"
          style={{ backgroundImage: "url(./shots/crop-rail.webp)", backgroundSize: "100% auto", backgroundPosition: "top" }}
        />
      </div>
    </div>
  );
}

function Row({ n, c, r }: { n: string; c: string; r: string }) {
  return (
    <>
      <span className="min-w-0 break-words text-paper">{n}</span>
      <span className="text-right text-paper">{c}</span>
      <span className="text-right text-paper">{r}</span>
    </>
  );
}

const SMALL: { icon: typeof Power; title: string; text: string }[] = [
  { icon: Power, title: "Waits in the tray", text: "Starts with Windows if you like and stays next to the clock until a sim starts." },
  { icon: RefreshCw, title: "Updates in one click", text: "ONE tells you about a new version and installs it for you. Your settings stay as they are." },
  { icon: Cpu, title: "Light on your PC", text: "It checks running programs every 2 seconds. The animated background stands still while you drive." },
  { icon: HardDrive, title: "Your data stays with you", text: "No account and no tracking. Settings, play time and the log live in a folder on your PC." },
  { icon: Bell, title: "Quiet notifications", text: "A short note when a sim is detected and its apps start. Turn it off if you prefer silence." },
  { icon: ScrollText, title: "A log that explains", text: "See exactly what ONE started and closed, and when, if something ever looks off." },
];

export function Features() {
  return (
    <section id="features" className="page mt-32 sm:mt-40" aria-labelledby="features-title">
      <div className="reveal max-w-[720px]">
        <p className="eyebrow">Features</p>
        <h2 id="features-title" className="mt-4 text-[36px] leading-[1.05] tracking-display sm:text-[48px]">
          Less clicking before the race. More racing.
        </h2>
        <p className="mt-5 text-[17px] leading-relaxed text-fog">
          Overlays, telemetry, liveries, spotter, wheel software: a typical sim racing session needs five apps before the
          first lap. ONE handles all of them so you only start the sim.
        </p>
      </div>

      <div className="mt-20 space-y-28 sm:space-y-36">
        <Feature
          index="01"
          label="Auto start & stop"
          title="Your apps, on cue."
          points={[
            "A start delay per app, so heavy tools don't all start at once",
            "Also closes apps that were already open before the sim (you can turn this off)",
            "Apps that need admin rights start without a permission prompt (after a one-time OK)",
            "Test profile starts the apps without launching the sim",
          ]}
          visual={
            <Shot
              name="profile"
              w={1344}
              h={852}
              alt="Apps on start for iRacing: Garage 61, Trading Paints, SimHub with 5 s delay, Crew Chief with 10 s delay and Simagic SimPro Manager as admin"
            />
          }
        >
          Pick the apps for each sim once. ONE notices when the sim starts, opens your apps in the order you set, and closes
          them again when the sim closes.
        </Feature>

        <Feature
          flip
          index="02"
          label="Detection"
          title="Finds what's already on your PC."
          points={[
            "Installed sims appear in the sidebar on their own",
            "Launch any sim from ONE (Steam sims start through Steam)",
            "Add games ONE doesn't know as your own sims",
          ]}
          visual={
            <Shot
              fade
              name="detected"
              w={1344}
              h={966}
              alt="Detected apps: Garage 61, Trading Paints, SimHub, Crew Chief, Simagic SimPro Manager and more, each with its category, path and where ONE found it"
            />
          }
        >
          ONE looks through Steam, install folders, the Start menu and the Windows app list and recognizes{" "}
          {catalog.sims.length} sims and {catalog.apps.length} sim racing apps. Anything else you add by picking its .exe.
        </Feature>

        <Feature
          index="03"
          label="Downloads"
          title="Every tool, one click away."
          points={[
            "Plug in your wheel or pedals and ONE recommends the right software: Fanatec, Moza, Simucube, Simagic, Logitech, Thrustmaster and more",
            "Buttons open the publisher’s website, ONE never downloads installers",
          ]}
          visual={
            <Shot
              fade
              name="recommended"
              w={1344}
              h={996}
              alt="Downloads page: Simagic SimPro Manager and DC Pedals Calibration recommended for the connected hardware, then overlays like RaceLab, Kapps and iOverlay"
            />
          }
        >
          The Downloads page lists the apps sim racers actually use: overlays, telemetry, setups, spotters and hardware
          software. Each button opens the publisher’s own website, where you download the app yourself. ONE never downloads installers for you.
        </Feature>

        <Feature
          flip
          index="04"
          label="Control"
          title="Always know what's running."
          visual={<UsageVisual />}
        >
          <p>
            A lime bar on the right shows every open sim and app. Click one to bring it to the front, right-click an app to close it,
            or hit Kill all after your race.
          </p>
          <p className="mt-4">
            The title bar shows how much CPU and RAM your sim racing apps use. Hover it to see every app, measured the same way
            as Task Manager.
          </p>
        </Feature>

        <Feature
          index="05"
          label="Play time"
          title="Every hour on track, counted."
          visual={
            <Shot
              name="playtime"
              w={1344}
              h={252}
              alt="Play time for iRacing: 128 h in 342 sessions, 14.6 h in the last two weeks, 23 min average session, playing now 0:42"
            />
          }
        >
          Like Steam, ONE keeps track of how long you play each sim: total hours, the last two weeks, your average session and
          the one running right now.
        </Feature>
      </div>

      <div className="reveal mt-32 border-t border-graphite pt-16 sm:mt-40">
        <h3 className="text-[24px] tracking-[-0.012em]">And the small things that make it pleasant</h3>
        <ul className="mt-10 grid gap-x-12 gap-y-10 sm:grid-cols-2 lg:grid-cols-3">
          {SMALL.map(({ icon: Icon, title, text }) => (
            <li key={title}>
              <Icon size={18} className="text-mist" strokeWidth={1.75} />
              <p className="mt-3 text-[15px] font-medium text-paper">{title}</p>
              <p className="mt-1.5 text-[15px] leading-relaxed text-fog">{text}</p>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}
