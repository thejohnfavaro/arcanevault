# Arcane Vault — Loupedeck / Razer Stream Controller v0.2.0

The **modular Xeneon Edge companion** for the original Razer Stream Controller and compatible Loupedeck/Logitech Actions devices.

Installable plugin for Logi Plugin Service 6.4+ / Loupedeck 6.4+. Built with .NET 10 and the official SDK. This is a standalone plugin update; you do not need a separate Arcane Vault Windows version just to assign its actions.

## Your layout, your controls

Assign any touch action to any available touch key, then organize your controller's touch pages as you like. Metrics read the **same local Arcane Vault snapshot** as Xeneon Edge and Stream Deck.

| Touch action | What it shows / does |
| --- | --- |
| Selected Deck W/L | Saved deck name and confirmed wins/losses |
| Current Deck | Arena's currently active mapped deck and record |
| Recent 10 Matches | Last ten recorded outcomes for the selected deck |
| Recent Match | Most recent match and deck name |
| Constructed Rank | Observed Arena constructed rank |
| Limited Rank | Observed Arena limited rank |
| Rank Reset | Official season reset countdown in days, when a verified date is known |
| Collection Value | Physical collection valuation |
| Physical Set Progress | Overall owned/total set slots |
| Selected Set Progress | Progress for the selected nonempty physical set |
| Sync Status | Latest local sync status |
| Previous / Next Deck | Navigate saved decks |
| Previous / Next Set | Navigate owned physical sets |
| Refresh Arcane Vault | Ask the native app to refresh the shared snapshot |
| Open Arcane Vault | Launch the verified exported application path |

### Dial actions

- **Select Saved Deck:** Rotate through saved decks, press to reset.
- **Browse Physical Sets:** Rotate through physical sets with some progress, press to clear selection.

Selections are remembered in `%LOCALAPPDATA%\ArcaneVault\loupedeck-selection.json` independently of Stream Deck and Edge selections. Missing/partial snapshots retain the last valid information in memory.

Suggested starting configuration: touch page 1 — Deck W/L, Current Deck, Recent Form, Constructed Rank, Collection Value, Set Progress, Sync Status, Refresh. Touch page 2 — Limited Rank, Rank Reset, Recent Match, Selected Set Progress, Open App, Previous Set, Next Set, Previous Deck. Dial 1 — Select Saved Deck; Dial 2 — Browse Physical Sets.

The plugin uses native Logi touch-key tile text rendering. Cropped card-art backgrounds and rank-badge image tiles can be added after a device test confirms compatibility; this release does **not** yet replicate the Xeneon Edge HTML layout pixel-for-pixel.

## Install

1. Install or update the Loupedeck software / Logi Plugin Service to version 6.4 or later.
2. Run Arcane Vault Windows once so `%LOCALAPPDATA%\ArcaneVault\streamdeck.json` exists.
3. Get the numbered `ArcaneVaultRazer_0_2_0.lplug4` from the **Loupedeck v0.2.0** GitHub release.
4. Open the `.lplug4` with the Loupedeck installer, then assign the touch actions and dials under **Arcane Vault**.
5. If a metric reads “—”, verify that Arcane Vault has actually exported it.
6. If no Arcane Vault actions appear, enable the plugin in the Loupedeck software's **Show and Hide Plugins** controls. The plugin does not guess rank, set ownership, or match results.

### Building from source

From `integrations/RazerStreamController/`, run `.\Build-RazerPlugin.ps1 -Package`. The SDK uses .NET 10, `LogiPluginApi` 6.4.2.3567, and the official packaging tool. The GitHub Windows CI builds, verifies, and publishes a **numbered installable plugin**; CI artifacts are not the distribution method.

This plugin does not write collection, deck, Arena log, or match data. It writes only local display selection preferences and an explicit native refresh request.

**Device verification:** build and package checks are automated; real hardware and host UI behavior must be confirmed on the original Razer Stream Controller after installation.
