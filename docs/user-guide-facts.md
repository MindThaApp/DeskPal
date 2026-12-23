# Desk Pal — Code-Derived User Guide Facts

Every fact in this document comes directly from files under `src/` and cites the `file:line` that establishes it.

---

## 1. Identity, Build Variants, Launch & Data Paths

- **Package & Store identity**: Display name `Desk Pal`, publisher display name `MindtheApp`, package identity `34458MindtheApp.DeskPal`, Store ID `9P25MTVTB600`, package version `1.3.6.0`, minimum OS `10.0.17763.0`, max tested OS `10.0.26100.0`, capability `runFullTrust`, protocol `deskpal`, and toast activator COM CLSID `D6AF674B-1E30-4DD5-80BD-6DB2D5459EE8` (`src/DeskPal/Package.appxmanifest:10-61`).
- **Target runtime & DPI**: Targets `net10.0-windows10.0.19041.0` (`x64` / `win-x64`), self-contained WinUI 3 (`WindowsAppSDKSelfContained=true`), version `1.3.6` (`src/DeskPal/DeskPal.csproj:3-16`), with `PerMonitorV2` DPI awareness (`src/DeskPal/app.manifest:6`).
- **Build variants (`Portable`, `Store`, `Personal`)**:
  - Default build is portable/unpackaged (`WindowsPackageType=None`); passing `-p:DeskPalStore=true` builds the Store MSIX (`src/DeskPal/DeskPal.csproj:32-34`, `src/DeskPal/DeskPal.csproj:61-67`).
  - Passing `-p:PersonalBuild=true` defines `PERSONAL_BUILD` (`BuildFlavor.IsPersonalBuild == true`, `Channel = "personal"` instead of `"store"`), stamps `DeskPalBuildCommit` (short 8-char git SHA) and `DeskPalBuildDate` (`yyyy-MM-dd`) into assembly metadata for display in About, and cannot be combined with `DeskPalStore=true` (`src/DeskPal/DeskPal.csproj:35-60`, `src/DeskPal.Core/BuildFlavor.cs:4-12`, `src/DeskPal.Core/BuildStamp.cs:12-39`).
  - On-device ML packages (`Microsoft.WindowsAppSDK.ML`, `Microsoft.Windows.AI.MachineLearning`) are excluded (`ExcludeAssets="all"`) (`src/DeskPal/DeskPal.csproj:98-101`).
- **Single-instance activation & hand-off**:
  - Acquires per-user mutex `DeskPal-<SID>` (with `-offscreen-<hash>`, `-debug-settings`, `-debug-main`, `-debug-quickpanel`, `-debug-traymenu`, or `-debug` suffixes for debug/off-screen runs) (`src/DeskPal/App.xaml.cs:78-80`).
  - If an instance is already running and the new launch carries a `deskpal:` link, it forwards an `open` command over the control pipe and exits (`src/DeskPal/App.xaml.cs:81-86`, `src/DeskPal/DeskPalProtocol.cs:64-87`).
  - On relaunch for a language switch (`--wait-pid=<pid>`), the new process waits up to `10,000 ms` for the old PID to exit and retries mutex acquisition up to `20` times every `250 ms` (`src/DeskPal/AppRestart.cs:12-40`).
- **Protocol registration (`deskpal:`)**: Packaged builds declare `deskpal` in `Package.appxmanifest` (`src/DeskPal/Package.appxmanifest:40`); portable non-debug builds register `HKCU\Software\Classes\deskpal` (plus `DefaultIcon` and `shell\open\command`) in the background when missing or when pointing to a missing `DeskPal.exe` (`src/DeskPal/DeskPalProtocol.cs:13-48`).
- **Data root & files**:
  - Default data folder is `%APPDATA%\DeskPal` (or `%APPDATA%\DeskPal\debug` when a debug flag is active); `DESKPAL_DEBUG_DATA_DIR` overrides the data folder (`src/DeskPal/Logger.cs:65-74`).
  - Main data files: `settings.json`, `state.json` (`src/DeskPal/Logger.cs:73-74`), `settings.revert.json` (visit baseline with 1-hour resume window) (`src/DeskPal.Core/SettingsSession.cs:11-12`), `logs\deskpal.log` (`src/DeskPal/Logger.cs:92-95`), `CrashReports\pending\` (`src/DeskPal/CrashReporting.cs:39`), and `CrashReports\Outbox-2\` (`CrashReportCache` in `src/DeskPal.Core/CrashReportGate.cs`; an older `Outbox\` is deleted, never sent).
  - **Persistence & safety guarantees**: `JsonFileStore` writes atomically to `<file>.<8-hex>.tmp`, flushes to disk, and swaps via `File.Replace` leaving `<file>.bak` (`src/DeskPal.Core/JsonFileStore.cs:134-157`). Unreadable files trigger `6` read retries (`200 ms` apart) before entering write-protected read-only defaults; corrupt files are quarantined to `*.corrupt-<timestamp>.json` and `.bak` is recovered (`src/DeskPal.Core/JsonFileStore.cs:29-124`). When the `.bak` was used, because the file was damaged or missing, the main window says so in one line. A save turns the old file into the `.bak` only if it can be read; otherwise it is kept as `*.corrupt-<timestamp>.json` and the `.bak` stays.
  - **Newer-version settings guard**: If `settings.json` has `SettingsVersion > DeskPalSettings.CurrentVersion` (`4`), Desk Pal marks the path write-protected, copies the file once to `settings.v<version>-<timestamp>.json` (never overwriting), runs on defaults, and displays a non-dismissible warning banner with `Copy details` in the main window (`src/DeskPal.Core/SettingsFile.cs:17-155`, `src/DeskPal/App.xaml.cs:118-119`, `src/DeskPal/MainWindow.cs:152-186`).
  - **Crash/interrupted-save restore**: On non-debug startup, `JsonFileStore.FindNewerTemp` checks for newer valid `.tmp` files for `settings.json` and `state.json` (ignoring temps from a newer-version `settings.json`) and offers a Windows toast + Home InfoBar to restore them (backing up existing files to `*.before-restore-*` first and restarting); values that are only in memory are saved first, or kept in a `*.before-restore-*` copy where that file is swapped; when that fails, or when the settings copy cannot be swapped in, nothing is restored, Desk Pal does not restart, and it says so (`src/DeskPal/App.xaml.cs:941-984`, `src/DeskPal.Core/JsonFileStore.cs:182-232`).
- **Diagnostic CLI flags & environment variables**:
  - `--offscreen` requires `DESKPAL_DEBUG_DATA_DIR` to be an absolute path inside `%TEMP%` and not the real `%APPDATA%\DeskPal` folder, otherwise exits with code `64` (`src/DeskPal/App.xaml.cs:76-77`, `src/DeskPal.Core/OffscreenMode.cs:13-45`). Optional `DESKPAL_OFFSCREEN_THEME` (`Light`/`Dark`) and `DESKPAL_OFFSCREEN_SIZE` (`<w>x<h>`, clamped to `400..4000` × `300..3000`) (`src/DeskPal.Core/OffscreenMode.cs:16-66`).
  - Other flags: `--debug-main`, `--debug-page=<home|bloop|garden|settings>`, `--debug-settings`, `--debug-eyecue`, `--debug-nudge`, `--debug-approval`, `--debug-crash`, `--debug-tray`, `--debug-3d`, `--debug-3d-fail`, `--debug-poke`, `--debug-3d-dump`, `--debug-quickpanel`, `--debug-traymenu`, `--debug-bloop-drag`, `--debug-bloop-activate`, `--debug-bloop-exit`, `--debug-bloop-noeffects`, `--debug-gesture=...`, `--debug-wizard-page=<0-2>`, `--debug-wizard-hc` (`#if DEBUG`), `--debug-tour=<step>` (`#if DEBUG`), `--debug-pro` (`#if DEBUG` only), `--debug-scene=<language-sheet|remove-undo|day-bottom|tour:<step>>`, `--debug-whatsnew` (`src/DeskPal/Logger.cs:18-65`, `src/DeskPal/BloopTransparency.cs:14-15`).
  - Environment overrides in debug runs: `DESKPAL_DEBUG_WINPOS` (`x,y`), `DESKPAL_QA_SNAPSHOT_DIR`, `DESKPAL_DEBUG_CLIP` (`src/DeskPal/MainWindow.cs:647`, `src/DeskPal/MainWindow.cs:707`, `src/DeskPal/NudgeCardWindow.xaml.cs:178`).

---

## 2. Shell, Navigation, Title Bar & Keyboard Shortcuts

- **Main Window (`MainWindow`)**:
  - Initial default size `1000×700` DIPs, minimum size `640×480` DIPs, Mica backdrop, and saved bounds in `state.json` (`MainWindowUi`: restored when `Width >= 400`, `Height >= 300`, and visible in work area) (`src/DeskPal/MainWindow.cs:77-90`, `src/DeskPal/MainWindow.cs:697-744`).
  - Closing the main window hides it instead of quitting so the tray app stays alive; first hide sets `CloseHintShown = true` and shows a one-time `"Still here"` toast (`src/DeskPal/MainWindow.cs:276-287`, `src/DeskPal/App.xaml.cs:1038-1048`).
  - Narrow shell breakpoint is `< 900` DIPs (`RoomSwitcherState.NarrowBelow`) (`src/DeskPal.Core/RoomSwitcherState.cs:50`).
- **40 px Title Bar (`ShellTitleBar`)** (`src/DeskPal/Shell/ShellTitleBar.cs:17-323`):
  - **App menu button** (app icon + chevron): opens menu with `Today` (`Ctrl+1`), `Bloop` (`Ctrl+3`), `Garden` (`Ctrl+4`), separator, `Settings` (`Ctrl+,`), `Desk Pal Evolution` (`Ctrl+5`), separator, `Keyboard shortcuts` (`F1`), `What's new`, `Take the tour`, `Send feedback`, `About` (`Ctrl+6`), separator, `Hide window`, and `Exit` (`src/DeskPal.Core/ShellRoutes.cs:149-163`).
  - **Command palette pill** (`Ctrl+K`): `30 px` high centered button, width `120–420 px` (`240 px` max when narrow) (`src/DeskPal/Shell/ShellTitleBar.cs:118-136`, `src/DeskPal.Core/RoomSwitcherState.cs:109`).
  - **Pro trial chip**: shown in title bar on wide windows (`>= 900` DIPs) across Free, Trial (shows days left), Trial-ended-summary-due, and Owned states (`src/DeskPal/Shell/ShellTitleBar.cs:246-256`, `src/DeskPal.Core/RoomSwitcherState.cs:43-44`).
  - **Pause split button**: displays `Pause 30 min`, `Resume`, or `End focus` (hidden when all reminders are off or outside working hours); dropdown offers `Pause 30 min`, `Pause 1 hour`, and `Pause until tomorrow` (`src/DeskPal/Shell/ShellTitleBar.cs:260-303`).
  - **Settings gear button**: opens `Settings` (`Ctrl+,`) (`src/DeskPal/Shell/ShellTitleBar.cs:176-189`).
- **Centered Room Switcher (`RoomSwitcher`)**: Switches among `Today` (`Ctrl+1`), `Bloop` (`Ctrl+3`), and `Garden` (`Ctrl+4`); supports Left/Right arrow keys (mirrored in RTL) (`src/DeskPal/Shell/RoomSwitcher.cs:16-171`, `src/DeskPal.Core/RoomSwitcherState.cs:52-58`).
- **Surfaces & Right-Side Panels (`MainWindow`)**:
  - `Settings` opens over the rooms with a top-left `Back` button (`Esc` closes it) (`src/DeskPal/MainWindow.cs:109-149`, `src/DeskPal/MainWindow.cs:370-391`).
  - `Pro` and `About` open as a `300–420 px` right-side panel beside the active room, closed via Close button or `Esc` (`src/DeskPal/MainWindow.cs:194-242`, `src/DeskPal/MainWindow.cs:518`).
- **Command Palette (`CommandPaletteFlyout`)**: Light-dismiss flyout (`max 280 px` list height, `220–400 px` width) opened via `Ctrl+K` or `Ctrl+Shift+P` (`src/DeskPal/MainWindow.cs:308-309`, `src/DeskPal/CommandPaletteFlyout.cs:36-56`). Filters and ranks commands by title prefix, word-start, substring, then keyword (`src/DeskPal.Core/CommandPalette.cs:25-33`), exposing 25 commands: navigation to `Home`, `Today`, `Weekly trends`, `Bloop`, `Garden`, `Pro`, `About`, `Settings`, and 7 Settings sections (`Reminders`, `Working hours`, `Appearance`, `Language`, `Automation Portal`, `Privacy`, `Backup`), plus `Stretch now`, `Eye break now`, `Pause 30 min`/`Resume`, `Log a glass of water`, `Pause for 1 hour`, `Pause until tomorrow`, `Sounds on/off`, `Take the tour`, `What's new`, and `Send feedback` (`src/DeskPal/CommandPaletteFlyout.cs:184-218`).
- **Keyboard Shortcuts**:
  - `Ctrl+1`: Today room — stage (`src/DeskPal/MainWindow.cs:302-306`, `src/DeskPal.Core/ShellRoutes.cs:130,169`).
  - `Ctrl+2`: Today room — day column (`src/DeskPal/MainWindow.cs:302-306`, `src/DeskPal/HomePage.xaml.cs:280-292`, `src/DeskPal.Core/ShellRoutes.cs:130,170`).
  - `Ctrl+3`: Bloop room (`src/DeskPal/MainWindow.cs:302-306`, `src/DeskPal.Core/ShellRoutes.cs:130,171`).
  - `Ctrl+4`: Garden room (`src/DeskPal/MainWindow.cs:302-306`, `src/DeskPal.Core/ShellRoutes.cs:130,172`).
  - `Ctrl+5`: Desk Pal Evolution (Pro) panel (`src/DeskPal/MainWindow.cs:302-306`, `src/DeskPal.Core/ShellRoutes.cs:130,173`).
  - `Ctrl+6`: About panel (`src/DeskPal/MainWindow.cs:302-306`, `src/DeskPal.Core/ShellRoutes.cs:130,174`).
  - `Ctrl+,`: Open Settings (`src/DeskPal/MainWindow.cs:307`).
  - `Ctrl+K` / `Ctrl+Shift+P`: Open Command Palette (`src/DeskPal/MainWindow.cs:308-309`).
  - `F1` / `Ctrl+/`: Open Keyboard Shortcuts flyout (`src/DeskPal/MainWindow.cs:310-311`, `src/DeskPal/MainWindow.cs:442-477`).
  - `Ctrl+F`: Focus Settings search box (inside Settings) (`src/DeskPal/SettingsPage.xaml.cs:384-386`).
  - `Ctrl+Z`: Undo latest app removal while Undo toast is visible in Settings (`src/DeskPal/SettingsPage.xaml.cs:38-40`).
  - `Esc`: Close Language sheet first, else close Pro/About panel, else go Back from Settings (`src/DeskPal/MainWindow.cs:312-320`); in popups: Snooze on Nudge Card (`src/DeskPal/NudgeCardWindow.xaml.cs:57`), Skip on Tour (`src/DeskPal/TourWindow.cs:137`), Skip on Welcome Wizard (`src/DeskPal/WelcomeWizardWindow.cs:133`), Go back on Keep-Language (`src/DeskPal/LanguageKeepWindow.cs:69`), Not now on Approval Card (`src/DeskPal/ApprovalCardWindow.cs:50`), Close on What's New (`src/DeskPal/WhatsNewWindow.cs:108`), and exit Edit mode on Quick Panel (`src/DeskPal/QuickPanelWindow.xaml.cs:44`).
  - `Enter`: Done on Nudge Card (`src/DeskPal/NudgeCardWindow.xaml.cs:57`), Next/Finish on Welcome Wizard (`src/DeskPal/WelcomeWizardWindow.cs:133`), Next/Done on Tour (`src/DeskPal/TourWindow.cs:137`), Keep on Keep-Language (`src/DeskPal/LanguageKeepWindow.cs:69`), Close on What's New (`src/DeskPal/WhatsNewWindow.cs:108`), activate first tile on Quick Panel (`src/DeskPal/QuickPanelWindow.xaml.cs:37`). Intentionally disabled on Approval Card (`src/DeskPal/ApprovalCardWindow.cs:50`).
  - `Left` / `Right` arrows: Switch rooms in Room Switcher (`src/DeskPal/Shell/RoomSwitcher.cs:156-171`); move between beads/hold spans in Day Ribbon (`Home`/`End` jump to ends) (`src/DeskPal/Shell/DayRibbonView.cs:274-291`).
  - `Ctrl+Left` / `Ctrl+Up` and `Ctrl+Right` / `Ctrl+Down`: Reorder focused tile earlier/later in Quick Panel edit mode (`src/DeskPal/QuickPanelWindow.xaml.cs:594-608`).

---

## 3. Rooms, Pages & Interactive Companion

### Today Room (`HomePage`)
- **Desk scene & time-of-day art**:
  - Greeting changes by hour: `< 5` Night, `5–11` Morning, `12–16` Afternoon, `17–21` Evening, `22–23` Late (`src/DeskPal/HomeInfo.cs:8-15`).
  - Window sky & sun/moon phase follows hour (`6–16` Day, `17–19` Evening sunset, `20–5` Night moon); wall clock hands show live local time (`src/DeskPal.Core/DeskScene.cs:9-18`, `src/DeskPal/HomePage.xaml.cs:500-519`).
  - Responsive scene props: window and book shelf appear at `>= 860 px`, lamp at `>= 700 px`, desk label at `>= 560 px`, Bloop mug at `>= 520 px`; all decorative scene art is hidden when Windows High Contrast is active (`src/DeskPal/HomePage.xaml.cs:210-256`).
- **Quick-action dock**: Four equal buttons (`Stretch now`, `Eye break now`, `+250 ml` glass, and `Sounds` toggle) arranged in 1×4 when wide enough for all labels or 2×2 otherwise (always 2×2 when narrow) (`src/DeskPal/HomePage.xaml:125-145`, `src/DeskPal/HomePage.xaml.cs:225-229`, `src/DeskPal.Core/DockLayout` in `src/DeskPal.Core/DeskScene.cs:23-39`).
- **Bloop & Sprout Stage (2D & Live 3D)**:
  - `AvatarStyle` chooses `flat`, `soft3d`, or `3d` (`src/DeskPal/HomePage.xaml.cs:683-728`).
  - Live 3D (`LiveViewport`) uses Direct3D 11 (`Vortice.Direct3D11`) and falls back to 2D on failure (`src/DeskPal/HomePage.xaml.cs:687,713-720`). Tracks pointer with eyes (`src/DeskPal/HomePage.xaml.cs:806-813`), stays awake `10 s` per interaction before sleeping, tears down GPU resources `2 min` after hiding (`src/DeskPal/Render/LiveViewport.cs:20-21,211-217`), blinks every `3–6 s`, and plays idle fidgets every `20–40 s` (`IdleLife`: `NodOff` `23–05`, `MorningStretch` once between `06–10`, `4%` `Spin` chance, `Yawn`, `LookAround`, `Wave`, `Shrug`) (`src/DeskPal/Render/LiveViewport.cs:383-385`, `src/DeskPal.Core/IdleLife.cs:8-26`).
  - Clicking Sprout on the 3D stage triggers a leaf-lift pulse (`SproutHappy`) (`src/DeskPal/HomePage.xaml.cs:792`, `src/DeskPal/Render/LiveViewport.cs:263-269,700-708`).
  - Touch gestures (`BloopTouch` + `GestureClassifier`) across 7 body regions (`HeadTop`, `Face`, `Cheeks`, `Belly`, `LeftHand`, `RightHand`, `Feet`) (`src/DeskPal.Core/Gestures.cs:6-280`):
    - `Tap` and `MultiTap` (gap `<= 0.35 s`, radius `max(36, 48/scale)`): escalates through `Single` (`1`), `Giggle` (`2`), `Ticklish` (`3–4`), `Dizzy` (`5+`, triggers `3 s` cooldown -> `Settling`) (`src/DeskPal.Core/Gestures.cs:39,75,285-300`, `src/DeskPal/Bloop2D.cs:80-126`).
    - `LongPress` (`>= 0.45 s` stationary, `1.5 s` hold ramp): head pats purr/sway, body holds squish/bounce on release (`src/DeskPal.Core/Gestures.cs:38,40,134-146`, `src/DeskPal/Bloop2D.cs:127-140`).
    - `Rub` (`>= 2` direction reversals along main axis, segment `max(8, 12/scale)`): belly rub giggles, head/other rub purrs (`src/DeskPal.Core/Gestures.cs:74,109-130`, `src/DeskPal/Bloop2D.cs:141-148`).
    - `Drag` (`> max(7, 10/scale)` movement) and `Swipe` (`>= max(26, 36/scale)` travel and `>= 450 DIP/s` velocity): spins/hops/waves (`src/DeskPal.Core/Gestures.cs:71-73,159-165`, `src/DeskPal/Bloop2D.cs:149-168`).
- **Interaction sounds (`BloopSounds`)**: Plays 8 preloaded WAV effects (`squish`, `boing`, `giggle`, `purr`, `whoosh`, `clap`, `hop`, `bonk`) across 4 XAudio2 voices at volume `0.35` with random pitch `[0.94, 1.0, 1.07]`; automatically silent when `InteractionSounds` is off, during machine holds (`call`, `dnd`, `fullscreen`), or when the Windows default audio endpoint is muted or `<= 0.001` (`src/DeskPal/BloopSounds.cs:13-96,163-165`).
- **Day Column** (`340 px` right column on `>= 900` DIPs, stacked under ribbon below `900` DIPs) (`src/DeskPal/HomePage.xaml.cs:149-194`):
  - **Notices**: One-time `Ctrl+K` discover tip (`DiscoverTipSeen`) (`src/DeskPal/HomePage.xaml.cs:990-1000`), one-time migrated crash-reporting notice (`CrashNoticePending`) (`src/DeskPal/HomePage.xaml.cs:409-434`), tray-icon-failed warning with Retry (`src/DeskPal/HomePage.xaml.cs:940-943`), save-blocked warning with Retry and Open data folder (`src/DeskPal/HomePage.xaml.cs:945-948`), and restore-unsaved-data InfoBar (`src/DeskPal/HomePage.xaml.cs:950-953`).
  - **Next up card**: Shows next scheduled break, the following non-water break (`Then ...`), `Start now` button, and contextual action (`Resume`, `End focus`, `Open settings`, or `Change hours`) (`src/DeskPal/HomePage.xaml.cs:530-557`, `src/DeskPal/HomePage.xaml.cs:469-490`).
  - **Today's progress rings**: Move (`StretchesToday` vs `DailyGoals.Stretches`), Eyes (`EyeBreaksToday` vs `DailyGoals.EyeBreaks`), Water (`WaterMlToday` vs `WaterGoalMl`, clickable `+250 ml` button + session `Undo` link + `"Water reminders off"` link to turn on `WithBreaks`), and `DailyComplianceScore` (`0–100`) (`src/DeskPal/HomePage.xaml.cs:851-886`, `src/DeskPal/HomePage.xaml.cs:464`).
  - **Streaks & Recap cards**: Current/best streaks for `Stretch`, `Eyes`, `Walk`, and `All`; celebrates new bests (`>= 3` days) with 3D `celebrate` animation; `Last week` link opens the `WeekRecap` card (auto-shown once per week when due, dismissible) (`src/DeskPal/HomePage.xaml.cs:634-681`).
  - **Weekly Trends (`WeeklyTrendsView`)**: Rolling 7-day compliance summary (`windowStart..windowEnd`), Average score + week-over-week delta (vs days `-13..-7`), Best day, Consecutive compliant days & compliant day count, 7-day vertical bar chart (`76 px` tall), and 4 category breakdowns (`Posture`, `Eyes`, `Walks`, `Hydration`). When no days are recorded, shows an empty state with `Start stretch`, `Eye break now`, and `Log a glass` buttons (`src/DeskPal/WeeklyTrendsView.cs:68-147,196-399`, `src/DeskPal.Core/Streaks.cs:161-255`).
- **Day Ribbon (`DayRibbonView` & `DayRibbon`)**:
  - `104 px` horizontal timeline over `WorkingHours.Start..End` with `1 h` or `2 h` labels, filled/hollow/dashed beads (`Done` / `Upcoming` / `Skipped`), hatched hold spans, gliding `Now` marker, and status summary line underneath; legend shown when card width `>= 660 px` (`src/DeskPal/Shell/DayRibbonView.cs:21-251,311-331`, `src/DeskPal/HomePage.xaml.cs:577-617`, `src/DeskPal.Core/DayRibbonModel.cs:99-188`).
  - Clicking or pressing `Enter` on any bead or hold span opens a details flyout with time, kind/reason, and outcome (`src/DeskPal/Shell/DayRibbonView.cs:162,246,254-271`).

### Bloop Room (`BloopPage` & `CustomisePanel`)
- **Responsive layout**: Two columns (`stage` + `400 px` controls column) at `>= 900` DIPs, single stacked column below (`src/DeskPal/MainPages.cs:250-264`, `src/DeskPal.Core/RoomLayouts.cs:15-29`).
- **Look style picker**: Switches `AvatarStyle` live between `Flat` (`flat`), `Soft 3D` (`soft3d`), and `3D` (`3d`) (`src/DeskPal/MainPages.cs:126-168`).
- **Customise panel (Desk Pal Evolution / Pro)**:
  - Options: 6 Bloop colours (`Blue`, `Mint`, `Peach`, `Lilac`, `Sunny`, `Bubblegum`), 4 Hats (`None`, `Beanie`, `PartyHat`, `LeafSprig`), and 3 Sprout pots (`Terracotta`, `SkyGlaze`, `Cream`) (`src/DeskPal.Core/Customisation.cs:14-18`, `src/DeskPal/CustomisePanel.cs:18-70`).
  - Everyone can tap any option to preview live on the Bloop stage; when Pro is unlocked, choices save and apply everywhere immediately; when Pro is locked, `Keep this look` saves the previewed choices to `settings.json` (so they apply as soon as Pro is unlocked) and opens the Pro panel (`src/DeskPal/CustomisePanel.cs:72-88,151-178`, `src/DeskPal.Core/CustomisePanelState.cs:47-99`).
  - Note on `PalCharacter`: `Customisation.cs` defines `PalCharacter { Bloop, Pip }` (`src/DeskPal.Core/Customisation.cs:22`) and `LiveViewport` supports `Pip` (`src/DeskPal/Render/LiveViewport.cs:133`), but no UI control in `BloopPage` or `CustomisePanel` exposes switching characters (`src/DeskPal/MainPages.cs:86-267`, `src/DeskPal/CustomisePanel.cs:35-130`).
- **Sounds, Ways to play & Info cards**: Includes `InteractionSounds` toggle, `"Ways to play"` instructions, `"Bond"`, and `"Evolution"` info cards (`src/DeskPal/MainPages.cs:171-193`).

### Garden Room (`GardenPage`)
- Displays Sprout's 4 growth stages (`1: Seedling`, `2: Young`, `3: Bushy`, `4: Bloom`) on a shelf (`4×1` or `2×2` below `620 px`) in the selected `AvatarStyle` and `PotStyle`, marking `SproutStage` (default `2`, clamped `1–4`) with the `"You are here"` badge; Desk Pal does not track Sprout growth yet, so the shelf is a gallery (`src/DeskPal/MainPages.cs:293-367`, `src/DeskPal.Core/RoomLayouts.cs:34-54`, `src/DeskPal.Core/Settings.cs:59-60`).
- Includes `Stretch now` and `Go to Today` action buttons (`src/DeskPal/MainPages.cs:369-392`).

### About & Pro Panels
- **About panel (`AboutPage`)**: Displays version/release text (plus personal-build commit/date when built with `PersonalBuild=true`), Pro licence status, `What's new` link, `Take the tour` link, `Send feedback` button (opens `mailto:mindthaapp@gmail.com?subject=Desk%20Pal%20feedback&body=%0D%0A%0D%0A<version>`), Crash reports link to Settings, Privacy link (`https://github.com/MindThaApp/desk-pal-privacy`), and `Open data folder` link (`src/DeskPal/MainPages.cs:507-594`, `src/DeskPal/FeedbackLink.cs:8-24`).
- **Desk Pal Evolution panel (`ProPage`)**:
  - Store durable add-on ID `9NZ76SD8MHWX`, Store page `ms-windows-store://pdp/?ProductId=9P25MTVTB600` (web fallback `https://apps.microsoft.com/detail/9P25MTVTB600`) (`src/DeskPal.Core/ProLicence.cs:47`, `src/DeskPal/ProPage.cs:14-15`).
  - One-time `7`-day free trial (`ProRules.TrialDays = 7`); once `TrialStartedAt` is set it cannot restart (`src/DeskPal.Core/ProLicence.cs:46,76-81`).
  - Shows status line, `Try free` (if unused), `Buy` with Store formatted price (packaged Store builds only), `Restore purchase` (packaged Store builds only), or `Open in Microsoft Store` (unpackaged/portable builds) (`src/DeskPal.Core/ProPageState.cs:59-183`, `src/DeskPal/ProPage.cs:132-157`).
  - Shows a last-day notification toast (`TrialDaysLeft == 1`, `20`-hour expiration) (`src/DeskPal/App.xaml.cs:898-915`, `src/DeskPal.Core/ProLicence.cs:68-69`) and a one-time expiry summary card on `ProPage` when the trial ends without purchase (`src/DeskPal/ProPage.cs:82-100`, `src/DeskPal.Core/ProLicence.cs:72-73`).
  - Store refresh throttle is `1 min`; post-purchase grace window is `10 min` (`src/DeskPal.Core/ProLicence.cs:110-112`).

---

## 4. System Tray, Quick Panel, Tray Menu & Pop-up Windows

- **System Tray Icon (`App.xaml.cs`, `TrayIcons`, `TrayAnimator`)**:
  - **Clicks**: Left click toggles Quick Panel; double-click closes popups and opens Main Window; right-click toggles Tray Menu (`src/DeskPal/App.xaml.cs:786-828`).
  - **Creation & retry**: Tries up to `6` exponential-backoff attempts (`250 ms` initial, `4 s` max delay); if exhausted, fires a warning toast with `Retry` / `Open`, sets `TrayIconFailed`, opens Home if no window is visible, and continues slow retries every `30 s` (`src/DeskPal/App.xaml.cs:416-438`, `src/DeskPal.Core/TrayCreateCoordinator.cs:18-38`).
  - **Animations & tint**: Re-tints `32×32` SVG frames to the active accent and Windows taskbar light/dark theme (`src/DeskPal/TrayIcons.cs:21-57`). 10 loops in `Assets/Tray/manifest.json`: `walk` (8f, 100 ms), `jumps` (8f, 90 ms), `drink` (8f, 150 ms), `water-plant` (8f, 130 ms), `stretch` (8f, 140 ms), `fresh-air` (8f, 140 ms), `eyes` (8f, 150 ms with 500 ms holds), `sleep` (6f, 150/300 ms), `idle-blink` (2f), `celebrate` (8f, 100 ms) (`src/DeskPal/Assets/Tray/manifest.json:1-12`).
  - **Behavior**: Shows `sleep` icon when outside working hours or paused until tomorrow; blinks randomly every `6,000–10,000 ms` when idle and `AnimateTray` + `Motion.Enabled` are true and no DND/fullscreen hold is active; plays `10 s` loop on nudge, `20 s` `eyes` loop on eye cue, `3 s` `celebrate` loop on Done (`src/DeskPal/TrayAnimator.cs:45-132`, `src/DeskPal/App.xaml.cs:519-590,774`).
  - **Tooltip**: Reflects current `DayState` (next break time or hold reason), truncated at `120` chars (`src/DeskPal/App.xaml.cs:535-540`).
- **Quick Panel (`QuickPanelWindow`)**:
  - Borderless acrylic light-dismiss popup (`base width 320 px`, expands with columns and `TextStep`) anchored to tray icon (`src/DeskPal/QuickPanelWindow.xaml.cs:43,140`, `src/DeskPal/TrayPanelHost.cs:54-74`).
  - Header shows `DayState` status line + single fix link (`Resume`, `End focus`, `Open settings`, `Change hours`), greeting, and `InteractionSounds` icon button (`src/DeskPal/QuickPanelWindow.xaml.cs:143-157,262-310`).
  - Stats row: 4 progress rings (`Stretches`, `Eye breaks`, `Walks`, and clickable `Water` `+250 ml` button with `5 s` temporary Undo link; Water hides when `Water == WaterMode.Off`) (`src/DeskPal/QuickPanelWindow.xaml.cs:40-41,148-242`).
  - Tile grid: Up to 4 tiles (`Stretch`, `Eye`, `Pause`, `Water`), default `3 columns × 2 rows`, configurable via `Edit tiles` (or right-clicking tiles) to `2–4` columns × `1–4` rows; tiles can be reordered (`Earlier`/`Later` or `Ctrl+Arrows`) or hidden/shown (at least 1 tile must remain visible) (`src/DeskPal/QuickPanelWindow.xaml.cs:314-608`, `src/DeskPal.Core/TrayTileSettings.cs:5-106`).
- **Tray Menu (`TrayMenuWindow`)**: `340 px` wide acrylic popup with Greeting/Next-up/Holds/Stats header and rows: `Open Desk Pal`, `Stretch now`, `Pause` expander (`30 min`, `1 hour`, `Until tomorrow`), `Resume` (when paused), `Bloop style` expander (`Flat`, `Soft 3D`, `3D`), `Animate tray icon` toggle, `Crash reports` toggle, `Send feedback`, `Settings`, and `Exit` (`src/DeskPal/TrayMenuWindow.xaml.cs:38-63,92-116`).
- **Floating Bloop Buddy (`BloopBuddyWindow`)**:
  - `150×150` DIP (`112` DIP body, `64` DIP hit radius, `1.6×` size on Nudge Cards) topmost no-activate companion window shared between Quick Panel and Nudge Card (`src/DeskPal/BloopBuddyWindow.cs:25-90`, `src/DeskPal/NudgeCardWindow.xaml.cs:27`).
  - Supports all Bloop touch gestures plus hold-and-drag (`>= 200 ms`, `> 6` DIP) anywhere inside the display work area; rests for `2.5 s` after release before hopping back home, and fades out (`0.45 s`) when its owner card closes (`src/DeskPal/BloopBuddyWindow.cs:85-89,536-600`).
  - Falls back to an alpha-cutout window region when Windows Transparency Effects are off or Energy Saver is `On` (`src/DeskPal/BloopTransparency.cs:41`, `src/DeskPal/BloopBuddyWindow.cs:245-304`).
- **Nudge Card (`NudgeCardWindow`) & Toast Fallback**:
  - `340` DIP wide topmost no-activate card (`12` DIP margin from tray corner) with slide/fade entrance (`200 ms`) (`src/DeskPal/NudgeCardWindow.xaml.cs:25-26,131-136,316-350`).
  - Displays title, exercise instruction/message, `...` menu with `Skip`, `Done` (`Enter`), `Snooze` (`Esc`, `10 min` hold + Bloop sulks), and for timed exercises a progress ring, countdown timer, and bonus hint (`src/DeskPal/NudgeCardWindow.xaml:19-61`, `src/DeskPal/NudgeCardWindow.xaml.cs:97-113,394-418`).
  - **Timed exercise & auto-hide rules (`NudgeAutoHide`)**: Hide countdown starts immediately (`HideNudgeSeconds`, default `20 s`); hovering the card or interacting with Bloop pauses auto-hide (resuming with at least `5 s` remaining); first engagement starts the timed exercise countdown and keeps the card open until exercise end + `HideNudgeSeconds` (`src/DeskPal.Core/NudgeAutoHide.cs:8-82`, `src/DeskPal/NudgeCardWindow.xaml.cs:373-392`). Clicking `Done` before engaging yields `0.0` completion share (`src/DeskPal/NudgeCardWindow.xaml.cs:405-412`).
  - On `Done`, Bloop plays `high_five` + `celebrate` and hides after `3.9 s` (`src/DeskPal/NudgeCardWindow.xaml.cs:191-216`). Unanswered expiry fades out (`200 ms`) and reschedules without marking done or skipped (`src/DeskPal/NudgeCardWindow.xaml.cs:267-284`, `src/DeskPal.Core/NudgeScheduler.cs:405-413`).
  - **Toast fallback**: When `UseNudgeCard == false` (or card presentation fails), shows a Windows app notification (`10 min` expiration) with `Start` (opens card), `Snooze 10 min`, and `Skip` buttons (`src/DeskPal/App.xaml.cs:603-691,721-757`).
- **Eye Cue Pill (`EyeCuePillWindow`)**: `220×56` DIP topmost no-activate pill in bottom-right work area (`12` DIP margin), counts down `20` seconds (`Eye_Pill` + progress bar); clicking dismisses immediately, otherwise fades out (`300 ms`) (`src/DeskPal/EyeCuePillWindow.xaml.cs:15-140`).
- **First-Run Welcome Wizard (`WelcomeWizardWindow`)**:
  - `720×620` DIP non-resizable centered window shown when `FirstRunShown == false` (`src/DeskPal/WelcomeWizardWindow.cs:22,138,184-196`, `src/DeskPal/App.xaml.cs:227`).
  - Includes `280×280` DIP interactive `WelcomeHero` Bloop + greeting bubble (`src/DeskPal/WelcomeHero.cs:13-120`).
  - 3 steps: (1) Language list (picking a different language immediately saves, restarts, and resumes on step 2), (2) Working hours (`Start`/`End` 24-hour `hh:mm` selectors in 5-min steps) & Movement rhythm dropdown, (3) Try it (`Try a stretch`, `Say hi` poke, tray & Pro notes, and pre-ticked Crash reporting checkbox) (`src/DeskPal/WelcomeWizardWindow.cs:316-518`).
  - Footer: `Skip` (`Esc`), `Use recommended` (resets reminders and working hours and jumps to step 3 or finishes), `Back`, and `Next`/`Finish` (`Enter`) (`src/DeskPal/WelcomeWizardWindow.cs:66-83,275-294`).
- **Language Keep Window (`LanguageKeepWindow`)**: `520×470` DIP always-on-top window shown after a Settings language switch; `30 s` countdown (`LanguageRevert.Window`), displays new and previous language text; `Keep` (`Enter`) confirms, `Go back` (`Esc`), window close, timeout, or startup after crash reverts to `PendingLanguageRevert` and restarts (`src/DeskPal/LanguageKeepWindow.cs:14-132`, `src/DeskPal.Core/LanguageRevert.cs:21-57`, `src/DeskPal/App.xaml.cs:128-134,1082-1103`).
- **What's New (`WhatsNewWindow`) & Explore Tour (`TourWindow`)**:
  - `WhatsNewWindow`: `560` DIP content width, shown once per version after first run (`FirstRunShown && WhatsNewSeen != AppVersion`), displays up to `6` cards (`2` Fixed, `4` New in `WhatsNewPlan.Cards`) with `Show me` navigation links and `Take the tour` button (`src/DeskPal/WhatsNewWindow.cs:15-155`, `src/DeskPal.Core/WhatsNewPlan.cs:9-26`, `src/DeskPal/App.xaml.cs:1108-1115`).
  - `TourWindow`: `500` DIP content width, always-on-top bottom-right window walking through `14` stops (`welcome`, `tray`, `rooms`, `ribbon`, `palette`, `bloop`, `garden`, `gear`, `hours`, `appearance`, `language`, `privacy`, `pro`, `welcome-end`) with `Back`, `Show me`, `Next`/`Done` (`Enter`), and `Skip` (`Esc`) (`src/DeskPal/TourWindow.cs:18-227`, `src/DeskPal.Core/Tour.cs:15-34`).
- **Control Approval Card (`ApprovalCardWindow`)**: `440×250` DIP always-on-top card in bottom-right work area (`16` DIP margin) asking `"Allow"` or `"Not now"` (`Esc`) when an external app requests control (`src/DeskPal/ApprovalCardWindow.cs:14-101`).

---

## 5. Scheduler, Exercises, Goals, Streaks & Limits

- **Scheduler timing & holds (`NudgeScheduler`, `CallMonitor`, `ShellBusyStateProvider`)**:
  - Scheduler ticks every `5 s` (`src/DeskPal/App.xaml.cs:193`); busy & call monitor polls every `30 s` (`src/DeskPal/App.xaml.cs:199`).
  - Machine holds (`75 s` renewable): `call` (microphone or webcam active in Windows `CapabilityAccessManager\ConsentStore`, excluding Desk Pal itself) (`src/DeskPal/RegistryCallDetector.cs:9-50`, `src/DeskPal.Core/CallMonitor.cs:11-21`), `dnd` (`SHQueryUserNotificationState == 6`), and `fullscreen` (`SHQueryUserNotificationState` in `{2, 3, 4}`) (`src/DeskPal/FocusState.cs:17-21`, `src/DeskPal/App.xaml.cs:378-382`). Machine holds are never saved to `state.json` (`src/DeskPal.Core/NudgeScheduler.cs:17,232`).
  - `DayKind` priority order when multiple states overlap: `NudgeShowing` > `AllOff` > `Paused` > `Focus` > `OutsideHours` > `InCall` > `DoNotDisturb` > `FullScreen` > `OtherHold` > `Running`; additional simultaneous holds show as `"+N more"` with tooltip listing reasons (`src/DeskPal.Core/DayState.cs:5-17,100-113`, `src/DeskPal/HomeInfo.cs:72-76`).
  - **Grid alignment**: Scheduled reminders align to multiples of their interval counted from `WorkingHours.Start` (`src/DeskPal.Core/NudgeScheduler.cs:639-645`).
  - **Merge window (`5 min`)**: Hourly water due within `5 min` of a stretch merges into one combined nudge; hourly water waits if a stretch is due within `5 min` (`src/DeskPal.Core/NudgeScheduler.cs:5,326-346`).
  - **Anti-spam limits**: Minimum gap between visible nudges `MinGap = 10 min`; hourly cap `MaxVisiblePerHour = 2` within `BudgetWindow = 1 hour` (`src/DeskPal.Core/NudgeScheduler.cs:6,9,10,335-337,432-436`).
  - **Snooze**: Creates a `10 min` `snooze` hold and keeps the snoozed kind pending (`src/DeskPal.Core/NudgeScheduler.cs:7,606-625`).
  - **Long call trigger**: Ending a call hold that lasted `>= 20 min` (`LongCall`) while `MovementEnabled == true` queues an immediate post-call stretch nudge (`src/DeskPal.Core/NudgeScheduler.cs:8,423-429`).
  - **Sit/Stand posture prompt**: Attached to scheduled non-long-call stretch nudges when `SitStandEnabled == true` and `SitStandMinutes` (with `5 min` slack) has elapsed since the previous prompt (`src/DeskPal.Core/NudgeScheduler.cs:22,678-684`).
  - **Eye cue (`EyeCuePillWindow`)**: Silent and outside the hourly nudge budget; suppressed if a nudge is open, any hold is active, or a stretch/water break is pending (`src/DeskPal.Core/NudgeScheduler.cs:354-362`).
  - **Day log cap**: Up to `MaxLogEntries = 300` `BreakLog` entries and `300` `HoldSpan` entries per day (`src/DeskPal.Core/NudgeScheduler.cs:48,421,593`).
- **Stretch & Exercise Library (`StretchLibrary`, `Strings.resx`)** (`src/DeskPal.Core/StretchLibrary.cs:23-58`, `src/DeskPal.Core/Strings.resx:15-88`):
  - `8` stretches cycling without repeating consecutive `BodyArea`:
    1. `Overhead reach` (`Upper back`, `30 s`)
    2. `Side bend` (`Torso`, `30 s`)
    3. `Shoulder shrug` (`Shoulders`, `20 s`)
    4. `Neck roll` (`Neck`, `30 s`)
    5. `Seated twist` (`Spine`, `40 s`)
    6. `Wrist stretch` (`Wrists`, `30 s`)
    7. `Hip flexor stretch` (`Hips`, `60 s`)
    8. `Calf raises` (`Legs`, `30 s`)
  - `Walk` replaces `Stretch` once `StretchesCompleted >= WalkAfterStretches` (when `WalkAfterStretches > 0`) (`src/DeskPal.Core/NudgeScheduler.cs:141,576-577,671`).
  - Note: `NudgeKind.Breathe` (`60 s` timed exercise) exists in `Models.cs` and `NudgeScheduler.cs`, but no scheduler timer, command, or UI button triggers `Breathe` (`src/DeskPal.Core/Models.cs:3`, `src/DeskPal.Core/NudgeScheduler.cs:21,395,706`).
- **Water Logging (`WaterTracking`, `NudgeScheduler`)**:
  - One glass click adds `250 ml` (`GlassMl`); `LogWater` clamps individual entries to `50–1,000 ml` (`MinLogMl`–`MaxLogMl`) and caps daily total at `10,000 ml` (`DayCapMl`); `UndoWater` pops from an in-memory session stack (`src/DeskPal.Core/Settings.cs:201-207`, `src/DeskPal.Core/NudgeScheduler.cs:108-137`).
- **Daily Goals, Care Points & Streaks (`DailyGoals`, `NudgeReward`, `Streaks`)**:
  - **Daily Goals**: `(End - Start)` minutes (minus `60` away minutes if work day `>= 360 min` / 6 hours), divided by each enabled reminder's interval (minimum `1` if enabled, `0` if disabled) (`src/DeskPal.Core/DailyGoals.cs:7-18`).
  - **Care Points**: Base `10` points (`* completion` share `0..1` for timed stretches), `+5` full-countdown bonus when timed completion `>= 1.0`, `* 0.5` if snoozed, rounded away from zero (`src/DeskPal.Core/NudgeReward.cs:7-17`). Test nudges earn `0` points (`src/DeskPal.Core/NudgeScheduler.cs:570`).
  - **Streaks (`StreakBook`)**: Keeps up to `MaxDays = 800` days of `DayRecord` history; computes current and best streaks for `Stretch`, `Eyes`, `Walk`, and `All`. Non-working days and days paused by the user are marked `Relaxed` (count toward streaks if met, never break streaks if missed); unrecorded days and today never break streaks. New bests celebrate starting at `>= 3` days (`src/DeskPal.Core/Streaks.cs:103-114,291-343`, `src/DeskPal.Core/NudgeScheduler.cs:464`).
  - **Compliance Score**: `0–100` average clamped completion ratio across active goals (`Stretch`, `Eyes`, `Walk`) (`src/DeskPal.Core/Streaks.cs:140-154`).

---

## 6. Settings Reference (`settings.json`), Backup & Revert

### `DeskPalSettings` Keys, Defaults & Constraints (`src/DeskPal.Core/Settings.cs:15-160`)
- `SettingsVersion` (`int`, current `4`): Migrates old `StretchMinutes == 40` -> `30`, old `CrashReports == Ask` -> `Always` (+ sets `CrashNoticePending = true`), and `< 4` `Appearance.Accent == Windows` -> `MidnightInk` (`src/DeskPal.Core/Settings.cs:15,112-124`).
- **Reminders**:
  - `MovementEnabled` (`bool`, default `true`) (`src/DeskPal.Core/Settings.cs:36`).
  - `StretchMinutes` (`int`, default `30`; UI presets `[20, 30, 45, 60]` + Custom `NumberBox` clamped to `15..120` min) (`src/DeskPal.Core/Settings.cs:17-19,24,37,90`, `src/DeskPal/SettingsPage.xaml.cs:223-229,1201-1208`).
  - `EyesEnabled` (`bool`, default `true`) (`src/DeskPal.Core/Settings.cs:38`).
  - `EyesMinutes` (`int`, default `20`; choices `[20, 30]`) (`src/DeskPal.Core/Settings.cs:20,25,39,103`).
  - `Water` (`WaterMode`, default `WithBreaks`; choices `WithBreaks`, `Hourly` (`60 min`), `Off`) (`src/DeskPal.Core/Settings.cs:11,23,40`).
  - `WaterGoalMl` (`int`, default `2000`; choices `[1500, 2000, 2500, 3000]`) (`src/DeskPal.Core/Settings.cs:28-29,42`).
  - `WalkAfterStretches` (`int`, default `3`; `0` = off, choices `[2, 3, 4]`) (`src/DeskPal.Core/Settings.cs:21,26,44`).
  - `SitStandEnabled` (`bool`, default `false`) (`src/DeskPal.Core/Settings.cs:45`).
  - `SitStandMinutes` (`int`, default `30`; choices `[30, 45, 60]`) (`src/DeskPal.Core/Settings.cs:22,27,46`).
  - `ResetRemindersToRecommended()` resets all 5 reminders and `WaterGoalMl` (`src/DeskPal.Core/Settings.cs:148-159`, `src/DeskPal/SettingsPage.xaml.cs:261-270`).
- **Working Hours (`WorkingHours`)**:
  - `Days` (`DayOfWeek[]`, default `Monday`–`Friday`) (`src/DeskPal.Core/Settings.cs:5-6`).
  - `Start` (`TimeOnly`, default `09:00`), `End` (`TimeOnly`, default `17:30`); UI `TimePicker` uses 24-hour clock in `5`-minute steps and rejects `End <= Start` (`src/DeskPal.Core/Settings.cs:7-8`, `src/DeskPal/SettingsPage.xaml.cs:1326-1375`).
  - `Reset working hours` button restores default days and `09:00–17:30` (`src/DeskPal/SettingsPage.xaml.cs:1393-1408`).
- **Appearance (`AppearanceSettings`)** (`src/DeskPal.Core/AppearanceSettings.cs:3-57`, `src/DeskPal/SettingsPage.xaml.cs:572-611`):
  - `Theme`: `System` (default), `Light`, `Dark`.
  - `Accent`: `MidnightInk` (default), `Windows`, `Blue`, `Teal`, `Violet`, `Rose`, `Orange` (`src/DeskPal/Appearance.cs:430-438`).
  - `Material`: `Mica` (default), `Acrylic`, `Solid` (falls back to `Solid` in High Contrast or pre-Win11 builds `< 22000` for Chrome windows) (`src/DeskPal/Appearance.cs:298,344`).
  - `Corners`: `Rounded` (default, `8`/`4` px), `Square` (`0`/`0` px), `ExtraRound` (`12`/`8` px) (`src/DeskPal/Appearance.cs:173-185`).
  - `Density`: `Standard` (default, `16,12` pad / `8` spacing), `Comfortable` (`20,16` pad / `12` spacing), `Compact` (`12,6` pad / `4` spacing) (`src/DeskPal/Appearance.cs:187-199`).
  - `TextStep`: `-1` (`Smaller`) to `+3` (`Largest`), default `0` (`+1 px` per step on base size, min `8 px`) (`src/DeskPal.Core/AppearanceSettings.cs:15-16,24`, `src/DeskPal/Appearance.cs:151,167-171`).
  - `Motion`: `FollowWindows` (default), `Reduced` (chrome duration capped at `120 ms`), `Off` (`0 ms`); normal chrome capped at `333 ms` (`433 ms` when opening at `1.3×`) (`src/DeskPal/Motion.cs:12-40`).
  - `Reset appearance` button restores `AppearanceSettings` defaults (`src/DeskPal/SettingsPage.xaml.cs:600-610`).
- **Nudge, Avatar, Tray & Sound Settings**:
  - `UseNudgeCard` (`bool`, default `true`; `false` uses Windows toast) (`src/DeskPal.Core/Settings.cs:61`, `src/DeskPal/SettingsPage.xaml.cs:277-278`).
  - `HideNudgeSeconds` (`int`, default `20`; choices `[10, 20, 30, 60]`) (`src/DeskPal.Core/Settings.cs:30-31,63`).
  - `AvatarStyle` (`string`, default `"flat"`; `"flat"`, `"soft3d"`, `"3d"`) (`src/DeskPal.Core/Settings.cs:49`, `src/DeskPal/SettingsPage.xaml.cs:284-286`).
  - `AnimateTray` (`bool`, default `true`) (`src/DeskPal.Core/Settings.cs:64`).
  - `InteractionSounds` (`bool`, default `true`) (`src/DeskPal.Core/Settings.cs:65`).
  - `SproutStage` (`int`, default `2`; clamped `1..4` on Garden shelf, not exposed as a UI setting) (`src/DeskPal.Core/Settings.cs:60`, `src/DeskPal.Core/RoomLayouts.cs:54`).
- **Language**:
  - `Language` (`string`, default `""` = follow Windows) (`src/DeskPal.Core/Settings.cs:51`).
  - `PendingLanguageRevert`, `PendingLanguageRevertAt`, `PendingLanguageRevertText`: revert state for the 30-second confirmation window (`src/DeskPal.Core/Settings.cs:54-57`, `src/DeskPal.Core/LanguageRevert.cs:23-56`).
- **Automation Portal & Control**:
  - `ShareEventsWithAutomationPortal` (`bool`, default `false`) (`src/DeskPal.Core/Settings.cs:72`).
  - `AllowExternalControl` (`bool`, default `false`) (`src/DeskPal.Core/Settings.cs:73`).
  - `ApprovedControlApps` (`List<string>`, max `MaxApprovedApps = 20`, entries `"pkg:<package family>"` or exe path `<= 1024` chars; oldest entry removed when full) (`src/DeskPal.Core/Settings.cs:71,75,139-143`, `src/DeskPal/AutomationPortalLink.cs:126`).
  - Removing an app in Settings uses `RemoveUndoModel` (`8 s` undo window, `Ctrl+Z`, commits on expiry or leaving Settings, abandons without deleting on app exit) (`src/DeskPal.Core/RemoveUndoModel.cs:34-147`, `src/DeskPal/SettingsHub.cs:18-40`, `src/DeskPal/SettingsPage.xaml.cs:108-206`).
- **Privacy, Pro, Look & Tray Tiles**:
  - `CrashReports` (`CrashReportingMode`, default `Always`; `Never` disables reporting; retired `Ask` migrates to `Always`) (`src/DeskPal.Core/Settings.cs:66,118`, `src/DeskPal.Core/CrashReportGate.cs:6-16`).
  - `CrashNoticePending` (`bool`, default `false`, set on migration from `Ask`) (`src/DeskPal.Core/Settings.cs:68,118`).
  - `Pro` (`ProLicenceRecord`: `TrialStartedAt`, `StoreOwned`, `StoreCheckedAt`, `EndingToastShown`, `ExpirySummaryShown`) (`src/DeskPal.Core/ProLicence.cs:21-31`).
  - `Look` (`LookSettings`: `BloopColour`, `Hat`, `Pot`, `Character`) (`src/DeskPal.Core/Customisation.cs:24-44`).
  - `TrayTiles` (`TrayTileSettings`: `Order`, `Hidden`, `Columns` `2–4` default `3`, `Rows` `1–4` default `2`) (`src/DeskPal.Core/TrayTileSettings.cs:5-27`).
- **Settings UI Navigation, Revert, Export & Import**:
  - **Search & Sections**: `Ctrl+F` search filters cards by label/option/accessible text; sidebar list collapses to a `ComboBox` below `680` DIPs (`src/DeskPal/SettingsPage.xaml.cs:327-479`).
  - **Revert bar**: Every Settings edit saves live; `SettingsSession` captures a visit baseline (`settings.revert.json`, valid for `1 hour` across restarts) so clicking `Revert` restores all portable preferences (crash reports that are off stay off, and the bar says so; the language, external control, approved apps and sharing with Automation Portal are not reverted) (`src/DeskPal.Core/SettingsSession.cs:11-64`, `src/DeskPal/SettingsPage.xaml.cs:75-149`).
  - **Export / Import (`SettingsTransfer`)**: Suggested filename `DeskPal-settings.json`; format `"deskpal-settings"`, version `1`, max `256 KB` (`MaxFileBytes`) (`src/DeskPal.Core/SettingsTransfer.cs:15-17`, `src/DeskPal/SettingsPage.xaml.cs:900`). Excludes `Language`, `PendingLanguageRevert*`, `Pro`, `ShareEventsWithAutomationPortal`, `AllowExternalControl`, and `ApprovedControlApps` (`src/DeskPal.Core/SettingsTransfer.cs:11-12,43-64`). Export never overwrites non-empty files (uses `name (N).json`) (`src/DeskPal.Core/SettingsTransfer.cs:332-380`). Import never upgrades `CrashReports` from `Never` to `Always`, ignores Pro `Look` colour/hat/pot when Pro is locked, writes a backup `settings.before-import-<stamp>.json` (keeping up to `5`), and rolls back if saving fails (`src/DeskPal.Core/SettingsTransfer.cs:18,87-126,218-325`, `src/DeskPal/SettingsPage.xaml.cs:916-984`).

---

## 7. Localization, Privacy / Crash Reporting & External Integrations

- **20 Shipped UI Languages** (`src/DeskPal.Core/SupportedLanguages.cs:10-32`):
  `en-US` (English, fallback), `es-ES` (Spanish), `de-DE` (German), `fr-FR` (French), `pt-BR` (Portuguese Brazil), `it-IT` (Italian), `nl-NL` (Dutch), `pl-PL` (Polish), `tr-TR` (Turkish), `ja-JP` (Japanese), `ko-KR` (Korean), `zh-Hans` (Chinese Simplified), `ru-RU` (Russian), `zh-Hant` (Chinese Traditional), `ar-SA` (Arabic — enables `FlowDirection.RightToLeft`, `src/DeskPal/Loc.cs:20`), `hi-IN` (Hindi), `id-ID` (Indonesian), `vi-VN` (Vietnamese), `th-TH` (Thai), `sv-SE` (Swedish).
  - `LanguageList` resolves startup Windows language (distinguishing Simplified vs Traditional Chinese for `TW`/`HK`/`MO`/`Hant`) (`src/DeskPal.Core/LanguageList.cs:15-51`), orders the user's own language + English + divider + remaining languages A–Z (`src/DeskPal.Core/LanguageList.cs:55-69`), and picks region-matched flags across `36` flag codes (`src/DeskPal.Core/LanguageList.cs:73-115`).
- **Crash Reporting (`CrashReporting`, `CrashSentryScrubber`)**:
  - Uses Sentry (`Sentry` `6.12.1`, EU ingest DSN `o4512289248706560.ingest.de.sentry.io`) with `SendDefaultPii = false`, `IsEnvironmentUser = false`, `ServerName = ""`, `AutoSessionTracking = false`, `SendClientReports = false`, `ReportAssembliesMode = ReportAssembliesMode.None`, `EnableLogs = false`, `TracesSampleRate = 0`, `MaxBreadcrumbs = 50` (each truncated to `200` chars), `ShutdownTimeout = 2 s`, performance transactions dropped (`SetBeforeSendTransaction(_ => null)`), and Sentry feedback dropped (`SetBeforeSendFeedback(_ => null)`) (`src/DeskPal/DeskPal.csproj:107`, `src/DeskPal/CrashReporting.cs:19`, `src/DeskPal/CrashSentryScrubber.cs:16-55`).
  - `BeforeSend` (`CrashSentryScrubber.FilterBeforeSend` / `Scrub`) clears `ServerName`, `User`, `Request`, `Modules`, `DebugImages`, `Device` identifiers (`Name`, `DeviceUniqueIdentifier`, `Timezone`, `BootTime`), and non-`os`/`runtime` contexts, retains only `log-tail.txt` (redacted last `200` lines of `logs\deskpal.log`), and replaces the rest of a line from its first path, share, `file:` address or encoded path (`<path>`) or document name (`<file>.ext`), plus user/machine/domain names, e-mail addresses (`<email>`), and IPv4/IPv6 addresses (`<ip>`), in messages, breadcrumbs, the names and values of tags and extras, mechanism fields and the fingerprint; texts over `16 KB` are cut (`<cut>`), the log tail keeps its last `64 KB`, and a text that cannot be cleaned becomes `<removed>` (`src/DeskPal/CrashSentryScrubber.cs`, `src/DeskPal.Core/CrashReportRedactor.cs`).
  - `Never` never initializes Sentry and clears `CrashReports\pending` and every `CrashReports\Outbox*` folder of its own (`CrashReportCache.RemoveAll`). Pending files (from retired `Ask` mode) are capped at `10` files and `512 KB` each (`src/DeskPal.Core/CrashReportGate.cs:48-49`). Reports are retained in Sentry for `90` days (`PRIVACY.md`).
- **Deep Links (`deskpal:`)** (`src/DeskPal.Core/Integration/DeskPalLink.cs:4-51`, `src/DeskPal.Core/DeskPalRoutes.cs:281-295`):
  - Only the `open` verb is supported (`deskpal:open?page=<page>[&section=automation]`); unsupported verbs or unknown pages fall back to `home`.
  - Supported `page` values: `home`, `today`, `bloop`, `garden`, `settings` (optional `section=automation`), `about`.
- **Automation Portal Event Forwarding** (`src/DeskPal/AutomationPortalLink.cs:24-56,165-197`, `src/DeskPal.Core/Integration/AutomationPortalClient.cs:15-150`, `src/DeskPal.Core/Integration/DeskPalEvents.cs:9-230`):
  - Connects to Automation Portal (`34458MindtheApp.AutomationPortal_24e29cj9741rt`, Store ID `9PB9C8FHG105`) on named pipe `AutomationPortal-<SID>` (`150 ms` connect timeout, `3 s` reply timeout, `256 KB` max reply, `5 min` capability cache, bounded queue size `32`; off-screen runs never connect).
  - Emits 9 JSON events when `ShareEventsWithAutomationPortal == true`: `deskpal.break.started`, `deskpal.break.done`, `deskpal.break.skipped`, `deskpal.focus.on`, `deskpal.focus.off`, `deskpal.pause.on`, `deskpal.pause.off`, `deskpal.goal.reached`, `deskpal.day.summary`.
  - Loop guard drops events with `cause == "external"`; rate-limited to `1` event per event name every `60 s` (`EventGate.MinInterval`); failed/absent sends increment `EventsSkippedToday` (`src/DeskPal.Core/Integration/DeskPalEvents.cs:57-74`, `src/DeskPal.Core/Integration/AutomationPortalClient.cs:114-146`).
- **External Control Pipe (`DeskPal-<SID>`)** (`src/DeskPal.Core/Integration/ControlPipeServer.cs:10-150`, `src/DeskPal.Core/Integration/ControlProtocol.cs:7-174`, `src/DeskPal.Core/Integration/ControlService.cs:21-179`):
  - Named pipe `DeskPal-<SID>` (plus `-<8 hex>` for debug data roots), `CurrentUserOnly`, max `64 KB` request line, `10 s` read timeout, `45 s` handle timeout, max `8` concurrent requests (`src/DeskPal.Core/Integration/ControlPipeServer.cs:12-16`, `src/DeskPal.Core/Integration/PipeLines.cs:16-26`).
  - Contract `v: 1` JSON commands:
    - Read-only (allowed without `AllowExternalControl` or per-app approval): `ping`, `status`, `open` (`page`, optional `section`).
    - State-changing (requires `AllowExternalControl == true` + caller identity + `ApprovalCardWindow` approval, `30 s` wait, `10 min` denied cooldown): `break.start` (`kind`: `stretch|water|eyes|walk`), `focus.on` (`minutes`: `5–120`, default `25`), `focus.off`, `pause` (`minutes`: `5–480`, default `30`), `resume`.
  - Rate limits: max `20` state-changing commands per `1 min`, and minimum `5 min` gap between external `break.start` commands (`src/DeskPal.Core/Integration/ControlService.cs:25-27,93-101`).
