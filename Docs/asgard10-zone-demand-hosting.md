## Asgard10 open-world zone hosting

Status: rollout installed 2026-12-08; all 133 regular zones reached native ZoneLoaded
in the sequential start sweep, with zero failed zones and at most ten managed hosts.
Player travel acceptance is tracked separately in the operating report. The host was verified live
with 32 GB RAM and the VM expanded from 16 to 24 GiB. Main-world client data has 164 XML zone entries
(163 extracted zone folders), including placeholders and lock volumes. 133 zones have
matching gameplay groups and are opened by the explicit deployment policy.

### Configuration and lifecycle

`ZoneHost.MainWorld.Enabled` opts into bounded main-world hosting. It defaults off.
The deployed budget is ten managed main-world hosts; Mirage 260/1 remains in its
separate scheduled task. Native dungeon copies keep their existing on-demand path.
An entry being catalogued is distinct from its native host being `ZoneLoaded`.

Deployment values in the protected `Config.Local.json`:

```json
{
  "ZoneHost": {
    "SvPortBase": 62000,
    "MainWorld": {
      "Enabled": true,
      "MaxActiveHosts": 10,
      "PortBase": 61000,
      "IdleUnloadSeconds": 300,
      "RequestHoldSeconds": 90,
      "PreloadDistanceMetres": 1536,
      "StartupZones": [129, 184, 179, 187]
    }
  }
}
```

The catalogue is derived from the loaded main-world XML, joined to real server
gameplay groups; `lock_` zones and records without a gameplay group stay excluded.
Only catalogue keys may start a process. Main-world ports are `61000 + zoneKey`,
instance zero; dynamically spawned dungeon ports use a separate range from 62000.
The native relay remains internal loopback port 1240. Player services use the LAN IP.

Requests deduplicate under a lock and start a detached native process. The budget
never evicts occupied zones or a host that is still starting. Player/owned-vehicle
zones are protected. Eligible idle loaded hosts are released after retention; failed
or stuck startups are stopped and use a 30-second retry backoff. External hosts are
observed but never adopted or killed. A five-second scan keeps active player zones
and up to two nearby zones per player requested. First entry into a cold zone may
wait for native initialization.

Character select requests a host while the client loads. World entry waits for native
readiness; failed readiness still returns to character select instead of pretending
local simulation is authoritative. Teleport/return paths can ensure a destination is
loaded; ship seam checks request a cold destination while retaining the existing
refusal until a host is ready. Crossing into an unavailable zone never bypasses the
original authority check. The runtime opening policy updates only catalogue zones'
closed flag in memory; no player database is rewritten.

`server_zones` exposes catalogue names and states plus connected authority snapshots.
`zone_load(zoneId)` requests a host and returns immediately. For GM teleporting, first
request/poll until `loaded`, then call `character_teleport`; a cold request never queues
a delayed character move after an HTTP timeout. It requires a retry.

### Deployment and rollback

The five old static continent tasks are disabled and retained for rollback. The World
task now owns the bounded processes. An abrupt scheduled-task stop was verified to
remove all its native children, so restart does not leak old host processes.
Login and Mirage tasks remain separate. Existing economy configuration, items and
accepted Testme level 55 are preserved.

Protected runtime/config/task-state rollback files are under
`C:\Asgard\Backups\all-zones-20261208T094840Z`. Never publish their contents.
For rollback, save the world with no players connected, stop World/Mirage, restore the
saved DLLs and local config, then re-enable/start the saved continent tasks according
to their recorded states. Preserve all subsequent inventory, currency, auction and
mail transactions; do not restore an older whole database over them.

The client has matching access/display flags for the same 133 gameplay zones. Its
entry backup and reverse manifest are in `work/asgard10-client-zone-original`; reverse
with the patch writer's `--database` mode. This is one database-entry backup, not a
second copy of the large client archive. The QR promotion and invalid Patron date
fallback have separate small entry backups and manifests.

### AICORE2 capacity and paused AI services

On explicit user authorization, vLLM (`odin-qwen3vl.service`), ComfyUI
(`comfyui.service`) and its asset coordinator (`asgardianhall-aicore-agent.service`)
are stopped and disabled. Original unit files, model data and volumes are retained.
The normal vLLM stop removes its auto-remove container, not its persistent data.
To prevent automatic reactivation while the VM reserves more RAM, the services use
`ConditionPathExists=!/var/lib/asgard-admin/ai-paused-for-asgard` and `Restart=no`
in `90-asgard-pause.conf` drop-ins. A runtime Odin override also disables restarts.
The root-private original state is recorded at
`/var/lib/asgard-admin/ai-pause-20261208T102345Z.json`.

Before resuming AI workloads, save and stop the game if necessary and recheck host
RAM capacity. Remove the pause marker and the three task-owned persistent drop-ins
plus Odin's matching runtime drop-in; run `systemctl daemon-reload`, restore the
recorded enable states and start the required services. Do not delete original units
or reset application data. Restarting AI while a 24-GiB VM is active on this host
requires a fresh capacity decision.

The VM remains six vCPU / 160-GiB thin disk. Only persistent and current RAM changed;
its UUID, devices, LAN addressing and autostart were preserved. Domain XML before
resize is protected under `/var/lib/asgard-admin/asgard10-domain-before-ram24-*`.
The first guest-agent shutdown request timed out without a forced power-off;
Windows then shut down normally through an authenticated in-guest request.

### Validation boundaries

The host supervisor tests cover duplicate/concurrent starts, process budget, occupied
zone retention, idle eviction, external ownership, failed/stuck startup, backoff and
disposal. The serial .NET suite passed 8,256 tests after the hardened supervisor was
built. Shining Shore 282 reached native ZoneLoaded and NPC/object state; startup and
idle removal were observed. The completed regular-zone sweep verified 133/133 zones,
zero failures and a ten-host peak; Mirage remained separately loaded throughout.
Results are written to `work/asgard10-zone-validation.json`. Actual border crossings,
recall, login in cold zones, boats, region content and dungeon copies still need player
acceptance. A native start is not proof every quest or game system works.

GitLab MCP was unavailable; local commits/bundles are preserved and remote sync/MR/merge
remain pending. Leading project documentation is in Outline; concrete findings and
the native-start report belong to the central Troubleshooting collection.

[Operating runbook](https://docs.lenz-service.de/doc/25-asgard10-zonenbetrieb-fPJTVRo3V0)
and [validation report](https://docs.lenz-service.de/doc/2026-12-08-test-asgard10-spielerbefunde-dVpO9SXsof).
