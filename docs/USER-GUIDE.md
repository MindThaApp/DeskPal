# Desk Pal User Guide

Desk Pal is a Windows desktop wellbeing companion that lives in the system tray (notification area) and nudges you to stretch, rest your eyes, drink water, and stand or walk during your workday. All schedules, counters, and preferences are stored locally on your PC with no account required.

---

## 1. Getting Started & System Tray

When Desk Pal starts, it runs in the background from the notification area:

- **Left-click** the tray icon to open the **Quick Panel** (`QuickPanelWindow`).
- **Right-click** the tray icon to open the **Tray Menu** (`TrayMenuWindow`).
- **Double-click** the tray icon to open the main Desk Pal window.
- **Hover** over the tray icon to see the next scheduled reminder, an active pause/hold reason, or pause end time.

Closing the main window hides it back to the tray so reminders keep running. To quit completely, choose **Exit** from the Tray Menu.

Desk Pal runs as a single instance per user profile and supports the `deskpal:` URI scheme (`open` page links such as `deskpal://open?page=today` or `deskpal://open?page=settings&section=automation`).

---

## 2. Break Reminders & Smart Scheduling

Configure all reminder intervals under **Settings › Reminders** (`Ctrl+,`):

| Reminder | Default | Options | Notes |
|---|---|---|---|
| **Movement / Stretch** | Every `30` min | `20`, `30`, `45`, `60` min, or custom `15–120` min | Rotates through 8 guided stretches by body area (`Overhead Reach`, `Side Bend`, `Shoulder Shrug`, `Neck Roll`, `Seated Twist`, `Wrist Stretch`, `Hip Flexor`, `Calf Raises`; `20–60` s each). |
| **Walk escalation** | After `3` stretches | `2`, `3`, `4` stretches, or `Off` | Suggests a short walk after completing the configured number of desk stretches. |
| **Eyes (20-20-20)** | Every `20` min | `20`, `30` min, or `Off` | Displays a non-focus-stealing `20`-second countdown corner pill (`EyeCuePillWindow`) that fades out when finished or dismisses when clicked. |
| **Hydration (Water)** | With breaks | `With breaks`, `Hourly` (`60` min), or `Off` | Daily goal choices: `1500`, `2000` (default), `2500`, or `3000` ml. One glass logs `+250` ml (with a 5-second **Undo** link). |
| **Sit / Stand** | `Off` | `30`, `45`, `60` min | Optional posture-alternation prompt for standing desks. |

You can reset all reminder timings back to recommended defaults with **Reset reminders to recommended** in Settings.

### Reminder Presentation & Actions

Choose between two presentation styles in **Settings › Appearance › Reminder style**:

- **Reminder card** (default): A compact corner card next to Bloop that never steals keyboard focus. Auto-hides after `10`, `20` (default), `30`, or `60` seconds if left idle.
  - **Done** (`Enter`): Completes the break (staying for timed stretches earns bonus care points and a celebration).
  - **Snooze** (`Esc`): Snoozes for `10` minutes.
  - **More (`...`) › Skip this one**: Skips the current nudge.
- **Windows toast**: Native Windows notification with **Start**, **Snooze 10 min**, and **Skip** action buttons.

### Working Hours & Automatic Holds

- **Working hours** (**Settings › Working hours**): Default Monday–Friday, `09:00–17:30` (24-hour clock). Outside working hours or on non-working days, reminders stay quiet.
- **Smart holds**: Desk Pal automatically holds nudges during Windows Focus Assist / Do Not Disturb, full-screen apps, and active calls (and offers a long-call stretch prompt if a call runs `20+` minutes).
- **Anti-stacking**: Nearby reminders within a `5`-minute window merge cleanly, with a `10`-minute minimum gap and at most `2` visible nudges per hour.

---

## 3. Bloop Companion & Garden

### Bloop Styles & Interactions (`Bloop` page, `Ctrl+3`)

Choose how Bloop looks on the **Bloop** page or in the **Tray Menu › Bloop style**:

- **Flat** (default): Clean 2D illustration.
- **Soft 3D**: Rounded, glossy render.
- **3D (beta)**: Live hardware-accelerated viewport where Bloop reacts to pointer taps, holds, and strokes, and performs time-of-day idle animations (morning stretch, afternoon yawns, late-night nod off, and occasional spins).

Toggle **Bloop sounds** (interaction audio) on the **Home** page, **Bloop** page, **Quick Panel**, or **Settings**.

### Customisation & Desk Pal Evolution (`Ctrl+5`)

On the **Bloop** page, anyone can preview Bloop colours, hats, and Sprout pot styles. Saving and applying a custom look across the app is unlocked with **Desk Pal Evolution** (Pro). All core reminders, streaks, hydration tracking, and weekly trends remain free.

### Garden (`Garden` page, `Ctrl+4`)

**Sprout**, your desk plant companion, sits beside Bloop on the Home stage and reacts when tapped in 3D. The **Garden** page displays all four Sprout stages as a gallery:

1. **Seedling**
2. **Young**
3. **Bushy**
4. **Bloom**

The **Garden** page highlights your stored stage and includes **Stretch now** and **Go to Today** quick actions.

---

## 4. Home, Today & Weekly Trends

### Home (`Ctrl+1`)

- Displays a time-of-day greeting, **Next up** reminder and active holds, **Done today** summary with daily compliance score (`0–100`), **Water** glass logger (`+250` ml with 5 s **Undo**), and **Streaks** (overall and per-goal current/best runs).
- Quick action buttons let you start a stretch, trigger an eye break, pause for `30` minutes / `1` hour / until tomorrow, or jump straight to **Settings** (`Ctrl+,`).
- When a previous week's history is recorded, Home shows a **Weekly recap** card and **Last week** link.

### Today & Weekly Trends (`Ctrl+2`)

The **Today** page shows **Next up**, **Done today** counts (stretches, eye breaks, walks), and the **Weekly trends** view:

- **7-day summary KPIs**:
  - **7-day average** compliance score and week-over-week delta.
  - **Best day** in the last 7 days.
  - **Current streak** and compliant day count.
- **7-day compliance bar chart**: Daily compliance bars with per-day tooltips and accessible summaries (including relaxed/off-day markers).
- **7-day break breakdowns**: Progress across **Posture**, **Eyes**, **Walks**, and **Hydration**.

---

## 5. Quick Panel & Tray Menu

### Quick Panel (Left-Click Tray Icon)

- **Status & progress rings**: Shows next reminder / active holds and circular progress rings for **Stretches**, **Eye breaks**, **Walks**, and **Water** (when water reminders are enabled). Clicking the **Water** ring logs `+250` ml and reveals a 5-second **Undo** link.
- **Quick-action tiles**: Default grid includes **Stretch**, **Eye break**, **Pause 30 min** (or **Resume**), and **Log water**. Press `Enter` to invoke the first visible tile.
- **Edit tiles**: Click **Edit tiles** (or right-click the tile area) to:
  - **Hide / Show** individual tiles (at least one tile stays visible).
  - **Reorder** tiles with **Earlier** / **Later** buttons or `Ctrl+Left` / `Ctrl+Up` and `Ctrl+Right` / `Ctrl+Down`.
  - **Resize** the grid between `2–4` columns and `1–4` rows.
  - Press `Esc` (or click **Done**) to leave edit mode.

### Tray Menu (Right-Click Tray Icon)

- Info header with greeting, next reminder, active holds, and today's counts.
- Actions: **Open Desk Pal**, **Stretch now**, **Pause** (`30 minutes`, `1 hour`, `Until tomorrow`, plus **Resume** when paused), **Bloop style** (`Flat`, `Soft 3D`, `3D (beta)`), **Animate tray icon**, **Crash reports**, **Send feedback**, **Settings**, and **Exit**.

---

## 6. Command Palette & Keyboard Shortcuts

Open the **Command Palette** from the main window with `Ctrl+K`, `Ctrl+Shift+P`, or the **Search** item at the top of the navigation pane. Type to filter by command title or keyword, move with `Up` / `Down`, run with `Enter`, and close with `Esc`.

Available palette commands include:
- Page navigation (`Home`, `Today`, `Weekly trends`, `Bloop`, `Garden`, `Desk Pal Evolution`, `About`, `Settings`)
- Direct jumps to every Settings section (`Reminders`, `Working hours`, `Appearance`, `Language`, `Automation Portal`, `Privacy`, `Backup`)
- Quick actions (`Stretch now`, `Eye break`, `Pause 30 min` / `Resume`, `Pause 1 hour`, `Pause until tomorrow`, `Log water`, `Sounds on/off`, `Explore Desk Pal` tour, `What's new`, `Send feedback`)

### Keyboard Shortcuts Reference

| Context | Shortcut | Action |
|---|---|---|
| Main window | `Ctrl+1` | Open **Home** |
| Main window | `Ctrl+2` | Open **Today** (and Weekly Trends) |
| Main window | `Ctrl+3` | Open **Bloop** |
| Main window | `Ctrl+4` | Open **Garden** |
| Main window | `Ctrl+5` | Open **Desk Pal Evolution** |
| Main window | `Ctrl+6` | Open **About** |
| Main window | `Ctrl+,` | Open **Settings** |
| Main window | `Ctrl+K` or `Ctrl+Shift+P` | Open **Command Palette** |
| Settings page | `Ctrl+F` | Focus **Settings search** |
| Nudge card | `Enter` | Mark **Done** |
| Nudge card | `Esc` | **Snooze** (`10` minutes) |
| Quick Panel | `Enter` | Run first visible tile |
| Quick Panel (edit mode) | `Ctrl+Left` / `Ctrl+Up` | Move selected tile earlier |
| Quick Panel (edit mode) | `Ctrl+Right` / `Ctrl+Down` | Move selected tile later |
| Quick Panel (edit mode) | `Esc` | Exit tile edit mode |
| Explore Desk Pal tour | `Enter` / `Esc` | Advance / Skip tour |

---

## 7. Settings Search, Appearance, Accessibility & Language

### Settings Search & Sections

In **Settings** (`Ctrl+,`), use the left section list to jump to any group (`Reminders`, `Working hours`, `Appearance`, `Language`, `Automation Portal`, `Privacy`, `Desk Pal Evolution`, `Backup`, `Help`) or press `Ctrl+F` to search across labels, toggles, number inputs, time pickers, language names, and accessible descriptions. Clicking a filtered-out section in the sidebar clears the active search and scrolls straight to it.

### Appearance, High Contrast & Reduced Motion

Under **Settings › Appearance**:

- **Theme**: `System`, `Light`, or `Dark`.
- **Accent**: `Windows`, `Blue`, `Teal`, `Violet`, `Rose`, or `Orange`.
- **Material**: `Mica`, `Acrylic`, or `Solid`.
- **Corners**: `Rounded`, `Square`, or `Extra round`.
- **Density**: `Standard`, `Comfortable`, or `Compact`.
- **Text size**: `Smaller` (`-1`) through `Largest` (`+3`), stacked on top of Windows text scaling.
- **Motion**:
  - **Follow Windows**: Respects the Windows *Animation effects* setting.
  - **Reduced**: Caps chrome transitions at `120` ms.
  - **Off**: Snaps chrome immediately (`0` ms) and keeps Bloop idle animations to quiet facial expressions.
- **High Contrast**: Automatically detected from Windows High Contrast themes; switches chrome surfaces and title bars to high-contrast solid system colours while leaving companion art untouched.

### Language & Backup

- **Language** (**Settings › Language**): Supports `20` languages (`Follow Windows` by default). Switching displays a confirmation prompt (`LanguageKeepWindow`) and automatically reverts to the previous language if not confirmed.
- **Backup** (**Settings › Backup**): Export your settings to a `.json` file or import a saved `.json` file (Desk Pal backs up your previous settings locally before applying an import).

---

## 8. Focus Pause & Automation Portal Pipe Integration

Desk Pal integrates with Automation Portal and local scripts over user-scoped Windows named pipes (`PipeOptions.CurrentUserOnly`, one UTF-8 JSON line per request/reply). See [DESKPAL-PIPE-CONTRACT.md](DESKPAL-PIPE-CONTRACT.md) for the full wire schema.

- **Share events** (**Settings › Automation Portal › Share events with Automation Portal**, off by default): Sends wellbeing events (`deskpal.break.started`, `deskpal.break.done`, `deskpal.break.skipped`, `deskpal.focus.on`, `deskpal.focus.off`, `deskpal.pause.on`, `deskpal.pause.off`, `deskpal.goal.reached`, `deskpal.day.summary`) to `AutomationPortal-<SID>` with a `150` ms timeout (never launching Automation Portal; skipped events are counted in Settings). Payloads contain counts and timestamps only — never window titles or personal text.
- **External control** (**Settings › Automation Portal › Allow Automation Portal and other apps to control Desk Pal**, off by default): Listens on `DeskPal-<SID>`:
  - Read-only commands (`ping`, `status`, `open`) always work.
  - State-changing commands (`break.start`, `focus.on` `5–120` min, `focus.off`, `pause` `5–480` min, `resume`) require the external-control toggle to be on plus a one-time user confirmation via the **Approval Card** (`ApprovalCardWindow`). Approved apps can be removed at any time in **Settings › Automation Portal**.
  - **Focus mode** (`focus.on` / `focus.off`) holds nudges while active and delivers due reminders once focus ends.

---

## 9. Troubleshooting & Local Data Paths

- **Default data directory**: `%APPDATA%\DeskPal\`
  - `settings.json` — user preferences, reminder intervals, appearance, and approved control apps
  - `state.json` — daily counters, holds, streak history, and window layout
  - `logs\deskpal.log` — append-only diagnostic log
- **Open data folder**: Go to **About** (`Ctrl+6`) and click **Open data folder**.
- **Isolated test / debug profile**: Set the `DESKPAL_DEBUG_DATA_DIR` environment variable to point Desk Pal at a separate directory without modifying your real profile (debug flags also default to `%APPDATA%\DeskPal\debug\`).
- **Crash reporting** (**Settings › Privacy**): Enabled by default (opt-out) and can be switched off at any time in **Settings › Privacy** or the **Tray Menu › Crash reports** row (which also deletes any cached or pending crash reports). Reports are sent only when a crash or error occurs; nothing is sent when Desk Pal starts or closes. If the saved choice cannot be read (settings file locked, damaged or incomplete), reports are off and the card says why. Each report carries the redacted error, stack trace, OS/runtime info, redacted breadcrumbs, and up to the last `200` lines of `logs\deskpal.log` (`log-tail.txt`), with everything from the first path or file name on a line to its end, user/PC names, e-mail addresses, IPs, device IDs, and loaded module lists stripped by `CrashReportRedactor` and `CrashSentryScrubber`. Reports are processed by Sentry (EU region) and kept for **90 days** before automatic deletion. See [PRIVACY.md](../PRIVACY.md).
