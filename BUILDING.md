# Building ONE from source

Everything in this repository is the full source of ONE. The setup on the [releases page](https://github.com/LostGaming865/ONE/releases) is built from it.

## What you need

- Windows 10 or 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js 20+](https://nodejs.org/) (for the web UI)
- Optional, for the setup: [NSIS 3](https://nsis.sourceforge.io/)

## Build and run

```
dotnet build
dotnet test
dotnet run --project src/One
```

The first build runs `npm ci && npm run build` in `src/One.Web` and embeds the UI into ONE.exe.
To see the UI in a browser with sample data: `cd src/One.Web && npm ci && npm run dev`.

## Build the setup

```
dotnet publish src/One -c Release -o publish
cd installer
makensis -DVERSION=1.13.0 ONE.nsi
```

This writes `publish/ONE-Setup.exe`. Use the version from `src/One/One.csproj`.

## Project layout

| Folder | What's in it |
|---|---|
| `src/One.Core` | Logic without UI: app catalog (`Data/catalog.json`), detection (Steam, Windows app list, shortcuts), sim watcher, starting and closing apps, play time, updates, settings |
| `src/One` | Windows app: WebView2 window, bridge to the UI, tray icon, Windows APIs (registry, processes, USB devices, autostart, admin tasks) |
| `src/One.Web` | UI: React, Tailwind CSS, shadcn/ui |
| `tests/One.Core.Tests` | xUnit tests |
| `installer` | NSIS setup script |
| `website` | Source of https://lostgaming865.github.io/ONE/ |

## What ONE does on your PC

- Reads: running processes, Steam library folders, the Windows app list (registry), Start menu and desktop shortcuts, the Windows autostart entries (Run keys, Startup folders, Task Manager's on/off), connected USB devices (for hardware recommendations).
- Writes: only `%APPDATA%\ONE` (settings, play time, log) and `%LOCALAPPDATA%\ONE` (logo cache, updates). With "Start with Windows" a value in `HKCU\...\Run`. With "As admin" for an app, scheduled tasks under `\ONE\` (created after one UAC prompt). With the "Windows autostart" switch on Detected apps: Task Manager's on/off for the app's own autostart entry (`Explorer\StartupApproved`, one UAC prompt for entries of all users), or a value `<app> (ONE)` in `HKCU\...\Run` if the app has none.
- Network: GitHub API for updates, app websites / Steam store / Google favicon service for logos, nothing else: the buttons on Downloads only open the publisher's website in your browser, ONE never downloads installers. No telemetry.

Search the code for `HttpClient` and `Process.Start` to check this yourself.
