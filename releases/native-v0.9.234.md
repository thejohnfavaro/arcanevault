# Arcane Vault Windows v0.9.234

## Added
- Visual card tiles with official, locally cataloged Scryfall artwork in the solo playtest window, with name-only fallback when offline or metadata is unavailable.
- Drag-and-drop card movement between the hand, battlefield, graveyard, exile, command zone and library.
- A visible library drop target for returning cards to the top of the deck.
- UI regression checks for the new tabletop interactions and bounded art-loading path.

## Changed
- Pass the current local card catalog into the playtest window. Artwork is display-only and loaded through the app's existing trusted-CDN and disk-cache implementation.
- Keep the earlier selection-based Move Card control, shuffle, draw, turns, mulligans, reset and Undo, for mouse and accessibility alternatives.

## Fixed
- Playtesting no longer requires using a dropdown for every zone movement. Cards can be viewed as illustrated tiles where metadata permits.
- The library is now visible as a zone instead of only a count in the header.

## Removed
- The noninteractive help panel in the lower-right playtest area, replaced by the library pile.

## Verification
- Run Windows native compilation and regression suite, including the new tabletop UI contract.
- Test multiple cards with identical names, drag between every exposed zone, drag to library, undo, mulligan, bottom, new game, and close the window while art requests are in flight.
- Confirm no writes to saved deck, inventory or Arena telemetry.
- With art unavailable or disconnected, verify card names and all controls still work.
