# Batch 5 captures: what each image shows

Captured with `tools\Capture-Offscreen.ps1` (off-screen harness: window parked at x = -30000, no input, no focus).

## Route used per image

**Every PNG in `batch5\` and in the six re-captured `batch4\` files is from the window route** (PrintWindow of the real,
parked window: real ProgressRing arcs, real window chrome). The run was started with `-WindowRouteOnly`, which fails a
capture instead of falling back to the app-snapshot render. The screen was unlocked for the final runs. A first set of
captures was taken while the screen was locked (app-snapshot route); those PNGs were deleted and replaced, none of them
is in the commit. While the screen was locked again for a few minutes, the harness reported
`window route blank (screen locked); no fallback requested` and saved nothing; it was re-run until it succeeded.

A hidden desktop (`CreateDesktop` + `lpDesktop`) was also tried: PrintWindow stays blank there while the screen is locked,
so it is not a usable route.

`ForegroundUnchanged` was True for every image of the final runs (the harness compares the foreground window before and
after each capture). One earlier snapshot-route capture (since replaced) had it False; the log named another application
as the new foreground window, not Desk Pal, whose window sits off-screen and never activates.

Batch 4's six Today PNGs were re-captured through the window route and replaced (`batch4\Dark-today`, `Light-today`,
`Light-today-empty`, `Light-pro-rich`, `860\Dark-today`, `860\Light-today`). Read: the rings show real partial arcs
(3 of 12, 3 of 18, 750 of 2000 ml), the Pro chip is in the title bar at 1280 (and absent at 860, by design), and the
empty seed shows empty rings and 0%.

## Images (1280x800 unless stated)

| File | Route | What was read | Against the mockup |
|---|---|---|---|
| `Light-bloop.png`, `Dark-bloop.png` | window route | Stage card on the left (Bloop + Sprout on a desk), Look tiles under it, Play text, Customise on the right with colour / hat / pot tiles and a Pro badge. The chosen tile is filled with the accent. Locked items keep their preview-only tooltip. | Matches the wardrobe layout. Differences: the mockup shows a "ways to play" list with key hints; the build keeps the existing one-line Play text (no keyboard equivalents exist for pat/tickle yet). |
| `Light-garden.png`, `Dark-garden.png` | window route | Sky card with title and line, four pots on the sill (Seedling, Young, Bushy, Bloom), soil band with labels, "Current stage" pill under Young, Stretch now / Go to Today. Fills the width at 1280. | Matches the shelf. Differences: the mockup's side cards (next stage, mood, last 7 days) are not built, because the owner decision is that Garden stays a gallery with no growth. The intro line still says "Your garden grows as you look after yourself." (existing string, flagged). |
| `Light-settings-appearance.png`, `Dark-settings-appearance.png` | window route | Revert bar under the title bar ("Changes apply right away. Nothing to revert yet." + disabled Revert), section list, Appearance cards. | Matches the Revert bar row of the concept. |
| `Light-settings-language-sheet.png`, `Dark-settings-language-sheet.png` | window route | Language card with the Change language button; the sheet is a solid card over the dimmed page with native names, the English name under each, the one-line status, and a Close button. The list scrolls inside the card (8 rows visible at 800 px high). | See "Language sheet" below. |
| `Light-settings-remove-undo.png`, `Dark-settings-remove-undo.png` | window route | After the scene removed one allowed app: the list shows one app, a toast "Removed PdfPortal  Undo" at the bottom of the page. The Revert bar stays "nothing to revert", because Remove has its own Undo. | Toast follows the concept (text + one action). |
| `Light-today-tour-ribbon.png` | window route | "Stop 4 of 14", Day ribbon title and body, Skip / Back / Show me / Next. | Matches the 14-stop tour. |
| `Dark-settings-tour-gear.png` | window route | "Stop 8 of 14", Settings stop with the gear icon. | Same. |
| `Dark-today-scrolled-bottom.png` | window route | Day column scrolled to its end: Last week card, Weekly trends, 7-day bars, break breakdown, and the visible scroll bar column. | See "Day column". |
| `860\Light-bloop.png`, `860\Dark-bloop.png` | window route | Narrow: one column, stage, Look, Play, Customise below. Pro chip is not in the title bar (it moves to the app menu and Ctrl+5 below 900 px). | Matches the narrow layout. |
| `860\*-settings-appearance.png` | window route | Revert bar spans the width, settings list narrows. | OK. |
| `860\*-garden.png`, `860\*-settings-language-sheet.png` | window route | Garden stays 4 x 1 at 860 (2 x 2 only under 620). Sheet as at 1280. | OK. |
| `860\Dark-today-scrolled-bottom.png` | window route | Whole room scrolled to its end (below 900 px the room scrolls, not the day column). | See "Day column". |

## Pro chip (batch-4 `Dark-today.png`)

Finding: the old title bar took its text from `Pro.ChipText()`, which returned text only for a running trial or a
trial summary, and `null` for a Free or an Owned user. A Free user (the batch-4 capture) therefore got no chip. The
chip was also hidden below 900 px.

Honest rule now (model `ProChipState`, tests in `ProChipStateTests`): the chip is always shown when the window is
wide, in every tier (Free and Owned show the plain "Pro" chip; Trial, last trial day and ended trial show their own
text). Below 900 px the chip leaves the title bar and the same entry sits in the app menu and on Ctrl+5. In the
captures: the 1280 images show the chip, the 860 images do not.

## Day column

The day column is a `ScrollViewer` (wide layout; the whole room scrolls when narrow). Its bar is set to `Visible`
(`ComputedVerticalScrollBarVisibility` = Visible in the scene log), but WinUI draws that overlay bar only while the pointer
is over it or the column is scrolling, so it does **not** show in a still capture. What the captures show is the column
scrolled to its end programmatically (`ChangeView`, no input): 1280 shows Weekly trends, the 7-day bars and the
breakdowns at the bottom, with the cards above cut at the window top, and 860 shows the whole room scrolled to its end.
Scene log, 1280: `day column scrolls 914 px, viewport 671, bar Visible; rings (value of goal) move 3/12 eyes 3/18 water 750/2000`.
Scene log, 860: `room scrolls 1256 px, viewport 699, bar Visible`, same ring values.

## Language sheet

The sheet is part of the page (a card over a dimmed page), not a pop-up; Close, Esc or a click outside closes it. Apply stays hidden until a different language is picked, so the captures show the sheet with
nothing chosen.

## Garden_Intro reworded 21/12: translations unreviewed

`Garden_Intro` no longer says the garden grows (no growth feature is decided). en-US now reads "Your plants, one for each stage.", which matches the gallery (Seedling, Young, Bushy, Bloom, with the current stage marked). The other 19 locales (ar-SA, de-DE, es-ES, fr-FR, hi-IN, id-ID, it-IT, ja-JP, ko-KR, nl-NL, pl-PL, pt-BR, ru-RU, sv-SE, th-TH, tr-TR, vi-VN, zh-Hans, zh-Hant) are machine translations, unreviewed.
