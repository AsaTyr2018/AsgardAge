# GM world travel

The authenticated GM MCP provides cross-world travel and an explicit developer-map
preview workflow. It uses installed world XML and existing native ZoneHost processes;
no database zone row is manufactured for a developer map. Normal player dungeon
admission and portals are unchanged.
Closed-zone handling is bypassed only while the character occupies an MCP-owned
preview copy. It does not change account access levels or globally open zone rows.
Zone handoffs inside copies resolve the exact native instance instead of requesting
a main-world host.

## Tools

| Tool | Purpose |
| --- | --- |
| `travel_destinations` | Read aliases, terrain-only positions, availability, preview copy and readiness. Does not load or move anything. |
| `travel_prepare(alias)` | Create one catalogued developer world and request its native host. Poll until `ready=true`; content is prepared after the exact native copy is loaded. |
| `character_travel_checkpoint(name, replace=false)` | Persist an initial return location. Use `replace=true` outside the preview when deliberately starting a new tour. |
| `character_travel(name, alias)` | Use a catalogued candidate. If the destination is cold, only preparation occurs; the caller must retry after readiness. |
| `character_teleport_world(name, worldName, zoneKey, x, y, z, yaw=0, rememberReturn=true)` | Request a cross-world landing in an unambiguous public copy. World names and native zone keys must agree with the coordinates. Only catalogued developer destinations can create new copies. |
| `character_travel_return(name)` | Return to the recorded original public copy. A cold main-world destination is requested without moving the player. A missing, reused or ambiguous copy is refused. |
| `travel_unload()` | Stop and remove only the empty MCP-created preview. Player presence and pending entry prevent removal. |

`character_details` also returns `worldName`, native `zoneKey`, yaw and
`movementLocked` so operators can verify the landing. The original
`character_teleport` tool still operates only within the current world.

## Developer destinations

These are **terrain-derived candidate points**, not approved safe spawn locations.
Buildings, holes, collision and client arrival must be accepted in-game. They are
not intended to expose ordinary exploration destinations.

| Alias | World | Native zone key | Status |
| --- | --- | ---: | --- |
| `DEV-RACE` | `racing_test_world` | 291 | Terrain candidate |
| `DEV-ANIMATION` | `animation_world` | 237 | Terrain candidate |
| `DEV-INTERACTION` | `interaction_world` | 208 | Terrain candidate |
| `DEV-OBJECTS` | `interaction_world` | 239 | Terrain candidate |
| `DEV-LEVEL` | `level_world` | 263 | Terrain candidate |
| `DEV-TUTORIAL` | `level_world` | 299 | Terrain candidate |
| `DEV-MAGIC-LAND` | `instance_library_new` | 359 | Terrain candidate |
| `DEV-ARENA` | `instance_arena_2on2` | 386 | Terrain candidate |
| `DEV-MIRROR-BACKUP` | `backup_w_mirror_kingdom` | 324 | Held back: no suitable terrain sample |

Installed XML discovery does not guarantee that the matching native host can load
every old map. The exact `(zoneKey, instanceId)` must be loaded; another copy of the
same zone does not satisfy readiness. Native failures and content failures prevent
teleport. A readiness timeout leaves a failed preview for explicit `travel_unload`;
it never moves a character later when a host finally appears.

## Tour sequence

1. Read the online character and location with `character_details`.
2. Capture `character_travel_checkpoint(name, replace=true)` outside the preview.
3. Call `travel_prepare("DEV-RACE")`; poll the same call until ready or failed.
4. Call `character_travel(name, "DEV-RACE")` once. Wait for the client's loading
   and movement acknowledgement; use `character_details` to inspect the result.
5. Test visible geometry and movement. A requested teleport is not proof of arrival.
6. Call `character_travel_return(name)`. If the main zone is cold, wait for its host
   and retry. Confirm arrival before calling `travel_unload()`.
7. Prepare the next zone. Return and unload before switching to another zone,
   including aliases that share a world directory. Native hosts load individual XML
   zone names, which can differ from their world-directory names.

Public system instances use their normal instance-entry spawn rather than the
requested exact coordinate when crossing into them. Private dungeon copies are not
selected automatically. If the original copy disappeared, the checkpoint is retained
for explicit recovery with `character_teleport_world(..., rememberReturn=false)`.
Do not guess coordinates or reuse a checkpoint from a different tour.

## Runtime storage and rollback

Recovery points live in `Data/GmTravel/returns.json` below the server binary
directory. They are keyed by character ID, atomically written before movement and
preserved across restarts. They contain private player positions: keep the directory
out of source, packages and public documentation. `.gitignore` excludes it. A maximum
of 200 records is accepted. An unreadable or corrupt store fails closed before travel;
restore the last valid runtime copy instead of silently replacing it.

This feature does not change listener addresses, authentication or certificates.
It uses the existing authenticated GM endpoint, not the player companion API.
Only one developer preview is managed at a time; it does not increase the normal
main-world host budget or preload every test map. An operator must unload an empty
preview after testing. No automatic player movement is scheduled.

For rollback, return players and unload the preview first, then restore the previous
game runtime. Keep recovery points outside the binary rollback package. No player,
zone or item database migration is needed.
