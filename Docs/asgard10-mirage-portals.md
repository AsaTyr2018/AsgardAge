## Mirage purchases and cross-world book portals

Two player-reproduced failures were diagnosed on 2026-12-08. They are separate from
Companion auction purchases. The fixes preserve prices, currency, bag, permission and
range checks; no player data or client database patch is required.

### Mirage purchase interaction identity

The recorded live refusal was `type=10391`, doodad template 4847, active phase 11991.
Both shipped SQLite datasets bind `doodad_funcs.id=10391` to `actual_func_id=228`,
type `DoodadFuncPurchase`, skill 14569. Purchase definition 228 delivers item 21165 x1
for item 23633 x300 (Gilda Stars). All 729 purchase interaction rows use distinct row
and actual-definition IDs.

`CSDoodadPurchaseItemPacket` incorrectly compared the client row key with `FuncId`
(the shared purchase definition). It now matches `FuncKey` within the target's active
phase, checks the function type and resolves the actual purchase via its `FuncId`.
There is deliberately no fallback accepting unrelated definitions or inactive phases.
Regression coverage uses the observed mapping and rejects forged, inactive, wrong-type
and missing definitions.

### Mirage to overworld portal

The live book portal targeted Ashenmist / zone 184 at (24029.8, 8636.0, 567.3), but
the character remained in Mirage instance 1 / zone 260. Main-world coordinates inside
that small copy produced the reported white view / unknown area / water. Both portal
NPCs had inherited the caster's world, and the landing trusted the linked NPC's world.

Portal destinations now resolve from the target zone's world template. The canonical
main world wins for main-world destinations; same-copy travel keeps that copy. Other
destinations may select only one unambiguous public system copy; another party's private
dungeon is never selected. Exit NPCs spawn in the destination world, and teleport
transforms carry its live instance ID. Use re-resolves the destination and retains the
normal cross-instance load / native authority path. Existing portal-used packet order
is retained. World/host validation precedes reagent consumption.

The character was rescued through the existing GM teleport to the known Mirage entry.
The first height (156) landed below the platform; it was corrected to 162, and the player
confirmed recovery. The player then left Mirage normally and logged out for rollout.
No inventory, level or currency reset was performed. The screenshot records three
Bound Hereafter Stones consumed by the failed portal cast.

### Operation and acceptance

Deploy only `AAEmu.Game.dll` with no connected players after a world save; stop
World/Mirage, ensure native children stop, replace the hash-checked DLL and restart both.
Login, Companion install, local config, database and client assets do not change.
Rollback DLL: `C:\Asgard\Backups\mirage-portal-20261208\AAEmu.Game.dll`.
Restore it only while World/Mirage are stopped; preserve subsequent game transactions.
World restart invalidates Companion sessions, so sign in again afterwards.

Validation covers the captured purchase mapping, cross-world landing selection, refusal
before inventory access, retained same-copy routing, public-system selection, private
instance exclusion and existing portal reachability behavior. A fresh real Mirage
purchase and book teleport after deployment still require player acceptance.

The final serial suite passed 8,271 tests with zero failures. Two existing effect-range
fixtures were updated to supply a resolvable destination for the added preflight gate;
their reachability checks remain active. Release build passed. The deployed Game DLL
hash is `b2135f6237e1582bd0e456c5a24df6435bfb56140978c906cba21dd47c9d04d3`.

Concrete evidence and deployment status are tracked in the existing central
[player report](https://docs.lenz-service.de/doc/2026-12-08-test-asgard10-spielerbefunde-dVpO9SXsof).
GitLab MCP is unavailable; local commits/bundles are kept and remote sync/MR/merge
remain pending.
