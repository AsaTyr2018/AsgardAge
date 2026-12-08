# Asgard10 Windows deployment

These task-specific Windows PowerShell scripts document the private Asgard
deployment on game-host. They are not a general installer and must not be run
unchanged on another host. They assume a fresh Windows Server 2025 VM, staged
AAEmu 10.x files, a local MySQL 8 instance, and the paths used in the scripts.

The login and world configuration scripts read a single JSON object from
standard input, containing the required passwords and server secret. Pass this
only over a protected administrative channel; never put credentials in the
scripts, command line, repository, or logs. The scripts create restricted ACLs
for the resulting local configurations and refuse to overwrite existing files.
Firewall rules permit login, world and stream ports (1237, 1239 and 1250) only from `192.0.2.0/24`; inter-server and
database ports use loopback. Change the hard-coded LAN address and network
intentionally before any deployment on a different network.

`asgard-win-account-schema.ps1` applies and checks the account attribute schema
required by this 10.x source. `asgard-win-zone-install.ps1` installs the
verified ZoneHost package; the native DLL replaces the differing DLL in the
fresh client. `asgard-win-zone-config.ps1` expects the selectively extracted
world files. `asgard-win-install-tasks.ps1` creates the Windows scheduled tasks
for login, world, and the Gweonid test zone; it refuses to overwrite an existing
setup. Use `asgard-win-tasks-status.ps1` to inspect tasks and listeners.

`asgard-install-zone-falcorth.ps1` adds the separate Falcorth/Firran starting
zone (`e_falcony_plateau_2`, zone key 184) to an existing installation with
Gweonid configured. It creates a separate automatic task and log directory and
waits for `ZoneLoaded`. It refuses to overwrite an existing task or script.
Only the zones actually started can serve players; configuring this task does
not start the rest of the open world.

`asgard-install-east-zones.ps1` adds Falcorth-West and both Arcum Iris zones
sequentially with a free-memory floor. `asgard-install-mirage.ps1` adds the
Mirage Isle zone on instance 1. Both scripts refuse to replace existing tasks;
ZoneLoaded is not proof of working travel, commerce or a restart test.

The installed server uses the server database as both
`game/db/game_decrypted.sqlite3` and `game/db/compact.sqlite3`: the separate
multilingual client database lacks the native `cinema_effects` table. The
Gweonid zone reached `ZoneLoaded` in testing. Other zones, game login, the
client's localization, player gameplay, backup/restore, and restart across a
VM or host reboot remain unverified. The upstream unverified passport login is
disabled in the parent commit; do not enable it without authenticated tokens.
