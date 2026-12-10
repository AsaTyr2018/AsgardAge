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

## Sign-in layout and remembered account (0.10.2)

The sign-in panel sizes its rows from the controls' preferred heights. Translated
captions and larger fonts no longer lose their lower half to fixed row heights;
the panel scrolls when the window is too short. Language and update actions wrap
when they need more space.

The account field is editable. Its initial value is the last locally saved account
name from the user's Companion settings; distribution packages contain no such
settings. Optional saved passwords use Windows Credential Manager. Changing the
interface language does not replace account input.

Run `AsgardLauncher.exe --login-layout-test report.json` to check EN/DE captions,
non-overlapping controls, reachable actions and editable account input at normal
and enlarged font sizes. It uses preview data without reading saved credentials
or signing in to a server, and creates EN/DE screenshots beside the report.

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
## First installation and private launcher downloads

Launcher 0.9.0 provides **Install game client** on the sign-in screen and in
Settings. Missing clients open the installation assistant automatically. A player
chooses a new/empty destination and either downloads the pinned base archive or
imports an existing, exactly matching `.7z`. The launcher verifies SHA-256, obtains
the signed extraction/overlay packages, extracts into an owned staging directory,
applies and reads back the archive/binary customizations, publishes the completed
directory by a same-volume rename, and saves the executable path. The default is
`%LOCALAPPDATA%/AsgardAge/Game`; another local drive can be selected without admin
rights. Allow roughly 100 GiB for download plus extraction, or 75 GiB when importing
the supported archive from another drive.

`channels/test/client-install.json` is a separately signed `ClientInstallCatalog`.
It pins the base archive, extractor ZIP, overlay ZIP, installed executable, unpacked
size, release version and expiration. All package paths stay below the configured
HTTPS update root. The current base is the original CN 10.0.2.13/r575 archive;
its display language and community corrections come from the overlay. No account,
credential, saved launcher profile, personal Documents folder or generated server
database belongs in any distribution package. User Documents locale is changed
only when starting the game using the existing EN/DE preference.

The installer never overlays an existing game directory. Interrupted downloads
remain in `<destination>.asgard-install/downloads` and resume by HTTP Range.
Extraction/patch interruption is recovered by reopening the same destination;
the verified base is extracted again before patching. A private `install.json`
ownership/fingerprint and exclusive lock prevent reuse of unrelated staging
directories. Imported archives are retained. On success only the owned staging
files/downloads are removed. A failed install does not publish a client marker.
Automatic replacement of an already installed launcher is a separate, still-open
feature.

`Tools/ClientDistribution` creates the overlay from the pinned original archive
index, the reviewed working client and the original binaries. It packages only
changed game entries and the two changed native DLLs. Original PAK entry MD5s are
legacy format consistency checks; trust comes from signed SHA-256 package hashes
and the SHA-256 base index, not from MD5. Do not commit proprietary asset packages
or local release-signing credentials to Git.

The optional `/downloads/launcher/` portal uses a PIN form, secure HttpOnly
SameSite cookies (30 minutes), failed-attempt rate limiting and `no-store`.
Configure `UpdateHosting.DownloadPinHash` with
`pbkdf2-sha256$300000$<base64-16-byte-salt>$<base64-32-byte-hash>`, a separate random
32-byte base64 `DownloadTicketKey`, `DownloadPublicOrigin` and the current
`LauncherPackagePath`. These values belong only in the protected runtime config.
Never put the plaintext PIN in a URL, repository, public page or manifest.
When enabled, **all** `releases/launcher-*.zip` gateway requests, including old
versions and HEAD/Range requests, require the PIN header or a valid portal cookie.
The companion update dialog offers a masked download-PIN field; it is not saved.
Signed catalogs and client/helper packages remain accessible for installation.
The origin firewall must continue to admit only the game gateway.

External storage may be added as a release source after exact archive identity and
unattended/resumable access are verified. A provider storage subscription does not
guarantee unrestricted public download bandwidth. Do not silently substitute a
different upstream archive just because its version label matches.

Launcher 0.9.1 accepts an optional `GoogleDriveFileId` in the signed installation
catalog. It resolves anonymous Google download confirmations with normal HTTPS
verification, follows only Google download-host redirects, and never forwards the
launcher PIN, game session or credentials. Provider errors/quota pages fall back
to the configured AsgardAge file service. Both sources use the same pinned bytes,
cache path, size and SHA-256, so a valid partial transfer can continue across
providers. An imported archive bypasses provider access entirely. Set the field
only after the actual public Drive file and byte-range response have been checked;
a shared folder URL is not a downloadable file ID.

An optional full prepared client archive can also be supplied for manual extraction.
It includes reviewed game files and a client release marker, with no saved settings
or local profiles. Keep the PIN-protected launcher out of publicly shared client
archives; players obtain it through the separate download portal.

The PIN portal uses the shared AsgardAge coast artwork at `assets/asgard-coast.png`, responsive desktop/mobile layouts, and EN/DE query selection (`?lang=de`). Its decorative background video at `assets/asgard-coast-loop-v1.mp4` plays automatically, muted and looping inline, with cover sizing and the original image as its poster/fallback. A reduced-motion preference selects the static image without loading the video source. The artwork and dark overlay remain visible if playback is blocked or the video cannot load. The original loop is preserved without re-encoding or an artificial transition.

Its CSP permits only same-origin images/media and the inline stylesheet; no script, external font or analytics request is needed. The protected POST and download-cookie behavior are unchanged. Publish the artwork and the reviewed video asset from `Assets/DownloadPortal/` before rolling out the page renderer. Verify video MIME type, byte ranges, muted autoplay, a completed loop, reduced-motion behavior, failed-media fallback and desktop/mobile readability through the actual public endpoint. The portal update does not require replacing the player's launcher or game client.

The form uses `Referrer-Policy: same-origin`. With `no-referrer`, browsers can send
`Origin: null` for ordinary form posts, causing a legitimate PIN submission to fail
the portal's origin check. Same-origin preserves the expected origin for this form
while withholding referrers from other origins. Explicit null and foreign origins
remain rejected; the origin guard, PIN verification and download gate are retained.
See [MDN's policy behavior](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Referrer-Policy).

The browser necessarily has the entered PIN and developer tools can show its form
value before TLS encryption. The form submits only over HTTPS, never in the URL;
the server stores a salted PBKDF2 verifier and does not render the PIN back into
HTML. A fixed client-side hash would itself become a reusable credential. Verify
real browser form submission, redirect, Secure/HttpOnly/SameSite cookie and the
protected package request; a manufactured download ticket alone does not test the
PIN form's browser-origin behavior.
