# SnowDrift

Falling snow for the Windows desktop. Snow settles on the tops of open windows and on the bottom of each monitor. Moving the cursor through a drift knocks it loose, and shaking a window drops its snow. Dragging a window sideways slides it out from under its drift, and the falling snow settles on any window underneath. When the snow along the bottom of a monitor gets deep enough, a small snowplow drives across and clears it. When the drift on top of a window gets deep enough, a penguin pops up, breaks into a run, dives onto its belly and slides along it, pushing the snow off the end, then finishes one of two ways, picked at random: it throws its flippers wide and topples backwards out of sight, or it leaps, somersaults and dives head first into the snow. A penguin only visits a window that has a clear stretch of top edge at least 560 pixels long (at 100% scaling), and it keeps to that stretch.

## Install

- Open the repository's Releases page and download `SnowDrift.exe` from the newest release.
- Double-click it. Nothing else needs installing.
- The first time, Windows shows a blue "Windows protected your PC" box because the file is not digitally signed. Click "More info", then "Run anyway".

A snowflake icon appears in the system tray (the row of small icons by the clock). Click it to pause, change the amount of snow, send the snowplow, send the penguins, freeze the screen, clear settled snow, switch on "Start with Windows", open the settings window, check for updates, or exit. The version number is shown at the top of the menu and when hovering over the icon.

Keep `SnowDrift.exe` somewhere ordinary such as Documents, Desktop or Downloads, not inside Program Files, so that it can update itself.

## Freeze the screen

"Freeze the screen" in the tray menu frosts every monitor over completely, creeping in from the edges, like a frozen windscreen. The pointer turns into an ice scraper. Hold the left mouse button down and drag to scrape the frost off; shavings of ice tumble down and pile up along the bottom of the screen. Turn the mouse wheel, or press the up and down arrow keys, to make the scraper bigger or smaller; the size is remembered. A reminder at the bottom of the screen reads "Press esc to exit", and pressing Esc clears the frost.

While the screen is frozen the frost takes the mouse, so nothing underneath can be clicked, including the taskbar and the tray menu. Esc is the way out. The screen cannot be frozen while the snow is paused.

The frost can also work like a screensaver. With "Frost the screen over when the computer is left idle" ticked in Settings, frost starts to creep slowly over the screen once nobody has touched the keyboard or mouse for as long as you pick from the list beside it: 1, 2, 5, 10, 15 or 30 minutes. Touching anything while it is still creeping melts it at once. Once it has covered the screen, which takes about 45 seconds, it stays until it is scraped off or cleared with Esc. It does not start over a full-screen app or video.

"Christmas lights" in the tray menu hangs a string of twinkling coloured bulbs along the top of each monitor. The choice is remembered.

Every so often two penguins pop up and have a snowball fight: on two different windows if two are open, otherwise at either end of one wide window, or along the bottom of the screen when no window top is free (for example when every window is maximised). Some snowballs hit and some sail past, and after five throws each they duck back down. "Start a snowball fight" in the tray menu sets one off straight away, and switching off automatic penguins in Settings stops the unprompted ones.

Once in a long while (every ten to twenty minutes) a cold-stunned iguana drops from the top of the screen, as they do from the trees in Key West on a cold morning. It lands belly-first in the snow, which flies up all around it, lies there for a few seconds as if asleep, then gets up, shakes itself off, has a look about and walks away. If the snowplow comes along while it is there, it takes off ahead of the blade as fast as it can run. "Drop an iguana" in the tray menu sends one straight away.

## Settings

"Settings..." in the tray menu opens a window for the amount of snow, the wind, how deep drifts get, whether snow settles on windows, when the snowplow and the penguins come out, hiding behind full-screen apps, starting with Windows and automatic update checks. Changes apply immediately. They are stored in `settings.json` in the `SnowDrift` folder under the Windows user's AppData\Roaming folder, so they survive restarts and updates.

## Updates

SnowDrift keeps itself up to date. A few seconds after it starts, and then every half hour, it looks for a newer release. When it finds one it downloads the new `SnowDrift.exe`, swaps it in for the old one and restarts itself, which takes a few seconds; a notification by the clock says which version it is now on. It waits if the screen is frozen, so it never restarts while someone is scraping frost. Settings are kept.

"Install updates automatically" in Settings switches this off. Updates can then be found with "Check for updates" in the tray menu, which keeps the menu open, shows the answer in the same spot, and changes to "Install update" with the version number when there is one.

Version 1.0.1 has no updater. Replace it once by hand with a newer `SnowDrift.exe`.

## Releases

Every push of code to the `main` branch starts the workflow in `.github/workflows/release.yml`. It compiles the project on a GitHub-hosted Windows machine and posts `SnowDrift.exe` as a new release, numbered 1.0.1, 1.0.2 and so on. It can also be started by hand from the repository's Actions tab.

## Build from source

Needs Windows 10 or 11 and the .NET 10 SDK (the free Microsoft toolkit that compiles C# programs). From this folder, in PowerShell:

```
dotnet run -c Release
```

## Files

- `Program.cs` — start-up, the tray icon and the frame timer
- `Updater.cs` — finds newer releases on GitHub and installs them
- `Overlay.cs` — the transparent click-through window and all drawing
- `PenguinArt.cs` — paints the penguin's separate pieces (head, body, flippers, feet, tail) from simple shapes
- `PenguinRig.cs` — moves those pieces every frame like a jointed puppet, with springs easing each movement into the next
- `PlowArt.cs` — draws the snowplow truck from simple shapes
- `Settings.cs` — the stored settings and the file they are kept in
- `SettingsForm.cs` — the settings window
- `ScraperArt.cs` — paints the ice scraper that replaces the pointer while the screen is frozen
- `ShardArt.cs` — paints the shavings of ice that come off the scraper
- `Simulation.cs` — flakes, drifts, the snowplow, the penguin, the cursor and shake behaviour; tuning values are at the top of the `Simulation` class
- `WindowTracker.cs` — finds open windows and their stacking order
- `Frost.cs` — the layer of frost for "Freeze the screen", and scraping it off with the cursor
- `HintArt.cs` — draws the "Press esc to exit" reminder shown on a frozen screen
- `IguanaArt.cs` — paints the iguana
- `Native.cs` — declarations for the Windows functions used
