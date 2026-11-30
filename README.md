# SnowDrift

Falling snow for the Windows desktop. Snow settles on the tops of open windows and on the bottom of each monitor. Moving the cursor through a drift knocks it loose, and shaking a window drops its snow.

## Install

- Open the repository's Releases page and download `SnowDrift.exe` from the newest release.
- Double-click it. Nothing else needs installing.
- The first time, Windows shows a blue "Windows protected your PC" box because the file is not digitally signed. Click "More info", then "Run anyway".

A snowflake icon appears in the system tray (the row of small icons by the clock). Right-click it to pause, change the amount of snow, clear settled snow, switch on "Start with Windows", or exit. Hovering over the icon shows the version number.

To update, exit SnowDrift, download the newest `SnowDrift.exe` and replace the old file with it.

## Releases

Every push of code to the `main` branch starts the workflow in `.github/workflows/release.yml`. It compiles the project on a GitHub-hosted Windows machine and posts `SnowDrift.exe` as a new release, numbered 1.0.1, 1.0.2 and so on. It can also be started by hand from the repository's Actions tab.

## Build from source

Needs Windows 10 or 11 and the .NET 10 SDK (the free Microsoft toolkit that compiles C# programs). From this folder, in PowerShell:

```
dotnet run -c Release
```

## Files

- `Program.cs` — start-up, the tray icon and the frame timer
- `Overlay.cs` — the transparent click-through window and all drawing
- `Simulation.cs` — flakes, drifts, the cursor and shake behaviour; tuning values are at the top of the `Simulation` class
- `WindowTracker.cs` — finds open windows and their stacking order
- `Native.cs` — declarations for the Windows functions used
