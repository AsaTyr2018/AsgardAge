## Asgard Companion 0.1.0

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

### Validation boundaries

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
