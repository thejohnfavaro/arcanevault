# Arcane Vault Windows v0.9.242

## Added
- Automatic inference of named creature token subtypes directly from Oracle text, including Borg and unfamiliar future subtypes.
- Regression coverage for Borg, multiword creature subtypes, different power/toughness and token-producing cards.

## Changed
- Token detection is no longer limited to a short hardcoded creature-token list.
- Token creation amounts (a, two, X) do not split the same token identity into separate entries.
- Unrecognized effects are labeled as unidentified and explicitly marked for review rather than shown as multiple vague "Other token" rows.

## Fixed
- 1/1 colorless Borg artifact creature tokens previously appeared as "Other token" in the Required Tokens tab.
- Multiple sources that create an otherwise identical token with different creation counts are consolidated.

## Removed
- The generic "Other token" fallback label.

## Limitations
- Heuristic parsing of Oracle text cannot fully resolve copy effects or variable token characteristics. Such cases remain review-needed.
- This update does not yet include token-image selection, token inventory, or Android parity.

## Verification
- Build Windows WPF and run the native regression suite before release publication.
- Open the Borg Commander deck's Tokens tab and verify that Borg appears explicitly, including source cards.
- Confirm token quantities and unknown effects remain advisory, while deck and collection data are unchanged.
