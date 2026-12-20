// Mirrors the state ONE's C# side sends (see src/One/Bridge.cs). Keep both in step.

export interface Sim {
  id: string;
  name: string;
  source: string;
  isInstalled: boolean;
  isRunning: boolean;
  isCustom: boolean;
  isTesting: boolean;
  exePath?: string | null;
  icon?: string | null;
  /** Steam-like play time, counted by ONE while the sim runs. */
  playTime?: PlayTime;
}

export interface PlayTime {
  seconds: number;
  lastTwoWeeksSeconds: number;
  sessions: number;
  /** ISO time, null if never played since ONE counts. */
  lastPlayed?: string | null;
  /** ISO time the current session started, null when the sim isn't running. */
  playingSince?: string | null;
  /** Play time of the running session up to sessionCheckpoint (time the PC slept is not counted). */
  sessionSeconds?: number;
  /** ISO time ONE last counted the running session. */
  sessionCheckpoint?: string | null;
}

export interface ProfileApp {
  catalogId?: string | null;
  name: string;
  exePath: string;
  arguments: string;
  delaySeconds: number;
  closeOnExit: boolean;
  enabled: boolean;
  runElevated: boolean;
  icon?: string | null;
}

/** The app's "start with Windows" entries (Run keys, Startup folders), as Task Manager's Startup apps tab shows them. */
export interface AutostartState {
  enabled: boolean;
  /** The app has an autostart entry at all (on or off). */
  found: boolean;
  /** One of its entries is for all users: changing it asks for admin rights once. */
  needsAdmin: boolean;
  /** The only entry is the one ONE added. */
  addedByOne: boolean;
  /** Where the entries are, e.g. "Run key (this user)". */
  where: string[];
}

export interface DetectedApp {
  catalogId: string;
  name: string;
  category: string;
  exePath: string;
  source: string;
  icon?: string | null;
  autostart?: AutostartState | null;
}

export interface DownloadApp {
  id: string;
  name: string;
  category: string;
  description: string;
  kind: "app" | "web" | "mod";
  isInstalled: boolean;
  /** "Website", "Open" (web services) or "Search" (no page known). */
  buttonText: string;
  /** The page the button opens: the publisher's download page or website. */
  url: string;
  /** Why it fits this PC, e.g. "Fanatec hardware connected". */
  recommended?: string | null;
  icon?: string | null;
}

export interface AppSettings {
  startWithWindows: boolean;
  startMinimized: boolean;
  showNotifications: boolean;
  closeGraceSeconds: number;
  closeAlreadyRunning: boolean;
  checkForUpdates: boolean;
  /** Threads (React Bits) behind the pages. */
  animatedBackground: boolean;
  settingsFolder: string;
}

/** A newer ONE on GitHub Releases, see App.CheckForUpdateAsync. */
export interface UpdateState {
  status: "idle" | "checking" | "uptodate" | "available" | "downloading" | "installing" | "failed";
  current: string;
  available?: string | null;
  notes?: string | null;
  published?: string | null;
  /** 0–100 while downloading. */
  progress: number;
  error?: string | null;
  lastChecked?: string | null;
  /** Release notes of the version that runs now ("" if the release has none, null until loaded). */
  currentNotes?: string | null;
  /** ONE was just updated: show what's new once. */
  showWhatsNew?: boolean;
}

export interface LogLine {
  time: string;
  text: string;
}

/** A sim racing app that is open right now. */
export interface RunningApp {
  key: string;
  name: string;
  icon?: string | null;
}

export interface OneState {
  version: string;
  scanning: boolean;
  sims: Sim[];
  profiles: Record<string, ProfileApp[]>;
  running: RunningApp[];
  detected: DetectedApp[];
  downloads: DownloadApp[];
  settings: AppSettings;
  update?: UpdateState;
  log: LogLine[];
}
