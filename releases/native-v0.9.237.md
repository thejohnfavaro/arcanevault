# Arcane Vault Windows v0.9.237

## Added
- Full-size, separate card inspector for solo playtest, launched from **Inspect card** or the card's context menu.
- Read-only type line, mana cost, Oracle text and larger card image from the verified local catalog and existing trusted Scryfall art cache, when available.
- Regression checks covering the inspector and wide battlefield placement.

## Changed
- The battlefield now takes two columns across the top of the playtest instead of one. Hand, commander, graveyard, and exile remain accessible in separate zones.
- The library drop area is a compact, full-width row.
- Increase the playtest's initial window dimensions for better visibility on crowded Commander boards.
- Full-card inspection opens a modeless window; the tabletop session remains usable while inspecting card text.

## Fixed
- Small playtest thumbnails no longer require leaving the sandbox to inspect full card text and artwork.
- Crowded Commander battlefields have more horizontal room for wrapped card tiles.

## Removed
- Nothing from collection/deck workflows. The manual tabletop, token handling, counters, life, zone movement and Undo are preserved.

## Verification
- Compile native Windows app and run the full regression suite; publish only the regular numbered release after success.
- Open the inspector from both the toolbar and right-click in hand, battlefield and graveyard.
- Confirm accurate card name, local Oracle text and artwork when available; inspect tokens without a catalog entry.
- Verify offline fallback, nonmodal interaction, window closure during artwork downloads and unchanged saved deck/collection.
- Test crowded battlefield, hand, commander, exile, graveyard and library drop targets at normal and minimum window size.
