# DeskPal Flyout, Overlay & Teardown Rules

This document defines the shared `Portal.Shell.Flyouts` light-dismiss and ghost-free teardown contract for every tray flyout, popup, overlay, card, and toast in DeskPal.

## 1. Shared `Portal.Shell.Flyouts` Components

- **Core state & registry (`src/DeskPal.Core/Shell/Flyouts/LightDismissFlyoutState.cs`):**
  - `LightDismissFlyoutState` — deterministic lifecycle state machine (`Hidden -> Showing -> Open -> Hiding -> Hidden` and terminal `Closed`), generation counter for rapid open/close safety, tray-click toggle grace (`TrayToggleGraceMs = 400`), companion settle window (`DefaultCompanionSettleMs = 300`), and system-event dismissal rules.
  - `FlyoutInstanceRegistry` — process-wide single-instance guard (`FlyoutInstanceRegistry.Shared`) that dismisses any active light-dismiss flyout before opening another, and supports fleet-wide `DismissAll(reason)`.
- **WinUI 3 / Win32 controller (`src/DeskPal/Shell/Flyouts/`):**
  - `LightDismissWindow` — base `Window` subclass exposing `LightDismissFlyoutController`.
  - `LightDismissFlyoutController` — handles `SetForegroundWindow` activation, `WM_ACTIVATE` (`WA_INACTIVE`) + `Window.Activated(Deactivated)`, `Esc` handling, owned-popup exclusion, `AppWindow.Closing` / `WM_CLOSE` cancel-to-hide guard, and `WindowLifecycleSubclass`.
  - `FlyoutWindowTeardown` — `PrepareShow` / `SafeHide` / `TryForceForeground` / `IsOwnedPopup`.
  - `WindowLifecycleSubclass` — HWND subclass handling `WM_ACTIVATE`, `WM_KEYDOWN` (`VK_ESCAPE`), `WM_CLOSE`, `WM_WTSSESSION_CHANGE` (`WTS_SESSION_LOCK` / `WTS_SESSION_UNLOCK`), `WM_POWERBROADCAST` (`PBT_APMSUSPEND` / `PBT_APMRESUMESUSPEND` / `PBT_APMRESUMEAUTOMATIC`), `WM_DISPLAYCHANGE`, `WM_DPICHANGED`, and `TaskbarCreated`.

## 2. Inventory of Flyouts, Overlays, Cards & Toasts in DeskPal

| Surface | Type | Activation / Dismiss Rule | Teardown & Lifecycle Guard |
|---|---|---|---|
| `QuickPanelWindow` (`LightDismissWindow` + `TrayPanelHost`) | Left-click tray flyout | Light-dismiss: `SetForegroundWindow` on open; closes on outside click, `Esc`, deactivation, or second tray click. Stays open on inside control clicks, `BloopBuddyWindow` interaction, or tile edit mode (`KeepOnFocusLoss`). | `LightDismissFlyoutController` + `FlyoutWindowTeardown.SafeHide`: stops `_settleTimer` & `_editBarStoryboard`, clears `SystemBackdrop`, disables DWM non-client shadow, cloaks, calls `AppWindow.Hide()` + `ShowWindow(SW_HIDE)`. Cancels `Closing` unless `QuitPanel()`. |
| `TrayMenuWindow` (`LightDismissWindow` + `TrayPanelHost`) | Right-click tray menu flyout | Light-dismiss: `SetForegroundWindow` on open; closes on outside click, `Esc`, deactivation, second tray click, or action click (`!keepOpen`). Stays open on expander/toggle rows (`keepOpen: true`). | `LightDismissFlyoutController` + `FlyoutWindowTeardown.SafeHide` + single-instance guard (opening QuickPanel hides TrayMenu and vice versa). Cancels `Closing` unless `QuitPanel()`. |
| `NudgeCardWindow` | Non-activating reminder overlay (`WS_EX_NOACTIVATE`) | Stays non-activating; auto-hides via countdown or Done/Snooze/Skip (`Esc` -> Snooze). `MoreButton` uses a WinUI `MenuFlyout`. | `FlyoutWindowTeardown.SafeHide` + `WindowLifecycleSubclass`: stops entrance/fade `Storyboard`s and `_celebrateTimer`, closes `MoreButton.Flyout`, clears backdrop/DWM shadow, calls `AppWindow.Hide()` + `ShowWindow(SW_HIDE)`. Dismisses & notifies `Expired` on session lock/unlock, sleep/resume, display/DPI change, or `TaskbarCreated`. |
| `EyeCuePillWindow` | Non-activating eye-break pill (`WS_EX_NOACTIVATE`) | Stays non-activating; dismisses on click or 20 s fade-out. | `FlyoutWindowTeardown.SafeHide` + `WindowLifecycleSubclass`: stops `_timer` & `_fade` storyboard (resets `_fading` and `Opacity`), clears backdrop/DWM shadow, hides via `AppWindow.Hide()` + `ShowWindow(SW_HIDE)`. Dismisses on system lifecycle events. |
| `BloopBuddyWindow` (`BloopStage`) | Non-activating companion overlay (`MA_NOACTIVATE`, `ClearBackdrop`) | Owned by whichever surface (`QuickPanelWindow` or `NudgeCardWindow`) claimed `BloopStage` last; hops home, fades, and hides on release. | `FlyoutWindowTeardown.SafeHide(..., clearBackdrop: false)` (cloaks + `AppWindow.Hide()` + `ShowWindow(SW_HIDE)`), `AppWindow.Closing` cancel-to-hide unless `Quit()`, hides on lock/sleep/display/Explorer-restart. |
| `ApprovalCardWindow` | Non-activating external-control prompt | Explicit user decision (`Allow` / `Not now` / `Esc` -> Not now). Auto-declines (`Finish(false)`) on lock, suspend, or Explorer restart. | `FlyoutWindowTeardown.SafeHide` + `WindowLifecycleSubclass`. Cancels `Closing` to `Finish(false)` unless `Quit()`. |
| `CommandPaletteDialog`, `SettingsPage` language confirmation | In-window WinUI `ContentDialog` | Modal to its `XamlRoot`; `Esc` cancels. | Managed by WinUI `ContentDialog` visual tree. |
| `HomePage` `PauseMore`, `NudgeCardWindow` `MoreButton` | WinUI `MenuFlyout` | WinUI built-in light-dismiss (`Esc`, outside click, item click). | `NudgeCardWindow` explicitly calls `MoreButton.Flyout?.Hide()` during `SafeHide`. |
| Windows Notifications (`AppNotificationManager`) | OS toast (`nudge`, `trial`, `save-blocked`, `restore`, `Toast_StillHere`) | Managed by Windows Action Center; `nudge` toast has a 10-minute expiry timer and is removed via `RemoveByTagAndGroupAsync`. | No HWND managed by DeskPal. |

## 3. Light-Dismiss Contract

1. **Reliable foreground activation on open:** Every light-dismiss flyout calls `AppWindow.Show(true)`, `SetWindowPos(HWND_TOPMOST, ..., SWP_SHOWWINDOW)`, `Window.Activate()`, and `FlyoutWindowTeardown.TryForceForeground(hwnd)` (`SetForegroundWindow`) so `WM_ACTIVATE(WA_INACTIVE)` and `Window.Activated(Deactivated)` fire consistently when clicking outside.
2. **Stay open for valid internal interactions:**
   - Clicks inside interactive controls on the flyout window itself.
   - Owned WinUI popups (`FlyoutWindowTeardown.IsOwnedPopup` via `GW_OWNER` / `GA_ROOTOWNER` / `IsChild`).
   - Companion `BloopBuddyWindow` interactions (`PanelDismissRule` / `CompanionHwnd`).
   - Explicit `KeepOnFocusLoss` mode (e.g., `QuickPanelWindow` tile edit mode).
3. **Dismiss immediately on:**
   - Outside click / window deactivation (`WM_ACTIVATE(WA_INACTIVE)` or `Window.Activated(Deactivated)`).
   - `Esc` key (unless `EscapeIntercept` consumes it to step out of edit mode or an open `ComboBox`).
   - Second tray icon click (`HandleTrayClick()` toggles open -> hidden, and suppresses immediate reopen within the 400 ms deactivation grace window).
   - Opening another light-dismiss flyout (`FlyoutInstanceRegistry.Shared.RegisterOpen`).

## 4. No-Ghost-Window Teardown Contract

When hiding any flyout or transient overlay:

1. **Cancel animations and timers first:** Stop every `Storyboard`, `DispatcherTimer`, and `DispatcherQueueTimer`; reset animated properties (`Opacity = 1`, `TranslateTransform` offsets) and close open child `MenuFlyout`s.
2. **Clear composition backdrop while hidden:** Call `Appearance.SetBackdropSuspended(window, true)` and set `window.SystemBackdrop = null` so `DesktopAcrylicController` / `SoftCardBackdrop` disconnects cleanly and background `Appearance.Apply()` calls never re-attach a backdrop to a hidden HWND.
3. **Clear DWM non-client shadow & cloak:** Set `DWMWA_NCRENDERING_POLICY = DWMNCRP_DISABLED` and `DWMWA_CLOAK = 1` before hiding.
4. **Hide both WinUI and Win32 state:** Call `AppWindow.Hide()`, `ShowWindow(hwnd, SW_HIDE)`, and `SetWindowPos(..., SWP_HIDEWINDOW | SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER)`.
5. **Eliminate `Hide` vs `Close` races:** Never let `Alt+F4` / `WM_CLOSE` / `AppWindow.Closing` destroy a reusable singleton flyout; cancel close and run `SafeHide` unless `Quit()` is called on app shutdown.

## 5. Lifecycle Resilience Contract

All flyouts and transient overlays subscribe via `WindowLifecycleSubclass` to:

- **Rapid open/close:** Generation tokens (`LightDismissFlyoutState.Generation`) abort stale async shows and make `Hide` / `Quit` idempotent.
- **Session lock / unlock:** `WTSRegisterSessionNotification` -> `WM_WTSSESSION_CHANGE` (`WTS_SESSION_LOCK`, `WTS_SESSION_UNLOCK`).
- **Sleep / resume:** `WM_POWERBROADCAST` (`PBT_APMSUSPEND`, `PBT_APMRESUMESUSPEND`, `PBT_APMRESUMEAUTOMATIC`).
- **Display / DPI changes:** `WM_DISPLAYCHANGE` and `WM_DPICHANGED` (suppressed only during active `Layout()`/`MoveAndResize()` calls).
- **Explorer restart:** `RegisterWindowMessage("TaskbarCreated")`.

## 6. Fleet Flyout Test Template

Every Portal tray app adopting `Portal.Shell.Flyouts` should include both:

1. **Unit tests (`LightDismissFlyoutStateTests`):**
   - Outside click / deactivation dismisses after activation.
   - `Esc` dismisses (and `EscapeIntercept` preserves open when editing).
   - Inside clicks / owned popups / companion interactions stay open.
   - Second tray click hides when open and suppresses accidental immediate reopen within `TrayToggleGraceMs`, while allowing reopen after `Esc` or `ProgrammaticHide` or after the grace window expires.
   - `FlyoutInstanceRegistry` enforces a single active flyout at a time.
   - Rapid open/close, `Close` idempotency, and all system lifecycle events (`SessionLock`, `SessionUnlock`, `PowerSuspend`, `PowerResume`, `DisplayChanged`, `DpiChanged` with layout suppression, `ExplorerRestarted`) dismiss cleanly.
2. **Automated UIA / Win32 top-level window audit test (UI Automation only, no injected input, windows parked off-screen, serialized with `Global\PortalMarathonUiSmokeLock`):**
   - **These tests open real windows, so they are gated by `WindowTestSessionGuard`: skipped unless running in the isolated test session as `SpTest` or when `owner-away.flag` is present (never bypassed by an environment variable), and every such test is marked `[RealScreenFact]` (a Core test scans for it).**
   - Launch the app against an isolated temp data root (`DESKPAL_DEBUG_DATA_DIR`).
   - Wait for the flyout HWND to appear via Win32 `EnumWindows` + UIA.
   - Verify clicking/invoking an inside control keeps the flyout open.
   - Verify activating another window (by UI Automation, never a key press) dismisses the flyout.
   - Poll briefly for any companion fade-out, then run `EnumWindows` and UIA top-level child inspection and assert **zero** visible top-level HWNDs remain for the app process.
