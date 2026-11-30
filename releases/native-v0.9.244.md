# Arcane Vault Windows v0.9.244

## Added
- Regression coverage for Conquest Mission's two Borg-token instructions and Cybermen Squadron's separate Myriad reminder sentence.
- Tests that independent token production survives Myriad filtering and unresolved references remain visible when no antecedent exists.

## Changed
- Token scanner interprets later "of those tokens" instructions within the same card as referring to a previously named token instead of generating another checklist entry.
- Myriad reminder detection recognizes parenthetical keyword explanations even when they follow an earlier sentence rather than directly following the word Myriad.

## Fixed
- Conquest Mission no longer generates an extra "Unidentified: of those" row alongside the identified 1/1 Borg token.
- Cybermen Squadron and similar myriad-granting cards no longer generate an unrelated Copy token from their reminder text.

## Removed
- Redundant checklist rows for token quantity modifiers and temporary Myriad copies.

## Limitations
- Token detection remains heuristic for genuinely contextual token definitions.
- Token art gallery, physical token inventory, and Android parity are not included.

## Verification
- Build Windows WPF and run native regression checks, including new token inference fixtures.
- Open We Are the Borg and verify Conquest Mission is listed only under Borg.
- Verify Cybermen Squadron does not add a standalone copy token; real Treasure, Thopter and other non-Myriad tokens remain.
