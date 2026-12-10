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

The host can start with two vCPUs, 2 GiB RAM, an 8 GiB OS disk and a thin 64 GiB data
disk. These are deployment choices, not guaranteed capacity: monitor actual host/data
free space, rotate logs, and retain only useful releases. Per-connection rate limiting
on the origin is separate from total uplink limits on the gateway/reverse proxy.
