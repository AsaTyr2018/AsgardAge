## Asgard Companion 0.2.0

### Current update: world map, travel planning and project monitor

The signed-in companion now includes **Karte & Routen** and **Projektmonitor**.
The existing shortcut, account login, password vault, game start, auction bidding
and buying remain available. Map/player/project endpoints require the same
authenticated, IP-bound player session; the app still receives no GM credential.

- 78 English client map textures, with native world/group/sub-zone bounds. Mouse
  wheel zoom, right-drag pan, parent navigation and double-click detail maps.
  The map selector includes public Mirage Isle independently of the main world.
- Players and public transport positions refresh every five seconds. Characters
  owned by the account are highlighted. Vehicle passenger parts are suppressed.
- The atlas reads the server's converted transfer paths, not the legacy 1.2 route
  export. Production returned 103 routes and 69 transport markers with no players
  online. Routes can span unloaded native hosts; these are catalogued paths, not
  proof that every transport or connection is currently running.
- Select start/destination on the map or use an online own character's position.
  The planner compares direct travel with the transport graph and documented stop
  positions. Walking connectors are **straight-line estimates**, without terrain,
  collision or sea checks. Estimated time excludes waiting/boarding time. This is
  not a turn-by-turn terrain navigator or a live timetable.
- Project monitor: milestones, status/priority filters, search, dependencies,
  details and validation. Technical delivery is marked **Testbereit** while actual
  player acceptance remains outstanding; it is not automatically marked complete.

New endpoints: `maps`, `maps/live`, `maps/{key}/image`, `project`. Images are resolved
only through catalogued keys. Server assets live under `Data/Companion/Maps`, map
metadata in `Data/Companion/maps.json`, roadmap in `Data/Companion/project.json`.
The artwork/textures are extracted from the installed client at deployment time
and are not stored in Git. Use `Tools/AsgardCompanionAssets` to regenerate matching
assets; keep bounds and textures from the same client version.

Roadmap maintenance is available directly through GM MCP `project_status` and
`project_update_task`; the player API exposes read access only. Updates require the
expected previous status and replace the JSON file atomically. The source roadmap
is a release snapshot; the running server's file is authoritative for subsequent
GM changes and should be backed up with other configuration.

Validation: 8,276 serial .NET tests passed. The first sandboxed run could not connect
to the loopback HTTP test listeners; the permitted rerun passed without code changes.
Tests cover authenticated map/project access, account identity, the empirically
confirmed Mahadevi projection, transport selection/world separation/last walking
connector, stable SKU order and guarded Loyalty retries. The installed 0.2.0 binary
passed live HTTPS login, overview, auctions/304, item search, LAN launch proof,
map image, 78-map/103-route atlas, live markers, 11 project tasks and logout revocation.
Offscreen map/project renders were inspected. No real player purchase or travel was
performed. These remain player acceptance checks.

The update is on `fix/asgard10-commerce-companion`; GitLab MCP remains unavailable,
so remote synchronization/MR/merge are pending. Deployment procedure is
`Deploy/Asgard10/Deploy-CommerceCompanion.ps1`. Runtime/catalog rollback is retained
at `C:\Asgard\Backups\commerce-companion-20261208`; restore only those runtime files
and the three shop tables while offline, never an old full player database. The
previous desktop files are in `work/asgard-companion-v020-rollback`.

### Existing companion features

The existing .NET 10 Windows Forms launcher now has an authenticated companion area.
It keeps the installed executable/shortcut path, the existing coastal illustration,
and the game client's one-use, IP-bound challenge login. It does not expose a GM token.

### Player features

- Account login before showing game data; an eight-hour in-memory session.
- Optional password retention in Windows Credential Manager, scoped to this server
  and Windows user. Plain settings contain only username, preference and game path.
  Saving occurs only after successful login. Settings can remove the saved password.
- Overview with personal characters, balances and server/auction counts. Character
  SQL is scoped to the authenticated account; online values replace saved values.
- Auction browsing without a search term: 100 entries per page, name/ID search,
  seller/category filters and newest/unit-price/expiry/name sorting. Five-second
  polling uses ETags; selection and scroll are retained for changed pages. Expired
  or removed lots are absent from the next response. The displayed timestamp is the
  last successful check; network failures preserve the previous list and show an error.
- Item database from loaded 10.x templates and localization, with levels, stack sizes,
  binding and categories. Names without a translation keep their existing fallback.
- Game start from the signed-in area, with a new one-use proof per start. No automatic
  game launch on companion login. Existing running clients are detected.
- Explicit tray action and restore on icon double-click.

### Bidding and buyout

Trading requires an owned character currently online in the game. It uses that
character's carried gold, normal minimum level/house rules, existing escrow,
refunds, seller payout and game-mail delivery. Offline wallet mutation and auction
posting are not included. Lots that only support partial stacks must be traded in-game.

Each UI action confirms item/quantity/character/price. The server rechecks the lot ID,
physical item ID, quantity, buyout and standing bid under the existing house lock.
An ordinary bid cannot silently become a buyout. Account-scoped request IDs suppress
repeat submissions for eight hours; a changed payload with the same ID is rejected.
Game settlement still owns the transaction and persistence. After an ambiguous network
response, check the listing, gold and game mail before initiating another action.

### Backend and access

Player endpoints share the existing LAN HTTPS listener at
`https://asgard10.lenz.internal:1281/companion/`; `/mcp` retains its independent bearer
authentication. The desktop app validates the hostname and an embedded public LanSec
root CA. No admin credential is shipped in the app. No new public listener or internet
player access is introduced.

`challenge`, `login`, `logout`, `launch`, `me`, `auctions`, `items`, `trade` are the
companion routes. Authentication/trades are limited to 12 requests/minute per IP.
Sessions are random opaque tokens, stored hashed by World, IP-bound, revocable and
lost on World restart. Login/read failures do not authenticate the UI.

World proxies challenge verification through the authenticated loopback-only Login
route `/asgard/internal/companion` on port 1238. The bridge uses the existing shared
server secret, rejects LAN callers, and checks the expected account when issuing a
fresh game proof. Regular game login continues checking bans and two-factor requirements.
The companion does not yet support accounts requiring the additional 2FA screens.

Opt in with `Companion.Enabled=true` in the protected World config. Defaults:
`LoginBridgeUrl=http://127.0.0.1:1238/`, `LoginHost=192.168.1.63`, `LoginPort=1237`.
The internal bridge is the only new loopback binding; all player access uses LAN HTTPS.

### Deployment and rollback

Build/publish `Tools/AsgardLauncher/AsgardLauncher.csproj`. Keep the existing install
directory `Asgard10-Client/AsgardLauncher` and `Asgard 10 starten.lnk`. Publish outputs
are generated artifacts, not tracked source.

Server deployment replaces World/Game/Commons plus Login/Commons after no-player
check and world save. Protected rollback at `C:\Asgard\Backups\companion-20261208`
contains the previous five DLLs and World config. Stop World/Mirage/Login before
restoring these exact files, then restart Login/World/Mirage. Do not restore an old
database over subsequent auction transactions. The previous desktop runtime is kept
in `work/asgard-companion-client-rollback` when installed.

### Validation of the initial 0.1.0 release

8,262 serial .NET tests passed, including authenticated HTTP reads/ETags/logout,
IP-bound session expiry, bridge restrictions, cross-account rejection/idempotency and
real house bid/buyout settlement. Windows credential Unicode roundtrip and deletion
passed separately. Offscreen UI renders were inspected; their fixture data is used
only by the explicit preview mode. Live acceptance with the published desktop binary
passed: HTTPS challenge/login, own Testme level 55, 2,000 auctions / 100 rows per page,
unchanged-page 304, 635 item matches for Stone, fresh LAN game-start proof, rejection
of invalid-character trading, and server-side session rejection after logout. No game
was started and no real player purchase was made during this check. A graphical game start and a real
player-initiated companion purchase still require user acceptance.

GitLab MCP is unavailable in this session; local commits/bundles are preserved and
remote synchronization/MR/merge remain pending. Outline is the leading operating
documentation, with concrete acceptance results under Troubleshooting/aicore2.
