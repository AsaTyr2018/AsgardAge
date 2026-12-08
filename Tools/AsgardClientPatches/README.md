## Targeted Asgard CN client UI corrections

The local 64-bit 10.0.2.13 client runs `game/scriptsbin64` bytecode. The accompanying
plain Lua sources differ from the active CN bytecode; changing those sources alone
does not establish that the running client changed.

`hide_wechat_tab.py <original-eventcenter.alb> <new-output-directory>` prepares a
hash-locked, single-byte correction to the validation function for the CN publisher's
WeChat promotion tab. It changes `LOADBOOL true` to `LOADBOOL false`. Other Daily
Schedule tabs and the surrounding bytecode remain identical. Unknown client versions
are rejected. Export the original entry with AAPak tooling before using this script.
No original game assets are included in this repository.

Build with `dotnet build Tools/AsgardClientPatches -c Release`. Validate on a synthetic
archive using `AsgardClientPatches --selftest <new-directory>`. Apply a reviewed manifest
with `AsgardClientPatches <game_pak> <manifest.json> <new-backup-directory>` while the
client is closed. The tool verifies source/replacement hashes, saves only replaced
entries and a reverse manifest, appends the replacement, reopens it for hash readback,
and checks that all unrelated entry offsets/sizes remain identical. It does not
duplicate the entire large client archive. The backup's `restore.json` can be applied
with the same tool and another new backup directory to reverse the patch.

The WeChat-tab patch was applied and verified on 2026-12-08. Its visual acceptance
requires the next client start. It does not translate the Auroria map graphic or fix
the Patron no-expiry date display. Mirage logout restrictions are intentionally
unchanged following the user's clarification.
