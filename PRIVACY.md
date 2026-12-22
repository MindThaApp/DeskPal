# Desk Pal — Privacy Policy

Desk Pal keeps your wellbeing progress, preferences, and logs on your PC. There is no account, no advertising, and no usage tracking.

## Data stored on your PC

Desk Pal stores its files in `%APPDATA%\DeskPal\` (or the isolated directory set by `DESKPAL_DEBUG_DATA_DIR`):

- `settings.json` — reminder intervals, working hours, appearance, language, and Automation Portal options
- `state.json` — daily break counts, holds, streak history, and saved window bounds
- `logs\deskpal.log` — local diagnostic log
- `CrashReports\Outbox-2\` (and `CrashReports\pending\`) — offline crash-report queue while crash reporting is enabled (deleted immediately when you turn crash reporting off; a queue left by an older version, `CrashReports\Outbox\`, is deleted and never sent)

## Crash reports (on by default, opt-out)

Crash reporting is enabled by default so crashes and rendering errors can be fixed quickly. You can turn it off at any time in the welcome wizard, **Settings › Privacy**, or **Tray Menu › Crash reports**. Turning it off stops reporting immediately and deletes any cached or waiting crash files. Crash reporting is also suppressed automatically in `--offscreen` test/capture runs.

- **When reports are sent:** Only when an unhandled or captured error occurs. Nothing is sent when Desk Pal starts or closes. If your saved choice cannot be read (the settings file is locked, damaged or incomplete), nothing is sent and **Settings › Privacy** says why. Performance transactions, Sentry logs, and client reports are disabled.
- **What is sent:** The error type, redacted message and stack trace, app version and environment, Windows OS and .NET runtime info, redacted breadcrumbs, and up to the last `200` lines of `logs\deskpal.log` (`log-tail.txt`) after redaction.
- **What is scrubbed or dropped before anything leaves your PC:** `CrashReportRedactor` and `CrashSentryScrubber` replace everything from the first file path, network share, OneDrive organisation or document name on a line to the end of that line, plus user, PC and domain names, e-mail addresses, and IPv4/IPv6 addresses. Of web addresses only the host stays. Windows and Program Files paths to program files stay. A text that is too long is cut, and one that cannot be cleaned is left out. User identifiers (`Id`, `Username`, `Email`, `IpAddress`), `ServerName`, device identifiers (`Name`, `DeviceUniqueIdentifier`, `Timezone`, `BootTime`), loaded module lists (`ReportAssembliesMode.None`, `Modules`), debug image entries (`DebugImages`), request details, stack-frame local variables/source context, and non-essential contexts are cleared. All attachments except the redacted `log-tail.txt` are dropped.
- **Where reports go and retention:** Processed by Sentry (EU region, Germany) and retained for **90 days**, after which they are deleted automatically.

## Other network and local connections

- **Send feedback:** Clicking **Send feedback** opens your own e-mail client (`mailto:mindthaapp@gmail.com`) with only the app version in the draft. Nothing is sent automatically.
- **Microsoft Store add-on (`Desk Pal Evolution`):** Packaged Store builds use Windows `StoreContext` APIs to check entitlement, catalog pricing, and user-initiated purchases.
- **Automation Portal integration (off by default):** Communicates only over user-scoped local Windows named pipes (`AutomationPortal-<SID>` and `DeskPal-<SID>`).

## Contact

Questions about privacy or requests to delete a report: `mindthaapp@gmail.com`.
