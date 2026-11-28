# Arcane Vault Windows v0.9.236

## Added
- Life total control in solo playtest, initialized to 40 for Commander, 25 for Arena Brawl and 20 for other deck formats.
- +1/+1 counters on battlefield cards, with bounded adjustments and full Undo support.
- Right-click card actions to tap, add/remove counters, move between zones, or reorder battlefield positions.
- Token quantity selector for creating 1–10 playtest-only tokens at once.
- Left/right ordering controls and a wrapping battlefield card layout.
- Regression tests for life changes, counters, reordering, reset and Undo.

## Changed
- The solo playtester keeps gameplay state in a single in-memory undo stack and resets life alongside all zones when starting a new game.
- Counters clear when a card leaves the battlefield. Token pieces continue to vanish when leaving the battlefield.

## Fixed
- Manual playtesting no longer requires repeated toolbar actions for each card; common operations are available in context menus.
- Large battlefields wrap cards within their lanes rather than extending a single vertical list.

## Removed
- Nothing from the deck editor, collection, proxy ledger or Arena match capture. No game state is saved to collection storage.

## Verification
- Run native Windows compilation and full regression suite, build installer and publish numbered Windows release only after success.
- Check Commander, Arena Brawl and 60-card starting life and reset behavior.
- Test 1–10 tokens, battlefield context menu, increment/decrement counters, move to graveyard, tap, reordering, multi-step undo and new game.
- Confirm both editor launch paths work and no original deck or collection data changes.
