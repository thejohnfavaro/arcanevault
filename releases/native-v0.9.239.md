# Arcane Vault Windows v0.9.239

## Added
- **Playtest Analytics** action in the solo playtest window, launched from both the native Deck Editor and EDH Lab draft.
- Modeless live analytics panel showing sampled opening hands, mulligans, zero-land and five-plus-land openers, average lands kept, and land plays/draws per turn.
- Session-level tracking across up to 100 playtest trials, with turn-three land-drop observations and appropriately cautious small-sample guidance.
- Read-only CSV export of aggregate analytics and the current trial's turn-by-turn land development, with no card names or deck data written by the tracker.
- Regression coverage for opening-hand snapshots, undo, mulligan handling, manual land plays, turn progression, CSV formatting, session history, and deck integrity.

## Changed
- Draws, mulligans and hand-to-battlefield land moves emit session-local observations. Undo restores the previous analytics state.
- Starting a new game retains the preceding trial's aggregate observations for the current playtest window, while resetting its cards and turn counters.
- Uses the same land identification as the native card catalog and playtest battlefield, with basic-land fallback.

## Fixed
- Goldfish testing can now summarize repeated starting hands and missed land plays without separate manual note-taking.

## Removed
- Nothing. All existing playtest controls, collection records, saved decks, proxies and Arena telemetry remain unchanged.

## Limitations
- Manual tabletop actions are observations, not rules enforcement. Untapped-land counts are **not** mana generation calculations; MDFCs, mana abilities, additional land drops and automatic triggers are not simulated.
- Samples are in-memory and reset when the playtest window closes. CSV export is explicitly initiated by the user.
- Analytics uses the current draft's recorded lands only and does not claim statistically significant conclusions from small samples.

## Verification
- Compile native Windows app, run the existing and new regression checks, then publish through the usual numbered Windows release workflow.
- Inspect analytics from Deck Editor and EDH Lab, mulligan and bottom cards, move lands and nonlands, advance turns, Undo, start additional trials, and export CSV.
- Confirm all inventory and saved deck data remain unchanged.
