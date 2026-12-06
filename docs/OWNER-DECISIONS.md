# Owner decisions

One line per item: what, options, recommendation, what it blocks.

## Open (waiting on the owner)

- **Store build 1.2.2 from main `5b01de5`.** Submit now, or hold for 2.0 work. Recommend: submit 1.2.2 (data-safety fixes, restore offer). Blocks: the fixes reaching users. Needs the owner's per-app Store go.
- **Which 2 or 3 Pro features for 2.0.** Options: water ring and weekly summary, Stretch with Bloop extras, profile sync. Recommend: weekly summary plus water ring. Blocks: Wave 3 scope.
- **Price of Desk Pal Evolution (currently £2.99).** Keep or change. Recommend: keep until 2.0 ships. Blocks: Pro messaging for 2.0. Pricing is the owner's.
- **Camera session for Stretch with Bloop pose tuning.** Needs a PC with a webcam and the owner present. Recommend: one 30-minute session. Blocks: tuning thresholds, camera-start protection testing.
- **Design direction for the Home and quick panel redesign beyond the card layout.** Options: keep cards (built), richer Bloop stage, stat tiles. Recommend: keep cards, then review in a beta. Blocks: further Wave 2 visual work.
- **Delete merged branches and stale worktrees, including the old `fix/store-recovery`.** Recommend: delete after the owner's OK. Blocks: nothing.
- **`feat/localization` WIP (screenshot script and PNGs) is unmerged.** Merge, keep or drop. Recommend: keep until the Store screenshot work starts. Blocks: 20-language Store screenshots.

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
