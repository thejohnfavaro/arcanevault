# Arcane Vault Dashboard for Loupedeck 6.4.1+

A clean standard Loupedeck Actions SDK plugin for Arcane Vault, built separately from the older Razer-branded plugin.

**Target:** original Razer Stream Controller using Loupedeck 6.4.1.364 or later. No legacy Razer SDK or Synapse-specific calls.

**Install:** get `ArcaneVaultDashboard_1_0_0.lplug4` from the numbered `loupedeck-dashboard-v1.0.0` GitHub release; open it using the Loupedeck plugin installer. Enable **Arcane Vault Dashboard** under Plugins if necessary, then assign touch actions/dials. Do not install the retired `ArcaneVaultRazer_0_2_0.lplug4` to test this project.

**Modules:** selected deck W/L, current deck, last ten results, latest match, constructed and limited rank, ranked season reset, collection value, physical set progress (overall and per-set), sync status, deck/set navigation, app launch and manual refresh.

**Dials:** select saved deck and browse physical sets.

The plugin reads `%LOCALAPPDATA%\ArcaneVault\streamdeck.json` and persists only its private UI selections. It never modifies collections, deck records or Arena logs. Arcane Vault Windows must run to publish snapshot data.

**Build:** `dotnet build integrations/LoupedeckDashboard/ArcaneVaultDashboard.csproj -c Release`. Windows CI also packs and verifies the numbered installer with the official Logi Plugin Tool.

**Troubleshooting:** if the installer reports a generic failure, use Loupedeck's Troubleshooter to collect installation logs. Include the installed Loupedeck software version and which numbered `.lplug4` you attempted. Do not uninstall or downgrade your working controller setup just to test this release.

**Note:** package verification is not the same as device installation. To confirm the new plugin resolves the previous generic installation failure, install and test it with the original Razer Stream Controller using Loupedeck 6.4.1.364.
