## Update-file hosting

An optional read-only gateway on the game server streams `/updates/` from a fixed
private HTTP origin. A minimal Linux VM holds only release files on a separate data
volume. It runs a static file server; it does not run game simulation, a database,
build jobs, signing keys or account services. The public reverse proxy continues to
connect to the game VM's existing HTTPS listener. The file VM has no public ingress.

Set `UpdateHosting.Enabled` and `UpdateHosting.Origin` in the protected game runtime
configuration. The origin must be a literal private or loopback HTTP address ending
in `/updates/`; redirects are not followed. Do not copy deployment addresses into
public source. Only GET/HEAD are exposed. The origin firewall should accept the file
port only from the game VM's private address. Existing MCP and Companion auth remain.

Range, If-Range, ETag and modification validators pass through, enabling resumable
downloads without buffering a full file in the game server. Credentials, cookies,
query strings and arbitrary request headers are not sent to the origin. Release
paths use ASCII letters/digits, dot, underscore and hyphen; traversal and alternate
origins are rejected. Private-origin redirects return 502 without publishing Location.

Use immutable versioned package names and publish staging files atomically. An index
or checksum list is not a trusted updater manifest: client-side signed-manifest
verification, automatic installation and launcher self-update are separate features.
Keep private server profiles, credentials and client-specific saved settings out of
download packages. A public package can contain a deployment's intended public URL;
its local build recipe should not embed that URL in the public repository.

For acceptance, compare a downloaded package hash, test HEAD/content length, a byte
range (206), conditional ETag (304), missing files (404), rejected writes and rejected
tokenless MCP/Companion requests. Also verify the origin is denied to other guests.
Stop downloads before replacing the gateway DLL; save/check an empty game before
maintenance. Rollback restores only the previous gateway DLL/configuration, retaining
release files and account/game databases. Keep a single bounded runtime rollback.

## Launcher update checks (0.8.0)

The launcher checks the test-channel catalog once on startup, asynchronously. A new
known component release prompts to open update details. Manual checks are available
on the sign-in screen and in Settings. Connection/signature errors during automatic
checks do not interrupt sign-in or change the current installation. Manual checks
report errors explicitly. The displayed launcher version comes from its assembly.

`UpdateUrl` is an optional HTTPS directory URL in the local server profile. If omitted,
the launcher uses `/updates/` on the Companion's authority. The endpoint is
`channels/test/manifest.json`; this feature uses no account passwords or bearer tokens.
An envelope contains base64 `Payload` and `Signature`. The payload is UTF-8 catalog
JSON (Schema, Channel, PublishedAt, ExpiresAt, Components); signatures use ECDSA P-256,
SHA-256 and DER sequence encoding. A public SPKI verification key is pinned in the
launcher; its private signing key must stay outside the file host and repository.

A new installation can receive a public-only `server.default.json` with the release.
An existing `server.local.json` or explicitly selected profile always takes priority;
release downloads must not overwrite those local settings or include private CA/key
paths. A self-contained Windows release can include its desktop runtime prerequisites.

Components are `launcher` and/or `client`, with numeric Version/MinimumVersion, En/De
release notes and an optional ZIP package (relative Path, Size, Sha256, Kind). Only
validated paths below the update root are accepted. Expired, altered, oversized or
unsupported catalogs cannot offer packages. A client's `asgard-client-version.json`
marker is read from the client root; without a marker its patch release is explicitly
unknown. Do not guess its installed patch state from the native executable version.
No client release is assumed if the publisher has not supplied one.

After explicit confirmation, packages download into the current user's update cache.
Interrupted downloads resume with Range requests; exact signed size and SHA-256 must
match before a package is marked ready. Login settings and saved credentials are not
modified. **This release detects/offers/verifies downloads; it does not install ZIPs,
self-replace the launcher or run client patches.** Those installation/helper steps
remain separate. Server-side fixes only require a client update when a new client
package is deliberately published; the catalog does not mirror arbitrary Git commits.

Protocol tests cover signature tampering, expiry, version comparison and signed unsafe
paths. `--update-ui-test <report>` checks the EN/DE offer without network/downloads;
`--update-live-test <report>` verifies the actual catalog, and
`--update-download-test <report>` explicitly downloads/verifies its launcher package.

The manual External connectivity GitHub workflow performs an explicitly requested
off-LAN TCP check of 443/1237/1239/1250 and a certificate-verified HTTPS root request.
It accepts public destinations only. A successful TCP handshake is not a game login.

The host can start with two vCPUs, 2 GiB RAM, an 8 GiB OS disk and a thin 64 GiB data
disk. These are deployment choices, not guaranteed capacity: monitor actual host/data
free space, rotate logs, and retain only useful releases. Per-connection rate limiting
on the origin is separate from total uplink limits on the gateway/reverse proxy.
