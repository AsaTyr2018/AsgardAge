## Accounts and optional MFA

Companion 0.7.0 provides email-verified signup and an authenticated Account security
page. English is the base language; the desktop and verification mail support German.
Existing accounts keep their credentials, characters, permissions and MFA choices.

### Signup

Choose Create account on the login screen. Supply a 3–32 character ASCII account
name (letters, digits, underscore), an email address and a 12–128 character password.
Enter the eight-digit code sent to that address. The code expires after 30 minutes,
allows five incorrect attempts and is bound to an opaque random request ID. Only a
successful confirmation creates a users row; pending requests cannot log in.
Confirmation is atomic and single-use, including concurrent requests for the same
case-insensitive account name. A global MySQL signup lock serializes those writes.

The public default AutoAccount is false. Verified-registration configuration also
forces automatic creation off in both password and trusted-login paths. Unknown
accounts cannot bypass confirmation through a launcher passport. Existing accounts
are not retroactively required to verify email or enable MFA.

Registration uses the existing LAN HTTPS Companion endpoint and authenticated
loopback login bridge. No public callback site or new player port is required.
The account is created only after the code is entered in the desktop, not by opening
an email link. Six registration/confirmation requests per minute are allowed per
source IP at the API; the database additionally permits three signup requests per
hour per source address or email across restarts. Pending request metadata is pruned
after expiry plus 24 hours. Successful/failed delivery and confirmation clear pending
credential hashes when they no longer serve the flow. Verification codes themselves
are never stored in plaintext or logged. Addresses and password hashes are server-only.

### Password changes

In Account security, enter the current password and the new password twice. If MFA
is enabled, also supply a fresh authenticator code or an unused recovery code.
The regular password hash and native game challenge hash change atomically.
Old passwords stop authenticating. The current freshly reauthenticated Companion
session receives the new security fingerprint; other Companion sessions are rejected
on their next request. Pending game-start tickets are also invalidated. An already
connected game session is not forcibly disconnected.

When Remember password was explicitly enabled, the desktop updates that account's
Windows Credential Manager entry. Failure to update local storage does not undo a
successful server password change. MFA codes, setup keys and recovery codes are not
persisted by the desktop. Email password reset is not part of this release.

### Optional authenticator MFA

MFA is disabled for new accounts until their owner enables it. Set up authenticator
requires the current password and returns a ten-minute pending enrollment. Scan the
locally rendered QR code, then confirm a valid authenticator code. No third-party QR
service receives the key. A manual key is also available; configure SHA-1, eight
digits and a 30-second period if entering it manually. These settings match the
existing native OTP service. The QR encodes the standard otpauth URI with those values.

MFA activates only after confirmation and returns ten random recovery codes once.
Store them safely outside the Companion. Each recovery code is single-use; only its
hash is stored. The authenticated page can regenerate recovery codes or disable MFA,
requiring the current password and an authenticator/recovery code. Regeneration
invalidates earlier recovery codes. TOTP login/security checks reject replayed time
steps. Existing ARS/PC-certificate settings are preserved; their extra interactive
login screens remain unsupported by the Companion and are never silently bypassed.

The login screen has an optional authenticator/recovery field. Password storage does
not store that field. After MFA authentication, Start game issues a single-use,
IP-bound ticket tied to the current account security fingerprint. Password or MFA
enable/disable changes invalidate outstanding tickets, so the game entry path cannot
skip MFA. The desktop and game ticket use the normal ban checks.

### Server setup and operation

Copy AAEmu.Login/Registration.example.json to a protected Registration.Local.json
beside the installed Login DLL. Supply the deployment's SMTP host, port, account,
password and sender; then enable Registration. STARTTLS and normal certificate
validation are mandatory. Never commit or distribute this file or put SMTP secrets
in the desktop profile. Config.Local.json must retain AutoAccount=false.

Login startup creates the account-security tables idempotently; enabled registration
also creates the pending/verified-account tables. Existing user_2fa is the native
source for active authenticator configuration. The application database user needs
the corresponding schema permissions. No existing game/player table is dropped,
cleared or deduplicated. Back up the changed runtime and protected configuration;
save the game and verify empty sessions before deployment.

Each authenticated Companion request checks its server-held security fingerprint via
the internal login bridge. Password/MFA changes and bans therefore invalidate old
sessions without waiting for their eight-hour expiry. The frontend cannot choose
another account ID for account-security operations. SMTP outages leave requests
unusable and never turn pending signups into login accounts.

Rollback restores the changed runtime/configuration while keeping the additive
tables and all newly registered users. Do not restore an older users database or
re-enable AutoAccount to roll back the UI. An old Companion release without the MFA
field cannot sign in to a protected account; distribute the matching desktop build.

### Verification

Run the unit tests for AccountRegistrationTests, AsgardLauncherChallengesTests and
CompanionTests. Native Windows CLI checks are --registration-test, --security-test,
--workspace-test and --language-test, each followed by a local report path.
Diagnostics use synthetic enrollment data and make no purchases or game launches.

Tools/AsgardAccountCheck is an explicit integration utility, not part of normal
startup. Run it on the database host with JSON on stdin containing RootPassword,
SourceDatabase and Mail (RegistrationOptions). It creates only a randomly named
asgard_registration_test_* schema, copies the users/user_2fa schema without copying
rows, tests signup/expiry/races/passwords/MFA/replay/tickets and drops that scratch
schema in finally. It sends exactly one real verification message to the configured
sender's own address. It reports no passwords, setup keys, verification or recovery
codes. Keep its credentials, outputs and deployment reports outside public Git.

QR generation uses [QRCoder 1.9.0](https://www.nuget.org/packages/QRCoder/1.9.0)
(MIT). Registration and security are application features; private mail infrastructure
and credential locations belong only in the deployment's protected documentation.
