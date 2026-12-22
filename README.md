# Desk Pal

A Windows wellbeing companion that lives in the notification area and nudges you, gently, to stretch, rest your eyes, drink water and walk during the working day. Bloop (a round blue blob) shows each stretch and reacts when you play with it; Sprout (a potted plant) keeps you company beside Bloop and reacts when you tap it in 3D. No account, no ads, no tracking: your progress stays on your PC.

Everything a user can do is described in `docs/USER-GUIDE.md`. The product brief is `docs/BRIEF.md`.

## What it does

- **Reminders:** stretches (eight guided moves, 20 to 60 seconds each), eye breaks (20-20-20, with a quiet corner pill), water (daily goal and a one-click glass), walks, and an optional sit/stand prompt. One scheduler merges nearby reminders so they never stack.
- **Respects your day:** working hours and days, and automatic holds while you are in a call, while Focus Assist or Do Not Disturb is on, or while a full-screen app is running. You can also pause for 30 minutes, an hour or until tomorrow.
- **Nudge card or toast:** a small corner card that never steals focus (Done, Snooze, Skip), or a Windows toast with the same actions.
- **Tray first:** left-click opens a quick panel (status, progress rings, water, editable action tiles); right-click opens a state-aware menu; double-click opens the window.
- **Main window:** Home (Bloop and Sprout on a stage), Today (next up, counts, 7-day trends), Bloop (flat, soft 3D or live 3D look, colour, hat and pot), Garden, Settings, About and the Pro page. A command palette (`Ctrl+K`) reaches every page, section and action.
- **Desk Pal Evolution (Pro):** your own look for Bloop; everything else is free.
- **Your PC, your look:** light, dark or high contrast, accent, material, corners, density, text size and motion settings; 20 languages; settings export and import.
- **Automation Portal link (off by default):** shares break events and, if you allow it, takes control commands over a local pipe (`docs/DESKPAL-PIPE-CONTRACT.md`). The app also answers `deskpal:open?page=...` links.
- **Privacy:** data is stored in `%APPDATA%\DeskPal`. Redacted crash reports are enabled by default and can be switched off during setup or in Settings > Privacy.

## Layout

| Folder | What is in it |
|---|---|
| `src/DeskPal` | The WinUI 3 app: windows, pages, tray, 3D renderer, string tables in `Strings` |
| `src/DeskPal.Core` | App-independent logic: scheduler, settings, state models, the control protocol |
| `tests/DeskPal.Core.Tests` | Unit tests for the core and for the app's code contracts |
| `tests/DeskPal.Flyout.Tests` | UI Automation checks of the pop-ups and pages (no injected input) |
| `tools` | Store package, store art and shader scripts, and `Capture-Offscreen.ps1` |
| `docs` | User guide, brief, flyout rules, pipe contract, Store listing text |
| `assets` | Store art and release notes per version |

## Build and test

Requires the .NET 10 SDK on Windows.

    dotnet build DeskPal.sln -c Release
    dotnet test tests/DeskPal.Core.Tests

### Portable folder

    dotnet publish src/DeskPal -c Release -r win-x64 -p:Platform=x64 -o builds/beta

The app is unpackaged and self-contained (Windows App SDK included). Run `builds/beta/DeskPal.exe`. The Microsoft Store package is built with `tools/Build-StorePackage.ps1`.

## Testing without touching your screen

`--offscreen` runs the app for tests and captures: the main window is parked far outside every monitor and never activated, there is no tray icon, toast, pop-up or welcome window, and no crash report. It refuses to start unless `DESKPAL_DEBUG_DATA_DIR` names a throwaway folder inside the temp folder. `DESKPAL_OFFSCREEN_THEME` (`Light` or `Dark`) and `DESKPAL_OFFSCREEN_SIZE` (for example `1280x800`) pick the look; `--debug-main --debug-page=<home|today|bloop|garden|settings>` picks the page.

    .\tools\Capture-Offscreen.ps1 -OffscreenOnly -BuildDir builds\beta -OutDir docs\design\baseline

Third-party components are listed in `THIRD-PARTY-NOTICES.md`.
