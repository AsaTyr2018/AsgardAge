## Asgard10 test corrections, 2026-12-08

Operating documentation: [project](https://docs.lenz-service.de/doc/00-ubersicht-index-CZYWO1J47D),
[test findings](https://docs.lenz-service.de/doc/2026-12-08-test-asgard10-spielerbefunde-dVpO9SXsof).

### Installed behavior

- Administrative level raising uses only the character's target XP difference and
  bypasses gameplay XP multipliers. Ordinary XP still uses the configured rate.
  Testme remains at the user's accepted level 55; no reset was performed.
- Player debug chat is disabled. Normal gameplay notifications remain.
- Feature bit 230 (`fset_28_6_unknown`) is off: auction search uses the existing
  server keyword path instead of the native multilingual template list, whose 130-ID
  cap rejects broad terms such as `stone` (635 matching client names).
- An optional English names overlay augments missing server translations; default
  NPC template names are translated on UnitState serialization, custom names retained.
  The deployed overlay contains 87,346 names and leaves gameplay SQLite data intact.
- Korean/test-only Patron product names use English duration labels. This does not
  repair the invalid expiry header or enable Patron purchases.
- Empty ICS tables were seeded with 96 products, 109 Loyalty-only variants and 202
  menu entries. Loyalty ticks are configured for 5 per 30 minutes for both tiers;
  daily/initial bonuses are zero. No real-money payment path is configured.
- The optional auction bot maintains 2,000 system listings; its validated catalog
  has 450 distinct entries, 492 including material weighting. Independent escrow
  items prevent replenishment from merging into already listed stacks. Purchases
  from players are limited to catalogued matching-grade buyouts at at most half the
  configured bot selling price, with no standing bidder. Acquired items are retained
  for relisting; seller payouts use auction mail with rollback on failed delivery.
- The CN WeChat promotion tab is hidden by a verified one-byte UI correction.
- Mirage purchase refusals are logged server-side at Info, preserving all permission,
  range and payment checks. The reported failure has not yet been reproduced.

### Validation and recovery

Release build succeeded. All 8,247 tests passed with `--maximum-parallel-tests 1`.
An earlier parallel run failed two existing ArchePass tests sharing mutable global
content configuration; its serial rerun passed. New tests exercise administrative XP
at ExpRate 100 and bot escrow, replenishment, delivery, payout and payout rollback.
The UI writer passed a synthetic archive test and verified live entry readback plus
all unrelated offsets/sizes. Actual client rendering remains a separate acceptance.

The compressed pre-change aaemu_game/aaemu_login backup was restored into two uniquely
named temporary databases (142/3 tables; Testme 1001, level 55), then only those test
databases were removed. The protected original backup remains under
`C:\Asgard\Backups\test-fix-20261208T082655Z`. Runtime and config backups are there too;
do not publish their contents. SQL backup SHA256:
`5458d2baf0c807d6bd36d7fd5f8d8cbe9a2a6c8b4cfca8dfa460ba9dd74d5fb7`.

Deployed Game DLL SHA256:
`0e3614fac4c2460318769963eab4dbc5cb7472af48f2b0011f53db5f04d2a83a`.
The live world saved 2,000 lots with 2,000 unique escrow item IDs and loaded all 2,000
after a controlled restart. All six zones, including Mirage 260/1, reported ZoneLoaded.
Public game/MCP listeners are on 192.168.1.63; internal zone relay 1240 uses loopback.

To disable the bot, remove its environment assignment from
`C:\Asgard\Run\start-world.ps1` during a saved, offline maintenance window and restart.
Already listed items remain stored. Do not delete player purchases, mails, balances,
or restore the whole older database over subsequent player progress. Runtime rollback
uses the saved DLL/start script/config; new transactions must be preserved.
Client entry originals and a reverse patch manifest are in
`work/asgard10-client-ui-originals`; no full 68-GB archive copy was created.

### Remaining acceptance and findings

The next player test must verify broad auction searches, bot buy/sell mail and
inventory delivery, Loyalty accrual, marketplace checkout and wrapped-item opening.
No finished ship has been verified as tradeable in this catalog.
Mirage logout is treated as an intended special-world rule and remains unchanged.
The exact failing Mirage offer is still unknown; a fresh purchase attempt is needed
to correlate the new refusal log. Gate map markers remain unexplained.
Only six zone hosts are loaded; Auroria was not activated by these corrections.
The Chinese Auroria banner was not found in the inspected map Lua/translation rows;
it must be traced further rather than treated as proof of server accessibility.
The Patron no-expiry header remains invalid; the year-9999 no-expiry sentinel is a
candidate cause, not a confirmed wire/client diagnosis. Other untranslated assets remain.

GitLab MCP was unavailable in this session. Local commit/bundle preservation is
required, and remote synchronization/MR/merge remain pending.
