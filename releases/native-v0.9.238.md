# Arcane Vault Windows v0.9.238

## Added
- Small, Medium, and Large card size choices directly inside the solo playtest window, without restarting the session.
- Optional **Group identical tokens** control; groups display their number of copies, but each tap, drag, counter change, or move still acts on just one token.
- Tapped-card visual treatment with a slight angle, reduced art opacity, and an explicit TAPPED label.
- Playtest regression coverage for identical-token grouping, tapped and countered token separation, conserved physical card identities, and selection of card-size controls.

## Changed
- Keep battlefield cards in their existing land and permanents lanes with adjustable art sizing, bounded text width, and the current horizontal wrapping.
- Use slightly higher-resolution cached card art for the Large tile preset.
- Token grouping affects only the visible list; original token pieces, gameplay state, Undo, and saved deck data remain unchanged.

## Fixed
- Crowded battlefields with many identical tokens can now remain readable without hiding token quantities.
- Tapped cards are now visually distinguishable beyond the original small arrow glyph.

## Removed
- Nothing from the solo playtest, saved deck, collection, ownership data, or Arena match tracking.

## Verification
- Compile native Windows application and execute the complete regression suite; publish the normal numbered installer only after it passes.
- Compare small, medium and large tile sizes without resetting the playtest, including a heavily populated battlefield.
- Generate 10 identical tokens; verify the grouped label count and expand/collapse toggle. Tap one, add a counter, move one to another zone, Undo, and verify the count and remaining identities.
- Verify tapped styling and offline artwork fallback remain usable; close the playtest with art requests in flight.
