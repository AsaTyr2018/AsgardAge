## Experimental Asgard 10.x economy port

This is a work in progress, not an installed or accepted service. The auction bot is
disabled unless `ASGARD_AUCTION_BOT_CONFIG` points to a validated JSON catalog. The
candidate catalog uses a 2,000-listing target; the first six building resources are
weighted to prevent their rapid disappearance. The wrapped Farm Wagon and Beanstalk
House are included based on 10.x client descriptions. Delivery, opening those wrapped
items, buying from players, persistence across restart, and recovery have not been
verified in a 10.x world. No finished ship has yet been confirmed as tradeable.

`generate.py` checks the old catalog against the 10.x client names and server item
data. `generate_marketplace.py` checks both versions' English names and validates item
stack sizes; it writes a candidate loyalty-only SQL seed. Both tools require explicit
file paths as described by their usage text and read source databases read-only.
Prices are starting estimates and require gameplay balancing.

Do not install the candidate on the live server until a current database backup and
isolated buy, sell, payout, delivery, expiry, restart, and restore tests pass. Do not
import into nonempty ICS tables. Any later rollback must preserve player purchases,
sale proceeds, item ownership, and subsequent character and account changes.
