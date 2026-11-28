# Arcane Vault Windows v0.9.233

## Added
- A **Playtest deck** button in both Windows Deck Editor and embedded EDH Lab draft.
- Standalone modeless solo playtest, created from the current unsaved draft without changing or saving the original.
- Shuffled opening seven, London mulligans with manual bottoming, draw, next-turn untap/draw, manual tap/untap, card movement between hand, battlefield, graveyard, exile, command zone and library, shuffle library, undo and new game.
- Physical copy identities are simulated independently; no duplication or deletion during zone moves.
- Native regression scenarios for draft safety, opening hands, commander separation, mulligan bottoming, zone moves, undo and turns.

## Changed
- None of the saved deck or collection storage flows. The playtest has no access to collection persistence.

## Fixed
- Deck opening hands and early turns can now be evaluated without importing the deck into another application or changing the saved draft.

## Removed
- Nothing. Existing deck editing, collection storage and release functionality are unchanged.

## Limitations
- This is a **solo goldfish sandbox**, not a Magic rules engine. No automatic mana costs, rules, triggers, stack, combat, opponent, sideboard, token generation, or card-art surfaces in the first pass.
- The command zone is populated when a Commander or Arena Brawl deck has a named commander. All other formats playtest only their mainboard.
- Playtest resets when its window closes. Changes to an open draft after launching do not alter an existing session.

## Verification
- Run Windows native build and regression suite.
- Confirm both editor entry points open a nonmodal session without saving the draft or editing ownership.
- Draw opening hands, mulligan and bottom cards, move a commander to the battlefield, tap, advance a turn, undo, shuffle, reset, and validate original deck totals.
- Confirm a 60-card deck has no command-zone card.
