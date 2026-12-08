## Asgard 10.x economy

The first server rollout is installed on Asgard10 (2026-12-08); player acceptance is
still pending. The auction bot is disabled unless `ASGARD_AUCTION_BOT_CONFIG`
points to a validated JSON catalog. The
candidate catalog uses a 2,000-listing target; the first six building resources are
weighted to prevent their rapid disappearance. The wrapped Farm Wagon and Beanstalk
House are included based on 10.x client descriptions. Isolated manager tests cover
delivery, seller payout and rollback, separate escrow stacks and replenishment.
The live world saved and reloaded all 2,000 distinct escrow items/listings after a
restart. A compressed world/login backup was restored into temporary databases.
Player purchases, opening wrapped items, and real-time Loyalty accrual still need
in-game acceptance. No finished ship has yet been confirmed as tradeable.

`generate.py` checks the old catalog against the 10.x client names and server item
data. `generate_marketplace.py` checks both versions' English names and validates item
stack sizes; it writes a candidate loyalty-only SQL seed. Both tools require explicit
file paths as described by their usage text and read source databases read-only.
Prices are starting estimates and require gameplay balancing.

`generate_localization.py` exports nonempty English display names from the client
database to `Data/Localization/en_us.json`. This deployment asset augments the
server's translations; it does not replace server gameplay data. The current asset
has 87,346 entries. Neither source databases nor generated game assets are committed.

Before further catalog changes, create a current database backup and verify affected
buy, sell, payout, delivery, expiry, restart, and restore paths. Do not import into
nonempty ICS tables. Any later rollback must preserve player purchases,
sale proceeds, item ownership, and subsequent character and account changes.
