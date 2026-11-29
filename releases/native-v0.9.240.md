# Arcane Vault Windows v0.9.240

## Added
- **Consistency comparison** section inside the Windows Playtest Analytics window, available through the Deck Editor and EDH Lab's Playtest deck action.
- **Save this baseline** to export a portable JSON summary of aggregate opening hands, manual land development, and trial counts. No card names, decklists, owned cards, or match data are included.
- **Compare to baseline** to load an earlier playtest summary from a different session and compare it with an edited draft, with a table of both samples and percentage-point differences.
- Comparison summaries covering land-count changes, zero-land and high-land openers, final-seven average lands, and observed three-land-play rate through turn three.
- Sample-size guidance, format mismatch warnings, and a read-only local snapshot validator with a 64 KB maximum input.
- Regression checks for baseline generation, JSON round-trip, invalid files/statistics, different formats, copy-count safety, and Windows UI affordances.

## Changed
- The pre-existing average land metric is explicitly labeled **final seven before mulligan bottoming**, rather than claiming it reflects the post-bottom kept hand.
- Live analytics update the comparison as a session progresses. The baseline remains the previous captured sample.
- Comparison exports and imports use user-selected files only; the app does not silently write new files or change its deck library, collection, or proxy data.

## Fixed
- EDH Lab users can compare new deck revisions against a past playtest session without copying notes manually.
- Small and mismatched samples are identified as insufficient or informational, never presented as proof of an improvement.

## Removed
- Nothing. The previous solo playtest, card interactions, collection data, saved decks, and Arena tracking remain unchanged.

## Limitations
- Comparison relies on manually drawn/moved cards and observed land plays, **not** a Magic rules engine. Mana colors, untapped mana output, costs, ramp, mana-fixing, MDFCs and card abilities are not modeled.
- Trials are stored in memory until the playtest closes. A baseline is retained across sessions only when explicitly saved to JSON and reloaded.
- Each sample is descriptive rather than statistically controlled or significant.

## Verification
- Build Windows native .NET application and run the complete regression suite before releasing the numbered in-app updater version.
- Launch playtest from both EDH Lab and Deck Editor; record at least several hands, save baseline, revise deck, open a new playtest, load baseline, check differences and cautious advice.
- Reject malformed/oversized baselines without disturbing an existing loaded baseline; verify no collection or deck mutation.
