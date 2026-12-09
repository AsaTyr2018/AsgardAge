## Companion

### Workspace refresh and map layout (0.5.0)

The auction view owns its request lifecycle independently of other pages. Each new view
and filter starts with an unconditional snapshot; only a populated view uses ETag/304
polling. A failed initial load keeps requiring a full response. Leaving cancels the
request, obsolete query results are discarded and rapid changes coalesce into the latest
request. Search uses a short debounce, with immediate Enter and Refresh actions.
The virtual grid paints visible rows, retains listing selection/scroll across updates,
and shows category/grade under each name with compact exact currency amounts. Bid/buy
confirmation, expected listing values, request identities and server validation remain.

Map selection, position, planner and layer menu share one compact strip. Zoom/fit controls
sit over the canvas. The route planner is a collapsible side drawer; there is no reserved
empty direction panel below the map. The original aspect ratio, detail hierarchy, wheel
zoom, right-drag pan and existing routing data/algorithm are retained. EN/DE are supported.

Windows checks: build `Tools/AsgardLauncher/AsgardLauncher.csproj`, then run its executable
with `--workspace-test <report.json>` and `--language-test <report.json>`. Workspace tests
use synthetic read-only data and never trade or launch the game. They cover reopening,
304, failed initial load, cancelled/disposed pages, stale filters, selection retention and
map/drawer geometry at several sizes. `--browse-live-test <report.json>` reads credentials
from standard input, checks authenticated browsing and saves local map previews; it makes
no purchases or launch requests. Keep its credentials/profile/reports outside public Git.

### Always-on Patron presentation

Every account receives Patron through `Account.GrantStackedPatron`. The core
`premium` feature remains enabled for benefit and labor presentation. Only the
purchase/realm UI switches `buyPremiuminSelChar`, `premiumUserServer` and
`show_premium_hud` are disabled. They hide the character-selection purchase entry,
subscription-only realm label and Patron HUD menu. No membership, grade, buff,
labor rate or auction benefit is removed. Existing sessions need a fresh login;
no client archive patch is required. Persist changes in Features.json; a runtime
`feature set` alone does not survive restart.

### English and German (0.4.0)

Choose English or German on the login screen or in the signed-in header. The
choice is saved without changing typed credentials, filter keys or account data.
Settings also contains a separate game-language choice, applied at the next game
start. English is the default for existing settings without language preferences.
Client settings retain their native substitution encoding; only the locale line
changes, with a single previous-file rollback. A running game is never stopped.

The authenticated project, item and auction routes accept `lang=en` or `lang=de`;
unsupported languages return 400. Canonical item/category/task identifiers remain
unchanged. Auction caches include the language. The generated item catalog includes
native German names, descriptions and recipes with English fallback. The project
file uses English canonical text and an optional `Translations.de` dictionary;
exact source matching ensures a later GM edit is never hidden by a stale translation.
Its persisted JSON is read as strict UTF-8. PowerShell consumers must explicitly
read UTF-8 or use ASCII-escaped JSON, rather than relying on legacy code pages.

`Deploy/Asgard10/Deploy-BilingualCompanion.ps1` installs a six-file runtime/catalog
delta including a separately prepared live roadmap. Its expected previous-project
hash and identity/status checks prevent replacing newer GM edits with a repository
snapshot. Save the world and verify empty sessions before deployment.

The separate `client-adjustments` branch holds the client-only preparation tools.
The matching client has native English and German assets. Its localization patch
selects those languages and removes CN/Korean fallback from display data; missing
English source text receives an explicit English marker. It does not invent a
translation, delete unused archived textures or establish complete gameplay
localization. Interactive language and layout acceptance remains required.

### Item journal and retained updates (0.3.0)

The overview retains its controls across live updates and changes only values.
Auction rows are updated in place when listing identities are unchanged; changed
pages retain selection and scrolling. Double buffering keeps painting offscreen.
The coastal banner uses an aspect-preserving background crop rather than stretching.

The item journal offers native icons, English names, item descriptions and binding,
level and stack information. Select an item to inspect direct crafting recipes or
the recipes that consume it. Materials and products open their own detail pages;
Back returns to the previous item. A batch count scales material/output amounts,
base labor and base time. Profession, proficiency, station or interaction, recommended
level and catalogued product rates are displayed. These are base catalog values;
character discounts and in-game conditions still apply. Unresolved product-pack
references are identified rather than guessed. Acquisition through loot, quests,
shops or unpacking is not inferred as a crafting recipe.

Craftable-only browsing is enabled initially. It is independent of the Designs
category, which contains physical recipe/design items. Test categories, unused
names and missing English translations are hidden initially. An explicit switch
or exact item ID can reveal such entries for diagnosis; unavailable English names
are identified rather than silently presenting Korean as English.

Generate the read-only journal with:

```text
python Tools/AsgardCompanionAssets/prepare_items.py server.sqlite3 client.sqlite3 output
dotnet run --project Tools/AsgardCompanionAssets -- --icons game_pak output/icons-manifest.json icons-dds
python Tools/AsgardCompanionAssets/prepare_icons.py icons-dds output/Icons
```

The PNG conversion requires Pillow and preserves numeric icon IDs. Install
`items.json` and `Icons/*.png` in World `Data/Companion`. Verify that the server
database hash matches the catalog source report. Metadata and textures are generated
deployment assets and are not committed. Missing native textures receive an empty
icon; no unrelated artwork is substituted.

Authenticated routes: `items`, `items/{id}`, `icons/{id}`. Item detail includes
direct recipes, reverse material uses and related item metadata. Filters include
`craftable` and `internal`; pagination remains bounded by the API. Icons use only
numeric IDs, never client-supplied filesystem paths. The journal is read-only.

`Deploy/Asgard10/Deploy-JournalCompanion.ps1` stages an allowlisted delta, verifies
hashes, refuses connected players, retains replaced runtime files, preserves live
roadmap tasks and updates its version. It performs no player-database operations.
Supply deployment paths and save the world before running it. Rollback restores
the exact replaced runtime files and roadmap, without reverting newer player data.

The Windows companion signs in with a game account and can start the matching
ArcheAge client. It provides account characters, auction browsing and trading,
item information, maps and a project monitor. Game server and client compatibility
must be checked against the selected branch.

### Connection profile

Copy `Tools/AsgardLauncher/server.example.json` to `server.local.json` beside the
installed launcher. Set `CompanionUrl` to your own HTTPS companion endpoint.
For a private certificate authority, set `RootCertificate` to an external PEM file.
When omitted, the normal Windows trust store is used. Hostname and certificate
validation remain mandatory. `ASGARD_SERVER_PROFILE` can select an alternative
profile path. Local profiles and certificate files are not versioned.

The optional `CredentialScope` keeps saved passwords separate between deployments.
Passwords are retained only when requested, in Windows Credential Manager.
Player sessions use the companion API, independently of administrative MCP access.

### Server configuration

Use the protected game server configuration for listener bindings, advertised game
addresses, certificates and authentication keys. Advertise addresses reachable by
players. Loopback-only bridges between processes on the same host are separate
from player-facing endpoints. Deployments must supply their own values.

GM MCP administration uses a separate bearer credential. The optional Python
bridge accepts `ASGARD_MCP_URL` and `ASGARD_MCP_CA` from the process environment;
its credential stays in the operating-system credential store.

### Development

Build `Tools/AsgardLauncher/AsgardLauncher.csproj` with the .NET SDK on Windows.
Generate client-derived metadata and textures locally with
`Tools/AsgardCompanionAssets`. Client archives, gameplay databases, extracted
textures, credentials and installation profiles are not distributed in Git.

Before a server update, save the world, verify that players are offline, stage and
hash-check the changed runtime files, and retain a bounded rollback. Restore runtime
files rather than overwriting newer player data. Run authentication, own-account,
auction, map and logout checks against your deployment after restart.
## Direct HUD shop

The HUD Shop opens the native Palos random merchant, separately from Marketplace.
`World.DirectRandomShopPackId` selects its catalog (matching client default: 7);
zero disables it. The `use_palos_shop` feature and normal main-world entry must be
enabled. Arenas, instances, Mirage and other world templates remain excluded.

After loading completes, the server sends `SCRandomShopInfoReset(state=7,type=pack)`.
The matching client uses that packet to set its direct catalog and update the HUD.
Opening, refreshing and buying use shop type 6 with no NPC/doodad. All three paths
validate the server-selected catalog and current world; clients cannot choose other
catalogs by forging the request type. Existing NPC/doodad interaction-range checks
and normal stock, payment, refund and persistence mechanics are retained.

The catalog's authored currency is Palos Crystals (item 45508), with no real-money
payment integration. This does not change Marketplace's Loyalty currency policy.
### Primary-zone login readiness

Character selection requests its destination zone before sending the world-loading burst.
Cold readiness is awaited asynchronously in the lobby, so ping replies remain responsive
and no world avatar is registered until the destination is ready. Duplicate pending
selections are ignored; disconnected or replaced lobby characters cannot resume entry.
The configured zone-host readiness timeout still bounds the wait. An unavailable target
closes the attempt cleanly; an unexpected loss after selection returns to character select.

Current/player zones are requested before speculative neighbours. Neighbours are considered
only after world entry completes in a loaded primary zone, and background startup waits
for all existing starts and occupied primary zones to become ready. At most one new
background zone starts at a time; direct player demand retains the normal host-budget rules.
Configured startup seeds share this background queue after a player's primary entry,
instead of launching in a burst while the server is empty.
Already occupied zones are never evicted by this policy.
