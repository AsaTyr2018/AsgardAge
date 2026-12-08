## Targeted Asgard client UI and EN/DE localization

`prepare_bilingual.py <current-client.sqlite3> <new-output-directory>` prepares
English/German display data from the currently patched client database. Use the
current export to retain earlier zone and UI corrections. Existing non-CJK English
text and native German translations are retained, German falls back to English,
and missing English text is explicitly marked. CN/Korean locale columns are cleared;
intentionally empty display fields remain empty.
Referenced raw display fields use English fallback. Numeric/gameplay columns,
schema and row counts must be compared before installation. This is not a complete
human translation of content lacking English source text.

`--export <game_pak> <entry-array.json> <new-directory>` exports selected existing
entries read-only. `--localization` before the three writer arguments admits only
the client database, the two locale default config entries and existing 64-bit UI
bytecode. Both defaults should select `en_us`; the launcher writes `en_us` or `de`
to the native user config at next launch. Native English/German textures remain in
the matching client. Unused archived CN assets are not physically removed.

`rewrite_chunk` replaces reviewed display string constants from
`display_texts.en.json`, preserving Lua instructions, signatures, numeric constants
and prototypes. Check remaining active display text and preserve all previous UI
patches. Back up only changed entries and use the emitted reverse manifest to
restore them; do not make a second full game archive. Game databases/textures and
generated patch payloads are deployment assets, never committed here.

For a selected archive export containing the database, both default configs and
the active `game/scriptsbin64/x2ui` chunks, run
`python prepare_bilingual.py --archive-export <export-directory> <new-output>`.
It generates the hash-locked manifest and refuses unknown active CN constants.
Review its report and compare gameplay invariants before using `--localization`.
Run the asset-free synthetic database test with `python test_bilingual.py`.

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

`open_world_zones.py` prepares a new client database with the access/display flags
opened only for matching gameplay zones in the exported main-world XML and server
zone-group definitions. It leaves lock volumes/placeholders unchanged. Use the explicit
`--database` mode before the three writer arguments for this manifest (and its reverse
manifest); only `game/db/compact.sqlite3` is allowed in that mode. The original replaced
database entry is backed up, rather than the entire archive. The current client has
133 matching regular zones. This does not start native zone servers by itself.

`fix_patron_date.py` prepares a replacement for the Patron label's OnUpdate function.
An active Patron account with a missing/invalid date is shown as `Patron active`;
normal finite dates keep the existing formatter. It does not invent an expiry or
change account entitlements. Preparation uses the pinned [Lupa 2.6](https://pypi.org/project/lupa/2.6/)
Lua 5.1 compiler/runtime. Eight tests execute the dumped bytecode in a real Lua VM,
including inactive/missing state, invalid years and valid dates. The existing native
chunk layout, original hash and upvalue/argument signature are checked before transplant;
the client's extra integer constant tag remains intact in all untouched functions.
No Lupa installation is needed in the game client. Use a separate preparation Python
environment, e.g. a local `--target` directory and its `PYTHONPATH`.

### Native Auroria map navigation

The matching CN 10.0.2.13 client has a separate native restriction for WorldGroup
ID 5 (Auroria). It displays a publisher notice and skips normal map navigation even
when database access flags and map resources are already enabled. Zone flags alone
do not remove this gate. English/German Auroria maps already exist in the archive.

`python open_auroria_map.py <Bin64-directory> <new-rollback-journal.json> --dry-run`
validates both `x2game.dll` and `x2game-dev.dll`. Remove `--dry-run` to install while
the game is closed. The tool validates AMD64 PE headers, instruction structure,
continent ID and referenced notice. It changes one conditional jump to an unconditional
jump to the existing normal navigation path (RVA 0x5960d4 / 0x694da4). Both branches
retain the same destination; other continents already took that path.

Both files are checked before either is changed. The hash-locked rollback journal is
written before installation, followed by one-byte writes and complete-file hash readback.
Original DLL contents, including existing login/localization patches, are otherwise
preserved. The dedicated-server DLL and `game_pak` are untouched. No duplicate game
archive or DLL backup is needed. Retain the journal privately with this exact install.
To roll back: `python open_auroria_map.py <Bin64-directory> <rollback-journal.json> --restore`.
Rollback refuses unrelated DLL changes and supports resuming a partial recovery.
Unknown client builds are rejected. Run `python test_auroria_map.py` for asset-free
tests covering patch boundaries, guards, failed writes and rollback.

Installation/readback establishes the native branch change; verify Auroria click/zoom
in the next game session. This does not start zone servers, unlock instances, or
establish that every region's gameplay works. Mirage logout restrictions are unchanged.
