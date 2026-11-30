# Arcane Vault Windows v0.9.243

## Added
- Explanatory token warnings: copy effects say why no fixed physical token exists, unspecified instructions explain what to inspect, and variable characteristics are identified.
- Regression tests for Myriad, non-Myriad copies, and context-dependent token wording.

## Changed
- The Tokens tab is now after Text in both standalone and embedded Windows deck editors.
- Tokens is hidden when the scanned deck produces no recognized token entries and has no manual token notes, and reappears when token-producing cards or manual notes are added.
- Token tab status now indicates that Myriad copies are omitted.

## Fixed
- Myriad reminder text no longer creates spurious required physical token entries.
- Vague "Check token details manually" warnings are replaced with actionable explanations.

## Removed
- Myriad-generated temporary creature copies from the required physical token checklist.

## Limitations
- Token detection is advisory and based on locally cached Oracle text. Some contextual effects still need inspection.
- Card-generated non-Myriad copy tokens may still be shown as a generic Copy token with explanation.
- Physical token inventory, image gallery and Android parity are not part of this release.

## Verification
- Compile Windows WPF and run native regressions.
- Open a deck with only Myriad and confirm Tokens stays hidden.
- Open a deck that creates Treasure or Borg and confirm Text precedes Tokens.
- Remove all token producers and manual notes and confirm the Tokens tab disappears; add one back and confirm it returns.
- Confirm manual token notes save and reopen without modifying ownership.
