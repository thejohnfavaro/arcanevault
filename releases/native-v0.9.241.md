# Arcane Vault Windows v0.9.241

## Added
- Required Tokens tab in both the standalone Saved Deck Editor and the embedded deck editor.
- Offline token-creation hints derived from the locally synchronized Scryfall card catalog, including cards that produce each token.
- Manual token quantity notes that are saved with the selected deck.

## Changed
- Deck edits trigger a debounced refresh of the token suggestions.
- The token scanner includes the commander when the selected deck format uses a commander zone.

## Fixed
- The Tokens tab was previously missing from the standalone Saved Deck Editor opened from the Deck Library.
- This version increments the published app version so the in-app updater can discover the merged feature.

## Removed
- Nothing. Deck history, collection ownership, and Arena data remain unchanged.

## Limitations
- Token detection is conservative and advisory; copy effects, variable characteristics, and uncommon token types may need manual review.
- Manual token notes are separate from physical token inventory. Token artwork gallery and Android parity are future features.

## Verification
- Build Windows .NET WPF application, run native regression tests, and validate packaging before publishing.
- In Deck Library, open a saved Commander deck and verify the Text and Tokens tabs both appear.
- Save token notes and reopen the deck; ensure ownership and saved mainboard remain unchanged.
