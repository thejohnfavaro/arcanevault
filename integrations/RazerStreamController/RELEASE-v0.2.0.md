# Arcane Vault Loupedeck / Razer Stream Controller Plugin v0.2.0

## Added
- Modular, assignable touch-key dashboard actions matching the shared Edge/Stream Deck snapshot: current deck, recent match, verified ten-game form, constructed/limited rank, season reset, sync status, physical set progress, selected set, collection value, selected deck W/L and app launch.
- Physical set navigation by keys and a second dial, while keeping the existing saved-deck dial.
- Display-only live metric tile rendering through the official Logi Actions SDK.
- Stable deck/set selection persisted independently of other Arcane Vault displays, and last-good snapshot retention.
- Full numbered installable Loupedeck .lplug4 release workflow with SHA256 verification.

## Changed
- Device layout is chosen through Loupedeck touch-key and dial assignments, instead of a fixed dashboard layout.
- Uses the latest shared streamdeck.json fields exported by Arcane Vault and Xeneon Edge.
- Plugin package version upgraded from 0.1.0 to 0.2.0.

## Fixed
- Missing Stream Deck actions and missing Xeneon rank/set/season modules in the original Razer controller MVP.
- Selection reverting to the first deck after host restart.

## Removed
- Nothing from the existing plugin. No collection or match data is edited.

## Verification
- Build on Windows with .NET 10 and Logi Plugin Service SDK 6.4+, verify the package and SHA256 in CI.
- Install from the numbered release on the original Razer Stream Controller.
- Assign the dashboard tiles to different touch keys and two navigation dials; restart the plugin service to verify saved selection.
- Check populated/empty data and temporary snapshot unavailability, then test dashboard refresh and the native app launch.
- Artwork-backed touch tiles and a shipped default device profile remain future visual-parity work pending physical-device verification.
