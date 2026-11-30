# SnowDrift

Falling snow for the Windows desktop. Snow settles on the tops of open windows and on the bottom of each monitor. Moving the cursor through a drift knocks it loose, and shaking a window drops its snow.

## Requirements

- Windows 10 or 11
- .NET 10 SDK (the free Microsoft toolkit that compiles C# programs)

## Build and run

From this folder, in PowerShell:

```
dotnet run -c Release
```

A snowflake icon appears in the system tray (the row of small icons by the clock). Right-click it to pause, change the amount of snow, clear settled snow, or exit.

## Files

- `Program.cs` — start-up, the tray icon and the frame timer
- `Overlay.cs` — the transparent click-through window and all drawing
- `Simulation.cs` — flakes, drifts, the cursor and shake behaviour; tuning values are at the top of the `Simulation` class
- `WindowTracker.cs` — finds open windows and their stacking order
- `Native.cs` — declarations for the Windows functions used

## Status

First draft. The simulation has been run and checked without a screen; the window and drawing code has been compiled against stand-in libraries only and has not yet been run on Windows.
