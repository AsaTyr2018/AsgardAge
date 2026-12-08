## Asgard Companion 0.2.1

### Native maps, streets and travel planning

The signed-in **Karte & Routen** page now exposes 99 original English client
maps, including previously hidden Auroria maps. World → continent → region →
city/sub-zone navigation follows native parents and coordinate bounds. Click a
region or zoom in with the wheel to open its actual detail texture; zoom out or
use the breadcrumb/parent button to return. Not every region has a finer texture.
Set route points with the explicit Start/Ziel buttons. Right-drag pans; Gesamt
resets the view. Public Mirage shopping-world maps remain separate.

Transport marker labels appear on hover and nearby vehicles are clustered. All
route lines are opt-in. The selected route remains highlighted, with solid gold
street walking, blue transport and dashed short access connections. Online player
positions refresh every five seconds and own characters are highlighted.

The matching client contains real separate street masks at
`game/ui/map/map_resources/<folder>/road_100.dds`. Fifty native layers yielded
2,555 polylines / 23,855 vertices. `prepare_streets.py` thresholds their alpha,
skeletonizes, traces and simplifies centerlines, then applies each native map's
world bounds (Y inverted). Generated artwork is never consumed by this pipeline.
Only region maps and city detail masks are combined. Small raster joins use a
3 m node tolerance and at most 8 m segment-registration tolerance.

The planner follows that graph, splits edges at real intersections and projected
access points, and uses the server's converted transport paths and stop positions.
Maximum access to a road is 250 m (200 m at transport stops). Boarding costs at
least 60 s, normally 120 s; a ride must save at least two minutes or 10% over
walking. Missing connectivity produces an explicit failure, never a long fake
walking line. Cyclic services are directional. These are **cartographic 2D roads,
not collision/terrain-checked paths**; bridges and crossings can be ambiguous.
Time estimates are not a live timetable and catalogued routes do not establish
that every vehicle is currently running. Cross-world routes are not invented.

Native main-world `netmission0.bai` files were also investigated: 9,359 chunks,
about 956 MB, node/link data with shared cell-boundary nodes. They are **not loaded
or integrated** by this update; no full 3D navigation is claimed.

### Assets and operation

Authenticated endpoints remain `maps`, `maps/live`, `maps/{key}/image`, `project`.
The atlas now includes `Streets`; the optional field is backward compatible.
`Data/Companion/maps.json` and `Maps/*.png` hold native map metadata/images,
`streets.json` the generated street graph. No original client assets are in Git.

Regenerate with `Tools/AsgardCompanionAssets`: generate metadata from matching
compact SQLite data, extract native textures and road masks with the C# utility,
finalize PNG maps, then run `prepare_streets.py <manifest> <asset-dir> <output>`.
Python requires Pillow, NumPy and OpenCV with `ximgproc.thinning`; use an existing
environment or an isolated project environment. Never derive navigation from AI
redraws. The separate Imagegen candidate and prompt are in `Art/MapRemaster` and
are explicitly an illustration preview because visual review found geometry drift.

Roadmap changes preserve current live task status, priorities and unrelated GM
edits; only MAP-02/PLAN-01 release details and validation text are refreshed. The
server roadmap remains authoritative after GM changes.

Deployment: `Deploy/Asgard10/Deploy-MapCompanion.ps1`. Check players, save world,
stage/hash-check a delta package, back up four runtime files and replaced map/
roadmap metadata, stop Login/World/Mirage, install, verify every catalogued image,
restart. This update runs **no database commands**. Backup:
`C:\Asgard\Backups\maps-companion-20261208`. Restore those exact runtime/data
files while players are offline and tasks stopped; consult `added-files.json`
for assets introduced by the delta. Do not restore an old player database.

Desktop stays at `Asgard10-Client/AsgardLauncher`; the existing shortcut is retained.
Prior desktop runtime: `work/asgard-companion-v021-rollback`. Reopen Companion to
load 0.2.1 and reauthenticate after a server restart. No game was started or stopped
by the installation.

Validation: 8,280 serial .NET tests passed. Real-data Mahadevi check: 2,785 m,
126 road vertices, about 2.3 s calculation; route visually follows native roads.
Tests cover road detours, interior anchors/intersections, rejected distant access,
pointless boarding and overlapping map hierarchy. Offscreen render was inspected.
Installed desktop passed real LAN HTTPS login, own Testme 55, 3,037 Loyalty,
2,000 auctions/100 rows/304, item search, fresh LAN launch proof (game not started),
invalid-character trade rejection, 99 maps/103 routes/2,555 streets, map image,
eleven roadmap tasks/version 0.2.1, and logout revocation. Player travel and
interactive detail-map use still need acceptance. No real purchase was simulated.

Branch `feat/asgard10-map-navigation`. GitLab MCP is unavailable; local commit and
verified bundle are retained, remote synchronization/MR/merge are pending. Existing
Marketplace/Mirage/translation acceptance items remain separate in the project
monitor. Outline holds current operation docs; concrete results are under
Troubleshooting/aicore2.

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
