<p align="center">
  <img src=".github/images/logo.svg" width="72" height="72" alt="ONE logo">
</p>

<h1 align="center">ONE</h1>

<p align="center"><b>Start your sim. ONE starts the rest.</b><br>
The free sim racing app launcher for Windows 10 and 11.</p>

<p align="center">
  <a href="https://github.com/LostGaming865/ONE/releases/latest/download/ONE-Setup.exe"><b>⬇ Download ONE-Setup.exe</b></a> ·
  <a href="https://github.com/LostGaming865/ONE/releases/latest">Release notes</a>
</p>

<p align="center">
  <img src=".github/images/sim-1280.webp" alt="ONE with iRacing running: its profile starts Garage 61, Trading Paints, SimHub, Crew Chief and Simagic SimPro Manager" width="900">
</p>

The moment iRacing, ACC or Le Mans Ultimate starts, ONE opens Garage 61, SimHub, Trading Paints, Crew Chief and whatever else you race with. When you quit, it closes them again.

## Features

### Your apps, on cue
Pick the apps for each sim once. ONE notices when the sim starts, opens your apps in the order you set, and closes them again when the sim closes.

- A start delay per app, so heavy tools don't all start at once
- Also closes apps that were already open before the sim (you can turn this off)
- Apps that need admin rights start without a permission prompt (after a one-time OK)
- Test profile starts the apps without launching the sim

<img src=".github/images/feature-profile-672.webp" alt="Apps on start for iRacing" width="640">

### Finds what's already on your PC
ONE looks through Steam, install folders, the Start menu and the Windows app list and recognizes 11 sims and 48 sim racing apps. Anything else you add by picking its .exe. Launch any sim from ONE (Steam sims start through Steam).

On **Detected apps** you also choose which apps start with Windows: one switch per app, the same on/off as Task Manager's startup apps, so nothing is deleted.

**Sims:** iRacing, Assetto Corsa Competizione, Assetto Corsa, Le Mans Ultimate, rFactor 2, RaceRoom Racing Experience, Automobilista 2, F1 24, F1 25, Assetto Corsa Rally, Assetto Corsa EVO, and any other game you add yourself.

### Every tool, one click away
The Downloads page lists the apps sim racers actually use. Plug in your wheel or pedals and ONE recommends the right software: Fanatec, Moza, Simucube, Simagic, Logitech, Thrustmaster and more. Each button opens the publisher's own website, where you download the app yourself. ONE never downloads or bundles installers.

<img src=".github/images/feature-recommended-672.webp" alt="Downloads page with software recommended for the connected hardware" width="640">

### Always know what's running
A lime bar on the right shows every open sim and app. Click one to bring it to the front, right-click an app to close it, or hit **Kill all** after your race. The title bar shows how much CPU and RAM your sim racing apps use, measured like Task Manager.

### Every hour on track, counted
Like Steam, ONE tracks how long you play each sim: total hours, the last two weeks, your average session and the current one.

<img src=".github/images/feature-playtime-672.webp" alt="Play time for iRacing" width="640">

### And the small things
- **Waits in the tray:** starts with Windows if you like
- **Updates in one click:** your settings stay as they are
- **Light on your PC:** checks running programs every 2 seconds, the animated background stands still while you drive
- **Your data stays with you:** no account, no tracking
- **A log that explains** what ONE started and closed, and when

## How it works

1. **Install:** run `ONE-Setup.exe`. It installs ONE for your Windows user in a few seconds, without admin rights.
2. **Pick your apps:** open a sim in the sidebar, click **Add app** and choose from the apps ONE found on your PC.
3. **Race:** start your sim like always. ONE starts your apps and closes them when you're done.

<details>
<summary><b>More screenshots</b></summary>

<img src=".github/images/apps-1280.webp" alt="Detected apps page with a Windows autostart switch for every app" width="900">
<img src=".github/images/downloads-1280.webp" alt="Downloads page: every button opens the publisher's website" width="900">
<img src=".github/images/settings-1280.webp" alt="Settings page" width="900">
</details>

## Apps ONE knows

↗ = website or web service, ONE opens it in your browser.

| Category | Apps |
|---|---|
| Overlays & HUDs | RaceLab, Kapps, iOverlay, JRT (Joel Real Timing), Edge Overlays, RacePulse, irDashies, SDK Gaming |
| Telemetry & Coaching | Garage 61, Coach Dave Delta, Track Titan, VRS (Virtual Racing School), Trophi.ai, MoTeC i2 Pro, Sim Racing Telemetry (SRT) |
| Liveries | Trading Paints |
| Dashboards & Hardware | SimHub, iRFFB, Fanatec App, Moza Pit House, Simucube Tuner, Simagic SimPro Manager, Logitech G HUB, Thrustmaster Force Feedback Driver, Heusinkveld SmartControl, Sim-Lab RaceDirector, DC Pedals Calibration (RS), Conspit Link, Cube Controls Software, VNM SimCenter, SimRacingStudio, SimFeedback, OpenKneeboard, OpenXR Toolkit |
| Spotter & Race Engineer | Crew Chief |
| Leagues, Races & Stats | SimGrid ↗, iRacePlan ↗, LFM (Low Fuel Motorsport) ↗ |
| Setup Shops | Coach Dave Academy ↗, Grid and Go ↗, HYMO Auto Installer, GO Setups (GO Fast app), P1Doks, VRS Setups ↗ |
| Sim-Specific Tools | Resize Raccoon, EvoForge, Content Manager, LMU Results Companion |

## FAQ

**Is ONE free?**
Yes. Free to download and use, with no account, no ads and no tracking. It's also open source, so you can read every line.

**My browser or Windows warns about ONE-Setup.exe. Is that normal?**
Yes. ONE isn't code-signed yet. If your browser says the file isn't commonly downloaded, choose **Keep**. If Windows shows “Windows protected your PC”, click **More info**, then **Run anyway**. The setup always comes from this repository's [releases](https://github.com/LostGaming865/ONE/releases).

**What do I need?**
Windows 10 or 11, 64-bit. ONE uses the .NET 8 Desktop Runtime and Microsoft Edge WebView2. If either is missing, the setup downloads it from Microsoft, and Windows may ask you to allow that install.

**Will ONE slow down my sim?**
You won't notice it. ONE looks at the list of running programs every 2 seconds and only measures CPU and RAM while its window is open.

**Does ONE change my game files?**
No. ONE only starts and closes programs, just like you would by hand.

**How do updates work?**
ONE checks for a new version when it starts and every 6 hours. One click installs it, with your settings intact. You can turn the check off in Settings.

**Where are my settings, and how do I uninstall ONE?**
Settings, play time and the log are in `%APPDATA%\ONE`. Uninstall ONE in Windows Settings → Apps.

**Who made ONE?**
An independent sim racer. ONE was built with the help of AI: its code was written together with Claude, an AI assistant by Anthropic, and tested on a real sim racing PC.

**Found a bug or missing an app?**
[Open an issue](https://github.com/LostGaming865/ONE/issues/new/choose). Attaching your log (`%APPDATA%\ONE\one.log`) helps a lot.

## Open source

ONE is open source under the [GNU GPL v3](LICENSE). Every line of code is in this repository, so you can check exactly what ONE does on your PC (start with [BUILDING.md](BUILDING.md), section “What ONE does on your PC”) and build it yourself. Pull requests and new apps for the catalog (`src/One.Core/Data/catalog.json`) are welcome.

## Legal

ONE is free software under the [GNU General Public License v3.0](LICENSE), provided as is, without warranty. App logos in `src/One/Assets/logos` belong to their owners and are not covered by the GPL. [Privacy](PRIVACY.md).

ONE is an independent project and not affiliated with or endorsed by any of the sims, apps or hardware makers named here. All product names, logos and trademarks belong to their respective owners.
