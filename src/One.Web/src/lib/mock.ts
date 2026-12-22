import type { OneState } from "./types";

// Sample data so the UI can be developed and checked in a normal browser.
let state: OneState = {
  version: "dev",
  scanning: false,
  sims: [
    { id: "iracing", name: "iRacing", source: "Install folder", isInstalled: true, isRunning: false, isCustom: false, isTesting: false,
      playTime: { seconds: 448_920, lastTwoWeeksSeconds: 41_400, sessions: 212, lastPlayed: new Date(Date.now() - 26 * 3600_000).toISOString() } },
    { id: "ac", name: "Assetto Corsa", source: "Steam", isInstalled: true, isRunning: true, isCustom: false, isTesting: false,
      playTime: { seconds: 9_000, lastTwoWeeksSeconds: 9_000, sessions: 3, lastPlayed: new Date().toISOString(), playingSince: new Date(Date.now() - 4_020_000).toISOString() } },
    { id: "acc", name: "Assetto Corsa Competizione", source: "", isInstalled: false, isRunning: false, isCustom: false, isTesting: false },
    { id: "lmu", name: "Le Mans Ultimate", source: "", isInstalled: false, isRunning: false, isCustom: false, isTesting: false },
    { id: "ams2", name: "Automobilista 2", source: "", isInstalled: false, isRunning: false, isCustom: false, isTesting: false },
  ],
  running: [
    { key: "garage61", name: "Garage 61" },
    { key: "tradingpaints", name: "Trading Paints" },
    { key: "simagic", name: "Simagic SimPro Manager" },
  ],
  profiles: {
    iracing: [
      { name: "Garage 61", exePath: "C:\\Users\\Racer\\AppData\\Roaming\\garage61-install\\garage61-launcher.exe", arguments: "", delaySeconds: 5, closeOnExit: true, enabled: true, runElevated: false },
      { name: "Trading Paints", exePath: "C:\\Program Files (x86)\\Rhinode LLC\\Trading Paints\\Trading Paints.exe", arguments: "", delaySeconds: 0, closeOnExit: true, enabled: true, runElevated: false },
      { name: "Simagic SimPro Manager", exePath: "C:\\Program Files (x86)\\Simagic\\Daemon\\simdaemon.exe", arguments: "", delaySeconds: 5, closeOnExit: false, enabled: false, runElevated: true },
    ],
  },
  detected: [
    { catalogId: "garage61", name: "Garage 61", category: "Telemetry & Coaching", exePath: "C:\\Users\\Racer\\AppData\\Roaming\\garage61-install\\garage61-launcher.exe", source: "Start menu",
      autostart: { enabled: true, found: true, needsAdmin: false, addedByOne: false, where: ["Run key (this user)"] } },
    { catalogId: "tradingpaints", name: "Trading Paints", category: "Liveries", exePath: "C:\\Program Files (x86)\\Rhinode LLC\\Trading Paints\\Trading Paints.exe", source: "Install folder",
      autostart: { enabled: false, found: true, needsAdmin: true, addedByOne: false, where: ["Run key (all users)"] } },
    { catalogId: "hymo", name: "HYMO Auto Installer", category: "Setup Shops", exePath: "C:\\Users\\Racer\\AppData\\Local\\HYMO Auto Installer\\HYMO_Auto_Installer.exe", source: "Start menu" },
  ],
  downloads: [
    { id: "racelab", name: "RaceLab", category: "Overlays & HUDs", description: "Overlays (relative, standings, delta, track map, inputs) for many sims.", kind: "app", isInstalled: false, buttonText: "Website", url: "https://racelab.app" },
    { id: "garage61", name: "Garage 61", category: "Telemetry & Coaching", description: "Telemetry, compare with faster drivers, share setups with your team.", kind: "app", isInstalled: true, buttonText: "Website", url: "https://garage61.net" },
    { id: "simagic", name: "Simagic SimPro Manager", category: "Dashboards & Hardware", description: "Software for Simagic hardware.", kind: "app", isInstalled: true, buttonText: "Website", url: "https://simagic.com", recommended: "Simagic hardware connected" },
    { id: "simgrid", name: "SimGrid", category: "Leagues, Races & Stats", description: "Organized races and championships.", kind: "web", isInstalled: false, buttonText: "Open", url: "https://www.thesimgrid.com" },
  ],
  settings: { startWithWindows: true, startMinimized: true, showNotifications: true, closeGraceSeconds: 5, closeAlreadyRunning: true, checkForUpdates: true, animatedBackground: true, settingsFolder: "C:\\Users\\Racer\\AppData\\Roaming\\ONE" },
  update: {
    status: "available", current: "1.9.2", available: "1.10.0", progress: 0,
    published: new Date().toISOString(), lastChecked: new Date().toISOString(),
    currentNotes: "## Fixed\r\n- If a release carries an older ONE-Setup.exe than its version, ONE says so.", showWhatsNew: false,
    notes: "## New\r\n- **Updates in the app**: ONE tells you about a new version and installs it.\r\n- Play time per sim\r\n\r\n## Fixed\r\n- RAM numbers now match Task Manager",
  },
  log: [
    { time: "10:31:02", text: "iRacing detected. Starting 2 app(s) …" },
    { time: "10:31:07", text: "Garage 61 started (for iRacing)." },
    { time: "10:28:44", text: "Found 3 sims and 4 sim racing apps." },
  ],
};

// Screenshots (website) can hand in their own sample state before the page loads.
const injected = (globalThis as { __ONE_MOCK_STATE__?: OneState }).__ONE_MOCK_STATE__;
if (injected) state = injected;

export function mockState(): OneState {
  return state;
}

const wait = (ms: number) => new Promise((r) => setTimeout(r, ms));

/** Answers like ONE would (roughly), after a short delay, so the UI can be clicked through in a browser. */
export async function mockCall(method: string, params: Record<string, unknown>, push: (s: OneState) => void): Promise<unknown> {
  const update = (next: Partial<OneState>) => {
    state = { ...state, ...next };
    setTimeout(() => push(state), 30);
  };
  const log = (text: string) => [{ time: new Date().toTimeString().slice(0, 8), text }, ...state.log];
  await wait(40);
  switch (method) {
    case "getState":
      return state;
    case "setProfile":
      update({ profiles: { ...state.profiles, [params.simId as string]: params.apps as OneState["profiles"][string] } });
      break;
    case "setSettings":
      update({ settings: { ...state.settings, ...(params as Partial<OneState["settings"]>) } });
      break;
    case "setAutostart": {
      const on = params.on as boolean;
      update({
        detected: state.detected.map((d) => {
          if (d.catalogId !== params.catalogId) return d;
          const a = d.autostart ?? { enabled: false, found: false, needsAdmin: false, addedByOne: false, where: [] };
          // Like ONE: an app's own entry is switched; without one, ONE adds (and later removes) its own.
          const next = a.found && !a.addedByOne ? { ...a, enabled: on }
            : on ? { enabled: true, found: true, needsAdmin: false, addedByOne: true, where: ["added by ONE"] }
            : { enabled: false, found: false, needsAdmin: false, addedByOne: false, where: [] };
          return { ...d, autostart: next };
        }),
        log: log(`${state.detected.find((d) => d.catalogId === params.catalogId)?.name} ${on ? "now starts" : "no longer starts"} with Windows.`),
      });
      await wait(60); // ONE pushes the new state before it answers
      break;
    }
    case "toggleElevated": {
      const exe = params.exePath as string;
      const profiles = Object.fromEntries(Object.entries(state.profiles).map(([k, list]) =>
        [k, list.map((a) => (a.exePath === exe ? { ...a, runElevated: !a.runElevated } : a))]));
      update({ profiles });
      break;
    }
    case "addDetected": {
      const d = state.detected.find((x) => x.catalogId === params.catalogId);
      const simId = params.simId as string;
      const list = state.profiles[simId] ?? [];
      if (d && !list.some((a) => a.exePath === d.exePath))
        update({ profiles: { ...state.profiles, [simId]: [...list, { catalogId: d.catalogId, name: d.name, exePath: d.exePath, arguments: "", delaySeconds: 0, closeOnExit: true, enabled: true, runElevated: false }] } });
      break;
    }
    case "toggleTest":
      update({ sims: state.sims.map((s) => (s.id === params.simId ? { ...s, isTesting: !s.isTesting } : s)) });
      break;
    case "launchSim":
      update({ sims: state.sims.map((s) => (s.id === params.simId ? { ...s, isRunning: true } : s)), log: log("Launching …") });
      break;
    case "closeApp":
      update({ running: state.running.filter((a) => a.key !== params.key), log: log(`Closing ${params.key} …`) });
      break;
    case "closeAllApps":
      await wait(300);
      update({ running: [], log: log("Kill all") });
      break;
    case "checkUpdate":
      update({ update: { ...state.update!, status: "checking" } });
      await wait(700);
      update({ update: { ...state.update!, status: state.update!.available ? "available" : "uptodate", lastChecked: new Date().toISOString() } });
      break;
    case "dismissWhatsNew":
      update({ update: { ...state.update!, showWhatsNew: false } });
      break;
    case "installUpdate":
      for (let p = 0; p <= 100; p += 10) {
        update({ update: { ...state.update!, status: "downloading", progress: p } });
        await wait(120);
      }
      update({ update: { ...state.update!, status: "installing", progress: 100 } });
      break;
    case "rescan":
      update({ scanning: true });
      await wait(400);
      update({ scanning: false, log: log("Found sims and apps.") });
      break;
    case "addCustomSim":
      update({ sims: [...state.sims, { id: "custom-1", name: "MyRacer", source: "", isInstalled: true, isRunning: false, isCustom: true, isTesting: false }] });
      break;
    case "removeCustomSim":
      update({ sims: state.sims.filter((s) => s.id !== params.simId), log: log("Game removed from ONE.") });
      break;
    case "openDownload":
      update({ log: log(`Opening the download page of ${state.downloads.find((d) => d.id === params.id)?.name}`) });
      break;
  }
  return null;
}
