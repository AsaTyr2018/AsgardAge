## AsgardAge · Project overview and source migration

**Purpose:** a private ArcheAge 10.x PvE fork for a small player group.
**Date:** December 8, 2026. **Scope:** source migration, not a server deployment.
**Owner:** Hauke Lenz / AsaTyr2018.
**Repository:** <https://github.com/AsaTyr2018/AsgardAge>.
**Local checkout:** `E:\CodexDev\ArcMu\AsgardAge`.

### Origin and imported changes

The fork starts at `98bec58f8858dbd5fd3c5290810257d43e1914b8` from
`AAEmu/AAEmu-10.x`, exactly matching the original base of the previous checkout.
All 17 subsequent project commits through
`1a2f81892eb053c926a33a7606ebc8f4555f0e69` were imported with their history intact.
No source conflicts or feature reimplementation were necessary.

The import includes:

* Single-use LAN game authentication, a styled launcher and an authenticated
  companion with Windows password storage, character data and auction trading.
* Direct TLS GM MCP, guarded administration, live Loyalty and project maintenance.
* Auction bots, a curated marketplace, cart/Loyalty fixes and catalogue/client tools.
* Demand hosting for 133 regular main-world zones and the separate Mirage shopping
  world; all 133 passed the native startup check.
* Mirage purchase/portal fixes, GM target-XP handling, targeted English
  localization, UI corrections and reduced diagnostic chat.
* Companion 0.2.1: 99 original maps, real map hierarchy, 2,555 street polylines,
  103 catalogued transport routes and quieter marker labels.
* Tests, operating documentation, deployment procedures and targeted rollback.

Proprietary game/client data, MySQL contents, credentials and protected instance
configuration are not part of this source migration. The old checkout is retained;
AsgardAge is the base for further development.

`origin` is the user's AsgardAge fork; `upstream` is AAEmu-10.x. Work uses task
branches. A branch import and an open pull request do not imply a merged `main`.

### Language policy

**English is the base language** for AsgardAge, its public project documentation
and the intended game/companion experience. Remaining Korean/Chinese strings are
unfinished localization work. Existing German companion UI and historical
operating notes are not evidence of an optional German language pack.

German is planned as a separate, optional client localization later. It must not
replace English by default. Where practical, future UI work should use resources
and a language choice rather than a second set of hardcoded UI strings. Existing
technical status values and protocol identifiers remain compatible.

The running test installation is unchanged. Completing the English baseline and
adding optional German localization require their own implementation and checks;
this source import does not claim to have translated every historical file or UI.

### Branding after player acceptance

**AsgardAge** is the confirmed project name. Visible in-game and companion
branding will follow the current player test. This migration changes neither
active server configuration nor client archives, shortcuts or running processes.

Planned checks:

1. Trace server/realm display names and in-game labels to their actual sources.
2. Update companion titles, navigation branding and launcher artwork consistently.
3. Keep shortcut/artifact display names and documentation aligned.
4. Preserve protocols, assembly names, internal keys, accounts, saved credentials
   and player data; plan any required migration rather than replacing every
   occurrence of Asgard or AAEmu.
5. Verify login, server list, characters, commerce and game launch after deployment.

`BRAND-01` records this work in the source roadmap snapshot. `I18N-01` records the
English baseline and later optional German client localization. The running
server roadmap is not replaced during the player test.

### Validation and acceptance limits

Fresh Release builds of Login, World, Game and tests succeeded from this checkout;
all **8,280 tests** passed serially. The Windows companion built separately with
no errors. Existing package/analyzer warnings remain. All 133 customized files
matched the previous checkout at import, normalizing platform line endings.
Local README links were checked; no credential files or private keys were imported.

GitHub CI now also handles the fork's `main` branch and runs unit tests serially.
Local results do not replace outstanding remote CI checks. The imported baseline
had already passed live LAN HTTPS/MCP checks; no new gameplay acceptance is claimed.

Outstanding player checks include marketplace/cart/HUD behaviour, Mirage purchases
and portal travel, interactive map navigation and actual journeys, language gaps
and broader zone/instance gameplay. Renaming the project does not close these tasks.

The former 1.2 VM and website remain archived. This is the 10.x continuation;
a new web wiki/store is not claimed as already deployed.
