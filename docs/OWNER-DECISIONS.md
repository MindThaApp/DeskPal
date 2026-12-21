# Owner decisions

One line per item: what, options, recommendation, what it blocks.

## Open (waiting on the owner)

- **Store build 1.2.2 from main `5b01de5`.** Submit now, or hold for 2.0 work. Recommend: submit 1.2.2 (data-safety fixes, restore offer). Blocks: the fixes reaching users. Needs the owner's per-app Store go.
- **Which 2 or 3 Pro features for 2.0.** Options: water ring and weekly summary, profile sync. Recommend: weekly summary plus water ring. Blocks: Wave 3 scope.
- **Design direction for the Home and quick panel redesign beyond the card layout.** Options: keep cards (built), richer Bloop stage, stat tiles. Recommend: keep cards, then review in a beta. Blocks: further Wave 2 visual work.
- **Delete merged branches and stale worktrees, including the old `fix/store-recovery`.** Recommend: delete after the owner's OK. Blocks: nothing.
- **`feat/localization` WIP (screenshot script and PNGs) is unmerged.** Merge, keep or drop. Recommend: keep until the Store screenshot work starts. Blocks: 20-language Store screenshots.
- **Camera wording in the Store texts (text fixed, submission and privacy policy still open).** The "Stretch with Bloop" camera bullet is removed from the 1.2 release notes in all 20 languages (`assets/store/1.2.0/*/listing.md`, `docs/store/listing/*.md`, `docs/store-listing/listing-import.csv`, `docs/store-listing/listing-translations.json`). Still the owner's: the privacy policy wording, whether the listing should say the app uses no camera, and the Partner Center export copy. Blocks: the next Store submission.
- **Pro now lists only "your own look" plus future extras.** The Pro page lost its camera line. Options: keep Pro as look-only for now, or pick the 2.0 Pro features first. Recommend: decide with the 2.0 Pro feature choice above. Blocks: Pro page copy and the price decision.

## Proceeding on default (owner may override)

- **Command palette and settings export/import are built on `deskpal/w1-hood`.** Default: ship in 2.0, no Pro gate. Override: gate them behind Pro.
- **Home page uses cards, quick actions at the top.** Default: keep. Override: the owner's design direction above.
- **Translations of new strings are mine, not native-reviewed.** Default: ship. Override: a native review pass.
- **Settings backup file leaves out licence, language, Automation Portal sharing.** Default: as built.
- **Which new characters.** Default in use: Mochi (round cat-like, tail curls when happy), Bolt (small robot, antenna glows on goals), Fern (tiny forest fox-like sprite, leaf tail). Options: other creatures of the owner's choice. Blocks: Wave 3 character art only; work starts on the default. Brand/identity choice, so the owner may override.
- **New Bloop sound set.** Default in use: synthesized soft sounds in one scale, same cues. Options: licensed CC0 pack (needs a download approval), or commissioned sounds. Blocks: nothing. Owner to listen and flag bad ones.
- **More interaction on Home and the quick panel.** Default in use: pet, drag, feed with a small reaction and sound each. Blocks: nothing.

## Decided

- 2026-11-23: Desk Pal keeps a 7-day Pro trial (not 30). Source: owner via AI Monetisation.
- 2026-11-23: the `--debug-pro` loophole fix ships with 1.2, no 1.1.1. Source: owner.
- 2026-11-29: Sentry/crash reports on by default in all apps. Source: owner decisions.
- 2026-12-05: two UI decisions (save-failed notice, restore-newer-temp offer) built as specified. Source: owner via Orchestrator.
- 2026-12-06: "go ahead on all" for the Desk Pal 2.0 plan waves, with building rather than testing. Source: owner.
- 2026-11-16: Desk Pal Evolution base price is GBP 2.99. Owner words: "sorry can you change the price to 2.99gbp baseline?" Source: owner, Desk Pal session 2026-11-16.
- 2026-12-06: Bloop sounds resynthesized soft and pentatonic; owner to listen and say which of the 8 still feel off. Options: tweak per sound / drop a sound. Recommend: listen first. Blocks: nothing.
- 2026-12-07: 1.3.1 replaces 1.3.0 as the next update; it was never submitted, and 1.3.2.0 (adds the wave 2 translations) is the build that goes to the Store. Source: Orchestrator.
- 2026-12-07: unreferenced Gemini fleet strings and helpers (PortalAppSettings, PortalErrorCode, Snooze/StartFocus/TakeBreak, Error_*) stay in for now as unused resources; remove later if still unused. Source: Orchestrator default.
- 2026-12-07: no Personal build for Desk Pal; Store build only. Source: Orchestrator default.
