# Asgard 10.x GM MCP

## Wallet and roadmap update · 0.2.0

The direct HTTPS MCP now discovers 22 tools. Additional tools:

- `character_wallet(name)`: online character account balance, plus both Loyalty
  HUD and Marketplace refresh packets; no grant.
- `character_set_loyalty(name, expectedBalance, balance)`: absolute account target
  from 0 to 1,000,000. Runs under the account lock, refuses a stale prior balance,
  verifies the persistent result, and refreshes online characters on that account.
  Repeating an already reached target does not grant again. Read the wallet again
  after an uncertain response; do not blindly turn an absolute target into another
  additive grant. Account currency persists immediately, unlike unsaved character
  position/inventory changes. Testme's existing 3,037 was preserved in this update.
- `project_status()`: current companion roadmap.
- `project_update_task(id, expectedStatus, status, validation)`: update an existing
  task, preserving its priority/dependencies/content. Allowed statuses: `Offen`,
  `In Arbeit`, `Testbereit`, `Erledigt`. A stale previous status is refused.

Marketplace money refresh and timed Loyalty accrual also publish `SCBmPointPacket`
and refresh Character.BmPoint. A raw SQL grant alone does not publish this packet.
Use the GM wallet tools for future online administration.

Live discovery and a roadmap update/read-back were verified. Currency mutation was
covered by guarded-target/retry tests; no extra currency was granted during rollout.
See [companion operation](asgard-companion.md) and
[commerce repair](asgard10-commerce-companion.md).

The optional MCP service runs in the integrated World/Game process and is disabled by default. It exposes bounded live character, inventory, item, XP, money, teleport, auction, database-status, save and announcement tools. Character changes use the active game managers and are not persisted until the normal save path runs. Test changes with disposable characters before relying on them.

Configure `Mcp` in the protected World `Config.Local.json`: `Enabled`, a specific LAN `Host`, `Port`, a random `Token` of at least 32 UTF-8 bytes and the `CertificateThumbprint` of a valid LocalMachine/My server certificate with an accessible private key. Tokens and private keys must not be committed or printed. Wildcard binds are rejected; a non-loopback listener requires TLS. Limit the port in the host firewall to the administrative LAN and connect with HTTPS and a Bearer token. Browser-origin requests are rejected. The unencrypted option is restricted to loopback for local testing.

Teleport uses the 10.x `SkillTeleportLanding` flow and rejects unknown or unloaded destination zones. A successful request still needs gameplay confirmation. ZoneHost readiness, inventory limits, XP scaling and client state can affect outcomes. The MCP must not expose arbitrary SQL or modify offline player records behind the server's back.

The configured Codex MCP server `Asgard10` runs `Tools/AsgardMcpRelay/direct.py` as a stdio-to-HTTPS bridge. All MCP requests go directly to `https://asgard10.lenz.internal:1281/mcp`; the bridge reads the Bearer token from the current user's Windows Credential Manager entry `Asgard10-MCP`, pins the known internal root CA fingerprint, and uses no AccessGate or WinRM at runtime. The token is never passed on the command line. The one-time `provision-direct.py` obtains the token over NTLM-encrypted WinRM using the protected VM secret and refuses to overwrite a different existing credential; it requires pywinrm. A fallback `invoke.py` forwards one JSON-RPC tool request through WinRM if direct connectivity is unavailable. Restart or reload of a Codex session may be needed after connector registration.

Build the World project and run `GameMcpServiceTests` plus the regular unit suite. Before deployment confirm no players are connected, back up only the necessary runtime files and protected configuration, restart World and its associated zone hosts in a controlled order, then check certificate trust, unauthenticated denial, authenticated MCP discovery and zone registration. Restore the previous binaries and configuration and restart the same hosts if validation fails. Renew the internal certificate before expiration and update the thumbprint when replacing it.
