## Companion

The Windows companion signs in with a game account and can start the matching
ArcheAge client. It provides account characters, auction browsing and trading,
item information, maps and a project monitor. Game server and client compatibility
must be checked against the selected branch.

### Connection profile

Copy `Tools/AsgardLauncher/server.example.json` to `server.local.json` beside the
installed launcher. Set `CompanionUrl` to your own HTTPS companion endpoint.
For a private certificate authority, set `RootCertificate` to an external PEM file.
When omitted, the normal Windows trust store is used. Hostname and certificate
validation remain mandatory. `ASGARD_SERVER_PROFILE` can select an alternative
profile path. Local profiles and certificate files are not versioned.

The optional `CredentialScope` keeps saved passwords separate between deployments.
Passwords are retained only when requested, in Windows Credential Manager.
Player sessions use the companion API, independently of administrative MCP access.

### Server configuration

Use the protected game server configuration for listener bindings, advertised game
addresses, certificates and authentication keys. Advertise addresses reachable by
players. Loopback-only bridges between processes on the same host are separate
from player-facing endpoints. Deployments must supply their own values.

GM MCP administration uses a separate bearer credential. The optional Python
bridge accepts `ASGARD_MCP_URL` and `ASGARD_MCP_CA` from the process environment;
its credential stays in the operating-system credential store.

### Development

Build `Tools/AsgardLauncher/AsgardLauncher.csproj` with the .NET SDK on Windows.
Generate client-derived metadata and textures locally with
`Tools/AsgardCompanionAssets`. Client archives, gameplay databases, extracted
textures, credentials and installation profiles are not distributed in Git.

Before a server update, save the world, verify that players are offline, stage and
hash-check the changed runtime files, and retain a bounded rollback. Restore runtime
files rather than overwriting newer player data. Run authentication, own-account,
auction, map and logout checks against your deployment after restart.
