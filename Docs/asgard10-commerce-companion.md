## Marketplace/Loyalty correction · 08 December 2026

Current catalog: **98 products, 109 Loyalty variants, 98 canonical menu entries in
10 native 10.x subcategories**. Existing sale history and player items are retained.
SQL correction: `Deploy/Asgard10/commerce-catalog-020.sql`; reproducible generator:
`Tools/AsgardCompanionAssets/curate_marketplace.py`. It expects a read-only SKU audit
and the matching client compact DB. All prices/currency amounts are retained.

The previous catalog reused products across 202 menu rows and used old category
semantics; the server transmitted only the first page of each category despite
having no client goods-page request packet. The update publishes the complete
catalog, gives each product one category, sets an explicit display template/name,
splits mixed-template variants into separate products, and consistently orders
wire/purchase variants by position then SKU ID. Requests must reference the actual
catalogue category. This removes identity/order inconsistencies; the specific
reported Silverwolf/Marching Fir misdelivery still needs player acceptance.

Silverwolf Plate: shop 2000009, SKU 1000017, template 27563. Marching Fir Coat is a
separate shop 2000012, SKU 1000020, template 28347. Tax Certificates are template
31892, variants 10/25/50 for 50/125/250 Loyalty. Production audit confirmed zero
display-template/SKU-template mismatches and zero non-Loyalty variants. The isolated
MySQL import confirmed 98/109/98 and one default variant per product.

The reported `0 Credits` cart total was not a free purchase: the sale audit recorded
250 Loyalty per 50-certificate purchase. CN-provider UI omitted the Loyalty row from
the cost summary. `fix_marketplace_totals.py` replaces only that price-type handler,
including Loyalty regardless of the native second-currency setting; ten actual Lua
5.1 cases passed. The client archive patch was reopened/hash-checked and unrelated
entry offsets/sizes stayed unchanged. Small reverse manifest:
`work/asgard-commerce-ui-rollback/restore.json`. In-game totals remain to be accepted.

Loyalty direct-DB grant was persistent but omitted live HUD notification. The current
packet refresh and time rewards publish BM points; new guarded GM wallet tools cover
future administration. Testme stayed level 55 and Loyalty 3,037 before/after rollout.

Deployment replaced World/Game/Commons and Login/Commons after no-player check and
successful save. Four runtime files and a dump of only `ics_menu`, `ics_skus`,
`ics_shop_items` are retained at `C:\Asgard\Backups\commerce-companion-20261208`.
Login/World/Mirage restarted; six main-world hosts plus Mirage 260/1 reached ZoneLoaded.
LAN listeners remain 192.168.1.63:1237/1238/1239/1250/1281; internal relay/DB loopback
is intentional. No player data or old purchase items were deleted.

8,276 serial .NET tests passed. Current live app accepts login, own account data,
2,000 auctions, atlas/images/live markers and roadmap maintenance. Actual Silverwolf
purchase, new cart display, live Loyalty HUD, Mirage purchase and cross-world portal
travel remain explicit player tests in the monitor. Residual translation work is
listed open; a fully translated client is not claimed.

Rollback: take all players offline and save first; stop Login/World/Mirage; restore
the four backed-up runtime files. Restore the shop-only SQL dump if reversing the
catalog. Never restore an old full game database over subsequent player progress.
Restore the desktop DLLs from `work/asgard-companion-v020-rollback` and the single
Lua entry using the verified reverse manifest if reverting the client. Restart the
same tasks and verify LAN login, MCP and native zone registration. Keep current
`Data/Companion` configuration/roadmap separately if returning to this version.
