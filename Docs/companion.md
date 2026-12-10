## Companion

### Startup trailer (0.10.0)

Start game plays the reviewed local AsgardAge trailer with its original music in
an aspect-preserving full-screen window. Skip with Escape, Enter, Space or the
Skip intro button; Mute controls the soundtrack. Settings contains Play the startup
trailer, enabled by default for existing and new profiles. The companion requests
the short-lived game launch ticket only after playback finishes or is skipped.
It then follows the existing game launch flow and checks for an already running game.

Playback belongs to the Windows companion, before the game process. It does not
replace the native game's login background or patch its media archive. Missing,
modified, unsupported or stalled media falls back to launching the game. The
player's Windows media support is used through WPF MediaElement; no new codec
installer or network media source is involved. The packaged clip is verified by
SHA-256 before playback and held read-only throughout.

The trailer is a release input, outside source control:
`Tools/AsgardLauncher/Assets/asgardage-intro-v1.mp4` (22,443,545 bytes,
SHA-256 `6da082b5e947cb3f3a37ba6a0dc3061a979730fe2c24114fb805b5cb629bc4e7`).
It is the approved 1280x720, 24 fps trailer, approximately 60 seconds long, with
stereo music. Supply that exact file and publish on Windows with
`dotnet publish Tools/AsgardLauncher/AsgardLauncher.csproj -c Release -r win-x64 --self-contained true -p:RequireIntro=true`.
The release guard rejects a missing clip; release packaging also verifies its hash.
Ordinary source builds work without the clip and exercise the missing-media fallback.

`--intro-test <report.json>` checks legacy settings, local media rejection and EN/DE
controls without starting a game. `--intro-playback-test <report.json>` checks full
Windows playback, video progression, audio-track detection, button skipping and
Escape skipping, using a muted offscreen window. This diagnostic requests no game
ticket and makes no game connection; it does not establish subjective audio quality
or the owner's interactive acceptance. To roll back, disable the setting or restore
the previous launcher package while retaining local profiles and credential storage.

### Verified accounts and optional MFA (0.7.0)

Create account sends an email code and creates the game account only after successful
confirmation. Automatic signup is disabled. Account security provides password changes,
optional authenticator enrollment with a locally generated QR, and single-use recovery
codes. Existing accounts remain usable without MFA unless their owner enables it.
The login screen accepts an optional authenticator/recovery code; passwords, MFA codes
and enrollment keys have separate handling. See [account setup and security](accounts.md)
for mail configuration, limits, session/ticket revocation, tests and rollback.

### Native map ownership and transport strokes (0.6.2)

Resource nodes keep their physical World and coordinates. MapWorld identifies
the client's cartographic world group, and ZoneKey records the native zone key.
Garden of the Gods is stored in the main_world level pack but drawn on its own
garden_world map. The matching export assigns 499 Garden flowers to that map;
all 18,923 IDs and physical locations are preserved, including marine resources.
Old nodes without MapWorld continue to display using World.

The type manifest now includes MapWorldsByZoneKey from the matching gameplay
database. The placement exporter resolves the explicit 64 m sectors in world.xml,
including partial cells and their authored order. It does not infer ownership
from overlapping map rectangles, resource names or coordinates alone. Regenerate
the manifest before exporting; legacy manifests without assignments are rejected.

Transport overlays draw every dark casing before any colored center, using round
caps and joins. Closely adjacent return paths no longer erase earlier route
colors. Native path vertices and segment boundaries are retained. The API also
exports Connections for the actual cyclic runtime transitions: TransferSpawner
orders the parts, and Transfer.NextPoint drives to the next part's first vertex,
including the last-to-first transition. Both rendering and planning use these
directed links. They are exported only for a complete route in one physical world;
there is no nearest-neighbor stitching or joining unrelated routes. Old API data
without Connections remains compatible. Workspace diagnostics check both stroke
orders and isolate Garden resources without changing their physical world.

### Standard, special and quest-tagged gathering (0.6.1)

The resource drawer now intersects two independent filters: resource kind
(All, Standard, Special, Quest-tagged) and category (Trees, Mining, Plants, Marine).
The exact-type list follows both filters. Click a marker for its classification,
coordinates, conditions note and route target. Quest-tagged describes the source
data group, not proof that an active quest is required; Mysterious Mineral can
produce ordinary materials as well. Availability and harvest readiness remain unknown.

The matching main-world export contains 18,923 potential locations in 118 types:
17,432 Standard, 1,391 Special and 100 Quest-tagged. Categories comprise 6,402 Trees,
9,031 Plants, 2,719 Mining and 771 Marine. All previous 11,704 locations are retained.
Northern Auroria now includes 33 Amaitan Herbs, 50 Mysterious Mineral and 62 Mysthrane
Haradium Vein placements. Native ignored/event-only lists still apply.

The exporter retains standard groups 2/3/4 and examines other supported gathering
groups for a use/fake-use skill with farming/logging/gathering/mining proficiency
and a loot-item/loot-pack function. Ambiguous professions, non-gathering corpses,
signs, discarded/test groups and unrelated interactions are not accepted. Two small
reviewed exceptions cover Amaitan Herbs and Mysthrane Haradium Vein, whose native
skills omit the gathering proficiency; each is guarded by its expected source group
and a use interaction. Fake-use gathering skills are followed for Silver Lily.
Marine agriculture has a separate category. This is an evidence-based expansion,
not an exhaustive discovery of every possible quest/event gatherable.

Resource type JSON adds optional Kind (default Standard) and Note fields; old
three-field catalogs remain compatible. Regenerate metadata and install the matching
server/desktop code and resource file. The world caches its catalog until restart.
The exporter tests run with `python -m unittest discover -s Tools/AsgardCompanionAssets
-p test_resource_types.py`; Windows workspace checks cover intersecting filters.

### Resource atlas and character sheets (0.6.0)

My characters opens a keyboard-accessible card roster. Select a character for its
paper-doll equipment slots, skillsets, money, honor, vocation and experience. Hover
equipment for its name, grade and level requirement; click it to open the existing
item journal and recipes. Internal face/hair/body records are not presented as gear.
Equipment and the sheet are retained across polling, preserving scroll position.
Online sheets additionally show server-calculated attributes, defenses and equipment
score. Offline sheets explicitly show saved health/mana and equipment; combat
attributes are not estimated or obtained by loading an offline gameplay character.

The authenticated `characters/{id}?lang=en|de` endpoint always checks the session's
account against the non-deleted persisted owner. Client account parameters cannot
choose another owner. Inspection never calls Character.Load or creates a container.
Live equipment reads use the existing inventory mutation guard; a read-only SQL
fallback handles unloaded equipment. Unknown/non-owned characters return 404.

The center portrait can use a screenshot chosen by the owner. It is resized to at
most 1200 pixels and stored locally under an account-scoped Portraits directory.
No image is uploaded. The picture is labeled as a personal screenshot, not a live
render; automatic rendering of the character's current armor is not implemented.

Map & travel → Layers → Resources opens a type/category filter for Trees, Mining
and Plants. Markers cluster at overview scales and expand with zoom. Hover shows
the resource type and coordinates; select a single marker for Route here. An online
owned character in the same world supplies the starting point; otherwise select it
on the map. Existing detail hierarchy and street/transport routing remain in use.
Transport overlays use opaque cyan/amber strokes with a dark outline.
Drag with either the left or right mouse button to pan. A movement threshold separates
dragging from short clicks, so panning does not select a resource/route point or open
a detail map. Short clicks, double-click detail navigation and wheel zoom remain.

The authenticated `resources` endpoint supplies a cached metadata catalog, loaded
on demand by the desktop. Map drawing filters the visible area and clusters in
screen space. It does not start native zones or enumerate private player plants.
All markers are **potential authored locations**, not proof of a present, grown or
harvestable object. Depletion, respawn and live readiness are not monitored.
Resource names currently use matching English text; the filter/interface supports
English and German. Harvest loot relationships are not inferred from resource names.

Generate the type manifest read-only with
`python Tools/AsgardCompanionAssets/resource_types.py <gameplay.sqlite3> <english-names.json> <types.json>`.
Then run `Deploy/Asgard10/Export-CompanionResources.ps1` with ClientGamePath,
TypesPath and a fresh OutputPath. WorldNames defaults to main_world; only worlds
with matching extracted cells may be requested. Cell offsets use 1024 world units,
and the server's ignored/event-only template lists are excluded. Copy the result
to Data/Companion/resources.json and restart World. Extracted game data stays out
of Git. Resource location exports must match the installed gameplay/client build.

`Deploy-CompanionExplorer.ps1` installs a four-file allowlisted runtime/catalog
delta, verifies expected previous/runtime hashes, refuses connected players and
retains a bounded rollback. It preserves profiles, player databases and the live
project plan. Save the world before maintenance. Restore only replaced runtime
files/catalog to roll back; do not restore an older player database.

Workspace diagnostics cover resource filters, character cards and preserving the
sheet across updates. Authenticated browse diagnostics additionally verify resource
references, own-character equipment and the saved/live attribute distinction.
Diagnostic screenshots/reports contain private character data and stay outside Git.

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

## HTTPS upstream probes

The existing HTTPS service answers anonymous GET and HEAD requests to `/` with
HTTP 200 and a plain `AsgardAge` response (`Cache-Control: no-store`). This is a
reachability probe for reverse-proxy admission; it does not report world readiness,
player information or administrative status. POST and other paths retain their
existing authentication requirements. MCP remains protected at `/mcp`, and the
Companion keeps its session authentication at `/companion/`.

Use the deployment's internal FQDN and configured HTTPS port as the proxy upstream,
with normal certificate/name validation and the matching CA trust. No extra HTTP
listener is required. Public routing and trusted client-IP forwarding are separate
deployment steps; a successful root probe does not make the game internet-ready.

Optional `/updates/` file streaming from a private static-file VM is described in
[Update-file hosting](updates.md). This adds file delivery only; automatic patch
installation and signed-manifest verification remain separate launcher features.
