# Arcane Vault Windows v0.9.235

## Added
- Separate battlefield lanes for **lands** and **permanents & tokens**, classified using the local card catalog's type line, with basic-land fallback.
- Manual token creation from the playtest toolbar; tokens are temporary battlefield objects and do not alter the deck.
- Double-click a battlefield card or token to tap/untap.
- Token regression tests for creation, tap, leaving the battlefield, Undo, and game reset.

## Changed
- Card artwork tiles are larger (96 × 132 rather than 60 × 84).
- Existing draw, mulligan, zone drag-and-drop, manual move, turn, and Undo controls remain.

## Fixed
- Battlefield play no longer requires selecting a permanent and pressing a separate button for every tap.
- Tokens can now be represented during manual goldfishing without introducing fake cards into the saved deck or collection.

## Removed
- Nothing from saved deck, collection, ownership, or Arena telemetry. Tokens disappear when they leave the battlefield and reset with the playtest.

## Verification
- Compile the Windows native app, run full regression suite, and publish the numbered installer through the normal main-branch release pipeline.
- Open playtest from saved editor and EDH Lab; verify larger artwork with offline text fallback.
- Put basic and nonbasic lands on the battlefield; confirm separate land lane when type metadata is available.
- Create tokens, tap/untap, drag a token to graveyard, Undo, advance turns, and reset. Verify deck copy conservation.
- Confirm no changes to the underlying saved deck, collection, or proxy ledger.
