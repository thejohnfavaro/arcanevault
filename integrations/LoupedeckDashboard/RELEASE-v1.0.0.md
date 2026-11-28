# Arcane Vault Dashboard v1.0.0 — Loupedeck 6.4.1

This is a **new, standard Loupedeck/Logitech Actions SDK plugin** for the original Razer Stream Controller and compatible controllers running Loupedeck 6.4.1 or later. It does not depend on the older Razer-specific plugin architecture.

## Added
- Independent plugin identity `ArcaneVaultDashboard`, distinct from the previous `ArcaneVaultRazer` package.
- Modular assignable touch keys for selected/current deck W/L, recent match, ten-game form, Constructed and Limited ranks, rank reset countdown, physical set progress, collection value, sync, refresh, and app launch.
- Two dial actions: navigate saved decks, navigate physical sets.
- Shared read-only Arcane Vault `streamdeck.json` data model with locally retained selection preferences.
- New Logi Actions SDK 6.4.1-compatible packaging and dedicated installer validation pipeline.

## Changed
- Standalone `net10.0` project and SDK manifest with a **normal Loupedeck plugin identity**, not a Razer-specific integration.
- Package signature uses `ArcaneVaultDashboardPlugin.dll`, and its metadata no longer restricts supported device families.
- The new installer does not overwrite the original `loupedeck-v0.2.0` release.

## Fixed
- Avoids the old Razer-branded package identity, legacy SDK assumptions and device-family restriction that could prevent installation on the modern Loupedeck app.

## Removed
- Razer-specific naming and packaging metadata from this **new** plugin. The previous version remains available separately.

## Verification
- Windows CI builds with .NET 10, validates the plugin with the official Logi Plugin Tool, and produces a signed-by-checksum numbered `.lplug4` installer.
- Real installation on an original Razer Stream Controller running Loupedeck 6.4.1.364 still needs device-side verification.
